namespace Verein.Core.Plattform;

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
