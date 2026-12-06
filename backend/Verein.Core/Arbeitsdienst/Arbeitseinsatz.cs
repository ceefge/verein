namespace Verein.Core.Arbeitsdienst;

public enum EinsatzStatus
{
    Erfasst,
    Bestaetigt,
    Abgelehnt,
}

/// <summary>Geleistete Arbeitsstunden eines Mitglieds, optional zu einem Termin (z. B. Arbeitsdienst).</summary>
public sealed class Arbeitseinsatz
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid MitgliedId { get; set; }

    public DateOnly Datum { get; set; }

    public decimal Stunden { get; set; }

    public required string Taetigkeit { get; set; }

    public Guid? TerminId { get; set; }

    /// <summary>Zentral von einem Papier-Stundenzettel übernommen (Geschäftsstelle/Vorstand).</summary>
    public Guid? StundenzettelId { get; set; }

    /// <summary>Zeile auf dem Stundenzettel (Reihenfolge wie auf Papier).</summary>
    public int? ZettelZeile { get; set; }

    public EinsatzStatus Status { get; set; }

    public Guid? ErfasstVon { get; set; }

    public Guid? GeprueftVon { get; set; }

    public DateTimeOffset? GeprueftAm { get; set; }

    public string Begruendung { get; set; } = string.Empty;

    public const decimal MaxStundenJeEinsatz = 16;
}

/// <summary>
/// Papier-Stundenzettel (z. B. Liste vom Arbeitsdienst), den Geschäftsstelle, Vorstand oder Admin zentral eingeben. Die
/// Zeilen sind gewöhnliche <see cref="Arbeitseinsatz"/>-Einträge mit Verweis auf den Zettel und gelten als bestätigt.
/// </summary>
public sealed class Stundenzettel
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Datum des Einsatzes laut Zettel (Vorgabe für die Zeilen).</summary>
    public DateOnly Datum { get; set; }

    public required string Bezeichnung { get; set; }

    public Guid? TerminId { get; set; }

    public string Bemerkung { get; set; } = string.Empty;

    public Guid? ErfasstVon { get; set; }

    public DateTimeOffset ErfasstAm { get; set; }

    public DateTimeOffset? GeaendertAm { get; set; }

    public const int MaxZeilen = 200;
}

/// <summary>Jahreskonto Arbeitsdienst (Architektur 5.4): Soll aus Beitragsgruppe minus bestätigte Stunden.</summary>
public sealed record Stundenkonto(decimal Soll, decimal Bestaetigt, decimal Offen, decimal Fehlstunden, decimal Ersatzbetrag)
{
    public static Stundenkonto Berechnen(decimal soll, IEnumerable<Arbeitseinsatz> einsaetze, decimal stundensatz)
    {
        ArgumentNullException.ThrowIfNull(einsaetze);
        var liste = einsaetze.ToList();
        var bestaetigt = liste.Where(e => e.Status == EinsatzStatus.Bestaetigt).Sum(e => e.Stunden);
        var offen = liste.Where(e => e.Status == EinsatzStatus.Erfasst).Sum(e => e.Stunden);
        var fehl = Math.Max(0, soll - bestaetigt);
        return new Stundenkonto(soll, bestaetigt, offen, fehl, Math.Round(fehl * stundensatz, 2, MidpointRounding.AwayFromZero));
    }
}
