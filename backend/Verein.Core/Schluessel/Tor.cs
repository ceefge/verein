namespace Verein.Core.Schluessel;

/// <summary>Ein Tor oder eine Tür mit Schließanlage (z. B. Haupttor, Steganlage, Clubhaus).</summary>
public sealed class Tor
{
    public const int MaxName = 100;
    public const int MaxBeschreibung = 500;

    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string Name { get; set; }

    /// <summary>Lage, Art der Schließung oder Hinweise zur Ausgabe.</summary>
    public string Beschreibung { get; set; } = "";

    /// <summary>Stillgelegte Tore bleiben erhalten, tauchen aber nicht mehr zur Auswahl auf.</summary>
    public bool Aktiv { get; set; } = true;

    public int Reihenfolge { get; set; }
}

public enum SchliessmittelArt
{
    /// <summary>Mechanischer Schlüssel – öffnet die Tore seiner Schließung (auch Kombi- oder Generalschlüssel).</summary>
    Schluessel,

    /// <summary>Programmierbarer Chip oder Transponder – die Tore lassen sich jederzeit ändern.</summary>
    Chip,
}

public enum SchliessmittelStatus
{
    /// <summary>Im Umlauf oder im Bestand.</summary>
    Aktiv,

    /// <summary>Als verloren gemeldet (Chip gesperrt, ggf. Zylinder tauschen).</summary>
    Verloren,

    /// <summary>Außer Betrieb genommen.</summary>
    Ausgemustert,
}

/// <summary>
/// Ein Schlüssel oder Chip (Schließmittel) mit Nummer. Er öffnet ein oder mehrere Tore und wird an Mitglieder ausgegeben;
/// wer welches Tor öffnen darf, ergibt sich aus den ausgegebenen Schließmitteln.
/// </summary>
public sealed class Schliessmittel
{
    public const int MaxNummer = 50;
    public const int MaxBezeichnung = 100;
    public const int MaxBemerkung = 500;

    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Eingeprägte bzw. aufgedruckte Nummer, eindeutig (leer, wenn nicht nummeriert).</summary>
    public string Nummer { get; set; } = "";

    public SchliessmittelArt Art { get; set; }

    /// <summary>Optional, z. B. „Generalschlüssel“ oder „Kombi Steg + Halle“.</summary>
    public string Bezeichnung { get; set; } = "";

    public string Bemerkung { get; set; } = "";

    public SchliessmittelStatus Status { get; set; }
}

/// <summary>Ein Schließmittel öffnet ein Tor (bei Chips: dafür programmiert).</summary>
public sealed class SchliessmittelTor
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid SchliessmittelId { get; set; }

    public Guid TorId { get; set; }
}

/// <summary>Ausgabe eines Schließmittels an ein Mitglied – von/bis, damit Ausgabe und Rückgabe nachvollziehbar bleiben.</summary>
public sealed class SchluesselAusgabe
{
    public const int MaxBemerkung = 500;

    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid SchliessmittelId { get; set; }

    public Guid MitgliedId { get; set; }

    public DateOnly Von { get; set; }

    /// <summary>Letzter Tag (einschließlich), z. B. Rückgabe; <c>null</c> = noch beim Mitglied.</summary>
    public DateOnly? Bis { get; set; }

    /// <summary>z. B. Pfand erhalten.</summary>
    public string Bemerkung { get; set; } = "";

    public bool Aktiv(DateOnly tag) => Von <= tag && (Bis is null || Bis >= tag);
}
