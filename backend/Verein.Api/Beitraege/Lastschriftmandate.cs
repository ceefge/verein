using System.Globalization;
using System.Security.Claims;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Verein.Api.Auth;
using Verein.Api.Mitglieder;
using Verein.Api.Plattform;
using Verein.Core.Finanzen;
using Verein.Core.Mitglieder;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Beitraege;

/// <summary>
/// Zahlungsweise je Mitglied und SEPA-Lastschriftmandate: erfassen (IBAN geprüft und verschlüsselt), ändern, widerrufen, Scan des
/// unterschriebenen Mandats, IBAN auf ausdrücklichen Wunsch anzeigen (protokolliert) und die Liste „Lastschriften zum Einzug“ (CSV).
/// Sehen: <c>beitraege.lesen</c> (das Mitglied sieht seine eigene Zahlungsweise und das Mandat maskiert); pflegen: <c>beitraege.bearbeiten</c>.
/// Lastschrift lässt sich nur mit einem gültigen, aktiven Mandat und gültiger Gläubiger-ID aktivieren; ein Widerruf stellt das
/// Mitglied zurück auf Überweisung. Unversendete Rechnungsentwürfe folgen der Zahlungsweise.
/// </summary>
public static class Lastschriftmandate
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    public sealed record MandatDto(Guid Id, string Mandatsreferenz, DateOnly Unterschrieben, string Kontoinhaber, string IbanMaskiert, string Bic,
        MandatArt Art, MandatStatus Status, bool Abgelaufen, bool Verbraucht, bool Nutzbar, DateOnly VerfaelltAm, bool VerfallNah,
        DateOnly? ErsteNutzung, DateOnly? LetzteNutzung, DateOnly? WiderrufenAm, string? WiderrufNotiz, bool HatScan, string? ScanDateiname,
        DateTimeOffset Erstellt, uint Version, MandatQuelle Quelle = MandatQuelle.Papier, DateTimeOffset? OnlineErteiltAm = null,
        string? Ablehnungsgrund = null, DateOnly? ErsterEinzug = null);

    /// <summary>Rücklastschrift eines Mitglieds (für den Hinweis bei gehäuften Rückgaben).</summary>
    public sealed record RueckgabeKurz(DateOnly Datum, string Grund, string GrundText, string EndToEndId, decimal Betrag);

    public sealed record Uebersicht(Guid MitgliedId, Zahlweg Zahlungsweise, string GlaeubigerId, string? GlaeubigerIdFehler, bool DarfBearbeiten,
        string? ReferenzVorschlag, string Kontoinhaber, IReadOnlyList<MandatDto> Mandate, bool TestGlaeubigerId = false,
        IReadOnlyList<RueckgabeKurz>? Rueckgaben = null, bool RueckgabeWarnung = false, bool DarfSelbst = false, string Glaeubiger = "");

    public sealed record MandatRequest(string? Mandatsreferenz, DateOnly? Unterschrieben, string? Kontoinhaber, string? Iban, string? Bic,
        MandatArt Art = MandatArt.Wiederkehrend, bool LastschriftAktivieren = true, bool Ersetzen = false);

    public sealed record MandatAendernRequest(DateOnly? Unterschrieben, string? Kontoinhaber, string? Bic, MandatArt Art, uint Version);

    public sealed record WiderrufRequest(DateOnly? Datum, string? Notiz);

    public sealed record ZahlungsweiseRequest(Zahlweg Zahlungsweise);

    public static void Map(RouteGroupBuilder group)
    {
        var l = group.MapGroup("/lastschrift");
        l.MapGet("/mitglied/{id:guid}", UebersichtAsync);
        l.MapPost("/mitglied/{id:guid}/mandate", AnlegenAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
        l.MapPut("/mitglied/{id:guid}/zahlungsweise", ZahlungsweiseAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
        l.MapPut("/mandate/{id:guid}", AendernAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
        l.MapPost("/mandate/{id:guid}/widerruf", WiderrufAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
        l.MapGet("/mandate/{id:guid}/iban", IbanAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
        l.MapPost("/mandate/{id:guid}/scan", ScanHochladenAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
        l.MapGet("/mandate/{id:guid}/scan", ScanAsync).RequireRecht(Rechte.BeitraegeLesen);
        l.MapGet("/einzug.csv", EinzugCsvAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
        MandatOnline.Map(l);
        Lastschrifteinzuege.Map(l);
    }

    // ---------- Hilfen (auch für Rechnungen) ----------

    public static Task<Lastschriftmandat?> AktivesMandatAsync(VereinDbContext db, Guid mitgliedId, CancellationToken ct) =>
        db.Lastschriftmandate.FirstOrDefaultAsync(m => m.MitgliedId == mitgliedId && m.Status == MandatStatus.Aktiv, ct);

    /// <summary>Angaben für die Vorabankündigung; <c>null</c>, wenn das Mandat (heute) nicht nutzbar oder die Gläubiger-ID ungültig ist.</summary>
    public static LastschriftAngaben? Angaben(Lastschriftmandat? m, DateOnly heute, string glaeubigerId) =>
        m is null || !m.Nutzbar(heute) || Sepa.GlaeubigerIdFehler(glaeubigerId) is not null
            ? null
            : new LastschriftAngaben(m.Mandatsreferenz, m.Unterschrieben, m.IbanMaskiert, Sepa.Normalisieren(glaeubigerId), m.Kontoinhaber);

    /// <summary>Zahlungsziel: bei Lastschrift mindestens <see cref="Lastschriftmandat.MindestVorlaufTage"/> Tage (Vorabankündigung).</summary>
    public static int Ziel(Zahlweg zahlweg, int zahlungsziel, int vorlaufTage) =>
        zahlweg == Zahlweg.Lastschrift ? Math.Max(vorlaufTage, Lastschriftmandat.MindestVorlaufTage) : zahlungsziel;

    /// <summary>
    /// Unversendete Rechnungen eines Mitglieds auf den Zahlweg stellen; geänderte müssen erneut geprüft werden. Ohne ExecuteUpdate,
    /// damit es mit jedem Provider läuft – gespeichert wird mit dem nächsten <c>SaveChanges</c> des Aufrufers.
    /// </summary>
    public static async Task<int> EntwuerfeAngleichenAsync(VereinDbContext db, Guid mitgliedId, Zahlweg zahlweg, CancellationToken ct)
    {
        var entwuerfe = await db.Rechnungen.Where(r => r.MitgliedId == mitgliedId && r.Status != RechnungStatus.Versendet && r.Zahlweg != zahlweg)
            .ToListAsync(ct);
        foreach (var r in entwuerfe)
        {
            r.Zahlweg = zahlweg;
            r.Status = RechnungStatus.Entwurf;
            r.GeprueftVon = null;
            r.GeprueftAm = null;
        }

        return entwuerfe.Count;
    }

    /// <summary>Warum Lastschrift (noch) nicht geht; <c>null</c> = geht.</summary>
    public static string? LastschriftHindernis(Lastschriftmandat? m, DateOnly heute, string glaeubigerId) =>
        Sepa.GlaeubigerIdFehler(glaeubigerId) is { } g ? $"{g} Bitte die Gläubiger-ID des Vereins unter Verwaltung → Bankverbindung & SEPA eintragen."
        : m is null ? "Für Lastschrift wird ein aktives SEPA-Lastschriftmandat benötigt."
        : m.Hinderungsgrund(heute);

    internal static MandatDto Dto(Lastschriftmandat m, DateOnly heute, bool intern) =>
        new(m.Id, m.Mandatsreferenz, m.Unterschrieben, m.Kontoinhaber, m.IbanMaskiert, m.Bic, m.Art, m.Status, m.Abgelaufen(heute), m.Verbraucht,
            m.Nutzbar(heute), m.Verfall, m.Status == MandatStatus.Aktiv && !m.Abgelaufen(heute) && m.Verfall.AddDays(-Lastschriftmandat.WarnTage) <= heute,
            m.ErsteNutzung, m.LetzteNutzung, m.WiderrufenAm, intern ? m.WiderrufNotiz : null, intern && m.ScanDaten is not null,
            intern ? m.ScanDateiname : null, m.Erstellt, m.Version, m.Quelle, m.OnlineErteiltAm,
            m.Status == MandatStatus.Abgelehnt ? m.Ablehnungsgrund : null, m.ErsterEinzug);

    internal static IResult Ungueltig(string feld, string text) => Results.ValidationProblem(new Dictionary<string, string[]> { [feld] = [text] });

    internal static IResult Konflikt(string text) => Results.Problem(text, statusCode: StatusCodes.Status409Conflict);

    /// <summary>Transaktion nur bei relationalen Providern (Tests laufen gegen EF InMemory).</summary>
    internal static async Task<IDbContextTransaction?> TransaktionAsync(VereinDbContext db, CancellationToken ct) =>
        db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;

    internal static async Task<string> VorschlagAsync(VereinDbContext db, Mitglied m, CancellationToken ct)
    {
        var n = await db.Lastschriftmandate.CountAsync(x => x.MitgliedId == m.Id, ct) + 1;
        var vorschlag = Sepa.ReferenzVorschlag(m.Mitgliedsnummer, n);
        while (await db.Lastschriftmandate.AnyAsync(x => x.Mandatsreferenz == vorschlag, ct))
        {
            vorschlag = Sepa.ReferenzVorschlag(m.Mitgliedsnummer, ++n);
        }

        return vorschlag;
    }

    // ---------- Endpunkte ----------

    /// <summary>Zahlungsweise und Mandate eines Mitglieds: mit „Beiträge lesen“ jedes, sonst nur das eigene (ohne interne Angaben).</summary>
    internal static async Task<IResult> UebersichtAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, IOptions<AppOptions> options,
        CancellationToken ct)
    {
        var m = await db.Mitglieder.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        var intern = user.HatRecht(Rechte.BeitraegeLesen);
        if (m is null || (!intern && m.KontoId != user.KontoId()))
        {
            return Results.NotFound();
        }

        return Results.Ok(await UebersichtVonAsync(db, m, user, zeit.Heute, options.Value, ct));
    }

    internal static async Task<Uebersicht> UebersichtVonAsync(VereinDbContext db, Mitglied m, ClaimsPrincipal user, DateOnly heute, AppOptions o,
        CancellationToken ct)
    {
        var intern = user.HatRecht(Rechte.BeitraegeLesen);
        var darf = user.HatRecht(Rechte.BeitraegeBearbeiten);
        var mandate = (await db.Lastschriftmandate.AsNoTracking().Where(x => x.MitgliedId == m.Id).ToListAsync(ct))
            .OrderBy(x => x.Status switch { MandatStatus.Aktiv => 0, MandatStatus.ZuPruefen => 1, _ => 2 })
            .ThenByDescending(x => x.Unterschrieben).ThenByDescending(x => x.Erstellt).ToList();
        var verein = await Bankverbindung.VereinsDatenAsync(db, o, ct);
        var gid = Sepa.Normalisieren(verein.GlaeubigerId);
        var rueckgaben = await Lastschrifteinzuege.RueckgabenAsync(db, m.Id, heute.AddMonths(-12), ct);
        var selbst = m.KontoId is { } k && k == user.KontoId();
        return new Uebersicht(m.Id, m.Zahlungsweise, gid, Sepa.GlaeubigerIdFehler(gid), darf, darf ? await VorschlagAsync(db, m, ct) : null,
            m.AnzeigeName, mandate.Select(x => Dto(x, heute, intern)).ToList(), gid == Bankverbindung.TestGlaeubigerId,
            rueckgaben, rueckgaben.Count >= Ruecklastschrift.WarnAnzahl, selbst, verein.Glaeubiger);
    }

    private static async Task<IResult> AnlegenAsync(Guid id, MandatRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        GeheimnisSchutz schutz, IOptions<AppOptions> options, CancellationToken ct)
    {
        var m = await db.Mitglieder.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (m is null)
        {
            return Results.NotFound();
        }

        var heute = zeit.Heute;
        var referenz = string.IsNullOrWhiteSpace(req.Mandatsreferenz) ? await VorschlagAsync(db, m, ct) : req.Mandatsreferenz.Trim();
        if (Sepa.MandatsreferenzFehler(referenz) is { } rf)
        {
            return Ungueltig("mandatsreferenz", rf);
        }

        if (await db.Lastschriftmandate.AnyAsync(x => x.Mandatsreferenz == referenz, ct))
        {
            return Ungueltig("mandatsreferenz", $"Die Mandatsreferenz „{referenz}“ ist schon vergeben.");
        }

        if (req.Unterschrieben is not { } unterschrieben || unterschrieben > heute || unterschrieben < new DateOnly(2009, 11, 1))
        {
            return Ungueltig("unterschrieben", "Bitte das Datum der Unterschrift angeben (nicht in der Zukunft).");
        }

        var inhaber = string.IsNullOrWhiteSpace(req.Kontoinhaber) ? m.AnzeigeName : req.Kontoinhaber.Trim();
        if (inhaber.Length > Lastschriftmandat.MaxKontoinhaber)
        {
            return Ungueltig("kontoinhaber", $"Der Kontoinhaber hat höchstens {Lastschriftmandat.MaxKontoinhaber} Zeichen.");
        }

        if (Sepa.IbanFehler(req.Iban) is { } ib)
        {
            return Ungueltig("iban", ib);
        }

        if (Sepa.BicFehler(req.Bic) is { } bf)
        {
            return Ungueltig("bic", bf);
        }

        var alt = await AktivesMandatAsync(db, m.Id, ct);
        if (alt is not null && !req.Ersetzen)
        {
            return Konflikt($"Es gibt bereits ein aktives Mandat ({alt.Mandatsreferenz}). Ein neues Mandat ersetzt es – das bisherige wird dabei widerrufen.");
        }

        var iban = Sepa.Normalisieren(req.Iban);
        var neu = new Lastschriftmandat
        {
            MitgliedId = m.Id, Mandatsreferenz = referenz, Unterschrieben = unterschrieben, Kontoinhaber = inhaber,
            IbanGeschuetzt = schutz.Schuetzen(GeheimnisSchutz.Iban, iban), IbanMaskiert = Sepa.IbanMaskieren(iban), Bic = Sepa.Normalisieren(req.Bic),
            Art = req.Art, Status = MandatStatus.Aktiv, Erstellt = zeit.Jetzt, ErstelltVon = user.KontoId(),
        };

        var gid = await Bankverbindung.GlaeubigerIdAsync(db, options.Value, ct);
        if (req.LastschriftAktivieren && LastschriftHindernis(neu, heute, gid) is { } hindernis)
        {
            return Konflikt(hindernis);
        }

        await using var tx = await TransaktionAsync(db, ct);
        if (alt is not null)
        {
            // Erst das alte Mandat widerrufen (eindeutiger Index „ein aktives je Mitglied“), dann das neue anlegen.
            alt.Status = MandatStatus.Widerrufen;
            alt.WiderrufenAm = heute;
            alt.WiderrufNotiz = $"Ersetzt durch Mandat {referenz}.";
            await db.SaveChangesAsync(ct);
        }

        db.Lastschriftmandate.Add(neu);
        var text = $"SEPA-Lastschriftmandat {referenz} erfasst (IBAN {neu.IbanMaskiert}, unterschrieben am {unterschrieben.ToString("dd.MM.yyyy", De)})"
            + (alt is null ? "." : $"; ersetzt {alt.Mandatsreferenz}.");
        if (req.LastschriftAktivieren && m.Zahlungsweise != Zahlweg.Lastschrift)
        {
            m.Zahlungsweise = Zahlweg.Lastschrift;
            await EntwuerfeAngleichenAsync(db, m.Id, Zahlweg.Lastschrift, ct);
            text += " Zahlungsweise: Lastschrift.";
        }
        else if (!req.LastschriftAktivieren && alt is null && m.Zahlungsweise == Zahlweg.Lastschrift)
        {
            // Lastschrift ohne aktives Mandat gibt es nicht (Altbestand) – ausdrücklich nicht aktiviert heißt Überweisung.
            m.Zahlungsweise = Zahlweg.Ueberweisung;
            await EntwuerfeAngleichenAsync(db, m.Id, Zahlweg.Ueberweisung, ct);
        }

        Historie.Eintragen(db, m.Id, heute, EreignisArt.Beitrag, text, user.KontoId(), zeit.Jetzt);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return Konflikt("Das Mandat ließ sich nicht speichern (Mandatsreferenz vergeben oder gleichzeitig ein anderes Mandat erfasst). Bitte neu laden.");
        }

        if (tx is not null)
        {
            await tx.CommitAsync(ct);
        }

        return Results.Ok(await UebersichtVonAsync(db, m, user, heute, options.Value, ct));
    }

    private static async Task<IResult> ZahlungsweiseAsync(Guid id, ZahlungsweiseRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        IOptions<AppOptions> options, CancellationToken ct)
    {
        var m = await db.Mitglieder.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (m is null)
        {
            return Results.NotFound();
        }

        if (req.Zahlungsweise == Zahlweg.Lastschrift
            && LastschriftHindernis(await AktivesMandatAsync(db, id, ct), zeit.Heute, await Bankverbindung.GlaeubigerIdAsync(db, options.Value, ct)) is { } hindernis)
        {
            return Konflikt(hindernis);
        }

        if (m.Zahlungsweise != req.Zahlungsweise)
        {
            m.Zahlungsweise = req.Zahlungsweise;
            var entwuerfe = await EntwuerfeAngleichenAsync(db, id, req.Zahlungsweise, ct);
            Historie.Eintragen(db, id, zeit.Heute, EreignisArt.Beitrag,
                $"Zahlungsweise: {(req.Zahlungsweise == Zahlweg.Lastschrift ? "Lastschrift" : "Überweisung")}"
                + (entwuerfe > 0 ? $" ({entwuerfe} Rechnungsentwurf/-entwürfe angepasst)." : "."), user.KontoId(), zeit.Jetzt);
            await db.SaveChangesAsync(ct);
        }

        return Results.Ok(await UebersichtVonAsync(db, m, user, zeit.Heute, options.Value, ct));
    }

    private static async Task<IResult> AendernAsync(Guid id, MandatAendernRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        IOptions<AppOptions> options, CancellationToken ct)
    {
        var mandat = await db.Lastschriftmandate.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (mandat is null)
        {
            return Results.NotFound();
        }

        if (mandat.Status != MandatStatus.Aktiv)
        {
            return Konflikt("Ein widerrufenes Mandat lässt sich nicht mehr ändern.");
        }

        if (req.Unterschrieben is not { } unterschrieben || unterschrieben > zeit.Heute || unterschrieben < new DateOnly(2009, 11, 1))
        {
            return Ungueltig("unterschrieben", "Bitte das Datum der Unterschrift angeben (nicht in der Zukunft).");
        }

        var inhaber = (req.Kontoinhaber ?? "").Trim();
        if (inhaber.Length is 0 or > Lastschriftmandat.MaxKontoinhaber)
        {
            return Ungueltig("kontoinhaber", $"Bitte den Kontoinhaber angeben (höchstens {Lastschriftmandat.MaxKontoinhaber} Zeichen).");
        }

        if (Sepa.BicFehler(req.Bic) is { } bf)
        {
            return Ungueltig("bic", bf);
        }

        db.Entry(mandat).Property(x => x.Version).OriginalValue = req.Version;
        mandat.Unterschrieben = unterschrieben;
        mandat.Kontoinhaber = inhaber;
        mandat.Bic = Sepa.Normalisieren(req.Bic);
        mandat.Art = req.Art;
        var m = await db.Mitglieder.FirstAsync(x => x.Id == mandat.MitgliedId, ct);
        // Wird das Mandat dadurch unbrauchbar (z. B. Einmal-Mandat schon genutzt), gilt wieder Überweisung.
        if (m.Zahlungsweise == Zahlweg.Lastschrift && !mandat.Nutzbar(zeit.Heute))
        {
            m.Zahlungsweise = Zahlweg.Ueberweisung;
            await EntwuerfeAngleichenAsync(db, m.Id, Zahlweg.Ueberweisung, ct);
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return MitgliederModul.Konflikt();
        }

        return Results.Ok(await UebersichtVonAsync(db, m, user, zeit.Heute, options.Value, ct));
    }

    private static async Task<IResult> WiderrufAsync(Guid id, WiderrufRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        IOptions<AppOptions> options, CancellationToken ct)
    {
        var mandat = await db.Lastschriftmandate.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (mandat is null)
        {
            return Results.NotFound();
        }

        if (mandat.Status != MandatStatus.Aktiv)
        {
            return Konflikt("Das Mandat ist bereits widerrufen.");
        }

        var datum = req.Datum ?? zeit.Heute;
        var notiz = (req.Notiz ?? "").Trim();
        if (datum > zeit.Heute || datum < mandat.Unterschrieben || notiz.Length > Lastschriftmandat.MaxNotiz)
        {
            return Ungueltig("datum", "Das Datum des Widerrufs liegt zwischen Unterschrift und heute; die Notiz hat höchstens 500 Zeichen.");
        }

        mandat.Status = MandatStatus.Widerrufen;
        mandat.WiderrufenAm = datum;
        mandat.WiderrufNotiz = notiz;
        var m = await db.Mitglieder.FirstAsync(x => x.Id == mandat.MitgliedId, ct);
        var text = $"SEPA-Lastschriftmandat {mandat.Mandatsreferenz} widerrufen zum {datum.ToString("dd.MM.yyyy", De)}" + (notiz.Length > 0 ? $": {notiz}" : ".");
        if (m.Zahlungsweise == Zahlweg.Lastschrift)
        {
            m.Zahlungsweise = Zahlweg.Ueberweisung;
            var entwuerfe = await EntwuerfeAngleichenAsync(db, m.Id, Zahlweg.Ueberweisung, ct);
            text += " Zahlungsweise zurück auf Überweisung" + (entwuerfe > 0 ? $" ({entwuerfe} Rechnungsentwurf/-entwürfe angepasst)." : ".");
        }

        Historie.Eintragen(db, m.Id, zeit.Heute, EreignisArt.Beitrag, text, user.KontoId(), zeit.Jetzt);
        await db.SaveChangesAsync(ct);
        return Results.Ok(await UebersichtVonAsync(db, m, user, zeit.Heute, options.Value, ct));
    }

    /// <summary>Vollständige IBAN auf ausdrücklichen Wunsch – nur mit „Beiträge bearbeiten“, jedes Anzeigen steht im Protokoll.</summary>
    private static async Task<IResult> IbanAsync(Guid id, VereinDbContext db, GeheimnisSchutz schutz, CancellationToken ct)
    {
        var mandat = await db.Lastschriftmandate.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (mandat is null)
        {
            return Results.NotFound();
        }

        if (schutz.Lesen(GeheimnisSchutz.Iban, mandat.IbanGeschuetzt) is not { } iban)
        {
            return Konflikt("Die IBAN lässt sich nicht mehr entschlüsseln (Schlüssel der Datenverschlüsselung fehlen). Bitte das Mandat neu erfassen.");
        }

        var name = await db.Mitglieder.Where(x => x.Id == mandat.MitgliedId).Select(x => x.Mitgliedsnummer + " " + x.Vorname + " " + x.Nachname)
            .FirstOrDefaultAsync(ct);
        var eintrag = Protokollierung.Protokoll.Ereignis(db, ProtokollArt.Export, nameof(Lastschriftmandat), mandat.Id,
            $"Lastschriftmandat {mandat.Mandatsreferenz} {name}", $"Vollständige IBAN angezeigt ({mandat.IbanMaskiert})");
        eintrag.BezugTyp = nameof(Mitglied);
        eintrag.BezugId = mandat.MitgliedId;
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { Iban = Sepa.IbanFormatieren(iban) });
    }

    /// <summary>Erlaubte Formate des Scans an den ersten Bytes: PDF, JPEG, PNG.</summary>
    private static string? ScanFormat(ReadOnlySpan<byte> b) =>
        b.Length > 4 && b[..5].SequenceEqual("%PDF-"u8) ? "application/pdf" : Bild.Format(b) is "image/jpeg" or "image/png" ? Bild.Format(b) : null;

    /// <summary>Scan des unterschriebenen Mandats hochladen (ersetzt einen vorhandenen) – geprüft wie alle Uploads, in der Datenbank.</summary>
    private static async Task<IResult> ScanHochladenAsync(Guid id, HttpRequest request, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        IOptions<AppOptions> options, CancellationToken ct)
    {
        var mandat = await db.Lastschriftmandate.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (mandat is null)
        {
            return Results.NotFound();
        }

        if (!request.HasFormContentType)
        {
            return Ungueltig("datei", "Bitte den Scan als Datei-Upload (multipart/form-data) senden.");
        }

        IFormCollection form;
        try
        {
            form = await request.ReadFormAsync(ct);
        }
        catch (Exception e) when (e is InvalidDataException or BadHttpRequestException or IOException)
        {
            return Ungueltig("datei", $"Die Datei ließ sich nicht lesen (höchstens {Lastschriftmandat.MaxScanBytes / 1_000_000} MB).");
        }

        if (form.Files.Count != 1)
        {
            return Ungueltig("datei", "Bitte genau eine Datei wählen.");
        }

        var f = form.Files[0];
        var name = Path.GetFileName(f.FileName ?? "").Trim();
        name = name.Length == 0 ? "Mandat" : name.Length > Lastschriftmandat.MaxDateiname ? name[^Lastschriftmandat.MaxDateiname..] : name;
        if (f.Length is 0 or > Lastschriftmandat.MaxScanBytes)
        {
            return Ungueltig("datei", $"„{name}“ ist leer oder zu groß (höchstens {Lastschriftmandat.MaxScanBytes / 1_000_000} MB).");
        }

        byte[] daten;
        using (var ms = new MemoryStream((int)f.Length))
        {
            await f.CopyToAsync(ms, ct);
            daten = ms.ToArray();
        }

        if (ScanFormat(daten) is not { } mime)
        {
            return Ungueltig("datei", $"„{name}“: Bitte ein PDF oder ein Foto (JPEG, PNG) hochladen.");
        }

        var geprueft = Upload.Pruefen(daten, mime, name);
        if (geprueft.Daten is not { } sauber)
        {
            return Ungueltig("datei", geprueft.Fehler!);
        }

        mandat.ScanDaten = sauber;
        mandat.ScanMimeTyp = mime;
        mandat.ScanDateiname = name;
        await db.SaveChangesAsync(ct);
        var m = await db.Mitglieder.AsNoTracking().FirstAsync(x => x.Id == mandat.MitgliedId, ct);
        return Results.Ok(await UebersichtVonAsync(db, m, user, zeit.Heute, options.Value, ct));
    }

    private static async Task<IResult> ScanAsync(Guid id, HttpContext http, VereinDbContext db, CancellationToken ct)
    {
        var a = await db.Lastschriftmandate.AsNoTracking().Where(x => x.Id == id && x.ScanDaten != null)
            .Select(x => new { x.ScanDaten, x.ScanMimeTyp, x.ScanDateiname }).FirstOrDefaultAsync(ct);
        if (a is null)
        {
            return Results.NotFound();
        }

        http.Response.Headers.XContentTypeOptions = "nosniff";
        http.Response.Headers.ContentDisposition = new ContentDispositionHeaderValue("inline") { FileNameStar = a.ScanDateiname ?? "Mandat" }.ToString();
        return Results.File(a.ScanDaten!, a.ScanMimeTyp ?? "application/octet-stream");
    }

    // ---------- Liste „Lastschriften zum Einzug“ ----------

    public sealed record EinzugZeile(string Kontoinhaber, string Iban, string Bic, decimal Betrag, string Mandatsreferenz, DateOnly Unterschrieben,
        DateOnly Faellig, string Sequenz, string Verwendungszweck, int Mitgliedsnummer, Guid RechnungId = default, Guid MitgliedId = default,
        Guid MandatId = default, string Nummer = "", string Name = "");

    /// <summary>
    /// Versendete Lastschrift-Rechnungen mit offenem Betrag und Fälligkeit im Zeitraum (Vorgabe: bis in 14 Tagen) als CSV für die
    /// Erfassung im Online-Banking. Enthält die vollständigen IBANs – daher „Beiträge bearbeiten“ und Eintrag im Protokoll.
    /// </summary>
    private static async Task<IResult> EinzugCsvAsync(DateOnly? von, DateOnly? bis, VereinDbContext db, Vereinszeit zeit, GeheimnisSchutz schutz,
        CancellationToken ct)
    {
        var ende = bis ?? zeit.Heute.AddDays(14);
        var zeilen = await EinzugAsync(db, schutz, von, ende, ct);
        var sb = new StringBuilder("Kontoinhaber;IBAN;BIC;Betrag;Mandatsreferenz;Unterschrift;Fälligkeit;Sequenz;Verwendungszweck;Mitgliedsnummer\r\n");
        foreach (var z in zeilen)
        {
            sb.Append(string.Join(';', Csv(z.Kontoinhaber), z.Iban, z.Bic, z.Betrag.ToString("0.00", De), Csv(z.Mandatsreferenz),
                z.Unterschrieben.ToString("dd.MM.yyyy", De), z.Faellig.ToString("dd.MM.yyyy", De), z.Sequenz, Csv(z.Verwendungszweck),
                z.Mitgliedsnummer.ToString(CultureInfo.InvariantCulture))).Append("\r\n");
        }

        await Protokollierung.Protokoll.ExportAsync(db, "Lastschriften zum Einzug (CSV)",
            $"{zeilen.Count} Lastschriften über {zeilen.Sum(z => z.Betrag).ToString("#,##0.00 €", De)}, fällig {(von is { } v ? $"ab {v:dd.MM.yyyy} " : "")}bis {ende:dd.MM.yyyy}",
            ct);
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return Results.File(bytes, "text/csv; charset=utf-8", $"Lastschriften-bis-{ende:yyyy-MM-dd}.csv");
    }

    /// <summary>
    /// Fällige Lastschriften: versendete Rechnungen mit Zahlweg Lastschrift, aktivem Mandat und offenem Betrag, die in keinem (nicht
    /// stornierten) Lastschriftlauf stecken. Sequenz: einmaliges Mandat OOFF; sonst FRST, solange auf das Mandat noch kein Einzug gebucht
    /// wurde (auch keine von Hand erfasste Lastschrift-Zahlung), danach RCUR. Ohne <paramref name="schutz"/> bleibt die IBAN leer.
    /// </summary>
    public static async Task<List<EinzugZeile>> EinzugAsync(VereinDbContext db, GeheimnisSchutz? schutz, DateOnly? von, DateOnly bis, CancellationToken ct)
    {
        var roh = await (from r in db.Rechnungen.AsNoTracking()
                         join m in db.Lastschriftmandate.AsNoTracking() on r.MandatId equals m.Id
                         join mi in db.Mitglieder.AsNoTracking() on r.MitgliedId equals mi.Id
                         where r.Status == RechnungStatus.Versendet && r.Zahlweg == Zahlweg.Lastschrift && r.Faellig != null && r.Faellig <= bis
                             && (von == null || r.Faellig >= von) && m.Status == MandatStatus.Aktiv
                             && !db.EinzugPosten.Any(p => p.RechnungId == r.Id && db.Lastschrifteinzuege.Any(e => e.Id == p.EinzugId && e.Status != EinzugStatus.Storniert))
                         select new
                         {
                             r.Id, r.Nummer, Faellig = r.Faellig!.Value, MandatId = m.Id, m.Kontoinhaber, m.IbanGeschuetzt, m.Bic, m.Mandatsreferenz,
                             m.Unterschrieben, m.Art, m.ErsterEinzug, MitgliedId = mi.Id, mi.Mitgliedsnummer, Name = mi.Vorname + " " + mi.Nachname,
                             Offen = db.Sollbuchungen.Where(s => s.RechnungId == r.Id && !s.Storniert).Sum(s => (decimal?)s.Betrag) ?? 0,
                             Bezahlt = db.Zahlungen.Where(z => db.Sollbuchungen.Any(s => s.Id == z.SollbuchungId && s.RechnungId == r.Id && !s.Storniert))
                                 .Sum(z => (decimal?)z.Betrag) ?? 0,
                             VonHand = db.Zahlungen.Any(z => z.Quelle == Zahlungsquelle.Lastschrift && z.Betrag > 0 && z.EinzugPostenId == null
                                 && db.Sollbuchungen.Any(s => s.Id == z.SollbuchungId && db.Rechnungen.Any(r2 => r2.Id == s.RechnungId && r2.MandatId == m.Id))),
                         })
            .ToListAsync(ct);
        return roh.Where(x => x.Offen - x.Bezahlt > 0)
            .OrderBy(x => x.Faellig).ThenBy(x => x.Nummer, StringComparer.Ordinal)
            .Select(x => new EinzugZeile(x.Kontoinhaber, schutz is null ? "" : schutz.Lesen(GeheimnisSchutz.Iban, x.IbanGeschuetzt) ?? "(nicht lesbar)", x.Bic,
                x.Offen - x.Bezahlt, x.Mandatsreferenz, x.Unterschrieben, x.Faellig,
                (x.Art == MandatArt.Einmalig ? SequenzTyp.OOFF : x.ErsterEinzug is null && !x.VonHand ? SequenzTyp.FRST : SequenzTyp.RCUR).ToString(),
                $"Rechnung {x.Nummer} / Mitglied {x.Mitgliedsnummer}", x.Mitgliedsnummer, x.Id, x.MitgliedId, x.MandatId, x.Nummer!, x.Name))
            .ToList();
    }

    /// <summary>CSV-Feld: Formeln für Tabellenkalkulationen entschärfen, Trennzeichen und Anführungszeichen quoten.</summary>
    private static string Csv(string s)
    {
        if (s.Length > 0 && s[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            s = "'" + s;
        }

        return s.Contains(';', StringComparison.Ordinal) || s.Contains('"', StringComparison.Ordinal) || s.Contains('\n', StringComparison.Ordinal)
            ? $"\"{s.Replace("\"", "\"\"", StringComparison.Ordinal)}\""
            : s;
    }
}
