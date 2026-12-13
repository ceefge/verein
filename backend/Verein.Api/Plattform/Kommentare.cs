using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Auth;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Plattform;

/// <summary>
/// [K]-Kommentare zu Menüpunkten: lesen, schreiben, antworten, eigene bearbeiten, löschen (eigene; alle mit chat.moderieren).
/// Sichtbar für alle angemeldeten Konten.
/// </summary>
public static partial class Kommentare
{
    public sealed record KommentarRequest(string? Thema, Guid? ElternId, string? Text);

    public sealed record TextRequest(string? Text);

    public sealed record KommentarDto(Guid Id, string Autor, bool Eigener, bool DarfLoeschen, string Text, DateTimeOffset ErstelltAm,
        DateTimeOffset? BearbeitetAm, IReadOnlyList<KommentarDto> Antworten);

    public sealed record ThemaDto(string Thema, IReadOnlyList<KommentarDto> Gespraeche, int Anzahl);

    /// <summary>
    /// Zeile im Kommentar-Feed; öffentliche Logbucheinträge stehen mit Thema „logbuch:{BootId}“, Bootsname und ggf. Anhang darin,
    /// Einträge zu markierten Orten mit Thema „ort:{OrtId}“, Name und Kategorie des Ortes, Sternen, erstem Foto und Anzahl der Fotos.
    /// </summary>
    public sealed record FeedZeile(Guid Id, string Thema, string Autor, bool Eigener, bool Antwort, string Text, DateTimeOffset ErstelltAm,
        DateTimeOffset? BearbeitetAm, Guid KontoId, string? Boot = null, string? Anhang = null, DateTimeOffset? AufnahmeZeit = null,
        double? Breite = null, double? Laenge = null, string? Ort = null, string? Kategorie = null, int? Sterne = null, Guid? Foto = null,
        int Fotos = 0);

    [GeneratedRegex(@"^[a-z0-9-]{1,30}:[A-Za-z0-9._~-]{1,120}$")]
    private static partial Regex ThemaMuster();

    public static bool ThemaGueltig(string? thema) => thema is { Length: <= Kommentar.MaxThema } && ThemaMuster().IsMatch(thema);

    private static Dictionary<string, string[]> Fehler(string feld, string text) => new() { [feld] = [text] };

    public static void Map(RouteGroupBuilder g)
    {
        g.MapGet("/", async (string? thema, ClaimsPrincipal user, VereinDbContext db, CancellationToken ct) =>
            ThemaGueltig(thema) ? Results.Ok(await LadenAsync(db, user, thema!, ct)) : Results.ValidationProblem(Fehler("thema", "Unbekannter Inhalt.")));

        g.MapGet("/anzahl", async (string[]? themen, VereinDbContext db, CancellationToken ct) =>
        {
            var gesucht = (themen ?? []).Where(ThemaGueltig).Distinct().Take(200).ToList();
            if (gesucht.Count == 0)
            {
                return Results.Ok(new Dictionary<string, int>());
            }

            return Results.Ok(await db.Kommentare.AsNoTracking().Where(k => gesucht.Contains(k.Thema))
                .GroupBy(k => k.Thema).Select(x => new { x.Key, N = x.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct));
        });

        // Alle Kommentare, neueste zuerst (Übersicht „Kommentare“).
        // quelle: „kommentare“ (nur [K]), „logbuch“ (nur öffentliche Logbucheinträge), „orte“ (nur Einträge zu Orten, die ich sehen
        // darf) oder leer ([K] und Logbuch).
        g.MapGet("/alle", async (int? anzahl, string? quelle, ClaimsPrincipal user, VereinDbContext db, CancellationToken ct) =>
        {
            var ich = user.KontoId();
            var n = Math.Clamp(anzahl ?? 200, 1, 500);
            if (quelle == "orte")
            {
                return Results.Ok(await Tiden.Orte.FeedAsync(db, ich, n, ct));
            }

            var nurLogbuch = quelle == "logbuch";
            var nurKommentare = quelle == "kommentare";
            var zeilen = await db.Kommentare.AsNoTracking().Where(k => !nurLogbuch).OrderByDescending(k => k.ErstelltAm).Take(n)
                .Join(db.Konten, k => k.KontoId, a => a.Id, (k, a) => new { k, a.Name }).ToListAsync(ct);
            var feed = zeilen.Select(x => new FeedZeile(x.k.Id, x.k.Thema, x.Name, x.k.KontoId == ich, x.k.ElternId != null, x.k.Text,
                x.k.ErstelltAm, x.k.BearbeitetAm, x.k.KontoId)).ToList();

            // Öffentliche Logbucheinträge der Boote laufen wie [K]-Kommentare mit.
            var logbuch = await (from e in db.BootEreignisse.AsNoTracking()
                                 join b in db.Boote on e.BootId equals b.Id
                                 join a in db.Konten on e.KontoId equals a.Id
                                 join x in db.BootAnhaenge on e.Id equals x.EreignisId into xx
                                 from x in xx.DefaultIfEmpty()
                                 where !nurKommentare && e.Art == Core.Hafen.BootEreignisArt.Logbuch && e.Oeffentlich
                                 orderby e.Zeit descending
                                 select new FeedZeile(e.Id, "logbuch:" + b.Id, a.Name, e.KontoId == ich, false, e.Text, e.Zeit, null, a.Id, b.Name,
                                     x == null ? null : x.MimeTyp, e.AufnahmeZeit, e.Breite, e.Laenge)).Take(n).ToListAsync(ct);
            return Results.Ok(feed.Concat(logbuch).OrderByDescending(z => z.ErstelltAm).Take(n));
        });

        g.MapPost("/", async (KommentarRequest req, ClaimsPrincipal user, VereinDbContext db, TimeProvider uhr, CancellationToken ct) =>
        {
            if (!ThemaGueltig(req.Thema))
            {
                return Results.ValidationProblem(Fehler("thema", "Unbekannter Inhalt."));
            }

            var text = req.Text?.Trim() ?? string.Empty;
            if (text.Length is 0 or > Kommentar.MaxText)
            {
                return Results.ValidationProblem(Fehler("text", $"Kommentar: 1 bis {Kommentar.MaxText} Zeichen."));
            }

            Guid? eltern = null;
            if (req.ElternId is { } eid)
            {
                var e = await db.Kommentare.AsNoTracking().FirstOrDefaultAsync(k => k.Id == eid, ct);
                if (e is null || e.Thema != req.Thema)
                {
                    return Results.NotFound();
                }

                eltern = e.ElternId ?? e.Id;
            }

            db.Kommentare.Add(new Kommentar { KontoId = user.KontoId(), Thema = req.Thema!, ElternId = eltern, Text = text, ErstelltAm = uhr.GetUtcNow() });
            await db.SaveChangesAsync(ct);
            return Results.Ok(await LadenAsync(db, user, req.Thema!, ct));
        });

        g.MapPut("/{id:guid}", async (Guid id, TextRequest req, ClaimsPrincipal user, VereinDbContext db, TimeProvider uhr, CancellationToken ct) =>
        {
            var k = await db.Kommentare.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (k is null || k.KontoId != user.KontoId())
            {
                return Results.NotFound();
            }

            var text = req.Text?.Trim() ?? string.Empty;
            if (text.Length is 0 or > Kommentar.MaxText)
            {
                return Results.ValidationProblem(Fehler("text", $"Kommentar: 1 bis {Kommentar.MaxText} Zeichen."));
            }

            if (text != k.Text)
            {
                k.Text = text;
                k.BearbeitetAm = uhr.GetUtcNow();
                await db.SaveChangesAsync(ct);
            }

            return Results.Ok(await LadenAsync(db, user, k.Thema, ct));
        });

        g.MapDelete("/{id:guid}", async (Guid id, ClaimsPrincipal user, VereinDbContext db, CancellationToken ct) =>
        {
            var k = await db.Kommentare.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (k is null)
            {
                return Results.NotFound();
            }

            if (k.KontoId != user.KontoId() && !user.HatRecht(Rechte.ChatModerieren))
            {
                return Results.Forbid();
            }

            db.Kommentare.Remove(k); // Antworten per Cascade
            await db.SaveChangesAsync(ct);
            return Results.Ok(await LadenAsync(db, user, k.Thema, ct));
        });
    }

    private static async Task<ThemaDto> LadenAsync(VereinDbContext db, ClaimsPrincipal user, string thema, CancellationToken ct)
    {
        var ich = user.KontoId();
        var moderator = user.HatRecht(Rechte.ChatModerieren);
        var alle = await db.Kommentare.AsNoTracking().Where(k => k.Thema == thema).OrderBy(k => k.ErstelltAm)
            .Join(db.Konten, k => k.KontoId, a => a.Id, (k, a) => new { k, a.Name }).ToListAsync(ct);
        KommentarDto Dto(Kommentar k, string name, IReadOnlyList<KommentarDto> antworten) =>
            new(k.Id, k.KontoId == ich ? "Du" : name, k.KontoId == ich, k.KontoId == ich || moderator, k.Text, k.ErstelltAm, k.BearbeitetAm, antworten);
        var antworten = alle.Where(x => x.k.ElternId != null).ToLookup(x => x.k.ElternId!.Value);
        var gespraeche = alle.Where(x => x.k.ElternId == null)
            .Select(x => Dto(x.k, x.Name, antworten[x.k.Id].Select(a => Dto(a.k, a.Name, [])).ToList()))
            .Reverse() // neueste Gespräche oben
            .ToList();
        return new ThemaDto(thema, gespraeche, alle.Count);
    }
}
