namespace Verein.Core.Plattform;

/// <summary>
/// Kommentar zu einem Menüpunkt bzw. Inhalt ([K]-Symbol, wie im OnlineTraining). Sichtbar für alle angemeldeten Konten
/// des Vereins; Antworten hängen immer am ersten Kommentar des Gesprächs.
/// </summary>
public sealed class Kommentar
{
    public const int MaxThema = 160;
    public const int MaxText = 2000;

    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Verfasser; wird das Konto gelöscht, verschwinden auch seine Kommentare.</summary>
    public Guid KontoId { get; set; }

    /// <summary>Kommentierter Inhalt: „bereich:kennung“, z. B. „seite:hafen“.</summary>
    public required string Thema { get; set; }

    /// <summary>Antwort auf diesen Kommentar; <c>null</c> = neues Gespräch.</summary>
    public Guid? ElternId { get; set; }

    public required string Text { get; set; }

    public DateTimeOffset ErstelltAm { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? BearbeitetAm { get; set; }
}
