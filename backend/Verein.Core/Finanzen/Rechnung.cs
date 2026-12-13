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

    /// <summary>Zahlweg: beim Erzeugen aus der Zahlungsweise des Mitglieds, bis zum Versand je Rechnung änderbar.</summary>
    public Zahlweg Zahlweg { get; set; }

    /// <summary>Beim Versand per Lastschrift: das genutzte Mandat.</summary>
    public Guid? MandatId { get; set; }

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
    RechnungArt Art = RechnungArt.Beitrag,
    Zahlweg Zahlweg = Zahlweg.Ueberweisung,
    LastschriftAngaben? Lastschrift = null)
{
    /// <summary>Welche Forderungen in welche Rechnungsart gehören.</summary>
    public static RechnungArt ArtFuer(Herkunft h) => h is Herkunft.Liegeplatz or Herkunft.Winterlager ? RechnungArt.Liegeplatz : RechnungArt.Beitrag;

    public string Titel(int jahr) => Art == RechnungArt.Liegeplatz ? $"Liegeplatzrechnung {jahr}" : $"Beitragsrechnung {jahr}";

    public decimal Summe => Positionen.Sum(p => p.Betrag);

    public decimal Bezahlt => Positionen.Sum(p => p.Bezahlt);

    public decimal Offen => Summe - Bezahlt;
}

public sealed record RechnungPosition(string Zweck, Herkunft Herkunft, decimal Betrag, decimal Bezahlt);

public enum MahnStatus
{
    /// <summary>Vom Mahnlauf vorgeschlagen bzw. von Hand erzeugt; Inhalt live aus den Forderungen.</summary>
    Vorschlag,

    /// <summary>Geprüft und zum Versand freigegeben.</summary>
    Geprueft,

    /// <summary>Versendet: Datum, Frist, Gebühr und Inhalt eingefroren, PDF archiviert.</summary>
    Versendet,
}

/// <summary>
/// Regeln des Mahnwesens, unter Verwaltung → Mahnwesen pflegbar (eine Zeile, Id 1). Fehlt die Zeile, gelten die
/// Vorgaben aus der Konfiguration (App:Mahnwesen). Leerer Text = Standardtext der Stufe.
/// </summary>
public sealed class MahnEinstellung
{
    public const int EinzigeId = 1;

    public int Id { get; set; } = EinzigeId;

    public int KarenzTage { get; set; }

    public int AbstandTage { get; set; }

    public int FristTage { get; set; }

    public decimal Gebuehr1 { get; set; }

    public decimal Gebuehr2 { get; set; }

    public decimal Gebuehr3 { get; set; }

    public string Text1 { get; set; } = "";

    public string Text2 { get; set; } = "";

    public string Text3 { get; set; } = "";

    public Guid? GeaendertVon { get; set; }

    public DateTimeOffset? GeaendertAm { get; set; }
}

/// <summary>
/// Mahnung an ein Mitglied über überfällige Forderungen versendeter Rechnungen. Stufe 1 = Zahlungserinnerung,
/// 2 = 1. Mahnung, 3 = 2. (letzte) Mahnung. Die Gebühr wird beim Versand als eigene Forderung angelegt.
/// </summary>
public sealed class Mahnung
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid MitgliedId { get; set; }

    public int Stufe { get; set; }

    public MahnStatus Status { get; set; }

    public DateTimeOffset Erstellt { get; set; }

    public Guid? ErstelltVon { get; set; }

    public Guid? GeprueftVon { get; set; }

    public DateTimeOffset? GeprueftAm { get; set; }

    public DateOnly? Datum { get; set; }

    public DateOnly? Frist { get; set; }

    public decimal Gebuehr { get; set; }

    /// <summary>Beim Versand angelegte Forderung über die Mahngebühr.</summary>
    public Guid? GebuehrSollId { get; set; }

    public Versandweg? Versandweg { get; set; }

    public DateTimeOffset? VersendetAm { get; set; }

    /// <summary>Offene Summe beim Versand (inkl. Gebühr).</summary>
    public decimal Betrag { get; set; }

    /// <summary>Eingefrorener Inhalt (JSON, <see cref="MahnInhalt"/>) ab Versand.</summary>
    public string? Inhalt { get; set; }

    public byte[]? Pdf { get; set; }

    public List<MahnPosition> Positionen { get; set; } = [];

    public const int MaxStufe = 3;

    public static string Titel(int stufe) => stufe switch
    {
        1 => "Zahlungserinnerung",
        2 => "1. Mahnung",
        _ => "2. Mahnung",
    };
}

public sealed class MahnPosition
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid MahnungId { get; set; }

    public Guid SollbuchungId { get; set; }
}

/// <summary>Was in der Mahnung steht – live (Vorschlag) oder eingefroren (versendet).</summary>
public sealed record MahnInhalt(
    int Stufe,
    DateOnly Datum,
    DateOnly Frist,
    int Mitgliedsnummer,
    string Name,
    string Strasse,
    string PlzOrt,
    string Email,
    IReadOnlyList<MahnZeile> Positionen,
    decimal Gebuehr,
    string? Text = null)
{
    public string Titel => Mahnung.Titel(Stufe);

    public decimal Offen => Positionen.Sum(p => p.Betrag - p.Bezahlt);

    public decimal Summe => Offen + Gebuehr;
}

public sealed record MahnZeile(string? Rechnung, DateOnly? Rechnungsdatum, string Zweck, DateOnly Faellig, decimal Betrag, decimal Bezahlt);
