using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Verein.Api.Auth;
using Verein.Api.Mitglieder;
using Verein.Api.Modulsystem;
using Verein.Core.Finanzen;
using Verein.Core.Hafen;
using Verein.Core.Mitglieder;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Hafen;

/// <summary>
/// Liegeplätze und Winterlager (Architektur 5.3, PoC ohne grafischen Lageplan): Plätze je Steg/Fläche, Boote,
/// Belegungen mit Platzprüfung, Warteliste nach Eingangsdatum, Gebühren für den Beitragslauf.
/// </summary>
public sealed class HafenModul : IVereinModul
{
    public string Key => "hafen";

    public string Name => "Liegeplätze & Hafen";

    public void AddServices(IServiceCollection services) => services.AddSingleton<IZusatzbetragQuelle, Gebuehren>();

    public sealed record BelegungKurz(Guid Id, Guid BootId, string Boot, decimal Laenge, Guid EignerId, string Eigner,
        DateOnly Von, DateOnly? Bis, BelegungsArt Art, string Uebergangen);

    public sealed record PlatzDto(Guid Id, Guid BereichId, string Nummer, Platzart Platzart, decimal MaxLaenge, decimal MaxBreite,
        decimal? Wassertiefe, bool FaelltTrocken, bool Strom, bool Wasser, bool Gesperrt, string Bemerkung, BelegungKurz? Belegung);

    public sealed record BereichDto(Guid Id, string Name, Anlage Anlage, IReadOnlyList<PlatzDto> Plaetze);

    public sealed record PlatzDetail(PlatzDto Platz, string Bereich, Anlage Anlage, uint Version, IReadOnlyList<BelegungKurz> Belegungen);

    public sealed record PlatzRequest(Guid BereichId, string? Nummer, Platzart Platzart, decimal MaxLaenge, decimal MaxBreite,
        decimal? Wassertiefe, bool FaelltTrocken, bool Strom, bool Wasser, bool Gesperrt, string? Bemerkung, uint Version);

    public sealed record BootDto(Guid Id, string Name, string Typ, Guid EignerId, string Eigner, decimal Laenge, decimal Breite,
        decimal Tiefgang, bool Kiel, int? GewichtKg, string Kennzeichen, uint Version, IReadOnlyList<string> Plaetze);

    public sealed record BootRequest(string? Name, string? Typ, Guid EignerId, decimal Laenge, decimal Breite, decimal Tiefgang,
        bool Kiel, int? GewichtKg, string? Kennzeichen, uint Version);

    public sealed record PruefRequest(Guid PlatzId, Guid BootId, DateOnly Von, DateOnly? Bis);

    public sealed record BelegungRequest(Guid PlatzId, Guid BootId, DateOnly Von, DateOnly? Bis, BelegungsArt Art, string? Bemerkung, string? Uebergehen);

    public sealed record BeendenRequest(DateOnly Bis);

    public sealed record Vorschlag(Guid PlatzId, string Bereich, string Nummer, decimal MaxLaenge, decimal MaxBreite, IReadOnlyList<Befund> Warnungen);

    public sealed record WarteDto(Guid Id, int Rang, Guid MitgliedId, int Mitgliedsnummer, string Name, Anlage Anlage, DateOnly Eingang,
        decimal? WunschLaenge, decimal? WunschBreite, decimal? WunschTiefgang, string Bemerkung, WarteStatus Status, int Boote);

    public sealed record WarteRequest(Guid MitgliedId, Anlage Anlage, DateOnly? Eingang, decimal? WunschLaenge, decimal? WunschBreite,
        decimal? WunschTiefgang, string? Bemerkung);

    public sealed record StatusRequest(WarteStatus Status);

    public sealed record MeineBelegung(Guid Id, string Bereich, Anlage Anlage, string Platz, string Boot, DateOnly Von, DateOnly? Bis, BelegungsArt Art);

    public sealed record MeinHafen(IReadOnlyList<BootDto> Boote, IReadOnlyList<MeineBelegung> Belegungen, IReadOnlyList<WarteDto> Warteliste);

    public void MapEndpoints(RouteGroupBuilder group)
    {
        ArgumentNullException.ThrowIfNull(group);
        group.MapGet("/bereiche", async (VereinDbContext db, CancellationToken ct) =>
            Results.Ok(await db.Bereiche.AsNoTracking().OrderBy(b => b.Anlage).ThenBy(b => b.Sortierung)
                .Select(b => new { b.Id, b.Name, b.Anlage }).ToListAsync(ct))).RequireRecht(Rechte.HafenLesen);
        group.MapGet("/plaetze", PlaetzeAsync).RequireRecht(Rechte.HafenLesen);
        group.MapGet("/plaetze/{id:guid}", PlatzAsync).RequireRecht(Rechte.HafenLesen);
        group.MapPost("/plaetze", (PlatzRequest req, VereinDbContext db, CancellationToken ct) => PlatzSpeichernAsync(null, req, db, ct))
            .RequireRecht(Rechte.HafenBearbeiten);
        group.MapPut("/plaetze/{id:guid}", (Guid id, PlatzRequest req, VereinDbContext db, CancellationToken ct) => PlatzSpeichernAsync(id, req, db, ct))
            .RequireRecht(Rechte.HafenBearbeiten);

        group.MapGet("/boote", BooteAsync).RequireRecht(Rechte.HafenLesen);
        group.MapGet("/boote/{id:guid}", async (Guid id, VereinDbContext db, Vereinszeit zeit, CancellationToken ct) =>
            await BootDtosAsync(db, db.Boote.Where(b => b.Id == id), zeit.Heute, ct) is [var b, ..] ? Results.Ok(b) : Results.NotFound())
            .RequireRecht(Rechte.HafenLesen);
        group.MapPost("/boote", (BootRequest req, VereinDbContext db, CancellationToken ct) => BootSpeichernAsync(null, req, db, ct))
            .RequireRecht(Rechte.HafenBearbeiten);
        group.MapPut("/boote/{id:guid}", (Guid id, BootRequest req, VereinDbContext db, CancellationToken ct) => BootSpeichernAsync(id, req, db, ct))
            .RequireRecht(Rechte.HafenBearbeiten);

        group.MapPost("/pruefen", async (PruefRequest req, VereinDbContext db, CancellationToken ct) =>
        {
            var befunde = await PruefenAsync(db, req.PlatzId, req.BootId, req.Von, req.Bis, ct);
            return befunde is null ? Results.NotFound() : Results.Ok(befunde);
        }).RequireRecht(Rechte.HafenBearbeiten);
        group.MapGet("/vorschlaege", VorschlaegeAsync).RequireRecht(Rechte.HafenBearbeiten);
        group.MapPost("/belegungen", BelegenAsync).RequireRecht(Rechte.HafenBearbeiten);
        group.MapPost("/belegungen/{id:guid}/beenden", BeendenAsync).RequireRecht(Rechte.HafenBearbeiten);

        group.MapGet("/warteliste", WartelisteAsync).RequireRecht(Rechte.HafenLesen);
        group.MapPost("/warteliste", WarteAnlegenAsync).RequireRecht(Rechte.HafenBearbeiten);
        group.MapPut("/warteliste/{id:guid}/status", WarteStatusAsync).RequireRecht(Rechte.HafenBearbeiten);

        group.MapGet("/ich", async (ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct) =>
        {
            var kontoId = user.KontoId();
            var id = await db.Mitglieder.Where(m => m.KontoId == kontoId).Select(m => (Guid?)m.Id).FirstOrDefaultAsync(ct);
            return id is null ? Results.NotFound() : Results.Ok(await FuerMitgliedAsync(db, id.Value, zeit.Heute, ct));
        });
        group.MapGet("/mitglied/{id:guid}", async (Guid id, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct) =>
        {
            if (!user.HatRecht(Rechte.HafenLesen) && !user.HatRecht(Rechte.MitgliederLesen)
                && !await db.Mitglieder.AnyAsync(m => m.Id == id && m.KontoId == user.KontoId(), ct))
            {
                return Results.NotFound();
            }

            return Results.Ok(await FuerMitgliedAsync(db, id, zeit.Heute, ct));
        });
    }

    // ---------- Plätze ----------

    private sealed record BelegungMitPlatz(Guid PlatzId, BelegungKurz Kurz);

    private static IQueryable<BelegungMitPlatz> BelegungenKurz(VereinDbContext db, IQueryable<Belegung> q) =>
        from b in q
        join boot in db.Boote on b.BootId equals boot.Id
        join m in db.Mitglieder on boot.EignerId equals m.Id
        select new BelegungMitPlatz(b.PlatzId,
            new BelegungKurz(b.Id, boot.Id, boot.Name, boot.Laenge, m.Id, m.Vorname + " " + m.Nachname, b.Von, b.Bis, b.Art, b.Uebergangen));

    private static async Task<IResult> PlaetzeAsync(VereinDbContext db, Vereinszeit zeit, Anlage? anlage, DateOnly? stichtag, CancellationToken ct)
    {
        var tag = stichtag ?? zeit.Heute;
        var bereiche = await db.Bereiche.AsNoTracking().Where(b => anlage == null || b.Anlage == anlage)
            .OrderBy(b => b.Anlage).ThenBy(b => b.Sortierung).ToListAsync(ct);
        var ids = bereiche.Select(b => b.Id).ToList();
        var plaetze = await db.Plaetze.AsNoTracking().Where(p => ids.Contains(p.BereichId)).OrderBy(p => p.Sortierung).ToListAsync(ct);
        var belegt = (await BelegungenKurz(db, db.Belegungen.Where(b => b.Von <= tag && (b.Bis == null || b.Bis >= tag))).ToListAsync(ct))
            .GroupBy(x => x.PlatzId).ToDictionary(g => g.Key, g => g.First().Kurz);
        return Results.Ok(bereiche.Select(b => new BereichDto(b.Id, b.Name, b.Anlage,
            plaetze.Where(p => p.BereichId == b.Id).Select(p => PDto(p, belegt.GetValueOrDefault(p.Id))).ToList())));
    }

    private static PlatzDto PDto(Platz p, BelegungKurz? b) =>
        new(p.Id, p.BereichId, p.Nummer, p.Platzart, p.MaxLaenge, p.MaxBreite, p.Wassertiefe, p.FaelltTrocken, p.Strom, p.Wasser, p.Gesperrt, p.Bemerkung, b);

    private static async Task<IResult> PlatzAsync(Guid id, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var p = await db.Plaetze.AsNoTracking().Include(x => x.Bereich).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null)
        {
            return Results.NotFound();
        }

        var heute = zeit.Heute;
        var belegungen = (await BelegungenKurz(db, db.Belegungen.Where(b => b.PlatzId == id)).ToListAsync(ct))
            .Select(x => x.Kurz).OrderByDescending(b => b.Von).ToList();
        var aktuell = belegungen.FirstOrDefault(b => b.Von <= heute && (b.Bis == null || b.Bis >= heute));
        return Results.Ok(new PlatzDetail(PDto(p, aktuell), p.Bereich!.Name, p.Bereich.Anlage, p.Version, belegungen));
    }

    private static async Task<IResult> PlatzSpeichernAsync(Guid? id, PlatzRequest req, VereinDbContext db, CancellationToken ct)
    {
        var nummer = (req.Nummer ?? "").Trim();
        if (nummer.Length is 0 or > 20 || req.MaxLaenge is <= 0 or > 40 || req.MaxBreite is <= 0 or > 15)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["nummer"] = ["Bitte Nummer sowie Länge und Breite (Meter) angeben."] });
        }

        if (!await db.Bereiche.AnyAsync(b => b.Id == req.BereichId, ct))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["bereichId"] = ["Unbekannter Steg/Bereich."] });
        }

        if (await db.Plaetze.AnyAsync(p => p.BereichId == req.BereichId && p.Nummer == nummer && p.Id != id, ct))
        {
            return Results.Problem($"Platz {nummer} gibt es in diesem Bereich schon.", statusCode: StatusCodes.Status409Conflict);
        }

        Platz? p;
        if (id is null)
        {
            p = new Platz
            {
                Nummer = nummer,
                Sortierung = (await db.Plaetze.Where(x => x.BereichId == req.BereichId).MaxAsync(x => (int?)x.Sortierung, ct) ?? 0) + 1,
            };
            db.Plaetze.Add(p);
        }
        else
        {
            p = await db.Plaetze.FindAsync([id.Value], ct);
            if (p is null)
            {
                return Results.NotFound();
            }

            db.Entry(p).Property(x => x.Version).OriginalValue = req.Version;
        }

        p.BereichId = req.BereichId;
        p.Nummer = nummer;
        p.Platzart = req.Platzart;
        p.MaxLaenge = req.MaxLaenge;
        p.MaxBreite = req.MaxBreite;
        p.Wassertiefe = req.Wassertiefe;
        p.FaelltTrocken = req.FaelltTrocken;
        p.Strom = req.Strom;
        p.Wasser = req.Wasser;
        p.Gesperrt = req.Gesperrt;
        p.Bemerkung = (req.Bemerkung ?? "").Trim();
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return MitgliederModul.Konflikt();
        }

        return id is null ? Results.Created($"/api/hafen/plaetze/{p.Id}", new { p.Id }) : Results.NoContent();
    }

    // ---------- Boote ----------

    private static async Task<IReadOnlyList<BootDto>> BootDtosAsync(VereinDbContext db, IQueryable<Boot> q, DateOnly heute, CancellationToken ct)
    {
        var boote = await (from b in q.AsNoTracking()
                           join m in db.Mitglieder on b.EignerId equals m.Id
                           orderby b.Name
                           select new { b, Eigner = m.Vorname + " " + m.Nachname }).ToListAsync(ct);
        var ids = boote.Select(x => x.b.Id).ToList();
        var plaetze = (await (from bl in db.Belegungen
                              join p in db.Plaetze on bl.PlatzId equals p.Id
                              join be in db.Bereiche on p.BereichId equals be.Id
                              where ids.Contains(bl.BootId) && (bl.Bis == null || bl.Bis >= heute)
                              select new { bl.BootId, Text = be.Name + " " + p.Nummer }).ToListAsync(ct))
            .ToLookup(x => x.BootId, x => x.Text);
        return boote.Select(x => new BootDto(x.b.Id, x.b.Name, x.b.Typ, x.b.EignerId, x.Eigner, x.b.Laenge, x.b.Breite, x.b.Tiefgang,
            x.b.Kiel, x.b.GewichtKg, x.b.Kennzeichen, x.b.Version, plaetze[x.b.Id].ToList())).ToList();
    }

    private static async Task<IResult> BooteAsync(VereinDbContext db, Vereinszeit zeit, string? suche, CancellationToken ct)
    {
        var q = db.Boote.AsQueryable();
        if (!string.IsNullOrWhiteSpace(suche))
        {
            var muster = $"%{suche.Trim().Replace("%", "", StringComparison.Ordinal)}%";
            var eigner = MitgliederModul.Suchen(db.Mitglieder, suche).Select(m => m.Id);
            q = q.Where(b => EF.Functions.ILike(b.Name, muster) || EF.Functions.ILike(b.Typ, muster) || eigner.Contains(b.EignerId));
        }

        return Results.Ok(await BootDtosAsync(db, q, zeit.Heute, ct));
    }

    private static async Task<IResult> BootSpeichernAsync(Guid? id, BootRequest req, VereinDbContext db, CancellationToken ct)
    {
        var name = (req.Name ?? "").Trim();
        if (name.Length is 0 or > 100 || req.Laenge is <= 0 or > 40 || req.Breite is <= 0 or > 15 || req.Tiefgang is < 0 or > 5)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = ["Bitte Name sowie Länge, Breite und Tiefgang (Meter) angeben."] });
        }

        if (!await db.Mitglieder.AnyAsync(m => m.Id == req.EignerId, ct))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["eignerId"] = ["Bitte einen Eigner wählen."] });
        }

        Boot? b;
        if (id is null)
        {
            b = new Boot { Name = name };
            db.Boote.Add(b);
        }
        else
        {
            b = await db.Boote.FindAsync([id.Value], ct);
            if (b is null)
            {
                return Results.NotFound();
            }

            db.Entry(b).Property(x => x.Version).OriginalValue = req.Version;
        }

        b.Name = name;
        b.Typ = (req.Typ ?? "").Trim();
        b.EignerId = req.EignerId;
        b.Laenge = req.Laenge;
        b.Breite = req.Breite;
        b.Tiefgang = req.Tiefgang;
        b.Kiel = req.Kiel;
        b.GewichtKg = req.GewichtKg;
        b.Kennzeichen = (req.Kennzeichen ?? "").Trim();
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return MitgliederModul.Konflikt();
        }

        return id is null ? Results.Created($"/api/hafen/boote/{b.Id}", new { b.Id }) : Results.NoContent();
    }

    // ---------- Belegung ----------

    private static async Task<IReadOnlyList<Befund>?> PruefenAsync(VereinDbContext db, Guid platzId, Guid bootId, DateOnly von, DateOnly? bis,
        CancellationToken ct)
    {
        var platz = await db.Plaetze.AsNoTracking().FirstOrDefaultAsync(p => p.Id == platzId, ct);
        var boot = await db.Boote.AsNoTracking().FirstOrDefaultAsync(b => b.Id == bootId, ct);
        if (platz is null || boot is null)
        {
            return null;
        }

        var andere = await db.Belegungen.AsNoTracking().Where(b => b.PlatzId == platzId).ToListAsync(ct);
        var befunde = PlatzPruefung.Pruefe(platz, boot, andere, von, bis).ToList();

        // Ein Boot liegt nicht gleichzeitig auf zwei Plätzen derselben Anlage.
        var anlage = await db.Bereiche.Where(b => b.Id == platz.BereichId).Select(b => b.Anlage).FirstAsync(ct);
        var bootBelegungen = await (from bl in db.Belegungen
                                    join p in db.Plaetze on bl.PlatzId equals p.Id
                                    join be in db.Bereiche on p.BereichId equals be.Id
                                    where bl.BootId == bootId && be.Anlage == anlage && bl.PlatzId != platzId
                                    select new { bl, Platz = be.Name + " " + p.Nummer }).AsNoTracking().ToListAsync(ct);
        befunde.AddRange(bootBelegungen.Where(x => x.bl.Ueberschneidet(von, bis))
            .Select(x => new Befund(Schwere.Fehler, $"Das Boot hat im Zeitraum schon den Platz {x.Platz}.")));
        return befunde;
    }

    private static async Task<IResult> VorschlaegeAsync(Guid bootId, DateOnly von, DateOnly? bis, Anlage? anlage, VereinDbContext db, CancellationToken ct)
    {
        var boot = await db.Boote.AsNoTracking().FirstOrDefaultAsync(b => b.Id == bootId, ct);
        if (boot is null)
        {
            return Results.NotFound();
        }

        var a = anlage ?? Anlage.Hafen;
        var plaetze = await db.Plaetze.AsNoTracking().Include(p => p.Bereich)
            .Where(p => !p.Gesperrt && p.Bereich!.Anlage == a).ToListAsync(ct);
        var ids = plaetze.Select(p => p.Id).ToList();
        var belegungen = (await db.Belegungen.AsNoTracking().Where(b => ids.Contains(b.PlatzId)).ToListAsync(ct)).ToLookup(b => b.PlatzId);
        var vorschlaege = plaetze
            .Select(p => (p, befunde: PlatzPruefung.Pruefe(p, boot, belegungen[p.Id], von, bis)))
            .Where(x => x.befunde.All(b => b.Schwere != Schwere.Fehler))
            // Kleinster passender Platz zuerst: große Plätze bleiben für große Boote frei.
            .OrderBy(x => x.befunde.Count).ThenBy(x => x.p.MaxLaenge).ThenBy(x => x.p.MaxBreite)
            .Take(10)
            .Select(x => new Vorschlag(x.p.Id, x.p.Bereich!.Name, x.p.Nummer, x.p.MaxLaenge, x.p.MaxBreite, x.befunde))
            .ToList();
        return Results.Ok(vorschlaege);
    }

    private static readonly Dictionary<BelegungsArt, string> ArtText = new()
    {
        [BelegungsArt.Saison] = "Saison", [BelegungsArt.Gast] = "Gastlieger", [BelegungsArt.Vertretung] = "Vertretung",
    };

    private static async Task<IResult> BelegenAsync(BelegungRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Platz und Boot sperren: zwei gleichzeitige Vergaben dürfen nicht beide durchgehen.
        var platz = await db.Plaetze.FromSql($"SELECT *, xmin FROM hafen.plaetze WHERE id = {req.PlatzId} FOR UPDATE")
            .Include(p => p.Bereich).FirstOrDefaultAsync(ct);
        var boot = await db.Boote.FromSql($"SELECT *, xmin FROM hafen.boote WHERE id = {req.BootId} FOR UPDATE").FirstOrDefaultAsync(ct);
        if (platz is null || boot is null)
        {
            return Results.NotFound();
        }

        var befunde = await PruefenAsync(db, req.PlatzId, req.BootId, req.Von, req.Bis, ct) ?? [];
        var fehler = befunde.Where(b => b.Schwere == Schwere.Fehler).ToList();
        if (fehler.Count > 0)
        {
            return Results.Problem(string.Join(" ", fehler.Select(b => b.Text)), statusCode: StatusCodes.Status422UnprocessableEntity,
                extensions: new Dictionary<string, object?> { ["befunde"] = befunde });
        }

        var uebergehen = (req.Uebergehen ?? "").Trim();
        if (befunde.Count > 0 && uebergehen.Length == 0)
        {
            return Results.Problem("Es gibt Warnungen. Zum Übergehen bitte eine Begründung angeben.", statusCode: StatusCodes.Status409Conflict,
                extensions: new Dictionary<string, object?> { ["befunde"] = befunde });
        }

        var uebergangen = befunde.Count > 0 ? $"{string.Join(" ", befunde.Select(b => b.Text))} – Begründung: {uebergehen}" : "";
        var bemerkung = (req.Bemerkung ?? "").Trim();
        var bl = new Belegung
        {
            PlatzId = platz.Id, BootId = boot.Id, Von = req.Von, Bis = req.Bis, Art = req.Art, ErstelltVon = user.KontoId(),
            Bemerkung = bemerkung.Length > 500 ? bemerkung[..500] : bemerkung,
            Uebergangen = uebergangen.Length > 500 ? uebergangen[..500] : uebergangen,
        };
        db.Belegungen.Add(bl);
        var zeitraum = req.Bis is { } b ? $"{Historie.Tag(req.Von)}–{Historie.Tag(b)}" : $"ab {Historie.Tag(req.Von)}";
        var ort = platz.Bereich!.Anlage == Anlage.Hafen ? "Liegeplatz" : "Winterlagerplatz";
        Historie.Eintragen(db, boot.EignerId, req.Von, EreignisArt.Liegeplatz,
            $"{ort} {platz.Bereich.Name} {platz.Nummer} vergeben ({ArtText[req.Art]}, {zeitraum}), Boot „{boot.Name}“."
            + (uebergangen.Length > 0 ? $" Warnungen übergangen: {uebergangen}" : ""), user.KontoId(), zeit.Jetzt);

        // Wartet der Eigner auf einen Platz dieser Anlage, ist das erledigt.
        if (req.Art == BelegungsArt.Saison)
        {
            var warte = await db.Warteliste
                .Where(w => w.MitgliedId == boot.EignerId && w.Anlage == platz.Bereich.Anlage && w.Status == WarteStatus.Wartend).ToListAsync(ct);
            foreach (var w in warte)
            {
                w.Status = WarteStatus.Vergeben;
                Historie.Eintragen(db, boot.EignerId, zeit.Heute, EreignisArt.Liegeplatz, $"Von der Warteliste {w.Anlage} gestrichen (Platz vergeben).",
                    user.KontoId(), zeit.Jetzt);
            }
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.Created($"/api/hafen/belegungen/{bl.Id}", new { bl.Id, befunde });
    }

    private static async Task<IResult> BeendenAsync(Guid id, BeendenRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var bl = await db.Belegungen.FindAsync([id], ct);
        if (bl is null)
        {
            return Results.NotFound();
        }

        if (req.Bis < bl.Von || (bl.Bis is { } alt && req.Bis > alt))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["bis"] = ["Das Ende muss im Zeitraum der Belegung liegen."] });
        }

        bl.Bis = req.Bis;
        var info = await (from p in db.Plaetze
                          join be in db.Bereiche on p.BereichId equals be.Id
                          from b in db.Boote
                          where p.Id == bl.PlatzId && b.Id == bl.BootId
                          select new { Platz = be.Name + " " + p.Nummer, b.EignerId, Boot = b.Name }).FirstAsync(ct);
        Historie.Eintragen(db, info.EignerId, req.Bis, EreignisArt.Liegeplatz, $"Platz {info.Platz} zum {Historie.Tag(req.Bis)} beendet, Boot „{info.Boot}“.",
            user.KontoId(), zeit.Jetzt);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    // ---------- Warteliste ----------

    private static async Task<List<WarteDto>> WarteAsync(VereinDbContext db, IQueryable<Wartelisteneintrag> q, CancellationToken ct)
    {
        var liste = await (from w in q.AsNoTracking()
                           join m in db.Mitglieder on w.MitgliedId equals m.Id
                           orderby w.Anlage, w.Eingang, w.Id
                           select new { w, m.Mitgliedsnummer, Name = m.Nachname + ", " + m.Vorname, Boote = db.Boote.Count(b => b.EignerId == m.Id) })
            .ToListAsync(ct);
        // Rang = Position unter den Wartenden derselben Anlage nach Eingangsdatum (Standardregel, Architektur 5.3).
        var raenge = (await db.Warteliste.AsNoTracking().Where(w => w.Status == WarteStatus.Wartend).OrderBy(w => w.Eingang).ThenBy(w => w.Id)
                .Select(w => new { w.Id, w.Anlage }).ToListAsync(ct))
            .GroupBy(w => w.Anlage).SelectMany(g => g.Select((w, i) => (w.Id, Rang: i + 1))).ToDictionary(x => x.Id, x => x.Rang);
        return liste.Select(x => new WarteDto(x.w.Id, raenge.GetValueOrDefault(x.w.Id), x.w.MitgliedId, x.Mitgliedsnummer, x.Name, x.w.Anlage,
            x.w.Eingang, x.w.WunschLaenge, x.w.WunschBreite, x.w.WunschTiefgang, x.w.Bemerkung, x.w.Status, x.Boote)).ToList();
    }

    private static async Task<IResult> WartelisteAsync(VereinDbContext db, Anlage? anlage, bool alle = false, CancellationToken ct = default) =>
        Results.Ok(await WarteAsync(db, db.Warteliste.Where(w => (anlage == null || w.Anlage == anlage) && (alle || w.Status == WarteStatus.Wartend)), ct));

    private static async Task<IResult> WarteAnlegenAsync(WarteRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        if (!await db.Mitglieder.AnyAsync(m => m.Id == req.MitgliedId, ct))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["mitgliedId"] = ["Bitte ein Mitglied wählen."] });
        }

        if (await db.Warteliste.AnyAsync(w => w.MitgliedId == req.MitgliedId && w.Anlage == req.Anlage && w.Status == WarteStatus.Wartend, ct))
        {
            return Results.Problem("Das Mitglied steht für diese Anlage schon auf der Warteliste.", statusCode: StatusCodes.Status409Conflict);
        }

        var bemerkung = (req.Bemerkung ?? "").Trim();
        var w = new Wartelisteneintrag
        {
            MitgliedId = req.MitgliedId, Anlage = req.Anlage, Eingang = req.Eingang ?? zeit.Heute, WunschLaenge = req.WunschLaenge,
            WunschBreite = req.WunschBreite, WunschTiefgang = req.WunschTiefgang, Status = WarteStatus.Wartend,
            Bemerkung = bemerkung.Length > 500 ? bemerkung[..500] : bemerkung,
        };
        db.Warteliste.Add(w);
        Historie.Eintragen(db, w.MitgliedId, w.Eingang, EreignisArt.Liegeplatz,
            $"Auf die Warteliste {(w.Anlage == Anlage.Hafen ? "Liegeplatz" : "Winterlager")} aufgenommen.", user.KontoId(), zeit.Jetzt);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/hafen/warteliste/{w.Id}", new { w.Id });
    }

    private static async Task<IResult> WarteStatusAsync(Guid id, StatusRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var w = await db.Warteliste.FindAsync([id], ct);
        if (w is null)
        {
            return Results.NotFound();
        }

        if (w.Status != req.Status)
        {
            Historie.Eintragen(db, w.MitgliedId, zeit.Heute, EreignisArt.Liegeplatz, req.Status switch
            {
                WarteStatus.Zurueckgezogen => $"Wartelisteneintrag {w.Anlage} zurückgezogen.",
                WarteStatus.Vergeben => $"Wartelisteneintrag {w.Anlage} erledigt (Platz vergeben).",
                _ => $"Wartelisteneintrag {w.Anlage} wieder aktiv.",
            }, user.KontoId(), zeit.Jetzt);
            w.Status = req.Status;
            await db.SaveChangesAsync(ct);
        }

        return Results.NoContent();
    }

    // ---------- Mitglied ----------

    private static async Task<MeinHafen> FuerMitgliedAsync(VereinDbContext db, Guid mitgliedId, DateOnly heute, CancellationToken ct)
    {
        var boote = await BootDtosAsync(db, db.Boote.Where(b => b.EignerId == mitgliedId), heute, ct);
        var belegungen = await (from bl in db.Belegungen
                                join b in db.Boote on bl.BootId equals b.Id
                                join p in db.Plaetze on bl.PlatzId equals p.Id
                                join be in db.Bereiche on p.BereichId equals be.Id
                                where b.EignerId == mitgliedId
                                orderby bl.Von descending
                                select new MeineBelegung(bl.Id, be.Name, be.Anlage, p.Nummer, b.Name, bl.Von, bl.Bis, bl.Art)).ToListAsync(ct);
        var warte = await WarteAsync(db, db.Warteliste.Where(w => w.MitgliedId == mitgliedId), ct);
        return new MeinHafen(boote, belegungen, warte);
    }

    /// <summary>
    /// Gebühren für den Beitragslauf: Hafen je Saisonbelegung, die das Jahr berührt; Winterlager je Winter, der im
    /// Jahr beginnt. Betrag = Bootslänge × Satz (vereinfachte Gebührenordnung, Architektur 5.3).
    /// </summary>
    private sealed class Gebuehren(IOptions<AppOptions> options) : IZusatzbetragQuelle
    {
        public string ModulKey => "hafen";

        public async Task<IReadOnlyList<Zusatzbetrag>> BetraegeAsync(VereinDbContext db, int jahr, CancellationToken ct)
        {
            var anfang = new DateOnly(jahr, 1, 1);
            var ende = new DateOnly(jahr, 12, 31);
            var o = options.Value;
            var liste = await (from bl in db.Belegungen
                               join b in db.Boote on bl.BootId equals b.Id
                               join p in db.Plaetze on bl.PlatzId equals p.Id
                               join be in db.Bereiche on p.BereichId equals be.Id
                               where bl.Art == BelegungsArt.Saison
                                   && ((be.Anlage == Anlage.Hafen && bl.Von <= ende && (bl.Bis == null || bl.Bis >= anfang))
                                       || (be.Anlage == Anlage.Winterlager && bl.Von >= anfang && bl.Von <= ende))
                               select new { bl.Id, b.EignerId, Boot = b.Name, b.Laenge, be.Anlage, Platz = be.Name + " " + p.Nummer })
                .AsNoTracking().ToListAsync(ct);
            var de = System.Globalization.CultureInfo.GetCultureInfo("de-DE");
            return liste.Select(x => x.Anlage == Anlage.Hafen
                    ? new Zusatzbetrag(x.EignerId, Herkunft.Liegeplatz, x.Id,
                        $"Liegeplatz {jahr} {x.Platz} („{x.Boot}“, {x.Laenge.ToString("0.00", de)} m)", Math.Round(x.Laenge * o.HafenGebuehrJeMeter, 2))
                    : new Zusatzbetrag(x.EignerId, Herkunft.Winterlager, x.Id,
                        $"Winterlager {jahr}/{(jahr + 1) % 100:00} {x.Platz} („{x.Boot}“)", Math.Round(x.Laenge * o.WinterlagerGebuehrJeMeter, 2)))
                .ToList();
        }
    }
}
