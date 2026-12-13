using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace Verein.Api.Tiden;

/// <summary>Rohdaten einer MOSMIX-Stationsvorhersage: Zeitschritte (UTC) und je Element ein Wert je Zeitschritt (fehlend = null).</summary>
public sealed record MosmixVorhersage(
    string Station, string? Name, DateTimeOffset? Ausgabe, IReadOnlyList<DateTimeOffset> Zeiten, IReadOnlyDictionary<string, double?[]> Werte)
{
    public double? Wert(string element, int i) =>
        Werte.TryGetValue(element, out var w) && i < w.Length ? w[i] : null;
}

/// <summary>Drei Stunden eines Tages (ab <c>Zeit</c>) für die aufklappbare Tageszeile.</summary>
public sealed record WetterAbschnittDto(
    DateTimeOffset Zeit, string Symbol, int? Temp, double? RegenMm, int? WindBft, int? WindKn, int? BoeKn, string? Richtung, int? RichtungGrad);

/// <summary>
/// Wetter eines Tages: Symbol aus dem markantesten Wetter zwischen 6 und 21 Uhr (sonst Bewölkung), Höchst-/Tiefsttemperatur in °C,
/// Niederschlag in mm mit Wahrscheinlichkeit in %, mittlerer Wind tagsüber und stärkste Böe (Beaufort und Knoten), vorherrschende
/// Richtung (woher).
/// </summary>
public sealed record WetterTagDto(
    DateOnly Datum, string Symbol, string Beschreibung, int? TempMax, int? TempMin, double? RegenMm, int? RegenRisiko, int? WindBft,
    int? WindKn, int? BoeBft, int? BoeKn, string? Richtung, int? RichtungGrad, IReadOnlyList<WetterAbschnittDto> Abschnitte);

/// <summary>Vorhersage für einen Hafen; <c>Verfuegbar</c> ist false, wenn der DWD nicht erreichbar ist (die Tiden gehen trotzdem).</summary>
public sealed record WetterDto(
    string Hafen, string Station, string? StationName, DateTimeOffset? Ausgabe, bool Verfuegbar, IReadOnlyList<WetterTagDto> Tage);

/// <summary>
/// Stationsvorhersage MOSMIX_L des Deutschen Wetterdienstes (offene Daten, Quelle: Deutscher Wetterdienst): stündliche Werte für
/// rund zehn Tage, viermal täglich neu gerechnet. Abgerufen wird die KMZ-Datei (ZIP mit einer KML-Datei) der nächstgelegenen
/// Station; das Ergebnis gilt eine Stunde, nach einem gescheiterten Abruf das letzte noch einen Tag. Übertragen wird nur die
/// Stationskennung.
/// </summary>
public sealed partial class DwdWetter(HttpClient http, TimeProvider uhr, ILogger<DwdWetter> log)
{
    public const string Basis = "https://opendata.dwd.de/weather/local_forecasts/mos/MOSMIX_L/single_stations/";

    public static readonly XNamespace Dwd = "https://opendata.dwd.de/weather/lib/pointforecast_dwd_extension_V1_0.xsd";
    public static readonly XNamespace Kml = "http://www.opengis.net/kml/2.2";

    public static readonly TimeSpan Frisch = TimeSpan.FromHours(1);
    private static readonly TimeSpan Ersatz = TimeSpan.FromHours(24);
    private static readonly TimeSpan PauseNachFehler = TimeSpan.FromMinutes(5);

    private sealed record Eintrag(MosmixVorhersage? Vorhersage, DateTimeOffset? Erfolg, DateTimeOffset? Fehlschlag);

    private static readonly ConcurrentDictionary<string, Eintrag> Zwischenspeicher = new();
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Sperren = new();
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Adresse(string station) =>
        $"{Basis}{Uri.EscapeDataString(station)}/kml/MOSMIX_L_LATEST_{Uri.EscapeDataString(station)}.kmz";

    /// <summary>Vorhersage einer Station; <c>null</c>, wenn sie weder abrufbar ist noch ein Ergebnis des letzten Tages vorliegt.</summary>
    public async Task<MosmixVorhersage?> FuerAsync(string station, CancellationToken ct)
    {
        if (Frische(station) is { } frisch)
        {
            return frisch;
        }

        var sperre = Sperren.GetOrAdd(station, _ => new SemaphoreSlim(1, 1));
        await sperre.WaitAsync(ct);
        try
        {
            // Wer auf die Sperre gewartet hat, bekommt das Ergebnis des Vorgängers.
            if (Frische(station) is { } inzwischen)
            {
                return inzwischen;
            }

            var jetzt = uhr.GetUtcNow();
            Zwischenspeicher.TryGetValue(station, out var alt);
            if (alt?.Fehlschlag is { } fehlschlag && jetzt - fehlschlag < PauseNachFehler)
            {
                return Ersatzweise(alt, jetzt);
            }

            try
            {
                using var antwort = await http.GetAsync(Adresse(station), ct);
                antwort.EnsureSuccessStatusCode();
                await using var strom = await antwort.Content.ReadAsStreamAsync(ct);
                using var puffer = new MemoryStream();
                await strom.CopyToAsync(puffer, ct);
                puffer.Position = 0;
                var v = KmzLesen(puffer);
                Zwischenspeicher[station] = new Eintrag(v, jetzt, null);
                return v;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidDataException or XmlException
                                           or InvalidOperationException or FormatException)
            {
                if (ct.IsCancellationRequested)
                {
                    throw;
                }

                NichtAbrufbar(log, station, ex);
                var e = (alt ?? new Eintrag(null, null, null)) with { Fehlschlag = jetzt };
                Zwischenspeicher[station] = e;
                return Ersatzweise(e, jetzt);
            }
        }
        finally
        {
            sperre.Release();
        }
    }

    private MosmixVorhersage? Frische(string station) =>
        Zwischenspeicher.TryGetValue(station, out var e) && e.Erfolg is { } erfolg && uhr.GetUtcNow() - erfolg < Frisch ? e.Vorhersage : null;

    private static MosmixVorhersage? Ersatzweise(Eintrag e, DateTimeOffset jetzt) =>
        e.Erfolg is { } erfolg && jetzt - erfolg < Ersatz ? e.Vorhersage : null;

    /// <summary>Nur für Tests: Zwischenspeicher einer Station leeren.</summary>
    internal static void Vergessen(string station) => Zwischenspeicher.TryRemove(station, out _);

    /// <summary>KMZ (ZIP mit einer KML-Datei) auswerten.</summary>
    public static MosmixVorhersage KmzLesen(Stream kmz)
    {
        using var zip = new ZipArchive(kmz, ZipArchiveMode.Read, leaveOpen: true);
        var eintrag = zip.Entries.FirstOrDefault(e => e.FullName.EndsWith(".kml", StringComparison.OrdinalIgnoreCase))
                      ?? throw new InvalidDataException("KMZ ohne KML-Datei.");
        using var s = eintrag.Open();
        return KmlLesen(XDocument.Load(s));
    }

    /// <summary>KML der MOSMIX-Stationsvorhersage auswerten (öffentlich für Tests).</summary>
    public static MosmixVorhersage KmlLesen(XDocument doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var zeiten = doc.Descendants(Dwd + "TimeStep")
            .Select(t => DateTimeOffset.Parse(t.Value.Trim(), Inv, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal))
            .ToList();
        DateTimeOffset? ausgabe = doc.Descendants(Dwd + "IssueTime").FirstOrDefault() is { } it
                                  && DateTimeOffset.TryParse(it.Value.Trim(), Inv, DateTimeStyles.AssumeUniversal, out var a) ? a : null;
        var platz = doc.Descendants(Kml + "Placemark").FirstOrDefault()
                    ?? throw new InvalidDataException("KML ohne Placemark.");
        var werte = new Dictionary<string, double?[]>();
        foreach (var f in platz.Descendants(Dwd + "Forecast"))
        {
            if ((string?)f.Attribute(Dwd + "elementName") is not { Length: > 0 } name || f.Element(Dwd + "value") is not { } v)
            {
                continue;
            }

            var teile = v.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var reihe = new double?[zeiten.Count];
            for (var i = 0; i < reihe.Length && i < teile.Length; i++)
            {
                reihe[i] = double.TryParse(teile[i], NumberStyles.Float, Inv, out var d) && double.IsFinite(d) ? d : null;
            }

            werte[name] = reihe;
        }

        var station = platz.Element(Kml + "name")?.Value.Trim() ?? "";
        var beschreibung = platz.Element(Kml + "description")?.Value.Trim();
        return new MosmixVorhersage(station, string.IsNullOrEmpty(beschreibung) ? null : beschreibung, ausgabe, zeiten, werte);
    }

    // ---------- Umrechnungen ----------

    public static double Celsius(double kelvin) => kelvin - 273.15;

    public static int Knoten(double ms) => (int)Math.Round(ms * 3600 / 1852, MidpointRounding.AwayFromZero);

    private static readonly double[] BftGrenzen = [0.3, 1.6, 3.4, 5.5, 8.0, 10.8, 13.9, 17.2, 20.8, 24.5, 28.5, 32.7];

    /// <summary>Beaufort aus m/s (Obergrenzen der Stufen 0–11 laut WMO).</summary>
    public static int Beaufort(double ms)
    {
        var bft = 0;
        while (bft < BftGrenzen.Length && ms >= BftGrenzen[bft])
        {
            bft++;
        }

        return bft;
    }

    private static readonly string[] Rose = ["N", "NO", "O", "SO", "S", "SW", "W", "NW"];

    /// <summary>Windrichtung (woher, Grad) als Himmelsrichtung mit acht Strichen.</summary>
    public static string Himmelsrichtung(double grad) => Rose[(int)Math.Round(((grad % 360) + 360) % 360 / 45) % 8];

    // ---------- Symbole ----------

    /// <summary>Kategorie und Rang eines signifikanten Wetters (WMO 4677, wie MOSMIX es liefert); 0 = kein signifikantes Wetter.</summary>
    public static (string Symbol, string Beschreibung, int Rang) Wetter(int ww) => ww switch
    {
        >= 95 and <= 99 => ("gewitter", "Gewitter", 10),
        56 or 57 or 66 or 67 => ("schneeregen", "Gefrierender Regen, Glätte", 9),
        85 or 86 => ("schnee", "Schneeschauer", 8),
        83 or 84 => ("schneeregen", "Schneeregenschauer", 8),
        >= 80 and <= 82 => ("schauer", "Schauer", 7),
        >= 70 and <= 79 => ("schnee", "Schnee", 6),
        68 or 69 => ("schneeregen", "Schneeregen", 6),
        >= 60 and <= 65 => ("regen", "Regen", 5),
        >= 50 and <= 55 => ("spruehregen", "Sprühregen", 4),
        >= 40 and <= 49 => ("nebel", "Nebel", 3),
        _ => ("", "", 0),
    };

    /// <summary>Bewölkung (Gesamtbedeckung in %) als Symbol.</summary>
    public static (string Symbol, string Beschreibung) Bewoelkung(double prozent) => prozent switch
    {
        < 20 => ("klar", "Sonnig"),
        < 50 => ("heiter", "Heiter"),
        < 80 => ("wolkig", "Wolkig"),
        _ => ("bedeckt", "Bedeckt"),
    };

    private static (string Symbol, string Beschreibung) Bewoelkung(int ww) => ww switch
    {
        0 => ("klar", "Sonnig"),
        1 => ("heiter", "Heiter"),
        2 => ("wolkig", "Wolkig"),
        _ => ("bedeckt", "Bedeckt"),
    };

    /// <summary>Werte einer Stunde (Zeit = Ende der Stunde wie bei MOSMIX).</summary>
    private sealed record Stunde(
        DateTimeOffset Zeit, DateTimeOffset Lokal, double? Temp, double? Tx, double? Tn, double? Regen, double? Risiko, double? Rh00,
        double? Wind, double? Boe, double? Richtung, int? Ww, double? Wolken);

    /// <summary>
    /// Tageswerte ab <paramref name="heute"/> (höchstens <paramref name="tage"/> Tage) in der Vereinszeit. Ein Tag erscheint nur mit
    /// mindestens 12 Stundenwerten – außer heute, wo der Rest des Tages genügt.
    /// </summary>
    public static List<WetterTagDto> Tage(MosmixVorhersage v, TimeZoneInfo zone, DateOnly heute, int tage = 10)
    {
        ArgumentNullException.ThrowIfNull(v);
        var stunden = new List<Stunde>();
        for (var i = 0; i < v.Zeiten.Count; i++)
        {
            var z = v.Zeiten[i];
            var temp = v.Wert("TTT", i);
            stunden.Add(new Stunde(z, TimeZoneInfo.ConvertTime(z, zone), temp is { } t ? Celsius(t) : null,
                v.Wert("TX", i) is { } tx ? Celsius(tx) : null, v.Wert("TN", i) is { } tn ? Celsius(tn) : null,
                v.Wert("RR1c", i), v.Wert("wwP", i) ?? v.Wert("R101", i), v.Wert("Rh00", i),
                v.Wert("FF", i), v.Wert("FX1", i), v.Wert("DD", i), v.Wert("ww", i) is { } ww ? (int)Math.Round(ww) : null, v.Wert("N", i)));
        }

        var erg = new List<WetterTagDto>();
        // Wert zur vollen Stunde gilt für die Stunde davor: 01:00 gehört noch zum Vortag, 00:00 nicht mehr.
        foreach (var g in stunden.GroupBy(s => DateOnly.FromDateTime(s.Lokal.AddMinutes(-1).DateTime)).OrderBy(g => g.Key))
        {
            if (g.Key < heute || erg.Count >= tage)
            {
                continue;
            }

            var liste = g.ToList();
            if (liste.Count(s => s.Temp is not null) < (g.Key == heute ? 1 : 12))
            {
                continue;
            }

            erg.Add(Tag(g.Key, liste, zone));
        }

        return erg;
    }

    private static WetterTagDto Tag(DateOnly datum, List<Stunde> liste, TimeZoneInfo zone)
    {
        var tags = liste.Where(s => s.Lokal.AddMinutes(-1).Hour is >= 6 and < 21).ToList();
        if (tags.Count == 0)
        {
            tags = liste;
        }

        var (symbol, beschreibung) = Symbol(tags);

        var temps = liste.Where(s => s.Temp is not null).Select(s => s.Temp!.Value).ToList();
        var max = liste.Select(s => s.Tx).Where(x => x is not null).Select(x => x!.Value).Concat(temps).DefaultIfEmpty(double.NaN).Max();
        var min = liste.Select(s => s.Tn).Where(x => x is not null).Select(x => x!.Value).Concat(temps).DefaultIfEmpty(double.NaN).Min();

        double? regen = liste.Any(s => s.Regen is not null) ? Math.Round(liste.Sum(s => s.Regen ?? 0), 1) : null;
        // Wahrscheinlichkeit: amtlicher 12-h-Wert für 6–18 UTC, sonst höchster Stundenwert.
        var risiko = liste.FirstOrDefault(s => s.Zeit.Hour == 18 && s.Rh00 is not null)?.Rh00
                     ?? liste.Select(s => s.Risiko).Max();

        var winde = tags.Where(s => s.Wind is not null).Select(s => s.Wind!.Value).ToList();
        double? wind = winde.Count > 0 ? winde.Average() : null;
        var boeen = liste.Select(s => s.Boe ?? s.Wind).Where(b => b is not null).Select(b => b!.Value).ToList();
        double? boe = boeen.Count > 0 ? boeen.Max() : null;
        var richtung = Mittelrichtung(tags);

        var abschnitte = new List<WetterAbschnittDto>();
        foreach (var a in liste.GroupBy(s => s.Lokal.AddMinutes(-1).Hour / 3).OrderBy(a => a.Key))
        {
            var drei = a.ToList();
            var r = Mittelrichtung(drei);
            var w = drei.Where(s => s.Wind is not null).Select(s => s.Wind!.Value).DefaultIfEmpty(double.NaN).Average();
            var b = drei.Select(s => s.Boe ?? s.Wind).Where(x => x is not null).Select(x => x!.Value).DefaultIfEmpty(double.NaN).Max();
            var t = drei.Where(s => s.Temp is not null).Select(s => s.Temp!.Value).DefaultIfEmpty(double.NaN).Average();
            var beginn = datum.ToDateTime(new TimeOnly(a.Key * 3, 0));
            var lokal = new DateTimeOffset(beginn, zone.GetUtcOffset(beginn));
            abschnitte.Add(new WetterAbschnittDto(lokal, Symbol(drei, kurz: true).Symbol, Ganz(t),
                drei.Any(s => s.Regen is not null) ? Math.Round(drei.Sum(s => s.Regen ?? 0), 1) : null,
                double.IsNaN(w) ? null : Beaufort(w), double.IsNaN(w) ? null : Knoten(w), double.IsNaN(b) ? null : Knoten(b),
                r is { } rr ? Himmelsrichtung(rr) : null, r is { } rg ? (int)Math.Round(rg) % 360 : null));
        }

        return new WetterTagDto(datum, symbol, beschreibung, Ganz(max), Ganz(min), regen, risiko is { } p ? (int)Math.Round(p) : null,
            wind is { } ws ? Beaufort(ws) : null, wind is { } wk ? Knoten(wk) : null, boe is { } bs ? Beaufort(bs) : null,
            boe is { } bk ? Knoten(bk) : null, richtung is { } dir ? Himmelsrichtung(dir) : null,
            richtung is { } grad ? (int)Math.Round(grad) % 360 : null, abschnitte);
    }

    private static int? Ganz(double x) => double.IsNaN(x) ? null : (int)Math.Round(x, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Symbol eines Zeitraums: das markanteste signifikante Wetter, das oft genug vorkommt (über den Tag mindestens zwei Stunden,
    /// Nebel mindestens ein Viertel der Stunden), sonst die mittlere Bewölkung. Für drei Stunden (<paramref name="kurz"/>) genügt eine.
    /// </summary>
    private static (string Symbol, string Beschreibung) Symbol(List<Stunde> stunden, bool kurz = false)
    {
        var mindest = kurz ? 1 : Math.Min(2, stunden.Count);
        var kandidat = stunden.Where(s => s.Ww is not null).Select(s => Wetter(s.Ww!.Value)).Where(w => w.Rang > 0)
            .GroupBy(w => w.Rang)
            .OrderByDescending(g => g.Key)
            .FirstOrDefault(g => g.Count() >= (g.Key == 3 && !kurz ? Math.Max(mindest, (stunden.Count + 3) / 4) : mindest));
        if (kandidat is not null)
        {
            // Bei gleichem Rang das häufigste.
            var w = kandidat.GroupBy(x => x.Symbol).OrderByDescending(x => x.Count()).First().First();
            return (w.Symbol, w.Beschreibung);
        }

        var wolken = stunden.Where(s => s.Wolken is not null).Select(s => s.Wolken!.Value).ToList();
        if (wolken.Count > 0)
        {
            return Bewoelkung(wolken.Average());
        }

        var ww = stunden.Where(s => s.Ww is >= 0 and <= 3).Select(s => s.Ww!.Value).ToList();
        return ww.Count > 0 ? Bewoelkung((int)Math.Round(ww.Average())) : ("", "");
    }

    /// <summary>Vorherrschende Richtung als nach Windstärke gewichtetes Vektormittel; <c>null</c> ohne Werte oder bei Flaute.</summary>
    private static double? Mittelrichtung(IEnumerable<Stunde> stunden)
    {
        double x = 0, y = 0;
        var n = 0;
        foreach (var s in stunden)
        {
            if (s.Richtung is not { } dd)
            {
                continue;
            }

            var g = Math.Max(s.Wind ?? 1, 0.1);
            x += g * Math.Sin(dd * Math.PI / 180);
            y += g * Math.Cos(dd * Math.PI / 180);
            n++;
        }

        if (n == 0 || (Math.Abs(x) < 1e-9 && Math.Abs(y) < 1e-9))
        {
            return null;
        }

        var grad = Math.Atan2(x, y) * 180 / Math.PI;
        return grad < 0 ? grad + 360 : grad;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "DWD-Wettervorhersage (MOSMIX) für Station {Station} nicht abrufbar")]
    private static partial void NichtAbrufbar(ILogger logger, string station, Exception ex);
}
