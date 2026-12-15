namespace Verein.Api;

public sealed class AppOptions
{
    public const string Section = "App";

    /// <summary>Beim ersten Start Demodaten einspielen (Mitglieder, Termine, Chat), wenn die DB leer ist.</summary>
    public bool DemoDaten { get; set; }

    /// <summary>Vereinszeit für Serientermine und Anzeige.</summary>
    public string Zeitzone { get; set; } = "Europe/Berlin";

    /// <summary>Liegeplatzgebühr je Saison und Meter Bootslänge (PoC; später Gebührenordnung im Hafen-Modul).</summary>
    public decimal HafenGebuehrJeMeter { get; set; } = 48m;

    /// <summary>Winterlager je Winter und Meter Bootslänge.</summary>
    public decimal WinterlagerGebuehrJeMeter { get; set; } = 30m;

    /// <summary>Unterpfad hinter dem Reverse Proxy, z. B. <c>/verein</c> (leer = Wurzel).</summary>
    public string BasisPfad { get; set; } = string.Empty;

    /// <summary>Öffentliche Adresse der Anwendung inkl. Basispfad für Links in Mails.</summary>
    public string BasisUrl { get; set; } = "http://localhost:5130";

    /// <summary>Zahlungsziel auf Rechnungen in Tagen.</summary>
    public int ZahlungszielTage { get; set; } = 14;

    /// <summary>„Sofort“-Benachrichtigung im Chat so lange verzögern und bündeln.</summary>
    public int ChatMailVerzoegerungMinuten { get; set; } = 5;

    /// <summary>
    /// Verzeichnis für Daten, die sich jederzeit neu erzeugen lassen und nicht in die Datenbank gehören (Seekarte „Revier
    /// Nordsee/Ostsee“ aus OpenStreetMap, Seezeichen). Relativ = unter dem Arbeitsverzeichnis; im Container <c>/data</c>
    /// (Volume <c>verein_data</c>). Fehlt es, wird es angelegt.
    /// </summary>
    public string DatenVerzeichnis { get; set; } = "data";

    /// <summary>Absoluter Pfad eines Unterverzeichnisses von <see cref="DatenVerzeichnis"/> (wird angelegt).</summary>
    public string DatenPfad(string unter)
    {
        var pfad = Path.GetFullPath(Path.Combine(DatenVerzeichnis, unter));
        Directory.CreateDirectory(pfad);
        return pfad;
    }

    public KarteOptionen Karte { get; set; } = new();

    public MailOptions Mail { get; set; } = new();

    public SignalOptions Signal { get; set; } = new();

    public MahnOptions Mahnwesen { get; set; } = new();

    public VereinsDaten Verein { get; set; } = new();

    public TimeZoneInfo Zone => TimeZoneInfo.FindSystemTimeZoneById(Zeitzone);
}

/// <summary>Seekarte im Tidenkalender (Abschnitt <c>App:Karte</c>).</summary>
public sealed class KarteOptionen
{
    /// <summary>
    /// Wasserflächen beim Start selbst laden und die Karte bauen (danach alle <see cref="ErneuernTage"/> Tage). Aus: Die Karte
    /// bleibt beim letzten Stand bzw. zeigt „wird vorbereitet“; Seezeichen werden nicht abgefragt.
    /// </summary>
    public bool AutoLaden { get; set; } = true;

    /// <summary>
    /// Strömung, Windmodelle und DWD-Wind der Karte im Hintergrund vorladen (alle zehn Minuten prüfen, kurz vor Ablauf neu
    /// holen), damit beim Öffnen nichts geladen werden muss. Nur zusammen mit <see cref="AutoLaden"/>.
    /// </summary>
    public bool Vorladen { get; set; } = true;

    /// <summary>
    /// <c>vereinfacht</c> (Vorgabe): „simplified-water-polygons-split-3857“ (rund 25–30 MB, Zoom 5–10);
    /// <c>voll</c>: „water-polygons-split-4326“ (rund 900 MB, bis Zoom 12, Aufbereitung dauert länger).
    /// </summary>
    public string Detail { get; set; } = "vereinfacht";

    /// <summary>Eigene Adresse der ZIP-Datei (leer = osmdata.openstreetmap.de passend zu <see cref="Detail"/>).</summary>
    public string Quelle { get; set; } = string.Empty;

    public int ErneuernTage { get; set; } = 90;

    /// <summary>Strömungspfeile der Karte (Abschnitt <c>App:Karte:Stroemung</c>).</summary>
    public Tiden.Karte.StroemungOptionen Stroemung { get; set; } = new();

    public bool Voll => string.Equals(Detail, "voll", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Benachrichtigungen per Signal über eine <c>signal-cli-rest-api</c> (Abschnitt <c>App:Signal</c>). Ohne <see cref="Url"/> oder
/// <see cref="Absender"/> ist Signal aus und in der Oberfläche nicht zu sehen.
/// </summary>
public sealed class SignalOptions
{
    /// <summary>Adresse der REST-API, z. B. <c>http://signal:8080</c>.</summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>Bei Signal registrierte Nummer des Vereins (E.164, z. B. <c>+4942112345</c>).</summary>
    public string Absender { get; set; } = string.Empty;

    /// <summary>Höchstens so viele Nachrichten je Minute (Signal sperrt Nummern, die zu viel senden).</summary>
    public int JeMinute { get; set; } = 20;

    public bool Aktiv => !string.IsNullOrWhiteSpace(Url) && !string.IsNullOrWhiteSpace(Absender);
}

/// <summary>Regeln für den Mahnlauf.</summary>
public sealed class MahnOptions
{
    /// <summary>Erst so viele Tage nach Fälligkeit wird erinnert.</summary>
    public int KarenzTage { get; set; } = 7;

    /// <summary>Mindestabstand zwischen zwei Mahnstufen.</summary>
    public int AbstandTage { get; set; } = 14;

    /// <summary>Neue Zahlungsfrist ab Mahndatum.</summary>
    public int FristTage { get; set; } = 14;

    /// <summary>Gebühr je Stufe (1 = Zahlungserinnerung, 2 = 1. Mahnung, 3 = 2. Mahnung).</summary>
    public decimal[] Gebuehren { get; set; } = [0m, 5m, 10m];

    public decimal Gebuehr(int stufe) => stufe >= 1 && stufe <= Gebuehren.Length ? Gebuehren[stufe - 1] : 0m;

    /// <summary>Eigene Anschreiben je Stufe (leer = <see cref="StandardText"/>).</summary>
    public string[] Texte { get; set; } = ["", "", ""];

    public string Text(int stufe) =>
        stufe >= 1 && stufe <= Texte.Length && !string.IsNullOrWhiteSpace(Texte[stufe - 1]) ? Texte[stufe - 1].Trim() : StandardText(stufe);

    public static string StandardText(int stufe) => stufe switch
    {
        1 => "sicher ist es im Alltag untergegangen: Für die folgenden Posten haben wir bisher keinen (vollständigen) Zahlungseingang "
            + "feststellen können. Bitte prüfe das und überweise den offenen Betrag.",
        2 => "leider haben wir trotz unserer Zahlungserinnerung bisher keinen vollständigen Zahlungseingang für die folgenden Posten "
            + "feststellen können. Bitte überweise den offenen Betrag bis zur unten genannten Frist.",
        _ => "trotz Erinnerung und Mahnung sind die folgenden Posten weiterhin offen. Dies ist unsere letzte Mahnung. Bitte überweise "
            + "den offenen Betrag umgehend, spätestens bis zur unten genannten Frist. Danach muss sich der Vorstand mit dem Vorgang befassen.",
    };
}

/// <summary>SMTP-Versand. Ohne <see cref="Host"/> landen die Mails als .eml-Dateien in <see cref="Ablage"/> (Entwicklung, PoC).</summary>
public sealed class MailOptions
{
    public string Host { get; set; } = string.Empty;

    public int Port { get; set; } = 587;

    public bool StartTls { get; set; } = true;

    public string Benutzer { get; set; } = string.Empty;

    public string Kennwort { get; set; } = string.Empty;

    public string Von { get; set; } = "verwaltung@verein.local";

    public string VonName { get; set; } = "Segelverein »Weser« e.V.";

    public string Ablage { get; set; } = "mail-ablage";

    /// <summary>Höchstens so viele Mails je Minute (Schutz vor Sperre beim Provider).</summary>
    public int JeMinute { get; set; } = 60;
}

/// <summary>
/// Angaben des Vereins für Rechnungen (Briefkopf, Bankverbindung, Fußzeile). Bankverbindung, Gläubiger-ID, Vorlauf und
/// Rücklastschriftgebühr sind nur die Vorgabe: sind sie unter Verwaltung → Bankverbindung &amp; SEPA gespeichert, gelten diese
/// (<see cref="Beitraege.Bankverbindung.VereinsDatenAsync"/>).
/// </summary>
public sealed class VereinsDaten
{
    public string Name { get; set; } = "Segelverein »Weser« e.V.";

    public string Strasse { get; set; } = "Am Yachthafen 1";

    public string PlzOrt { get; set; } = "28197 Bremen";

    public string Email { get; set; } = "kasse@verein.local";

    /// <summary>Kontoinhaber des Vereinskontos (Gläubigername in der SEPA-Datei); leer = <see cref="Name"/>.</summary>
    public string Kontoinhaber { get; set; } = string.Empty;

    public string Iban { get; set; } = "DE02 1203 0000 0000 2020 51";

    public string Bic { get; set; } = "BYLADEM1001";

    public string Bank { get; set; } = "Deutsche Kreditbank";

    /// <summary>
    /// Gläubiger-Identifikationsnummer für SEPA-Lastschriften (Bundesbank, Format <c>DEnnZZZ0nnnnnnnnnn</c>). Steht auf Mandaten und in
    /// der Vorabankündigung der Rechnung; ohne gültige ID lässt sich Lastschrift nicht aktivieren. Vorgabe = Test-ID der Bundesbank (Demo).
    /// </summary>
    public string GlaeubigerId { get; set; } = "DE98ZZZ09999999999";

    /// <summary>Tage zwischen Rechnungsdatum und Einzug bei Lastschrift (Vorabankündigung), mindestens 5.</summary>
    public int LastschriftVorlaufTage { get; set; } = 14;

    /// <summary>Vorschlag für die weiterberechnete Bankgebühr einer Rücklastschrift.</summary>
    public decimal RuecklastschriftGebuehr { get; set; }

    /// <summary>Gläubigername: Kontoinhaber, sonst Vereinsname.</summary>
    public string Glaeubiger => string.IsNullOrWhiteSpace(Kontoinhaber) ? Name : Kontoinhaber.Trim();

    /// <summary>Flache Kopie (für die mit der Verwaltung zusammengeführten Werte).</summary>
    public VereinsDaten Kopie() => (VereinsDaten)MemberwiseClone();

    public string Register { get; set; } = "Amtsgericht Bremen VR 0000 (Demo)";

    public string Vorstand { get; set; } = "Vorstand nach § 26 BGB: Dörte Bruns, Hauke Fischer";

    public string Hinweis { get; set; } = "Mitgliedsbeiträge sind nicht umsatzsteuerbar.";
}
