using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Verein.Api.Auth;

/// <summary>
/// Löst das Bearer-Token auf und setzt Konto und Rechte als Claims. Für den Chat-Hub kommt das Token als
/// Query-Parameter <c>access_token</c>, weil Browser bei WebSockets keinen Authorization-Header senden.
/// </summary>
public sealed class TokenAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    AuthService auth)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Token";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        string? token = null;
        var header = Request.Headers.Authorization.ToString();
        if (header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            token = header["Bearer ".Length..].Trim();
        }
        else if (Request.Path.StartsWithSegments("/hubs", StringComparison.OrdinalIgnoreCase))
        {
            token = Request.Query["access_token"];
        }

        if (string.IsNullOrEmpty(token))
        {
            return AuthenticateResult.NoResult();
        }

        var result = await auth.ResolveAccessAsync(token, Context.RequestAborted);
        if (result is not { } r)
        {
            return AuthenticateResult.Fail("Ungültiges oder abgelaufenes Token.");
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, r.Konto.Id.ToString()),
            new(ClaimTypes.Email, r.Konto.Email),
            new(ClaimTypes.Name, r.Konto.Name),
        };
        if (r.Konto.MussKennwortAendern)
        {
            claims.Add(new Claim(KennwortPflicht.Claim, "1"));
        }

        claims.AddRange(r.Rechte.Select(recht => new Claim(Berechtigung.RechtClaim, recht)));

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
        return AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName));
    }
}
