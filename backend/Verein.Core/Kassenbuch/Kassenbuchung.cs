namespace Verein.Core.Kassenbuch;

public enum KassenArt
{
    Einnahme,
    Ausgabe,
}

/// <summary>
/// Kategorie einer Kassenbuchung, getrennt für Einnahmen und Ausgaben und in der Verwaltung pflegbar (umbenennen, sortieren,
/// deaktivieren; löschen nur, solange keine Buchung sie verwendet). „Anfangsbestand“ ist eine feste Systemkategorie.
/// </summary>
public sealed class KassenKategorie
{
    public const int MaxName = 60;

    /// <summary>Systemkategorie für den ersten Bestand beim Start des Kassenbuchs (einmalig, nicht änderbar).</summary>
    public static readonly Guid AnfangsbestandId = new("0b1d6a5e-0000-4000-8000-000000000001");

    public Guid Id { get; set; } = Guid.CreateVersion7();

    public KassenArt Art { get; set; }

    public required string Name { get; set; }

    public int Reihenfolge { get; set; }

    /// <summary>Inaktive Kategorien werden für neue Buchungen nicht angeboten, bleiben an alten Buchungen sichtbar.</summary>
    public bool Aktiv { get; set; } = true;

    /// <summary>Feste Systemkategorie (Anfangsbestand): weder umbenennen noch deaktivieren oder löschen.</summary>
    public bool System { get; set; }

    private static KassenKategorie K(int nr, KassenArt art, string name, int reihenfolge) =>
        new() { Id = new Guid($"0b1d6a5e-0000-4000-8000-{nr:000000000000}"), Art = art, Name = name, Reihenfolge = reihenfolge };

    /// <summary>Vorgaben beim ersten Start (feste IDs; die Migration legt dieselben an und ordnet alte Buchungen zu).</summary>
    public static IReadOnlyList<KassenKategorie> Standard() =>
    [
        new() { Id = AnfangsbestandId, Art = KassenArt.Einnahme, Name = "Anfangsbestand", Reihenfolge = 0, System = true },
        K(11, KassenArt.Einnahme, "Getränke", 1),
        K(12, KassenArt.Einnahme, "Verkauf Kleidung", 2),
        K(13, KassenArt.Einnahme, "Verkauf Stander/Abzeichen", 3),
        K(14, KassenArt.Einnahme, "Kurse/Ausbildung", 4),
        K(15, KassenArt.Einnahme, "Gebühren", 5),
        K(16, KassenArt.Einnahme, "Spenden", 6),
        K(17, KassenArt.Einnahme, "Bank (Abhebung)", 7),
        K(18, KassenArt.Einnahme, "Sonstiges", 8),
        K(21, KassenArt.Ausgabe, "Material", 1),
        K(22, KassenArt.Ausgabe, "Getränke/Einkauf", 2),
        K(23, KassenArt.Ausgabe, "Gebühren", 3),
        K(24, KassenArt.Ausgabe, "Bank (Einzahlung)", 4),
        K(25, KassenArt.Ausgabe, "Sonstiges", 5),
    ];
}

/// <summary>
/// Festschreibung (GoBD): bis einschließlich <see cref="Bis"/> ist das Kassenbuch abgeschlossen – keine neuen Buchungen,
/// Kassenzählungen oder Beleg-Entfernungen mit Datum bis dahin. Unumkehrbar; jede Festschreibung bleibt als Zeile erhalten,
/// maßgeblich ist die späteste.
/// </summary>
public sealed class KassenFestschreibung
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public DateOnly Bis { get; set; }

    public Guid? ErfasstVon { get; set; }

    public DateTimeOffset ErfasstAm { get; set; }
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

    public Guid KategorieId { get; set; }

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
