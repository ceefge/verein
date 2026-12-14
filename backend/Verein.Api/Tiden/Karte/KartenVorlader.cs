using Microsoft.Extensions.Options;

namespace Verein.Api.Tiden.Karte;

/// <summary>
/// Lädt die Daten der Karte im Hintergrund vor, damit beim Öffnen nichts mehr geladen werden muss: alle zehn Minuten Strömung
/// und Windmodelle (neu ab drei Vierteln ihrer Gültigkeit), DWD-Vorhersagen der Windstationen sowie die Prüfung von Gewässern
/// und Seezeichen (die laden selbst nur, wenn sie fehlen oder veraltet sind). Aus mit <c>App:Karte:Vorladen=false</c> oder
/// <c>App:Karte:AutoLaden=false</c>.
/// </summary>
public sealed partial class KartenVorlader(
    IOptions<AppOptions> app, IOptions<WetterOptionen> wetter, Stroemung stroemung, WindModelle wind, DwdWetter dwd, Gewaesser gewaesser,
    Seezeichen seezeichen, ILogger<KartenVorlader> log) : BackgroundService
{
    public static readonly TimeSpan Takt = TimeSpan.FromMinutes(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!app.Value.Karte.AutoLaden || !app.Value.Karte.Vorladen)
        {
            return;
        }

        // Erst nach dem Start (Migration, Küstenkarte) beginnen.
        await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            await EinmalAsync(stoppingToken);
            await Task.Delay(Takt, stoppingToken);
        }
    }

    internal async Task EinmalAsync(CancellationToken ct)
    {
        try
        {
            _ = gewaesser.Status();
            _ = seezeichen.Liste();
            if (!wetter.Value.Aus)
            {
                foreach (var s in Wetterstationen.Karte(wetter.Value))
                {
                    await dwd.FuerAsync(s.Id, ct);
                }
            }

            // Nacheinander, damit Strömung und Wind sich den Takt bei Open-Meteo nicht gegenseitig wegnehmen.
            await stroemung.Aktualisieren(vorzeitig: true);
            await wind.Aktualisieren(vorzeitig: true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogFehler(log, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Vorladen der Kartendaten fehlgeschlagen.")]
    private static partial void LogFehler(ILogger logger, Exception ex);
}
