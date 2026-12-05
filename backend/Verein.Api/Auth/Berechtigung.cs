using System.Security.Claims;
using Verein.Core.Plattform;

namespace Verein.Api.Auth;

/// <summary>Rechte als Claims; je Recht wird eine gleichnamige Policy registriert.</summary>
public static class Berechtigung
{
    public const string RechtClaim = "recht";

    public static IServiceCollection AddRechte(this IServiceCollection services)
    {
        services.AddAuthorizationBuilder().AddRechtePolicies();
        return services;
    }

    private static void AddRechtePolicies(this Microsoft.AspNetCore.Authorization.AuthorizationBuilder builder)
    {
        foreach (var recht in Rechte.Alle)
        {
            builder.AddPolicy(recht, p => p.RequireAuthenticatedUser().RequireClaim(RechtClaim, recht));
        }
    }

    public static TBuilder RequireRecht<TBuilder>(this TBuilder builder, string recht)
        where TBuilder : IEndpointConventionBuilder => builder.RequireAuthorization(recht);

    public static Guid KontoId(this ClaimsPrincipal principal)
    {
        ArgumentNullException.ThrowIfNull(principal);
        return Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? throw new InvalidOperationException("Kein angemeldetes Konto."));
    }

    public static bool HatRecht(this ClaimsPrincipal principal, string recht) =>
        principal?.HasClaim(RechtClaim, recht) ?? false;
}
