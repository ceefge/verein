using System.Globalization;
using System.Text;
using System.Xml.Linq;

namespace Verein.Core.Finanzen;

/// <summary>
/// Bankverbindung des Vereins und SEPA-Angaben, unter Verwaltung → Bankverbindung &amp; SEPA pflegbar (eine Zeile, Id 1). Gibt es die
/// Zeile, gilt sie vollständig vor den Werten aus Umgebung bzw. appsettings (<c>App:Verein</c>); sonst gelten diese.
/// </summary>
public sealed class BankEinstellung
{
    public const int EinzigeId = 1;

    public int Id { get; set; } = EinzigeId;

    /// <summary>Kontoinhaber (Name des Gläubigers in der SEPA-Datei); leer = Vereinsname.</summary>
    public string Kontoinhaber { get; set; } = string.Empty;

    /// <summary>IBAN des Vereinskontos (normalisiert, steht auf jeder Rechnung – kein Geheimnis).</summary>
    public string Iban { get; set; } = string.Empty;

    public string Bic { get; set; } = string.Empty;

    public string Bank { get; set; } = string.Empty;

    public string GlaeubigerId { get; set; } = string.Empty;

    /// <summary>Tage zwischen Rechnungsdatum und Einzug (Vorabankündigung), mindestens <see cref="Lastschriftmandat.MindestVorlaufTage"/>.</summary>
    public int VorlaufTage { get; set; }

    /// <summary>Vorschlag für die weiterberechnete Bankgebühr einer Rücklastschrift (0 = keine).</summary>
    public decimal RuecklastschriftGebuehr { get; set; }

    public Guid? GeaendertVon { get; set; }

    public DateTimeOffset? GeaendertAm { get; set; }
}

/// <summary>Stand eines Lastschriftlaufs.</summary>
public enum EinzugStatus
{
    /// <summary>Datei erzeugt, noch nicht bei der Bank.</summary>
    Erstellt,

    /// <summary>Datei an die Bank übergeben (hochgeladen).</summary>
    Uebergeben,

    /// <summary>Gutschrift auf dem Vereinskonto bestätigt; Zahlungen sind gebucht.</summary>
    Gebucht,

    /// <summary>Verworfen; die Rechnungen können in einen neuen Lauf.</summary>
    Storniert,
}

/// <summary>Sequenztyp einer SEPA-Lastschrift (pain.008 <c>SeqTp</c>).</summary>
public enum SequenzTyp
{
    /// <summary>Erste Lastschrift eines wiederkehrenden Mandats.</summary>
    FRST,

    /// <summary>Folgelastschrift.</summary>
    RCUR,

    /// <summary>Einmalige Lastschrift.</summary>
    OOFF,
}

public enum PostenStatus
{
    Offen,
    Gebucht,
    Zurueckgegeben,
}

/// <summary>
/// Lastschriftlauf: eine pain.008-Datei über die fälligen Lastschrift-Rechnungen. Die Datei wird nicht gespeichert (sie enthielte die IBANs im
/// Klartext), sondern bei jedem Herunterladen aus den Posten, den verschlüsselten Mandats-IBANs und den hier eingefrorenen Gläubigerdaten
/// identisch neu erzeugt. Rechnungen eines nicht stornierten Laufs werden nicht erneut eingezogen.
/// </summary>
public sealed class Lastschrifteinzug
{
    public const int MaxGrund = 500;

    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Nachrichten-ID der Datei (<c>MsgId</c>), z. B. <c>LS-20261213-0930</c>.</summary>
    public required string MsgId { get; set; }

    public required string Dateiname { get; set; }

    public DateTimeOffset Erstellt { get; set; }

    public Guid? ErstelltVon { get; set; }

    /// <summary>Auswahl: Rechnungen fällig bis zu diesem Tag.</summary>
    public DateOnly Bis { get; set; }

    /// <summary>Frühester Einzugstag der Datei (<c>ReqdColltnDt</c>).</summary>
    public DateOnly Einzugsdatum { get; set; }

    public EinzugStatus Status { get; set; }

    public DateTimeOffset? UebergebenAm { get; set; }

    public Guid? UebergebenVon { get; set; }

    /// <summary>Buchungstag der Gutschrift.</summary>
    public DateOnly? GebuchtAm { get; set; }

    public Guid? GebuchtVon { get; set; }

    public DateTimeOffset? StorniertAm { get; set; }

    public Guid? StorniertVon { get; set; }

    public string StornoGrund { get; set; } = string.Empty;

    public int Anzahl { get; set; }

    public decimal Summe { get; set; }

    // Gläubiger, eingefroren beim Erstellen (die Datei muss beim erneuten Herunterladen gleich bleiben).
    public required string GlaeubigerName { get; set; }

    public required string GlaeubigerIban { get; set; }

    public string GlaeubigerBic { get; set; } = string.Empty;

    public required string GlaeubigerId { get; set; }

    public List<EinzugPosten> Posten { get; set; } = [];

    public uint Version { get; set; }
}

/// <summary>Eine Lastschrift im Lauf: eine Rechnung, Mandatsangaben eingefroren, Ergebnis (gebucht / zurückgegeben).</summary>
public sealed class EinzugPosten
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid EinzugId { get; set; }

    public Guid RechnungId { get; set; }

    public Guid MitgliedId { get; set; }

    public Guid MandatId { get; set; }

    public required string Mandatsreferenz { get; set; }

    public DateOnly MandatUnterschrieben { get; set; }

    public required string Kontoinhaber { get; set; }

    public string Bic { get; set; } = string.Empty;

    public decimal Betrag { get; set; }

    public SequenzTyp Sequenz { get; set; }

    public DateOnly Einzugsdatum { get; set; }

    /// <summary>Ende-zu-Ende-Referenz = Rechnungsnummer; kommt im Kontoauszug (CAMT) zurück und dient dort der Zuordnung.</summary>
    public required string EndToEndId { get; set; }

    public required string Verwendungszweck { get; set; }

    public PostenStatus Status { get; set; }

    public DateOnly? GebuchtAm { get; set; }

    public DateOnly? RueckgabeAm { get; set; }

    /// <summary>SEPA-Rückgabegrund (z. B. <c>AM04</c>), siehe <see cref="Ruecklastschrift.Gruende"/>.</summary>
    public string? RueckgabeGrund { get; set; }

    public decimal RueckgabeGebuehr { get; set; }

    /// <summary>Forderung über die weiterberechnete Bankgebühr.</summary>
    public Guid? GebuehrSollId { get; set; }
}

/// <summary>Häufige SEPA-Rückgabegründe (R-Transaktionen) mit deutschem Text und ob das Mandat danach nicht mehr genutzt werden darf.</summary>
public static class Ruecklastschrift
{
    public sealed record Grund(string Code, string Text, bool MandatUngueltig);

    public static readonly IReadOnlyList<Grund> Gruende =
    [
        new("AC01", "IBAN fehlerhaft", true),
        new("AC04", "Konto erloschen", true),
        new("AC06", "Konto gesperrt", true),
        new("AG01", "Lastschrift für dieses Konto nicht zulässig", true),
        new("AM04", "Deckung unzureichend", false),
        new("MD01", "Kein gültiges Mandat", true),
        new("MD06", "Widerspruch durch den Zahler (Erstattung)", true),
        new("MD07", "Kontoinhaber verstorben", true),
        new("MS02", "Sonstiger Grund des Zahlers", false),
        new("MS03", "Sonstiger Grund der Bank", false),
        new("RR04", "Regulatorische Gründe", false),
        new("SL01", "Spezifischer Dienst der Zahlerbank (z. B. Lastschriftsperre)", false),
        new("FOCR", "Rückruf auf Wunsch des Vereins", false),
    ];

    public static Grund? Finden(string? code) => Gruende.FirstOrDefault(g => string.Equals(g.Code, code?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Nach so vielen Rücklastschriften in 12 Monaten zeigt das Mitglied einen Hinweis.</summary>
    public const int WarnAnzahl = 2;
}

/// <summary>Was in die pain.008-Datei gehört (ohne Datenbank, testbar).</summary>
public sealed record SepaDatei(string MsgId, DateTimeOffset Erstellt, string GlaeubigerName, string GlaeubigerIban, string GlaeubigerBic, string GlaeubigerId,
    IReadOnlyList<SepaLastschrift> Lastschriften);

public sealed record SepaLastschrift(string EndToEndId, decimal Betrag, string Mandatsreferenz, DateOnly MandatUnterschrieben, SequenzTyp Sequenz,
    DateOnly Einzugsdatum, string Kontoinhaber, string Iban, string Bic, string Verwendungszweck);

/// <summary>
/// SEPA-Basislastschrift als XML im Format pain.008.001.08 (ISO 20022, DFÜ-Abkommen Anlage 3 der Deutschen Kreditwirtschaft, von deutschen
/// Banken seit November 2023 verlangt). Je Sequenztyp und Einzugstag ein Sammler (<c>PmtInf</c>); Texte im SEPA-Zeichensatz.
/// </summary>
public static class SepaXml
{
    public const string Namespace = "urn:iso:std:iso:20022:tech:xsd:pain.008.001.08";
    public const int MaxName = 70;
    public const int MaxVerwendungszweck = 140;
    public const int MaxId = 35;

    private static readonly XNamespace Ns = Namespace;

    private static string Betrag(decimal b) => b.ToString("0.00", CultureInfo.InvariantCulture);

    private static string Tag(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static XElement E(string name, params object?[] inhalt) => new(Ns + name, inhalt);

    /// <summary>Kreditinstitut: BIC oder – ohne BIC (IBAN-only, im SEPA-Raum erlaubt) – <c>NOTPROVIDED</c>.</summary>
    private static XElement Institut(string name, string bic) =>
        E(name, E("FinInstnId", string.IsNullOrWhiteSpace(bic) ? E("Othr", E("Id", "NOTPROVIDED")) : E("BICFI", Sepa.Normalisieren(bic))));

    /// <summary>Die Sammler: je (Sequenz, Einzugstag) einer, in fester Reihenfolge (FRST, RCUR, OOFF; dann Datum).</summary>
    public static IReadOnlyList<IGrouping<(SequenzTyp Sequenz, DateOnly Datum), SepaLastschrift>> Sammler(IEnumerable<SepaLastschrift> lastschriften) =>
        lastschriften.GroupBy(l => (l.Sequenz, Datum: l.Einzugsdatum)).OrderBy(g => g.Key.Sequenz).ThenBy(g => g.Key.Datum).ToList();

    public static byte[] Erzeugen(SepaDatei d)
    {
        ArgumentNullException.ThrowIfNull(d);
        var sammler = Sammler(d.Lastschriften);
        var gruppe = E("GrpHdr",
            E("MsgId", Sepa.Transliterieren(d.MsgId, MaxId)),
            E("CreDtTm", d.Erstellt.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture)),
            E("NbOfTxs", d.Lastschriften.Count.ToString(CultureInfo.InvariantCulture)),
            E("CtrlSum", Betrag(d.Lastschriften.Sum(l => l.Betrag))),
            E("InitgPty", E("Nm", Sepa.Transliterieren(d.GlaeubigerName, MaxName))));

        var n = 0;
        var pmtInf = sammler.Select(s => E("PmtInf",
            E("PmtInfId", Sepa.Transliterieren($"{d.MsgId}-{++n}", MaxId)),
            E("PmtMtd", "DD"),
            E("NbOfTxs", s.Count().ToString(CultureInfo.InvariantCulture)),
            E("CtrlSum", Betrag(s.Sum(l => l.Betrag))),
            E("PmtTpInf", E("SvcLvl", E("Cd", "SEPA")), E("LclInstrm", E("Cd", "CORE")), E("SeqTp", s.Key.Sequenz.ToString())),
            E("ReqdColltnDt", Tag(s.Key.Datum)),
            E("Cdtr", E("Nm", Sepa.Transliterieren(d.GlaeubigerName, MaxName))),
            E("CdtrAcct", E("Id", E("IBAN", Sepa.Normalisieren(d.GlaeubigerIban)))),
            Institut("CdtrAgt", d.GlaeubigerBic),
            E("ChrgBr", "SLEV"),
            E("CdtrSchmeId", E("Id", E("PrvtId", E("Othr", E("Id", Sepa.Normalisieren(d.GlaeubigerId)), E("SchmeNm", E("Prtry", "SEPA")))))),
            s.Select(l => E("DrctDbtTxInf",
                E("PmtId", E("EndToEndId", Sepa.Transliterieren(l.EndToEndId, MaxId))),
                E("InstdAmt", new XAttribute("Ccy", "EUR"), Betrag(l.Betrag)),
                E("DrctDbtTx", E("MndtRltdInf",
                    E("MndtId", Sepa.Transliterieren(l.Mandatsreferenz, MaxId)),
                    E("DtOfSgntr", Tag(l.MandatUnterschrieben)),
                    E("AmdmntInd", "false"))),
                Institut("DbtrAgt", l.Bic),
                E("Dbtr", E("Nm", Sepa.Transliterieren(l.Kontoinhaber, MaxName))),
                E("DbtrAcct", E("Id", E("IBAN", Sepa.Normalisieren(l.Iban)))),
                E("RmtInf", E("Ustrd", Sepa.Transliterieren(l.Verwendungszweck, MaxVerwendungszweck))))))).ToList();

        var doc = new XDocument(new XDeclaration("1.0", "UTF-8", null),
            new XElement(Ns + "Document", new XAttribute(XNamespace.Xmlns + "xsi", "http://www.w3.org/2001/XMLSchema-instance"),
                E("CstmrDrctDbtInitn", gruppe, pmtInf)));
        using var ms = new MemoryStream();
        using (var w = System.Xml.XmlWriter.Create(ms, new System.Xml.XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true }))
        {
            doc.Save(w);
        }

        return ms.ToArray();
    }
}

public static partial class Sepa
{
    /// <summary>
    /// Text in den SEPA-Zeichensatz (a–z, A–Z, 0–9, Leerzeichen und <c>/ - ? : ( ) . , ' +</c>) bringen: Umlaute ausschreiben (ä → ae, ß → ss),
    /// Akzente entfernen, Anführungszeichen weglassen, &amp; → +, sonstige Zeichen → Leerzeichen; Leerraum zusammenfassen und auf
    /// <paramref name="max"/> Zeichen kürzen.
    /// </summary>
    public static string Transliterieren(string? text, int max = int.MaxValue)
    {
        var sb = new StringBuilder();
        foreach (var c in text ?? "")
        {
            switch (c)
            {
                case 'ä': sb.Append("ae"); break;
                case 'ö': sb.Append("oe"); break;
                case 'ü': sb.Append("ue"); break;
                case 'Ä': sb.Append("Ae"); break;
                case 'Ö': sb.Append("Oe"); break;
                case 'Ü': sb.Append("Ue"); break;
                case 'ß': sb.Append("ss"); break;
                case '&': sb.Append('+'); break;
                case '"' or '»' or '«' or '„' or '“' or '”' or '‚' or '‘' or '`' or '´': break;
                case '’': sb.Append('\''); break;
                case '–' or '—': sb.Append('-'); break;
                default:
                    if (Erlaubt(c))
                    {
                        sb.Append(c);
                        break;
                    }

                    // Akzente abtrennen (é → e), sonst Leerzeichen.
                    var basis = c.ToString().Normalize(NormalizationForm.FormD).Where(Erlaubt).ToArray();
                    sb.Append(basis.Length > 0 ? new string(basis) : " ");
                    break;
            }
        }

        var t = string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return t.Length > max ? t[..max].TrimEnd() : t;
    }

    /// <summary>Zeichen des SEPA-Basiszeichensatzes.</summary>
    public static bool Erlaubt(char c) => c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9')
        or ' ' or '/' or '-' or '?' or ':' or '(' or ')' or '.' or ',' or '\'' or '+';

    /// <summary>TARGET2-Feiertag oder Wochenende (kein Bankarbeitstag für SEPA-Lastschriften).</summary>
    public static bool Bankarbeitstag(DateOnly d)
    {
        if (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
        {
            return false;
        }

        var ostern = Ostersonntag(d.Year);
        return !((d.Month == 1 && d.Day == 1) || (d.Month == 5 && d.Day == 1) || (d.Month == 12 && d.Day is 25 or 26)
            || d == ostern.AddDays(-2) || d == ostern.AddDays(1));
    }

    /// <summary>Frühester Einzugstag einer heute eingereichten Basislastschrift: der übernächste Bankarbeitstag (D-1 plus Einreichungstag).</summary>
    public static DateOnly FruehesterEinzug(DateOnly heute)
    {
        var d = heute;
        for (var n = 0; n < 2;)
        {
            d = d.AddDays(1);
            if (Bankarbeitstag(d))
            {
                n++;
            }
        }

        return d;
    }

    /// <summary>Ostersonntag (gregorianisch, Gauß/Meeus).</summary>
    public static DateOnly Ostersonntag(int jahr)
    {
        int a = jahr % 19, b = jahr / 100, c = jahr % 100, d = b / 4, e = b % 4, f = (b + 8) / 25, g = (b - f + 1) / 3;
        int h = ((19 * a) + b - d - g + 15) % 30, i = c / 4, k = c % 4, l = (32 + (2 * e) + (2 * i) - h - k) % 7, m = (a + (11 * h) + (22 * l)) / 451;
        var monat = (h + l - (7 * m) + 114) / 31;
        var tag = ((h + l - (7 * m) + 114) % 31) + 1;
        return new DateOnly(jahr, monat, tag);
    }

    /// <summary>
    /// Text des SEPA-Lastschriftmandats (Standardwortlaut der Deutschen Kreditwirtschaft) mit Gläubiger, Gläubiger-ID und Mandatsreferenz;
    /// wird dem Mitglied bei der Online-Erteilung angezeigt und mit dem Mandat gespeichert.
    /// </summary>
    public static string MandatText(string glaeubiger, string glaeubigerId, string mandatsreferenz) =>
        $"""
        SEPA-Lastschriftmandat (wiederkehrende Zahlungen)

        Zahlungsempfänger: {glaeubiger}
        Gläubiger-Identifikationsnummer: {glaeubigerId}
        Mandatsreferenz: {mandatsreferenz}

        Ich ermächtige den Zahlungsempfänger {glaeubiger}, Zahlungen von meinem Konto mittels Lastschrift einzuziehen. Zugleich weise ich mein Kreditinstitut an, die vom Zahlungsempfänger {glaeubiger} auf mein Konto gezogenen Lastschriften einzulösen.

        Hinweis: Ich kann innerhalb von acht Wochen, beginnend mit dem Belastungsdatum, die Erstattung des belasteten Betrages verlangen. Es gelten dabei die mit meinem Kreditinstitut vereinbarten Bedingungen.

        Die Frist für die Vorabankündigung (Pre-Notification) wird auf {Lastschriftmandat.MindestVorlaufTage} Tage verkürzt. Die Ankündigung erfolgt mit der Rechnung.
        """;
}
