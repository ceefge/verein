using System.Security.Claims;

namespace Verein.Api.Auth;

/// <summary>
/// Erstanmeldung bzw. nach Zurücksetzen durch einen Admin: Solange das Konto <see cref="Core.Plattform.Konto.MussKennwortAendern"/>
/// hat (Claim <see cref="Claim"/>, gesetzt beim Auflösen des Tokens), sind nur <c>/api/auth/*</c> (Anmelden, „ich“, Kennwort
/// ändern, Abmelden) und <c>/api/health</c> erreichbar; alles andere unter <c>/api</c> und <c>/hubs</c> antwortet 403.
/// </summary>
public static class KennwortPflicht
{
    public const string Claim = "kennwort_aendern";

    /// <summary>Kennung in der 403-Antwort, damit die Oberfläche gezielt zur Seite „Kennwort festlegen“ wechseln kann.</summary>
    public const string Code = "kennwort-aendern";

    public static bool MussAendern(this ClaimsPrincipal user) => user?.HasClaim(Claim, "1") ?? false;

    public static bool Erlaubt(PathString pfad) =>
        pfad.StartsWithSegments("/api/auth") || pfad.StartsWithSegments("/api/health")
        || !(pfad.StartsWithSegments("/api") || pfad.StartsWithSegments("/hubs"));

    public static IApplicationBuilder UseKennwortPflicht(this IApplicationBuilder app) => app.Use(async (ctx, next) =>
    {
        if (ctx.User.Identity?.IsAuthenticated == true && ctx.User.MussAendern() && !Erlaubt(ctx.Request.Path))
        {
            await Results.Problem("Bitte lege zuerst ein eigenes Kennwort fest.", statusCode: StatusCodes.Status403Forbidden,
                extensions: new Dictionary<string, object?> { ["code"] = Code }).ExecuteAsync(ctx);
            return;
        }

        await next(ctx);
    });
}
