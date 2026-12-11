namespace Verein.Core.Chat;

public enum KanalArt
{
    /// <summary>Ein Kanal für alle Konten.</summary>
    Verein = 0,

    /// <summary>Mitglieder werden mit der Gruppe abgeglichen.</summary>
    Gruppe = 1,

    /// <summary>Mitglieder werden mit den Anmeldungen abgeglichen.</summary>
    Event = 2,

    /// <summary>Direktnachricht zwischen zwei Konten.</summary>
    Direkt = 3,

    /// <summary>Systemkanal (z. B. „Sicherheit“); Mitglieder pflegt das System nach Rechten.</summary>
    System = 4,
}

public sealed class Kanal
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public KanalArt Art { get; set; }

    public required string Name { get; set; }

    /// <summary>Gruppe bzw. Event, auf das sich der Kanal bezieht.</summary>
    public Guid? BezugId { get; set; }

    public bool Archiviert { get; set; }

    public DateTimeOffset ErstelltAm { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class KanalMitglied
{
    public Guid KanalId { get; set; }

    public Guid KontoId { get; set; }

    /// <summary>ID der zuletzt gelesenen Nachricht (UUIDv7, daher zeitlich sortierbar).</summary>
    public Guid? ZuletztGelesen { get; set; }
}

public sealed class Nachricht
{
    /// <summary>UUIDv7 – sortierbar, Grundlage für Paging und „ungelesen“.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid KanalId { get; set; }

    public Guid KontoId { get; set; }

    public required string Text { get; set; }

    public DateTimeOffset Erstellt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Gelöschte Nachrichten bleiben als Platzhalter stehen.</summary>
    public DateTimeOffset? Geloescht { get; set; }

    /// <summary>[B]: Boot, von dem aus geschrieben wurde (die Nachricht steht zusätzlich privat in dessen Logbuch).</summary>
    public Guid? BootId { get; set; }

    /// <summary>Name des Bootes zum Zeitpunkt der Nachricht (lesbar auch für Mitglieder ohne Zugriff auf das Boot).</summary>
    public string BootName { get; set; } = "";

    /// <summary>[P]: eigene Position (WGS84).</summary>
    public double? Breite { get; set; }

    public double? Laenge { get; set; }

    public const int MaxLaenge = 4000;

    public const int MaxBootName = 100;
}
