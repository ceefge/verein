using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Verein.Core.Tiden;

namespace Verein.Api.Tiden;

/// <summary>Ein HW/NW der amtlichen BSH-Vorhersage: astronomisch vorausberechnet und (falls vorhanden) mit Windeinfluss.</summary>
public sealed record BshEreignis(TideArt Art, DateTimeOffset Zeit, double AstroCm, double? VorhersageCm);

/// <summary>Daten einer Station der BSH-Wasserstandsvorhersage.</summary>
public sealed record BshStation(
    string Id, string? PegelNummer, double? SknUeberPnpCm, double? MthwCm, double? MtnwCm, string? Text,
    IReadOnlyList<BshEreignis> Ereignisse, IReadOnlyList<(DateTimeOffset Zeit, double Cm)> AstroKurve);

/// <summary>
/// Abruf der offenen Daten: BSH-Wasserstandsvorhersage (OGC API, CC BY 4.0) und PEGELONLINE der WSV (DL-DE/Zero-2.0).
/// Es werden keine personenbezogenen Daten übertragen.
/// </summary>
public sealed partial class TidenQuellen(HttpClient http)
{
    public const string BshBasis = "https://gdi.bsh.de/ldproxy/rest/services/WaterLevelForecast/collections/waterlevelforecastdata/items/";
    public const string PegelonlineBasis = "https://www.pegelonline.wsv.de/webservices/rest-api/v2/stations/";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public async Task<BshStation> BshAsync(string id, CancellationToken ct)
    {
        using var antwort = await http.GetAsync(BshBasis + Uri.EscapeDataString(id) + "?f=json", ct);
        antwort.EnsureSuccessStatusCode();
        await using var strom = await antwort.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(strom, cancellationToken: ct);
        return BshLesen(id, doc.RootElement);
    }

    /// <summary>Antwort der BSH-Schnittstelle auswerten (öffentlich für Tests).</summary>
    public static BshStation BshLesen(string id, JsonElement wurzel)
    {
        var p = wurzel.GetProperty("properties");
        var ereignisse = new List<BshEreignis>();
        if (p.TryGetProperty("high_water_low_water", out var hwnw) && hwnw.ValueKind == JsonValueKind.Array)
        {
            foreach (var e in hwnw.EnumerateArray())
            {
                if (Zeit(e, "event_timestamp") is not { } zeit || Zahl(e, "tidal_prediction_value") is not { } astro)
                {
                    continue;
                }

                var art = Text(e, "event") == "HW" ? TideArt.HW : TideArt.NW;
                ereignisse.Add(new BshEreignis(art, zeit, astro, Zahl(e, "forecast_value")));
            }
        }

        var kurve = new List<(DateTimeOffset, double)>();
        if (p.TryGetProperty("curve", out var c) && c.ValueKind == JsonValueKind.Array)
        {
            foreach (var x in c.EnumerateArray())
            {
                if (Zeit(x, "timestamp") is { } zeit && Zahl(x, "tidal_prediction") is { } cm && zeit.Minute % 30 == 0 && zeit.Second == 0)
                {
                    kurve.Add((zeit, cm));
                }
            }
        }

        string? text = null;
        if (p.TryGetProperty("forecast_text", out var ft) && ft.ValueKind == JsonValueKind.Object && ft.TryGetProperty("de", out var de)
            && de.ValueKind == JsonValueKind.String)
        {
            text = HtmlTag().Replace(de.GetString() ?? "", "").Trim();
        }

        var nummer = p.TryGetProperty("operator_gauge_id", out var n) ? n.ValueKind switch
        {
            JsonValueKind.Number => n.GetRawText(),
            JsonValueKind.String => n.GetString(),
            _ => null,
        } : null;

        return new BshStation(id, nummer, Zahl(p, "chartdatum_relative_to_gaugezero"), Zahl(p, "mean_high_water"), Zahl(p, "mean_low_water"),
            string.IsNullOrWhiteSpace(text) ? null : text, ereignisse.OrderBy(e => e.Zeit).ToList(), kurve.OrderBy(k => k.Item1).ToList());
    }

    /// <summary>Messwerte (Minutenwerte, cm über Pegelnull) der letzten 31 Tage, auf 10 Minuten gemittelt.</summary>
    public async Task<IReadOnlyList<(DateTimeOffset Zeit, double Cm)>> PegelonlineAsync(string nummer, DateTimeOffset jetzt, CancellationToken ct)
    {
        using var antwort = await http.GetAsync($"{PegelonlineBasis}{Uri.EscapeDataString(nummer)}/W/measurements.json?start=P31D", ct);
        antwort.EnsureSuccessStatusCode();
        await using var strom = await antwort.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(strom, cancellationToken: ct);
        var werte = new List<(DateTimeOffset, double)>();
        foreach (var m in doc.RootElement.EnumerateArray())
        {
            if (Zeit(m, "timestamp") is { } z && z <= jetzt && Zahl(m, "value") is { } v)
            {
                werte.Add((z, v));
            }
        }

        return Harmonik.Raster(werte, TimeSpan.FromMinutes(10));
    }

    private static string? Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static double? Zahl(JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var v))
        {
            return null;
        }

        return v.ValueKind switch
        {
            JsonValueKind.Number => v.GetDouble(),
            JsonValueKind.String when double.TryParse(v.GetString()?.Replace(',', '.'), NumberStyles.Float, Inv, out var d) => d,
            _ => null,
        };
    }

    /// <summary>Das BSH schreibt „2026-12-09 00:50:00+01:00“ (Leerzeichen statt T).</summary>
    private static DateTimeOffset? Zeit(JsonElement e, string name) =>
        Text(e, name) is { } s && DateTimeOffset.TryParse(s, Inv, DateTimeStyles.None, out var z) ? z : null;

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex HtmlTag();
}
