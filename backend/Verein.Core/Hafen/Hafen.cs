namespace Verein.Core.Hafen;

public enum Anlage
{
    Hafen,
    Winterlager,
}

public enum Platzart
{
    Ausleger,
    Laengsseits,
    Fingersteg,
    Halle,
    Freiflaeche,
}

public enum BelegungsArt
{
    Saison,
    Gast,
    Vertretung,
}

public enum WarteStatus
{
    Wartend,
    Vergeben,
    Zurueckgezogen,
}

/// <summary>Steg oder Fläche einer Anlage (Weststeg, Halle …).</summary>
public sealed class Bereich
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string Name { get; set; }

    public Anlage Anlage { get; set; }

    public int Sortierung { get; set; }
}

/// <summary>Liege- oder Winterlagerplatz mit den Grenzen für die Platzprüfung.</summary>
public sealed class Platz
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid BereichId { get; set; }

    public Bereich? Bereich { get; set; }

    /// <summary>Fachliche Platznummer (Text, frei wählbar).</summary>
    public required string Nummer { get; set; }

    public int Sortierung { get; set; }

    public Platzart Platzart { get; set; }

    public decimal MaxLaenge { get; set; }

    public decimal MaxBreite { get; set; }

    /// <summary>Wassertiefe bei mittlerem Niedrigwasser; <c>null</c> an Land.</summary>
    public decimal? Wassertiefe { get; set; }

    public bool FaelltTrocken { get; set; }

    public bool Strom { get; set; }

    public bool Wasser { get; set; }

    public bool Gesperrt { get; set; }

    public string Bemerkung { get; set; } = string.Empty;

    public uint Version { get; set; }
}

/// <summary>Bootstyp; mit * markierte sollten nicht trockenfallen (<see cref="Boot.NichtTrockenfallen"/>).</summary>
public enum Bootsart
{
    SegelSchwert,
    SegelKiel,
    Katamaran,
    Trimaran,
    MotorGleiter,
    MotorVerdraenger,
    Hausboot,
    Sonstiges,
}

public sealed class Boot
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string Name { get; set; }

    public string Typ { get; set; } = string.Empty;

    /// <summary>Eigner (im PoC eine Person; Eignergemeinschaften folgen); bei Vereinsbooten <c>null</c>.</summary>
    public Guid? EignerId { get; set; }

    /// <summary>Boot gehört dem Verein: keine Liegeplatzrechnung, betreut von Bootsleuten (<see cref="Bootsmann"/>).</summary>
    public bool Vereinsboot { get; set; }

    /// <summary>
    /// Vereinsfremdes Boot (Charter, Mitfahrt): kein Mitglied als Eigner, keine Liegeplätze. Mitglieder steigen als Verwalter (Crew)
    /// ein und wieder aus; das Boot bleibt zum Wiederverwenden im Bestand.
    /// </summary>
    public bool Fremdboot { get; set; }

    /// <summary>Wer ein- und aussteigt: jedes Mitglied selbst, nur die Verwalter (sie tragen Mitfahrer ein) oder gar nicht (keine Bordliste).</summary>
    public BordModus Bord { get; set; }

    /// <summary>Boot kann reserviert werden: Vereinsboot von Bootsleuten und Eingewiesenen, sonst von Eigner und Mit-Verwaltern.</summary>
    public bool Reservierbar { get; set; }

    /// <summary>Nur Fremdboot: Eigner bzw. Vercharterer als Freitext.</summary>
    public string FremdEigner { get; set; } = string.Empty;

    public decimal Laenge { get; set; }

    public decimal Breite { get; set; }

    public decimal Tiefgang { get; set; }

    public Bootsart Art { get; set; } = Bootsart.SegelKiel;

    /// <summary>Sollte nicht trockenfallen (Segelboot mit Kiel, Motorboot Verdränger) – abgeleitet aus <see cref="Art"/>.</summary>
    public bool Kiel => NichtTrockenfallen(Art);

    public static bool NichtTrockenfallen(Bootsart art) => art is Bootsart.SegelKiel or Bootsart.MotorVerdraenger;

    public int? GewichtKg { get; set; }

    public string Kennzeichen { get; set; } = string.Empty;

    /// <summary>Wo das Boot liegt, wenn nicht (nur) auf einem Vereinsplatz, z. B. „Marina Vegesack“ oder „Trailer zu Hause“.</summary>
    public string Liegeort { get; set; } = string.Empty;

    /// <summary>Boot hat einen AIS-Transponder.</summary>
    public bool Ais { get; set; }

    /// <summary>„Position im Verein“ (Handy-GPS an Bord und AIS): Aus = keine Aufzeichnung, Privat = Eigner/Verwalter/an Bord, Öffentlich = alle Mitglieder.</summary>
    public AisTracking AisTracking { get; set; }

    /// <summary>Europäische Schiffsnummer (8 Ziffern, Binnenschifffahrt).</summary>
    public string Eni { get; set; } = string.Empty;

    /// <summary>Maritime Mobile Service Identity (9 Ziffern) aus der Frequenzzuteilung.</summary>
    public string Mmsi { get; set; } = string.Empty;

    public string Rufzeichen { get; set; } = string.Empty;

    /// <summary>ATIS-Kennung für UKW-Funk auf Binnenwasserstraßen (10 Ziffern).</summary>
    public string Atis { get; set; } = string.Empty;

    public string Segelnummer { get; set; } = string.Empty;

    public int? Baujahr { get; set; }

    public string Werft { get; set; } = string.Empty;

    /// <summary>Masthöhe bzw. Durchfahrtshöhe über Wasserlinie in Metern.</summary>
    public decimal? Masthoehe { get; set; }

    /// <summary>Boot hat eine Flüssiggasanlage (dann gilt die Gasprüfung).</summary>
    public bool Gasanlage { get; set; }

    /// <summary>Gasprüfung (G 608) gültig bis.</summary>
    public DateOnly? GaspruefungBis { get; set; }

    /// <summary>„Beschreibung des Boots“ als bereinigtes HTML; Bilder darin sind <see cref="BootDatei"/> (Art Bild).</summary>
    public string Beschreibung { get; set; } = string.Empty;

    /// <summary>Beschreibung sehen alle Mitglieder, nicht nur wer das Boot sieht.</summary>
    public bool BeschreibungOeffentlich { get; set; }

    /// <summary>Yardstickzahl für Regatten (z. B. aus der DSV-Liste).</summary>
    public int? Yardstick { get; set; }

    /// <summary>Herkunft der Yardstickzahl, z. B. „DSV 2026“ oder „Vermessung 2025“.</summary>
    public string YardstickQuelle { get; set; } = string.Empty;

    /// <summary>Polardiagramm in der Textform von <see cref="Polardiagramm.Text"/>; leer = keins.</summary>
    public string Polare { get; set; } = string.Empty;

    public const int MaxYardstickQuelle = 50;

    public uint Version { get; set; }
}

/// <summary>Ein- und Aussteigen bei einem Boot.</summary>
public enum BordModus
{
    /// <summary>Frei für alle: jedes Mitglied steigt selbst ein und aus.</summary>
    Alle,

    /// <summary>Nur Eigner und Verwalter tragen ein, wer an Bord ist.</summary>
    NurVerwalter,

    /// <summary>Nicht anbieten: keine Bordliste für dieses Boot.</summary>
    Aus,
}

/// <summary>Position eines Bootes (Handy-GPS, AIS): nicht aufzeichnen; sehen nur Eigner, Bootsleute und wer an Bord ist; sehen alle Mitglieder.</summary>
public enum AisTracking
{
    Aus,
    Privat,
    Oeffentlich,
}

public sealed class Belegung
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid PlatzId { get; set; }

    public Guid BootId { get; set; }

    public DateOnly Von { get; set; }

    /// <summary>Letzter Tag (einschließlich); <c>null</c> = unbefristet.</summary>
    public DateOnly? Bis { get; set; }

    public BelegungsArt Art { get; set; }

    public string Bemerkung { get; set; } = string.Empty;

    /// <summary>Begründung, wenn Warnungen der Platzprüfung bewusst übergangen wurden.</summary>
    public string Uebergangen { get; set; } = string.Empty;

    public Guid? ErstelltVon { get; set; }

    public bool Ueberschneidet(DateOnly von, DateOnly? bis) =>
        Von <= (bis ?? DateOnly.MaxValue) && von <= (Bis ?? DateOnly.MaxValue);
}

/// <summary>
/// Gebührenordnung nach Bootslänge: je Anlage Stufen „bis Länge“ (aufsteigend, letzte Stufe ohne Grenze);
/// Gebühr = Pauschale + Länge × Satz je Meter. Für reine Klassenpreise Satz 0, für reinen Meterpreis Pauschale 0.
/// </summary>
public sealed class Tarifstufe
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Anlage Anlage { get; set; }

    /// <summary>Obergrenze der Bootslänge in Metern (einschließlich); <c>null</c> = darüber.</summary>
    public decimal? BisLaenge { get; set; }

    public decimal Pauschale { get; set; }

    public decimal JeMeter { get; set; }

    public decimal Betrag(decimal laenge) => Math.Round(Pauschale + (laenge * JeMeter), 2, MidpointRounding.AwayFromZero);

    /// <summary>Passende Stufe für eine Bootslänge (Stufen einer Anlage).</summary>
    public static Tarifstufe? Fuer(IEnumerable<Tarifstufe> stufen, decimal laenge) =>
        stufen.OrderBy(s => s.BisLaenge ?? decimal.MaxValue).FirstOrDefault(s => s.BisLaenge is null || laenge <= s.BisLaenge);
}

public sealed class Wartelisteneintrag
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid MitgliedId { get; set; }

    public Anlage Anlage { get; set; }

    public DateOnly Eingang { get; set; }

    public decimal? WunschLaenge { get; set; }

    public decimal? WunschBreite { get; set; }

    public decimal? WunschTiefgang { get; set; }

    public string Bemerkung { get; set; } = string.Empty;

    public WarteStatus Status { get; set; }
}
