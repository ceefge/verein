using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Verein.Api.Auth;
using Verein.Api.Dokumente;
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
        IReadOnlyList<TeilnehmerDto> Teilnehmer, AnmeldeStatus? MeinStatus, bool DarfBearbeiten, string? AnmeldeHinweis, int SerieAnstehend);

    public sealed record SerieRequest(int IntervallWochen, DateOnly Bis);

    public sealed record TerminRequest(string? Titel, string? Beschreibung, string? Ort, DateTimeOffset Beginn, DateTimeOffset Ende,
        bool Ganztags, string? Kategorie, Sichtbarkeit Sichtbarkeit, Guid? GruppeId, bool AnmeldungMoeglich, int? Teilnehmerlimit,
        DateTimeOffset? Anmeldeschluss, bool Abgesagt, uint Version, SerieRequest? Serie, AenderungsUmfang? Umfang = null);

    /// <summary>Beim Ändern eines Serientermins: nur dieser Termin oder die ganze Serie (dieser und alle noch anstehenden).</summary>
    public enum AenderungsUmfang
    {
        Termin = 0,
        Serie = 1,
    }

    public sealed record AnmeldenRequest(string? Kommentar);

    public void MapEndpoints(RouteGroupBuilder group)
    {
        ArgumentNullException.ThrowIfNull(group);

        group.MapGet("/", ListeAsync);
        group.MapGet("/kalender.pdf", KalenderPdfAsync);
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

    internal static async Task<IResult> ListeAsync(DateTimeOffset von, DateTimeOffset bis, ClaimsPrincipal user, VereinDbContext db,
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

    /// <summary>
    /// Kalender als PDF (Tag, Woche, Monat, Jahr) um das Datum; nur sichtbare Termine, optional nur eigene Anmeldungen. Mit
    /// <paramref name="reservierungen"/> (und aktivem Modul Boote) stehen die sichtbaren Bootsreservierungen dabei, optional nur eigene.
    /// </summary>
    private static async Task<IResult> KalenderPdfAsync(string? ansicht, DateOnly? datum, bool? nurMeine, bool? reservierungen,
        bool? nurMeineReservierungen, ClaimsPrincipal user, VereinDbContext db, ModulStatus module, IOptions<AppOptions> options, TimeProvider clock,
        CancellationToken ct)
    {
        var zone = options.Value.Zone;
        var heute = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
        var a = KalenderAnsicht.Monat;
        if (ansicht is not null && (!Enum.TryParse(ansicht, ignoreCase: true, out a) || !Enum.IsDefined(a) || int.TryParse(ansicht, out _)))
        {
            return Results.Problem("Ansicht muss Tag, Woche, Monat oder Jahr sein.", statusCode: StatusCodes.Status400BadRequest);
        }

        var d = datum ?? heute;
        var (von, bis) = KalenderPdf.Zeitraum(a, d);
        DateTimeOffset Utc(DateOnly tag)
        {
            var lokal = tag.ToDateTime(TimeOnly.MinValue);
            return new DateTimeOffset(lokal, zone.GetUtcOffset(lokal));
        }

        var anfang = Utc(von);
        var ende = Utc(bis);
        var kontoId = user.KontoId();
        var q = (await SichtbarAsync(db, user, ct)).Where(t => t.Beginn < ende && t.Ende > anfang);
        if (nurMeine == true)
        {
            q = q.Where(t => db.Anmeldungen.Any(x => x.TerminId == t.Id && x.KontoId == kontoId));
        }

        var termine = (await q.OrderBy(t => t.Beginn).ToListAsync(ct))
            .Select(t => new KalenderPdf.Eintrag(TimeZoneInfo.ConvertTime(t.Beginn, zone).DateTime, TimeZoneInfo.ConvertTime(t.Ende, zone).DateTime,
                t.Ganztags, t.Titel, t.Ort, t.Kategorie, t.Beschreibung, t.Abgesagt))
            .ToList();
        var hinweise = new List<string>();
        if (nurMeine == true)
        {
            hinweise.Add("nur meine Anmeldungen");
        }

        if (reservierungen == true && module.IstAktiv("boote"))
        {
            var res = await Boote.Reservierungen.KalenderAsync(db, user, anfang, ende, nurMeineReservierungen == true, heute, ct);
            termine.AddRange(res.Select(r => new KalenderPdf.Eintrag(TimeZoneInfo.ConvertTime(r.Von, zone).DateTime,
                TimeZoneInfo.ConvertTime(r.Bis, zone).DateTime, false, $"{r.Boot} – {r.Name}", "", KalenderPdf.Reservierung, r.Bemerkung, false)));
            termine = termine.OrderBy(t => t.Beginn).ToList();
            hinweise.Add(nurMeineReservierungen == true ? "mit meinen Bootsreservierungen" : "mit Bootsreservierungen");
        }

        var pdf = KalenderPdf.Erzeugen(a, d, termine, hinweise.Count > 0 ? string.Join(", ", hinweise) : null, heute, options.Value.Verein);
        var name = a switch
        {
            KalenderAnsicht.Tag => $"{d:yyyy-MM-dd}",
            KalenderAnsicht.Woche => $"{von:yyyy}-KW{System.Globalization.ISOWeek.GetWeekOfYear(von.ToDateTime(TimeOnly.MinValue)):00}",
            KalenderAnsicht.Monat => $"{von:yyyy-MM}",
            _ => $"{von:yyyy}",
        };
        await Protokollierung.Protokoll.ExportAsync(db, "Kalender (PDF)", $"{a} {name}", ct);
        return Results.File(pdf, "application/pdf", $"Kalender-{name}.pdf");
    }

    internal static async Task<IResult> DetailAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, TimeProvider clock, CancellationToken ct)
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

        var jetzt = clock.GetUtcNow();
        var serieAnstehend = t.SerieId is { } sid ? await db.Termine.CountAsync(x => x.SerieId == sid && (x.Id == t.Id || x.Ende > jetzt), ct) : 0;
        return Results.Ok(new TerminDto(t.Id, t.Titel, t.Beschreibung, t.Ort, t.Beginn, t.Ende, t.Ganztags, t.Kategorie, t.Sichtbarkeit,
            t.GruppeId, gruppeName, t.AnmeldungMoeglich, t.Teilnehmerlimit, t.Anmeldeschluss, t.SerieId, t.Abgesagt, t.Version,
            teilnehmer, mein, user.HatRecht(Rechte.EventsBearbeiten), hinweis, serieAnstehend));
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

    /// <summary>
    /// Termin ändern. Bei einem Serientermin mit <see cref="AenderungsUmfang.Serie"/> gelten die Änderungen für diesen und alle noch
    /// anstehenden Termine der Serie (Zeit als Verschiebung in Vereinszeit, Dauer und Anmeldeschluss-Vorlauf wie hier). Ein
    /// einzelner Termin mit <see cref="TerminRequest.Serie"/> wird zur Serie: Er bleibt der erste, die weiteren werden angelegt.
    /// </summary>
    private static async Task<IResult> AendernAsync(Guid id, TerminRequest req, ClaimsPrincipal user, VereinDbContext db, IOptions<AppOptions> options,
        TimeProvider clock, CancellationToken ct)
    {
        var t = await db.Termine.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (t is null)
        {
            return Results.NotFound();
        }

        var umwandeln = req.Serie is not null && t.SerieId is null;
        if (Pruefen(umwandeln ? req : req with { Serie = null }) is { } fehler)
        {
            return Results.ValidationProblem(fehler);
        }

        var zone = options.Value.Zone;
        var jetzt = clock.GetUtcNow();
        IReadOnlyList<(DateTimeOffset Beginn, DateTimeOffset Ende)> weitere = [];
        if (umwandeln)
        {
            var reihe = SerienTermine.Woechentlich(req.Beginn, req.Ende, req.Serie!.IntervallWochen, req.Serie.Bis, zone);
            if (reihe.Count < 2)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["serie"] = ["Bis zum gewählten Datum ergibt sich kein weiterer Termin. Bitte ein späteres Enddatum wählen."],
                });
            }

            weitere = reihe.Skip(1).ToList();
        }

        db.Entry(t).Property(x => x.Version).OriginalValue = req.Version;
        var vorherT = t.Abgesagt;

        // Betroffene Termine: dieser, bei „ganze Serie“ zusätzlich alle noch anstehenden der Serie.
        var betroffen = new List<Termin> { t };
        if (req.Umfang == AenderungsUmfang.Serie && t.SerieId is { } serie)
        {
            betroffen.AddRange(await db.Termine.Where(x => x.SerieId == serie && x.Id != t.Id && x.Ende > jetzt).OrderBy(x => x.Beginn).ToListAsync(ct));
        }

        var verschiebung = SerienTermine.LokalerAbstand(t.Beginn, req.Beginn, zone);
        var dauer = req.Ende - req.Beginn;
        var vorlauf = req.Anmeldeschluss is { } schluss ? req.Beginn - schluss : (TimeSpan?)null;
        var vorher = betroffen.ToDictionary(x => x.Id, x => (x.Beginn, x.Ende, x.Ort, x.Abgesagt));
        foreach (var x in betroffen)
        {
            var abgesagt = x.Abgesagt;
            Uebernehmen(x, req);
            if (x == t)
            {
                x.Beginn = req.Beginn;
                x.Ende = req.Ende;
                continue;
            }

            x.Beginn = SerienTermine.Verschieben(x.Beginn, verschiebung, zone);
            x.Ende = x.Beginn + dauer;
            if (vorlauf is { } v && x.AnmeldungMoeglich)
            {
                x.Anmeldeschluss = x.Beginn - v;
            }

            // Einzeln abgesagte Termine bleiben abgesagt, solange „abgesagt“ hier nicht umgeschaltet wurde.
            x.Abgesagt = req.Abgesagt != vorherT ? req.Abgesagt : abgesagt;
        }

        var neue = new List<Termin>();
        if (umwandeln)
        {
            t.SerieId = Guid.CreateVersion7();
            foreach (var (beginn, ende) in weitere)
            {
                var n = new Termin { Titel = "", Beginn = beginn, Ende = ende, SerieId = t.SerieId, ErstelltVon = user.KontoId() };
                Uebernehmen(n, req);
                if (vorlauf is { } v && n.AnmeldungMoeglich)
                {
                    n.Anmeldeschluss = beginn - v;
                }

                db.Termine.Add(n);
                neue.Add(n);
            }
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Results.Problem("Der Termin wurde inzwischen geändert. Bitte neu laden.", statusCode: StatusCodes.Status409Conflict);
        }

        // Wer einen Termin per Mail bekommen hat, erfährt Absage bzw. neue Zeit/neuen Ort (je Empfänger eine Mail).
        var abgesagtJetzt = betroffen.Where(x => x.Abgesagt && !vorher[x.Id].Abgesagt).ToList();
        var geaendert = betroffen.Where(x => !x.Abgesagt
            && (vorher[x.Id].Beginn != x.Beginn || vorher[x.Id].Ende != x.Ende || vorher[x.Id].Ort != x.Ort || vorher[x.Id].Abgesagt)).ToList();
        await TerminMails.AenderungAsync(db, abgesagtJetzt, abgesagt: true, options.Value, jetzt, ct);
        await TerminMails.AenderungAsync(db, geaendert, abgesagt: false, options.Value, jetzt, ct);
        if (neue.Count > 0 && !req.Abgesagt)
        {
            await TerminMails.EinladenAsync(db, neue, user.KontoId(), options.Value, jetzt, ct);
        }

        return Results.Ok(new { Anzahl = betroffen.Count, Neu = neue.Count });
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
        // Eine Mail je Empfänger, auch wenn mehrere Termine der Serie wegfallen.
        var weg = await db.Termine.AsNoTracking().Where(x => ids.Contains(x.Id) && !x.Abgesagt && x.Ende > clock.GetUtcNow()
            && db.TerminEinladungen.Any(e => e.TerminId == x.Id)).OrderBy(x => x.Beginn).ToListAsync(ct);
        await TerminMails.AenderungAsync(db, weg, abgesagt: true, options.Value, clock.GetUtcNow(), ct);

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
