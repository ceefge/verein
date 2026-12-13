using System.Globalization;
using System.Net.Mail;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Verein.Api.Auth;
using Verein.Api.Mitglieder;
using Verein.Api.Plattform;
using Verein.Core.Finanzen;
using Verein.Core.Mitglieder;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Beitraege;

/// <summary>
/// Lastschriftläufe (SEPA-Basislastschrift, pain.008.001.08): aus der Einzugsliste (fällige Lastschrift-Rechnungen bis zu einem Tag) entsteht ein
/// Lauf mit einer XML-Datei für die Bank – je Sequenztyp und Einzugstag ein Sammler. Status erstellt → an Bank übergeben → gebucht (oder
/// storniert); Rechnungen eines nicht stornierten Laufs werden nicht erneut eingezogen. „Gebucht“ legt die Zahlungen an
/// (<see cref="EinzugBestaetigenAsync"/>), Rückgaben bucht <see cref="RuecklastschriftErfassenAsync"/> zurück. Beide sind die Einstiegspunkte
/// für den späteren Kontoabgleich über Hibiscus (CAMT, Zuordnung über die End-to-End-ID = Rechnungsnummer).
/// Sehen: <c>beitraege.lesen</c>; erstellen, herunterladen, buchen: <c>beitraege.bearbeiten</c>. Herunterladen steht im Protokoll.
/// </summary>
public static class Lastschrifteinzuege
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    public sealed record LaufZeile(Guid Id, string MsgId, string Dateiname, DateTimeOffset Erstellt, string? ErstelltVon, DateOnly Bis, DateOnly Einzugsdatum,
        EinzugStatus Status, int Anzahl, decimal Summe, int Gebucht, int Zurueckgegeben, DateOnly? GebuchtAm, DateTimeOffset? UebergebenAm, string StornoGrund);

    public sealed record PostenDto(Guid Id, Guid RechnungId, string EndToEndId, Guid MitgliedId, int Mitgliedsnummer, string Name, string Mandatsreferenz,
        string IbanMaskiert, SequenzTyp Sequenz, DateOnly Einzugsdatum, decimal Betrag, PostenStatus Status, DateOnly? GebuchtAm, DateOnly? RueckgabeAm,
        string? RueckgabeGrund, string? RueckgabeText, decimal RueckgabeGebuehr);

    public sealed record SammlerDto(SequenzTyp Sequenz, DateOnly Einzugsdatum, int Anzahl, decimal Summe);

    public sealed record DetailDto(LaufZeile Lauf, IReadOnlyList<SammlerDto> Sammler, IReadOnlyList<PostenDto> Posten, string GlaeubigerName,
        string GlaeubigerId);

    public sealed record VorschauZeile(Guid RechnungId, string Nummer, Guid MitgliedId, int Mitgliedsnummer, string Name, decimal Betrag, SequenzTyp Sequenz,
        DateOnly Faellig, DateOnly Einzugsdatum);

    public sealed record VorschauDto(DateOnly Bis, DateOnly FruehesterEinzug, IReadOnlyList<VorschauZeile> Zeilen, IReadOnlyList<SammlerDto> Sammler,
        decimal Summe, string? Hindernis, bool TestGlaeubigerId);

    /// <summary>Lastschrift einer Rechnung (für die Rechnungsansicht).</summary>
    public sealed record PostenKurz(Guid PostenId, Guid EinzugId, string MsgId, EinzugStatus EinzugStatus, PostenStatus Status, DateOnly Einzugsdatum,
        decimal Betrag, string EndToEndId, DateOnly? GebuchtAm, DateOnly? RueckgabeAm, string? RueckgabeGrund, string? RueckgabeText);

    public sealed record ErstellenRequest(DateOnly? Bis);

    public sealed record BuchenRequest(DateOnly? Datum, IReadOnlyList<string>? EndToEndIds);

    public sealed record StornoRequest(string? Grund);

    public sealed record RuecklastschriftRequest(string? EndToEndId, DateOnly? Datum, string? Grund, decimal? Gebuehr, bool MailSenden = true);

    public sealed record GrundDto(string Code, string Text, bool MandatUngueltig);

    public sealed record Ergebnis(bool Ok, string? Fehler, int Anzahl = 0, bool MandatUngueltig = false, Guid? GebuehrSollId = null, bool Warnung = false);

    public static void Map(RouteGroupBuilder l)
    {
        l.MapGet("/gruende", () => Ruecklastschrift.Gruende.Select(g => new GrundDto(g.Code, g.Text, g.MandatUngueltig))).RequireRecht(Rechte.BeitraegeLesen);
        l.MapGet("/einzuege", ListeAsync).RequireRecht(Rechte.BeitraegeLesen);
        l.MapGet("/einzuege/vorschau", VorschauAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
        l.MapPost("/einzuege", NeuAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
        l.MapGet("/einzuege/{id:guid}", DetailAsync).RequireRecht(Rechte.BeitraegeLesen);
        l.MapGet("/einzuege/{id:guid}/xml", XmlAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
        l.MapPost("/einzuege/{id:guid}/uebergeben", UebergebenAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
        l.MapPost("/einzuege/{id:guid}/gebucht", GebuchtAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
        l.MapPost("/einzuege/{id:guid}/stornieren", StornierenAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
        l.MapPost("/ruecklastschrift", RuecklastschriftAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
    }

    // ---------- Abfragen (auch für Mitglied und Rechnung) ----------

    /// <summary>Rücklastschriften eines Mitglieds seit <paramref name="ab"/>, neueste zuerst.</summary>
    public static async Task<IReadOnlyList<Lastschriftmandate.RueckgabeKurz>> RueckgabenAsync(VereinDbContext db, Guid mitgliedId, DateOnly ab, CancellationToken ct) =>
        (await db.EinzugPosten.AsNoTracking().Where(p => p.MitgliedId == mitgliedId && p.Status == PostenStatus.Zurueckgegeben && p.RueckgabeAm >= ab)
            .OrderByDescending(p => p.RueckgabeAm).ToListAsync(ct))
        .Select(p => new Lastschriftmandate.RueckgabeKurz(p.RueckgabeAm!.Value, p.RueckgabeGrund ?? "", Ruecklastschrift.Finden(p.RueckgabeGrund)?.Text ?? "",
            p.EndToEndId, p.Betrag))
        .ToList();

    /// <summary>Die Lastschrift einer Rechnung im jüngsten nicht stornierten Lauf.</summary>
    public static async Task<PostenKurz?> PostenZuRechnungAsync(VereinDbContext db, Guid rechnungId, CancellationToken ct)
    {
        var x = await (from p in db.EinzugPosten.AsNoTracking()
                       join e in db.Lastschrifteinzuege.AsNoTracking() on p.EinzugId equals e.Id
                       where p.RechnungId == rechnungId && e.Status != EinzugStatus.Storniert
                       orderby e.Erstellt descending
                       select new { p, e.MsgId, e.Status }).FirstOrDefaultAsync(ct);
        return x is null ? null
            : new PostenKurz(x.p.Id, x.p.EinzugId, x.MsgId, x.Status, x.p.Status, x.p.Einzugsdatum, x.p.Betrag, x.p.EndToEndId, x.p.GebuchtAm, x.p.RueckgabeAm,
                x.p.RueckgabeGrund, Ruecklastschrift.Finden(x.p.RueckgabeGrund)?.Text);
    }

    private static async Task<LaufZeile> ZeileAsync(VereinDbContext db, Lastschrifteinzug e, CancellationToken ct)
    {
        var von = e.ErstelltVon is { } k ? await db.Konten.Where(x => x.Id == k).Select(x => x.Name).FirstOrDefaultAsync(ct) : null;
        var posten = await db.EinzugPosten.AsNoTracking().Where(p => p.EinzugId == e.Id).Select(p => p.Status).ToListAsync(ct);
        return new LaufZeile(e.Id, e.MsgId, e.Dateiname, e.Erstellt, von, e.Bis, e.Einzugsdatum, e.Status, e.Anzahl, e.Summe,
            posten.Count(s => s == PostenStatus.Gebucht), posten.Count(s => s == PostenStatus.Zurueckgegeben), e.GebuchtAm, e.UebergebenAm, e.StornoGrund);
    }

    private static async Task<IResult> ListeAsync(VereinDbContext db, CancellationToken ct)
    {
        var laeufe = await db.Lastschrifteinzuege.AsNoTracking().OrderByDescending(e => e.Erstellt).Take(100).ToListAsync(ct);
        var liste = new List<LaufZeile>();
        foreach (var e in laeufe)
        {
            liste.Add(await ZeileAsync(db, e, ct));
        }

        return Results.Ok(liste);
    }

    private static async Task<IResult> DetailAsync(Guid id, VereinDbContext db, CancellationToken ct)
    {
        var e = await db.Lastschrifteinzuege.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (e is null)
        {
            return Results.NotFound();
        }

        var posten = await (from p in db.EinzugPosten.AsNoTracking()
                            join m in db.Mitglieder.AsNoTracking() on p.MitgliedId equals m.Id
                            join md in db.Lastschriftmandate.AsNoTracking() on p.MandatId equals md.Id
                            where p.EinzugId == id
                            orderby p.Einzugsdatum, p.EndToEndId
                            select new { p, m.Mitgliedsnummer, Name = m.Nachname + ", " + m.Vorname, md.IbanMaskiert }).ToListAsync(ct);
        var dtos = posten.Select(x => new PostenDto(x.p.Id, x.p.RechnungId, x.p.EndToEndId, x.p.MitgliedId, x.Mitgliedsnummer, x.Name, x.p.Mandatsreferenz,
            x.IbanMaskiert, x.p.Sequenz, x.p.Einzugsdatum, x.p.Betrag, x.p.Status, x.p.GebuchtAm, x.p.RueckgabeAm, x.p.RueckgabeGrund,
            Ruecklastschrift.Finden(x.p.RueckgabeGrund)?.Text, x.p.RueckgabeGebuehr)).ToList();
        var sammler = dtos.GroupBy(p => (p.Sequenz, p.Einzugsdatum)).OrderBy(g => g.Key.Sequenz).ThenBy(g => g.Key.Einzugsdatum)
            .Select(g => new SammlerDto(g.Key.Sequenz, g.Key.Einzugsdatum, g.Count(), g.Sum(p => p.Betrag))).ToList();
        return Results.Ok(new DetailDto(await ZeileAsync(db, e, ct), sammler, dtos, e.GlaeubigerName, e.GlaeubigerId));
    }

    /// <summary>Warum kein Lauf erstellt werden kann (Gläubiger-ID, Vereinskonto); <c>null</c> = geht.</summary>
    private static string? Hindernis(VereinsDaten v) =>
        Sepa.GlaeubigerIdFehler(v.GlaeubigerId) is { } g ? $"{g} Bitte unter Verwaltung → Bankverbindung & SEPA eintragen."
        : Sepa.IbanFehler(v.Iban) is { } i ? $"IBAN des Vereinskontos: {i} Bitte unter Verwaltung → Bankverbindung & SEPA korrigieren."
        : null;

    private static List<VorschauZeile> Zeilen(IEnumerable<Lastschriftmandate.EinzugZeile> zeilen, DateOnly frueh) =>
        zeilen.Select(z => new VorschauZeile(z.RechnungId, z.Nummer, z.MitgliedId, z.Mitgliedsnummer, z.Name, z.Betrag, Enum.Parse<SequenzTyp>(z.Sequenz), z.Faellig,
            z.Faellig > frueh ? z.Faellig : frueh)).ToList();

    private static List<SammlerDto> Sammler(IEnumerable<VorschauZeile> zeilen) =>
        zeilen.GroupBy(z => (z.Sequenz, z.Einzugsdatum)).OrderBy(g => g.Key.Sequenz).ThenBy(g => g.Key.Einzugsdatum)
            .Select(g => new SammlerDto(g.Key.Sequenz, g.Key.Einzugsdatum, g.Count(), g.Sum(z => z.Betrag))).ToList();

    private static async Task<IResult> VorschauAsync(DateOnly? bis, VereinDbContext db, Vereinszeit zeit, IOptions<AppOptions> options, CancellationToken ct)
    {
        var ende = bis ?? zeit.Heute.AddDays(14);
        var v = await Bankverbindung.VereinsDatenAsync(db, options.Value, ct);
        var frueh = Sepa.FruehesterEinzug(zeit.Heute);
        var zeilen = Zeilen(await Lastschriftmandate.EinzugAsync(db, null, null, ende, ct), frueh);
        return Results.Ok(new VorschauDto(ende, frueh, zeilen, Sammler(zeilen), zeilen.Sum(z => z.Betrag), Hindernis(v),
            Sepa.Normalisieren(v.GlaeubigerId) == Bankverbindung.TestGlaeubigerId));
    }

    /// <summary>Verwendungszweck: Rechnungsnummer, Titel, Mitgliedsnummer und Positionen – im SEPA-Zeichensatz, höchstens 140 Zeichen.</summary>
    public static string Verwendungszweck(string nummer, int mitgliedsnummer, RechnungInhalt? inhalt, int jahr)
    {
        var zweck = inhalt is null ? "" : $" {inhalt.Titel(jahr)}: {string.Join(", ", inhalt.Positionen.Select(p => p.Zweck))}";
        return Sepa.Transliterieren($"Rechnung {nummer} Mitglied {mitgliedsnummer}{zweck}", SepaXml.MaxVerwendungszweck);
    }

    /// <summary>Neuen Lauf über alle fälligen Lastschriften bis <paramref name="bis"/> anlegen (ohne Speichern der Datei).</summary>
    public static async Task<(Lastschrifteinzug? Lauf, string? Fehler)> ErstellenAsync(VereinDbContext db, DateOnly bis, DateOnly heute, DateTimeOffset jetzt,
        TimeZoneInfo zone, Guid? kontoId, AppOptions o, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        var v = await Bankverbindung.VereinsDatenAsync(db, o, ct);
        if (Hindernis(v) is { } h)
        {
            return (null, h);
        }

        var frueh = Sepa.FruehesterEinzug(heute);
        var zeilen = await Lastschriftmandate.EinzugAsync(db, null, null, bis, ct);
        if (zeilen.Count == 0)
        {
            return (null, $"Keine fälligen Lastschriften bis {bis.ToString("dd.MM.yyyy", De)} (versendete Lastschrift-Rechnungen mit offenem Betrag, aktivem Mandat und noch in keinem Lauf).");
        }

        var ids = zeilen.Select(z => z.RechnungId).ToList();
        var inhalte = await db.Rechnungen.AsNoTracking().Where(r => ids.Contains(r.Id)).Select(r => new { r.Id, r.Inhalt, r.Jahr }).ToDictionaryAsync(r => r.Id, ct);
        var lokal = TimeZoneInfo.ConvertTime(jetzt, zone);
        var msgId = $"LS-{lokal:yyyyMMdd-HHmmss}";
        for (var n = 2; await db.Lastschrifteinzuege.AnyAsync(e => e.MsgId == msgId, ct); n++)
        {
            msgId = $"LS-{lokal:yyyyMMdd-HHmmss}-{n}";
        }

        var lauf = new Lastschrifteinzug
        {
            MsgId = msgId, Dateiname = $"SEPA-Lastschriften-{msgId}.xml", Erstellt = jetzt, ErstelltVon = kontoId, Bis = bis, Status = EinzugStatus.Erstellt,
            GlaeubigerName = Sepa.Transliterieren(v.Glaeubiger, SepaXml.MaxName), GlaeubigerIban = Sepa.Normalisieren(v.Iban), GlaeubigerBic = Sepa.Normalisieren(v.Bic),
            GlaeubigerId = Sepa.Normalisieren(v.GlaeubigerId),
        };
        var mandate = await db.Lastschriftmandate.AsNoTracking().Where(m => zeilen.Select(z => z.MandatId).Contains(m.Id)).ToDictionaryAsync(m => m.Id, ct);
        foreach (var z in zeilen)
        {
            var r = inhalte[z.RechnungId];
            var inhalt = r.Inhalt is { } json ? JsonSerializer.Deserialize<RechnungInhalt>(json) : null;
            lauf.Posten.Add(new EinzugPosten
            {
                EinzugId = lauf.Id, RechnungId = z.RechnungId, MitgliedId = z.MitgliedId, MandatId = z.MandatId, Mandatsreferenz = z.Mandatsreferenz,
                MandatUnterschrieben = z.Unterschrieben, Kontoinhaber = z.Kontoinhaber, Bic = mandate[z.MandatId].Bic, Betrag = z.Betrag,
                Sequenz = Enum.Parse<SequenzTyp>(z.Sequenz), Einzugsdatum = z.Faellig > frueh ? z.Faellig : frueh, EndToEndId = z.Nummer,
                Verwendungszweck = Verwendungszweck(z.Nummer, z.Mitgliedsnummer, inhalt, r.Jahr), Status = PostenStatus.Offen,
            });
        }

        lauf.Anzahl = lauf.Posten.Count;
        lauf.Summe = lauf.Posten.Sum(p => p.Betrag);
        lauf.Einzugsdatum = lauf.Posten.Min(p => p.Einzugsdatum);
        db.Lastschrifteinzuege.Add(lauf);
        return (lauf, null);
    }

    private static async Task<IResult> NeuAsync(ErstellenRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        IOptions<AppOptions> options, CancellationToken ct)
    {
        await using var tx = await Lastschriftmandate.TransaktionAsync(db, ct);
        if (tx is not null)
        {
            // Zwei gleichzeitige Läufe dürfen keine Rechnung doppelt enthalten.
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7314)", ct);
        }

        var (lauf, fehler) = await ErstellenAsync(db, req.Bis ?? zeit.Heute.AddDays(14), zeit.Heute, zeit.Jetzt, zeit.Zone, user.KontoId(), options.Value, ct);
        if (lauf is null)
        {
            return Lastschriftmandate.Konflikt(fehler!);
        }

        await db.SaveChangesAsync(ct);
        if (tx is not null)
        {
            await tx.CommitAsync(ct);
        }

        return await DetailAsync(lauf.Id, db, ct);
    }

    /// <summary>Die pain.008-Datei eines Laufs aus den gespeicherten Posten und den verschlüsselten Mandats-IBANs; <c>null</c> = IBAN nicht lesbar.</summary>
    public static async Task<byte[]?> XmlErzeugenAsync(VereinDbContext db, GeheimnisSchutz schutz, Lastschrifteinzug e, TimeZoneInfo zone, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(schutz);
        ArgumentNullException.ThrowIfNull(e);
        var posten = await db.EinzugPosten.AsNoTracking().Where(p => p.EinzugId == e.Id).OrderBy(p => p.Einzugsdatum).ThenBy(p => p.EndToEndId).ToListAsync(ct);
        var mandatIds = posten.Select(p => p.MandatId).Distinct().ToList();
        var ibans = await db.Lastschriftmandate.AsNoTracking().Where(m => mandatIds.Contains(m.Id)).ToDictionaryAsync(m => m.Id, m => m.IbanGeschuetzt, ct);
        var lastschriften = new List<SepaLastschrift>();
        foreach (var p in posten)
        {
            if (schutz.Lesen(GeheimnisSchutz.Iban, ibans[p.MandatId]) is not { } iban)
            {
                return null;
            }

            lastschriften.Add(new SepaLastschrift(p.EndToEndId, p.Betrag, p.Mandatsreferenz, p.MandatUnterschrieben, p.Sequenz, p.Einzugsdatum, p.Kontoinhaber,
                iban, p.Bic, p.Verwendungszweck));
        }

        return SepaXml.Erzeugen(new SepaDatei(e.MsgId, TimeZoneInfo.ConvertTime(e.Erstellt, zone), e.GlaeubigerName, e.GlaeubigerIban, e.GlaeubigerBic,
            e.GlaeubigerId, lastschriften));
    }

    private static async Task<IResult> XmlAsync(Guid id, VereinDbContext db, GeheimnisSchutz schutz, Vereinszeit zeit, CancellationToken ct)
    {
        var e = await db.Lastschrifteinzuege.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (e is null)
        {
            return Results.NotFound();
        }

        if (e.Status == EinzugStatus.Storniert)
        {
            return Lastschriftmandate.Konflikt("Der Lauf ist storniert – seine Datei darf nicht mehr zur Bank.");
        }

        if (await XmlErzeugenAsync(db, schutz, e, zeit.Zone, ct) is not { } xml)
        {
            return Lastschriftmandate.Konflikt("Eine IBAN lässt sich nicht mehr entschlüsseln (Schlüssel der Datenverschlüsselung fehlen). Bitte den Lauf stornieren und die Mandate neu erfassen.");
        }

        Protokollierung.Protokoll.Ereignis(db, ProtokollArt.Export, nameof(Lastschrifteinzug), e.Id, $"Lastschriftlauf {e.MsgId}",
            $"SEPA-Datei (pain.008) heruntergeladen: {e.Anzahl} Lastschriften über {e.Summe.ToString("#,##0.00 €", De)}, Einzug ab {e.Einzugsdatum:dd.MM.yyyy}");
        await db.SaveChangesAsync(ct);
        return Results.File(xml, "application/xml", e.Dateiname);
    }

    private static async Task<IResult> UebergebenAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var e = await db.Lastschrifteinzuege.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (e is null)
        {
            return Results.NotFound();
        }

        if (e.Status != EinzugStatus.Erstellt)
        {
            return Lastschriftmandate.Konflikt("Nur ein erstellter Lauf kann als „an Bank übergeben“ markiert werden.");
        }

        e.Status = EinzugStatus.Uebergeben;
        e.UebergebenAm = zeit.Jetzt;
        e.UebergebenVon = user.KontoId();
        await db.SaveChangesAsync(ct);
        return await DetailAsync(id, db, ct);
    }

    private static async Task<IResult> StornierenAsync(Guid id, StornoRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var grund = (req.Grund ?? "").Trim();
        if (grund.Length is 0 or > Lastschrifteinzug.MaxGrund)
        {
            return Lastschriftmandate.Ungueltig("grund", "Bitte einen Grund angeben (höchstens 500 Zeichen).");
        }

        var e = await db.Lastschrifteinzuege.Include(x => x.Posten).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (e is null)
        {
            return Results.NotFound();
        }

        if (e.Status is EinzugStatus.Gebucht or EinzugStatus.Storniert || e.Posten.Any(p => p.Status != PostenStatus.Offen))
        {
            return Lastschriftmandate.Konflikt("Gebuchte oder bereits stornierte Läufe lassen sich nicht stornieren – einzelne Rückgaben bitte als Rücklastschrift erfassen.");
        }

        e.Status = EinzugStatus.Storniert;
        e.StorniertAm = zeit.Jetzt;
        e.StorniertVon = user.KontoId();
        e.StornoGrund = grund;
        await db.SaveChangesAsync(ct);
        return await DetailAsync(id, db, ct);
    }

    private static async Task<IResult> GebuchtAsync(Guid id, BuchenRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var datum = req.Datum ?? zeit.Heute;
        if (datum > zeit.Heute)
        {
            return Lastschriftmandate.Ungueltig("datum", "Das Buchungsdatum liegt nicht in der Zukunft.");
        }

        await using var tx = await Lastschriftmandate.TransaktionAsync(db, ct);
        var r = await EinzugBestaetigenAsync(db, id, req.EndToEndIds, datum, user.KontoId(), zeit.Jetzt, ct);
        if (!r.Ok)
        {
            return Lastschriftmandate.Konflikt(r.Fehler!);
        }

        if (tx is not null)
        {
            await tx.CommitAsync(ct);
        }

        return await DetailAsync(id, db, ct);
    }

    // ---------- Einstiegspunkte für den Kontoabgleich (heute von Hand, später Hibiscus/CAMT) ----------

    /// <summary>
    /// Gutschrift eines Laufs bestätigen: legt je Lastschrift Zahlungen (Quelle Lastschrift) auf die offenen Forderungen der Rechnung an, vermerkt die
    /// Nutzung am Mandat (erste/letzte Nutzung; danach RCUR statt FRST) und setzt den Lauf auf „gebucht“, sobald keine Lastschrift mehr offen ist.
    /// Ohne <paramref name="endToEndIds"/> alle offenen Lastschriften des Laufs, sonst nur diese (Teilbuchung, z. B. aus dem Kontoauszug).
    /// Speichert selbst; die Transaktion übernimmt der Aufrufer.
    /// </summary>
    public static async Task<Ergebnis> EinzugBestaetigenAsync(VereinDbContext db, Guid einzugId, IReadOnlyCollection<string>? endToEndIds, DateOnly datum,
        Guid? kontoId, DateTimeOffset jetzt, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        var e = await db.Lastschrifteinzuege.Include(x => x.Posten).FirstOrDefaultAsync(x => x.Id == einzugId, ct);
        if (e is null)
        {
            return new Ergebnis(false, "Lastschriftlauf nicht gefunden.");
        }

        if (e.Status is EinzugStatus.Storniert or EinzugStatus.Gebucht)
        {
            return new Ergebnis(false, e.Status == EinzugStatus.Storniert ? "Der Lauf ist storniert." : "Der Lauf ist bereits gebucht.");
        }

        var auswahl = e.Posten.Where(p => p.Status == PostenStatus.Offen
            && (endToEndIds is not { Count: > 0 } || endToEndIds.Contains(p.EndToEndId, StringComparer.OrdinalIgnoreCase))).ToList();
        if (auswahl.Count == 0)
        {
            return new Ergebnis(false, "Keine offene Lastschrift zum Buchen gefunden.");
        }

        if (datum < DateOnly.FromDateTime(e.Erstellt.UtcDateTime).AddDays(-1))
        {
            return new Ergebnis(false, "Das Buchungsdatum liegt vor dem Erstellen des Laufs.");
        }

        foreach (var p in auswahl)
        {
            var soll = await db.Sollbuchungen.Include(s => s.Zahlungen).Where(s => s.RechnungId == p.RechnungId && !s.Storniert)
                .OrderBy(s => s.Faellig).ThenBy(s => s.Id).ToListAsync(ct);
            var rest = p.Betrag;
            Sollbuchung? letzte = null;
            foreach (var s in soll)
            {
                letzte = s;
                var offen = s.Betrag - s.Bezahlt;
                if (offen <= 0 || rest <= 0)
                {
                    continue;
                }

                var betrag = Math.Min(offen, rest);
                db.Zahlungen.Add(Zahlung(s.Id, betrag, datum, $"SEPA-Lastschrift {e.MsgId} ({p.Sequenz})", p.Id, kontoId));
                rest -= betrag;
            }

            var text = $"Lastschrift {Historie.Euro(p.Betrag)} zu Rechnung {p.EndToEndId} eingezogen (Lauf {e.MsgId}, Einzug {Historie.Tag(p.Einzugsdatum)}).";
            if (rest > 0 && letzte is not null)
            {
                // Inzwischen anders bezahlt: Die Bank hat trotzdem eingezogen – als Überzahlung buchen und klären.
                db.Zahlungen.Add(Zahlung(letzte.Id, rest, datum, $"SEPA-Lastschrift {e.MsgId} – Überzahlung, bitte klären", p.Id, kontoId));
                text += $" Überzahlung {Historie.Euro(rest)} – bitte klären.";
            }

            p.Status = PostenStatus.Gebucht;
            p.GebuchtAm = datum;
            var mandat = await db.Lastschriftmandate.FirstAsync(m => m.Id == p.MandatId, ct);
            mandat.ErsterEinzug ??= p.Einzugsdatum;
            mandat.ErsteNutzung ??= p.Einzugsdatum;
            if (mandat.LetzteNutzung is not { } l || l < p.Einzugsdatum)
            {
                mandat.LetzteNutzung = p.Einzugsdatum;
            }

            Historie.Eintragen(db, p.MitgliedId, datum, EreignisArt.Zahlung, text, kontoId, jetzt);
        }

        if (e.Posten.All(p => p.Status != PostenStatus.Offen))
        {
            e.Status = EinzugStatus.Gebucht;
            e.GebuchtAm = datum;
            e.GebuchtVon = kontoId;
        }

        await db.SaveChangesAsync(ct);
        return new Ergebnis(true, null, auswahl.Count);
    }

    private static Zahlung Zahlung(Guid sollId, decimal betrag, DateOnly datum, string bemerkung, Guid postenId, Guid? kontoId) => new()
    {
        SollbuchungId = sollId, Betrag = betrag, Datum = datum, Quelle = Zahlungsquelle.Lastschrift, Bemerkung = bemerkung, EinzugPostenId = postenId,
        ErfasstVon = kontoId,
    };

    /// <summary>
    /// Rücklastschrift zu einer gebuchten Lastschrift (Zuordnung über die End-to-End-ID = Rechnungsnummer): bucht die Lastschrift-Zahlungen als
    /// Gegenzahlung zurück (die Rechnung ist wieder offen, das Mahnwesen greift), legt auf Wunsch die Bankgebühr als Forderung an, macht das
    /// Mandat bei endgültigen Gründen (z. B. AC04, MD06) unbrauchbar und stellt das Mitglied dann auf Überweisung. Optional geht eine Mail an
    /// das Mitglied in den Postausgang. Speichert selbst.
    /// </summary>
    public static async Task<Ergebnis> RuecklastschriftErfassenAsync(VereinDbContext db, string endToEndId, DateOnly datum, string grundCode, decimal? gebuehr,
        bool mailSenden, Guid? kontoId, DateTimeOffset jetzt, AppOptions o, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(o);
        if (Ruecklastschrift.Finden(grundCode) is not { } grund)
        {
            return new Ergebnis(false, "Unbekannter Rückgabegrund.");
        }

        var referenz = (endToEndId ?? "").Trim();
        var p = await (from x in db.EinzugPosten
                       join e in db.Lastschrifteinzuege on x.EinzugId equals e.Id
                       where x.EndToEndId == referenz && x.Status == PostenStatus.Gebucht && e.Status != EinzugStatus.Storniert
                       orderby e.Erstellt descending
                       select x).FirstOrDefaultAsync(ct);
        if (p is null)
        {
            return new Ergebnis(false, $"Keine gebuchte Lastschrift mit der Referenz „{referenz}“ gefunden (erst den Lauf als gebucht markieren).");
        }

        if (p.GebuchtAm is { } g && datum < g.AddDays(-7))
        {
            return new Ergebnis(false, "Das Datum der Rückgabe liegt vor der Buchung der Lastschrift.");
        }

        var betragGebuehr = Math.Round(gebuehr ?? 0, 2);
        if (betragGebuehr is < 0 or > 50)
        {
            return new Ergebnis(false, "Die Gebühr liegt zwischen 0 und 50 €.");
        }

        var lauf = await db.Lastschrifteinzuege.AsNoTracking().FirstAsync(e => e.Id == p.EinzugId, ct);
        var zahlungen = await db.Zahlungen.Where(z => z.EinzugPostenId == p.Id).ToListAsync(ct);
        foreach (var z in zahlungen.Where(z => z.Betrag > 0))
        {
            db.Zahlungen.Add(new Zahlung
            {
                SollbuchungId = z.SollbuchungId, Betrag = -z.Betrag, Datum = datum, Quelle = Zahlungsquelle.Lastschrift, EinzugPostenId = p.Id, ErfasstVon = kontoId,
                Bemerkung = $"Rücklastschrift {grund.Code} ({grund.Text}) – Lauf {lauf.MsgId}",
            });
        }

        p.Status = PostenStatus.Zurueckgegeben;
        p.RueckgabeAm = datum;
        p.RueckgabeGrund = grund.Code;
        p.RueckgabeGebuehr = betragGebuehr;
        var text = $"Rücklastschrift zu Rechnung {p.EndToEndId}: {Historie.Euro(p.Betrag)} zurückgebucht, Grund {grund.Code} ({grund.Text}).";
        Sollbuchung? fee = null;
        if (betragGebuehr > 0)
        {
            fee = new Sollbuchung
            {
                MitgliedId = p.MitgliedId, Jahr = datum.Year, Herkunft = Herkunft.Ruecklastschrift, HerkunftId = p.Id,
                Zweck = $"Rücklastschriftgebühr zu Rechnung {p.EndToEndId}", Betrag = betragGebuehr, Faellig = datum.AddDays(14),
            };
            db.Sollbuchungen.Add(fee);
            p.GebuehrSollId = fee.Id;
            text += $" Gebühr {Historie.Euro(betragGebuehr)} als Forderung angelegt.";
        }

        var mandat = await db.Lastschriftmandate.FirstAsync(m => m.Id == p.MandatId, ct);
        if (p.Sequenz == SequenzTyp.FRST
            && !await db.EinzugPosten.AnyAsync(x => x.MandatId == mandat.Id && x.Id != p.Id && x.Status == PostenStatus.Gebucht, ct))
        {
            // Die Erstlastschrift kam zurück: Die nächste ist wieder eine Erstlastschrift.
            mandat.ErsterEinzug = null;
        }

        var mitglied = await db.Mitglieder.FirstAsync(m => m.Id == p.MitgliedId, ct);
        var ungueltig = grund.MandatUngueltig && mandat.Status == MandatStatus.Aktiv;
        if (ungueltig)
        {
            mandat.Status = MandatStatus.Widerrufen;
            mandat.WiderrufenAm = datum < mandat.Unterschrieben ? mandat.Unterschrieben : datum;
            mandat.WiderrufNotiz = $"Rücklastschrift {grund.Code} ({grund.Text}) zu Rechnung {p.EndToEndId} – Mandat nicht mehr nutzbar.";
            text += $" Mandat {mandat.Mandatsreferenz} ist damit nicht mehr nutzbar.";
            if (mitglied.Zahlungsweise == Zahlweg.Lastschrift)
            {
                mitglied.Zahlungsweise = Zahlweg.Ueberweisung;
                await Lastschriftmandate.EntwuerfeAngleichenAsync(db, mitglied.Id, Zahlweg.Ueberweisung, ct);
                text += " Zahlungsweise zurück auf Überweisung.";
            }
        }

        Historie.Eintragen(db, mitglied.Id, datum, EreignisArt.Zahlung, text, kontoId, jetzt);

        if (mailSenden && await Empfaenger.VonAsync(db, mitglied, ct) is { } an)
        {
            var v = await Bankverbindung.VereinsDatenAsync(db, o, ct);
            Postausgang.Einreihen(db, an.Email, an.Name, $"Lastschrift zurückgegeben – Rechnung {p.EndToEndId}",
                RueckgabeMail(mitglied.Vorname.Length > 0 ? mitglied.Vorname : mitglied.AnzeigeName, p, grund, betragGebuehr, ungueltig, v, o.BasisUrl),
                "ruecklastschrift", jetzt, p.Id);
        }

        await db.SaveChangesAsync(ct);
        var anzahl = await db.EinzugPosten.CountAsync(x => x.MitgliedId == mitglied.Id && x.Status == PostenStatus.Zurueckgegeben && x.RueckgabeAm >= datum.AddMonths(-12), ct);
        return new Ergebnis(true, null, 1, ungueltig, fee?.Id, anzahl >= Ruecklastschrift.WarnAnzahl);
    }

    internal static string RueckgabeMail(string name, EinzugPosten p, Ruecklastschrift.Grund grund, decimal gebuehr, bool mandatUngueltig, VereinsDaten v, string basisUrl) =>
        $"""
        Hallo {name},

        leider konnte die SEPA-Lastschrift über {Historie.Euro(p.Betrag)} zur Rechnung {p.EndToEndId} nicht eingezogen werden – deine Bank hat sie zurückgegeben (Grund: {grund.Text}). Das kann passieren und ist schnell geklärt.

        Bitte überweise den offenen Betrag{(gebuehr > 0 ? $" zuzüglich der uns entstandenen Bankgebühr von {Historie.Euro(gebuehr)}" : "")} auf unser Vereinskonto:
        IBAN {v.Iban}, BIC {v.Bic} ({v.Bank})
        Verwendungszweck: {p.EndToEndId}
        {(mandatUngueltig ? "\nDein Lastschriftmandat können wir dadurch nicht mehr nutzen; künftige Rechnungen bezahlst du per Überweisung. Möchtest du wieder per Lastschrift zahlen, kannst du in der Vereinsverwaltung unter Profil → Beiträge eine neue Bankverbindung angeben.\n" : "")}
        Deine Beiträge und Rechnungen findest du in der Vereinsverwaltung:
        {basisUrl.TrimEnd('/')}/profil?tab=beitraege

        Bei Fragen melde dich gern.

        Mit seglerischen Grüßen
        Kassenwart, {v.Name}
        """;

    private static async Task<IResult> RuecklastschriftAsync(RuecklastschriftRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        IOptions<AppOptions> options, CancellationToken ct)
    {
        var datum = req.Datum ?? zeit.Heute;
        if (datum > zeit.Heute)
        {
            return Lastschriftmandate.Ungueltig("datum", "Das Datum der Rückgabe liegt nicht in der Zukunft.");
        }

        if (string.IsNullOrWhiteSpace(req.EndToEndId) || Ruecklastschrift.Finden(req.Grund) is null)
        {
            return Lastschriftmandate.Ungueltig("grund", "Bitte die Lastschrift und den Rückgabegrund angeben.");
        }

        await using var tx = await Lastschriftmandate.TransaktionAsync(db, ct);
        var r = await RuecklastschriftErfassenAsync(db, req.EndToEndId, datum, req.Grund!, req.Gebuehr, req.MailSenden, user.KontoId(), zeit.Jetzt, options.Value, ct);
        if (!r.Ok)
        {
            return Lastschriftmandate.Konflikt(r.Fehler!);
        }

        if (tx is not null)
        {
            await tx.CommitAsync(ct);
        }

        return Results.Ok(r);
    }
}

/// <summary>Mailadresse eines Mitglieds: die eigene, sonst die seines Kontos.</summary>
internal static class Empfaenger
{
    public static async Task<(string Email, string Name)?> VonAsync(VereinDbContext db, Mitglied m, CancellationToken ct)
    {
        if (MailAddress.TryCreate(m.Email.Trim(), out _) && m.Email.Trim().Length > 0)
        {
            return (m.Email.Trim(), m.AnzeigeName);
        }

        var konto = m.KontoId is { } k ? await db.Konten.AsNoTracking().Where(x => x.Id == k).Select(x => x.Email).FirstOrDefaultAsync(ct) : null;
        return konto is not null && MailAddress.TryCreate(konto, out _) ? (konto, m.AnzeigeName) : null;
    }
}
