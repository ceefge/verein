using System.Globalization;
using System.Text;

namespace Verein.Core.Plattform;

/// <summary>Art eines Protokolleintrags (docs/PROTOKOLL.md, Abschnitt 3).</summary>
public enum ProtokollArt
{
    Angelegt = 0,
    Geaendert = 1,
    Geloescht = 2,

    /// <summary>Erfolgreiche Anmeldung.</summary>
    Anmeldung = 10,

    /// <summary>Falsches Kennwort (Objekt = Konto) oder unbekannter Benutzer (ohne Objekt-ID). Zählt für die Sperre.</summary>
    AnmeldungFehlgeschlagen = 11,

    /// <summary>Versuch während einer Sperre bzw. auf ein gesperrtes Konto. Zählt nicht für die Sperre.</summary>
    AnmeldungAbgewiesen = 12,

    Abmeldung = 13,

    /// <summary>Konto- oder IP-Sperre, Aufheben einer Sperre, Kennwort neu vergeben, Token-Missbrauch.</summary>
    Sicherheit = 14,

    /// <summary>Liste, PDF oder CSV exportiert.</summary>
    Export = 20,

    /// <summary>Systemereignis, z. B. Aufräumen nach Aufbewahrungsfrist.</summary>
    System = 30,

    /// <summary>Abruf von Daten bei einem externen Dienst (DWD, BSH, Open-Meteo, OpenStreetMap, OpenSeaMap …).</summary>
    Datenabruf = 31,
}

/// <summary>Eine Feldänderung: alter und neuer Wert als Anzeigetext (<c>null</c> = nicht vorhanden).</summary>
public sealed record FeldAenderung(string Feld, string? Alt, string? Neu);

/// <summary>
/// Eintrag im Änderungsprotokoll. Wird nur angehängt, nie geändert; nur der Aufbewahrungsjob löscht.
/// </summary>
public sealed class ProtokollEintrag
{
    public const int MaxText = 4000;
    public const int MaxName = 300;

    public Guid Id { get; set; } = Guid.CreateVersion7();

    public DateTimeOffset Zeit { get; set; }

    /// <summary>Handelndes Konto; <c>null</c> = System bzw. unbekannter Benutzer bei der Anmeldung.</summary>
    public Guid? KontoId { get; set; }

    /// <summary>Name bzw. E-Mail zum Zeitpunkt der Aktion.</summary>
    public string KontoName { get; set; } = "";

    /// <summary>Funktion zum Zeitpunkt (Rollennamen), für die anonymisierte Anzeige an Mitglieder.</summary>
    public string KontoRolle { get; set; } = "";

    public ProtokollArt Art { get; set; }

    public string ObjektTyp { get; set; } = "";

    public Guid? ObjektId { get; set; }

    public string ObjektName { get; set; } = "";

    public string? BezugTyp { get; set; }

    public Guid? BezugId { get; set; }

    public string? Bezug2Typ { get; set; }

    public Guid? Bezug2Id { get; set; }

    /// <summary>JSON-Liste von <see cref="FeldAenderung"/> (Spalte jsonb).</summary>
    public string? Aenderungen { get; set; }

    /// <summary>Zusammenfassung für Liste und Freitextsuche.</summary>
    public string Text { get; set; } = "";

    public string? Ip { get; set; }

    /// <summary>Gleiche ID für alle Einträge einer Anfrage bzw. eines Speichervorgangs.</summary>
    public Guid VorgangId { get; set; }
}

public enum SperrArt
{
    Konto = 0,
    Ip = 1,
}

/// <summary>Vorübergehende Konto- oder IP-Sperre nach Fehlversuchen bei der Anmeldung (docs/PROTOKOLL.md 2.3).</summary>
public sealed class Anmeldesperre
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public SperrArt Art { get; set; }

    /// <summary>Konto-ID bzw. IP-Adresse.</summary>
    public required string Schluessel { get; set; }

    /// <summary>Anzeige: E-Mail des Kontos bzw. IP.</summary>
    public string Bezeichnung { get; set; } = "";

    public DateTimeOffset Erstellt { get; set; }

    public DateTimeOffset Bis { get; set; }

    public string Grund { get; set; } = "";

    public DateTimeOffset? AufgehobenAm { get; set; }

    public Guid? AufgehobenVon { get; set; }

    public bool Aktiv(DateTimeOffset jetzt) => AufgehobenAm is null && Bis > jetzt;
}

/// <summary>Aufbewahrung und Anmeldeschutz, Aufbewahrung unter Verwaltung → Protokoll, Anmeldeschutz unter Verwaltung → Sicherheit (eine Zeile).</summary>
public sealed class ProtokollEinstellung
{
    public const int EinzigeId = 1;

    /// <summary>Steuerliche Aufbewahrung: kürzer geht für Finanzobjekte nicht.</summary>
    public const int MinFinanzJahre = 10;

    public int Id { get; set; } = EinzigeId;

    public int FristAnmeldungenTage { get; set; } = 90;

    public int FristAenderungenTage { get; set; } = 730;

    public int FristFinanzenJahre { get; set; } = MinFinanzJahre;

    public int SchwelleKennwort { get; set; } = 5;

    public int SchwelleBenutzer { get; set; } = 3;

    public int FensterMinuten { get; set; } = 60;

    public int SperreKontoMinuten { get; set; } = 60;

    public int SperreIpMinuten { get; set; } = 60;

    /// <summary>IP-Adressen, die nie gesperrt werden (z. B. Vereinsheim).</summary>
    public List<string> AusnahmeIps { get; set; } = [];

    public bool HinweisChat { get; set; } = true;

    /// <summary>Speicherplatz je Benutzer für Anhänge und Fotos (MB), sofern am Konto nichts anderes steht.</summary>
    public int SpeicherStandardMb { get; set; } = 200;

    /// <summary>Kanäle ohne Beiträge werden nach so vielen Monaten automatisch inaktiv (0 = nie).</summary>
    public int ChatInaktivMonate { get; set; } = 12;

    public Guid? GeaendertVon { get; set; }

    public DateTimeOffset? GeaendertAm { get; set; }
}

/// <summary>Impressum bzw. Datenschutzerklärung (Markdown mit Platzhaltern), docs/PROTOKOLL.md 7.1.</summary>
public sealed class Rechtstext
{
    public const string Impressum = "impressum";
    public const string Datenschutz = "datenschutz";
    public const string Nutzungsbedingungen = "nutzungsbedingungen";
    public const int MaxText = 50_000;

    public static readonly IReadOnlyList<string> Arten = [Impressum, Datenschutz, Nutzungsbedingungen];

    /// <summary>Arten, deren aktueller Stand von jedem Konto bestätigt werden muss.</summary>
    public static bool MitKenntnisnahme(string art) => art is Datenschutz or Nutzungsbedingungen;

    public required string Art { get; set; }

    public string Text { get; set; } = "";

    public Guid? GeaendertVon { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    /// <summary>Nur Datenschutz: ab diesem Stand müssen Konten die Erklärung (erneut) zur Kenntnis nehmen; null = <see cref="GeaendertAm"/>.</summary>
    public DateTimeOffset? KenntnisnahmeAb { get; set; }
}

/// <summary>Reine Hilfsfunktionen für Protokolltexte und den Anmeldeschutz (ohne Datenbank testbar).</summary>
public static class ProtokollRegeln
{
    public const int MaxWert = 500;

    /// <summary>Objekttypen, deren Einträge der Finanz-Aufbewahrung unterliegen.</summary>
    public static readonly IReadOnlySet<string> FinanzTypen = new HashSet<string>(StringComparer.Ordinal)
    {
        "Rechnung", "Sollbuchung", "Zahlung", "Mahnung", "MahnPosition", "MahnEinstellung", "Lastschriftmandat",
    };

    public static readonly IReadOnlySet<ProtokollArt> AnmeldeArten = new HashSet<ProtokollArt>
    {
        ProtokollArt.Anmeldung, ProtokollArt.AnmeldungFehlgeschlagen, ProtokollArt.AnmeldungAbgewiesen, ProtokollArt.Abmeldung,
        ProtokollArt.Sicherheit,
    };

    /// <summary>Wert kürzen (lange Texte nur angerissen).</summary>
    public static string? Kuerzen(string? wert) =>
        wert is null ? null : wert.Length > MaxWert ? string.Concat(wert.AsSpan(0, MaxWert), " …") : wert;

    /// <summary>IBAN maskieren: Ländercode und letzte vier Stellen.</summary>
    public static string? IbanMaskieren(string? iban)
    {
        if (string.IsNullOrWhiteSpace(iban))
        {
            return iban;
        }

        var kompakt = iban.Replace(" ", "", StringComparison.Ordinal);
        return kompakt.Length <= 6 ? "…" : string.Concat(kompakt.AsSpan(0, 2), "…", kompakt.AsSpan(kompakt.Length - 4));
    }

    /// <summary>„E-Mail: a → b; Telefon: – → 0421“ – Zusammenfassung für Liste und Suche.</summary>
    public static string Zusammenfassen(ProtokollArt art, IReadOnlyList<FeldAenderung> aenderungen)
    {
        ArgumentNullException.ThrowIfNull(aenderungen);
        if (aenderungen.Count == 0)
        {
            return art switch
            {
                ProtokollArt.Angelegt => "angelegt",
                ProtokollArt.Geloescht => "gelöscht",
                _ => "",
            };
        }

        var sb = new StringBuilder();
        foreach (var a in aenderungen)
        {
            if (sb.Length > 0)
            {
                sb.Append("; ");
            }

            sb.Append(a.Feld);
            var alt = Kurz(a.Alt);
            var neu = Kurz(a.Neu);
            switch (art)
            {
                case ProtokollArt.Angelegt:
                    sb.Append(": ").Append(neu);
                    break;
                case ProtokollArt.Geloescht:
                    sb.Append(": ").Append(alt);
                    break;
                default:
                    sb.Append(": ").Append(alt).Append(" → ").Append(neu);
                    break;
            }

            if (sb.Length > ProtokollEintrag.MaxText - 100)
            {
                sb.Append(" …");
                break;
            }
        }

        return sb.ToString();
    }

    private static string Kurz(string? wert) =>
        string.IsNullOrEmpty(wert) ? "–" : wert.Length > 80 ? string.Concat(wert.AsSpan(0, 80), "…") : wert;

    /// <summary>Wert für die Anzeige formatieren (Zeitpunkte in Vereinszeit).</summary>
    public static string? Formatieren(object? wert, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var de = CultureInfo.GetCultureInfo("de-DE");
        return wert switch
        {
            null => null,
            string s => s,
            bool b => b ? "ja" : "nein",
            DateOnly d => d.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture),
            TimeOnly t => t.ToString("HH:mm", CultureInfo.InvariantCulture),
            DateTimeOffset z => TimeZoneInfo.ConvertTime(z, zone).ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture),
            DateTime z => z.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture),
            decimal m => m.ToString("0.##", de),
            double m => m.ToString("0.##", de),
            byte[] bytes => $"[{bytes.Length} Bytes]",
            System.Collections.IEnumerable liste => string.Join(", ", liste.Cast<object?>().Select(x => Formatieren(x, zone))),
            IFormattable f => f.ToString(null, de),
            _ => wert.ToString(),
        };
    }

    /// <summary>
    /// Zählbeginn für Fehlversuche: Fensteranfang, aber nicht vor der letzten erfolgreichen Anmeldung bzw. der letzten
    /// Sperre (danach beginnt die Zählung neu).
    /// </summary>
    public static DateTimeOffset ZaehlenAb(DateTimeOffset jetzt, int fensterMinuten, params DateTimeOffset?[] neustarts)
    {
        ArgumentNullException.ThrowIfNull(neustarts);
        var ab = jetzt.AddMinutes(-Math.Max(1, fensterMinuten));
        foreach (var n in neustarts)
        {
            if (n is { } z && z > ab)
            {
                ab = z;
            }
        }

        return ab;
    }

    /// <summary>Für Mitglieder: Bearbeiter ohne Namen („Sie“, Funktion oder „Verein“).</summary>
    public static string Anonymisieren(Guid? bearbeiter, string rolle, Guid ich)
    {
        if (bearbeiter is null)
        {
            return "System";
        }

        if (bearbeiter == ich)
        {
            return "Sie";
        }

        var erste = (rolle ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        return string.IsNullOrEmpty(erste) ? "Verein" : erste;
    }

    /// <summary>Platzhalter wie <c>{{verein.name}}</c> ersetzen; unbekannte bleiben stehen.</summary>
    public static string PlatzhalterErsetzen(string text, IReadOnlyDictionary<string, string> werte)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(werte);
        return System.Text.RegularExpressions.Regex.Replace(text, @"\{\{\s*([a-z0-9_.]+)\s*\}\}",
            m => werte.TryGetValue(m.Groups[1].Value, out var w) ? w : m.Value, System.Text.RegularExpressions.RegexOptions.None,
            TimeSpan.FromSeconds(1));
    }
}
