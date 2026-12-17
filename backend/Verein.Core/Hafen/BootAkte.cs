namespace Verein.Core.Hafen;

public enum BootsmannRolle
{
    Bootsmann,
    Stellvertreter,

    /// <summary>Bootsverwalter eines privaten Bootes: vom Eigner eingetragen, hat für das Boot dieselben Rechte wie der Eigner.</summary>
    Verwalter,

    /// <summary>Miteigentümer eines privaten Bootes: Rechte wie ein Bootsverwalter, darf zusätzlich weitere Verwalter und Miteigentümer eintragen.</summary>
    Miteigentuemer,

    /// <summary>Vereinsboot: ins Boot eingewiesen (Mitverwalter); <c>Von</c> = Tag der Einweisung, <c>EinweiserId</c> = wer eingewiesen hat.</summary>
    Eingewiesen,
}

/// <summary>
/// Mitglied, das ein Boot betreut (von/bis, damit Wechsel nachvollziehbar bleiben): Bootsmann/Stellvertretung bei Vereinsbooten,
/// Bootsverwalter bei privaten Booten. Darf das Boot bearbeiten.
/// </summary>
public sealed class Bootsmann
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid BootId { get; set; }

    public Guid MitgliedId { get; set; }

    public BootsmannRolle Rolle { get; set; }

    public DateOnly Von { get; set; }

    /// <summary>Letzter Tag (einschließlich); <c>null</c> = aktuell.</summary>
    public DateOnly? Bis { get; set; }

    /// <summary>Nur Rolle Eingewiesen: Mitglied, das eingewiesen hat.</summary>
    public Guid? EinweiserId { get; set; }

    public bool Aktiv(DateOnly tag) => Von <= tag && (Bis is null || Bis >= tag);
}

public enum BootEreignisArt
{
    /// <summary>Stammdaten angelegt oder geändert (automatisch).</summary>
    Aenderung,

    /// <summary>Liegeplatz/Winterlager vergeben oder beendet (automatisch).</summary>
    Liegeplatz,

    /// <summary>Bootsleute zugeordnet oder beendet (automatisch).</summary>
    Bootsleute,

    /// <summary>Schaden gemeldet oder Status geändert (automatisch, mit Bezug auf die Meldung).</summary>
    Schaden,

    /// <summary>Freier Eintrag (Kommentar) eines Benutzers.</summary>
    Notiz,

    /// <summary>Haftpflicht-Nachweis hochgeladen, geprüft oder Erinnerung verschickt (automatisch).</summary>
    Versicherung,

    /// <summary>Logbucheintrag eines Benutzers, optional mit Anhang; privat (nur der Verfasser) oder öffentlich (wie [K], auch im Chat).</summary>
    Logbuch,

    /// <summary>Ein- oder Aussteigen (an Bord / von Bord), mit Zeitpunkt und optional Position.</summary>
    Bord,

    /// <summary>Reservierung angelegt oder storniert (Vereinsboote, automatisch).</summary>
    Reservierung,
}

/// <summary>
/// Wer an Bord ist: Mitglied (selbst eingestiegen oder vom Verwalter eingetragen) oder Gast mit freiem Namen.
/// <c>Aus</c> = <c>null</c> heißt: noch an Bord.
/// </summary>
public sealed class Mitfahrt
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid BootId { get; set; }

    public Guid? MitgliedId { get; set; }

    /// <summary>Name eines Gastes (kein Vereinsmitglied); leer bei Mitgliedern.</summary>
    public string Gast { get; set; } = string.Empty;

    public DateTimeOffset Ein { get; set; }

    public DateTimeOffset? Aus { get; set; }

    public double? EinBreite { get; set; }

    public double? EinLaenge { get; set; }

    public double? AusBreite { get; set; }

    public double? AusLaenge { get; set; }

    /// <summary>Konto, das den Eintrag angelegt hat (selbst oder Verwalter).</summary>
    public Guid? KontoId { get; set; }

    public const int MaxGast = 100;
}

/// <summary>Historie eines Bootes: wird bei Änderungen fortgeschrieben; freie Einträge sind die [K]-Kommentare des Bootes.</summary>
public sealed class BootEreignis
{
    public const int MaxText = 2000;

    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid BootId { get; set; }

    public DateTimeOffset Zeit { get; set; }

    public BootEreignisArt Art { get; set; }

    public required string Text { get; set; }

    /// <summary>Wer den Eintrag ausgelöst bzw. geschrieben hat.</summary>
    public Guid? KontoId { get; set; }

    public Guid? SchadenId { get; set; }

    /// <summary>Nur für Logbucheinträge: sichtbar für alle, die das Boot sehen, und im Kommentar-Feed des Chats.</summary>
    public bool Oeffentlich { get; set; }

    /// <summary>Nur Logbuch: Aufnahmezeit des Fotos (aus EXIF, vom Verfasser übernommen).</summary>
    public DateTimeOffset? AufnahmeZeit { get; set; }

    /// <summary>Nur Logbuch: Position des Fotos (WGS84, aus EXIF, vom Verfasser übernommen).</summary>
    public double? Breite { get; set; }

    public double? Laenge { get; set; }

    /// <summary>Nur Logbuch: wann der Eintrag tatsächlich geschrieben wurde, falls der Verfasser <see cref="Zeit"/> geändert hat.</summary>
    public DateTimeOffset? Eingetragen { get; set; }

    /// <summary>Nur Logbuch: letzte nachträgliche Änderung durch den Verfasser.</summary>
    public DateTimeOffset? Bearbeitet { get; set; }

    /// <summary>Nur Logbuch: automatischer Eintrag „Fahrt“ zu dieser aufgezeichneten Mitfahrt (wird bei nachgesendeten Punkten aktualisiert).</summary>
    public Guid? MitfahrtId { get; set; }
}

/// <summary>Anhang eines Logbucheintrags (Foto oder PDF), getrennt gespeichert, damit die Historie ohne Dateiinhalt lädt.</summary>
public sealed class BootAnhang
{
    public const int MaxBytes = 6_000_000;

    public Guid EreignisId { get; set; }

    public required byte[] Daten { get; set; }

    public required string MimeTyp { get; set; }

    public string Dateiname { get; set; } = string.Empty;
}

public enum BootDateiArt
{
    /// <summary>Anhang wie Bedienungsanleitung, in der Liste „Anhänge“.</summary>
    Anhang,

    /// <summary>In die Beschreibung eingefügtes Bild.</summary>
    Bild,
}

/// <summary>Datei zu einem Boot: Anhang (z. B. Bedienungsanleitung) oder Bild der Beschreibung.</summary>
public sealed class BootDatei
{
    public const int MaxBytes = 15_000_000;

    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid BootId { get; set; }

    public BootDateiArt Art { get; set; }

    public required byte[] Daten { get; set; }

    public required string MimeTyp { get; set; }

    public string Dateiname { get; set; } = string.Empty;

    public int Groesse { get; set; }

    /// <summary>Nur Anhang: sehen alle Mitglieder (Bilder folgen der Beschreibung).</summary>
    public bool Oeffentlich { get; set; }

    /// <summary>Wer hochgeladen hat (zählt für dessen Speicherplatz).</summary>
    public Guid? KontoId { get; set; }

    public DateTimeOffset Hochgeladen { get; set; }
}

public enum SchadenStatus
{
    Offen,
    InArbeit,
    Erledigt,
}

/// <summary>Schadensmeldung zu einem Boot; Meldung und jeder Statuswechsel stehen in der Boot-Historie.</summary>
public sealed class Schaden
{
    public const int MaxTitel = 200;
    public const int MaxBeschreibung = 2000;

    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid BootId { get; set; }

    public required string Titel { get; set; }

    public string Beschreibung { get; set; } = string.Empty;

    public SchadenStatus Status { get; set; }

    public Guid? GemeldetVon { get; set; }

    public DateTimeOffset GemeldetAm { get; set; }

    public DateTimeOffset? ErledigtAm { get; set; }

    public uint Version { get; set; }
}

/// <summary>Woher eine Bootsposition stammt.</summary>
public enum PositionsQuelle
{
    /// <summary>GPS eines Handys an Bord (Aufzeichnung in der App).</summary>
    Handy,

    /// <summary>AIS-Empfang (folgt).</summary>
    Ais,
}

/// <summary>
/// Ein Punkt der Strecke eines Bootes. Beim Speichern ausgedünnt (erst ab einigen Metern oder Minuten zum vorigen Punkt);
/// <see cref="Strecke"/> = Meter seit dem vorigen gespeicherten Punkt desselben Bootes (Summe = zurückgelegte Strecke).
/// </summary>
public sealed class BootPosition
{
    public long Id { get; set; }

    public Guid BootId { get; set; }

    /// <summary>Mitfahrt, aus der das Handy aufgezeichnet hat; bei AIS <c>null</c>.</summary>
    public Guid? MitfahrtId { get; set; }

    public DateTimeOffset Zeit { get; set; }

    /// <summary>
    /// Liegezeit: bis dahin lag das Boot an dieser Stelle (spätere Punkte derselben Fahrt näher als der Mindestabstand verlängern
    /// diesen Punkt, statt neue anzulegen); sonst <c>null</c>. Zählt weder zur Strecke noch zur Fahrzeit.
    /// </summary>
    public DateTimeOffset? Bis { get; set; }

    public double Breite { get; set; }

    public double Laenge { get; set; }

    /// <summary>Genauigkeit in Metern.</summary>
    public float? Genauigkeit { get; set; }

    /// <summary>Fahrt über Grund in m/s.</summary>
    public float? Fahrt { get; set; }

    /// <summary>Kurs über Grund in Grad (0 = Nord).</summary>
    public float? Kurs { get; set; }

    public float Strecke { get; set; }

    public PositionsQuelle Quelle { get; set; }
}
