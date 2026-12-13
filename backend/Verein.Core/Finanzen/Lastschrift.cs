using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

namespace Verein.Core.Finanzen;

/// <summary>Wie ein Mitglied zahlt bzw. wie eine Rechnung beglichen wird.</summary>
public enum Zahlweg
{
    Ueberweisung,
    Lastschrift,
}

public enum MandatArt
{
    /// <summary>Für wiederkehrende Lastschriften (Standard bei Beiträgen).</summary>
    Wiederkehrend,

    /// <summary>Für genau eine Lastschrift; danach verbraucht.</summary>
    Einmalig,
}

/// <summary>Gespeicherter Status; „abgelaufen“ (36 Monate ungenutzt) wird berechnet, siehe <see cref="Lastschriftmandat.Abgelaufen"/>.</summary>
public enum MandatStatus
{
    Aktiv,
    Widerrufen,

    /// <summary>Vom Mitglied online erteilt, vom Kassenwart noch nicht bestätigt; das bisherige Mandat bleibt bis dahin aktiv.</summary>
    ZuPruefen,

    /// <summary>Online erteilt und vom Kassenwart abgelehnt (mit Grund).</summary>
    Abgelehnt,
}

/// <summary>Wie das Mandat zustande kam.</summary>
public enum MandatQuelle
{
    /// <summary>Unterschriebenes Papier, vom Kassenwart erfasst.</summary>
    Papier,

    /// <summary>Vom Mitglied in der Vereinsverwaltung erteilt (Zeitpunkt, IP und Mandatstext gespeichert).</summary>
    Online,
}

/// <summary>
/// SEPA-Lastschriftmandat (SEPA Core) eines Mitglieds. Ein Mitglied kann über die Zeit mehrere haben (Kontowechsel), höchstens
/// eines ist aktiv. Die IBAN liegt nur verschlüsselt vor (<see cref="IbanGeschuetzt"/>, ASP.NET Core Data Protection); zur
/// Anzeige dient die Maske mit Ländercode und letzten vier Stellen. Mandate werden nicht gelöscht, nur widerrufen.
/// </summary>
public sealed class Lastschriftmandat
{
    public const int MaxMandatsreferenz = 35;
    public const int MaxKontoinhaber = 70;
    public const int MaxNotiz = 500;
    public const int MaxDateiname = 200;
    public const int MaxScanBytes = 10_000_000;
    public const int MaxOnlineText = 3000;

    /// <summary>SEPA-Regel: ein Mandat verfällt, wenn 36 Monate lang keine Lastschrift darauf eingezogen wurde.</summary>
    public const int VerfallMonate = 36;

    /// <summary>Hinweis auf den nahenden Verfall so viele Tage vorher.</summary>
    public const int WarnTage = 90;

    /// <summary>Vorabankündigung (Pre-Notification): Einzug frühestens so viele Tage nach dem Rechnungsdatum.</summary>
    public const int MindestVorlaufTage = 5;

    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid MitgliedId { get; set; }

    public required string Mandatsreferenz { get; set; }

    /// <summary>Datum der Unterschrift.</summary>
    public DateOnly Unterschrieben { get; set; }

    public required string Kontoinhaber { get; set; }

    /// <summary>IBAN verschlüsselt (Data Protection, Zweck <c>Verein.Lastschrift.Iban.v1</c>); nie im Klartext gespeichert oder protokolliert.</summary>
    public required string IbanGeschuetzt { get; set; }

    /// <summary>Anzeige, z. B. <c>DE•• •••• •••• •••• ••30 00</c> (Ländercode und letzte vier Stellen, unverschlüsselt).</summary>
    public required string IbanMaskiert { get; set; }

    /// <summary>Optional; wird nicht aus der IBAN erraten.</summary>
    public string Bic { get; set; } = string.Empty;

    public MandatArt Art { get; set; }

    public MandatStatus Status { get; set; }

    /// <summary>Fälligkeit der ersten Lastschrift auf dieses Mandat.</summary>
    public DateOnly? ErsteNutzung { get; set; }

    /// <summary>Fälligkeit der letzten Lastschrift (wird beim Rechnungsversand gesetzt) – Grundlage für den Verfall.</summary>
    public DateOnly? LetzteNutzung { get; set; }

    public DateOnly? WiderrufenAm { get; set; }

    public string WiderrufNotiz { get; set; } = string.Empty;

    public DateTimeOffset Erstellt { get; set; }

    public Guid? ErstelltVon { get; set; }

    /// <summary>Optional: Scan bzw. Foto des unterschriebenen Mandats (PDF, JPEG, PNG) – wie Kassenbelege in der Datenbank.</summary>
    public byte[]? ScanDaten { get; set; }

    public string? ScanMimeTyp { get; set; }

    public string? ScanDateiname { get; set; }

    public MandatQuelle Quelle { get; set; }

    /// <summary>Online erteilt: Zeitpunkt der Zustimmung.</summary>
    public DateTimeOffset? OnlineErteiltAm { get; set; }

    /// <summary>Online erteilt: IP-Adresse der Anfrage (wie im Protokoll gespeichert, Nachweis der Erteilung).</summary>
    public string? OnlineIp { get; set; }

    /// <summary>Online erteilt: der angezeigte und bestätigte Mandatstext (Nachweis).</summary>
    public string? OnlineText { get; set; }

    /// <summary>Bestätigt bzw. abgelehnt vom Kassenwart.</summary>
    public Guid? GeprueftVon { get; set; }

    public DateTimeOffset? GeprueftAm { get; set; }

    public string Ablehnungsgrund { get; set; } = string.Empty;

    /// <summary>Fälligkeit des ersten gebuchten Einzugs (Lastschriftlauf). Danach heißt die Sequenz RCUR statt FRST.</summary>
    public DateOnly? ErsterEinzug { get; set; }

    public uint Version { get; set; }

    /// <summary>Ab diesem Tag ist das Mandat verfallen (36 Monate nach letzter Nutzung bzw. Unterschrift).</summary>
    public static DateOnly VerfaelltAm(DateOnly unterschrieben, DateOnly? letzteNutzung) =>
        (letzteNutzung is { } l && l > unterschrieben ? l : unterschrieben).AddMonths(VerfallMonate);

    public DateOnly Verfall => VerfaelltAm(Unterschrieben, LetzteNutzung);

    public bool Abgelaufen(DateOnly heute) => heute >= Verfall;

    /// <summary>Einmal-Mandat schon genutzt?</summary>
    public bool Verbraucht => Art == MandatArt.Einmalig && ErsteNutzung is not null;

    /// <summary>Kann für eine (weitere) Lastschrift genutzt werden?</summary>
    public bool Nutzbar(DateOnly heute) => Status == MandatStatus.Aktiv && !Abgelaufen(heute) && !Verbraucht;

    /// <summary>Warum nicht nutzbar (für Meldungen); <c>null</c> = nutzbar.</summary>
    public string? Hinderungsgrund(DateOnly heute) =>
        Status == MandatStatus.Widerrufen ? $"Das Mandat {Mandatsreferenz} ist widerrufen."
        : Status == MandatStatus.ZuPruefen ? $"Das Mandat {Mandatsreferenz} ist noch nicht bestätigt."
        : Status == MandatStatus.Abgelehnt ? $"Das Mandat {Mandatsreferenz} wurde abgelehnt."
        : Abgelaufen(heute) ? $"Das Mandat {Mandatsreferenz} ist verfallen (36 Monate ohne Lastschrift) – bitte ein neues Mandat einholen."
        : Verbraucht ? $"Das Einmal-Mandat {Mandatsreferenz} wurde bereits genutzt."
        : null;
}

/// <summary>Prüfungen und Formate rund um SEPA (IBAN, BIC, Gläubiger-ID, Mandatsreferenz) – ohne Abhängigkeiten, testbar.</summary>
public static partial class Sepa
{
    /// <summary>IBAN-Längen je Land (SEPA-Raum und häufige weitere Länder, Stand ISO 13616 Registry).</summary>
    private static readonly Dictionary<string, int> IbanLaengen = new(StringComparer.Ordinal)
    {
        ["AD"] = 24, ["AT"] = 20, ["BE"] = 16, ["BG"] = 22, ["CH"] = 21, ["CY"] = 28, ["CZ"] = 24, ["DE"] = 22, ["DK"] = 18, ["EE"] = 20,
        ["ES"] = 24, ["FI"] = 18, ["FO"] = 18, ["FR"] = 27, ["GB"] = 22, ["GI"] = 23, ["GL"] = 18, ["GR"] = 27, ["HR"] = 21, ["HU"] = 28,
        ["IE"] = 22, ["IS"] = 26, ["IT"] = 27, ["LI"] = 21, ["LT"] = 20, ["LU"] = 20, ["LV"] = 21, ["MC"] = 27, ["MT"] = 31, ["NL"] = 18,
        ["NO"] = 15, ["PL"] = 28, ["PT"] = 25, ["RO"] = 24, ["SE"] = 24, ["SI"] = 19, ["SK"] = 24, ["SM"] = 27, ["VA"] = 22,
    };

    [GeneratedRegex("^[A-Z]{2}[0-9]{2}[A-Z0-9]+$")]
    private static partial Regex IbanFormat();

    [GeneratedRegex("^[A-Z]{4}[A-Z]{2}[A-Z0-9]{2}([A-Z0-9]{3})?$")]
    private static partial Regex BicFormat();

    /// <summary>Gläubiger-ID: Land, Prüfziffern, Geschäftsbereich (3 Zeichen), nationale Kennung; in Deutschland <c>DEnnZZZ0nnnnnnnnnn</c>.</summary>
    [GeneratedRegex("^[A-Z]{2}[0-9]{2}[A-Z0-9]{3}[A-Z0-9]{1,28}$")]
    private static partial Regex GlaeubigerFormat();

    [GeneratedRegex("^DE[0-9]{2}[A-Z0-9]{3}0[0-9]{10}$")]
    private static partial Regex GlaeubigerDeutschland();

    /// <summary>Erlaubte Zeichen der Mandatsreferenz (SEPA-Zeichensatz, ohne Leerzeichen).</summary>
    [GeneratedRegex(@"^[A-Za-z0-9+?/\-:().,']{1,35}$")]
    private static partial Regex ReferenzFormat();

    /// <summary>Großbuchstaben, ohne Leerzeichen, Bindestriche und Punkte.</summary>
    public static string Normalisieren(string? wert) =>
        new string((wert ?? "").Where(c => !char.IsWhiteSpace(c) && c is not '-' and not '.').ToArray()).ToUpperInvariant();

    /// <summary>Fehlertext oder <c>null</c>, wenn die (normalisierte) IBAN gültig ist: Format, Länge des Landes, Prüfsumme Modulo 97.</summary>
    public static string? IbanFehler(string? iban)
    {
        var i = Normalisieren(iban);
        if (i.Length == 0)
        {
            return "Bitte die IBAN angeben.";
        }

        if (!IbanFormat().IsMatch(i))
        {
            return "Die IBAN beginnt mit dem Ländercode und zwei Prüfziffern und enthält nur Buchstaben und Ziffern.";
        }

        if (!IbanLaengen.TryGetValue(i[..2], out var laenge))
        {
            return $"Ländercode „{i[..2]}“ wird für SEPA-Lastschriften nicht unterstützt.";
        }

        if (i.Length != laenge)
        {
            return $"Eine IBAN aus {i[..2]} hat {laenge} Stellen (eingegeben: {i.Length}).";
        }

        return Mod97(i[4..] + i[..4]) == 1 ? null : "Die Prüfsumme der IBAN stimmt nicht – bitte auf Tippfehler prüfen.";
    }

    public static bool IbanGueltig(string? iban) => IbanFehler(iban) is null;

    /// <summary>IBAN in Vierergruppen (Papierform).</summary>
    public static string IbanFormatieren(string iban)
    {
        var i = Normalisieren(iban);
        var sb = new StringBuilder();
        for (var n = 0; n < i.Length; n++)
        {
            if (n > 0 && n % 4 == 0)
            {
                sb.Append(' ');
            }

            sb.Append(i[n]);
        }

        return sb.ToString();
    }

    /// <summary>Maske für die Anzeige: Ländercode und letzte vier Stellen, Rest „•“, in Vierergruppen (<c>DE•• •••• •••• •••• ••30 00</c>).</summary>
    public static string IbanMaskieren(string iban)
    {
        var i = Normalisieren(iban);
        if (i.Length <= 6)
        {
            return "•••";
        }

        var zeichen = i.Select((c, n) => n < 2 || n >= i.Length - 4 ? c : '•').ToArray();
        return IbanFormatieren(new string(zeichen));
    }

    public static string? BicFehler(string? bic)
    {
        var b = Normalisieren(bic);
        return b.Length == 0 || BicFormat().IsMatch(b) ? null : "Die BIC hat 8 oder 11 Zeichen (z. B. COBADEFFXXX).";
    }

    /// <summary>
    /// Fehlertext oder <c>null</c>: Format (in Deutschland <c>DEnnZZZ0nnnnnnnnnn</c>) und Prüfziffern nach dem IBAN-Verfahren über
    /// die nationale Kennung (ohne Geschäftsbereichskennung) plus Ländercode und „00“.
    /// </summary>
    public static string? GlaeubigerIdFehler(string? id)
    {
        var g = Normalisieren(id);
        if (g.Length == 0)
        {
            return "Es ist keine Gläubiger-Identifikationsnummer hinterlegt.";
        }

        if (!GlaeubigerFormat().IsMatch(g) || g.Length > 35 || (g.StartsWith("DE", StringComparison.Ordinal) && !GlaeubigerDeutschland().IsMatch(g)))
        {
            return "Die Gläubiger-ID hat in Deutschland das Format DEnnZZZ0nnnnnnnnnn (18 Stellen).";
        }

        return Mod97(string.Concat(g.AsSpan(7), g.AsSpan(0, 4))) == 1 ? null : "Die Prüfziffern der Gläubiger-ID stimmen nicht.";
    }

    public static string? MandatsreferenzFehler(string? referenz)
    {
        var r = (referenz ?? "").Trim();
        if (r.Length == 0)
        {
            return "Bitte eine Mandatsreferenz angeben.";
        }

        return ReferenzFormat().IsMatch(r) ? null
            : $"Die Mandatsreferenz hat höchstens {Lastschriftmandat.MaxMandatsreferenz} Zeichen: Buchstaben, Ziffern und + ? / - : ( ) . , ' (keine Leerzeichen, keine Umlaute).";
    }

    /// <summary>Vorschlag für eine neue Mandatsreferenz: Mitgliedsnummer und laufende Nummer, z. B. <c>M1001-02</c>.</summary>
    public static string ReferenzVorschlag(int mitgliedsnummer, int laufend) =>
        string.Create(CultureInfo.InvariantCulture, $"M{mitgliedsnummer}-{laufend:00}");

    /// <summary>Rest modulo 97 einer Zeichenkette aus Ziffern und Buchstaben (A = 10 … Z = 35).</summary>
    private static int Mod97(string s)
    {
        var ziffern = new StringBuilder(s.Length * 2);
        foreach (var c in s)
        {
            ziffern.Append(char.IsDigit(c) ? (c - '0').ToString(CultureInfo.InvariantCulture) : (c - 'A' + 10).ToString(CultureInfo.InvariantCulture));
        }

        return (int)(BigInteger.Parse(ziffern.ToString(), CultureInfo.InvariantCulture) % 97);
    }
}

/// <summary>Was die Rechnung (PDF, Mail) zur Lastschrift ankündigt (Vorabankündigung) – eingefroren mit dem Inhalt.</summary>
public sealed record LastschriftAngaben(string Mandatsreferenz, DateOnly Unterschrieben, string IbanMaskiert, string GlaeubigerId, string Kontoinhaber);
