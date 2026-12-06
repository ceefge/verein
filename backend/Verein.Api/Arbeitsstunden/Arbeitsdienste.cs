using System.Globalization;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Verein.Api.Auth;
using Verein.Api.Chat;
using Verein.Api.Events;
using Verein.Api.Mitglieder;
using Verein.Api.Modulsystem;
using Verein.Core.Arbeitsdienst;
using Verein.Core.Chat;
using Verein.Core.Events;
using Verein.Core.Mitglieder;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Arbeitsstunden;

/// <summary>
/// Arbeitsdienste: Ein Funktionsträger lädt ein (Termin im Kalender mit Anmeldung, Einladung im Chat), Mitglieder
/// sagen zu und reichen nach dem Dienst ihre Stunden ein; der Einladende bestätigt oder weist mit Begründung zurück.
/// </summary>
public static class Arbeitsdienste
{
    public const string Kategorie = "Arbeitsdienst";
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    public sealed record DienstZeile(Guid Id, string Titel, DateTimeOffset Beginn, DateTimeOffset Ende, string Ort, string Einladender,
        int Angemeldet, int? Teilnehmerlimit, AnmeldeStatus? MeinStatus, EinsatzStatus? MeineStunden, int ZuPruefen, bool Abgesagt, bool Vorbei);

    public sealed record EinsatzKurz(Guid Id, decimal Stunden, string Taetigkeit, EinsatzStatus Status, string Begruendung);

    public sealed record TeilnehmerZeile(Guid KontoId, string Name, Guid? MitgliedId, AnmeldeStatus Status, string Kommentar, EinsatzKurz? Einsatz);

    public sealed record DienstDto(Guid Id, string Titel, string Beschreibung, string Ort, DateTimeOffset Beginn, DateTimeOffset Ende,
        Guid EinladenderId, string Einladender, string? Gruppe, int? Teilnehmerlimit, DateTimeOffset? Anmeldeschluss, bool Abgesagt, bool Vorbei,
        decimal Dauer, bool DarfPruefen, AnmeldeStatus? MeinStatus, EinsatzKurz? MeinEinsatz, bool BinMitglied, IReadOnlyList<TeilnehmerZeile> Teilnehmer);

    public sealed record EinladenRequest(string? Titel, string? Beschreibung, string? Ort, DateTimeOffset Beginn, DateTimeOffset Ende,
        int? Teilnehmerlimit, Guid? GruppeId, DateTimeOffset? Anmeldeschluss);

    public sealed record StundenRequest(decimal Stunden, string? Taetigkeit);

    public sealed record ErfassenRequest(Guid MitgliedId, decimal Stunden, string? Taetigkeit);

    public static void Map(RouteGroupBuilder group)
    {
        var d = group.MapGroup("/dienste");
        d.MapGet("/", ListeAsync);
        d.MapGet("/{id:guid}", DetailAsync);
        d.MapPost("/", EinladenAsync).RequireRecht(Rechte.ArbeitsdienstEinladen);
        d.MapPost("/{id:guid}/absagen", AbsagenAsync);
        d.MapPost("/{id:guid}/stunden", EinreichenAsync);
        d.MapPost("/{id:guid}/erfassen", ErfassenAsync);
    }

    /// <summary>Einladender (Ersteller des Termins) oder allgemeines Bestätigungsrecht.</summary>
    public static bool DarfPruefen(ClaimsPrincipal user, Termin? t) =>
        user.HatRecht(Rechte.ArbeitsstundenBestaetigen) || (t is not null && t.ErstelltVon == user.KontoId());

    private static async Task<IResult> ListeAsync(string? zeitraum, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var kontoId = user.KontoId();
        var jetzt = zeit.Jetzt;
        var mitgliedId = await db.Mitglieder.Where(m => m.KontoId == kontoId).Select(m => (Guid?)m.Id).FirstOrDefaultAsync(ct);
        var alle = user.HatRecht(Rechte.ArbeitsstundenBestaetigen);
        var q = (await EventsModul.SichtbarAsync(db, user, ct)).Where(t => t.Kategorie == Kategorie);
        q = zeitraum == "vergangen"
            ? q.Where(t => t.Ende < jetzt && t.Ende > jetzt.AddDays(-400)).OrderByDescending(t => t.Beginn)
            : q.Where(t => t.Ende >= jetzt).OrderBy(t => t.Beginn);
        var liste = await q.Take(100).Select(t => new DienstZeile(t.Id, t.Titel, t.Beginn, t.Ende, t.Ort,
                db.Konten.Where(k => k.Id == t.ErstelltVon).Select(k => k.Name).FirstOrDefault() ?? "",
                db.Anmeldungen.Count(a => a.TerminId == t.Id && a.Status == AnmeldeStatus.Angemeldet), t.Teilnehmerlimit,
                db.Anmeldungen.Where(a => a.TerminId == t.Id && a.KontoId == kontoId).Select(a => (AnmeldeStatus?)a.Status).FirstOrDefault(),
                db.Arbeitseinsaetze.Where(e => e.TerminId == t.Id && e.MitgliedId == mitgliedId).Select(e => (EinsatzStatus?)e.Status).FirstOrDefault(),
                alle || t.ErstelltVon == kontoId ? db.Arbeitseinsaetze.Count(e => e.TerminId == t.Id && e.Status == EinsatzStatus.Erfasst) : 0,
                t.Abgesagt, t.Ende < jetzt))
            .ToListAsync(ct);
        return Results.Ok(liste);
    }

    private static async Task<IResult> DetailAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var t = await (await EventsModul.SichtbarAsync(db, user, ct)).FirstOrDefaultAsync(x => x.Id == id && x.Kategorie == Kategorie, ct);
        if (t is null)
        {
            return Results.NotFound();
        }

        var kontoId = user.KontoId();
        var darf = DarfPruefen(user, t);
        var einsaetze = await db.Arbeitseinsaetze.AsNoTracking().Where(e => e.TerminId == id)
            .Join(db.Mitglieder, e => e.MitgliedId, m => m.Id, (e, m) => new { e, m.KontoId }).ToListAsync(ct);
        var teilnehmer = await db.Anmeldungen.AsNoTracking().Where(a => a.TerminId == id)
            .OrderBy(a => a.Status).ThenBy(a => a.Zeitpunkt)
            .Join(db.Konten, a => a.KontoId, k => k.Id, (a, k) => new { a, k.Name })
            .Select(x => new { x.a.KontoId, x.Name, x.a.Status, x.a.Kommentar,
                MitgliedId = db.Mitglieder.Where(m => m.KontoId == x.a.KontoId).Select(m => (Guid?)m.Id).FirstOrDefault() })
            .ToListAsync(ct);
        static EinsatzKurz Kurz(Arbeitseinsatz e) => new(e.Id, e.Stunden, e.Taetigkeit, e.Status, e.Begruendung);
        var zeilen = teilnehmer.Select(x => new TeilnehmerZeile(x.KontoId, x.Name, darf ? x.MitgliedId : null, x.Status, x.Kommentar,
                darf ? einsaetze.Where(e => e.KontoId == x.KontoId).Select(e => Kurz(e.e)).FirstOrDefault() : null))
            .ToList();
        // Einreichungen ohne Zusage (z. B. spontan mitgeholfen) für den Einladenden mit anzeigen.
        if (darf)
        {
            var ohne = einsaetze.Where(e => e.KontoId is null || teilnehmer.All(x => x.KontoId != e.KontoId)).ToList();
            foreach (var e in ohne)
            {
                var name = await db.Mitglieder.Where(m => m.Id == e.e.MitgliedId).Select(m => m.Vorname + " " + m.Nachname).FirstAsync(ct);
                zeilen.Add(new TeilnehmerZeile(e.KontoId ?? Guid.Empty, name, e.e.MitgliedId, AnmeldeStatus.Angemeldet, "ohne Zusage", Kurz(e.e)));
            }
        }

        var mein = einsaetze.Where(e => e.KontoId == kontoId).Select(e => Kurz(e.e)).FirstOrDefault();
        var einladender = await db.Konten.Where(k => k.Id == t.ErstelltVon).Select(k => k.Name).FirstOrDefaultAsync(ct) ?? "";
        var gruppe = t.GruppeId is { } g ? await db.Gruppen.Where(x => x.Id == g).Select(x => x.Name).FirstOrDefaultAsync(ct) : null;
        var binMitglied = await db.Mitglieder.AnyAsync(m => m.KontoId == kontoId, ct);
        return Results.Ok(new DienstDto(t.Id, t.Titel, t.Beschreibung, t.Ort, t.Beginn, t.Ende, t.ErstelltVon, einladender, gruppe,
            t.Teilnehmerlimit, t.Anmeldeschluss, t.Abgesagt, t.Ende < zeit.Jetzt, Dauer(t), darf,
            teilnehmer.FirstOrDefault(x => x.KontoId == kontoId)?.Status, mein, binMitglied, zeilen));
    }

    private static decimal Dauer(Termin t) => Math.Round((decimal)(t.Ende - t.Beginn).TotalHours * 4, MidpointRounding.AwayFromZero) / 4;

    private static string Wann(Termin t, TimeZoneInfo zone)
    {
        var b = TimeZoneInfo.ConvertTime(t.Beginn, zone);
        var e = TimeZoneInfo.ConvertTime(t.Ende, zone);
        return $"{b.ToString("ddd, dd.MM.yyyy", De)}, {b:HH\\:mm}–{e:HH\\:mm} Uhr";
    }

    private static async Task<IResult> EinladenAsync(EinladenRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        ModulStatus module, ChatService chat, IOptions<AppOptions> options, CancellationToken ct)
    {
        var fehler = new Dictionary<string, string[]>();
        var titel = (req.Titel ?? "").Trim();
        if (titel.Length is 0 or > 200)
        {
            fehler["titel"] = ["Bitte einen Titel angeben."];
        }

        if (req.Ende <= req.Beginn || (req.Ende - req.Beginn).TotalHours > (double)Arbeitseinsatz.MaxStundenJeEinsatz)
        {
            fehler["ende"] = [$"Das Ende muss nach dem Beginn liegen (höchstens {Arbeitseinsatz.MaxStundenJeEinsatz} Stunden)."];
        }

        if (req.Beginn < zeit.Jetzt)
        {
            fehler["beginn"] = ["Einladungen nur für künftige Arbeitsdienste."];
        }

        if (req.Teilnehmerlimit is < 1)
        {
            fehler["teilnehmerlimit"] = ["Das Limit muss mindestens 1 sein."];
        }

        if (req.Anmeldeschluss is { } s && s > req.Beginn)
        {
            fehler["anmeldeschluss"] = ["Der Anmeldeschluss liegt nach dem Beginn."];
        }

        if (fehler.Count > 0)
        {
            return Results.ValidationProblem(fehler);
        }

        var gruppe = req.GruppeId is { } gid ? await db.Gruppen.FirstOrDefaultAsync(g => g.Id == gid, ct) : null;
        if (req.GruppeId is not null && gruppe is null)
        {
            return Results.NotFound();
        }

        var kontoId = user.KontoId();

        // Doppelt abgeschickt (zweiter Klick, Zurück-Taste, Wiederholung nach Netzfehler)? Gleicher Einladender, Titel und
        // Zeitraum → den vorhandenen Dienst zurückgeben statt einen zweiten anzulegen und erneut im Chat einzuladen.
        var vorhanden = await db.Termine.Where(x => x.Kategorie == Kategorie && x.ErstelltVon == kontoId && !x.Abgesagt
                && x.Titel == titel && x.Beginn == req.Beginn && x.Ende == req.Ende)
            .Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
        if (vorhanden is { } schonDa)
        {
            return Results.Ok(new { Id = schonDa, Vorhanden = true });
        }

        var t = new Termin
        {
            Titel = titel, Beschreibung = (req.Beschreibung ?? "").Trim(), Ort = (req.Ort ?? "").Trim(), Beginn = req.Beginn, Ende = req.Ende,
            Kategorie = Kategorie, Sichtbarkeit = gruppe is null ? Sichtbarkeit.Mitglieder : Sichtbarkeit.Gruppe, GruppeId = gruppe?.Id,
            AnmeldungMoeglich = true, Teilnehmerlimit = req.Teilnehmerlimit, Anmeldeschluss = req.Anmeldeschluss, ErstelltVon = kontoId,
        };
        db.Termine.Add(t);
        await db.SaveChangesAsync(ct);
        await TerminMails.EinladenAsync(db, [t], kontoId, options.Value, zeit.Jetzt, ct);

        if (module.IstAktiv("chat"))
        {
            var zone = options.Value.Zone;
            var link = $"/arbeitsstunden/dienst/{t.Id}";
            var platz = req.Teilnehmerlimit is { } l ? $" Es werden {l} Helfer gesucht." : "";
            var text = $"📣 Einladung zum Arbeitsdienst „{t.Titel}“ – {Wann(t, zone)}{(t.Ort.Length > 0 ? $", {t.Ort}" : "")}.{platz}\n"
                + $"Bitte im Kalender zusagen: {link}";
            var ziel = gruppe is null
                ? await db.Kanaele.Where(k => k.Art == KanalArt.Verein && !k.Archiviert).Select(k => (Guid?)k.Id).FirstOrDefaultAsync(ct)
                : await GruppenKanalAsync(db, gruppe, ct);
            if (ziel is { } kanal)
            {
                await chat.SendenAsync(kanal, kontoId, text, ct);
            }

            var terminKanal = await chat.TerminKanalAsync(t, kontoId, zone, ct);
            await chat.SendenAsync(terminKanal, kontoId,
                $"Hier stimmen wir uns zum Arbeitsdienst ab. Die Stunden bitte hier einreichen: {link}", ct);
        }

        return Results.Created($"/api/arbeitsstunden/dienste/{t.Id}", new { t.Id });
    }

    private static async Task<Guid> GruppenKanalAsync(VereinDbContext db, Gruppe gruppe, CancellationToken ct)
    {
        var id = await db.Kanaele.Where(k => k.Art == KanalArt.Gruppe && k.BezugId == gruppe.Id).Select(k => (Guid?)k.Id).FirstOrDefaultAsync(ct);
        if (id is { } vorhanden)
        {
            return vorhanden;
        }

        var kanal = new Kanal { Art = KanalArt.Gruppe, Name = gruppe.Name, BezugId = gruppe.Id };
        db.Kanaele.Add(kanal);
        await db.SaveChangesAsync(ct);
        return kanal.Id;
    }

    private static async Task<IResult> AbsagenAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, ModulStatus module, ChatService chat,
        IOptions<AppOptions> options, Vereinszeit zeit, CancellationToken ct)
    {
        var t = await db.Termine.FirstOrDefaultAsync(x => x.Id == id && x.Kategorie == Kategorie, ct);
        if (t is null)
        {
            return Results.NotFound();
        }

        if (!DarfPruefen(user, t) && !user.HatRecht(Rechte.EventsBearbeiten))
        {
            return Results.Forbid();
        }

        t.Abgesagt = true;
        await db.SaveChangesAsync(ct);
        await TerminMails.AenderungAsync(db, t, abgesagt: true, options.Value, zeit.Jetzt, ct);
        var kanal = await db.Kanaele.Where(k => k.Art == KanalArt.Event && k.BezugId == id).Select(k => (Guid?)k.Id).FirstOrDefaultAsync(ct);
        if (module.IstAktiv("chat") && kanal is { } k)
        {
            await chat.SendenAsync(k, user.KontoId(), $"❌ Der Arbeitsdienst „{t.Titel}“ ist abgesagt.", ct);
        }

        return Results.NoContent();
    }

    /// <summary>Mehr als geplant ist erlaubt (die Oberfläche warnt, der Einladende sieht es beim Prüfen); nur die Obergrenze je Einsatz gilt.</summary>
    private static Dictionary<string, string[]>? Pruefe(decimal stunden) =>
        stunden < 0.25m || stunden > Arbeitseinsatz.MaxStundenJeEinsatz
            ? new() { ["stunden"] = [$"Zwischen 0,25 und {Arbeitseinsatz.MaxStundenJeEinsatz} Stunden."] }
            : null;

    /// <summary>Stunden nach dem Dienst einreichen; zurückgewiesene oder noch offene Einreichungen werden ersetzt.</summary>
    private static async Task<IResult> EinreichenAsync(Guid id, StundenRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        IOptions<AppOptions> options, CancellationToken ct)
    {
        var kontoId = user.KontoId();
        var t = await db.Termine.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.Kategorie == Kategorie, ct);
        var mitglied = await db.Mitglieder.Where(m => m.KontoId == kontoId).Select(m => (Guid?)m.Id).FirstOrDefaultAsync(ct);
        if (t is null || mitglied is null)
        {
            return Results.NotFound();
        }

        if (t.Abgesagt)
        {
            return Results.Problem("Der Arbeitsdienst wurde abgesagt.", statusCode: StatusCodes.Status409Conflict);
        }

        if (!await db.Anmeldungen.AnyAsync(a => a.TerminId == id && a.KontoId == kontoId && a.Status == AnmeldeStatus.Angemeldet, ct))
        {
            return Results.Problem("Nur wer zugesagt hat, kann Stunden einreichen. Bitte beim Einladenden melden.", statusCode: StatusCodes.Status409Conflict);
        }

        if (Pruefe(req.Stunden) is { } fehler)
        {
            return Results.ValidationProblem(fehler);
        }

        var taetigkeit = (req.Taetigkeit ?? "").Trim();
        taetigkeit = taetigkeit.Length == 0 ? t.Titel : taetigkeit.Length > 300 ? taetigkeit[..300] : taetigkeit;
        var stunden = Math.Round(req.Stunden * 4, MidpointRounding.AwayFromZero) / 4;
        var e = await db.Arbeitseinsaetze.FirstOrDefaultAsync(x => x.TerminId == id && x.MitgliedId == mitglied, ct);
        if (e is { Status: EinsatzStatus.Bestaetigt })
        {
            return Results.Problem("Die Stunden sind bereits bestätigt.", statusCode: StatusCodes.Status409Conflict);
        }

        if (e is null)
        {
            e = new Arbeitseinsatz { MitgliedId = mitglied.Value, TerminId = id, Taetigkeit = taetigkeit };
            db.Arbeitseinsaetze.Add(e);
        }

        e.Datum = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(t.Beginn, options.Value.Zone).DateTime);
        e.Stunden = stunden;
        e.Taetigkeit = taetigkeit;
        e.Status = EinsatzStatus.Erfasst;
        e.Begruendung = string.Empty;
        e.ErfasstVon = kontoId;
        e.GeprueftVon = null;
        e.GeprueftAm = null;
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { e.Id, e.Status });
    }

    /// <summary>Der Einladende trägt Stunden für einen Teilnehmer ein (gleich bestätigt), z. B. nach Liste vor Ort.</summary>
    private static async Task<IResult> ErfassenAsync(Guid id, ErfassenRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        IOptions<AppOptions> options, CancellationToken ct)
    {
        var t = await db.Termine.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.Kategorie == Kategorie, ct);
        if (t is null)
        {
            return Results.NotFound();
        }

        if (!DarfPruefen(user, t))
        {
            return Results.Forbid();
        }

        if (Pruefe(req.Stunden) is { } fehler)
        {
            return Results.ValidationProblem(fehler);
        }

        if (!await db.Mitglieder.AnyAsync(m => m.Id == req.MitgliedId, ct))
        {
            return Results.NotFound();
        }

        var e = await db.Arbeitseinsaetze.FirstOrDefaultAsync(x => x.TerminId == id && x.MitgliedId == req.MitgliedId, ct);
        if (e is null)
        {
            e = new Arbeitseinsatz { MitgliedId = req.MitgliedId, TerminId = id, Taetigkeit = t.Titel };
            db.Arbeitseinsaetze.Add(e);
        }

        var taetigkeit = (req.Taetigkeit ?? "").Trim();
        e.Taetigkeit = taetigkeit.Length == 0 ? t.Titel : taetigkeit;
        e.Datum = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(t.Beginn, options.Value.Zone).DateTime);
        e.Stunden = Math.Round(req.Stunden * 4, MidpointRounding.AwayFromZero) / 4;
        e.Status = EinsatzStatus.Bestaetigt;
        e.Begruendung = string.Empty;
        e.ErfasstVon = user.KontoId();
        e.GeprueftVon = user.KontoId();
        e.GeprueftAm = zeit.Jetzt;
        Historie.Eintragen(db, e.MitgliedId, e.Datum, EreignisArt.Arbeitsstunden,
            $"{ArbeitsstundenModul.Std(e.Stunden)} Arbeitsstunden bestätigt: {e.Taetigkeit}.", user.KontoId(), zeit.Jetzt);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { e.Id });
    }
}
