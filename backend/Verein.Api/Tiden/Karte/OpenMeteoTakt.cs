using System.Net;

namespace Verein.Api.Tiden.Karte;

/// <summary>
/// Gemeinsamer Takt für alle Abrufe bei Open-Meteo (Strömung, Landerkennung, Windmodelle): Open-Meteo zählt jeden Punkt einer
/// Abfrage als Aufruf (mehr als zehn Größen zählen anteilig mehr) und erlaubt im freien Rahmen etwa 600 je Minute. Hier höchstens
/// <see cref="JeMinute"/> in einer gleitenden Minute; wer mehr will, wartet. Antwortet Open-Meteo trotzdem mit 429, wird einmal nach
/// einer Minute wiederholt.
/// </summary>
public static class OpenMeteoTakt
{
    public const double JeMinute = 450;

    private static readonly SemaphoreSlim Sperre = new(1, 1);
    private static readonly Queue<(DateTimeOffset Zeit, double Gewicht)> Verbraucht = new();

    /// <summary>Für Tests: Wartezeit vor einer Wiederholung nach 429.</summary>
    internal static TimeSpan Pause { get; set; } = TimeSpan.FromSeconds(65);

    /// <summary>Gewicht einer Abfrage: Punkte × max(1, Größen/10).</summary>
    public static double Gewicht(int punkte, int groessen) => punkte * Math.Max(1.0, groessen / 10.0);

    /// <summary>Wartet, bis <paramref name="gewicht"/> in die laufende Minute passt, und bucht es.</summary>
    public static async Task WartenAsync(double gewicht, CancellationToken ct)
    {
        gewicht = Math.Min(gewicht, JeMinute);
        await Sperre.WaitAsync(ct);
        try
        {
            while (true)
            {
                var jetzt = DateTimeOffset.UtcNow;
                while (Verbraucht.Count > 0 && jetzt - Verbraucht.Peek().Zeit >= TimeSpan.FromMinutes(1))
                {
                    Verbraucht.Dequeue();
                }

                if (Verbraucht.Sum(v => v.Gewicht) + gewicht <= JeMinute)
                {
                    Verbraucht.Enqueue((jetzt, gewicht));
                    return;
                }

                var frei = Verbraucht.Peek().Zeit.AddMinutes(1) - jetzt;
                await Task.Delay(frei > TimeSpan.Zero ? frei : TimeSpan.FromMilliseconds(50), ct);
            }
        }
        finally
        {
            Sperre.Release();
        }
    }

    /// <summary>Im Takt abrufen; bei 429 einmal nach <see cref="Pause"/> wiederholen. Wirft bei anderem Fehlerstatus.</summary>
    public static async Task<string> AbrufenAsync(HttpClient http, Uri url, double gewicht, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(http);
        for (var versuch = 0; ; versuch++)
        {
            await WartenAsync(gewicht, ct);
            using var antwort = await http.GetAsync(url, ct);
            if (antwort.StatusCode == HttpStatusCode.TooManyRequests && versuch == 0)
            {
                await Task.Delay(Pause, ct);
                continue;
            }

            antwort.EnsureSuccessStatusCode();
            return await antwort.Content.ReadAsStringAsync(ct);
        }
    }
}
