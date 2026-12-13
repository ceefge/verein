namespace Verein.Core.Tiden;

/// <summary>
/// Vom Verein gepflegte Angaben zu einer Schleuse; ergänzen bzw. überschreiben die Daten aus OpenStreetMap. Schlüssel ist der
/// Schlüssel der Schleuse in der Karte (Name und gerundete Lage), damit die Angaben eine Erneuerung der OSM-Daten überstehen.
/// </summary>
public sealed class SchleuseInfo
{
    public const int MaxSchluessel = 120;
    public const int MaxKurz = 60;
    public const int MaxZeiten = 500;
    public const int MaxHinweis = 1000;
    public const int MaxQuelle = 300;

    public required string Schluessel { get; set; }

    /// <summary>Name, wie er beim Speichern in der Karte stand (zum Wiederfinden, falls der Schlüssel sich ändert).</summary>
    public string Name { get; set; } = "";

    /// <summary>UKW-Kanal(e), z. B. „12“ oder „13, 2“.</summary>
    public string? Ukw { get; set; }

    public string? Telefon { get; set; }

    /// <summary>Betriebszeiten als Text.</summary>
    public string? Zeiten { get; set; }

    public string? Hinweis { get; set; }

    /// <summary>Woher die Angaben stammen (z. B. Bekanntmachung des WSA).</summary>
    public string? Quelle { get; set; }

    /// <summary>Wann die Angaben zuletzt geprüft wurden.</summary>
    public DateOnly? Geprueft { get; set; }

    public Guid? GeaendertVon { get; set; }

    public DateTimeOffset Geaendert { get; set; }
}
