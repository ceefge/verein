namespace Verein.Core.Tiden;

/// <summary>
/// Ein Hafen/Pegel im Tidenkalender. Kennung = Stations-ID des BSH (z. B. <c>cuxhaven_steubenhoeft</c>); Pegel, die das BSH
/// nicht führt (z. B. Bremen-Weserwehr), haben eine eigene Kennung und rechnen nur aus PEGELONLINE.
/// Die Daten füllt der Hintergrunddienst aus der BSH-Wasserstandsvorhersage und PEGELONLINE.
/// </summary>
public sealed class TidePegel
{
    public required string Id { get; set; }

    public required string Name { get; set; }

    /// <summary>Revier (Gruppierung im Kalender), z. B. „Weser“.</summary>
    public required string Revier { get; set; }

    public int Reihenfolge { get; set; }

    /// <summary>Im Kalender anzeigen.</summary>
    public bool Aktiv { get; set; } = true;

    /// <summary>Pegelnummer bei PEGELONLINE (Messwerte für die eigene Berechnung), falls vorhanden.</summary>
    public string? PegelNummer { get; set; }

    /// <summary>Seekartennull (SKN) über Pegelnull in cm – Höhen im Kalender gelten über SKN.</summary>
    public double? SknUeberPnpCm { get; set; }

    public double? MthwCm { get; set; }

    public double? MtnwCm { get; set; }

    /// <summary>Letzte amtliche Vorhersage des BSH (HW/NW der nächsten Tage) als JSON.</summary>
    public string? BshEreignisse { get; set; }

    /// <summary>Vorhersagetext des BSH (z. B. „… 0,5 m höher als das mittlere Hochwasser“).</summary>
    public string? BshText { get; set; }

    public DateTimeOffset? BshStand { get; set; }

    /// <summary>Tagesverlauf (10-Minuten-Raster, JSON): BSH-Vorausberechnung und -Vorhersage der nächsten Tage, Messwerte der letzten zwei Tage.</summary>
    public string? Kurve { get; set; }

    /// <summary>Lage des Pegels (für Sonnenauf- und -untergang).</summary>
    public double? Breite { get; set; }

    public double? Laenge { get; set; }

    /// <summary>Harmonisches Modell (JSON) für die Tage nach der BSH-Vorhersage.</summary>
    public string? Modell { get; set; }

    /// <summary>Grundlage des Modells: „BSH“ (gesammelte astronomische Vorausberechnung) oder „PEGELONLINE“ (Messwerte).</summary>
    public string? ModellQuelle { get; set; }

    public DateTimeOffset? ModellStand { get; set; }

    /// <summary>Gesammelte HW/NW der BSH-Vorausberechnung (JSON, cm über Pegelnull, rund zwei Monate) – Abgleich für <see cref="Mondmodell"/>.</summary>
    public string? Ereignisarchiv { get; set; }

    /// <summary>Näherung aus dem Mondlauf (<see cref="MondModell"/>, JSON) für Tage ohne BSH-Vorhersage und ohne harmonisches Modell.</summary>
    public string? Mondmodell { get; set; }

    public string? Fehler { get; set; }
}

/// <summary>Astronomische Vorausberechnung des BSH (30-Minuten-Raster), über die Zeit gesammelt als Grundlage des Modells.</summary>
public sealed class TideAstroWert
{
    public required string PegelId { get; set; }

    public DateTimeOffset Zeit { get; set; }

    public short Cm { get; set; }
}
