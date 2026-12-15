namespace Verein.Core.Plattform;

/// <summary>
/// Anmeldung an der Vereinsverwaltung. Ein Konto kann mit einem <see cref="Mitglieder.Mitglied"/> verknüpft sein,
/// muss aber nicht (Leitlinie „Person ≠ Konto“).
/// </summary>
public sealed class Konto
{
    /// <summary>Technisches Konto „System“ (Absender von Systemhinweisen im Chat); kann sich nicht anmelden.</summary>
    public const string SystemEmail = "system@verein.intern";

    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Normalisiert (getrimmt, Kleinbuchstaben); eindeutig.</summary>
    public required string Email { get; set; }

    /// <summary>Anzeigename (im Chat, bei Anmeldungen).</summary>
    public required string Name { get; set; }

    public required string PasswordHash { get; set; }

    public DateTimeOffset ErstelltAm { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? ZuletztAktiv { get; set; }

    public List<KontoRolle> Rollen { get; set; } = [];

    /// <summary>Gesperrte Konten können sich nicht anmelden; bestehende Sitzungen werden beim Sperren widerrufen.</summary>
    public bool Gesperrt { get; set; }

    /// <summary>Mail-Benachrichtigung bei ungelesenen Chat-Nachrichten (Architektur 4.5).</summary>
    public ChatMail ChatMail { get; set; } = ChatMail.Keine;

    /// <summary>Uhrzeit (Vereinszeit) für die tägliche Zusammenfassung.</summary>
    public TimeOnly ChatMailUhrzeit { get; set; } = new(16, 0);

    /// <summary>Wohin die Chat-Benachrichtigung geht: Mail, Signal oder beides (Signal nur mit bestätigter <see cref="SignalNummer"/>).</summary>
    public Benachrichtigungsweg ChatWeg { get; set; } = Benachrichtigungsweg.Mail;

    /// <summary>Signal-Nummer im Format E.164 (z. B. <c>+491701234567</c>); leer = keine.</summary>
    public string SignalNummer { get; set; } = string.Empty;

    /// <summary>Wann die <see cref="SignalNummer"/> per Code bestätigt wurde; <c>null</c> = unbestätigt, es geht nichts an sie.</summary>
    public DateTimeOffset? SignalBestaetigtAm { get; set; }

    /// <summary>SHA-256 des zuletzt per Signal verschickten Bestätigungscodes (hex); leer = keiner offen.</summary>
    public string SignalCodeHash { get; set; } = string.Empty;

    /// <summary>Bis wann der Bestätigungscode gilt; zugleich Grundlage der Sperre gegen zu häufiges Anfordern.</summary>
    public DateTimeOffset? SignalCodeAblauf { get; set; }

    /// <summary>Fehlversuche mit dem aktuellen Code (nach 5 ist er verbraucht).</summary>
    public int SignalCodeVersuche { get; set; }

    /// <summary>Neue Termine per Mail (mit Kalenderdatei und Links zum Zu- und Absagen).</summary>
    public bool TermineMail { get; set; }

    /// <summary>Bis zu dieser Nachricht (UUIDv7) wurde schon per Mail benachrichtigt.</summary>
    public Guid? ChatMailGemeldetBis { get; set; }

    /// <summary>Tag der letzten täglichen Zusammenfassung.</summary>
    public DateOnly? ChatMailLetzterTag { get; set; }

    /// <summary>Im Chat ausgeblendete Einträge: Kanal-Ids und die Pseudo-Kanäle „kommentare“ und „logbuch“.</summary>
    public List<string> ChatAusgeblendet { get; set; } = [];

    /// <summary>Voreinstellung für <see cref="TidenHafen"/>.</summary>
    public const string StandardTidenHafen = "bremen_weserwehr";

    /// <summary>Startseite: die nächsten Hoch- und Niedrigwasser von <see cref="TidenHafen"/> ganz oben zeigen.</summary>
    public bool TidenStart { get; set; } = true;

    /// <summary>Hafen für die Startseite (Kennung aus dem Tidenkalender).</summary>
    public string TidenHafen { get; set; } = StandardTidenHafen;

    /// <summary>Startseite: dazu die amtlichen Wetterwarnungen des DWD für den Hafen und sein Küstengebiet.</summary>
    public bool TidenWarnungen { get; set; } = true;

    /// <summary>Neue Logbucheinträge zunächst privat (nur für den Verfasser sichtbar).</summary>
    public bool LogbuchPrivat { get; set; } = true;

    /// <summary>Wann die Datenschutzerklärung zuletzt zur Kenntnis genommen wurde (Nachweis der Information nach Art. 13 DSGVO, keine Einwilligung).</summary>
    public DateTimeOffset? DatenschutzGelesenAm { get; set; }

    /// <summary>Wann die Nutzungsbedingungen (Chat und Uploads) zuletzt angenommen wurden – Voraussetzung zum Schreiben im Chat.</summary>
    public DateTimeOffset? NutzungsbedingungenAm { get; set; }

    /// <summary>Eigenes Speicherkontingent für Anhänge und Fotos in MB; <c>null</c> = Standard aus den Einstellungen.</summary>
    public int? SpeicherMaxMb { get; set; }

    /// <summary>
    /// Startkennwort bzw. vom Admin zurückgesetztes Kennwort: Bis der Benutzer ein eigenes festgelegt hat, sind außer
    /// Anmeldung, „ich“, Kennwort ändern und Abmelden alle Schnittstellen gesperrt (HTTP 403).
    /// </summary>
    public bool MussKennwortAendern { get; set; }
}

public enum ChatMail
{
    Keine,
    Sofort,
    Taeglich,
}

/// <summary>Versandweg einer Benachrichtigung; der Zeitpunkt (sofort, täglich) kommt aus <see cref="ChatMail"/>.</summary>
public enum Benachrichtigungsweg
{
    Mail,
    Signal,
    Beide,
}

/// <summary>Rolle mit einer Menge von Rechten (<see cref="Rechte"/>), in der Verwaltung pflegbar.</summary>
public sealed class Rolle
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string Name { get; set; }

    public List<string> Rechte { get; set; } = [];

    /// <summary>Optimistische Sperre (PostgreSQL <c>xmin</c>).</summary>
    public uint Version { get; set; }
}

/// <summary>Zuordnung Konto ↔ Rolle, optional befristet (z. B. Amtszeit).</summary>
public sealed class KontoRolle
{
    public Guid KontoId { get; set; }

    public Guid RolleId { get; set; }

    public Rolle? Rolle { get; set; }

    public DateOnly? GueltigBis { get; set; }
}

/// <summary>Ausgegebenes Token: in der DB liegt nur der SHA-256-Hash des Klartexts (wie OnlineTraining).</summary>
public sealed class AuthToken
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid KontoId { get; set; }

    public AuthTokenArt Art { get; set; }

    public required string TokenHash { get; set; }

    public Guid FamilyId { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// „Kennwort vergessen“: einmal verwendbarer Link per Mail. In der DB liegt nur der SHA-256-Hash des Tokens; ein neuer
/// Antrag macht ältere offene Tokens des Kontos ungültig.
/// </summary>
public sealed class KennwortReset
{
    public static readonly TimeSpan Gueltigkeit = TimeSpan.FromMinutes(60);

    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid KontoId { get; set; }

    public required string TokenHash { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>Benutzt oder durch einen neueren Antrag ersetzt.</summary>
    public DateTimeOffset? VerbrauchtAm { get; set; }
}

public enum AuthTokenArt
{
    Access = 0,
    Refresh = 1,
}

/// <summary>Modul an/aus (Tabelle <c>module_einstellungen</c>).</summary>
public sealed class ModulEinstellung
{
    public required string Key { get; set; }

    public bool Aktiv { get; set; } = true;
}
