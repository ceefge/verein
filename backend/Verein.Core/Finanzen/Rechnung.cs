namespace Verein.Core.Finanzen;

public enum RechnungStatus
{
    /// <summary>Erzeugt, wird noch geprüft; Inhalt wird live aus den Forderungen gerendert.</summary>
    Entwurf,

    /// <summary>Geprüft und zum Versand freigegeben.</summary>
    Geprueft,

    /// <summary>Nummer vergeben, Inhalt eingefroren, PDF archiviert.</summary>
    Versendet,
}

/// <summary>Getrennte Rechnungsläufe: Vereinsbeitrag (inkl. Arbeitsdienst-Ersatz) und Liegeplatz/Winterlager.</summary>
public enum RechnungArt
{
    Beitrag,
    Liegeplatz,
}

public enum Versandweg
{
    Mail,
    Post,
}

/// <summary>
/// Rechnung an ein Mitglied über offene Forderungen (<see cref="Sollbuchung.RechnungId"/>). Die Nummer wird erst beim
/// Versand vergeben (lückenlos je Jahr); ab dann sind Empfänger und Positionen eingefroren (<see cref="Inhalt"/>).
/// </summary>
public sealed class Rechnung
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public string? Nummer { get; set; }

    public int Jahr { get; set; }

    public RechnungArt Art { get; set; }

    public Guid MitgliedId { get; set; }

    public RechnungStatus Status { get; set; }

    public DateTimeOffset Erstellt { get; set; }

    public Guid? ErstelltVon { get; set; }

    public Guid? GeprueftVon { get; set; }

    public DateTimeOffset? GeprueftAm { get; set; }

    public DateOnly? Datum { get; set; }

    public DateOnly? Faellig { get; set; }

    public Versandweg? Versandweg { get; set; }

    public DateTimeOffset? VersendetAm { get; set; }

    /// <summary>Offener Betrag zum Zeitpunkt des Versands.</summary>
    public decimal Betrag { get; set; }

    /// <summary>Eingefrorener Inhalt (JSON, <see cref="RechnungInhalt"/>) ab Versand.</summary>
    public string? Inhalt { get; set; }

    /// <summary>Archiviertes PDF wie versendet.</summary>
    public byte[]? Pdf { get; set; }

    public uint Version { get; set; }
}

/// <summary>Nummernkreis je Jahr für lückenlose Rechnungsnummern.</summary>
public sealed class Nummernkreis
{
    public int Jahr { get; set; }

    public int Letzte { get; set; }
}

/// <summary>Was auf der Rechnung steht – live (Entwurf) oder eingefroren (versendet).</summary>
public sealed record RechnungInhalt(
    string? Nummer,
    DateOnly Datum,
    DateOnly Faellig,
    int Mitgliedsnummer,
    string Name,
    string Strasse,
    string PlzOrt,
    string Email,
    IReadOnlyList<RechnungPosition> Positionen,
    RechnungArt Art = RechnungArt.Beitrag)
{
    /// <summary>Welche Forderungen in welche Rechnungsart gehören.</summary>
    public static RechnungArt ArtFuer(Herkunft h) => h is Herkunft.Liegeplatz or Herkunft.Winterlager ? RechnungArt.Liegeplatz : RechnungArt.Beitrag;

    public string Titel(int jahr) => Art == RechnungArt.Liegeplatz ? $"Liegeplatzrechnung {jahr}" : $"Beitragsrechnung {jahr}";

    public decimal Summe => Positionen.Sum(p => p.Betrag);

    public decimal Bezahlt => Positionen.Sum(p => p.Bezahlt);

    public decimal Offen => Summe - Bezahlt;
}

public sealed record RechnungPosition(string Zweck, Herkunft Herkunft, decimal Betrag, decimal Bezahlt);
