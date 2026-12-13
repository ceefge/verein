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
/// Mahnwesen: Der Mahnlauf schlägt für überfällige Forderungen je Mitglied eine Mahnung der
/// nächsten Stufe vor (Zahlungserinnerung → 1. Mahnung → 2. Mahnung, mit Karenz und Mindestabstand). Vorschläge – auch
/// einzeln am Mitglied oder an der Forderung erzeugt – werden geprüft und versendet wie Rechnungen (Mail mit PDF bzw.
/// Sammeldruck für die Post); beim Versand entsteht die Mahngebühr als eigene Forderung.
/// </summary>
public static class Mahnwesen
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    public sealed record Vorschlag(Guid MitgliedId, int Mitgliedsnummer, string Name, int Stufe, int Positionen, decimal Offen, decimal Gebuehr);

    public sealed record LaufRequest(bool Speichern);

    public sealed record LaufErgebnis(IReadOnlyList<Vorschlag> Vorschlaege, int Erzeugt);

    public sealed record ErzeugenRequest(Guid? MitgliedId, IReadOnlyList<Guid>? SollIds);

    public sealed record Zeile(Guid Id, Guid MitgliedId, int Mitgliedsnummer, string Name, int Stufe, MahnStatus Status, Versandweg Versandweg,
        int Positionen, decimal Betrag, DateOnly? Datum, DateOnly? Frist, MailStatus? MailStatus);

    public sealed record DetailDto(Guid Id, Guid MitgliedId, int Stufe, MahnStatus Status, Versandweg Versandweg, MahnInhalt Inhalt,
        string? GeprueftVon, DateTimeOffset? GeprueftAm, DateTimeOffset? VersendetAm, MailStatus? MailStatus, string? MailFehler);

    public sealed record PruefRequest(IReadOnlyList<Guid> Ids, bool Geprueft);

    public sealed record VersandRequest(IReadOnlyList<Guid>? Ids, bool AlleGeprueften, int? Max);

    public sealed record EinstellungenDto(int KarenzTage, int AbstandTage, int FristTage, IReadOnlyList<decimal> Gebuehren, IReadOnlyList<string> Texte,
        IReadOnlyList<string> StandardTexte, string? GeaendertVon, DateTimeOffset? GeaendertAm);

    public sealed record EinstellungenRequest(int KarenzTage, int AbstandTage, int FristTage, IReadOnlyList<decimal> Gebuehren, IReadOnlyList<string?> Texte);

    /// <summary>Gültige Regeln: gepflegte Einstellung, sonst die Vorgaben aus der Konfiguration.</summary>
    public static async Task<MahnOptions> LadenAsync(VereinDbContext db, AppOptions o, CancellationToken ct)
    {
        var e = await db.MahnEinstellungen.AsNoTracking().FirstOrDefaultAsync(x => x.Id == MahnEinstellung.EinzigeId, ct);
        return e is null
            ? o.Mahnwesen
            : new MahnOptions
            {
                KarenzTage = e.KarenzTage, AbstandTage = e.AbstandTage, FristTage = e.FristTage,
                Gebuehren = [e.Gebuehr1, e.Gebuehr2, e.Gebuehr3], Texte = [e.Text1, e.Text2, e.Text3],
            };
    }

    private static async Task<IResult> EinstellungenAsync(VereinDbContext db, IOptions<AppOptions> options, CancellationToken ct)
    {
        var r = await LadenAsync(db, options.Value, ct);
        var e = await db.MahnEinstellungen.AsNoTracking().FirstOrDefaultAsync(x => x.Id == MahnEinstellung.EinzigeId, ct);
        var von = e?.GeaendertVon is { } k ? await db.Konten.Where(x => x.Id == k).Select(x => x.Name).FirstOrDefaultAsync(ct) : null;
        return Results.Ok(new EinstellungenDto(r.KarenzTage, r.AbstandTage, r.FristTage,
            [.. Enumerable.Range(1, Mahnung.MaxStufe).Select(r.Gebuehr)],
            [.. Enumerable.Range(0, Mahnung.MaxStufe).Select(i => i < r.Texte.Length ? r.Texte[i].Trim() : "")],
            [.. Enumerable.Range(1, Mahnung.MaxStufe).Select(MahnOptions.StandardText)], von, e?.GeaendertAm));
    }

    private static async Task<IResult> EinstellungenSpeichernAsync(EinstellungenRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        IOptions<AppOptions> options, CancellationToken ct)
    {
        var fehler = new Dictionary<string, string[]>();
        if (req.KarenzTage is < 0 or > 365) fehler["karenzTage"] = ["0 bis 365 Tage."];
        if (req.AbstandTage is < 1 or > 365) fehler["abstandTage"] = ["1 bis 365 Tage."];
        if (req.FristTage is < 1 or > 365) fehler["fristTage"] = ["1 bis 365 Tage."];
        if (req.Gebuehren is not { Count: Mahnung.MaxStufe } || req.Gebuehren.Any(g => g is < 0 or > 1000)) fehler["gebuehren"] = ["Je Stufe 0 bis 1.000 €."];
        if (req.Texte is not { Count: Mahnung.MaxStufe } || req.Texte.Any(t => (t?.Length ?? 0) > 2000)) fehler["texte"] = ["Je Stufe höchstens 2.000 Zeichen."];
        if (fehler.Count > 0)
        {
            return Results.ValidationProblem(fehler);
        }

        var e = await db.MahnEinstellungen.FirstOrDefaultAsync(x => x.Id == MahnEinstellung.EinzigeId, ct);
        if (e is null)
        {
            e = new MahnEinstellung();
            db.MahnEinstellungen.Add(e);
        }

        // Ein unveränderter Standardtext wird nicht gespeichert, damit spätere Verbesserungen am Standard ankommen.
        string Text(int i) => req.Texte[i]?.Trim() is { Length: > 0 } t && t != MahnOptions.StandardText(i + 1) ? t : "";
        e.KarenzTage = req.KarenzTage;
        e.AbstandTage = req.AbstandTage;
        e.FristTage = req.FristTage;
        (e.Gebuehr1, e.Gebuehr2, e.Gebuehr3) = (Math.Round(req.Gebuehren[0], 2), Math.Round(req.Gebuehren[1], 2), Math.Round(req.Gebuehren[2], 2));
        (e.Text1, e.Text2, e.Text3) = (Text(0), Text(1), Text(2));
        e.GeaendertVon = user.KontoId();
        e.GeaendertAm = zeit.Jetzt;
        await db.SaveChangesAsync(ct);
        return await EinstellungenAsync(db, options, ct);
    }

    public static void Map(RouteGroupBuilder group)
    {
        var g = group.MapGroup("/mahnungen");
        g.MapGet("/", ListeAsync).RequireRecht(Rechte.BeitraegeLesen);
        g.MapGet("/einstellungen", EinstellungenAsync).RequireRecht(Rechte.BeitraegeLesen);
        g.MapPut("/einstellungen", EinstellungenSpeichernAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
        g.MapPost("/lauf", LaufAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
        g.MapPost("/erzeugen", ErzeugenAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
        g.MapPost("/pruefen", PruefenAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
        g.MapPost("/versenden", VersendenAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
        g.MapGet("/druck", DruckAsync).RequireRecht(Rechte.BeitraegeLesen);
        g.MapGet("/mitglied/{id:guid}", MitgliedAsync);
        g.MapGet("/{id:guid}", DetailAsync).RequireRecht(Rechte.BeitraegeLesen);
        g.MapGet("/{id:guid}/pdf", PdfAsync);
        g.MapDelete("/{id:guid}", LoeschenAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
    }

    private static bool MailOk(string email) => !string.IsNullOrWhiteSpace(email) && MailAddress.TryCreate(email.Trim(), out _);

    internal sealed record Kandidat(Guid SollId, Guid MitgliedId, bool Gebuehr, DateOnly Faellig, decimal Offen);

    /// <summary>
    /// Mahnbare Posten: offen, nicht storniert, aus versendeter Rechnung oder ganz ohne Rechnung (z. B. Beitrag laut
    /// Beitragsordnung; Posten in unversendeten Rechnungsentwürfen nicht), nicht schon in einer
    /// unversendeten Mahnung. Automatisch erst nach Karenz bzw. Mindestabstand zur letzten Stufe; von Hand, sobald die
    /// Fälligkeit bzw. die letzte Mahnfrist verstrichen ist. Ergebnis je Mitglied mit der nächsten Stufe.
    /// </summary>
    internal static async Task<List<(Guid MitgliedId, int Stufe, List<Kandidat> Posten)>> KandidatenAsync(VereinDbContext db, DateOnly heute,
        MahnOptions o, bool vonHand, Guid? nurMitglied, IReadOnlyCollection<Guid>? nurSoll, CancellationToken ct)
    {
        var grenze = vonHand ? heute : heute.AddDays(-o.KarenzTage);
        var roh = await db.Sollbuchungen.AsNoTracking()
            .Where(s => !s.Storniert && s.Betrag > s.Zahlungen.Sum(z => z.Betrag)
                && (nurMitglied == null || s.MitgliedId == nurMitglied)
                && (s.RechnungId == null || db.Rechnungen.Any(r => r.Id == s.RechnungId && r.Status == RechnungStatus.Versendet))
                && !db.MahnPositionen.Any(p => p.SollbuchungId == s.Id && db.Mahnungen.Any(m => m.Id == p.MahnungId && m.Status != MahnStatus.Versendet)))
            .Select(s => new
            {
                s.Id, s.MitgliedId, s.Herkunft, s.Betrag, Bezahlt = s.Zahlungen.Sum(z => z.Betrag),
                Faellig = db.Rechnungen.Where(r => r.Id == s.RechnungId).Select(r => r.Faellig).FirstOrDefault() ?? s.Faellig,
            })
            .ToListAsync(ct);
        if (nurSoll is { Count: > 0 })
        {
            roh = roh.Where(x => nurSoll.Contains(x.Id)).ToList();
        }

        var ids = roh.Select(x => x.Id).ToList();
        var verlauf = (await db.MahnPositionen.AsNoTracking().Where(p => ids.Contains(p.SollbuchungId))
                .Join(db.Mahnungen.Where(m => m.Status == MahnStatus.Versendet), p => p.MahnungId, m => m.Id, (p, m) => new { p.SollbuchungId, m.Stufe, m.Datum, m.Frist })
                .ToListAsync(ct))
            .GroupBy(x => x.SollbuchungId)
            .ToDictionary(x => x.Key, x => (Stufe: x.Max(y => y.Stufe), Datum: x.Max(y => y.Datum), Frist: x.Max(y => y.Frist)));

        var ergebnis = new List<(Guid, int, List<Kandidat>)>();
        foreach (var m in roh.GroupBy(x => x.MitgliedId))
        {
            var posten = new List<Kandidat>();
            var stufe = 0;
            foreach (var s in m)
            {
                var gebuehr = s.Herkunft == Herkunft.Mahngebuehr;
                verlauf.TryGetValue(s.Id, out var v);
                var reif = v.Stufe == 0
                    ? s.Faellig < grenze
                    : v.Stufe < Mahnung.MaxStufe && (vonHand ? v.Frist < heute : v.Datum is { } d && d.AddDays(o.AbstandTage) <= heute);
                if (gebuehr ? s.Faellig < heute : reif)
                {
                    posten.Add(new Kandidat(s.Id, s.MitgliedId, gebuehr, s.Faellig, s.Betrag - s.Bezahlt));
                    if (!gebuehr)
                    {
                        stufe = Math.Max(stufe, v.Stufe);
                    }
                }
            }

            // Offene Mahngebühren allein lösen keine Mahnung aus, sie laufen nur mit.
            if (posten.Any(p => !p.Gebuehr))
            {
                ergebnis.Add((m.Key, Math.Min(Mahnung.MaxStufe, stufe + 1), posten));
            }
        }

        return ergebnis;
    }

    private static async Task<int> AnlegenAsync(VereinDbContext db, List<(Guid MitgliedId, int Stufe, List<Kandidat> Posten)> liste, Guid kontoId,
        DateTimeOffset jetzt, CancellationToken ct)
    {
        foreach (var (mitglied, stufe, posten) in liste)
        {
            var m = new Mahnung { MitgliedId = mitglied, Stufe = stufe, Status = MahnStatus.Vorschlag, Erstellt = jetzt, ErstelltVon = kontoId };
            m.Positionen.AddRange(posten.Select(p => new MahnPosition { MahnungId = m.Id, SollbuchungId = p.SollId }));
            db.Mahnungen.Add(m);
        }

        await db.SaveChangesAsync(ct);
        return liste.Count;
    }

    private static async Task<IResult> LaufAsync(LaufRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, IOptions<AppOptions> options,
        CancellationToken ct)
    {
        var o = await LadenAsync(db, options.Value, ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7313)", ct);
        var liste = await KandidatenAsync(db, zeit.Heute, o, false, null, null, ct);
        var namen = await NamenAsync(db, liste.Select(x => x.MitgliedId), ct);
        var vorschlaege = liste.Select(x => new Vorschlag(x.MitgliedId, namen[x.MitgliedId].Nr, namen[x.MitgliedId].Name, x.Stufe, x.Posten.Count,
                x.Posten.Sum(p => p.Offen), o.Gebuehr(x.Stufe)))
            .OrderByDescending(v => v.Stufe).ThenBy(v => v.Name).ToList();
        var erzeugt = req.Speichern ? await AnlegenAsync(db, liste, user.KontoId(), zeit.Jetzt, ct) : 0;
        await tx.CommitAsync(ct);
        return Results.Ok(new LaufErgebnis(vorschlaege, erzeugt));
    }

    private static async Task<Dictionary<Guid, (int Nr, string Name)>> NamenAsync(VereinDbContext db, IEnumerable<Guid> ids, CancellationToken ct)
    {
        var liste = ids.Distinct().ToList();
        return await db.Mitglieder.AsNoTracking().Where(m => liste.Contains(m.Id))
            .ToDictionaryAsync(m => m.Id, m => (m.Mitgliedsnummer, m.Nachname + ", " + m.Vorname), ct);
    }

    /// <summary>Von Hand: Mahnung für ein Mitglied (alle überfälligen Posten) oder für ausgewählte Forderungen.</summary>
    private static async Task<IResult> ErzeugenAsync(ErzeugenRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        IOptions<AppOptions> options, CancellationToken ct)
    {
        if (req.MitgliedId is null && req.SollIds is not { Count: > 0 })
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["mitgliedId"] = ["Mitglied oder Forderungen angeben."] });
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7313)", ct);
        var liste = await KandidatenAsync(db, zeit.Heute, await LadenAsync(db, options.Value, ct), true, req.MitgliedId, req.SollIds, ct);
        if (liste.Count == 0)
        {
            var offen = req.MitgliedId is { } mid
                ? await db.Mahnungen.Where(m => m.MitgliedId == mid && m.Status != MahnStatus.Versendet).Select(m => (Guid?)m.Id).FirstOrDefaultAsync(ct)
                : await db.MahnPositionen.Where(p => req.SollIds!.Contains(p.SollbuchungId)
                        && db.Mahnungen.Any(m => m.Id == p.MahnungId && m.Status != MahnStatus.Versendet))
                    .Select(p => (Guid?)p.MahnungId).FirstOrDefaultAsync(ct);
            return Results.Problem(offen is not null
                    ? "Es gibt bereits eine noch nicht versendete Mahnung – bitte diese prüfen und versenden."
                    : "Nichts zu mahnen: Gemahnt werden offene Posten (nicht aus unversendeten Rechnungsentwürfen), deren Fälligkeit bzw. letzte Mahnfrist verstrichen ist "
                        + $"(höchstens {Mahnung.MaxStufe} Stufen).",
                statusCode: StatusCodes.Status409Conflict, extensions: new Dictionary<string, object?> { ["mahnungId"] = offen });
        }

        await AnlegenAsync(db, liste, user.KontoId(), zeit.Jetzt, ct);
        await tx.CommitAsync(ct);
        var ids = await db.Mahnungen.Where(m => m.Status == MahnStatus.Vorschlag && liste.Select(x => x.MitgliedId).Contains(m.MitgliedId))
            .OrderByDescending(m => m.Id).Select(m => m.Id).Take(liste.Count).ToListAsync(ct);
        return Results.Ok(new { Anzahl = liste.Count, Ids = ids, Stufe = liste.Max(x => x.Stufe) });
    }

    /// <summary>Inhalt: eingefroren ab Versand, sonst live (heutiges Datum, Frist, Gebühr der Stufe).</summary>
    public static async Task<MahnInhalt> InhaltAsync(VereinDbContext db, Mahnung m, DateOnly heute, MahnOptions o, CancellationToken ct)
    {
        if (m.Inhalt is { } json)
        {
            return JsonSerializer.Deserialize<MahnInhalt>(json)!;
        }

        var mitglied = await db.Mitglieder.AsNoTracking().FirstAsync(x => x.Id == m.MitgliedId, ct);
        var zeilen = await db.MahnPositionen.AsNoTracking().Where(p => p.MahnungId == m.Id)
            .Join(db.Sollbuchungen.Where(s => !s.Storniert), p => p.SollbuchungId, s => s.Id, (p, s) => s)
            .OrderBy(s => s.Faellig).ThenBy(s => s.Id)
            .Select(s => new
            {
                s.Zweck, s.Faellig, s.Betrag, Bezahlt = s.Zahlungen.Sum(z => z.Betrag),
                R = db.Rechnungen.Where(r => r.Id == s.RechnungId && r.Status == RechnungStatus.Versendet).Select(r => new { r.Nummer, r.Datum, r.Faellig }).FirstOrDefault(),
            })
            .ToListAsync(ct);
        var positionen = zeilen.Select(z => new MahnZeile(z.R?.Nummer, z.R?.Datum, z.Zweck, z.R?.Faellig ?? z.Faellig, z.Betrag, z.Bezahlt)).ToList();
        return new MahnInhalt(m.Stufe, heute, heute.AddDays(o.FristTage), mitglied.Mitgliedsnummer, mitglied.AnzeigeName, mitglied.Strasse,
            $"{mitglied.Plz} {mitglied.Ort}".Trim(), mitglied.Email.Trim(), positionen, o.Gebuehr(m.Stufe), o.Text(m.Stufe));
    }

    private static async Task<IResult> ListeAsync(string? status, string? suche, int? seite, VereinDbContext db, Vereinszeit zeit,
        IOptions<AppOptions> options, CancellationToken ct)
    {
        var q = db.Mahnungen.AsNoTracking();
        var zahlen = await q.GroupBy(x => x.Status).Select(g => new { g.Key, Anzahl = g.Count() }).ToListAsync(ct);
        if (Enum.TryParse<MahnStatus>(status, true, out var s))
        {
            q = q.Where(x => x.Status == s);
        }

        var basis = q.Join(MitgliederModul.Suchen(db.Mitglieder.AsNoTracking(), suche), x => x.MitgliedId, m => m.Id, (x, m) => new { x, m });
        var gesamt = await basis.CountAsync(ct);
        var p = Math.Max(1, seite ?? 1);
        var gebuehren = await LadenAsync(db, options.Value, ct);
        var roh = await basis
            .OrderByDescending(y => y.x.Status == MahnStatus.Versendet ? y.x.VersendetAm : null).ThenByDescending(y => y.x.Stufe)
            .ThenBy(y => y.m.Nachname).ThenBy(y => y.m.Vorname)
            .Skip((p - 1) * 50).Take(50)
            .Select(y => new
            {
                y.x.Id, MitgliedId = y.m.Id, y.m.Mitgliedsnummer, Name = y.m.Nachname + ", " + y.m.Vorname, y.m.Email, y.x.Stufe, y.x.Status,
                y.x.Versandweg, y.x.Betrag, y.x.Datum, y.x.Frist,
                Positionen = y.x.Positionen.Count,
                Offen = db.Sollbuchungen.Where(b => !b.Storniert && y.x.Positionen.Any(q2 => q2.SollbuchungId == b.Id)).Sum(b => b.Betrag)
                    - db.Zahlungen.Where(z => db.Sollbuchungen.Any(b => b.Id == z.SollbuchungId && !b.Storniert && y.x.Positionen.Any(q2 => q2.SollbuchungId == b.Id)))
                        .Sum(z => z.Betrag),
                Mail = db.MailAusgang.Where(a => a.BezugId == y.x.Id).OrderByDescending(a => a.Id).Select(a => (MailStatus?)a.Status).FirstOrDefault(),
            })
            .ToListAsync(ct);
        var liste = roh.Select(y => new Zeile(y.Id, y.MitgliedId, y.Mitgliedsnummer, y.Name, y.Stufe, y.Status,
                y.Versandweg ?? (MailOk(y.Email) ? Versandweg.Mail : Versandweg.Post), y.Positionen,
                y.Status == MahnStatus.Versendet ? y.Betrag : y.Offen + gebuehren.Gebuehr(y.Stufe), y.Datum, y.Frist, y.Mail))
            .ToList();
        return Results.Ok(new
        {
            Eintraege = liste, Gesamt = gesamt, Seite = p, Seiten = Math.Max(1, (gesamt + 49) / 50),
            Zahlen = zahlen.ToDictionary(z => z.Key.ToString(), z => z.Anzahl),
        });
    }

    private static async Task<IResult> MitgliedAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, CancellationToken ct)
    {
        var eigene = await db.Mitglieder.AnyAsync(m => m.Id == id && m.KontoId == user.KontoId(), ct);
        if (!user.HatRecht(Rechte.BeitraegeLesen) && !eigene)
        {
            return Results.NotFound();
        }

        var alle = user.HatRecht(Rechte.BeitraegeLesen);
        return Results.Ok(await db.Mahnungen.AsNoTracking().Where(m => m.MitgliedId == id && (alle || m.Status == MahnStatus.Versendet))
            .OrderByDescending(m => m.Id)
            .Select(m => new { m.Id, m.Stufe, m.Status, m.Datum, m.Frist, m.Betrag, m.Versandweg, Positionen = m.Positionen.Count })
            .ToListAsync(ct));
    }

    private static async Task<IResult> DetailAsync(Guid id, VereinDbContext db, Vereinszeit zeit, IOptions<AppOptions> options, CancellationToken ct)
    {
        var m = await db.Mahnungen.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (m is null)
        {
            return Results.NotFound();
        }

        var inhalt = await InhaltAsync(db, m, zeit.Heute, await LadenAsync(db, options.Value, ct), ct);
        var pruefer = m.GeprueftVon is { } g ? await db.Konten.Where(k => k.Id == g).Select(k => k.Name).FirstOrDefaultAsync(ct) : null;
        var mail = await db.MailAusgang.AsNoTracking().Where(a => a.BezugId == id).OrderByDescending(a => a.Id)
            .Select(a => new { a.Status, a.Fehler }).FirstOrDefaultAsync(ct);
        return Results.Ok(new DetailDto(m.Id, m.MitgliedId, m.Stufe, m.Status, m.Versandweg ?? (MailOk(inhalt.Email) ? Versandweg.Mail : Versandweg.Post),
            inhalt, pruefer, m.GeprueftAm, m.VersendetAm, mail?.Status, mail?.Fehler));
    }

    private static async Task<IResult> PdfAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, IOptions<AppOptions> options,
        CancellationToken ct)
    {
        var m = await db.Mahnungen.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        var eigene = m is not null && m.Status == MahnStatus.Versendet
            && await db.Mitglieder.AnyAsync(x => x.Id == m.MitgliedId && x.KontoId == user.KontoId(), ct);
        if (m is null || (!user.HatRecht(Rechte.BeitraegeLesen) && !eigene))
        {
            return Results.NotFound();
        }

        if (m.Pdf is { } archiv)
        {
            return Results.File(archiv, "application/pdf", $"{Mahnung.Titel(m.Stufe).Replace(' ', '-')}-{m.Datum:yyyy-MM-dd}.pdf");
        }

        var inhalt = await InhaltAsync(db, m, zeit.Heute, await LadenAsync(db, options.Value, ct), ct);
        return Results.File(MahnungPdf.Erzeugen(inhalt, true, await Bankverbindung.VereinsDatenAsync(db, options.Value, ct)), "application/pdf",
            "Mahnung-Vorschlag.pdf");
    }

    private static async Task<IResult> PruefenAsync(PruefRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var ids = req.Ids ?? [];
        var anzahl = req.Geprueft
            ? await db.Mahnungen.Where(m => ids.Contains(m.Id) && m.Status == MahnStatus.Vorschlag)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, MahnStatus.Geprueft)
                    .SetProperty(m => m.GeprueftVon, user.KontoId()).SetProperty(m => m.GeprueftAm, zeit.Jetzt), ct)
            : await db.Mahnungen.Where(m => ids.Contains(m.Id) && m.Status == MahnStatus.Geprueft)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, MahnStatus.Vorschlag)
                    .SetProperty(m => m.GeprueftVon, (Guid?)null).SetProperty(m => m.GeprueftAm, (DateTimeOffset?)null), ct);
        return Results.Ok(new { Anzahl = anzahl });
    }

    private static async Task<IResult> LoeschenAsync(Guid id, VereinDbContext db, CancellationToken ct)
    {
        var m = await db.Mahnungen.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (m is null)
        {
            return Results.NotFound();
        }

        if (m.Status == MahnStatus.Versendet)
        {
            return Results.Problem("Versendete Mahnungen bleiben erhalten. Eine Mahngebühr kann unter Forderungen storniert werden.",
                statusCode: StatusCodes.Status409Conflict);
        }

        db.Mahnungen.Remove(m);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>
    /// Versand je Mahnung in einer Transaktion: inzwischen bezahlte Posten entfallen (ohne Posten entfällt die Mahnung),
    /// Datum, Frist und Gebühr festschreiben, Gebühr als Forderung anlegen, PDF archivieren, Mail bzw. Post.
    /// </summary>
    private static async Task<IResult> VersendenAsync(VersandRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        IOptions<AppOptions> options, CancellationToken ct)
    {
        var o = options.Value;
        var regeln = await LadenAsync(db, o, ct);
        var verein = await Bankverbindung.VereinsDatenAsync(db, o, ct);
        var q = db.Mahnungen.Where(m => m.Status != MahnStatus.Versendet);
        q = req.Ids is { Count: > 0 } ids ? q.Where(m => ids.Contains(m.Id)) : req.AlleGeprueften ? q.Where(m => m.Status == MahnStatus.Geprueft) : q.Where(_ => false);
        var kandidaten = await q.OrderBy(m => m.Id).Select(m => m.Id).Take(Math.Clamp(req.Max ?? 500, 1, 500)).ToListAsync(ct);
        int perMail = 0, entfallen = 0;
        var post = new List<Guid>();

        foreach (var id in kandidaten)
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await db.Database.ExecuteSqlAsync($"SELECT 1 FROM finanzen.mahnungen WHERE id = {id} FOR UPDATE", ct);
            var m = await db.Mahnungen.Include(x => x.Positionen).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (m is null || m.Status == MahnStatus.Versendet)
            {
                continue;
            }

            var heute = zeit.Heute;
            var sollIds = m.Positionen.Select(p => p.SollbuchungId).ToList();
            var bezahlt = await db.Sollbuchungen.Where(s => sollIds.Contains(s.Id) && (s.Storniert || s.Betrag <= s.Zahlungen.Sum(z => z.Betrag)))
                .Select(s => s.Id).ToListAsync(ct);
            m.Positionen.RemoveAll(p => bezahlt.Contains(p.SollbuchungId));
            var rest = m.Positionen.Select(p => p.SollbuchungId).ToList();
            if (!await db.Sollbuchungen.AnyAsync(s => rest.Contains(s.Id) && s.Herkunft != Herkunft.Mahngebuehr, ct))
            {
                db.Mahnungen.Remove(m);
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                entfallen++;
                continue;
            }

            await db.SaveChangesAsync(ct);
            var inhalt = await InhaltAsync(db, m, heute, regeln, ct);
            m.Datum = inhalt.Datum;
            m.Frist = inhalt.Frist;
            m.Gebuehr = inhalt.Gebuehr;
            if (m.Gebuehr > 0)
            {
                var soll = new Sollbuchung
                {
                    MitgliedId = m.MitgliedId, Jahr = heute.Year, Herkunft = Herkunft.Mahngebuehr, HerkunftId = m.Id,
                    Zweck = $"Mahngebühr {inhalt.Titel} vom {heute.ToString("dd.MM.yyyy", De)}", Betrag = m.Gebuehr, Faellig = inhalt.Frist,
                };
                db.Sollbuchungen.Add(soll);
                m.GebuehrSollId = soll.Id;
            }

            m.Inhalt = JsonSerializer.Serialize(inhalt);
            m.Pdf = MahnungPdf.Erzeugen(inhalt, false, verein);
            m.Betrag = inhalt.Summe;
            m.Status = MahnStatus.Versendet;
            m.VersendetAm = zeit.Jetzt;
            m.Versandweg = MailOk(inhalt.Email) ? Versandweg.Mail : Versandweg.Post;
            var datei = $"{inhalt.Titel.Replace(' ', '-').Replace(".", "", StringComparison.Ordinal)}-{heute:yyyy-MM-dd}.pdf";
            if (m.Versandweg == Versandweg.Mail)
            {
                Postausgang.Einreihen(db, inhalt.Email, inhalt.Name, $"{inhalt.Titel} – {o.Verein.Name}", MailText(inhalt, o, verein), "mahnung", zeit.Jetzt, m.Id,
                    new MailAnhang { Dateiname = datei, Inhalt = m.Pdf });
                perMail++;
            }
            else
            {
                post.Add(m.Id);
            }

            Historie.Eintragen(db, m.MitgliedId, heute, EreignisArt.Beitrag,
                $"{inhalt.Titel} über {Historie.Euro(inhalt.Summe)} (Frist {Historie.Tag(inhalt.Frist)}) {(m.Versandweg == Versandweg.Mail ? "per E-Mail" : "per Post")} versendet.",
                user.KontoId(), zeit.Jetzt);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }

        return Results.Ok(new { PerMail = perMail, PerPost = post.Count, Entfallen = entfallen, Post = post });
    }

    private static string MailText(MahnInhalt m, AppOptions o, VereinsDaten v)
    {
        var anrede = m.Stufe == 1
            ? "sicher ist es im Alltag untergegangen: Für die folgenden Posten haben wir noch keinen vollständigen Zahlungseingang gesehen."
            : m.Stufe == 2
                ? "trotz unserer Zahlungserinnerung sind die folgenden Posten noch offen."
                : "trotz Erinnerung und Mahnung sind die folgenden Posten weiterhin offen. Dies ist unsere letzte Mahnung.";
        var posten = string.Join("\n", m.Positionen.Select(p => $"  – {(p.Rechnung is null ? "" : $"Rechnung {p.Rechnung}: ")}{p.Zweck}: {(p.Betrag - p.Bezahlt).ToString("#,##0.00 €", De)}"));
        var gebuehr = m.Gebuehr > 0 ? $"\n  – Mahngebühr: {m.Gebuehr.ToString("#,##0.00 €", De)}" : "";
        return $"""
            Hallo {m.Name},

            {anrede}

            {posten}{gebuehr}

            Bitte überweise insgesamt {m.Summe.ToString("#,##0.00 €", De)} bis zum {m.Frist.ToString("dd.MM.yyyy", De)}.
            Bankverbindung: IBAN {v.Iban}, BIC {v.Bic} ({v.Bank})
            Verwendungszweck: Mitglied {m.Mitgliedsnummer} / {m.Titel}

            Hast du inzwischen bezahlt, betrachte diese Nachricht bitte als gegenstandslos. Bei Fragen melde dich gern.
            Das Schreiben findest du auch im Anhang und in der Vereinsverwaltung:
            {o.BasisUrl.TrimEnd('/')}/profil?tab=beitraege

            Mit seglerischen Grüßen
            Kassenwart, {v.Name}
            """;
    }

    private static async Task<IResult> DruckAsync([Microsoft.AspNetCore.Mvc.FromQuery] Guid[]? ids, VereinDbContext db, IOptions<AppOptions> options,
        CancellationToken ct)
    {
        var q = db.Mahnungen.AsNoTracking().Where(m => m.Status == MahnStatus.Versendet && m.Versandweg == Versandweg.Post && m.Inhalt != null);
        q = ids is { Length: > 0 } ? q.Where(m => ids.Contains(m.Id)) : q.Where(m => m.VersendetAm > DateTimeOffset.UtcNow.AddDays(-30));
        var liste = await q.OrderBy(m => m.VersendetAm).Select(m => m.Inhalt).Take(1000).ToListAsync(ct);
        if (liste.Count == 0)
        {
            return Results.NotFound();
        }

        var pdf = MahnungPdf.Sammeldruck(liste.Select(x => JsonSerializer.Deserialize<MahnInhalt>(x!)!), await Bankverbindung.VereinsDatenAsync(db, options.Value, ct));
        await Protokollierung.Protokoll.ExportAsync(db, "Mahnungen Postversand (PDF)", $"{liste.Count} Mahnungen", ct);
        return Results.File(pdf, "application/pdf", $"Mahnungen-Postversand-{liste.Count}.pdf");
    }
}
