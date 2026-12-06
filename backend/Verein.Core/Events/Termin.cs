namespace Verein.Core.Events;

public enum Sichtbarkeit
{
    /// <summary>Alle angemeldeten Konten.</summary>
    Mitglieder = 0,

    /// <summary>Nur Mitglieder der zugeordneten Gruppe (und wer Events bearbeiten darf).</summary>
    Gruppe = 1,
}

public sealed class Termin
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string Titel { get; set; }

    public string Beschreibung { get; set; } = string.Empty;

    public string Ort { get; set; } = string.Empty;

    public DateTimeOffset Beginn { get; set; }

    public DateTimeOffset Ende { get; set; }

    public bool Ganztags { get; set; }

    /// <summary>Freie Kategorie für die Farbe im Kalender (Regatta, Arbeitsdienst, Jugend, Geselliges …).</summary>
    public string Kategorie { get; set; } = string.Empty;

    public Sichtbarkeit Sichtbarkeit { get; set; }

    public Guid? GruppeId { get; set; }

    /// <summary>Teilnehmer können sich anmelden (sonst reiner Kalendereintrag).</summary>
    public bool AnmeldungMoeglich { get; set; }

    /// <summary><c>null</c> = unbegrenzt.</summary>
    public int? Teilnehmerlimit { get; set; }

    public DateTimeOffset? Anmeldeschluss { get; set; }

    /// <summary>Termine einer Serie teilen sich die <see cref="SerieId"/>; einzeln änderbar.</summary>
    public Guid? SerieId { get; set; }

    public bool Abgesagt { get; set; }

    public Guid ErstelltVon { get; set; }

    public uint Version { get; set; }
}

/// <summary>
/// Termin-Mail an ein Konto mit persönlichem Link zum Zu- und Absagen ohne Anmeldung (nur der SHA-256-Hash des
/// Tokens liegt in der DB). Gilt bis zum Ende des Termins.
/// </summary>
public sealed class TerminEinladung
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid TerminId { get; set; }

    public Guid KontoId { get; set; }

    public required string TokenHash { get; set; }

    public DateTimeOffset Gesendet { get; set; }

    /// <summary><c>true</c> = zugesagt, <c>false</c> = abgesagt, <c>null</c> = noch keine Antwort per Link.</summary>
    public bool? Antwort { get; set; }

    public DateTimeOffset? BeantwortetAm { get; set; }
}

public enum AnmeldeStatus
{
    Angemeldet = 0,
    Warteliste = 1,
}

public sealed class Anmeldung
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid TerminId { get; set; }

    public Guid KontoId { get; set; }

    public AnmeldeStatus Status { get; set; }

    public string Kommentar { get; set; } = string.Empty;

    public DateTimeOffset Zeitpunkt { get; set; } = DateTimeOffset.UtcNow;
}
