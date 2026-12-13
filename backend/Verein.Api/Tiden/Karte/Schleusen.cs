using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Auth;
using Verein.Core.Plattform;
using Verein.Core.Tiden;
using Verein.Data;

namespace Verein.Api.Tiden.Karte;

/// <summary>
/// Flüsse, Kanäle und Schleusen der Karte: Stand und Schleusen mit den Angaben des Vereins (<c>GET /karte/gewaesser</c>), die
/// Linien (<c>GET /karte/fluesse</c>, mit <c>?v=</c> einen Tag im Browser) und das Pflegen der Vereinsangaben mit
/// <c>hafen.bearbeiten</c> (<c>PUT</c>/<c>DELETE /karte/schleusen</c>).
/// </summary>
public static class Schleusen
{
    public sealed record SchleuseInfoRequest(string? Schluessel, string? Name, string? Ukw, string? Telefon, string? Zeiten, string? Hinweis,
        string? Quelle, DateOnly? Geprueft);

    public static void Map(RouteGroupBuilder group)
    {
        ArgumentNullException.ThrowIfNull(group);
        group.MapGet("/karte/gewaesser", GewaesserAsync);
        group.MapGet("/karte/fluesse", (HttpContext http, Gewaesser g) =>
        {
            if (http.Request.Query.ContainsKey("v") && g.Stand is not null)
            {
                http.Response.Headers.CacheControl = "private, max-age=86400";
            }

            return Results.Ok(g.Fluesse());
        });
        group.MapGet("/karte/flaechen/{x:int}/{y:int}", (int x, int y, HttpContext http, Gewaesser g) =>
        {
            if (http.Request.Query.ContainsKey("v"))
            {
                http.Response.Headers.CacheControl = "private, max-age=86400";
            }

            return Results.Ok(g.FlaechenKachel(x, y));
        });
        group.MapGet("/karte/seen", (HttpContext http, Gewaesser g) =>
        {
            if (http.Request.Query.ContainsKey("v"))
            {
                http.Response.Headers.CacheControl = "private, max-age=86400";
            }

            return Results.Ok(g.SeenListe());
        });
        group.MapPut("/karte/schleusen", SpeichernAsync).RequireRecht(Rechte.HafenBearbeiten);
        group.MapDelete("/karte/schleusen", async (string schluessel, VereinDbContext db, CancellationToken ct) =>
        {
            if (await db.SchleusenInfos.FirstOrDefaultAsync(s => s.Schluessel == schluessel, ct) is not { } info)
            {
                return Results.NotFound();
            }

            db.SchleusenInfos.Remove(info);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        }).RequireRecht(Rechte.HafenBearbeiten);
    }

    private static async Task<IResult> GewaesserAsync(Gewaesser g, VereinDbContext db, CancellationToken ct)
    {
        var status = g.Status();
        var infos = await (from s in db.SchleusenInfos.AsNoTracking()
                           join k in db.Konten on s.GeaendertVon equals k.Id into kk
                           from k in kk.DefaultIfEmpty()
                           select new { s, Von = k == null ? null : k.Name }).ToListAsync(ct);
        var jeSchluessel = infos.ToDictionary(x => x.s.Schluessel);
        var liste = status.Schleusen.Select(x => jeSchluessel.TryGetValue(x.Schluessel, out var i)
            ? x with { Verein = new SchleuseVereinDto(i.s.Ukw, i.s.Telefon, i.s.Zeiten, i.s.Hinweis, i.s.Quelle, i.s.Geprueft, i.s.Geaendert, i.Von) }
            : x).ToList();
        return Results.Ok(status with { Schleusen = liste });
    }

    private static string? Kuerzen(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim()[..Math.Min(s.Trim().Length, max)];

    private static async Task<IResult> SpeichernAsync(SchleuseInfoRequest req, ClaimsPrincipal user, Gewaesser g, VereinDbContext db,
        TimeProvider uhr, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Schluessel) || req.Schluessel.Length > SchleuseInfo.MaxSchluessel)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["schluessel"] = ["Schleuse fehlt."] });
        }

        var osm = g.Status().Schleusen.FirstOrDefault(s => s.Schluessel == req.Schluessel);
        var info = await db.SchleusenInfos.FirstOrDefaultAsync(s => s.Schluessel == req.Schluessel, ct);
        if (osm is null && info is null)
        {
            return Results.NotFound();
        }

        if (info is null)
        {
            info = new SchleuseInfo { Schluessel = req.Schluessel };
            db.SchleusenInfos.Add(info);
        }

        info.Name = Kuerzen(osm?.Name ?? req.Name, SchleuseInfo.MaxSchluessel) ?? info.Name;
        info.Ukw = Kuerzen(req.Ukw, SchleuseInfo.MaxKurz);
        info.Telefon = Kuerzen(req.Telefon, SchleuseInfo.MaxKurz);
        info.Zeiten = Kuerzen(req.Zeiten, SchleuseInfo.MaxZeiten);
        info.Hinweis = Kuerzen(req.Hinweis, SchleuseInfo.MaxHinweis);
        info.Quelle = Kuerzen(req.Quelle, SchleuseInfo.MaxQuelle);
        info.Geprueft = req.Geprueft;
        info.GeaendertVon = user.KontoId();
        info.Geaendert = uhr.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }
}
