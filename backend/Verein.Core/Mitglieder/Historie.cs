namespace Verein.Core.Mitglieder;

public enum EreignisArt
{
    Eintritt,
    Austritt,
    Aenderung,
    GruppeBeigetreten,
    GruppeVerlassen,
    Notiz,
    Kontakt,
    Beitrag,
    Zahlung,
    Arbeitsstunden,
    Liegeplatz,
    Schluessel,
}

/// <summary>
/// Eintrag in der Mitgliederhistorie (wie im CRM): Eintritt, Austritt, Gruppenwechsel, Zahlungen, bestätigte
/// Arbeitsstunden, Liegeplatzvergaben sowie Notizen und Kontakte des Vorstands. Wird nie geändert, nur ergänzt.
/// </summary>
public sealed class MitgliedEreignis
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid MitgliedId { get; set; }

    /// <summary>Fachliches Datum (z. B. Eintrittsdatum), nicht der Zeitpunkt der Erfassung.</summary>
    public DateOnly Datum { get; set; }

    public EreignisArt Art { get; set; }

    public required string Text { get; set; }

    /// <summary>Konto, das den Eintrag erzeugt hat; <c>null</c> = System (Import, Demodaten).</summary>
    public Guid? ErstelltVon { get; set; }

    public DateTimeOffset Erstellt { get; set; }

    public const int MaxLaenge = 2000;
}

/// <summary>Beitragsgruppe (Architektur 5.1): Jahresbeitrag und Soll an Arbeitsstunden.</summary>
public sealed class Beitragsgruppe
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string Name { get; set; }

    public decimal Jahresbeitrag { get; set; }

    public decimal Sollstunden { get; set; }

    /// <summary>Ersatz je nicht geleisteter Arbeitsstunde.</summary>
    public decimal Stundensatz { get; set; }

    /// <summary>Inaktive Gruppen sind für neue Zuordnungen gesperrt; bestehende Zuordnungen bleiben (und werden weiter berechnet).</summary>
    public bool Aktiv { get; set; } = true;

    public const int MaxName = 100;
}
