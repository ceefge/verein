namespace Verein.Api.Tiden;

/// <summary>Einstellungen der Wettervorhersage im Tidenkalender (Abschnitt <c>TidenWetter</c> der Konfiguration).</summary>
public sealed class WetterOptionen
{
    public const string Section = "TidenWetter";

    /// <summary>Wettervorhersage abschalten (dann fragt der Kalender den DWD nicht ab).</summary>
    public bool Aus { get; set; }

    /// <summary>MOSMIX-Station, wenn für einen Hafen keine Lage bekannt ist (Vorgabe: Bremen).</summary>
    public string Standard { get; set; } = "10224";

    /// <summary>Feste Zuordnung Hafen-ID → MOSMIX-Stationskennung; überschreibt die nächstgelegene Station.</summary>
    public Dictionary<string, string> Stationen { get; set; } = [];

    /// <summary>
    /// Zusätzliche MOSMIX-Stationen für die Windpfeile der Karte (Kennung, Name, Lage). Unbekannte Kennungen schaden nicht: die
    /// Karte zeigt dort „nicht verfügbar“.
    /// </summary>
    public List<KartenWindStation> KartenStationen { get; set; } = [];

    /// <summary>Stationen der eingebauten Liste, die die Karte nicht zeigen soll (Kennungen).</summary>
    public List<string> KartenOhne { get; set; } = [];
}

/// <summary>Eine zusätzliche MOSMIX-Station für die Windpfeile (Abschnitt <c>TidenWetter:KartenStationen</c>).</summary>
public sealed class KartenWindStation
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public double Breite { get; set; }

    public double Laenge { get; set; }
}

/// <summary>
/// MOSMIX-Stationen des DWD an der deutschen Nordseeküste und an den Tideflüssen (WMO-Kennungen). Für einen Hafen gilt die
/// nächstgelegene Station, sofern <see cref="WetterOptionen.Stationen"/> nichts anderes festlegt.
/// </summary>
public static class Wetterstationen
{
    public sealed record Station(string Id, string Name, double Breite, double Laenge);

    public static readonly IReadOnlyList<Station> Liste =
    [
        new("10015", "Helgoland", 54.175, 7.892),
        new("10020", "List/Sylt", 55.011, 8.413),
        new("10028", "St. Peter-Ording", 54.328, 8.603),
        new("10113", "Norderney", 53.712, 7.152),
        new("10129", "Bremerhaven", 53.533, 8.576),
        new("10131", "Cuxhaven", 53.871, 8.706),
        new("10147", "Hamburg-Fuhlsbüttel", 53.633, 9.988),
        new("10200", "Emden", 53.388, 7.229),
        new("10224", "Bremen", 53.045, 8.798),
    ];

    /// <summary>
    /// Weitere MOSMIX-Stationen an der Ostseeküste – nur für die Windpfeile der Karte, nicht für die Zuordnung der Häfen (WMO-Kennungen,
    /// Lage auf etwa 0,01° genau).
    /// </summary>
    public static readonly IReadOnlyList<Station> Ostsee =
    [
        new("10035", "Schleswig", 54.528, 9.549),
        new("10044", "Kiel-Leuchtturm", 54.500, 10.273),
        new("10046", "Kiel-Holtenau", 54.378, 10.144),
        new("10170", "Rostock-Warnemünde", 54.180, 12.081),
        new("10091", "Arkona", 54.680, 13.434),
    ];

    /// <summary>Stationen für die Windpfeile der Karte: Nordsee, Ostsee und die konfigurierten, ohne die abgewählten, je Kennung einmal.</summary>
    public static IReadOnlyList<Station> Karte(WetterOptionen o)
    {
        ArgumentNullException.ThrowIfNull(o);
        return Liste.Concat(Ostsee)
            .Concat(o.KartenStationen.Where(s => !string.IsNullOrWhiteSpace(s.Id)).Select(s => new Station(s.Id.Trim(), s.Name, s.Breite, s.Laenge)))
            .Where(s => !o.KartenOhne.Contains(s.Id))
            .GroupBy(s => s.Id).Select(g => g.Last()).ToList();
    }

    /// <summary>Nächstgelegene Station (Entfernung auf der Kugel); <c>null</c> ohne Lage.</summary>
    public static Station? Naechste(double? breite, double? laenge) =>
        breite is { } b && laenge is { } l ? Liste.MinBy(s => Entfernung(b, l, s.Breite, s.Laenge)) : null;

    /// <summary>Station für einen Hafen: feste Zuordnung, sonst nächstgelegene, sonst <see cref="WetterOptionen.Standard"/>.</summary>
    public static string Fuer(string hafenId, double? breite, double? laenge, WetterOptionen o)
    {
        ArgumentNullException.ThrowIfNull(o);
        return o.Stationen.TryGetValue(hafenId, out var fest) && !string.IsNullOrWhiteSpace(fest) ? fest.Trim()
            : Naechste(breite, laenge)?.Id ?? o.Standard;
    }

    public static string? Name(string id) => Liste.Concat(Ostsee).FirstOrDefault(s => s.Id == id)?.Name;

    /// <summary>Großkreisentfernung in km.</summary>
    internal static double Entfernung(double b1, double l1, double b2, double l2)
    {
        static double Rad(double g) => g * Math.PI / 180;
        var db = Rad(b2 - b1);
        var dl = Rad(l2 - l1);
        var a = (Math.Sin(db / 2) * Math.Sin(db / 2)) + (Math.Cos(Rad(b1)) * Math.Cos(Rad(b2)) * Math.Sin(dl / 2) * Math.Sin(dl / 2));
        return 6371 * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }
}
