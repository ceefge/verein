using System.Security.Claims;
using Verein.Api.Auth;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Modulsystem;

public static class ModulEndpoints
{
    public sealed record ModulDto(string Key, string Name, bool Aktiv, bool AlwaysOn, IReadOnlyList<string> DependsOn);

    public sealed record SchaltenRequest(bool Aktiv);

    /// <summary>Alle Module registrieren (Dienste), Reihenfolge bestimmt das Menü.</summary>
    public static IServiceCollection AddVereinModule(this IServiceCollection services, params IVereinModul[] module)
    {
        foreach (var m in module)
        {
            services.AddSingleton(m);
            m.AddServices(services);
        }

        services.AddSingleton<ModulStatus>();
        return services;
    }

    public static void MapVereinModule(this IEndpointRouteBuilder app)
    {
        var status = app.ServiceProvider.GetRequiredService<ModulStatus>();
        foreach (var m in status.Module)
        {
            var group = app.MapGroup($"/api/{m.Key}").RequireAuthorization().AddEndpointFilter(new ModulAktivFilter(m.Key));
            m.MapEndpoints(group);
        }

        app.MapGet("/api/module", (ModulStatus s) =>
            s.Module.Select(m => new ModulDto(m.Key, m.Name, s.IstAktiv(m.Key), m.AlwaysOn, m.DependsOn)))
            .RequireAuthorization();

        app.MapPut("/api/module/{key}", async (string key, SchaltenRequest req, ModulStatus s, VereinDbContext db, CancellationToken ct) =>
        {
            var fehler = await s.SetzenAsync(db, key, req.Aktiv, ct);
            return fehler is null ? Results.NoContent() : Results.Problem(fehler, statusCode: StatusCodes.Status409Conflict);
        }).RequireRecht(Rechte.SystemModule);
    }
}
