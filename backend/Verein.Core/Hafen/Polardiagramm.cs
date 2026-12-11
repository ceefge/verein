using System.Globalization;
using System.Text;

namespace Verein.Core.Hafen;

/// <summary>
/// Polardiagramm eines Bootes: Bootsgeschwindigkeit (kn) je wahrem Windwinkel (TWA, Grad) und wahrer Windgeschwindigkeit
/// (TWS, kn). Gelesen wird das übliche Tabellenformat der Navigationsprogramme (Expedition, OpenCPN, qtVlm u. a.): erste
/// Zeile die Windgeschwindigkeiten, jede weitere Zeile ein Winkel mit den Geschwindigkeiten. Trennzeichen Semikolon,
/// Tabulator, Leerzeichen oder Komma; mit Semikolon bzw. Tabulator darf das Dezimalkomma stehen.
/// </summary>
public sealed record Polardiagramm(IReadOnlyList<double> Winde, IReadOnlyList<Polardiagramm.Zeile> Zeilen)
{
    public const int MaxText = 20_000;
    public const int MaxWinde = 40;
    public const int MaxZeilen = 90;

    /// <summary>Ein Windwinkel mit der Bootsgeschwindigkeit je Windgeschwindigkeit (<c>null</c> = kein Wert).</summary>
    public sealed record Zeile(double Winkel, IReadOnlyList<double?> Fahrt);

    /// <summary>Tabelle lesen; bei Fehlern <see cref="FormatException"/> mit verständlicher Meldung.</summary>
    public static Polardiagramm Lesen(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > MaxText)
        {
            throw new FormatException($"Die Tabelle ist zu lang (höchstens {MaxText / 1000} 000 Zeichen).");
        }

        var zeilen = text.ReplaceLineEndings("\n").Split('\n')
            .Select(z => z.Trim())
            .Where(z => z.Length > 0 && !z.StartsWith('#') && !z.StartsWith("//", StringComparison.Ordinal))
            .ToList();
        if (zeilen.Count < 2)
        {
            throw new FormatException("Erwartet: eine Kopfzeile mit den Windgeschwindigkeiten und darunter je Windwinkel eine Zeile.");
        }

        var kopf = Zellen(zeilen[0]);
        // Erste Zelle der Kopfzeile ist meist eine Beschriftung (z. B. „TWA\TWS“); bei reinen Zahlen ist sie leer bzw. 0.
        var winde = kopf.Skip(1).Select((z, i) => Zahl(z) ?? throw new FormatException($"Kopfzeile, Spalte {i + 2}: „{z}“ ist keine Windgeschwindigkeit."))
            .ToList();
        if (winde.Count is 0 or > MaxWinde || winde.Any(w => w is <= 0 or > 80) || winde.Zip(winde.Skip(1)).Any(p => p.Second <= p.First))
        {
            throw new FormatException($"Kopfzeile: 1 bis {MaxWinde} aufsteigende Windgeschwindigkeiten in Knoten (über 0 bis 80).");
        }

        var liste = new List<Zeile>();
        foreach (var (z, nr) in zeilen.Skip(1).Select((z, i) => (z, i + 2)))
        {
            var zellen = Zellen(z);
            var winkel = Zahl(zellen[0]);
            if (winkel is not { } w || w is < 0 or > 180)
            {
                throw new FormatException($"Zeile {nr}: „{zellen[0]}“ ist kein Windwinkel (0–180 Grad).");
            }

            if (zellen.Count - 1 > winde.Count)
            {
                throw new FormatException($"Zeile {nr}: mehr Werte als Windgeschwindigkeiten in der Kopfzeile.");
            }

            var fahrt = new double?[winde.Count];
            for (var i = 1; i < zellen.Count; i++)
            {
                if (zellen[i].Length == 0 || zellen[i] == "-")
                {
                    continue;
                }

                var v = Zahl(zellen[i]);
                if (v is not { } f || f is < 0 or > 80)
                {
                    throw new FormatException($"Zeile {nr}, Spalte {i + 1}: „{zellen[i]}“ ist keine Bootsgeschwindigkeit (0–80 kn).");
                }

                // 0 steht in vielen Dateien für „kein Wert“ (z. B. im Wind).
                fahrt[i - 1] = f > 0 ? f : null;
            }

            liste.Add(new Zeile(w, fahrt));
        }

        if (liste.Count > MaxZeilen || liste.Zip(liste.Skip(1)).Any(p => p.Second.Winkel <= p.First.Winkel))
        {
            throw new FormatException($"Höchstens {MaxZeilen} Windwinkel, aufsteigend sortiert.");
        }

        if (liste.All(x => x.Fahrt.All(f => f is null)))
        {
            throw new FormatException("Die Tabelle enthält keine Bootsgeschwindigkeiten.");
        }

        return new Polardiagramm(winde, liste);
    }

    /// <summary>Einheitliche Textform zum Speichern: Semikolon, Punkt als Dezimaltrenner, leere Zelle = kein Wert.</summary>
    public string Text()
    {
        static string F(double d) => d.ToString("0.##", CultureInfo.InvariantCulture);
        var sb = new StringBuilder("TWA/TWS");
        foreach (var w in Winde)
        {
            sb.Append(';').Append(F(w));
        }

        foreach (var z in Zeilen)
        {
            sb.Append('\n').Append(F(z.Winkel));
            foreach (var f in z.Fahrt)
            {
                sb.Append(';').Append(f is { } v ? F(v) : "");
            }
        }

        return sb.ToString();
    }

    private static List<string> Zellen(string zeile)
    {
        char[] trenner = zeile.Contains(';', StringComparison.Ordinal) ? [';']
            : zeile.Contains('\t', StringComparison.Ordinal) ? ['\t']
            : zeile.Contains(' ', StringComparison.Ordinal) ? [' ']
            : [','];
        var opt = trenner[0] == ' ' ? StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries : StringSplitOptions.TrimEntries;
        var zellen = zeile.Split(trenner, opt).ToList();
        // Abschließendes Trennzeichen (z. B. aus Excel) ergibt eine leere letzte Zelle.
        while (zellen.Count > 1 && zellen[^1].Length == 0)
        {
            zellen.RemoveAt(zellen.Count - 1);
        }

        return zellen;
    }

    private static double? Zahl(string s)
    {
        s = s.Trim().Trim('"');
        if (s.Length == 0)
        {
            return null;
        }

        return double.TryParse(s.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d) ? d : null;
    }
}
