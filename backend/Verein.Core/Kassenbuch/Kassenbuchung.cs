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

/// <summary>
/// Beleg (Quittung, Rechnung) als Datei zu einer Kassenbuchung – PDF oder Foto (JPEG, PNG, WebP). Liegt wie alle Anhänge in der
/// Datenbank. Belege dürfen jederzeit nachgereicht werden; entfernen kann sie nur, wer sie hochgeladen hat, und nur innerhalb von
/// <see cref="EntfernbarStunden"/> Stunden (Fehlgriff), danach sind sie unveränderlich (GoBD). Der SHA-256-Hash belegt die Unversehrtheit.
/// </summary>
public sealed class KassenBeleg
{
    public const int MaxBytes = 10_000_000;
    public const int MaxDateiname = 200;
    public const int MaxJeBuchung = 20;
    public const int EntfernbarStunden = 24;

    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid BuchungId { get; set; }

    public string Dateiname { get; set; } = "";

    public required string MimeTyp { get; set; }

    public int Groesse { get; set; }

    /// <summary>SHA-256 der gespeicherten Datei, hexadezimal (klein).</summary>
    public required string Sha256 { get; set; }

    public required byte[] Daten { get; set; }

    public Guid? HochgeladenVon { get; set; }

    public DateTimeOffset HochgeladenAm { get; set; }

    /// <summary>Darf <paramref name="konto"/> den Beleg zum Zeitpunkt <paramref name="jetzt"/> noch entfernen?</summary>
    public static bool Entfernbar(Guid? hochgeladenVon, DateTimeOffset hochgeladenAm, Guid konto, DateTimeOffset jetzt) =>
        hochgeladenVon == konto && jetzt - hochgeladenAm < TimeSpan.FromHours(EntfernbarStunden);
}
