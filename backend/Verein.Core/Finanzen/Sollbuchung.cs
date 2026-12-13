namespace Verein.Core.Finanzen;

public enum Herkunft
{
    Beitrag,
    Liegeplatz,
    Winterlager,
    Arbeitsdienst,
    Sonstiges,
    Mahngebuehr,

    /// <summary>Bankgebühr einer Rücklastschrift, die der Verein an das Mitglied weitergibt.</summary>
    Ruecklastschrift,
}

public enum SollStatus
{
    Offen,
    Teilbezahlt,
    Bezahlt,
    Storniert,
}

public enum Zahlungsquelle
{
    Ueberweisung,
    Lastschrift,
    Bar,
}

/// <summary>
/// Forderung an ein Mitglied (vereinfacht gegenüber Architektur 5.2: kein Abrechnungslauf als eigene Entität,
/// keine SEPA-Mandate). Wird nicht gelöscht, nur storniert.
/// </summary>
public sealed class Sollbuchung
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid MitgliedId { get; set; }

    public int Jahr { get; set; }

    public Herkunft Herkunft { get; set; }

    /// <summary>Bezug in der Quelle, z. B. Belegung; verhindert doppelte Abrechnung.</summary>
    public Guid? HerkunftId { get; set; }

    public required string Zweck { get; set; }

    public decimal Betrag { get; set; }

    public DateOnly Faellig { get; set; }

    public bool Storniert { get; set; }

    /// <summary>Rechnung, auf der die Forderung steht (Entwurf oder versendet).</summary>
    public Guid? RechnungId { get; set; }

    public List<Zahlung> Zahlungen { get; set; } = [];

    public uint Version { get; set; }

    public decimal Bezahlt => Zahlungen.Sum(z => z.Betrag);

    public SollStatus Status => Storniert ? SollStatus.Storniert
        : Bezahlt >= Betrag ? SollStatus.Bezahlt
        : Bezahlt > 0 ? SollStatus.Teilbezahlt
        : SollStatus.Offen;
}

public sealed class Zahlung
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid SollbuchungId { get; set; }

    public decimal Betrag { get; set; }

    public DateOnly Datum { get; set; }

    public Zahlungsquelle Quelle { get; set; }

    public string Bemerkung { get; set; } = string.Empty;

    public Guid? ErfasstVon { get; set; }

    /// <summary>
    /// Aus einem Lastschriftlauf gebucht bzw. (negativ) dessen Rücklastschrift. Eine Rücklastschrift storniert die Zahlung nicht, sondern
    /// bucht den Betrag als Gegenzahlung zurück – so bleibt der Verlauf nachvollziehbar und die Forderung ist wieder offen.
    /// </summary>
    public Guid? EinzugPostenId { get; set; }
}

/// <summary>
/// Ein Betrag, den ein Modul für den Beitragslauf beisteuert (Architektur 4.1, <c>IZusatzbetragQuelle</c>):
/// Liegeplatz, Winterlager, Arbeitsdienst-Ersatz.
/// </summary>
public sealed record Zusatzbetrag(Guid MitgliedId, Herkunft Herkunft, Guid HerkunftId, string Zweck, decimal Betrag);
