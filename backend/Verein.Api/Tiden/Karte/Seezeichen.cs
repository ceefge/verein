using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace Verein.Api.Tiden.Karte;

/// <summary>
/// Ein Seezeichen der Karte. <c>Art</c>: <c>leuchtturm</c>, <c>feuerschiff</c>, <c>feuer</c>, <c>tonne</c>, <c>bake</c>; <c>Typ</c> ist
/// <c>seamark:type</c> (z. B. <c>buoy_lateral</c>). Kategorie, Form, Farben (<c>;</c>-getrennt, von oben nach unten bzw. links nach
/// rechts), Farbmuster, Toppzeichen und dessen Farben wie in OpenSeaMap; <c>Licht</c> sind die Farben des Feuers als Kürzel
/// (z. B. <c>W</c>, <c>WRG</c>), <c>Kennung</c> die Kurzform (z. B. „Fl(2) G 9s“). <c>Wichtig</c>: auch bei kleinem Maßstab zeigen.
/// </summary>
public sealed record SeezeichenDto(
    double Breite, double Laenge, string Art, string Typ, string Name, string Kennung,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Kategorie = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Form = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Farben = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Muster = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Topp = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ToppFarben = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Licht = null,
    bool Wichtig = false);

/// <summary>
/// Stand der Seezeichen; <c>Liste</c> enthält nur die wichtigen (Leuchttürme, Feuerschiffe) für den kleinen Maßstab, alle übrigen
/// liefert <c>/karte/seezeichen/{x}/{y}</c> je Kachel der Zoomstufe <see cref="Seezeichen.KachelZoom"/>.
/// </summary>
public sealed record SeezeichenAntwort(
    bool Bereit, bool Laedt, string? Fehler, DateTimeOffset? Stand, int KachelZoom, int Anzahl, IReadOnlyList<SeezeichenDto> Liste);

/// <summary>
/// Seezeichen im Kartengebiet aus OpenStreetMap/OpenSeaMap (Overpass-API, wie in OnlineTraining): Leuchttürme, Leuchtfeuer,
/// Feuerschiffe, alle Tonnen und Baken mit Form, Farben, Toppzeichen und Kennung. Abgefragt wird mit einer einzigen Abfrage für
/// das ganze Revier, erst wenn jemand die Ebene „Seezeichen“ einschaltet; das Ergebnis liegt kompakt als
/// <c>{DatenVerzeichnis}/karte/seezeichen-v2.json</c> (einige MB) und gilt 30 Tage. Der Browser holt die Tonnen und Baken nur
/// für die sichtbaren Kacheln.
/// </summary>
public sealed partial class Seezeichen(IOptions<AppOptions> options, IHttpClientFactory http, TimeProvider uhr, ILogger<Seezeichen> log)
    : IDisposable
{
    /// <summary>Overpass-Server: der Hauptserver und ein öffentlicher Ausweichserver.</summary>
    private static readonly string[] OverpassUrls = ["https://overpass-api.de/api/interpreter", "https://overpass.private.coffee/api/interpreter"];

    public const string HttpName = "osm-overpass";

    /// <summary>Kachelraster für die Abfrage je Ausschnitt (bei Zoom 8 ist eine Kachel genau eine Welteinheit).</summary>
    public const int KachelZoom = 8;

    public static readonly TimeSpan Gueltig = TimeSpan.FromDays(30);

    private readonly SemaphoreSlim sperre = new(1, 1);
    private Daten? daten;
    private volatile bool laedt;
    private volatile string? fehler;

    private string Datei => Path.Combine(options.Value.DatenPfad("karte"), "seezeichen-v2.json");

    private sealed record Gespeichert(DateTimeOffset Stand, List<SeezeichenDto> Liste);

    private sealed class Daten(DateTimeOffset stand, List<SeezeichenDto> liste)
    {
        public DateTimeOffset Stand { get; } = stand;

        public List<SeezeichenDto> Liste { get; } = liste;

        public List<SeezeichenDto> Wichtige { get; } = liste.Where(z => z.Wichtig).ToList();

        public Dictionary<(int X, int Y), List<SeezeichenDto>> JeKachel { get; } = liste
            .GroupBy(z => KachelVon(z.Breite, z.Laenge)).ToDictionary(g => g.Key, g => g.ToList());
    }

    /// <summary>Kachel der Zoomstufe <see cref="KachelZoom"/>, in der der Punkt liegt.</summary>
    public static (int X, int Y) KachelVon(double breite, double laenge)
    {
        var t = WebMercator.KachelGroesse(KachelZoom);
        return ((int)Math.Floor(WebMercator.X(laenge) / t), (int)Math.Floor(WebMercator.Y(breite) / t));
    }

    /// <summary>
    /// Eine Abfrage für das ganze Gebiet: nur Punkte (Tonnen, Baken, Feuer, Leuchttürme), keine Liegeplätze, Wracks oder Tafeln.
    /// Für das Revier rund 30 000–50 000 Punkte, als Overpass-JSON etwa 15–25 MB.
    /// </summary>
    public static string Abfrage(KartenGebiet g)
    {
        ArgumentNullException.ThrowIfNull(g);
        var b = string.Create(CultureInfo.InvariantCulture, $"{g.Sued},{g.West},{g.Nord},{g.Ost}");
        return $"""
            [out:json][timeout:300];
            (
              node["man_made"="lighthouse"]({b});
              node["seamark:type"~"^(buoy_|beacon_|light_)"]({b});
            );
            out body;
            """;
    }

    /// <summary>Wichtige Seezeichen; fehlen die Daten oder sind sie älter als 30 Tage, beginnt im Hintergrund der Abruf.</summary>
    public SeezeichenAntwort Liste()
    {
        var d = Aktuell();
        return new SeezeichenAntwort(d is not null, laedt, fehler, d?.Stand, KachelZoom, d?.Liste.Count ?? 0, d?.Wichtige ?? []);
    }

    /// <summary>Alle Seezeichen einer Kachel (Zoom <see cref="KachelZoom"/>); leer, wenn es dort keine gibt oder noch nichts geladen ist.</summary>
    public IReadOnlyList<SeezeichenDto> Kachel(int x, int y) =>
        Aktuell() is { } d && d.JeKachel.TryGetValue((x, y), out var l) ? l : [];

    public DateTimeOffset? Stand => Aktuell()?.Stand;

    private Daten? Aktuell()
    {
        var d = daten ??= LeseDatei();
        if ((d is null || uhr.GetUtcNow() - d.Stand > Gueltig) && options.Value.Karte.AutoLaden && !laedt)
        {
            _ = Task.Run(() => LadenAsync(CancellationToken.None));
        }

        return d;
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
            daten = new Daten(stand, liste);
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

    private Daten? LeseDatei()
    {
        try
        {
            return File.Exists(Datei) && JsonSerializer.Deserialize<Gespeichert>(File.ReadAllText(Datei)) is { } g ? new Daten(g.Stand, g.Liste) : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Nur für Tests: Seezeichen setzen, als wären sie gerade geladen.</summary>
    internal void Setzen(List<SeezeichenDto> liste) => daten = new Daten(uhr.GetUtcNow(), liste);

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

    /// <summary>Overpass-Antwort (JSON, <c>out body</c>) auswerten; Punkte ohne verwertbares Seezeichen fallen weg.</summary>
    internal static List<SeezeichenDto> Lesen(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var erg = new List<SeezeichenDto>();
        if (!doc.RootElement.TryGetProperty("elements", out var elemente) || elemente.ValueKind != JsonValueKind.Array)
        {
            return erg;
        }

        foreach (var e in elemente.EnumerateArray())
        {
            if (!e.TryGetProperty("lat", out var lat) || !e.TryGetProperty("lon", out var lon)
                || lat.ValueKind != JsonValueKind.Number || lon.ValueKind != JsonValueKind.Number)
            {
                continue;
            }

            var tags = new Dictionary<string, string>(StringComparer.Ordinal);
            if (e.TryGetProperty("tags", out var t) && t.ValueKind == JsonValueKind.Object)
            {
                foreach (var p in t.EnumerateObject())
                {
                    if (p.Value.ValueKind == JsonValueKind.String)
                    {
                        tags[p.Name] = p.Value.GetString() ?? string.Empty;
                    }
                }
            }

            if (Einordnen(lat.GetDouble(), lon.GetDouble(), k => tags.TryGetValue(k, out var v) && v.Trim().Length > 0 ? v.Trim() : null) is { } z)
            {
                erg.Add(z);
            }
        }

        return erg;
    }

    /// <summary>Ein OSM-Punkt als Seezeichen; <c>null</c>, wenn er keins ist, das die Karte zeigt.</summary>
    internal static SeezeichenDto? Einordnen(double breite, double laenge, Func<string, string?> tag)
    {
        ArgumentNullException.ThrowIfNull(tag);
        var typ = tag("seamark:type") ?? string.Empty;
        var leuchtturm = tag("man_made") == "lighthouse";
        var art = typ switch
        {
            "light_major" => "leuchtturm",
            "light_vessel" or "light_float" => "feuerschiff",
            _ when typ.StartsWith("buoy_", StringComparison.Ordinal) => "tonne",
            _ when typ.StartsWith("beacon_", StringComparison.Ordinal) => "bake",
            "light_minor" => leuchtturm ? "leuchtturm" : "feuer",
            _ when leuchtturm => "leuchtturm",
            _ when typ.StartsWith("light_", StringComparison.Ordinal) => "feuer",
            _ => null,
        };
        if (art is null)
        {
            return null;
        }

        if (typ.Length == 0)
        {
            typ = "light_major";
        }

        string? Eigen(string k) => tag($"seamark:{typ}:{k}");
        var kategorie = Eigen("category")?.Split(';')[0];
        var farben = Eigen("colour");
        var muster = Eigen("colour_pattern");
        var topp = tag("seamark:topmark:shape") ?? tag("seamark:daymark:shape");
        var toppFarben = tag("seamark:topmark:colour") ?? tag("seamark:daymark:colour");
        var basis = typ.Replace("buoy_", string.Empty, StringComparison.Ordinal).Replace("beacon_", string.Empty, StringComparison.Ordinal);

        // Fehlende Farben und Muster nach IALA Region A (gilt im ganzen Revier); Toppzeichen nur bei Kardinalzeichen ergänzt,
        // dort ist es vorgeschrieben und macht das Zeichen erst lesbar.
        switch (basis)
        {
            case "lateral":
                farben ??= kategorie switch
                {
                    "port" => "red", "starboard" => "green", "preferred_channel_port" => "red;green;red",
                    "preferred_channel_starboard" => "green;red;green", _ => null,
                };
                if (farben?.Contains(';', StringComparison.Ordinal) == true)
                {
                    muster ??= "horizontal";
                }

                break;
            case "cardinal":
                farben ??= kategorie switch
                {
                    "north" => "black;yellow", "south" => "yellow;black", "east" => "black;yellow;black", "west" => "yellow;black;yellow", _ => "black;yellow",
                };
                muster ??= "horizontal";
                if (topp is null)
                {
                    topp = kategorie switch
                    {
                        "north" => "2 cones up", "south" => "2 cones down", "east" => "2 cones base together", "west" => "2 cones point together", _ => null,
                    };
                    toppFarben = topp is null ? null : "black";
                }

                break;
            case "safe_water":
                farben ??= "red;white";
                muster ??= "vertical";
                break;
            case "isolated_danger":
                farben ??= "black;red;black";
                muster ??= "horizontal";
                break;
            case "special_purpose":
                farben ??= "yellow";
                break;
        }

        var name = tag("seamark:name") ?? tag("name") ?? tag("seamark:light:name") ?? string.Empty;
        var licht = Lichtfarben(tag);
        return new SeezeichenDto(
            Math.Round(breite, 5), Math.Round(laenge, 5), art, typ, name.Length > 60 ? name[..60] : name, Kennung(tag),
            kategorie, Eigen("shape")?.Split(';')[0], farben, muster, topp, toppFarben, licht.Length > 0 ? licht : null,
            art is "leuchtturm" or "feuerschiff");
    }

    private static readonly string[] FarbReihe = ["W", "R", "G", "Y", "Bu", "Or", "Vi"];

    private static string? Kuerzel(string? farbe) => farbe?.Trim() switch
    {
        "white" => "W", "red" => "R", "green" => "G", "yellow" => "Y", "amber" or "orange" => "Or", "blue" => "Bu", "violet" => "Vi", _ => null,
    };

    /// <summary>Nummerierte Feuer bzw. Sektoren (<c>seamark:light:1:…</c> bis <c>:12:</c>), die eine Kennung oder Farbe haben.</summary>
    private static IEnumerable<int> Sektoren(Func<string, string?> tag) =>
        Enumerable.Range(1, 12).Where(i => tag($"seamark:light:{i}:character") is not null || tag($"seamark:light:{i}:colour") is not null);

    /// <summary>Farben des Feuers als Kürzel in der üblichen Reihenfolge (W, R, G, …), bei Sektorenfeuern alle Sektoren.</summary>
    internal static string Lichtfarben(Func<string, string?> tag)
    {
        ArgumentNullException.ThrowIfNull(tag);
        var farben = (tag("seamark:light:colour") is { } c ? (IEnumerable<string?>)c.Split(';') : Sektoren(tag).Select(i => tag($"seamark:light:{i}:colour")?.Split(';')[0]))
            .Select(Kuerzel).OfType<string>().Distinct();
        return string.Concat(farben.OrderBy(f => Array.IndexOf(FarbReihe, f)));
    }

    /// <summary>
    /// Kennung eines Feuers in Kurzform, z. B. „Fl(2) G 9s“ (aus seamark:light:*). Bei Sektorenfeuern Kennung des ersten Sektors
    /// mit den Farben aller Sektoren, z. B. „Oc WRG 6s“.
    /// </summary>
    internal static string Kennung(Func<string, string?> tag)
    {
        ArgumentNullException.ThrowIfNull(tag);
        var sektoren = tag("seamark:light:character") is null ? Sektoren(tag).ToList() : [];
        var erster = sektoren.FirstOrDefault(i => tag($"seamark:light:{i}:character") is not null);
        string? L(string k) => tag($"seamark:light:{k}") ?? (erster > 0 ? tag($"seamark:light:{erster}:{k}") : null);
        var zeichen = L("character");
        if (zeichen is null)
        {
            return string.Empty;
        }

        var gruppe = L("group");
        var farbe = sektoren.Count > 1
            ? string.Concat(sektoren.Select(i => Kuerzel(tag($"seamark:light:{i}:colour")?.Split(';')[0])).OfType<string>().Distinct()
                .OrderBy(f => Array.IndexOf(FarbReihe, f)))
            : Kuerzel(L("colour")?.Split(';')[0]);
        var periode = L("period");
        var teile = new List<string> { gruppe is null || zeichen.Contains('(', StringComparison.Ordinal) ? zeichen : $"{zeichen}({gruppe})" };
        if (!string.IsNullOrEmpty(farbe))
        {
            teile.Add(farbe);
        }

        if (periode is not null)
        {
            teile.Add(periode.Trim().TrimEnd('s').Trim() + "s");
        }

        return string.Join(' ', teile);
    }

    public void Dispose() => sperre.Dispose();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Seezeichen (Overpass) nicht abrufbar.")]
    private static partial void LogFehler(ILogger logger, Exception ex);
}
