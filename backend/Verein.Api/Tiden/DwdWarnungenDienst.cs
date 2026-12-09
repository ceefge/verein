using Microsoft.EntityFrameworkCore;
using Verein.Api.Modulsystem;
using Verein.Data;

namespace Verein.Api.Tiden;

/// <summary>
/// Holt alle 10 Minuten die DWD-Warnungen für die Häfen, die Mitglieder für ihre Startseite gewählt haben (nur mit eingeschalteten
/// Warnungen), damit die Startseite nicht auf den oft langsamen Geodienst warten muss.
/// </summary>
public sealed partial class DwdWarnungenDienst(IServiceScopeFactory scopes, ModulStatus module, TimeProvider clock, ILogger<DwdWarnungenDienst> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(20), clock, stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                if (module.IstAktiv(TidenDienst.ModulKey))
                {
                    try
                    {
                        using var scope = scopes.CreateScope();
                        var db = scope.ServiceProvider.GetRequiredService<VereinDbContext>();
                        var dwd = scope.ServiceProvider.GetRequiredService<DwdWarnungen>();
                        await AlleHolenAsync(db, dwd, stoppingToken);
                    }
                    catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException or Npgsql.NpgsqlException)
                    {
                        LogFehler(logger, ex);
                    }
                }

                await Task.Delay(TimeSpan.FromMinutes(10), clock, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    internal static async Task AlleHolenAsync(VereinDbContext db, DwdWarnungen dwd, CancellationToken ct)
    {
        var haefen = await db.Konten.AsNoTracking().Where(k => k.TidenStart && k.TidenWarnungen && !k.Gesperrt)
            .Select(k => k.TidenHafen).Distinct().ToListAsync(ct);
        var pegel = await db.TidePegel.AsNoTracking().Where(p => haefen.Contains(p.Id)).Select(p => new { p.Id, p.Breite, p.Laenge }).ToListAsync(ct);
        foreach (var p in pegel)
        {
            if (TidenKatalog.Finde(p.Id) is { } eintrag)
            {
                await dwd.FuerAsync(p.Breite, p.Laenge, TidenKatalog.Kueste(eintrag).WarnzellenId, ct);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "DWD-Warnungen: Abruf im Hintergrund fehlgeschlagen")]
    private static partial void LogFehler(ILogger logger, Exception ex);
}
