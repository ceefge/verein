using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Verein.Api.Tiden.Karte;

/// <summary>
/// Strömungspfeile der Karte (Abschnitt <c>App:Karte:Stroemung</c>). <c>Quelle</c>: <c>Aus</c> (Vorgabe), <c>OpenMeteo</c>
/// (Marine-API von Open-Meteo, Oberflächenströmung SMOC von Météo-France/Copernicus Marine einschließlich Gezeitenstrom) oder
/// <c>OgcFeatures</c> (OGC API Features als GeoJSON-Punkte, z. B. ein ldproxy-Dienst des BSH; Adresse und Feldnamen einstellbar).
/// </summary>
public sealed class StroemungOptionen
{
    public string Quelle { get; set; } = "Aus";

    /// <summary>Adresse: bei <c>OpenMeteo</c> der Endpunkt (leer = marine-api.open-meteo.com), bei <c>OgcFeatures</c> die <c>…/items</c>-Adresse.</summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>Quellenangabe unter der Karte (leer = passend zur Quelle).</summary>
    public string Quellenangabe { get; set; } = string.Empty;

    /// <summary>Rasterweite der Pfeile in Grad (Länge, Breite).</summary>
    public double RasterLaenge { get; set; } = 0.5;

    public double RasterBreite { get; set; } = 0.35;

    /// <summary>Seegebiete für das Raster (<c>West,Süd,Ost,Nord</c> in Grad); Punkte an Land fallen nach dem ersten Abruf weg.</summary>
    public List<string> Gebiete { get; set; } = ["3.5,52.3,9.8,58.0", "9.8,53.9,19.5,60.0"];

    // ----- nur OgcFeatures -----

    /// <summary>Feld mit dem Zeitpunkt (ISO 8601).</summary>
    public string ZeitFeld { get; set; } = "time";

    /// <summary>Feld mit dem Betrag der Strömung (Einheit <see cref="Einheit"/>); leer, wenn U/V geliefert werden.</summary>
    public string GeschwindigkeitFeld { get; set; } = "speed";

    /// <summary>Feld mit der Richtung in Grad (<see cref="RichtungNach"/>: wohin die Strömung setzt, sonst woher).</summary>
    public string RichtungFeld { get; set; } = "direction";

    /// <summary>Komponenten nach Osten und Norden (Einheit <see cref="Einheit"/>), statt Betrag und Richtung.</summary>
    public string UFeld { get; set; } = "u";

    public string VFeld { get; set; } = "v";

    /// <summary><c>m/s</c>, <c>cm/s</c>, <c>kn</c> oder <c>km/h</c>.</summary>
    public string Einheit { get; set; } = "m/s";

    public bool RichtungNach { get; set; } = true;

    public int Limit { get; set; } = 10000;

    public bool Aus => string.IsNullOrWhiteSpace(Quelle) || string.Equals(Quelle, "Aus", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Strömung an einem Punkt: Zeit (UTC), Betrag in m/s, Richtung in Grad, wohin sie setzt.</summary>
public sealed record StromReihe(double Breite, double Laenge, IReadOnlyList<(DateTimeOffset Zeit, double Ms, double GradNach)> Werte);

/// <summary>Eine Datenquelle der Strömung.</summary>
public interface IStroemungsQuelle
{
    /// <summary>Quellenangabe für die Karte.</summary>
    string Angabe { get; }

    /// <summary>Strömung an den Punkten (die Quelle darf eigene Punkte liefern) zwischen <paramref name="von"/> und <paramref name="bis"/>.</summary>
    Task<IReadOnlyList<StromReihe>> AbrufenAsync(IReadOnlyList<(double Breite, double Laenge)> punkte, DateTimeOffset von, DateTimeOffset bis,
        CancellationToken ct);
}

/// <summary>
/// Open-Meteo Marine-API (ohne Schlüssel, CC BY 4.0): <c>hourly=ocean_current_velocity,ocean_current_direction</c> für bis zu 100
/// Punkte je Abfrage. Antwort je Punkt mit <c>latitude</c>, <c>longitude</c>, <c>utc_offset_seconds</c>, <c>hourly.time</c> und den
/// Reihen sowie <c>hourly_units</c>; bei mehreren Punkten als Liste. Die Richtung gibt an, wohin die Strömung setzt.
/// </summary>
public sealed class OpenMeteoStroemung(HttpClient http, StroemungOptionen o) : IStroemungsQuelle
{
    public const string Standard = "https://marine-api.open-meteo.com/v1/marine";

    private const int JeAbfrage = 100;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public const string Quellenangabe = "Open-Meteo.com (Météo-France SMOC, Copernicus Marine), CC BY 4.0";

    /// <summary>Meldet nach jeder Abfrage (fertige Punkte, alle Punkte).</summary>
    public Action<int, int>? Fortschritt { get; set; }

    public string Angabe => Quellenangabe;

    public async Task<IReadOnlyList<StromReihe>> AbrufenAsync(IReadOnlyList<(double Breite, double Laenge)> punkte, DateTimeOffset von,
        DateTimeOffset bis, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(punkte);
        var basis = string.IsNullOrWhiteSpace(o.Url) ? Standard : o.Url.Trim();
        var tage = Math.Clamp((int)Math.Ceiling((bis - DateTimeOffset.UtcNow).TotalDays) + 1, 1, 7);
        var erg = new List<StromReihe>();
        var fertig = 0;
        Fortschritt?.Invoke(0, punkte.Count);
        foreach (var teil in punkte.Chunk(JeAbfrage))
        {
            var url = $"{basis}?latitude={string.Join(',', teil.Select(p => p.Breite.ToString("0.###", Inv)))}"
                      + $"&longitude={string.Join(',', teil.Select(p => p.Laenge.ToString("0.###", Inv)))}"
                      + $"&hourly=ocean_current_velocity,ocean_current_direction&timezone=GMT&forecast_days={tage.ToString(Inv)}"
                      // Ohne "nearest" sucht die Marine-API zu Landpunkten eine Meereszelle und liefert Strömung mitten in Jütland oder Fünen;
                      // so kommt an Land null zurück, und der Punkt wird als Land gemerkt.
                      + "&cell_selection=nearest";
            var json = await OpenMeteoTakt.AbrufenAsync(http, new Uri(url), OpenMeteoTakt.Gewicht(teil.Length, 2), ct);
            erg.AddRange(Lesen(json).Where(r => r.Werte.Count == 0 || r.Werte.Any(w => w.Zeit >= von && w.Zeit <= bis)));
            fertig += teil.Length;
            Fortschritt?.Invoke(fertig, punkte.Count);
        }

        return erg;
    }

    /// <summary>Antwort auswerten (ein Objekt oder eine Liste); Punkte ohne Werte (Land) kommen mit leerer Reihe zurück.</summary>
    public static List<StromReihe> Lesen(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var wurzel = doc.RootElement;
        if (wurzel.ValueKind == JsonValueKind.Object && wurzel.TryGetProperty("error", out var fehler) && fehler.ValueKind == JsonValueKind.True)
        {
            throw new InvalidDataException("Open-Meteo: " + (wurzel.TryGetProperty("reason", out var r) ? r.GetString() : "Fehler"));
        }

        var orte = wurzel.ValueKind == JsonValueKind.Array ? wurzel.EnumerateArray().ToList() : [wurzel];
        var erg = new List<StromReihe>();
        foreach (var ort in orte)
        {
            if (ort.ValueKind != JsonValueKind.Object || Json.Zahl(ort, "latitude") is not { } b || Json.Zahl(ort, "longitude") is not { } l)
            {
                continue;
            }

            var versatz = TimeSpan.FromSeconds(Json.Zahl(ort, "utc_offset_seconds") ?? 0);
            var faktor = 1 / 3.6;
            if (ort.TryGetProperty("hourly_units", out var einheiten) && Json.Text(einheiten, "ocean_current_velocity") is { } e)
            {
                faktor = Json.FaktorMs(e) ?? throw new InvalidDataException($"Open-Meteo: unbekannte Einheit {e}.");
            }

            var werte = new List<(DateTimeOffset, double, double)>();
            if (ort.TryGetProperty("hourly", out var h) && h.ValueKind == JsonValueKind.Object && h.TryGetProperty("time", out var zeiten)
                && h.TryGetProperty("ocean_current_velocity", out var v) && h.TryGetProperty("ocean_current_direction", out var d)
                && zeiten.ValueKind == JsonValueKind.Array && v.ValueKind == JsonValueKind.Array && d.ValueKind == JsonValueKind.Array)
            {
                var n = Math.Min(zeiten.GetArrayLength(), Math.Min(v.GetArrayLength(), d.GetArrayLength()));
                for (var i = 0; i < n; i++)
                {
                    if (zeiten[i].ValueKind != JsonValueKind.String
                        || !DateTime.TryParse(zeiten[i].GetString(), Inv, DateTimeStyles.None, out var lokal)
                        || v[i].ValueKind != JsonValueKind.Number || d[i].ValueKind != JsonValueKind.Number)
                    {
                        continue;
                    }

                    var zeit = new DateTimeOffset(DateTime.SpecifyKind(lokal, DateTimeKind.Unspecified), versatz).ToUniversalTime();
                    werte.Add((zeit, v[i].GetDouble() * faktor, Json.Grad(d[i].GetDouble())));
                }
            }

            erg.Add(new StromReihe(b, l, werte));
        }

        return erg;
    }
}

/// <summary>
/// OGC API Features (GeoJSON): <c>GET {Url}?f=json&amp;limit=…&amp;bbox=W,S,O,N&amp;datetime=von/bis</c>, Punkte mit Zeit und Strömung
/// (Betrag und Richtung oder U/V) in den eingestellten Feldern. Gedacht für einen Strömungsdienst des BSH auf gdi.bsh.de (ldproxy).
/// </summary>
public sealed class OgcStroemung(HttpClient http, StroemungOptionen o) : IStroemungsQuelle
{
    public const string Quellenangabe = "© Bundesamt für Seeschifffahrt und Hydrographie (BSH)";

    public string Angabe => Quellenangabe;

    public async Task<IReadOnlyList<StromReihe>> AbrufenAsync(IReadOnlyList<(double Breite, double Laenge)> punkte, DateTimeOffset von,
        DateTimeOffset bis, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(o.Url))
        {
            throw new InvalidDataException("Für die Strömung (OgcFeatures) fehlt App:Karte:Stroemung:Url.");
        }

        var g = RevierKarte.Gebiet;
        var inv = CultureInfo.InvariantCulture;
        var url = o.Url.Trim();
        url += (url.Contains('?', StringComparison.Ordinal) ? "&" : "?")
               + string.Create(inv, $"f=json&limit={o.Limit}&bbox={g.West},{g.Sued},{g.Ost},{g.Nord}")
               + $"&datetime={Uri.EscapeDataString(von.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", inv))}/{Uri.EscapeDataString(bis.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", inv))}";
        using var antwort = await http.GetAsync(new Uri(url), ct);
        antwort.EnsureSuccessStatusCode();
        return Lesen(await antwort.Content.ReadAsStringAsync(ct), o);
    }

    /// <summary>GeoJSON-FeatureCollection auswerten: je Lage eine Reihe, nach Zeit sortiert.</summary>
    public static List<StromReihe> Lesen(string json, StroemungOptionen o)
    {
        ArgumentNullException.ThrowIfNull(o);
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("features", out var features) || features.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("Strömung: Antwort ohne features.");
        }

        var faktor = Json.FaktorMs(o.Einheit) ?? 1;
        var jeOrt = new Dictionary<(double, double), List<(DateTimeOffset, double, double)>>();
        foreach (var f in features.EnumerateArray())
        {
            if (!f.TryGetProperty("geometry", out var geo) || geo.ValueKind != JsonValueKind.Object
                || !geo.TryGetProperty("coordinates", out var k) || k.ValueKind != JsonValueKind.Array || k.GetArrayLength() < 2
                || k[0].ValueKind != JsonValueKind.Number || k[1].ValueKind != JsonValueKind.Number
                || !f.TryGetProperty("properties", out var p) || p.ValueKind != JsonValueKind.Object
                || Json.Text(p, o.ZeitFeld) is not { } zt
                || !DateTimeOffset.TryParse(zt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var zeit))
            {
                continue;
            }

            double ms, grad;
            if (Json.Zahl(p, o.GeschwindigkeitFeld) is { } betrag && Json.Zahl(p, o.RichtungFeld) is { } richtung)
            {
                ms = betrag * faktor;
                grad = Json.Grad(o.RichtungNach ? richtung : richtung + 180);
            }
            else if (Json.Zahl(p, o.UFeld) is { } u && Json.Zahl(p, o.VFeld) is { } v)
            {
                ms = Math.Sqrt((u * u) + (v * v)) * faktor;
                grad = Json.Grad(Math.Atan2(u, v) * 180 / Math.PI);
            }
            else
            {
                continue;
            }

            if (!double.IsFinite(ms) || ms < 0 || ms > 10)
            {
                continue;
            }

            var ort = (Math.Round(k[1].GetDouble(), 4), Math.Round(k[0].GetDouble(), 4));
            if (!jeOrt.TryGetValue(ort, out var l))
            {
                jeOrt[ort] = l = [];
            }

            l.Add((zeit.ToUniversalTime(), ms, grad));
        }

        return jeOrt.Select(x => new StromReihe(x.Key.Item1, x.Key.Item2, x.Value.OrderBy(w => w.Item1).ToList())).ToList();
    }
}

/// <summary>Kleine Hilfen zum Lesen der Antworten.</summary>
internal static class Json
{
    public static string? Text(JsonElement e, string name) =>
        name.Length > 0 && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    public static double? Zahl(JsonElement e, string name)
    {
        if (name.Length == 0 || !e.TryGetProperty(name, out var v))
        {
            return null;
        }

        return v.ValueKind switch
        {
            JsonValueKind.Number when v.GetDouble() is var d && double.IsFinite(d) => d,
            JsonValueKind.String when double.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d) => d,
            _ => null,
        };
    }

    /// <summary>Umrechnungsfaktor einer Geschwindigkeitseinheit nach m/s; <c>null</c>, wenn unbekannt.</summary>
    public static double? FaktorMs(string einheit) => einheit.Trim().ToLowerInvariant() switch
    {
        "m/s" or "ms" or "m s-1" => 1,
        "cm/s" or "cm s-1" => 0.01,
        "km/h" or "kmh" => 1 / 3.6,
        "kn" or "kt" or "knots" => 1852.0 / 3600,
        "mph" => 0.44704,
        _ => null,
    };

    public static double Grad(double g) => ((g % 360) + 360) % 360;
}

/// <summary>
/// Strömung für die Karte (<c>GET /api/tiden/karte/stroemung</c>): ruft die eingestellte Quelle für ein grobes Raster über den
/// Seegebieten ab (erst wenn jemand die Ebene einschaltet), hält das Ergebnis drei Stunden und nach einem Fehlschlag das letzte bis zu
/// sechs Stunden vor (zehn Minuten Pause bis zum nächsten Versuch). Je Zeitschritt (jetzt … +48 h) Betrag in Knoten und Richtung.
/// </summary>
public sealed partial class Stroemung(IOptions<AppOptions> options, IHttpClientFactory http, TimeProvider uhr, ILogger<Stroemung> log) : IDisposable
{
    public const string HttpName = "karte-stroemung";

    /// <summary>
    /// So lange gilt ein Abruf (SMOC wird einmal am Tag gerechnet); hält zusammen mit dem Wind die Abrufe bei Open-Meteo
    /// im freien Rahmen, auch wenn die Karte den ganzen Tag offen ist.
    /// </summary>
    public static readonly TimeSpan Frisch = TimeSpan.FromHours(3);
    private static readonly TimeSpan Ersatz = TimeSpan.FromHours(6);
    private static readonly TimeSpan PauseNachFehler = TimeSpan.FromMinutes(10);

    public const string NichtVerfuegbar = "Strömung derzeit nicht verfügbar.";

    /// <summary>Strömung zu einem Zeitschritt: Knoten (eine Nachkommastelle) und Richtung, wohin sie setzt.</summary>
    public sealed record StromWertDto(double Kn, int Grad);

    public sealed record StromPunktDto(double Breite, double Laenge, IReadOnlyList<StromWertDto?> Werte);

    /// <summary>Mit <c>Laedt</c> läuft gerade ein Abruf (<c>Fortschritt</c> in Prozent); die Karte fragt dann nach kurzer Zeit erneut.</summary>
    public sealed record StroemungDto(
        bool Aktiv, bool Verfuegbar, string? Quelle, string? Hinweis, DateTimeOffset Start, IReadOnlyList<int> Stunden, DateTimeOffset? Stand,
        IReadOnlyList<StromPunktDto> Punkte, bool Laedt = false, int? Fortschritt = null);

    public const string WirdGeladen = "Strömung wird geladen …";

    private readonly SemaphoreSlim sperre = new(1, 1);
    private readonly HashSet<(double, double)> land = [];
    private (DateTimeOffset Zeit, IReadOnlyList<StromReihe> Reihen, string Angabe)? letzter;
    private DateTimeOffset? fehlschlag;

    private StroemungOptionen O => options.Value.Karte.Stroemung;

    /// <summary>Quelle laut Einstellung; <c>null</c> bei <c>Aus</c> oder unbekanntem Namen.</summary>
    internal IStroemungsQuelle? Quelle(HttpClient client) => O.Quelle.Trim().ToLowerInvariant() switch
    {
        "openmeteo" or "open-meteo" => new OpenMeteoStroemung(client, O),
        "ogcfeatures" or "ogc" or "bsh" => new OgcStroemung(client, O),
        _ => null,
    };

    /// <summary>Rasterpunkte (Mitten der Zellen) über den eingestellten Seegebieten.</summary>
    public static List<(double Breite, double Laenge)> Raster(StroemungOptionen o)
    {
        ArgumentNullException.ThrowIfNull(o);
        var dl = Math.Max(0.05, o.RasterLaenge);
        var db = Math.Max(0.05, o.RasterBreite);
        var erg = new List<(double, double)>();
        foreach (var g in o.Gebiete)
        {
            var t = g.Split(',', StringSplitOptions.TrimEntries);
            if (t.Length != 4 || !t.All(x => double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out _)))
            {
                continue;
            }

            var w = t.Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToArray();
            for (var b = w[1] + (db / 2); b < w[3]; b += db)
            {
                for (var l = w[0] + (dl / 2); l < w[2]; l += dl)
                {
                    var p = (Math.Round(b, 3), Math.Round(l, 3));
                    if (!erg.Contains(p))
                    {
                        erg.Add(p);
                    }
                }
            }
        }

        return erg;
    }

    /// <summary>Nur, ob eine Quelle eingerichtet ist (ohne Abruf) – damit die Karte den Schalter nur dann anbietet.</summary>
    public StroemungDto Status()
    {
        var angabe = O.Quelle.Trim().ToLowerInvariant() switch
        {
            "openmeteo" or "open-meteo" => OpenMeteoStroemung.Quellenangabe,
            "ogcfeatures" or "ogc" or "bsh" => OgcStroemung.Quellenangabe,
            _ => null,
        };
        var start = Zeitschritte.Start(uhr.GetUtcNow());
        return angabe is null
            ? new StroemungDto(false, false, null, "Strömungsdaten sind nicht eingerichtet.", start, Zeitschritte.Stunden, null, [])
            : new StroemungDto(true, false, O.Quellenangabe.Length > 0 ? O.Quellenangabe : angabe, null, start, Zeitschritte.Stunden, null, []);
    }

    /// <summary>Höchstens so lange wartet eine Anfrage auf einen laufenden Abruf, danach antwortet sie mit dem Fortschritt.</summary>
    internal static TimeSpan Warten { get; set; } = TimeSpan.FromSeconds(2.5);

    private readonly Lock schutz = new();
    private Task laufend = Task.CompletedTask;
    private int fertig;
    private int gesamt;

    /// <summary>Fortschritt des laufenden Abrufs in Prozent; <c>null</c>, wenn keiner läuft.</summary>
    public int? Fortschritt => laufend.IsCompleted ? null : gesamt > 0 ? Math.Clamp(100 * Volatile.Read(ref fertig) / gesamt, 0, 99) : 0;

    /// <summary>
    /// Startet im Hintergrund einen Abruf, wenn die Daten fehlen oder älter als <see cref="Frisch"/> sind (mit
    /// <paramref name="vorzeitig"/> schon ab drei Vierteln davon, für das Vorladen) und keine Fehlerpause läuft; sonst nichts.
    /// Liefert den laufenden Abruf.
    /// </summary>
    public Task Aktualisieren(bool vorzeitig = false)
    {
        lock (schutz)
        {
            if (!laufend.IsCompleted)
            {
                return laufend;
            }

            var jetzt = uhr.GetUtcNow();
            var grenze = vorzeitig ? Frisch * 0.75 : Frisch;
            if ((letzter is { } l && jetzt - l.Zeit < grenze && jetzt >= l.Zeit) || (fehlschlag is { } f && jetzt - f < PauseNachFehler))
            {
                return Task.CompletedTask;
            }

            (fertig, gesamt) = (0, 0);
            laufend = Task.Run(() => HolenAsync(CancellationToken.None));
            return laufend;
        }
    }

    private async Task HolenAsync(CancellationToken ct)
    {
        var jetzt = uhr.GetUtcNow();
        var start = Zeitschritte.Start(jetzt);
        using var client = http.CreateClient(HttpName);
        var quelle = Quelle(client);
        if (quelle is null)
        {
            return;
        }

        if (quelle is OpenMeteoStroemung om)
        {
            om.Fortschritt = (a, b) => { Volatile.Write(ref gesamt, b); Volatile.Write(ref fertig, a); };
        }

        var angabe = O.Quellenangabe.Length > 0 ? O.Quellenangabe : quelle.Angabe;
        await sperre.WaitAsync(ct);
        try
        {
            var punkte = Raster(O).Where(p => !land.Contains(p)).ToList();
            var reihen = await quelle.AbrufenAsync(punkte, start.AddHours(-1), start.AddHours(Zeitschritte.Stunden[^1] + 1), ct);
            if (reihen.Any(r => r.Werte.Count > 0))
            {
                // Punkte ohne Werte liegen an Land (nur merken, wenn die Quelle überhaupt Werte geliefert hat).
                foreach (var r in reihen.Where(r => r.Werte.Count == 0))
                {
                    land.Add((Math.Round(r.Breite, 3), Math.Round(r.Laenge, 3)));
                }

                letzter = (jetzt, Ausduennen(reihen.Where(r => r.Werte.Count > 0).ToList(), O), angabe);
                fehlschlag = null;
            }
            else
            {
                throw new InvalidDataException("Strömung: keine Werte geliefert.");
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidDataException
                                       or FormatException or InvalidOperationException)
        {
            fehlschlag = jetzt;
            LogFehler(log, ex);
        }
        finally
        {
            sperre.Release();
        }
    }

    /// <summary>
    /// Strömung für die Karte: frische Daten sofort; sonst beginnt der Abruf im Hintergrund. Gibt es noch ältere Daten (bis
    /// <see cref="Ersatz"/>), kommen diese; sonst wartet die Anfrage bis <see cref="Warten"/> und meldet danach „wird geladen“
    /// mit dem Fortschritt (die Karte fragt dann erneut).
    /// </summary>
    public async Task<StroemungDto> AbrufenAsync(CancellationToken ct)
    {
        var start = Zeitschritte.Start(uhr.GetUtcNow());
        using (var probe = http.CreateClient(HttpName))
        {
            if (Quelle(probe) is null)
            {
                return new StroemungDto(false, false, null, "Strömungsdaten sind nicht eingerichtet.", start, Zeitschritte.Stunden, null, []);
            }
        }

        var t = Aktualisieren();
        if (!t.IsCompleted && !(letzter is { } alt && uhr.GetUtcNow() - alt.Zeit <= Ersatz))
        {
            await Task.WhenAny(t, Task.Delay(Warten, ct));
        }

        var angabe = Status().Quelle;
        if (letzter is not { } d || uhr.GetUtcNow() - d.Zeit > Ersatz)
        {
            return t.IsCompleted
                ? new StroemungDto(true, false, angabe, NichtVerfuegbar, start, Zeitschritte.Stunden, null, [])
                : new StroemungDto(true, false, angabe, WirdGeladen, start, Zeitschritte.Stunden, null, [], true, Fortschritt);
        }

        var liste = d.Reihen.Select(r => new StromPunktDto(r.Breite, r.Laenge, Werte(r, start, Zeitschritte.Stunden)))
            .Where(p => p.Werte.Any(w => w is not null)).ToList();
        return liste.Count == 0
            ? new StroemungDto(true, false, d.Angabe, NichtVerfuegbar, start, Zeitschritte.Stunden, d.Zeit, [])
            : new StroemungDto(true, true, d.Angabe, null, start, Zeitschritte.Stunden, d.Zeit, liste, !t.IsCompleted, Fortschritt);
    }

    /// <summary>Werte einer Reihe zu den Zeitschritten (nächster Wert, höchstens 90 Minuten entfernt).</summary>
    public static List<StromWertDto?> Werte(StromReihe r, DateTimeOffset start, IReadOnlyList<int> stunden)
    {
        ArgumentNullException.ThrowIfNull(r);
        ArgumentNullException.ThrowIfNull(stunden);
        var zeiten = r.Werte.Select(w => w.Zeit).ToList();
        return stunden.Select(h =>
        {
            var i = Zeitschritte.NaechsterIndex(zeiten, start.AddHours(h));
            return i < 0 ? null : new StromWertDto(Math.Round(r.Werte[i].Ms * 3600 / 1852, 1), (int)Math.Round(r.Werte[i].GradNach) % 360);
        }).ToList();
    }

    /// <summary>Höchstens ein Punkt je Rasterzelle (für Quellen mit dichtem eigenem Gitter).</summary>
    internal static List<StromReihe> Ausduennen(List<StromReihe> reihen, StroemungOptionen o)
    {
        var dl = Math.Max(0.05, o.RasterLaenge);
        var db = Math.Max(0.05, o.RasterBreite);
        return reihen.GroupBy(r => (Math.Floor(r.Breite / db), Math.Floor(r.Laenge / dl))).Select(g => g.First()).ToList();
    }

    public void Dispose() => sperre.Dispose();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Strömung für die Karte nicht abrufbar.")]
    private static partial void LogFehler(ILogger logger, Exception ex);
}
