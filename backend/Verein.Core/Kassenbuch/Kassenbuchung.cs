namespace Verein.Core.Kassenbuch;

public enum KassenArt
{
    Einnahme,
    Ausgabe,
}

/// <summary>Bewusst kurze Liste – für die Barkasse eines Segelvereins reicht das; Details stehen im Text.</summary>
public enum KassenKategorie
{
    /// <summary>Erster Bestand beim Start des Kassenbuchs (einmalig). Spätere Jahre beginnen mit dem Vortrag.</summary>
    Anfangsbestand,
    Getraenke,
    Gebuehren,
    Material,
    Spenden,

    /// <summary>Einzahlung auf das Bankkonto bzw. Abhebung für die Kasse (Geldtransit).</summary>
    Bank,
    Sonstiges,
}

/// <summary>
/// Eine Buchung im Kassenbuch der Barkasse. Nach dem Speichern unveränderlich (GoBD): Korrekturen nur per Storno, d. h.
/// als Gegenbuchung mit Verweis auf das Original. Die laufende Nummer ist je Jahr (des Buchungsdatums) fortlaufend.
/// </summary>
public sealed class Kassenbuchung
{
    public const int MaxText = 300;
    public const int MaxBelegNr = 50;
    public const decimal MaxBetrag = 1_000_000m;

    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Jahr des Nummernkreises (= Jahr des Buchungsdatums).</summary>
    public int Jahr { get; set; }

    public int Nummer { get; set; }

    public DateOnly Datum { get; set; }

    public KassenArt Art { get; set; }

    /// <summary>Immer positiv; die Richtung steht in <see cref="Art"/>.</summary>
    public decimal Betrag { get; set; }

    public KassenKategorie Kategorie { get; set; }

    /// <summary>Verwendungszweck.</summary>
    public required string Text { get; set; }

    public string BelegNr { get; set; } = "";

    /// <summary>Diese Buchung storniert die angegebene (Gegenbuchung).</summary>
    public Guid? StornoVonId { get; set; }

    /// <summary>Wurde durch diese Buchung storniert (einziges Feld, das nach dem Speichern noch gesetzt wird).</summary>
    public Guid? StorniertDurchId { get; set; }

    public Guid? ErfasstVon { get; set; }

    public DateTimeOffset ErfasstAm { get; set; }

    public uint Version { get; set; }

    /// <summary>Betrag mit Vorzeichen (Ausgabe negativ).</summary>
    public decimal Wirkung => Art == KassenArt.Einnahme ? Betrag : -Betrag;
}

/// <summary>Kassensturz: gezählter Bargeldbestand an einem Tag, verglichen mit dem Buchbestand zu diesem Zeitpunkt.</summary>
public sealed class Kassenzaehlung
{
    public const int MaxBemerkung = 500;

    public Guid Id { get; set; } = Guid.CreateVersion7();

    public DateOnly Datum { get; set; }

    public decimal Gezaehlt { get; set; }

    /// <summary>Buchbestand (Saldo aller Buchungen bis einschließlich <see cref="Datum"/>) beim Erfassen.</summary>
    public decimal Buchbestand { get; set; }

    public string Bemerkung { get; set; } = "";

    public Guid? ErfasstVon { get; set; }

    public DateTimeOffset ErfasstAm { get; set; }

    public decimal Differenz => Gezaehlt - Buchbestand;
}
