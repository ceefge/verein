namespace Verein.Core.Plattform;

/// <summary>Weg einer Nachricht im Postausgang. Bei <see cref="Signal"/> ist <see cref="MailAusgang.An"/> die Nummer (E.164) und der Betreff nur zur Anzeige.</summary>
public enum AusgangKanal
{
    Mail,
    Signal,
}

public enum MailStatus
{
    Wartend,
    Gesendet,
    Fehler,
}

/// <summary>
/// Postausgang (Architektur 4.4): Jede Mail wird zuerst hier gespeichert – in derselben Transaktion wie der Auslöser –
/// und von einem Hintergrunddienst mit Rate-Limit verschickt.
/// </summary>
public sealed class MailAusgang
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public AusgangKanal Kanal { get; set; } = AusgangKanal.Mail;

    public required string An { get; set; }

    public string AnName { get; set; } = string.Empty;

    public required string Betreff { get; set; }

    public required string Text { get; set; }

    /// <summary>Anlass zum Filtern, z. B. <c>chat</c>, <c>rechnung</c>.</summary>
    public string Anlass { get; set; } = string.Empty;

    /// <summary>Bezug, z. B. die Rechnung.</summary>
    public Guid? BezugId { get; set; }

    public MailStatus Status { get; set; }

    public int Versuche { get; set; }

    public string Fehler { get; set; } = string.Empty;

    public DateTimeOffset Erstellt { get; set; }

    public DateTimeOffset NaechsterVersuch { get; set; }

    public DateTimeOffset? Gesendet { get; set; }

    public List<MailAnhang> Anhaenge { get; set; } = [];

    public const int MaxVersuche = 5;
}

public sealed class MailAnhang
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid MailId { get; set; }

    public required string Dateiname { get; set; }

    public string MimeTyp { get; set; } = "application/pdf";

    public required byte[] Inhalt { get; set; }
}

/// <summary>
/// SMTP-Einstellungen aus der Verwaltung (eine Zeile). Gibt es sie, gilt sie vollständig vor den Werten aus Umgebung bzw.
/// appsettings (<c>App:Mail</c>); ohne Zeile gelten diese. Das Kennwort liegt nur verschlüsselt (ASP.NET Data Protection) vor.
/// </summary>
public sealed class MailEinstellung
{
    public const int EinzigeId = 1;

    public int Id { get; set; } = EinzigeId;

    /// <summary>SMTP-Server; leer = kein Versand (die Mails bleiben im Postausgang bzw. landen in der Ablage).</summary>
    public string Host { get; set; } = string.Empty;

    public int Port { get; set; } = 587;

    public bool StartTls { get; set; } = true;

    public string Benutzer { get; set; } = string.Empty;

    /// <summary>Kennwort, mit Data Protection verschlüsselt; leer = keins.</summary>
    public string KennwortGeschuetzt { get; set; } = string.Empty;

    public string Von { get; set; } = string.Empty;

    public string VonName { get; set; } = string.Empty;

    public int JeMinute { get; set; } = 60;

    public Guid? GeaendertVon { get; set; }

    public DateTimeOffset? GeaendertAm { get; set; }
}

/// <summary>
/// Signal-Anbindung aus der Verwaltung (genau eine Zeile, <see cref="EinzigeId"/>). Gibt es sie, gilt sie vollständig vor der
/// Konfiguration (<c>App:Signal</c>); leere Adresse oder Absendernummer = Signal aus.
/// </summary>
public sealed class SignalEinstellung
{
    public const int EinzigeId = 1;

    public int Id { get; set; } = EinzigeId;

    /// <summary>Adresse der signal-cli-rest-api, z. B. <c>http://signal:8080</c>.</summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>Bei Signal registrierte Nummer des Vereins (E.164).</summary>
    public string Absender { get; set; } = string.Empty;

    public int JeMinute { get; set; } = 20;

    public Guid? GeaendertVon { get; set; }

    public DateTimeOffset? GeaendertAm { get; set; }
}
