using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Verein.Api.Tiden.Karte;

/// <summary>
/// Wind aus Wettermodellen für die Karte, als Raster über den Seegebieten: ICON-D2 und ICON-EU (DWD), ARPEGE (Météo-France),
/// HARMONIE-AROME (KNMI, DMI), ECMWF IFS und GFS (NOAA) – alle über die Vorhersage-API von Open-Meteo in einem Abruf – und eine
/// eigene Mischung daraus (<see cref="Mischen"/>). Abgerufen erst, wenn jemand eine Modellquelle wählt; drei Stunden vorgehalten (Open-Meteo zählt je Punkt und Modell; so bleibt es im freien Rahmen),
/// nach einem Fehlschlag das letzte Ergebnis bis zu sechs Stunden. Die Reichweite jedes Modells (bis wann es vorausrechnet) wird
/// mitgemessen und in der Quellenliste angegeben.
/// </summary>
public sealed partial class WindModelle(IOptions<AppOptions> options, IHttpClientFactory http, TimeProvider uhr, Gewaesser gewaesser, ILogger<WindModelle> log) : IDisposable
{
    public const string HttpName = "karte-windmodell";
    public const string Url = "https://api.open-meteo.com/v1/forecast";
    public const string MarineUrl = "https://marine-api.open-meteo.com/v1/marine";
    public const string Quellenangabe = "Open-Meteo.com (Modelle von DWD, Météo-France, KNMI, DMI, ECMWF, NOAA), CC BY 4.0";
    public const string Stationen = "dwd_mosmix";
    public const string Mischung = "mischung";

    private const int JeAbfrage = 100;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly TimeSpan Frisch = TimeSpan.FromHours(3);
    private static readonly TimeSpan Ersatz = TimeSpan.FromHours(6);
    private static readonly TimeSpan PauseNachFehler = TimeSpan.FromMinutes(10);

    /// <summary>Ein Modell: Kennung bei Open-Meteo, Anzeige, Raster, Lauftakt und Gewicht in der eigenen Mischung.</summary>
    public sealed record Modell(string Id, string Name, string Anbieter, string Raster, string Takt, double Gewicht);

    /// <summary>Die Modelle, feinste zuerst. Gewichte: feine Regionalmodelle zählen mehr als die globalen.</summary>
    public static readonly IReadOnlyList<Modell> Modelle =
    [
        new("icon_d2", "ICON-D2", "Deutscher Wetterdienst", "2,2 km", "alle 3 Stunden", 3),
        new("knmi_harmonie_arome_europe", "HARMONIE-AROME (KNMI)", "Niederländischer Wetterdienst KNMI", "5,5 km", "stündlich", 2.5),
        new("dmi_harmonie_arome_europe", "HARMONIE-AROME (DMI)", "Dänischer Wetterdienst DMI", "2 km", "alle 3 Stunden", 2.5),
        new("icon_eu", "ICON-EU", "Deutscher Wetterdienst", "7 km", "alle 3 Stunden", 2),
        new("meteofrance_arpege_europe", "ARPEGE Europa", "Météo-France", "11 km", "alle 6 Stunden", 2),
        new("ecmwf_ifs025", "ECMWF IFS", "Europäisches Zentrum für mittelfristige Wettervorhersage", "25 km", "alle 6 Stunden", 1.5),
        new("gfs_seamless", "GFS", "NOAA (USA)", "13–25 km", "alle 6 Stunden", 1),
    ];

    /// <summary>Wind eines Modells an einem Punkt: je Stunde (UTC) m/s, Richtung woher, Böen m/s.</summary>
    public sealed record Reihe(double Breite, double Laenge, IReadOnlyList<(DateTimeOffset Zeit, double Ms, double Grad, double? BoeMs)> Werte);

    /// <summary>Eine Quelle für die Auswahl: wie und wie weit sie vorhersagt.</summary>
    public sealed record WindQuelleDto(string Id, string Name, string Anbieter, string Art, string Raster, string Takt, string Prognose,
        DateTimeOffset? VorhersageBis, string? Hinweis);

    private sealed record Stand(DateTimeOffset Zeit, Dictionary<string, List<Reihe>> JeModell, Dictionary<string, DateTimeOffset> Reichweite,
        Dictionary<(double, double), string> Namen);

    /// <summary>Mindestbreite (geschätzt, m) der Flüsse mit eigenen Windpunkten, Abstand der Punkte (km) und Höchstzahl.</summary>
    public const int FlussMinBreite = 50;
    public const double FlussAbstandKm = 10;
    public const int FlussMaxPunkte = 120;

    /// <summary>
    /// Windpunkte auf breiten schiffbaren Flüssen und Kanälen (Weser, Elbe, Ems, Nord-Ostsee-Kanal …): entlang der Linien etwa alle
    /// <see cref="FlussAbstandKm"/>, nicht näher als 5 km zueinander, mit dem Namen des Flusses.
    /// </summary>
    internal static List<(double Breite, double Laenge, string Name)> FlussPunkte(IEnumerable<FlussDto> fluesse)
    {
        var erg = new List<(double Breite, double Laenge, string Name)>();
        static double Km(double b1, double l1, double b2, double l2) =>
            Math.Sqrt(Math.Pow((b2 - b1) * 111.2, 2) + Math.Pow((l2 - l1) * 111.2 * Math.Cos(b1 * Math.PI / 180), 2));
        foreach (var f in fluesse.Where(f => !f.K && f.Meter >= FlussMinBreite && f.P.Length >= 4).OrderByDescending(f => f.Meter))
        {
            var seit = FlussAbstandKm / 2;
            for (var i = 2; i < f.P.Length; i += 2)
            {
                seit += Km(f.P[i - 2], f.P[i - 1], f.P[i], f.P[i + 1]);
                if (seit < FlussAbstandKm)
                {
                    continue;
                }

                var (b, l) = (Math.Round(f.P[i], 3), Math.Round(f.P[i + 1], 3));
                if (erg.Any(p => Km(p.Breite, p.Laenge, b, l) < FlussAbstandKm / 2))
                {
                    continue;
                }

                erg.Add((b, l, f.Name));
                seit = 0;
                if (erg.Count >= FlussMaxPunkte)
                {
                    return erg;
                }
            }
        }

        return erg;
    }

    private readonly SemaphoreSlim sperre = new(1, 1);
    private HashSet<(double, double)>? land;
    private Stand? letzter;
    private DateTimeOffset? fehlschlag;

    public void Dispose() => sperre.Dispose();

    /// <summary>Rasterpunkte über den Seegebieten der Strömung, gröber (0,8° × 0,5°: Wind ändert sich über See großräumig).</summary>
    public List<(double Breite, double Laenge)> Raster()
    {
        var s = options.Value.Karte.Stroemung;
        return Stroemung.Raster(new StroemungOptionen { Gebiete = s.Gebiete, RasterLaenge = 0.8, RasterBreite = 0.5 });
    }

    /// <summary>Alle Quellen mit Angaben zur Vorhersage (Reichweite der Modelle aus dem letzten Abruf, sonst ohne Datum).</summary>
    public IReadOnlyList<WindQuelleDto> Quellen()
    {
        var reichweite = letzter?.Reichweite ?? [];
        var jetzt = uhr.GetUtcNow();
        string Prognose(DateTimeOffset? bis) => bis is { } b
            ? $"Vorhersage bis +{Math.Max(0, (int)Math.Round((b - jetzt).TotalHours))} h"
            : "Vorhersage (Reichweite nach dem ersten Abruf)";
        var liste = new List<WindQuelleDto>
        {
            new(Stationen, "DWD-Stationen (MOSMIX)", "Deutscher Wetterdienst", "stationen", "Wetterstationen an Nord- und Ostsee", "4 Läufe am Tag",
                "Vorhersage bis +240 h – statistisch an den Stationen nachbearbeitet", null,
                "Nur an den Stationen (meist an Land und auf Inseln), dafür an Messungen angepasst."),
        };
        liste.AddRange(Modelle.Select(m => new WindQuelleDto(m.Id, m.Name, m.Anbieter, "modell", $"Raster {m.Raster}", m.Takt,
            Prognose(reichweite.TryGetValue(m.Id, out var b) ? b : null), reichweite.TryGetValue(m.Id, out var b2) ? b2 : null, null)));
        liste.Add(new(Mischung, "Eigene Mischung", "Vereinsverwaltung aus allen Modellen", "eigene", "Raster wie die Modelle",
            "neu berechnet bei jedem Abruf (alle 3 Stunden)", "Vorhersage, solange mindestens zwei Modelle Werte haben",
            reichweite.Count >= 2 ? reichweite.Values.OrderByDescending(x => x).Skip(1).First() : null,
            "Gewichtetes Mittel (feine Modelle zählen mehr), dazu die Streuung zwischen den Modellen als Maß der Unsicherheit."));
        return liste;
    }

    /// <summary>Wind einer Modellquelle (Kennung aus <see cref="Modelle"/> oder <see cref="Mischung"/>) im Format der Windpfeile.</summary>
    public async Task<WindKarte.WindDto?> WindAsync(string quelle, CancellationToken ct)
    {
        if (quelle != Mischung && Modelle.All(m => m.Id != quelle))
        {
            return null;
        }

        var jetzt = uhr.GetUtcNow();
        var start = Zeitschritte.Start(jetzt);
        var (stand, laedt) = await StandAsync(jetzt, ct);
        if (stand is null)
        {
            return new WindKarte.WindDto(start, Zeitschritte.Stunden, null, [], laedt, laedt ? Fortschritt : null);
        }

        var stationen = new List<WindKarte.WindStationDto>();
        if (quelle == Mischung)
        {
            var punkte = stand.JeModell.Values.SelectMany(r => r).Select(r => (r.Breite, r.Laenge)).Distinct().ToList();
            foreach (var (b, l) in punkte)
            {
                var werte = Zeitschritte.Stunden.Select(h => Mischen(Modelle.Select(m =>
                    stand.JeModell.TryGetValue(m.Id, out var rs) && rs.FirstOrDefault(r => r.Breite == b && r.Laenge == l) is { } r
                        ? (m.Gewicht, Wert(r, start.AddHours(h))) : (m.Gewicht, null)).ToList())).ToList();
                stationen.Add(Station(b, l, werte, stand.Namen.GetValueOrDefault((b, l), "")));
            }
        }
        else if (stand.JeModell.TryGetValue(quelle, out var reihen))
        {
            foreach (var r in reihen)
            {
                stationen.Add(Station(r.Breite, r.Laenge, Zeitschritte.Stunden.Select(h => Wert(r, start.AddHours(h)) is { } w ? Dto(w) : null).ToList(),
                    stand.Namen.GetValueOrDefault((r.Breite, r.Laenge), "")));
            }
        }

        return new WindKarte.WindDto(start, Zeitschritte.Stunden, stand.Zeit, stationen.Where(s => s.Werte.Any(w => w is not null)).ToList(),
            laedt, laedt ? Fortschritt : null);
    }

    private static WindKarte.WindStationDto Station(double b, double l, List<WindKarte.WindWertDto?> werte, string name) =>
        new(string.Create(Inv, $"r{b:0.###}_{l:0.###}"), name, b, l, true, werte);

    private static WindKarte.WindWertDto Dto((double Ms, double Grad, double? BoeMs) w) =>
        new(DwdWetter.Knoten(w.Ms), DwdWetter.Beaufort(w.Ms), (int)Math.Round(w.Grad) % 360, w.BoeMs is { } g ? DwdWetter.Knoten(g) : null);

    /// <summary>Wert einer Reihe zur Stunde (nächster, höchstens 90 Minuten entfernt).</summary>
    internal static (double Ms, double Grad, double? BoeMs)? Wert(Reihe r, DateTimeOffset ziel)
    {
        var i = Zeitschritte.NaechsterIndex(r.Werte.Select(w => w.Zeit).ToList(), ziel);
        return i < 0 ? null : (r.Werte[i].Ms, r.Werte[i].Grad, r.Werte[i].BoeMs);
    }

    /// <summary>
    /// Eigene Mischung der Modellwerte eines Punkts und einer Stunde: Geschwindigkeit und Böen als gewichtetes Mittel, Richtung als
    /// gewichtetes Vektormittel (mit der Geschwindigkeit gewichtet), dazu die Streuung der Geschwindigkeit (gewichtete
    /// Standardabweichung in Knoten) und der Richtung (Winkelstreuung in Grad). Mindestens zwei Modelle, sonst kein Wert.
    /// </summary>
    internal static WindKarte.WindWertDto? Mischen(IReadOnlyList<(double Gewicht, (double Ms, double Grad, double? BoeMs)? Wert)> werte)
    {
        var da = werte.Where(w => w.Wert is not null).Select(w => (w.Gewicht, W: w.Wert!.Value)).ToList();
        if (da.Count < 2)
        {
            return null;
        }

        var summe = da.Sum(x => x.Gewicht);
        var ms = da.Sum(x => x.Gewicht * x.W.Ms) / summe;
        double u = 0, v = 0, rGewicht = 0;
        foreach (var (g, w) in da)
        {
            var rad = w.Grad * Math.PI / 180;
            u += g * w.Ms * Math.Sin(rad);
            v += g * w.Ms * Math.Cos(rad);
            rGewicht += g * w.Ms;
        }

        var grad = Json.Grad(Math.Atan2(u, v) * 180 / Math.PI);
        // Länge des mittleren Einheitsvektors (1 = alle gleich, 0 = völlig uneinig) → Winkelstreuung.
        var laenge = rGewicht > 0 ? Math.Min(1, Math.Sqrt((u * u) + (v * v)) / rGewicht) : 1;
        var streuungGrad = (int)Math.Round(Math.Sqrt(2 * (1 - laenge)) * 180 / Math.PI);
        var streuungMs = Math.Sqrt(da.Sum(x => x.Gewicht * (x.W.Ms - ms) * (x.W.Ms - ms)) / summe);
        var boeen = da.Where(x => x.W.BoeMs is not null).ToList();
        double? boe = boeen.Count > 0 ? boeen.Sum(x => x.Gewicht * x.W.BoeMs!.Value) / boeen.Sum(x => x.Gewicht) : null;
        return new WindKarte.WindWertDto(DwdWetter.Knoten(ms), DwdWetter.Beaufort(ms), (int)Math.Round(grad) % 360,
            boe is { } bo ? DwdWetter.Knoten(bo) : null, Math.Round(streuungMs * 3600 / 1852, 1), streuungGrad, da.Count);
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
    /// Startet im Hintergrund einen Abruf aller Modelle, wenn die Daten fehlen oder älter als <see cref="Frisch"/> sind (mit
    /// <paramref name="vorzeitig"/> schon ab drei Vierteln davon, für das Vorladen) und keine Fehlerpause läuft.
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
        await sperre.WaitAsync(ct);
        try
        {
            using var client = http.CreateClient(HttpName);
            land ??= await LandAsync(client, ct);
            var punkte = Raster().Where(p => !land.Contains(p)).ToList();
            // Dazu die Flüsse (liegen „an Land“, sollen aber Wind haben); nicht doppelt neben einem Seepunkt.
            var namen = new Dictionary<(double, double), string>();
            foreach (var (fb, fl, name) in FlussPunkte(gewaesser.Fluesse()))
            {
                if (punkte.Any(p => Math.Abs(p.Breite - fb) < 0.1 && Math.Abs(p.Laenge - fl) < 0.15))
                {
                    continue;
                }

                punkte.Add((fb, fl));
                namen[(fb, fl)] = name;
            }
            var je = Modelle.ToDictionary(m => m.Id, _ => new List<Reihe>());
            Volatile.Write(ref gesamt, punkte.Count + 1);
            var erledigt = 0;
            foreach (var teil in punkte.Chunk(JeAbfrage))
            {
                var json = await OpenMeteoTakt.AbrufenAsync(client, new Uri(AbfrageUrl(teil, 52)), OpenMeteoTakt.Gewicht(teil.Length, 3 * Modelle.Count), ct);
                foreach (var (id, reihen) in Lesen(json, teil))
                {
                    je[id].AddRange(reihen);
                }

                erledigt += teil.Length;
                Volatile.Write(ref fertig, erledigt);
            }

            // Reichweite: ein Punkt, 16 Tage – bis wann jedes Modell Werte hat.
            var weit = Lesen(await OpenMeteoTakt.AbrufenAsync(client, new Uri(AbfrageUrl([punkte.Count > 0 ? punkte[0] : (54.2, 7.8)], 384)),
                OpenMeteoTakt.Gewicht(1, 3 * Modelle.Count) * 4, ct));
            var reichweite = weit.Where(x => x.Reihen.Count > 0 && x.Reihen[0].Werte.Count > 0)
                .ToDictionary(x => x.Id, x => x.Reihen[0].Werte[^1].Zeit);
            if (je.Values.All(r => r.Count == 0))
            {
                throw new InvalidDataException("Windmodelle: keine Werte geliefert.");
            }

            letzter = new Stand(jetzt, je, reichweite, namen);
            fehlschlag = null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidDataException)
        {
            fehlschlag = jetzt;
            LogFehler(log, ex);
        }
        finally
        {
            sperre.Release();
        }
    }

    /// <summary>Daten für eine Anfrage: startet nötigenfalls den Abruf und wartet höchstens <see cref="Warten"/>, wenn es keine gibt.</summary>
    private async Task<(Stand? Stand, bool Laedt)> StandAsync(DateTimeOffset jetzt, CancellationToken ct)
    {
        var t = Aktualisieren();
        if (!t.IsCompleted && !(letzter is { } alt && jetzt - alt.Zeit <= Ersatz))
        {
            await Task.WhenAny(t, Task.Delay(Warten, ct));
        }

        return (letzter is { } d && uhr.GetUtcNow() - d.Zeit <= Ersatz ? d : null, !t.IsCompleted);
    }

    internal static string AbfrageUrl(IReadOnlyList<(double Breite, double Laenge)> punkte, int stunden) =>
        $"{Url}?latitude={string.Join(',', punkte.Select(p => p.Breite.ToString("0.###", Inv)))}"
        + $"&longitude={string.Join(',', punkte.Select(p => p.Laenge.ToString("0.###", Inv)))}"
        + "&hourly=wind_speed_10m,wind_direction_10m,wind_gusts_10m&wind_speed_unit=ms&timezone=GMT"
        + $"&forecast_hours={stunden.ToString(Inv)}&past_hours=1&models={string.Join(',', Modelle.Select(m => m.Id))}";

    /// <summary>
    /// Punkte an Land einmal erkennen (Marine-API mit <c>cell_selection=nearest</c>: an Land keine Strömung); schlägt das fehl,
    /// bleiben alle Punkte (Wind gibt es auch an Land).
    /// </summary>
    private async Task<HashSet<(double, double)>> LandAsync(HttpClient client, CancellationToken ct)
    {
        var erg = new HashSet<(double, double)>();
        try
        {
            foreach (var teil in Raster().Chunk(JeAbfrage))
            {
                var url = $"{MarineUrl}?latitude={string.Join(',', teil.Select(p => p.Breite.ToString("0.###", Inv)))}"
                          + $"&longitude={string.Join(',', teil.Select(p => p.Laenge.ToString("0.###", Inv)))}"
                          + "&hourly=ocean_current_velocity&forecast_days=1&timezone=GMT&cell_selection=nearest";
                // Die Antwort nennt die Lage der Modellzelle, nicht die angefragte: über die Reihenfolge zuordnen.
                var reihen = OpenMeteoStroemungLand(await OpenMeteoTakt.AbrufenAsync(client, new Uri(url), OpenMeteoTakt.Gewicht(teil.Length, 1), ct));
                if (reihen.Count == teil.Length && reihen.Any(r => r.Werte.Count > 0))
                {
                    for (var i = 0; i < teil.Length; i++)
                    {
                        if (reihen[i].Werte.Count == 0)
                        {
                            erg.Add(teil[i]);
                        }
                    }
                }
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidDataException && !ct.IsCancellationRequested)
        {
            LogFehler(log, ex);
        }

        return erg;
    }

    private static List<StromReihe> OpenMeteoStroemungLand(string json)
    {
        // Gleiche Antwortform wie bei der Strömung, nur ohne Richtung: Richtung als 0 ergänzen.
        using var doc = JsonDocument.Parse(json);
        var orte = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement.EnumerateArray().ToList() : [doc.RootElement];
        var erg = new List<StromReihe>();
        foreach (var ort in orte)
        {
            if (Json.Zahl(ort, "latitude") is not { } b || Json.Zahl(ort, "longitude") is not { } l)
            {
                continue;
            }

            var n = ort.TryGetProperty("hourly", out var h) && h.TryGetProperty("ocean_current_velocity", out var v) && v.ValueKind == JsonValueKind.Array
                ? v.EnumerateArray().Count(x => x.ValueKind == JsonValueKind.Number) : 0;
            erg.Add(new StromReihe(b, l, n > 0 ? [(DateTimeOffset.UnixEpoch, 0, 0)] : []));
        }

        return erg;
    }

    /// <summary>
    /// Antwort mit mehreren Modellen auswerten (Felder <c>wind_speed_10m_{modell}</c> usw.). Mit <paramref name="angefragt"/>
    /// (gleiche Reihenfolge wie die Antwort) tragen die Punkte die angefragte Lage, sonst die der Modellzelle (gerundet auf drei
    /// Stellen). Punkte ohne Werte fallen weg.
    /// </summary>
    internal static List<(string Id, List<Reihe> Reihen)> Lesen(string json, IReadOnlyList<(double Breite, double Laenge)>? angefragt = null)
    {
        using var doc = JsonDocument.Parse(json);
        var wurzel = doc.RootElement;
        if (wurzel.ValueKind == JsonValueKind.Object && wurzel.TryGetProperty("error", out var fehler) && fehler.ValueKind == JsonValueKind.True)
        {
            throw new InvalidDataException("Open-Meteo: " + (wurzel.TryGetProperty("reason", out var r) ? r.GetString() : "Fehler"));
        }

        var orte = wurzel.ValueKind == JsonValueKind.Array ? wurzel.EnumerateArray().ToList() : [wurzel];
        var erg = Modelle.Select(m => (m.Id, Reihen: new List<Reihe>())).ToList();
        var nutzeAngefragt = angefragt is not null && angefragt.Count == orte.Count;
        for (var o = 0; o < orte.Count; o++)
        {
            var ort = orte[o];
            if (Json.Zahl(ort, "latitude") is not { } b0 || Json.Zahl(ort, "longitude") is not { } l0
                || !ort.TryGetProperty("hourly", out var h) || !h.TryGetProperty("time", out var zeiten) || zeiten.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            var zeitListe = zeiten.EnumerateArray().Select(z => z.ValueKind == JsonValueKind.String
                && DateTime.TryParse(z.GetString(), Inv, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t)
                    ? new DateTimeOffset(t, TimeSpan.Zero) : (DateTimeOffset?)null).ToList();
            var (b, l) = nutzeAngefragt ? angefragt![o] : (b0, l0);
            foreach (var (id, reihen) in erg)
            {
                if (!h.TryGetProperty($"wind_speed_10m_{id}", out var ff) || !h.TryGetProperty($"wind_direction_10m_{id}", out var dd))
                {
                    continue;
                }

                h.TryGetProperty($"wind_gusts_10m_{id}", out var fx);
                var werte = new List<(DateTimeOffset, double, double, double?)>();
                for (var i = 0; i < zeitListe.Count && i < ff.GetArrayLength() && i < dd.GetArrayLength(); i++)
                {
                    if (zeitListe[i] is not { } t || ff[i].ValueKind != JsonValueKind.Number || dd[i].ValueKind != JsonValueKind.Number)
                    {
                        continue;
                    }

                    double? boe = fx.ValueKind == JsonValueKind.Array && i < fx.GetArrayLength() && fx[i].ValueKind == JsonValueKind.Number ? fx[i].GetDouble() : null;
                    werte.Add((t, ff[i].GetDouble(), Json.Grad(dd[i].GetDouble()), boe));
                }

                if (werte.Count > 0)
                {
                    reihen.Add(new Reihe(Math.Round(b, 3), Math.Round(l, 3), werte));
                }
            }
        }

        return erg;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Windmodelle für die Karte nicht abrufbar.")]
    private static partial void LogFehler(ILogger logger, Exception ex);
}
