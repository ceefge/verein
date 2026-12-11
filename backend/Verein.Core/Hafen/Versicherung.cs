namespace Verein.Core.Hafen;

/// <summary>Prüfstand eines Haftpflicht-Nachweises.</summary>
public enum VersicherungStatus
{
    /// <summary>Hochgeladen, noch nicht geprüft.</summary>
    Offen,

    /// <summary>Geprüft; gilt bis <see cref="BootVersicherung.GueltigBis"/>.</summary>
    Verifiziert,

    /// <summary>Nicht ausreichend (z. B. unleserlich, falsches Boot); der Eigner soll neu hochladen.</summary>
    Abgelehnt,
}

/// <summary>
/// Nachweis der Haftpflichtversicherung eines Bootes: Foto oder Scan der Police, vom Eigner hochgeladen, von Admin, Vorstand,
/// Hafenwart oder Geschäftsstelle geprüft (<c>versicherung.pruefen</c>). Jeder neue Nachweis ist eine neue Zeile; der jüngste gilt.
/// </summary>
public sealed class BootVersicherung
{
    public const int MaxBytes = 6_000_000;

    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid BootId { get; set; }

    public string Versicherer { get; set; } = string.Empty;

    public string Policennummer { get; set; } = string.Empty;

    /// <summary>Gültig bis (einschließlich); beim Hochladen vom Eigner vorgeschlagen, beim Prüfen festgelegt.</summary>
    public DateOnly? GueltigBis { get; set; }

    public byte[]? Datei { get; set; }

    public string MimeTyp { get; set; } = string.Empty;

    public string Dateiname { get; set; } = string.Empty;

    public Guid? HochgeladenVon { get; set; }

    public DateTimeOffset HochgeladenAm { get; set; }

    public VersicherungStatus Status { get; set; }

    public Guid? GeprueftVon { get; set; }

    public DateTimeOffset? GeprueftAm { get; set; }

    /// <summary>Hinweis der Prüfung, z. B. Grund der Ablehnung.</summary>
    public string Bemerkung { get; set; } = string.Empty;

    /// <summary>Erlaubte Dateiarten an den ersten Bytes erkennen: Bild (JPEG, PNG, WebP) oder PDF.</summary>
    public static string? Format(ReadOnlySpan<byte> b) =>
        b.Length > 4 && b[..5].SequenceEqual("%PDF-"u8) ? "application/pdf" : Plattform.Bild.Format(b);
}
