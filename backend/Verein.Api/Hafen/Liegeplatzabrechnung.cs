using System.Globalization;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Verein.Api.Auth;
using Verein.Api.Beitraege;
using Verein.Api.Dokumente;
using Verein.Api.Mitglieder;
using Verein.Core.Finanzen;
using Verein.Core.Hafen;
using Verein.Core.Mitglieder;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Hafen;

/// <summary>
/// Liegeplatzabrechnung nach Bootslänge: Gebührenordnung (Stufen je Anlage), Vorschau je Saisonbelegung, dann
/// Forderungen anlegen und Rechnungsentwürfe der Art <see cref="RechnungArt.Liegeplatz"/> erzeugen. Prüfen und
/// Versand (PDF, Mail, Sammeldruck) laufen wie bei der Beitragsrechnung über <see cref="Rechnungen"/>.
/// </summary>
public static class Liegeplatzabrechnung
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    public sealed record StufeDto(decimal? BisLaenge, decimal Pauschale, decimal JeMeter);

    public sealed record TarifDto(IReadOnlyList<StufeDto> Hafen, IReadOnlyList<StufeDto> Winterlager, bool Standard);

    public sealed record TarifRequest(Anlage Anlage, IReadOnlyList<StufeDto>? Stufen);

    public sealed record Berechnet(Guid SollbuchungId, decimal Betrag, string? Rechnung, RechnungStatus? RechnungStatus, Guid? RechnungId);

    public sealed record Zeile(Guid BelegungId, string Bereich, string Platz, Guid BootId, string Boot, decimal Laenge, Guid EignerId,
        int Mitgliedsnummer, string Eigner, DateOnly Von, DateOnly? Bis, string Stufe, decimal Betrag, Berechnet? Berechnet);

    public sealed record AbrechnungDto(int Jahr, Anlage Anlage, IReadOnlyList<Zeile> Zeilen, decimal Summe, int Offen, decimal OffenSumme);

    /// <summary>Ohne Filter alle offenen Belegungen; sonst nur die eines Mitglieds, eines Boots oder eine einzelne Belegung.</summary>
    public sealed record AbrechnenRequest(int Jahr, Anlage Anlage, Guid? MitgliedId = null, Guid? BootId = null, Guid? BelegungId = null);

    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/tarif", async (VereinDbContext db, IOptions<AppOptions> o, CancellationToken ct) =>
        {
            var (stufen, standard) = await StufenAsync(db, o.Value, ct);
            return Results.Ok(new TarifDto(Dto(stufen, Anlage.Hafen), Dto(stufen, Anlage.Winterlager), standard));
        }).RequireAuthorization();
        group.MapPut("/tarif", TarifSpeichernAsync).RequireAuthorization();
        group.MapGet("/abrechnung", VorschauAsync).RequireRecht(Rechte.BeitraegeLesen);
        group.MapPost("/abrechnung", AbrechnenAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
    }

    private static List<StufeDto> Dto(IEnumerable<Tarifstufe> stufen, Anlage anlage) =>
        stufen.Where(s => s.Anlage == anlage).OrderBy(s => s.BisLaenge ?? decimal.MaxValue)
            .Select(s => new StufeDto(s.BisLaenge, s.Pauschale, s.JeMeter)).ToList();

    /// <summary>Gespeicherte Stufen; ohne Eintrag gilt der Meterpreis aus der Konfiguration (eine Stufe je Anlage).</summary>
    private static async Task<(List<Tarifstufe> Stufen, bool Standard)> StufenAsync(VereinDbContext db, AppOptions o, CancellationToken ct)
    {
        var stufen = await db.Tarifstufen.AsNoTracking().ToListAsync(ct);
        var standard = false;
        foreach (var (anlage, satz) in new[] { (Anlage.Hafen, o.HafenGebuehrJeMeter), (Anlage.Winterlager, o.WinterlagerGebuehrJeMeter) })
        {
            if (!stufen.Any(s => s.Anlage == anlage))
            {
                stufen.Add(new Tarifstufe { Anlage = anlage, JeMeter = satz });
                standard = true;
            }
        }

        return (stufen, standard);
    }

    public static string StufeText(Tarifstufe s, decimal? vorherige)
    {
        var bereich = s.BisLaenge is { } bis ? $"bis {bis.ToString("0.00", De)} m" : vorherige is { } v ? $"über {v.ToString("0.00", De)} m" : "alle Längen";
        var preis = (s.Pauschale, s.JeMeter) switch
        {
            (0, var m) => $"{m.ToString("0.00", De)} €/m",
            (var p, 0) => $"{p.ToString("0.00", De)} € pauschal",
            var (p, m) => $"{p.ToString("0.00", De)} € + {m.ToString("0.00", De)} €/m",
        };
        return $"{bereich}: {preis}";
    }

    private static async Task<IResult> TarifSpeichernAsync(TarifRequest req, ClaimsPrincipal user, VereinDbContext db, CancellationToken ct)
    {
        if (!user.HatRecht(Rechte.BeitraegeBearbeiten) && !user.HatRecht(Rechte.HafenBearbeiten))
        {
            return Results.Forbid();
        }

        var stufen = req.Stufen ?? [];
        var fehler = new List<string>();
        if (stufen.Count is 0 or > 12)
        {
            fehler.Add("Eine bis zwölf Stufen angeben.");
        }

        if (stufen.Count(s => s.BisLaenge is null) != 1 || stufen.Count > 0 && stufen[^1].BisLaenge is not null)
        {
            fehler.Add("Die letzte Stufe gilt ohne Obergrenze (Feld „bis“ leer), alle anderen brauchen eine.");
        }

        var grenzen = stufen.Where(s => s.BisLaenge is not null).Select(s => s.BisLaenge!.Value).ToList();
        if (grenzen.Zip(grenzen.Skip(1)).Any(p => p.Second <= p.First) || grenzen.Any(g => g is <= 0 or > 40))
        {
            fehler.Add("Die Obergrenzen müssen aufsteigen (Meter, größer 0).");
        }

        if (stufen.Any(s => s.Pauschale < 0 || s.JeMeter < 0 || s.Pauschale > 100_000 || s.JeMeter > 10_000))
        {
            fehler.Add("Beträge dürfen nicht negativ sein.");
        }

        if (fehler.Count > 0)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["stufen"] = [.. fehler] });
        }

        await db.Tarifstufen.Where(s => s.Anlage == req.Anlage).ExecuteDeleteAsync(ct);
        db.Tarifstufen.AddRange(stufen.Select(s => new Tarifstufe
        {
            Anlage = req.Anlage, BisLaenge = s.BisLaenge, Pauschale = Math.Round(s.Pauschale, 2), JeMeter = Math.Round(s.JeMeter, 2),
        }));
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>Saisonbelegungen, die abgerechnet werden: Hafen, wenn sie das Jahr berühren; Winterlager, wenn der Winter im Jahr beginnt.</summary>
    private static async Task<List<Zeile>> ZeilenAsync(VereinDbContext db, AppOptions o, int jahr, Anlage anlage, CancellationToken ct)
    {
        var anfang = new DateOnly(jahr, 1, 1);
        var ende = new DateOnly(jahr, 12, 31);
        var roh = await (from bl in db.Belegungen
                         join b in db.Boote on bl.BootId equals b.Id
                         join m in db.Mitglieder on b.EignerId equals (Guid?)m.Id // Vereinsboote fallen heraus: keine Rechnung an den Verein
                         join p in db.Plaetze on bl.PlatzId equals p.Id
                         join be in db.Bereiche on p.BereichId equals be.Id
                         where bl.Art == BelegungsArt.Saison && be.Anlage == anlage
                             && (anlage == Anlage.Hafen
                                 ? bl.Von <= ende && (bl.Bis == null || bl.Bis >= anfang)
                                 : bl.Von >= anfang && bl.Von <= ende)
                         orderby be.Sortierung, p.Sortierung, bl.Von
                         select new
                         {
                             bl.Id, Bereich = be.Name, Platz = p.Nummer, BootId = b.Id, Boot = b.Name, b.Laenge, EignerId = m.Id, m.Mitgliedsnummer,
                             Eigner = m.Nachname + ", " + m.Vorname, bl.Von, bl.Bis,
                         }).AsNoTracking().ToListAsync(ct);
        var herkunft = anlage == Anlage.Hafen ? Herkunft.Liegeplatz : Herkunft.Winterlager;
        var ids = roh.Select(r => r.Id).ToList();
        var berechnet = (await (from s in db.Sollbuchungen
                                where s.Jahr == jahr && s.Herkunft == herkunft && !s.Storniert && s.HerkunftId != null && ids.Contains(s.HerkunftId.Value)
                                join r in db.Rechnungen on s.RechnungId equals r.Id into rr
                                from r in rr.DefaultIfEmpty()
                                select new { HerkunftId = s.HerkunftId!.Value, s.Id, s.Betrag, Nummer = r == null ? null : r.Nummer, Status = r == null ? (RechnungStatus?)null : r.Status, s.RechnungId })
                .AsNoTracking().ToListAsync(ct))
            .GroupBy(x => x.HerkunftId).ToDictionary(g => g.Key, g => g.First());
        var (alle, _) = await StufenAsync(db, o, ct);
        var stufen = alle.Where(s => s.Anlage == anlage).OrderBy(s => s.BisLaenge ?? decimal.MaxValue).ToList();
        return roh.Select(r =>
        {
            var stufe = Tarifstufe.Fuer(stufen, r.Laenge)!;
            var idx = stufen.IndexOf(stufe);
            var b = berechnet.GetValueOrDefault(r.Id);
            return new Zeile(r.Id, r.Bereich, r.Platz, r.BootId, r.Boot, r.Laenge, r.EignerId, r.Mitgliedsnummer, r.Eigner, r.Von, r.Bis,
                StufeText(stufe, idx > 0 ? stufen[idx - 1].BisLaenge : null), stufe.Betrag(r.Laenge),
                b is null ? null : new Berechnet(b.Id, b.Betrag, b.Nummer, b.Status, b.Status is null ? null : b.RechnungId));
        }).ToList();
    }

    private static List<Zeile> Filtern(List<Zeile> zeilen, Guid? mitgliedId, Guid? bootId, Guid? belegungId) =>
        zeilen.Where(z => (mitgliedId == null || z.EignerId == mitgliedId) && (bootId == null || z.BootId == bootId)
            && (belegungId == null || z.BelegungId == belegungId)).ToList();

    private static async Task<IResult> VorschauAsync(int? jahr, Anlage? anlage, Guid? mitgliedId, Guid? bootId, VereinDbContext db, Vereinszeit zeit,
        IOptions<AppOptions> o, CancellationToken ct)
    {
        var j = jahr ?? zeit.Heute.Year;
        var a = anlage ?? Anlage.Hafen;
        var zeilen = Filtern(await ZeilenAsync(db, o.Value, j, a, ct), mitgliedId, bootId, null);
        var offen = zeilen.Where(z => z.Berechnet is null).ToList();
        return Results.Ok(new AbrechnungDto(j, a, zeilen, zeilen.Sum(z => z.Berechnet?.Betrag ?? z.Betrag), offen.Count, offen.Sum(z => z.Betrag)));
    }

    /// <summary>Forderungen für alle noch nicht berechneten Belegungen anlegen und Liegeplatz-Rechnungsentwürfe erzeugen.</summary>
    private static async Task<IResult> AbrechnenAsync(AbrechnenRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        IOptions<AppOptions> options, CancellationToken ct)
    {
        if (req.Jahr is < 2000 or > 2100)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["jahr"] = ["Ungültiges Jahr."] });
        }

        var o = options.Value;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Gleiche Sperre wie die Entwurfserzeugung: zwei gleichzeitige Läufe legen keine Forderung doppelt an.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7312)", ct);
        var zeilen = Filtern(await ZeilenAsync(db, o, req.Jahr, req.Anlage, ct), req.MitgliedId, req.BootId, req.BelegungId);
        var herkunft = req.Anlage == Anlage.Hafen ? Herkunft.Liegeplatz : Herkunft.Winterlager;
        var heute = zeit.Heute;
        var kontoId = user.KontoId();
        var neu = 0;
        foreach (var z in zeilen.Where(z => z.Berechnet is null && z.Betrag > 0))
        {
            var ort = req.Anlage == Anlage.Hafen ? $"Liegeplatz {req.Jahr}" : $"Winterlager {req.Jahr}/{(req.Jahr + 1) % 100:00}";
            var zweck = $"{ort} {z.Bereich} {z.Platz} – „{z.Boot}“, {z.Laenge.ToString("0.00", De)} m ({z.Stufe})";
            db.Sollbuchungen.Add(new Sollbuchung
            {
                MitgliedId = z.EignerId, Jahr = req.Jahr, Herkunft = herkunft, HerkunftId = z.BelegungId,
                Zweck = zweck.Length > 300 ? zweck[..300] : zweck, Betrag = z.Betrag, Faellig = heute.AddDays(o.ZahlungszielTage),
            });
            Historie.Eintragen(db, z.EignerId, heute, EreignisArt.Liegeplatz, $"Forderung: {zweck} – {Historie.Euro(z.Betrag)}.", kontoId, zeit.Jetzt);
            neu++;
        }

        await db.SaveChangesAsync(ct);
        // Einzelabrechnung: nur den Entwurf dieses Eigners anfassen (bei Boot/Belegung ist der Eigner eindeutig).
        var nur = req.MitgliedId ?? (req.BootId != null || req.BelegungId != null ? zeilen.Select(z => (Guid?)z.EignerId).FirstOrDefault() : null);
        if ((req.BootId != null || req.BelegungId != null) && nur is null)
        {
            await tx.CommitAsync(ct);
            return Results.Ok(new { Forderungen = 0, Entwuerfe = new Rechnungen.EntwurfErgebnis(0, 0, 0) });
        }

        var entwuerfe = await Rechnungen.EntwuerfeErzeugenAsync(db, req.Jahr, RechnungArt.Liegeplatz, kontoId, zeit.Jetzt, ct, nur);
        await tx.CommitAsync(ct);
        return Results.Ok(new { Forderungen = neu, Entwuerfe = entwuerfe });
    }

    internal static async Task<IResult> BootslisteAsync(string? sortierung, VereinDbContext db, Vereinszeit zeit, IOptions<AppOptions> o, CancellationToken ct)
    {
        var heute = zeit.Heute;
        var boote = await (from b in db.Boote.AsNoTracking()
                           where !b.Fremdboot
                           join m in db.Mitglieder on b.EignerId equals (Guid?)m.Id into mm
                           from m in mm.DefaultIfEmpty()
                           select new BootslistePdf.Eintrag(b.Id, b.Name, b.Typ, b.Kennzeichen, b.Laenge, b.Breite, b.Tiefgang,
                               m == null ? null : m.Mitgliedsnummer, m == null ? BootAkte.Verein : m.Nachname + ", " + m.Vorname,
                               m == null ? "" : m.Telefon, m == null ? "" : m.Email, "", b.Liegeort)).ToListAsync(ct);
        // Vereinsboote: Bootsleute als Ansprechpartner (Bootsmann zuerst).
        var leute = (await (from bm in db.Bootsleute
                            join m in db.Mitglieder on bm.MitgliedId equals m.Id
                            where bm.Rolle != BootsmannRolle.Eingewiesen && bm.Von <= heute && (bm.Bis == null || bm.Bis >= heute)
                            orderby bm.Rolle, m.Nachname
                            select new { bm.BootId, Name = m.Vorname + " " + m.Nachname, m.Telefon, m.Email }).ToListAsync(ct))
            .ToLookup(x => x.BootId);
        boote = boote.Select(b => b.Mitgliedsnummer is null && leute[b.Id].FirstOrDefault() is { } erster
            ? b with
            {
                Eigner = $"{BootAkte.Verein} – Bootsleute: {string.Join(", ", leute[b.Id].Select(x => x.Name))}",
                Telefon = erster.Telefon, Email = erster.Email,
            }
            : b).ToList();
        var plaetze = (await (from bl in db.Belegungen
                              join p in db.Plaetze on bl.PlatzId equals p.Id
                              join be in db.Bereiche on p.BereichId equals be.Id
                              where bl.Von <= heute && (bl.Bis == null || bl.Bis >= heute)
                              select new { bl.BootId, Text = be.Name + " " + p.Nummer }).ToListAsync(ct))
            .ToLookup(x => x.BootId, x => x.Text);
        var liste = boote.Select(b => b with { Plaetze = string.Join(", ", plaetze[b.Id]) });
        liste = sortierung == "boot"
            ? liste.OrderBy(b => b.Boot, StringComparer.Create(De, true))
            : liste.OrderBy(b => b.Eigner, StringComparer.Create(De, true)).ThenBy(b => b.Boot, StringComparer.Create(De, true));
        var pdf = BootslistePdf.Erzeugen(liste.ToList(), heute, sortierung == "boot", o.Value.Verein);
        await Protokollierung.Protokoll.ExportAsync(db, "Bootsliste (PDF)", $"{liste.Count()} Boote", ct);
        return Results.File(pdf, "application/pdf", $"Bootsliste-{heute:yyyy-MM-dd}.pdf");
    }
}
