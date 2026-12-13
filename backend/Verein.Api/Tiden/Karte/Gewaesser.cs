using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Verein.Api.Tiden.Karte;

/// <summary>
/// Fluss oder Kanal als Linie: <c>P</c> sind Breite/Länge abwechselnd (vereinfacht, 5 Nachkommastellen), <c>Meter</c> die
/// gezeichnete Breite (aus <c>width</c> oder nach Art und CEMT-Klasse geschätzt). <c>Art</c>: <c>river</c> oder <c>canal</c>.
/// </summary>
public sealed record FlussDto(string Name, string Art, int Meter, double[] P);

/// <summary>Angaben des Vereins zu einer Schleuse (ergänzen bzw. überschreiben OpenStreetMap).</summary>
public sealed record SchleuseVereinDto(string? Ukw, string? Telefon, string? Zeiten, string? Hinweis, string? Quelle, DateOnly? Geprueft,
    DateTimeOffset Geaendert, string? Von);

/// <summary>
/// Schleuse (eine oder mehrere Kammern gleichen Namens nahe beieinander) aus OpenStreetMap: UKW-Kanal (<c>vhf</c>), Betriebszeiten
/// (<c>opening_hours</c>), Telefon und Website, soweit eingetragen; <c>Verein</c> sind die vom Verein gepflegten Angaben.
/// </summary>
public sealed record SchleuseDto(string Schluessel, string Name, string Gewaesser, double Breite, double Laenge, int Kammern,
    string? Ukw, string? Zeiten, string? Telefon, string? Web, SchleuseVereinDto? Verein = null);

/// <summary>Stand der Flüsse, Kanäle und Schleusen; die Linien selbst liefert <c>/karte/fluesse</c>.</summary>
public sealed record GewaesserAntwort(bool Bereit, bool Laedt, string? Fehler, DateTimeOffset? Stand, int Fluesse, IReadOnlyList<SchleuseDto> Schleusen);

/// <summary>
/// Schiffbare Flüsse und Kanäle sowie Schleusen aus OpenStreetMap (Overpass). Die Wasserflächen der Seekarte enthalten nur das
/// Meer; Weser, Elbe, Ems, Hunte, Lesum, Nord-Ostsee-Kanal usw. kommen als Linien dazu – Bundeswasserstraßen (CEMT-Klasse) und
/// Gewässer mit Freigabe für Boote oder Schiffe. Eine Abfrage, erst wenn die Karte sie braucht; gespeichert als
/// <c>{DatenVerzeichnis}/karte/gewaesser-v1.json</c>, gültig 30 Tage.
/// </summary>
public sealed partial class Gewaesser(IOptions<AppOptions> options, IHttpClientFactory http, TimeProvider uhr, ILogger<Gewaesser> log) : IDisposable
{
    public const string HttpName = Seezeichen.HttpName;

    public static readonly TimeSpan Gueltig = TimeSpan.FromDays(30);

    /// <summary>Gebiet der Abfrage: deutsche Küste mit Ems/Dollart bis Oder, Eider und Nord-Ostsee-Kanal (ohne die Niederlande westlich der Ems).</summary>
    public static readonly KartenGebiet Gebiet = new(6.5, 52.9, 14.5, 55.2);

    /// <summary>Vereinfachung der Linien (Douglas-Peucker) in Metern.</summary>
    public const double ToleranzMeter = 12;

    private readonly SemaphoreSlim sperre = new(1, 1);
    private Gespeichert? daten;
    private volatile bool laedt;
    private volatile string? fehler;

    private string Datei => Path.Combine(options.Value.DatenPfad("karte"), "gewaesser-v1.json");

    private sealed record Gespeichert(DateTimeOffset Stand, List<FlussDto> Fluesse, List<SchleuseDto> Schleusen);

    public static string Abfrage(KartenGebiet g)
    {
        ArgumentNullException.ThrowIfNull(g);
        var b = string.Create(CultureInfo.InvariantCulture, $"{g.Sued},{g.West},{g.Nord},{g.Ost}");
        return $"""
            [out:json][timeout:300];
            relation["type"="waterway"]["waterway"~"^(river|canal)$"]["CEMT"]({b})->.r;
            way(r.r)["waterway"~"^(river|canal)$"]->.rw;
            (
              way["waterway"~"^(river|canal)$"]["CEMT"]({b});
              way["waterway"~"^(river|canal)$"]["boat"~"^(yes|permissive)$"]({b});
              way["waterway"~"^(river|canal)$"]["motorboat"~"^(yes|permissive)$"]({b});
              way["waterway"~"^(river|canal)$"]["ship"="yes"]({b});
            )->.w;
            (.rw; .w;);
            out tags geom qt;
            (
              way["lock"="yes"]({b});
              way["seamark:type"="lock_basin"]({b});
              node["seamark:type"="lock_basin"]({b});
            );
            out tags center qt;
            """;
    }

    /// <summary>Stand und Schleusen (ohne Vereinsangaben); fehlen die Daten oder sind sie veraltet, beginnt im Hintergrund der Abruf.</summary>
    public GewaesserAntwort Status()
    {
        var d = Aktuell();
        return new GewaesserAntwort(d is not null, laedt, fehler, d?.Stand, d?.Fluesse.Count ?? 0, d?.Schleusen ?? []);
    }

    public IReadOnlyList<FlussDto> Fluesse() => Aktuell()?.Fluesse ?? [];

    public DateTimeOffset? Stand => Aktuell()?.Stand;

    private Gespeichert? Aktuell()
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
            using var client = http.CreateClient(HttpName);
            var json = await Overpass.AbfragenAsync(client, Abfrage(Gebiet), ct);
            var (fluesse, schleusen) = Lesen(json);
            var neu = new Gespeichert(uhr.GetUtcNow(), fluesse, schleusen);
            await File.WriteAllTextAsync(Datei, JsonSerializer.Serialize(neu), ct);
            daten = neu;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or IOException or InvalidDataException)
        {
            fehler = "Flüsse und Schleusen ließen sich nicht abrufen.";
            LogFehler(log, ex);
        }
        finally
        {
            laedt = false;
            sperre.Release();
        }
    }

    private Gespeichert? LeseDatei()
    {
        try
        {
            return File.Exists(Datei) ? JsonSerializer.Deserialize<Gespeichert>(File.ReadAllText(Datei)) : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Nur für Tests: Daten setzen, als wären sie gerade geladen.</summary>
    internal void Setzen(List<FlussDto> fluesse, List<SchleuseDto> schleusen) => daten = new Gespeichert(uhr.GetUtcNow(), fluesse, schleusen);

    // ---------- Auswerten ----------

    private sealed record Kammer(string Name, string Gewaesser, double Breite, double Laenge, Func<string, string?> Tag);

    /// <summary>Overpass-Antwort auswerten: Wege mit Geometrie werden Flüsse, Schleusenkammern (mit Mittelpunkt) werden zu Schleusen gebündelt.</summary>
    internal static (List<FlussDto> Fluesse, List<SchleuseDto> Schleusen) Lesen(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var fluesse = new List<FlussDto>();
        var kammern = new List<Kammer>();
        if (!doc.RootElement.TryGetProperty("elements", out var elemente) || elemente.ValueKind != JsonValueKind.Array)
        {
            return (fluesse, []);
        }

        foreach (var e in elemente.EnumerateArray())
        {
            var tags = Tags(e);
            string? Tag(string k) => tags.TryGetValue(k, out var v) && v.Trim().Length > 0 ? v.Trim() : null;

            if (e.TryGetProperty("geometry", out var geo) && geo.ValueKind == JsonValueKind.Array)
            {
                if (Tag("waterway") is not ("river" or "canal") || Linie(geo) is not { Count: >= 2 } punkte)
                {
                    continue;
                }

                var p = Vereinfachen(punkte, ToleranzMeter).SelectMany(q => new[] { Math.Round(q.B, 5), Math.Round(q.L, 5) }).ToArray();
                fluesse.Add(new FlussDto(Tag("name") ?? "", Tag("waterway")!, Meter(Tag), p));
                continue;
            }

            if (Tag("lock") != "yes" && Tag("seamark:type") != "lock_basin")
            {
                continue;
            }

            var (b, l) = e.TryGetProperty("center", out var c) ? (Zahl(c, "lat"), Zahl(c, "lon")) : (Zahl(e, "lat"), Zahl(e, "lon"));
            if (b is null || l is null)
            {
                continue;
            }

            var name = Tag("lock_name") ?? Tag("seamark:name") ?? (Tag("name") is { } n && IstSchleusenName(n) ? n : null) ?? "Schleuse";
            var gewaesser = Tag("name") is { } g && g != name ? g : "";
            kammern.Add(new Kammer(name, gewaesser, b.Value, l.Value, Tag));
        }

        return (fluesse, Buendeln(kammern));
    }

    private static Dictionary<string, string> Tags(JsonElement e)
    {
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

        return tags;
    }

    private static double? Zahl(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;

    private static List<(double B, double L)>? Linie(JsonElement geo)
    {
        var liste = new List<(double B, double L)>();
        foreach (var p in geo.EnumerateArray())
        {
            if (p.ValueKind == JsonValueKind.Object && Zahl(p, "lat") is { } b && Zahl(p, "lon") is { } l)
            {
                liste.Add((b, l));
            }
        }

        return liste;
    }

    private static bool IstSchleusenName(string n) =>
        n.Contains("schleuse", StringComparison.OrdinalIgnoreCase) || n.Contains("sluis", StringComparison.OrdinalIgnoreCase)
        || n.Contains("sluse", StringComparison.OrdinalIgnoreCase) || n.Contains("lock", StringComparison.OrdinalIgnoreCase);

    /// <summary>CEMT-Klasse als Rang 0–7 (I = 1 … Va/Vb = 5, VIa–VIc = 6, VII = 7); unbekannt −1.</summary>
    internal static int CemtRang(string? cemt) => cemt?.Trim().ToUpperInvariant() switch
    {
        "0" => 0,
        "I" => 1,
        "II" => 2,
        "III" => 3,
        "IV" => 4,
        "VA" or "VB" or "V" => 5,
        "VIA" or "VIB" or "VIC" or "VI" => 6,
        "VII" => 7,
        _ => -1,
    };

    /// <summary>Gezeichnete Breite in Metern: <c>width</c>, sonst nach Art und CEMT-Klasse.</summary>
    internal static int Meter(Func<string, string?> tag)
    {
        if (tag("width") is { } w && double.TryParse(w.Replace("m", "", StringComparison.OrdinalIgnoreCase).Replace(',', '.').Trim(),
                NumberStyles.Float, CultureInfo.InvariantCulture, out var m) && m is >= 3 and <= 3000)
        {
            return (int)Math.Round(m);
        }

        var rang = CemtRang(tag("CEMT"));
        return tag("waterway") == "river"
            ? rang >= 5 ? 150 : rang == 4 ? 70 : 40
            : rang >= 6 ? 100 : rang == 5 ? 55 : rang == 4 ? 40 : 20;
    }

    /// <summary>Abstand zweier Punkte in Metern (für kurze Strecken).</summary>
    internal static double Abstand(double b1, double l1, double b2, double l2)
    {
        var x = (l2 - l1) * Math.Cos((b1 + b2) / 2 * Math.PI / 180) * 111_320;
        var y = (b2 - b1) * 110_540;
        return Math.Sqrt((x * x) + (y * y));
    }

    /// <summary>Douglas-Peucker mit Toleranz in Metern; Anfangs- und Endpunkt bleiben.</summary>
    internal static List<(double B, double L)> Vereinfachen(List<(double B, double L)> punkte, double toleranz)
    {
        if (punkte.Count <= 2)
        {
            return punkte;
        }

        var behalten = new bool[punkte.Count];
        behalten[0] = behalten[^1] = true;
        var stapel = new Stack<(int A, int E)>();
        stapel.Push((0, punkte.Count - 1));
        var kb = Math.Cos(punkte[0].B * Math.PI / 180) * 111_320;
        while (stapel.Count > 0)
        {
            var (a, e) = stapel.Pop();
            double ax = punkte[a].L * kb, ay = punkte[a].B * 110_540, ex = punkte[e].L * kb, ey = punkte[e].B * 110_540;
            double dx = ex - ax, dy = ey - ay, len2 = (dx * dx) + (dy * dy);
            var max = -1.0;
            var idx = -1;
            for (var i = a + 1; i < e; i++)
            {
                double px = punkte[i].L * kb, py = punkte[i].B * 110_540;
                var t = len2 == 0 ? 0 : Math.Clamp((((px - ax) * dx) + ((py - ay) * dy)) / len2, 0, 1);
                double qx = ax + (t * dx) - px, qy = ay + (t * dy) - py;
                var d = Math.Sqrt((qx * qx) + (qy * qy));
                if (d > max)
                {
                    max = d;
                    idx = i;
                }
            }

            if (idx > 0 && max > toleranz)
            {
                behalten[idx] = true;
                stapel.Push((a, idx));
                stapel.Push((idx, e));
            }
        }

        return punkte.Where((_, i) => behalten[i]).ToList();
    }

    /// <summary>Kammern gleichen Namens im Umkreis von 1,5 km (ohne Namen 300 m) zu einer Schleuse bündeln.</summary>
    private static List<SchleuseDto> Buendeln(List<Kammer> kammern)
    {
        var gruppen = new List<List<Kammer>>();
        foreach (var k in kammern)
        {
            var grenze = k.Name == "Schleuse" ? 300 : 1500;
            var g = gruppen.FirstOrDefault(x => x[0].Name == k.Name && Abstand(x[0].Breite, x[0].Laenge, k.Breite, k.Laenge) < grenze);
            if (g is null)
            {
                gruppen.Add([k]);
            }
            else
            {
                g.Add(k);
            }
        }

        return gruppen.Select(g =>
        {
            var b = g.Average(k => k.Breite);
            var l = g.Average(k => k.Laenge);
            string? Erstes(params string[] schluessel) => g.SelectMany(k => schluessel.Select(s => k.Tag(s))).FirstOrDefault(v => v is not null);
            var schluessel = string.Create(CultureInfo.InvariantCulture, $"{g[0].Name.ToLowerInvariant()}@{b:F2},{l:F2}");
            return new SchleuseDto(schluessel, g[0].Name, g.Select(k => k.Gewaesser).FirstOrDefault(x => x.Length > 0) ?? "",
                Math.Round(b, 5), Math.Round(l, 5), g.Count, Erstes("vhf", "seamark:communication:channel", "communication:vhf"),
                Erstes("opening_hours"), Erstes("phone", "contact:phone"), Erstes("website", "contact:website"));
        }).OrderBy(s => s.Name, StringComparer.Ordinal).ToList();
    }

    public void Dispose() => sperre.Dispose();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Flüsse und Schleusen (Overpass) nicht abrufbar.")]
    private static partial void LogFehler(ILogger logger, Exception ex);
}
