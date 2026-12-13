using System.Globalization;
using System.Net.Mail;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Verein.Api.Auth;
using Verein.Api.Dokumente;
using Verein.Api.Mitglieder;
using Verein.Api.Plattform;
using Verein.Core.Finanzen;
using Verein.Core.Mitglieder;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Beitraege;

/// <summary>
/// Rechnungen über offene Forderungen: Entwürfe je Mitglied erzeugen, prüfen (PDF-Vorschau), versenden – per Mail über
/// den Postausgang, ohne Mailadresse als Sammeldruck für die Post. Nummern werden erst beim Versand lückenlos vergeben.
/// </summary>
public static class Rechnungen
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    public sealed record Zeile(Guid Id, string? Nummer, int Jahr, RechnungArt Art, Guid MitgliedId, int Mitgliedsnummer, string Name, string Email,
        RechnungStatus Status, Versandweg Versandweg, int Positionen, decimal Betrag, DateTimeOffset? VersendetAm, MailStatus? MailStatus,
        Zahlweg Zahlweg = Zahlweg.Ueberweisung);

    public sealed record DetailDto(Guid Id, string? Nummer, int Jahr, RechnungArt Art, Guid MitgliedId, RechnungStatus Status, Versandweg Versandweg,
        RechnungInhalt Inhalt, decimal Summe, decimal Bezahlt, decimal Offen, string? GeprueftVon, DateTimeOffset? GeprueftAm,
        DateTimeOffset? VersendetAm, MailStatus? MailStatus, string? MailFehler, Zahlweg Zahlweg = Zahlweg.Ueberweisung, string? LastschriftHinweis = null,
        Lastschrifteinzuege.PostenKurz? Einzug = null);

    public sealed record ZahlwegRequest(Zahlweg Zahlweg);

    public sealed record EntwurfRequest(int Jahr, RechnungArt Art = RechnungArt.Beitrag);

    public sealed record EntwurfErgebnis(int Neu, int Ergaenzt, int Positionen);

    public sealed record PruefRequest(IReadOnlyList<Guid> Ids, bool Geprueft);

    public sealed record VersandRequest(IReadOnlyList<Guid>? Ids, bool AlleGeprueften, int? Max);

    public sealed record FuerRequest(Guid? MitgliedId, IReadOnlyList<Guid>? SollIds);

    public sealed record EntwurfKurz(Guid Id, int Jahr, RechnungArt Art, RechnungStatus Status, int Positionen, decimal Offen);

    public sealed record MeineRechnung(Guid Id, string Nummer, int Jahr, RechnungArt Art, DateOnly? Datum, decimal Betrag, Versandweg? Versandweg);

    public static void Map(RouteGroupBuilder group)
    {
        var r = group.MapGroup("/rechnungen");
        r.MapGet("/", ListeAsync).RequireRecht(Rechte.BeitraegeLesen);
        r.MapPost("/entwuerfe", EntwuerfeAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
        r.MapPost("/fuer", FuerAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
        r.MapGet("/mitglied/{id:guid}/entwuerfe", (Guid id, VereinDbContext db, CancellationToken ct) => EntwuerfeVonAsync(db, id, ct))
            .RequireRecht(Rechte.BeitraegeLesen);
        r.MapPost("/pruefen", PruefenAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
        r.MapPost("/versenden", VersendenAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
        r.MapGet("/druck", DruckAsync).RequireRecht(Rechte.BeitraegeLesen);
        r.MapGet("/{id:guid}", DetailAsync).RequireRecht(Rechte.BeitraegeLesen);
        r.MapGet("/{id:guid}/pdf", PdfAsync);
        r.MapDelete("/{id:guid}", LoeschenAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
        r.MapPut("/{id:guid}/zahlweg", ZahlwegAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
        r.MapGet("/mitglied/{id:guid}", MitgliedAsync);
    }

    /// <summary>Versendete Rechnungen eines Mitglieds: mit „Beiträge lesen“ jedes, sonst nur das eigene (auch für den KI-Assistenten).</summary>
    internal static async Task<IResult> MitgliedAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, CancellationToken ct) =>
        user.HatRecht(Rechte.BeitraegeLesen) || await db.Mitglieder.AnyAsync(m => m.Id == id && m.KontoId == user.KontoId(), ct)
            ? Results.Ok(await db.Rechnungen.AsNoTracking().Where(x => x.MitgliedId == id && x.Status == RechnungStatus.Versendet)
                .OrderByDescending(x => x.VersendetAm)
                .Select(x => new MeineRechnung(x.Id, x.Nummer!, x.Jahr, x.Art, x.Datum, x.Betrag, x.Versandweg)).ToListAsync(ct))
            : Results.NotFound();

    private static bool MailOk(string email) => !string.IsNullOrWhiteSpace(email) && MailAddress.TryCreate(email.Trim(), out _);

    /// <summary>
    /// Inhalt einer Rechnung: eingefroren ab Versand, sonst live aus den zugeordneten Forderungen. Bei Zahlweg Lastschrift mit nutzbarem
    /// Mandat enthält er die Vorabankündigung (Mandat, maskierte IBAN, Gläubiger-ID; Einzug frühestens nach 5 Tagen), sonst gilt Überweisung.
    /// </summary>
    public static async Task<RechnungInhalt> InhaltAsync(VereinDbContext db, Rechnung r, DateOnly heute, AppOptions o, CancellationToken ct,
        VereinsDaten? verein = null)
    {
        ArgumentNullException.ThrowIfNull(o);
        if (r.Inhalt is { } json)
        {
            return JsonSerializer.Deserialize<RechnungInhalt>(json)!;
        }

        verein ??= await Bankverbindung.VereinsDatenAsync(db, o, ct);

        var m = await db.Mitglieder.AsNoTracking().FirstAsync(x => x.Id == r.MitgliedId, ct);
        var positionen = await db.Sollbuchungen.AsNoTracking().Where(s => s.RechnungId == r.Id && !s.Storniert)
            .OrderBy(s => s.Herkunft).ThenBy(s => s.Id)
            .Select(s => new RechnungPosition(s.Zweck, s.Herkunft, s.Betrag, s.Zahlungen.Sum(z => z.Betrag)))
            .ToListAsync(ct);
        var datum = r.Datum ?? heute;
        var lastschrift = r.Zahlweg == Zahlweg.Lastschrift
            ? Lastschriftmandate.Angaben(await db.Lastschriftmandate.AsNoTracking()
                .FirstOrDefaultAsync(x => x.MitgliedId == r.MitgliedId && x.Status == MandatStatus.Aktiv, ct), datum, verein.GlaeubigerId)
            : null;
        var zahlweg = lastschrift is null ? Zahlweg.Ueberweisung : Zahlweg.Lastschrift;
        return new RechnungInhalt(r.Nummer, datum, r.Faellig ?? datum.AddDays(Lastschriftmandate.Ziel(zahlweg, o.ZahlungszielTage, verein.LastschriftVorlaufTage)), m.Mitgliedsnummer,
            m.AnzeigeName, m.Strasse, $"{m.Plz} {m.Ort}".Trim(), m.Email.Trim(), positionen, r.Art, zahlweg, lastschrift);
    }

    private static async Task<IResult> ListeAsync(string? status, int? jahr, string? suche, int? seite, RechnungArt? art, Zahlweg? zahlweg, VereinDbContext db,
        CancellationToken ct)
    {
        var a = art ?? RechnungArt.Beitrag;
        var q = db.Rechnungen.AsNoTracking().Where(x => x.Art == a);
        if (jahr is { } j)
        {
            q = q.Where(x => x.Jahr == j);
        }

        if (zahlweg is { } zw)
        {
            q = q.Where(x => x.Zahlweg == zw);
        }

        var zahlen = await q.GroupBy(x => x.Status).Select(g => new { g.Key, Anzahl = g.Count() }).ToListAsync(ct);
        if (Enum.TryParse<RechnungStatus>(status, true, out var s))
        {
            q = q.Where(x => x.Status == s);
        }

        var mq = MitgliederModul.Suchen(db.Mitglieder.AsNoTracking(), suche);
        var basis = q.Join(mq, x => x.MitgliedId, m => m.Id, (x, m) => new { x, m });
        var gesamt = await basis.CountAsync(ct);
        var p = Math.Max(1, seite ?? 1);
        var roh = await basis
            .OrderBy(y => y.x.Status == RechnungStatus.Versendet ? 1 : 0).ThenByDescending(y => y.x.Nummer).ThenBy(y => y.m.Nachname).ThenBy(y => y.m.Vorname)
            .Skip((p - 1) * 50).Take(50)
            .Select(y => new
            {
                y.x.Id, y.x.Nummer, y.x.Jahr, y.x.Art, MitgliedId = y.m.Id, y.m.Mitgliedsnummer, Name = y.m.Nachname + ", " + y.m.Vorname, y.m.Email,
                y.x.Status, y.x.Versandweg, y.x.VersendetAm, y.x.Betrag, y.x.Zahlweg,
                Positionen = db.Sollbuchungen.Count(b => b.RechnungId == y.x.Id && !b.Storniert),
                Offen = db.Sollbuchungen.Where(b => b.RechnungId == y.x.Id && !b.Storniert).Sum(b => b.Betrag)
                    - db.Zahlungen.Where(z => db.Sollbuchungen.Any(b => b.Id == z.SollbuchungId && b.RechnungId == y.x.Id && !b.Storniert)).Sum(z => z.Betrag),
                Mail = db.MailAusgang.Where(a => a.BezugId == y.x.Id).OrderByDescending(a => a.Id).Select(a => (MailStatus?)a.Status).FirstOrDefault(),
            })
            .ToListAsync(ct);
        var liste = roh.Select(y => new Zeile(y.Id, y.Nummer, y.Jahr, y.Art, y.MitgliedId, y.Mitgliedsnummer, y.Name, y.Email, y.Status,
                y.Versandweg ?? (MailOk(y.Email) ? Versandweg.Mail : Versandweg.Post), y.Positionen,
                y.Status == RechnungStatus.Versendet ? y.Betrag : y.Offen, y.VersendetAm, y.Mail, y.Zahlweg))
            .ToList();
        return Results.Ok(new
        {
            Eintraege = liste, Gesamt = gesamt, Seite = p, Seiten = Math.Max(1, (gesamt + 49) / 50),
            Zahlen = zahlen.ToDictionary(z => z.Key.ToString(), z => z.Anzahl),
        });
    }

    private static async Task<IResult> EntwuerfeAsync(EntwurfRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var e = await EntwuerfeErzeugenAsync(db, req.Jahr, req.Art, user.KontoId(), zeit.Jetzt, ct);
        await tx.CommitAsync(ct);
        return Results.Ok(e);
    }

    /// <summary>
    /// Entwürfe einer Rechnungsart je Mitglied aus den offenen Forderungen des Jahres (in einer offenen Transaktion
    /// aufrufen). Forderungen, die noch in einem unversendeten Entwurf der anderen Art stecken, werden umgehängt.
    /// </summary>
    public static async Task<EntwurfErgebnis> EntwuerfeErzeugenAsync(VereinDbContext db, int jahr, RechnungArt art, Guid kontoId,
        DateTimeOffset jetzt, CancellationToken ct, Guid? nurMitglied = null)
    {
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7312)", ct);
        Herkunft[] herkunft = art == RechnungArt.Liegeplatz
            ? [Herkunft.Liegeplatz, Herkunft.Winterlager]
            : [Herkunft.Beitrag, Herkunft.Arbeitsdienst, Herkunft.Sonstiges];
        var offen = await db.Sollbuchungen.Where(s => s.Jahr == jahr && !s.Storniert && herkunft.Contains(s.Herkunft)
                && (nurMitglied == null || s.MitgliedId == nurMitglied)
                && s.Betrag > s.Zahlungen.Sum(z => z.Betrag)
                && (s.RechnungId == null || db.Rechnungen.Any(r => r.Id == s.RechnungId && r.Status != RechnungStatus.Versendet && r.Art != art)))
            .ToListAsync(ct);
        var alteEntwuerfe = offen.Where(s => s.RechnungId != null).Select(s => s.RechnungId!.Value).Distinct().ToList();
        var mitglieder = offen.Select(s => s.MitgliedId).Distinct().ToList();
        var vorhandene = await db.Rechnungen.Where(r => r.Jahr == jahr && r.Art == art && r.Status != RechnungStatus.Versendet && mitglieder.Contains(r.MitgliedId))
            .ToDictionaryAsync(r => r.MitgliedId, ct);
        var zahlwege = await ZahlwegeAsync(db, mitglieder, ct);
        int neu = 0, ergaenzt = 0;
        foreach (var gruppe in offen.GroupBy(s => s.MitgliedId))
        {
            if (vorhandene.TryGetValue(gruppe.Key, out var r))
            {
                // Inhalt geändert: muss erneut geprüft werden.
                r.Status = RechnungStatus.Entwurf;
                r.GeprueftVon = null;
                r.GeprueftAm = null;
                ergaenzt++;
            }
            else
            {
                r = new Rechnung
                {
                    Jahr = jahr, Art = art, MitgliedId = gruppe.Key, Status = RechnungStatus.Entwurf, Erstellt = jetzt, ErstelltVon = kontoId,
                    Zahlweg = zahlwege.GetValueOrDefault(gruppe.Key),
                };
                db.Rechnungen.Add(r);
                neu++;
            }

            foreach (var s in gruppe)
            {
                s.RechnungId = r.Id;
            }
        }

        await db.SaveChangesAsync(ct);
        if (alteEntwuerfe.Count > 0)
        {
            // Entwürfe der anderen Art, die dadurch leer geworden sind, entfallen.
            await db.Rechnungen.Where(r => alteEntwuerfe.Contains(r.Id) && r.Status != RechnungStatus.Versendet
                    && !db.Sollbuchungen.Any(s => s.RechnungId == r.Id))
                .ExecuteDeleteAsync(ct);
        }

        return new EntwurfErgebnis(neu, ergaenzt, offen.Count);
    }

    /// <summary>Zahlungsweise je Mitglied – Vorgabe für neue Rechnungen (Beitragslauf, Liegeplatzabrechnung, Rechnung einzeln).</summary>
    public static async Task<Dictionary<Guid, Zahlweg>> ZahlwegeAsync(VereinDbContext db, IReadOnlyCollection<Guid> mitglieder, CancellationToken ct) =>
        await db.Mitglieder.AsNoTracking().Where(m => mitglieder.Contains(m.Id)).ToDictionaryAsync(m => m.Id, m => m.Zahlungsweise, ct);

    private static async Task<IReadOnlyList<EntwurfKurz>> EntwuerfeVonAsync(VereinDbContext db, Guid mitgliedId, CancellationToken ct) =>
        await db.Rechnungen.AsNoTracking().Where(r => r.MitgliedId == mitgliedId && r.Status != RechnungStatus.Versendet)
            .OrderBy(r => r.Jahr).ThenBy(r => r.Art)
            .Select(r => new EntwurfKurz(r.Id, r.Jahr, r.Art, r.Status,
                db.Sollbuchungen.Count(s => s.RechnungId == r.Id && !s.Storniert),
                db.Sollbuchungen.Where(s => s.RechnungId == r.Id && !s.Storniert).Sum(s => s.Betrag)
                    - db.Zahlungen.Where(z => db.Sollbuchungen.Any(s => s.Id == z.SollbuchungId && s.RechnungId == r.Id && !s.Storniert)).Sum(z => z.Betrag)))
            .ToListAsync(ct);

    /// <summary>
    /// Rechnung einzeln: für alle offenen, noch nicht abgerechneten Forderungen eines Mitglieds oder für ausgewählte
    /// Forderungen. Je Jahr und Rechnungsart ein Entwurf (ein vorhandener Entwurf wird ergänzt und muss neu geprüft werden).
    /// </summary>
    private static async Task<IResult> FuerAsync(FuerRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        if (req.MitgliedId is null && req.SollIds is not { Count: > 0 })
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["mitgliedId"] = ["Mitglied oder Forderungen angeben."] });
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7312)", ct);
        var ids = req.SollIds ?? [];
        var offen = await db.Sollbuchungen.Where(s => !s.Storniert && s.Herkunft != Herkunft.Mahngebuehr && s.Betrag > s.Zahlungen.Sum(z => z.Betrag)
                && (req.MitgliedId == null || s.MitgliedId == req.MitgliedId) && (ids.Count == 0 || ids.Contains(s.Id))
                && (s.RechnungId == null || db.Rechnungen.Any(r => r.Id == s.RechnungId && r.Status != RechnungStatus.Versendet)))
            .ToListAsync(ct);
        if (offen.Count == 0)
        {
            return Results.Problem("Keine offenen Forderungen ohne versendete Rechnung gefunden.", statusCode: StatusCodes.Status409Conflict);
        }

        var betroffen = new HashSet<Guid>();
        var zahlwege = await ZahlwegeAsync(db, offen.Select(s => s.MitgliedId).Distinct().ToList(), ct);
        int neu = 0, ergaenzt = 0;
        foreach (var gruppe in offen.GroupBy(s => (s.MitgliedId, s.Jahr, Art: RechnungInhalt.ArtFuer(s.Herkunft))))
        {
            var (mitglied, jahr, art) = gruppe.Key;
            var r = await db.Rechnungen.FirstOrDefaultAsync(x => x.MitgliedId == mitglied && x.Jahr == jahr && x.Art == art && x.Status != RechnungStatus.Versendet, ct);
            if (r is null)
            {
                r = new Rechnung
                {
                    Jahr = jahr, Art = art, MitgliedId = mitglied, Status = RechnungStatus.Entwurf, Erstellt = zeit.Jetzt, ErstelltVon = user.KontoId(),
                    Zahlweg = zahlwege.GetValueOrDefault(mitglied),
                };
                db.Rechnungen.Add(r);
                neu++;
            }
            else if (gruppe.Any(s => s.RechnungId != r.Id))
            {
                r.Status = RechnungStatus.Entwurf;
                r.GeprueftVon = null;
                r.GeprueftAm = null;
                ergaenzt++;
            }

            foreach (var s in gruppe)
            {
                s.RechnungId = r.Id;
            }

            betroffen.Add(r.Id);
        }

        await db.SaveChangesAsync(ct);
        // Entwürfe, aus denen Forderungen umgehängt wurden und die dadurch leer sind, entfallen.
        await db.Rechnungen.Where(r => r.Status != RechnungStatus.Versendet && !betroffen.Contains(r.Id)
                && (req.MitgliedId == null || r.MitgliedId == req.MitgliedId) && !db.Sollbuchungen.Any(s => s.RechnungId == r.Id))
            .ExecuteDeleteAsync(ct);
        await tx.CommitAsync(ct);
        return Results.Ok(new { Neu = neu, Ergaenzt = ergaenzt, Ids = betroffen });
    }

    private static async Task<IResult> DetailAsync(Guid id, VereinDbContext db, Vereinszeit zeit, IOptions<AppOptions> options, CancellationToken ct)
    {
        var r = await db.Rechnungen.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (r is null)
        {
            return Results.NotFound();
        }

        var verein = await Bankverbindung.VereinsDatenAsync(db, options.Value, ct);
        var inhalt = await InhaltAsync(db, r, zeit.Heute, options.Value, ct, verein);
        var pruefer = r.GeprueftVon is { } g ? await db.Konten.Where(k => k.Id == g).Select(k => k.Name).FirstOrDefaultAsync(ct) : null;
        var mail = await db.MailAusgang.AsNoTracking().Where(a => a.BezugId == id).OrderByDescending(a => a.Id)
            .Select(a => new { a.Status, a.Fehler }).FirstOrDefaultAsync(ct);
        return Results.Ok(new DetailDto(r.Id, r.Nummer, r.Jahr, r.Art, r.MitgliedId, r.Status,
            r.Versandweg ?? (MailOk(inhalt.Email) ? Versandweg.Mail : Versandweg.Post), inhalt, inhalt.Summe, inhalt.Bezahlt, inhalt.Offen,
            pruefer, r.GeprueftAm, r.VersendetAm, mail?.Status, mail?.Fehler, r.Zahlweg,
            r.Status != RechnungStatus.Versendet && r.Zahlweg == Zahlweg.Lastschrift && inhalt.Lastschrift is null
                ? $"{Lastschriftmandate.LastschriftHindernis(await Lastschriftmandate.AktivesMandatAsync(db, r.MitgliedId, ct), zeit.Heute, verein.GlaeubigerId)} "
                  + "Beim Versand geht die Rechnung als Überweisung hinaus."
                : null, await Lastschrifteinzuege.PostenZuRechnungAsync(db, r.Id, ct)));
    }

    private static async Task<IResult> PdfAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, IOptions<AppOptions> options, CancellationToken ct)
    {
        var r = await db.Rechnungen.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        var eigene = r is not null && r.Status == RechnungStatus.Versendet
            && await db.Mitglieder.AnyAsync(m => m.Id == r.MitgliedId && m.KontoId == user.KontoId(), ct);
        if (r is null || (!user.HatRecht(Rechte.BeitraegeLesen) && !eigene))
        {
            return Results.NotFound();
        }

        if (r.Pdf is { } archiv)
        {
            return Results.File(archiv, "application/pdf", $"Rechnung-{r.Nummer}.pdf");
        }

        var verein = await Bankverbindung.VereinsDatenAsync(db, options.Value, ct);
        var inhalt = await InhaltAsync(db, r, zeit.Heute, options.Value, ct, verein);
        return Results.File(RechnungPdf.Erzeugen(inhalt, r.Jahr, verein), "application/pdf", "Rechnung-Entwurf.pdf");
    }

    private static async Task<IResult> PruefenAsync(PruefRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var ids = req.Ids ?? [];
        var anzahl = req.Geprueft
            ? await db.Rechnungen.Where(r => ids.Contains(r.Id) && r.Status == RechnungStatus.Entwurf)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, RechnungStatus.Geprueft)
                    .SetProperty(r => r.GeprueftVon, user.KontoId()).SetProperty(r => r.GeprueftAm, zeit.Jetzt), ct)
            : await db.Rechnungen.Where(r => ids.Contains(r.Id) && r.Status == RechnungStatus.Geprueft)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, RechnungStatus.Entwurf)
                    .SetProperty(r => r.GeprueftVon, (Guid?)null).SetProperty(r => r.GeprueftAm, (DateTimeOffset?)null), ct);
        return Results.Ok(new { Anzahl = anzahl });
    }

    private static async Task<IResult> LoeschenAsync(Guid id, VereinDbContext db, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var r = await db.Rechnungen.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (r is null)
        {
            return Results.NotFound();
        }

        if (r.Status == RechnungStatus.Versendet)
        {
            return Results.Problem("Versendete Rechnungen bleiben erhalten (lückenlose Nummern). Bitte die Forderung stornieren.",
                statusCode: StatusCodes.Status409Conflict);
        }

        await db.Sollbuchungen.Where(s => s.RechnungId == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.RechnungId, (Guid?)null), ct);
        db.Rechnungen.Remove(r);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.NoContent();
    }

    /// <summary>Zahlweg einer noch nicht versendeten Rechnung ändern (Lastschrift nur mit nutzbarem Mandat); danach erneut prüfen.</summary>
    private static async Task<IResult> ZahlwegAsync(Guid id, ZahlwegRequest req, VereinDbContext db, Vereinszeit zeit, IOptions<AppOptions> options,
        CancellationToken ct)
    {
        var r = await db.Rechnungen.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (r is null)
        {
            return Results.NotFound();
        }

        if (r.Status == RechnungStatus.Versendet)
        {
            return Results.Problem("Die Rechnung ist versendet – ihr Zahlweg steht fest.", statusCode: StatusCodes.Status409Conflict);
        }

        if (req.Zahlweg == Zahlweg.Lastschrift
            && Lastschriftmandate.LastschriftHindernis(await Lastschriftmandate.AktivesMandatAsync(db, r.MitgliedId, ct), zeit.Heute,
                await Bankverbindung.GlaeubigerIdAsync(db, options.Value, ct)) is { } hindernis)
        {
            return Results.Problem(hindernis, statusCode: StatusCodes.Status409Conflict);
        }

        if (r.Zahlweg != req.Zahlweg)
        {
            r.Zahlweg = req.Zahlweg;
            r.Status = RechnungStatus.Entwurf;
            r.GeprueftVon = null;
            r.GeprueftAm = null;
            await db.SaveChangesAsync(ct);
        }

        return Results.NoContent();
    }

    /// <summary>
    /// Versand: je Rechnung eine Transaktion – Nummer aus dem Nummernkreis (Zeilensperre), Inhalt einfrieren, PDF
    /// archivieren, Mail mit Anhang in den Postausgang bzw. Versandweg Post. Bereits voll bezahlte Entwürfe entfallen.
    /// </summary>
    private static async Task<IResult> VersendenAsync(VersandRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        IOptions<AppOptions> options, CancellationToken ct)
    {
        var o = options.Value;
        var verein = await Bankverbindung.VereinsDatenAsync(db, o, ct);
        var q = db.Rechnungen.Where(r => r.Status != RechnungStatus.Versendet);
        q = req.Ids is { Count: > 0 } ids ? q.Where(r => ids.Contains(r.Id)) : req.AlleGeprueften ? q.Where(r => r.Status == RechnungStatus.Geprueft) : q.Where(_ => false);
        var kandidaten = await q.OrderBy(r => r.Id).Select(r => r.Id).Take(Math.Clamp(req.Max ?? 500, 1, 500)).ToListAsync(ct);
        int perMail = 0, perPost = 0, entfallen = 0, ohneMandat = 0;
        var post = new List<Guid>();

        foreach (var id in kandidaten)
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var r = await db.Rechnungen.FromSql($"SELECT *, xmin FROM finanzen.rechnungen WHERE id = {id} FOR UPDATE").FirstOrDefaultAsync(ct);
            if (r is null || r.Status == RechnungStatus.Versendet)
            {
                continue;
            }

            var heute = zeit.Heute;
            var vorlaeufig = await InhaltAsync(db, r, heute, o, ct, verein);
            if (vorlaeufig.Positionen.Count == 0 || vorlaeufig.Offen <= 0)
            {
                await db.Sollbuchungen.Where(s => s.RechnungId == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.RechnungId, (Guid?)null), ct);
                db.Rechnungen.Remove(r);
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                entfallen++;
                continue;
            }

            await db.Database.ExecuteSqlAsync($"INSERT INTO finanzen.nummernkreise (jahr, letzte) VALUES ({heute.Year}, 0) ON CONFLICT DO NOTHING", ct);
            var nr = await db.Database.SqlQuery<int>($"UPDATE finanzen.nummernkreise SET letzte = letzte + 1 WHERE jahr = {heute.Year} RETURNING letzte AS \"Value\"")
                .ToListAsync(ct);
            r.Nummer = $"{heute.Year}-{nr[0]:00000}";
            r.Datum = heute;
            if (r.Zahlweg == Zahlweg.Lastschrift && vorlaeufig.Lastschrift is null)
            {
                // Kein nutzbares Mandat (widerrufen, verfallen, verbraucht) oder keine gültige Gläubiger-ID: als Überweisung versenden.
                r.Zahlweg = Zahlweg.Ueberweisung;
                ohneMandat++;
            }

            r.Faellig = heute.AddDays(Lastschriftmandate.Ziel(r.Zahlweg, o.ZahlungszielTage, verein.LastschriftVorlaufTage));
            if (r.Zahlweg == Zahlweg.Lastschrift && await Lastschriftmandate.AktivesMandatAsync(db, r.MitgliedId, ct) is { } mandat)
            {
                // Vorabankündigung: Einzug zur Fälligkeit; das Mandat gilt damit als genutzt (36-Monats-Frist beginnt neu).
                r.MandatId = mandat.Id;
                mandat.ErsteNutzung ??= r.Faellig;
                mandat.LetzteNutzung = r.Faellig;
            }

            var inhalt = vorlaeufig with { Nummer = r.Nummer, Datum = heute, Faellig = r.Faellig.Value };
            r.Inhalt = JsonSerializer.Serialize(inhalt);
            r.Pdf = RechnungPdf.Erzeugen(inhalt, r.Jahr, verein);
            r.Betrag = inhalt.Offen;
            r.Status = RechnungStatus.Versendet;
            r.VersendetAm = zeit.Jetzt;
            r.Versandweg = MailOk(inhalt.Email) ? Versandweg.Mail : Versandweg.Post;
            if (r.Versandweg == Versandweg.Mail)
            {
                Postausgang.Einreihen(db, inhalt.Email, inhalt.Name, $"{inhalt.Titel(r.Jahr)} – Nr. {r.Nummer}", MailText(inhalt, r.Jahr, o, verein),
                    "rechnung", zeit.Jetzt, r.Id, new MailAnhang { Dateiname = $"Rechnung-{r.Nummer}.pdf", Inhalt = r.Pdf });
                perMail++;
            }
            else
            {
                post.Add(r.Id);
                perPost++;
            }

            Historie.Eintragen(db, r.MitgliedId, heute, r.Art == RechnungArt.Liegeplatz ? EreignisArt.Liegeplatz : EreignisArt.Beitrag,
                $"{inhalt.Titel(r.Jahr)} {r.Nummer} über {Historie.Euro(inhalt.Offen)} {(r.Versandweg == Versandweg.Mail ? "per E-Mail" : "per Post")} versendet"
                + (inhalt.Lastschrift is { } ls ? $" (SEPA-Lastschrift, Einzug am {inhalt.Faellig.ToString("dd.MM.yyyy", De)}, Mandat {ls.Mandatsreferenz})." : "."),
                user.KontoId(), zeit.Jetzt);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }

        return Results.Ok(new { PerMail = perMail, PerPost = perPost, Entfallen = entfallen, Post = post, OhneMandat = ohneMandat });
    }

    /// <summary>Mailtext zur Rechnung; bei Lastschrift mit der Vorabankündigung statt der Bitte um Überweisung.</summary>
    internal static string MailText(RechnungInhalt r, int jahr, AppOptions o, VereinsDaten? verein = null) => MailText(r, jahr, o.BasisUrl, verein ?? o.Verein);

    private static string MailText(RechnungInhalt r, int jahr, string basisUrl, VereinsDaten v) =>
        $"""
        Hallo {r.Name},

        anbei erhältst du die {r.Titel(jahr)} (Nr. {r.Nummer}) über {r.Offen.ToString("#,##0.00 €", De)}{(r.Lastschrift is null ? $", zahlbar bis zum {r.Faellig.ToString("dd.MM.yyyy", De)}" : "")}.

        {(r.Lastschrift is null ? $"Bankverbindung: IBAN {v.Iban}, BIC {v.Bic} ({v.Bank})" : RechnungPdf.Zahlungshinweis(r))}
        Verwendungszweck: {r.Nummer} / Mitglied {r.Mitgliedsnummer}

        Deine Beiträge und Rechnungen findest du auch in der Vereinsverwaltung:
        {basisUrl.TrimEnd('/')}/profil?tab=beitraege

        Mit seglerischen Grüßen
        Kassenwart, {v.Name}
        """;

    /// <summary>Sammeldruck der per Post zu versendenden Rechnungen (aus dem eingefrorenen Inhalt).</summary>
    private static async Task<IResult> DruckAsync([Microsoft.AspNetCore.Mvc.FromQuery] Guid[]? ids, int? jahr, RechnungArt? art, VereinDbContext db,
        IOptions<AppOptions> options, CancellationToken ct)
    {
        var q = db.Rechnungen.AsNoTracking().Where(r => r.Status == RechnungStatus.Versendet && r.Versandweg == Versandweg.Post && r.Inhalt != null);
        q = ids is { Length: > 0 } ? q.Where(r => ids.Contains(r.Id)) : jahr is { } j ? q.Where(r => r.Jahr == j && r.Art == (art ?? RechnungArt.Beitrag)) : q;
        var liste = await q.OrderBy(r => r.Nummer).Select(r => new { r.Jahr, r.Inhalt }).Take(1000).ToListAsync(ct);
        if (liste.Count == 0)
        {
            return Results.NotFound();
        }

        var pdf = RechnungPdf.Sammeldruck(liste.Select(r => (JsonSerializer.Deserialize<RechnungInhalt>(r.Inhalt!)!, r.Jahr)),
            await Bankverbindung.VereinsDatenAsync(db, options.Value, ct));
        await Protokollierung.Protokoll.ExportAsync(db, "Rechnungen Postversand (PDF)", $"{liste.Count} Rechnungen", ct);
        return Results.File(pdf, "application/pdf", $"Rechnungen-Postversand-{liste.Count}.pdf");
    }
}
