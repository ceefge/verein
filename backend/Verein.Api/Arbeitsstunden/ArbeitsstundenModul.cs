using System.Globalization;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Auth;
using Verein.Api.Mitglieder;
using Verein.Api.Modulsystem;
using Verein.Core.Arbeitsdienst;
using Verein.Core.Finanzen;
using Verein.Core.Mitglieder;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Arbeitsstunden;

/// <summary>
/// Arbeitsstunden (Architektur 5.4): Mitglieder erfassen ihre Stunden, der Vorstand bestätigt. Jahreskonto = Soll
/// der Beitragsgruppe minus bestätigte Stunden; Fehlstunden gehen als Ersatz in den Beitragslauf des Folgejahres.
/// </summary>
public sealed class ArbeitsstundenModul : IVereinModul
{
    public string Key => "arbeitsstunden";

    public string Name => "Arbeitsstunden";

    public IReadOnlyList<string> DependsOn => ["mitglieder", "events"];

    public void AddServices(IServiceCollection services) => services.AddSingleton<IZusatzbetragQuelle, Ersatzquelle>();

    public sealed record EinsatzDto(Guid Id, Guid MitgliedId, string Name, DateOnly Datum, decimal Stunden, string Taetigkeit,
        Guid? TerminId, string? Termin, EinsatzStatus Status, string Begruendung, bool DarfLoeschen, decimal? Geplant = null, Guid? StundenzettelId = null);

    public sealed record KontoDto(int Jahr, string? Beitragsgruppe, Stundenkonto Konto, IReadOnlyList<EinsatzDto> Einsaetze);

    public sealed record KontoZeile(Guid MitgliedId, int Mitgliedsnummer, string Name, string? Beitragsgruppe, decimal Soll,
        decimal Bestaetigt, decimal Offen, decimal Fehlstunden, decimal Ersatzbetrag);

    public sealed record EinsatzRequest(Guid? MitgliedId, DateOnly Datum, decimal Stunden, string? Taetigkeit, Guid? TerminId);

    public sealed record PruefRequest(bool Bestaetigt, string? Begruendung);

    public sealed record TerminAuswahl(Guid Id, string Titel, DateTimeOffset Beginn);

    public void MapEndpoints(RouteGroupBuilder group)
    {
        ArgumentNullException.ThrowIfNull(group);
        group.MapGet("/ich", async (int? jahr, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct) =>
        {
            var kontoId = user.KontoId();
            var id = await db.Mitglieder.Where(m => m.KontoId == kontoId).Select(m => (Guid?)m.Id).FirstOrDefaultAsync(ct);
            return id is null ? Results.NotFound() : Results.Ok(await KontoAsync(db, id.Value, jahr ?? zeit.Heute.Year, user, ct));
        });
        group.MapGet("/mitglied/{id:guid}", async (Guid id, int? jahr, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct) =>
        {
            if (!user.HatRecht(Rechte.ArbeitsstundenBestaetigen) && !user.HatRecht(Rechte.MitgliederLesen)
                && !await db.Mitglieder.AnyAsync(m => m.Id == id && m.KontoId == user.KontoId(), ct))
            {
                return Results.NotFound();
            }

            return Results.Ok(await KontoAsync(db, id, jahr ?? zeit.Heute.Year, user, ct));
        });
        // Übersicht auch für die Geschäftsstelle, die Stundenzettel eingibt.
        group.MapGet("/konten", (ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, int? jahr, string? suche, bool? nurFehl, CancellationToken ct) =>
            user.HatRecht(Rechte.ArbeitsstundenBestaetigen) || user.HatRecht(Rechte.ArbeitsstundenStundenzettel)
                ? KontenAsync(db, zeit, jahr, suche, nurFehl ?? false, ct)
                : Task.FromResult(Results.Forbid()));
        // Zu prüfen: mit Bestätigungsrecht alles, sonst die Einreichungen zu selbst eingeladenen Arbeitsdiensten.
        group.MapGet("/offen", async (VereinDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var kontoId = user.KontoId();
            var q = db.Arbeitseinsaetze.Where(e => e.Status == EinsatzStatus.Erfasst);
            if (!user.HatRecht(Rechte.ArbeitsstundenBestaetigen))
            {
                q = q.Where(e => db.Termine.Any(t => t.Id == e.TerminId && t.ErstelltVon == kontoId));
            }

            return Results.Ok(await EinsaetzeAsync(q, db, user, ct));
        });
        group.MapGet("/termine", async (VereinDbContext db, Vereinszeit zeit, CancellationToken ct) =>
        {
            var von = zeit.Jetzt.AddDays(-400);
            return Results.Ok(await db.Termine.AsNoTracking()
                .Where(t => t.Kategorie == "Arbeitsdienst" && t.Beginn >= von && t.Beginn <= zeit.Jetzt && !t.Abgesagt)
                .OrderByDescending(t => t.Beginn).Select(t => new TerminAuswahl(t.Id, t.Titel, t.Beginn)).ToListAsync(ct));
        });
        group.MapPost("/", ErfassenAsync);
        group.MapPost("/{id:guid}/pruefen", PruefenAsync);
        Arbeitsdienste.Map(group);
        StundenzettelEndpunkte.Map(group);
        group.MapDelete("/{id:guid}", LoeschenAsync);
    }

    internal static async Task<KontoDto> KontoAsync(VereinDbContext db, Guid mitgliedId, int jahr, ClaimsPrincipal user, CancellationToken ct)
    {
        var gruppe = await db.Mitglieder.Where(m => m.Id == mitgliedId)
            .Join(db.Beitragsgruppen, m => m.BeitragsgruppeId, g => g.Id, (m, g) => g).AsNoTracking().FirstOrDefaultAsync(ct);
        var anfang = new DateOnly(jahr, 1, 1);
        var ende = new DateOnly(jahr, 12, 31);
        var q = db.Arbeitseinsaetze.Where(e => e.MitgliedId == mitgliedId && e.Datum >= anfang && e.Datum <= ende);
        var einsaetze = await q.AsNoTracking().ToListAsync(ct);
        return new KontoDto(jahr, gruppe?.Name, Stundenkonto.Berechnen(gruppe?.Sollstunden ?? 0, einsaetze, gruppe?.Stundensatz ?? 0),
            await EinsaetzeAsync(q, db, user, ct));
    }

    private static async Task<IReadOnlyList<EinsatzDto>> EinsaetzeAsync(IQueryable<Arbeitseinsatz> q, VereinDbContext db, ClaimsPrincipal user, CancellationToken ct)
    {
        var kontoId = user.KontoId();
        var darfAlles = user.HatRecht(Rechte.ArbeitsstundenBestaetigen);
        var zeilen = await q.AsNoTracking().OrderByDescending(e => e.Datum).ThenByDescending(e => e.Id)
            .Join(db.Mitglieder, e => e.MitgliedId, m => m.Id, (e, m) => new { e, m })
            .Select(x => new
            {
                x.e, x.m.Vorname, x.m.Nachname, x.m.KontoId,
                Termin = db.Termine.Where(t => t.Id == x.e.TerminId).Select(t => new { t.Titel, t.Beginn, t.Ende }).FirstOrDefault(),
            })
            .ToListAsync(ct);
        // Geplant = Dauer des Arbeitsdienstes (Viertelstunden), damit „mehr als geplant“ beim Prüfen auffällt.
        return zeilen.Select(x => new EinsatzDto(x.e.Id, x.e.MitgliedId, x.Vorname + " " + x.Nachname, x.e.Datum, x.e.Stunden, x.e.Taetigkeit,
                x.e.TerminId, x.Termin?.Titel, x.e.Status, x.e.Begruendung,
                darfAlles || (x.e.Status == EinsatzStatus.Erfasst && x.KontoId == kontoId),
                x.Termin is null ? null : Math.Round((decimal)(x.Termin.Ende - x.Termin.Beginn).TotalHours * 4, MidpointRounding.AwayFromZero) / 4,
                x.e.StundenzettelId))
            .ToList();
    }

    private static async Task<IResult> KontenAsync(VereinDbContext db, Vereinszeit zeit, int? jahr, string? suche, bool nurFehl = false, CancellationToken ct = default)
    {
        var j = jahr ?? zeit.Heute.Year;
        var anfang = new DateOnly(j, 1, 1);
        var ende = new DateOnly(j, 12, 31);
        var mitglieder = await MitgliederModul.Suchen(db.Mitglieder.AsNoTracking(), suche)
            .Where(m => m.Eintritt <= ende && (m.Austritt == null || m.Austritt >= anfang))
            .GroupJoin(db.Beitragsgruppen, m => m.BeitragsgruppeId, g => g.Id, (m, g) => new { m, g })
            .SelectMany(x => x.g.DefaultIfEmpty(), (x, g) => new { x.m.Id, x.m.Mitgliedsnummer, x.m.Vorname, x.m.Nachname, Gruppe = g })
            .ToListAsync(ct);
        var einsaetze = (await db.Arbeitseinsaetze.AsNoTracking().Where(e => e.Datum >= anfang && e.Datum <= ende).ToListAsync(ct))
            .ToLookup(e => e.MitgliedId);
        var zeilen = mitglieder
            .Select(m => (m, k: Stundenkonto.Berechnen(m.Gruppe?.Sollstunden ?? 0, einsaetze[m.Id], m.Gruppe?.Stundensatz ?? 0)))
            .Where(x => x.k.Soll > 0 || x.k.Bestaetigt > 0 || x.k.Offen > 0)
            .Where(x => !nurFehl || x.k.Fehlstunden > 0)
            .OrderByDescending(x => x.k.Fehlstunden).ThenBy(x => x.m.Nachname).ThenBy(x => x.m.Vorname)
            .Select(x => new KontoZeile(x.m.Id, x.m.Mitgliedsnummer, $"{x.m.Nachname}, {x.m.Vorname}", x.m.Gruppe?.Name, x.k.Soll,
                x.k.Bestaetigt, x.k.Offen, x.k.Fehlstunden, x.k.Ersatzbetrag))
            .ToList();
        return Results.Ok(zeilen);
    }

    private static async Task<IResult> ErfassenAsync(EinsatzRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var kontoId = user.KontoId();
        var darfAlles = user.HatRecht(Rechte.ArbeitsstundenBestaetigen);
        var eigene = await db.Mitglieder.Where(m => m.KontoId == kontoId).Select(m => (Guid?)m.Id).FirstOrDefaultAsync(ct);
        var mitgliedId = req.MitgliedId ?? eigene;
        if (mitgliedId is null || (!darfAlles && mitgliedId != eigene))
        {
            return Results.Forbid();
        }

        var taetigkeit = (req.Taetigkeit ?? "").Trim();
        var fehler = new Dictionary<string, string[]>();
        if (req.Stunden < 0.25m || req.Stunden > Arbeitseinsatz.MaxStundenJeEinsatz)
        {
            fehler["stunden"] = [$"Zwischen 0,25 und {Arbeitseinsatz.MaxStundenJeEinsatz} Stunden je Einsatz."];
        }

        if (req.Datum > zeit.Heute || req.Datum < new DateOnly(zeit.Heute.Year - 1, 1, 1))
        {
            fehler["datum"] = ["Datum nicht in der Zukunft und höchstens im Vorjahr."];
        }

        if (taetigkeit.Length is 0 or > 300)
        {
            fehler["taetigkeit"] = ["Bitte die Tätigkeit angeben."];
        }

        if (fehler.Count > 0)
        {
            return Results.ValidationProblem(fehler);
        }

        if (!await db.Mitglieder.AnyAsync(m => m.Id == mitgliedId, ct))
        {
            return Results.NotFound();
        }

        // Mit Bestätigungsrecht für andere erfasst = gleich bestätigt (z. B. Liste vom Arbeitsdienst).
        var direkt = darfAlles && mitgliedId != eigene;
        var e = new Arbeitseinsatz
        {
            MitgliedId = mitgliedId.Value, Datum = req.Datum, Stunden = Math.Round(req.Stunden * 4, MidpointRounding.AwayFromZero) / 4,
            Taetigkeit = taetigkeit, TerminId = req.TerminId, ErfasstVon = kontoId,
            Status = direkt ? EinsatzStatus.Bestaetigt : EinsatzStatus.Erfasst,
            GeprueftVon = direkt ? kontoId : null, GeprueftAm = direkt ? zeit.Jetzt : null,
        };
        db.Arbeitseinsaetze.Add(e);
        if (direkt)
        {
            Historie.Eintragen(db, e.MitgliedId, e.Datum, EreignisArt.Arbeitsstunden, $"{Std(e.Stunden)} Arbeitsstunden bestätigt: {e.Taetigkeit}.", kontoId, zeit.Jetzt);
        }

        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/arbeitsstunden/{e.Id}", new { e.Id, e.Status });
    }

    private static async Task<IResult> PruefenAsync(Guid id, PruefRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        ModulStatus module, IServiceProvider services, CancellationToken ct)
    {
        var e = await db.Arbeitseinsaetze.FindAsync([id], ct);
        if (e is null)
        {
            return Results.NotFound();
        }

        var termin = e.TerminId is { } tid ? await db.Termine.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tid, ct) : null;
        if (!Arbeitsdienste.DarfPruefen(user, termin))
        {
            return Results.Forbid();
        }

        var begruendung = (req.Begruendung ?? "").Trim();
        if (!req.Bestaetigt && begruendung.Length == 0)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["begruendung"] = ["Bitte begründen, warum die Stunden abgelehnt werden."] });
        }

        var vorher = e.Status;
        e.Status = req.Bestaetigt ? EinsatzStatus.Bestaetigt : EinsatzStatus.Abgelehnt;
        e.Begruendung = begruendung.Length > 500 ? begruendung[..500] : begruendung;
        e.GeprueftVon = user.KontoId();
        e.GeprueftAm = zeit.Jetzt;
        if (vorher != e.Status)
        {
            Historie.Eintragen(db, e.MitgliedId, e.Datum, EreignisArt.Arbeitsstunden,
                req.Bestaetigt ? $"{Std(e.Stunden)} Arbeitsstunden bestätigt: {e.Taetigkeit}."
                    : $"{Std(e.Stunden)} Arbeitsstunden abgelehnt ({e.Taetigkeit}): {begruendung}", user.KontoId(), zeit.Jetzt);
        }

        await db.SaveChangesAsync(ct);

        // Zurückweisung per Direktnachricht mitteilen, damit das Mitglied korrigieren und neu einreichen kann.
        var empfaenger = await db.Mitglieder.Where(m => m.Id == e.MitgliedId).Select(m => m.KontoId).FirstOrDefaultAsync(ct);
        if (!req.Bestaetigt && module.IstAktiv("chat") && empfaenger is { } konto && konto != user.KontoId())
        {
            var chat = services.GetRequiredService<Chat.ChatService>();
            var kanal = await chat.DirektKanalAsync(user.KontoId(), konto, ct);
            var bezug = termin is null ? "" : $" beim Arbeitsdienst „{termin.Titel}“";
            var link = termin is null ? "/arbeitsstunden" : $"/arbeitsstunden/dienst/{termin.Id}";
            await chat.SendenAsync(kanal, user.KontoId(),
                $"Deine {Std(e.Stunden)} Std.{bezug} habe ich zurückgewiesen: {begruendung}\nBitte korrigieren und neu einreichen: {link}", ct);
        }

        return Results.NoContent();
    }

    private static async Task<IResult> LoeschenAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var e = await db.Arbeitseinsaetze.FindAsync([id], ct);
        if (e is null)
        {
            return Results.NotFound();
        }

        var kontoId = user.KontoId();
        var eigen = await db.Mitglieder.AnyAsync(m => m.Id == e.MitgliedId && m.KontoId == kontoId, ct);
        if (!user.HatRecht(Rechte.ArbeitsstundenBestaetigen) && !(eigen && e.Status == EinsatzStatus.Erfasst))
        {
            return Results.Forbid();
        }

        if (e.Status == EinsatzStatus.Bestaetigt)
        {
            Historie.Eintragen(db, e.MitgliedId, zeit.Heute, EreignisArt.Arbeitsstunden,
                $"Bestätigung über {Std(e.Stunden)} Stunden vom {Historie.Tag(e.Datum)} zurückgenommen ({e.Taetigkeit}).", kontoId, zeit.Jetzt);
        }

        db.Arbeitseinsaetze.Remove(e);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    public static string Std(decimal stunden) => stunden.ToString("0.##", CultureInfo.GetCultureInfo("de-DE"));

    /// <summary>Ersatz für Fehlstunden des Vorjahres im Beitragslauf (nur abgeschlossene Jahre).</summary>
    private sealed class Ersatzquelle : IZusatzbetragQuelle
    {
        public string ModulKey => "arbeitsstunden";

        public async Task<IReadOnlyList<Zusatzbetrag>> BetraegeAsync(VereinDbContext db, int jahr, CancellationToken ct)
        {
            var vorjahr = jahr - 1;
            var anfang = new DateOnly(vorjahr, 1, 1);
            var ende = new DateOnly(vorjahr, 12, 31);
            var mitglieder = await db.Mitglieder.AsNoTracking()
                .Where(m => m.Eintritt <= anfang && (m.Austritt == null || m.Austritt >= ende))
                .Join(db.Beitragsgruppen, m => m.BeitragsgruppeId, g => g.Id, (m, g) => new { m.Id, g.Sollstunden, g.Stundensatz })
                .Where(x => x.Sollstunden > 0 && x.Stundensatz > 0)
                .ToListAsync(ct);
            var einsaetze = (await db.Arbeitseinsaetze.AsNoTracking().Where(e => e.Datum >= anfang && e.Datum <= ende).ToListAsync(ct))
                .ToLookup(e => e.MitgliedId);
            return mitglieder
                .Select(m => (m, k: Stundenkonto.Berechnen(m.Sollstunden, einsaetze[m.Id], m.Stundensatz)))
                .Where(x => x.k.Ersatzbetrag > 0)
                .Select(x => new Zusatzbetrag(x.m.Id, Herkunft.Arbeitsdienst, x.m.Id,
                    $"Arbeitsdienst-Ersatz {vorjahr}: {Std(x.k.Fehlstunden)} Std. × {Historie.Euro(x.m.Stundensatz)}", x.k.Ersatzbetrag))
                .ToList();
        }
    }
}
