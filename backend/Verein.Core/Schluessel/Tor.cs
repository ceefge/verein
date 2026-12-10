namespace Verein.Core.Schluessel;

/// <summary>Ein Tor oder eine Tür mit Schließanlage (z. B. Haupttor, Steganlage, Clubhaus), für das Mitglieder freigeschaltet werden.</summary>
public sealed class Tor
{
    public const int MaxName = 100;
    public const int MaxBeschreibung = 500;

    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string Name { get; set; }

    /// <summary>Lage, Art der Schließung (Schlüssel, Chip, Code) oder Hinweise zur Ausgabe.</summary>
    public string Beschreibung { get; set; } = "";

    /// <summary>Stillgelegte Tore bleiben mit ihren Freischaltungen erhalten, tauchen aber nicht mehr zur Auswahl auf.</summary>
    public bool Aktiv { get; set; } = true;

    public int Reihenfolge { get; set; }
}

/// <summary>
/// Ein Mitglied darf ein Tor öffnen – von/bis, damit Ausgabe und Rückgabe von Schlüsseln oder Chips nachvollziehbar bleiben.
/// </summary>
public sealed class TorFreischaltung
{
    public const int MaxSchluessel = 50;
    public const int MaxBemerkung = 500;

    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid TorId { get; set; }

    public Guid MitgliedId { get; set; }

    public DateOnly Von { get; set; }

    /// <summary>Letzter Tag (einschließlich), z. B. Rückgabe des Schlüssels; <c>null</c> = unbefristet.</summary>
    public DateOnly? Bis { get; set; }

    /// <summary>Nummer des ausgegebenen Schlüssels oder Chips (leer, wenn nicht nummeriert).</summary>
    public string Schluessel { get; set; } = "";

    public string Bemerkung { get; set; } = "";

    public bool Aktiv(DateOnly tag) => Von <= tag && (Bis is null || Bis >= tag);
}
