using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Verein.Api.Tiden.Karte;

/// <summary>Ein Seezeichen der Karte: Art (<c>leuchtturm</c>, <c>feuer</c>, <c>feuerschiff</c>, <c>tonne</c>), Name und Kennung.</summary>
public sealed record SeezeichenDto(double Breite, double Laenge, string Art, string Name, string Kennung);

public sealed record SeezeichenAntwort(bool Bereit, bool Laedt, string? Fehler, DateTimeOffset? Stand, IReadOnlyList<SeezeichenDto> Liste);

/// <summary>
/// Leuchttürme, Leuchtfeuer, Feuerschiffe und Ansteuerungstonnen im Kartengebiet aus OpenStreetMap (Overpass-API, wie in
/// OnlineTraining). Abgefragt wird erst, wenn jemand die Ebene „Seezeichen“ einschaltet; das Ergebnis liegt als
/// <c>{DatenVerzeichnis}/karte/seezeichen.json</c> und gilt 30 Tage.
/// </summary>
public sealed partial class Seezeichen(IOptions<AppOptions> options, IHttpClientFactory http, TimeProvider uhr, ILogger<Seezeichen> log)
    : IDisposable
{
    /// <summary>Overpass-Server: der Hauptserver und ein öffentlicher Ausweichserver.</summary>
    private static readonly string[] OverpassUrls = ["https://overpass-api.de/api/interpreter", "https://overpass.private.coffee/api/interpreter"];

    public const string HttpName = "osm-overpass";

    private readonly SemaphoreSlim sperre = new(1, 1);
    private (DateTimeOffset Stand, List<SeezeichenDto> Liste)? daten;
    private volatile bool laedt;
    private volatile string? fehler;

    private string Datei => Path.Combine(options.Value.DatenPfad("karte"), "seezeichen.json");

    private sealed record Gespeichert(DateTimeOffset Stand, List<SeezeichenDto> Liste);

    public static string Abfrage(KartenGebiet g)
    {
        ArgumentNullException.ThrowIfNull(g);
        var b = string.Create(CultureInfo.InvariantCulture, $"{g.Sued},{g.West},{g.Nord},{g.Ost}");
        return $"""
            [out:json][timeout:180];
            (
              node["man_made"="lighthouse"]({b});
              node["seamark:type"~"^(light_major|light_vessel|light_float|buoy_safe_water)$"]({b});
            );
            out body;
            """;
    }

    /// <summary>Gespeicherte Seezeichen; fehlen sie oder sind sie älter als 30 Tage, beginnt im Hintergrund der Abruf.</summary>
    public SeezeichenAntwort Liste()
    {
        var d = daten ??= LeseDatei();
        if ((d is null || uhr.GetUtcNow() - d.Value.Stand > TimeSpan.FromDays(30)) && options.Value.Karte.AutoLaden && !laedt)
        {
            _ = Task.Run(() => LadenAsync(CancellationToken.None));
        }

        return new SeezeichenAntwort(d is not null, laedt, fehler, d?.Stand, d?.Liste ?? []);
    }

    internal async Task LadenAsync(CancellationToken ct)
    {
        if (!await sperre.WaitAsync(0, ct))
        {
            return;
        }

        laedt = true;
        fehler = null;
        try
        {
            var json = await OverpassAsync(Abfrage(RevierKarte.Gebiet), ct);
            var liste = Lesen(json);
            var stand = uhr.GetUtcNow();
            await File.WriteAllTextAsync(Datei, JsonSerializer.Serialize(new Gespeichert(stand, liste)), ct);
            daten = (stand, liste);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or IOException or InvalidDataException)
        {
            fehler = "Die Seezeichen ließen sich nicht abrufen.";
            LogFehler(log, ex);
        }
        finally
        {
            laedt = false;
            sperre.Release();
        }
    }

    private (DateTimeOffset, List<SeezeichenDto>)? LeseDatei()
    {
        try
        {
            return File.Exists(Datei) && JsonSerializer.Deserialize<Gespeichert>(File.ReadAllText(Datei)) is { } g ? (g.Stand, g.Liste) : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return null;
        }
    }

    private async Task<string> OverpassAsync(string abfrage, CancellationToken ct)
    {
        using var client = http.CreateClient(HttpName);
        HttpRequestException? letzter = null;
        foreach (var url in OverpassUrls)
        {
            using var inhalt = new FormUrlEncodedContent([new KeyValuePair<string, string>("data", abfrage)]);
            try
            {
                using var res = await client.PostAsync(new Uri(url), inhalt, ct);
                if (res.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.GatewayTimeout or HttpStatusCode.ServiceUnavailable or HttpStatusCode.BadGateway)
                {
                    letzter = new HttpRequestException($"Overpass ausgelastet ({(int)res.StatusCode}).");
                    continue;
                }

                res.EnsureSuccessStatusCode();
                var body = await res.Content.ReadAsStringAsync(ct);
                // Bei Überlastung liefert Overpass manchmal eine HTML-Seite mit Status 200.
                if (!body.AsSpan().TrimStart().StartsWith("{"))
                {
                    letzter = new HttpRequestException("Overpass ausgelastet.");
                    continue;
                }

                return body;
            }
            catch (HttpRequestException ex)
            {
                letzter = ex;
            }
        }

        throw letzter ?? new HttpRequestException("Overpass nicht erreichbar.");
    }

    /// <summary>Overpass-Antwort (JSON, <c>out body</c>) auswerten.</summary>
    internal static List<SeezeichenDto> Lesen(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var erg = new List<SeezeichenDto>();
        if (!doc.RootElement.TryGetProperty("elements", out var elemente))
        {
            return erg;
        }

        foreach (var e in elemente.EnumerateArray())
        {
            if (!e.TryGetProperty("lat", out var lat) || !e.TryGetProperty("lon", out var lon))
            {
                continue;
            }

            var tags = new Dictionary<string, string>();
            if (e.TryGetProperty("tags", out var t))
            {
                foreach (var p in t.EnumerateObject())
                {
                    tags[p.Name] = p.Value.GetString() ?? string.Empty;
                }
            }

            string? T(string k) => tags.TryGetValue(k, out var v) && v.Length > 0 ? v : null;
            var typ = T("seamark:type") ?? string.Empty;
            var art = T("man_made") == "lighthouse" || typ == "light_major" ? (T("man_made") == "lighthouse" ? "leuchtturm" : "feuer")
                : typ is "light_vessel" or "light_float" ? "feuerschiff"
                : typ == "buoy_safe_water" ? "tonne" : "feuer";
            var name = T("seamark:name") ?? T("name") ?? string.Empty;
            erg.Add(new SeezeichenDto(Math.Round(lat.GetDouble(), 5), Math.Round(lon.GetDouble(), 5), art, name.Length > 60 ? name[..60] : name, Kennung(T)));
        }

        return erg;
    }

    /// <summary>Kennung eines Feuers in Kurzform, z. B. „Fl(2) W 9s“ (aus seamark:light:*).</summary>
    internal static string Kennung(Func<string, string?> tag)
    {
        ArgumentNullException.ThrowIfNull(tag);
        string? L(string k) => tag($"seamark:light:{k}") ?? tag($"seamark:light:1:{k}");
        var zeichen = L("character");
        if (zeichen is null)
        {
            return string.Empty;
        }

        var gruppe = L("group");
        var farbe = L("colour")?.Split(';')[0] switch
        {
            "white" => "W", "red" => "R", "green" => "G", "yellow" => "Y", "orange" => "Or", "blue" => "Bu", _ => null,
        };
        var periode = L("period");
        var teile = new List<string> { gruppe is null ? zeichen : $"{zeichen}({gruppe})" };
        if (farbe is not null)
        {
            teile.Add(farbe);
        }

        if (periode is not null)
        {
            teile.Add(periode.TrimEnd('s') + "s");
        }

        return string.Join(' ', teile);
    }

    public void Dispose() => sperre.Dispose();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Seezeichen (Overpass) nicht abrufbar.")]
    private static partial void LogFehler(ILogger logger, Exception ex);
}
