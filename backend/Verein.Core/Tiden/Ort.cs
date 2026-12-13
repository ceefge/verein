namespace Verein.Core.Tiden;

public enum OrtKategorie
{
    Hafen,
    Marina,
    Ankerplatz,
    StrandBucht,
    Gaststaette,
}

/// <summary>
/// Markierter Ort auf der Karte (an Land oder auf See), per Rechtsklick bzw. langem Halten angelegt. Privat sieht ihn nur, wer
/// ihn angelegt hat; öffentlich alle Angemeldeten im Verein. Bewertungen, Texte und Fotos stehen in <see cref="OrtEintrag"/>.
/// </summary>
public sealed class Ort
{
    public const int MaxName = 100;

    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Wer den Ort angelegt hat (darf ihn ändern und löschen).</summary>
    public Guid KontoId { get; set; }

    public required string Name { get; set; }

    public OrtKategorie Kategorie { get; set; }

    /// <summary>WGS84 in Grad.</summary>
    public double Breite { get; set; }

    public double Laenge { get; set; }

    public bool Oeffentlich { get; set; }

    public DateTimeOffset Erstellt { get; set; }

    public DateTimeOffset? Geaendert { get; set; }
}

/// <summary>
/// Eintrag zu einem Ort wie eine Chat-Nachricht: Langtext, optional Sterne (0–5) und Fotos, optional mit Boot – dann steht er
/// zusätzlich im Logbuch des Bootes. Für den Schnitt zählt je Konto die neueste Bewertung.
/// </summary>
public sealed class OrtEintrag
{
    public const int MaxText = 4000;

    public const int MaxSterne = 5;

    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid OrtId { get; set; }

    public Guid KontoId { get; set; }

    public string Text { get; set; } = string.Empty;

    /// <summary>0 bis 5; <c>null</c> = ohne Bewertung.</summary>
    public int? Sterne { get; set; }

    public Guid? BootId { get; set; }

    /// <summary>Name des Bootes beim Schreiben (bleibt lesbar, auch wenn das Boot später fehlt).</summary>
    public string BootName { get; set; } = string.Empty;

    public DateTimeOffset Zeit { get; set; }

    public DateTimeOffset? Bearbeitet { get; set; }
}

/// <summary>Foto zu einem Eintrag (im Browser verkleinert, auf dem Server neu kodiert), getrennt gespeichert.</summary>
public sealed class OrtFoto
{
    public const int MaxBytes = 6_000_000;

    public const int MaxAnzahl = 6;

    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid EintragId { get; set; }

    public int Nr { get; set; }

    public required byte[] Daten { get; set; }

    public required string MimeTyp { get; set; }

    public string Dateiname { get; set; } = string.Empty;
}
