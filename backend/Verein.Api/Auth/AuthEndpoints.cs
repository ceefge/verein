using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Protokollierung;
using Verein.Data;

namespace Verein.Api.Auth;

public static class AuthEndpoints
{
    public const string RateLimitPolicy = "auth";

    public sealed record LoginRequest(string? Email, string? Password);

    public sealed record RefreshRequest(string? RefreshToken);

    /// <param name="DatenschutzOffen">Die (geänderte) Datenschutzerklärung wurde noch nicht zur Kenntnis genommen.</param>
    public sealed record KontoDto(Guid Id, string Email, string Name, Guid? MitgliedId, IReadOnlyList<string> Rechte, bool DatenschutzOffen = false,
        bool NutzungsbedingungenOffen = false, bool MussKennwortAendern = false);

    public sealed record SessionDto(string AccessToken, string RefreshToken, DateTimeOffset AccessExpiresAt, KontoDto Konto);

    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth");

        auth.MapPost("/login", async (LoginRequest req, HttpContext http, AuthService svc, Anmeldeschutz schutz, VereinDbContext db, CancellationToken ct) =>
        {
            var ergebnis = await svc.LoginAsync(req.Email, req.Password, HttpProtokollKontext.IpVon(http), schutz, ct);
            if (ergebnis.IpGesperrt)
            {
                return Results.Problem("Zu viele Anmeldeversuche. Bitte später erneut versuchen.", statusCode: StatusCodes.Status429TooManyRequests);
            }

            // Gleiche Antwort für falsches Kennwort, unbekannten Benutzer und gesperrtes Konto (keine Auskunft über Konten).
            return ergebnis.Paar is not { } paar
                ? Results.Problem("Anmeldung fehlgeschlagen. Bitte E-Mail-Adresse und Kennwort prüfen.", statusCode: StatusCodes.Status401Unauthorized)
                : Results.Ok(await SessionAsync(paar, svc, db, ct));
        }).RequireRateLimiting(RateLimitPolicy);

        auth.MapPost("/refresh", async (RefreshRequest req, AuthService svc, VereinDbContext db, CancellationToken ct) =>
        {
            var paar = await svc.RefreshAsync(req.RefreshToken, ct);
            return paar is null ? Results.Unauthorized() : Results.Ok(await SessionAsync(paar, svc, db, ct));
        }).RequireRateLimiting(RateLimitPolicy);

        auth.MapPost("/logout", async (RefreshRequest req, AuthService svc, CancellationToken ct) =>
        {
            await svc.LogoutAsync(req.RefreshToken, ct);
            return Results.NoContent();
        });

        auth.MapGet("/ich", async (ClaimsPrincipal user, VereinDbContext db, CancellationToken ct) =>
        {
            var id = user.KontoId();
            var konto = await db.Konten.AsNoTracking().FirstAsync(k => k.Id == id, ct);
            var mitgliedId = await db.Mitglieder.Where(m => m.KontoId == id).Select(m => (Guid?)m.Id).FirstOrDefaultAsync(ct);
            var rechte = user.FindAll(Berechtigung.RechtClaim).Select(c => c.Value).Order().ToList();
            var offen = await Protokollierung.Rechtstexte.DatenschutzOffenAsync(db, konto.DatenschutzGelesenAm, ct);
            var nutzung = await Protokollierung.Rechtstexte.NutzungsbedingungenOffenAsync(db, konto.NutzungsbedingungenAm, ct);
            return Results.Ok(new KontoDto(konto.Id, konto.Email, konto.Name, mitgliedId, rechte, offen, nutzung, konto.MussKennwortAendern));
        }).RequireAuthorization();

        auth.MapKennwort();
    }

    private static async Task<SessionDto> SessionAsync(TokenPaar paar, AuthService svc, VereinDbContext db, CancellationToken ct)
    {
        var rechte = (await svc.RechteAsync(paar.Konto.Id, ct)).Order().ToList();
        var mitgliedId = await db.Mitglieder.Where(m => m.KontoId == paar.Konto.Id).Select(m => (Guid?)m.Id).FirstOrDefaultAsync(ct);
        var offen = await Protokollierung.Rechtstexte.DatenschutzOffenAsync(db, paar.Konto.DatenschutzGelesenAm, ct);
        var nutzung = await Protokollierung.Rechtstexte.NutzungsbedingungenOffenAsync(db, paar.Konto.NutzungsbedingungenAm, ct);
        return new SessionDto(paar.AccessToken, paar.RefreshToken, paar.AccessExpiresAt,
            new KontoDto(paar.Konto.Id, paar.Konto.Email, paar.Konto.Name, mitgliedId, rechte, offen, nutzung, paar.Konto.MussKennwortAendern));
    }
}
