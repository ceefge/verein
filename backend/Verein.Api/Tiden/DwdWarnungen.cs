using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;

namespace Verein.Api.Tiden;

/// <summary>Eine amtliche Warnung des Deutschen Wetterdienstes für ein Gebiet (Gemeinde oder Küstengebiet).</summary>
public sealed record Wetterwarnung(
    string Gebiet, string Ereignis, string Stufe, int Rang, string? Text, string? Hinweis, DateTimeOffset? Beginn, DateTimeOffset? Ende,
    bool See);

/// <summary>
/// Aktuelle Warnungen des DWD aus seinem Geodienst (offene Daten, GeoNutzV): Warnungen der Gemeinde, in der ein Hafen liegt,
/// und Seewetterwarnungen des zugehörigen Küstengebiets. Übertragen werden nur die Koordinaten des Hafens; die Antworten werden
/// einige Minuten zwischengespeichert, damit nicht jeder Aufruf der Startseite den DWD fragt.
/// </summary>
public sealed partial class DwdWarnungen(HttpClient http, TimeProvider uhr, ILogger<DwdWarnungen> log)
{
    public const string Basis = "https://maps.dwd.de/geoserver/dwd/ows";
    private static readonly TimeSpan Gueltig = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan GueltigNachFehler = TimeSpan.FromMinutes(2);
    private static readonly ConcurrentDictionary<string, (DateTimeOffset Zeit, IReadOnlyList<Wetterwarnung>? Liste)> Zwischenspeicher = new();
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private const string Felder = "AREADESC,EVENT,SEVERITY,STATUS,MSGTYPE,DESCRIPTION,INSTRUCTION,ONSET,EXPIRES,IDENTIFIER";

    /// <summary>Warnungen für einen Hafen, nach Schwere sortiert; <c>null</c>, wenn der DWD gerade nicht erreichbar ist.</summary>
    public async Task<IReadOnlyList<Wetterwarnung>?> FuerAsync(double? breite, double? laenge, long kuestenZelle, CancellationToken ct)
    {
        var schluessel = string.Create(Inv, $"{breite:0.0000}|{laenge:0.0000}|{kuestenZelle}");
        var jetzt = uhr.GetUtcNow();
        if (Zwischenspeicher.TryGetValue(schluessel, out var e) && jetzt - e.Zeit < (e.Liste is null ? GueltigNachFehler : Gueltig))
        {
            return e.Liste;
        }

        IReadOnlyList<Wetterwarnung>? liste;
        try
        {
            var alle = new List<Wetterwarnung>();
            if (breite is { } b && laenge is { } l)
            {
                // Achsenfolge des Dienstes in EPSG:4326: Breite, Länge.
                alle.AddRange(await AbfragenAsync("dwd:Warnungen_Gemeinden", string.Create(Inv, $"INTERSECTS(THE_GEOM,POINT({b} {l}))"), false, ct));
            }

            alle.AddRange(await AbfragenAsync("dwd:Warnungen_Kueste", string.Create(Inv, $"WARNCELLID={kuestenZelle}"), true, ct));
            liste = alle
                .Where(w => w.Ende is null || w.Ende > jetzt)
                .OrderByDescending(w => w.Rang).ThenBy(w => w.See).ThenBy(w => w.Beginn)
                .ToList();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException
                                       or InvalidOperationException)
        {
            if (ct.IsCancellationRequested)
            {
                throw;
            }

            NichtAbrufbar(log, ex);
            liste = null;
        }

        Zwischenspeicher[schluessel] = (jetzt, liste);
        return liste;
    }

    private async Task<List<Wetterwarnung>> AbfragenAsync(string ebene, string filter, bool see, CancellationToken ct)
    {
        var url = $"{Basis}?service=WFS&version=2.0.0&request=GetFeature&outputFormat=application/json&typeName={ebene}" +
                  $"&propertyName={Felder}&CQL_FILTER={Uri.EscapeDataString(filter)}";
        using var antwort = await http.GetAsync(url, ct);
        antwort.EnsureSuccessStatusCode();
        await using var strom = await antwort.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(strom, cancellationToken: ct);
        return Lesen(doc.RootElement, see);
    }

    /// <summary>Antwort des Geodienstes (GeoJSON) auswerten; eine Warnung, die mehrere Teilflächen trifft, nur einmal.</summary>
    public static List<Wetterwarnung> Lesen(JsonElement wurzel, bool see)
    {
        var erg = new List<Wetterwarnung>();
        var gesehen = new HashSet<string>();
        foreach (var f in wurzel.GetProperty("features").EnumerateArray())
        {
            var p = f.GetProperty("properties");
            if (Text(p, "STATUS") is { } status && status != "Actual" || Text(p, "MSGTYPE") == "Cancel")
            {
                continue;
            }

            var gebiet = Text(p, "AREADESC") ?? "";
            if (!gesehen.Add($"{Text(p, "IDENTIFIER")}|{gebiet}"))
            {
                continue;
            }

            var (stufe, rang) = Text(p, "SEVERITY") switch
            {
                "Extreme" => ("Extremes Unwetter", 4),
                "Severe" => ("Unwetterwarnung", 3),
                "Moderate" => ("Markante Wetterwarnung", 2),
                "Minor" => ("Wetterwarnung", 1),
                _ => ("Hinweis", 0),
            };
            erg.Add(new Wetterwarnung(gebiet, Ereignis(Text(p, "EVENT") ?? ""), stufe, rang, Text(p, "DESCRIPTION"), Text(p, "INSTRUCTION"),
                Zeit(p, "ONSET"), Zeit(p, "EXPIRES"), see));
        }

        return erg;
    }

    /// <summary>„STURMBÖEN“ → „Sturmböen“, „LEICHTER SCHNEEFALL“ → „Leichter Schneefall“.</summary>
    internal static string Ereignis(string s)
    {
        var klein = s.Trim().ToLower(CultureInfo.GetCultureInfo("de-DE"));
        return klein.Length == 0 ? klein : char.ToUpper(klein[0], CultureInfo.GetCultureInfo("de-DE")) + klein[1..];
    }

    private static string? Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s.Trim() : null;

    private static DateTimeOffset? Zeit(JsonElement e, string name) =>
        Text(e, name) is { } s && DateTimeOffset.TryParse(s, Inv, DateTimeStyles.AssumeUniversal, out var z) ? z : null;

    [LoggerMessage(Level = LogLevel.Warning, Message = "DWD-Warnungen nicht abrufbar")]
    private static partial void NichtAbrufbar(ILogger logger, Exception ex);
}
