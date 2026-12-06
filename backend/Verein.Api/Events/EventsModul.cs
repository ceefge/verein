using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Verein.Api.Auth;
using Verein.Api.Modulsystem;
using Verein.Core.Chat;
using Verein.Core.Events;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Events;

/// <summary>Termine und Kalender, Serientermine, Anmeldung mit Teilnehmerlimit und Warteliste.</summary>
public sealed class EventsModul : IVereinModul
{
    public string Key => "events";

    public string Name => "Termine";

    public IReadOnlyList<string> DependsOn => ["mitglieder"];

    public sealed record TerminListeDto(Guid Id, string Titel, DateTimeOffset Beginn, DateTimeOffset Ende, bool Ganztags,
        string Ort, string Kategorie, bool Abgesagt, bool AnmeldungMoeglich, int Angemeldet, int? Teilnehmerlimit,
        AnmeldeStatus? MeinStatus, bool Serie);

    public sealed record TeilnehmerDto(Guid KontoId, string Name, AnmeldeStatus Status, string Kommentar, DateTimeOffset Zeitpunkt);

    public sealed record TerminDto(Guid Id, string Titel, string Beschreibung, string Ort, DateTimeOffset Beginn, DateTimeOffset Ende,
        bool Ganztags, string Kategorie, Sichtbarkeit Sichtbarkeit, Guid? GruppeId, string? GruppeName, bool AnmeldungMoeglich,
        int? Teilnehmerlimit, DateTimeOffset? Anmeldeschluss, Guid? SerieId, bool Abgesagt, uint Version,
        IReadOnlyList<TeilnehmerDto> Teilnehmer, AnmeldeStatus? MeinStatus, bool DarfBearbeiten, string? AnmeldeHinweis);

    public sealed record SerieRequest(int IntervallWochen, DateOnly Bis);

    public sealed record TerminRequest(string? Titel, string? Beschreibung, string? Ort, DateTimeOffset Beginn, DateTimeOffset Ende,
        bool Ganztags, string? Kategorie, Sichtbarkeit Sichtbarkeit, Guid? GruppeId, bool AnmeldungMoeglich, int? Teilnehmerlimit,
        DateTimeOffset? Anmeldeschluss, bool Abgesagt, uint Version, SerieRequest? Serie);

    public sealed record AnmeldenRequest(string? Kommentar);

    public void MapEndpoints(RouteGroupBuilder group)
    {
        ArgumentNullException.ThrowIfNull(group);

        group.MapGet("/", ListeAsync);
        group.MapGet("/{id:guid}", DetailAsync);
        group.MapPost("/", AnlegenAsync).RequireRecht(Rechte.EventsBearbeiten);
        group.MapPut("/{id:guid}", AendernAsync).RequireRecht(Rechte.EventsBearbeiten);
        group.MapDelete("/{id:guid}", LoeschenAsync).RequireRecht(Rechte.EventsBearbeiten);
        group.MapPost("/{id:guid}/anmeldung", AnmeldenAsync);
        group.MapDelete("/{id:guid}/anmeldung", AbmeldenAsync);
        TerminMails.Map(group);
    }

    /// <summary>Termine, die das Konto sehen darf: für alle oder für eine seiner Gruppen.</summary>
    internal static async Task<IQueryable<Termin>> SichtbarAsync(VereinDbContext db, ClaimsPrincipal user, CancellationToken ct)
    {
        if (user.HatRecht(Rechte.EventsBearbeiten))
        {
            return db.Termine.AsNoTracking();
        }

        var kontoId = user.KontoId();
        var gruppen = await db.Mitglieder.Where(m => m.KontoId == kontoId)
            .SelectMany(m => m.Gruppen.Select(z => z.GruppeId)).ToListAsync(ct);
        return db.Termine.AsNoTracking()
            .Where(t => t.Sichtbarkeit == Sichtbarkeit.Mitglieder || (t.GruppeId != null && gruppen.Contains(t.GruppeId.Value)));
    }

    private static async Task<IResult> ListeAsync(DateTimeOffset von, DateTimeOffset bis, ClaimsPrincipal user, VereinDbContext db,
        CancellationToken ct)
    {
        if (bis <= von || bis - von > TimeSpan.FromDays(400))
        {
            return Results.Problem("Ungültiger Zeitraum.", statusCode: StatusCodes.Status400BadRequest);
        }

        var kontoId = user.KontoId();
        var q = await SichtbarAsync(db, user, ct);
        var liste = await q.Where(t => t.Beginn < bis && t.Ende >= von)
            .OrderBy(t => t.Beginn)
            .Select(t => new TerminListeDto(t.Id, t.Titel, t.Beginn, t.Ende, t.Ganztags, t.Ort, t.Kategorie, t.Abgesagt,
                t.AnmeldungMoeglich,
                db.Anmeldungen.Count(a => a.TerminId == t.Id && a.Status == AnmeldeStatus.Angemeldet),
                t.Teilnehmerlimit,
                db.Anmeldungen.Where(a => a.TerminId == t.Id && a.KontoId == kontoId).Select(a => (AnmeldeStatus?)a.Status).FirstOrDefault(),
                t.SerieId != null))
            .ToListAsync(ct);
        return Results.Ok(liste);
    }

    private static async Task<IResult> DetailAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var t = await (await SichtbarAsync(db, user, ct)).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (t is null)
        {
            return Results.NotFound();
        }

        var kontoId = user.KontoId();
        var teilnehmer = await db.Anmeldungen.AsNoTracking().Where(a => a.TerminId == id)
            .OrderBy(a => a.Status).ThenBy(a => a.Zeitpunkt)
            .Join(db.Konten, a => a.KontoId, k => k.Id, (a, k) => new TeilnehmerDto(k.Id, k.Name, a.Status, a.Kommentar, a.Zeitpunkt))
            .ToListAsync(ct);
        var gruppeName = t.GruppeId is { } g ? await db.Gruppen.Where(x => x.Id == g).Select(x => x.Name).FirstOrDefaultAsync(ct) : null;
        var mein = teilnehmer.FirstOrDefault(x => x.KontoId == kontoId)?.Status;
        var angemeldet = teilnehmer.Count(x => x.Status == AnmeldeStatus.Angemeldet);
        var hinweis = mein is null && t.AnmeldungMoeglich ? AnmeldePruefung.Pruefe(t, angemeldet, clock.GetUtcNow()) switch
        {
            { Art: AnmeldeErgebnisArt.Abgelehnt } e => e.Grund,
            { Art: AnmeldeErgebnisArt.Warteliste } => "Der Termin ist voll – Anmeldung auf die Warteliste.",
            _ => null,
        } : null;

        return Results.Ok(new TerminDto(t.Id, t.Titel, t.Beschreibung, t.Ort, t.Beginn, t.Ende, t.Ganztags, t.Kategorie, t.Sichtbarkeit,
            t.GruppeId, gruppeName, t.AnmeldungMoeglich, t.Teilnehmerlimit, t.Anmeldeschluss, t.SerieId, t.Abgesagt, t.Version,
            teilnehmer, mein, user.HatRecht(Rechte.EventsBearbeiten), hinweis));
    }

    private static Dictionary<string, string[]>? Pruefen(TerminRequest req)
    {
        var fehler = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(req.Titel))
        {
            fehler["titel"] = ["Bitte einen Titel angeben."];
        }

        if (req.Ende < req.Beginn)
        {
            fehler["ende"] = ["Das Ende liegt vor dem Beginn."];
        }

        if (req.Sichtbarkeit == Sichtbarkeit.Gruppe && req.GruppeId is null)
        {
            fehler["gruppeId"] = ["Bitte eine Gruppe wählen."];
        }

        if (req.Teilnehmerlimit is < 1)
        {
            fehler["teilnehmerlimit"] = ["Das Limit muss mindestens 1 sein."];
        }

        if (req.Serie is { } s && (s.IntervallWochen is < 1 or > 8))
        {
            fehler["serie"] = ["Das Intervall muss zwischen 1 und 8 Wochen liegen."];
        }

        return fehler.Count > 0 ? fehler : null;
    }

    private static void Uebernehmen(Termin t, TerminRequest req)
    {
        t.Titel = req.Titel!.Trim();
        t.Beschreibung = (req.Beschreibung ?? "").Trim();
        t.Ort = (req.Ort ?? "").Trim();
        t.Ganztags = req.Ganztags;
        t.Kategorie = (req.Kategorie ?? "").Trim();
        t.Sichtbarkeit = req.Sichtbarkeit;
        t.GruppeId = req.Sichtbarkeit == Sichtbarkeit.Gruppe ? req.GruppeId : null;
        t.AnmeldungMoeglich = req.AnmeldungMoeglich;
        t.Teilnehmerlimit = req.AnmeldungMoeglich ? req.Teilnehmerlimit : null;
        t.Anmeldeschluss = req.AnmeldungMoeglich ? req.Anmeldeschluss : null;
        t.Abgesagt = req.Abgesagt;
    }

    private static async Task<IResult> AnlegenAsync(TerminRequest req, ClaimsPrincipal user, VereinDbContext db,
        IOptions<AppOptions> options, TimeProvider clock, CancellationToken ct)
    {
        if (Pruefen(req) is { } fehler)
        {
            return Results.ValidationProblem(fehler);
        }

        var termine = req.Serie is { } s
            ? SerienTermine.Woechentlich(req.Beginn, req.Ende, s.IntervallWochen, s.Bis, options.Value.Zone)
            : [(req.Beginn, req.Ende)];
        var serieId = termine.Count > 1 ? Guid.CreateVersion7() : (Guid?)null;
        var schlussVorlauf = req.Anmeldeschluss is { } schluss ? req.Beginn - schluss : (TimeSpan?)null;

        Guid? ersteId = null;
        var neue = new List<Termin>();
        foreach (var (beginn, ende) in termine)
        {
            var t = new Termin { Titel = "", Beginn = beginn, Ende = ende, SerieId = serieId, ErstelltVon = user.KontoId() };
            Uebernehmen(t, req);
            // Anmeldeschluss je Termin mit gleichem Vorlauf wie beim ersten.
            if (schlussVorlauf is { } v && t.AnmeldungMoeglich)
            {
                t.Anmeldeschluss = beginn - v;
            }

            db.Termine.Add(t);
            neue.Add(t);
            ersteId ??= t.Id;
        }

        await db.SaveChangesAsync(ct);
        if (!req.Abgesagt)
        {
            await TerminMails.EinladenAsync(db, neue, user.KontoId(), options.Value, clock.GetUtcNow(), ct);
        }

        return Results.Created($"/api/events/{ersteId}", new { Id = ersteId, Anzahl = termine.Count });
    }

    private static async Task<IResult> AendernAsync(Guid id, TerminRequest req, VereinDbContext db, IOptions<AppOptions> options,
        TimeProvider clock, CancellationToken ct)
    {
        var t = await db.Termine.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (t is null)
        {
            return Results.NotFound();
        }

        if (Pruefen(req with { Serie = null }) is { } fehler)
        {
            return Results.ValidationProblem(fehler);
        }

        db.Entry(t).Property(x => x.Version).OriginalValue = req.Version;
        var vorher = (t.Beginn, t.Ende, t.Ort, t.Abgesagt);
        Uebernehmen(t, req);
        t.Beginn = req.Beginn;
        t.Ende = req.Ende;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Results.Problem("Der Termin wurde inzwischen geändert. Bitte neu laden.", statusCode: StatusCodes.Status409Conflict);
        }

        // Wer den Termin per Mail bekommen hat, erfährt Absage bzw. neue Zeit/neuen Ort.
        if (t.Abgesagt && !vorher.Abgesagt)
        {
            await TerminMails.AenderungAsync(db, t, abgesagt: true, options.Value, clock.GetUtcNow(), ct);
        }
        else if (!t.Abgesagt && (vorher.Beginn != t.Beginn || vorher.Ende != t.Ende || vorher.Ort != t.Ort || vorher.Abgesagt))
        {
            await TerminMails.AenderungAsync(db, t, abgesagt: false, options.Value, clock.GetUtcNow(), ct);
        }

        return Results.NoContent();
    }

    /// <summary>Einen Termin löschen; mit <c>folgende=true</c> auch alle späteren Termine derselben Serie.</summary>
    private static async Task<IResult> LoeschenAsync(Guid id, bool? folgende, VereinDbContext db, IOptions<AppOptions> options, TimeProvider clock,
        CancellationToken ct)
    {
        var t = await db.Termine.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (t is null)
        {
            return Results.NotFound();
        }

        var betroffen = folgende == true && t.SerieId is { } serie
            ? db.Termine.Where(x => x.SerieId == serie && x.Beginn >= t.Beginn)
            : db.Termine.Where(x => x.Id == id);
        var ids = await betroffen.Select(x => x.Id).ToListAsync(ct);

        // Wer den Termin per Mail bekommen hat, erfährt die Absage (und der Kalendereintrag verschwindet).
        foreach (var weg in await db.Termine.AsNoTracking().Where(x => ids.Contains(x.Id) && !x.Abgesagt && x.Ende > clock.GetUtcNow()
                     && db.TerminEinladungen.Any(e => e.TerminId == x.Id)).ToListAsync(ct))
        {
            await TerminMails.AenderungAsync(db, weg, abgesagt: true, options.Value, clock.GetUtcNow(), ct);
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Termin-Kanäle im Chat mit löschen (kein Fremdschlüssel, weil der Bezug je nach Kanalart wechselt).
        await db.Kanaele.Where(k => k.Art == KanalArt.Event && k.BezugId != null && ids.Contains(k.BezugId.Value)).ExecuteDeleteAsync(ct);
        var anzahl = await db.Termine.Where(x => ids.Contains(x.Id)).ExecuteDeleteAsync(ct);
        await tx.CommitAsync(ct);
        return Results.Ok(new { Anzahl = anzahl });
    }

    private static async Task<IResult> AnmeldenAsync(Guid id, AnmeldenRequest? req, ClaimsPrincipal user, VereinDbContext db,
        TimeProvider clock, CancellationToken ct)
    {
        if (await (await SichtbarAsync(db, user, ct)).AllAsync(x => x.Id != id, ct))
        {
            return Results.NotFound();
        }

        return await AnmeldenKernAsync(db, id, user.KontoId(), req?.Kommentar, clock, ct);
    }

    /// <summary>Anmeldung eines Kontos (Limit, Warteliste, Anmeldeschluss); auch für Zusagen per Mail-Link.</summary>
    internal static async Task<IResult> AnmeldenKernAsync(VereinDbContext db, Guid id, Guid kontoId, string? kommentarText, TimeProvider clock,
        CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Termin sperren, damit zwei gleichzeitige Anmeldungen das Limit nicht überschreiten.
        var t = await db.Termine.FromSql($"SELECT *, xmin FROM events.termine WHERE id = {id} FOR UPDATE").AsNoTracking().FirstAsync(ct);
        if (await db.Anmeldungen.AnyAsync(a => a.TerminId == id && a.KontoId == kontoId, ct))
        {
            return Results.Problem("Du bist bereits angemeldet.", statusCode: StatusCodes.Status409Conflict);
        }

        var angemeldet = await db.Anmeldungen.CountAsync(a => a.TerminId == id && a.Status == AnmeldeStatus.Angemeldet, ct);
        var ergebnis = AnmeldePruefung.Pruefe(t, angemeldet, clock.GetUtcNow());
        if (ergebnis.Art == AnmeldeErgebnisArt.Abgelehnt)
        {
            return Results.Problem(ergebnis.Grund, statusCode: StatusCodes.Status409Conflict);
        }

        var kommentar = (kommentarText ?? "").Trim();
        db.Anmeldungen.Add(new Anmeldung
        {
            TerminId = id, KontoId = kontoId, Zeitpunkt = clock.GetUtcNow(),
            Status = ergebnis.Art == AnmeldeErgebnisArt.Warteliste ? AnmeldeStatus.Warteliste : AnmeldeStatus.Angemeldet,
            Kommentar = kommentar.Length > 500 ? kommentar[..500] : kommentar,
        });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.Ok(new { Status = ergebnis.Art.ToString() });
    }

    private static Task<IResult> AbmeldenAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, CancellationToken ct) =>
        AbmeldenKernAsync(db, id, user.KontoId(), ct);

    /// <summary>Abmelden und Warteliste nachrücken lassen; auch für Absagen per Mail-Link.</summary>
    internal static async Task<IResult> AbmeldenKernAsync(VereinDbContext db, Guid id, Guid kontoId, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var t = await db.Termine.FromSql($"SELECT *, xmin FROM events.termine WHERE id = {id} FOR UPDATE").AsNoTracking().FirstOrDefaultAsync(ct);
        if (t is null || await db.Anmeldungen.Where(a => a.TerminId == id && a.KontoId == kontoId).ExecuteDeleteAsync(ct) == 0)
        {
            return Results.NotFound();
        }

        // Freie Plätze von der Warteliste nachrücken lassen (in Reihenfolge der Anmeldung).
        var angemeldet = await db.Anmeldungen.CountAsync(a => a.TerminId == id && a.Status == AnmeldeStatus.Angemeldet, ct);
        var warteliste = await db.Anmeldungen.Where(a => a.TerminId == id && a.Status == AnmeldeStatus.Warteliste)
            .OrderBy(a => a.Zeitpunkt).ToListAsync(ct);
        foreach (var a in warteliste.Take(AnmeldePruefung.Nachruecker(t, angemeldet, warteliste.Count)))
        {
            a.Status = AnmeldeStatus.Angemeldet;
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.NoContent();
    }
}
