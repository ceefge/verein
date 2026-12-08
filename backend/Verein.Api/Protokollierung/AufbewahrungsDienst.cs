using Microsoft.EntityFrameworkCore;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Protokollierung;

/// <summary>
/// Löscht täglich Protokolleinträge nach Ablauf der Aufbewahrungsfrist (docs/PROTOKOLL.md 7) und alte Sperren. Das Löschen
/// läuft per SQL (der Interceptor sieht es nicht) und wird deshalb selbst protokolliert.
/// </summary>
public sealed partial class AufbewahrungsDienst(IServiceScopeFactory scopes, TimeProvider clock, ILogger<AufbewahrungsDienst> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(2), clock, stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<VereinDbContext>();
                    await AufraeumenAsync(db, clock.GetUtcNow(), stoppingToken);
                }
                catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException or Npgsql.NpgsqlException)
                {
                    LogFehler(logger, ex);
                }

                await Task.Delay(TimeSpan.FromHours(24), clock, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    public static async Task<int> AufraeumenAsync(VereinDbContext db, DateTimeOffset jetzt, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        var e = await Protokoll.EinstellungAsync(db, ct);
        var anmeldeArten = ProtokollRegeln.AnmeldeArten.ToList();
        var finanz = ProtokollRegeln.FinanzTypen.ToList();
        var grenzeAnmeldung = jetzt.AddDays(-e.FristAnmeldungenTage);
        var grenzeAenderung = jetzt.AddDays(-e.FristAenderungenTage);
        var grenzeFinanz = jetzt.AddYears(-Math.Max(ProtokollEinstellung.MinFinanzJahre, e.FristFinanzenJahre));

        var anmeldungen = await db.Protokoll.Where(p => anmeldeArten.Contains(p.Art) && p.Zeit < grenzeAnmeldung).ExecuteDeleteAsync(ct);
        var aenderungen = await db.Protokoll.Where(p => !anmeldeArten.Contains(p.Art) && !finanz.Contains(p.ObjektTyp) && p.Zeit < grenzeAenderung)
            .ExecuteDeleteAsync(ct);
        var finanzen = await db.Protokoll.Where(p => !anmeldeArten.Contains(p.Art) && finanz.Contains(p.ObjektTyp) && p.Zeit < grenzeFinanz)
            .ExecuteDeleteAsync(ct);
        await db.Anmeldesperren.Where(s => s.Bis < grenzeAnmeldung).ExecuteDeleteAsync(ct);

        var summe = anmeldungen + aenderungen + finanzen;
        if (summe > 0)
        {
            Protokoll.Ereignis(db, ProtokollArt.System, "Protokoll", null, "Aufbewahrung",
                $"{summe} Einträge nach Ablauf der Aufbewahrungsfrist gelöscht (Anmeldungen {anmeldungen}, Änderungen {aenderungen}, Finanzen {finanzen})");
            await db.SaveChangesAsync(ct);
        }

        return summe;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Aufräumen des Protokolls fehlgeschlagen.")]
    private static partial void LogFehler(ILogger logger, Exception ex);
}
