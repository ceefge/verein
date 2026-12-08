namespace Verein.Core.Tiden;

/// <summary>Hoch- oder Niedrigwasser.</summary>
public enum TideArt
{
    HW,
    NW,
}

/// <summary>Ein Hoch- oder Niedrigwasser mit Höhe über Pegelnull (cm).</summary>
public sealed record TideEreignis(TideArt Art, DateTimeOffset Zeit, double Cm);

/// <summary>Koeffizienten einer Partialtide: Wasserstand += A·cos(ωt) + B·sin(ωt), t in Stunden ab <see cref="HarmonikModell.Bezug"/>.</summary>
public sealed record Partialtide(string Name, double A, double B);

/// <summary>
/// Mittlerer Versatz der eigenen Berechnung gegenüber der amtlichen astronomischen Vorausberechnung des BSH, getrennt für
/// HW und NW (Minuten bzw. cm). Wird von den berechneten Ereignissen abgezogen.
/// </summary>
public sealed record Kalibrierung(double HwMinuten, double HwCm, double NwMinuten, double NwCm, int Anzahl)
{
    public static readonly Kalibrierung Keine = new(0, 0, 0, 0, 0);
}

/// <summary>Harmonisches Tidemodell eines Pegels.</summary>
public sealed record HarmonikModell(DateTimeOffset Bezug, double Z0, IReadOnlyList<Partialtide> Tiden, Kalibrierung Kalibrierung)
{
    /// <summary>Wasserstand über Pegelnull (cm) ohne Kalibrierung.</summary>
    public double Wert(DateTimeOffset t)
    {
        var h = (t - Bezug).TotalHours;
        var y = Z0;
        foreach (var p in Tiden)
        {
            var w = Harmonik.Winkel(p.Name, h);
            y += (p.A * Math.Cos(w)) + (p.B * Math.Sin(w));
        }

        return y;
    }

    /// <summary>Hoch- und Niedrigwasser im Zeitraum, mit Kalibrierung.</summary>
    public IReadOnlyList<TideEreignis> Ereignisse(DateTimeOffset von, DateTimeOffset bis)
    {
        var roh = Harmonik.Extreme(Wert, von.AddHours(-2), bis.AddHours(2));
        var k = Kalibrierung;
        return roh
            .Select(e => e.Art == TideArt.HW
                ? e with { Zeit = e.Zeit.AddMinutes(-k.HwMinuten), Cm = e.Cm - k.HwCm }
                : e with { Zeit = e.Zeit.AddMinutes(-k.NwMinuten), Cm = e.Cm - k.NwCm })
            .Where(e => e.Zeit >= von && e.Zeit < bis)
            .ToList();
    }
}

/// <summary>
/// Harmonische Analyse nach der Methode der kleinsten Quadrate (vereinfachter Ansatz ohne Knotenkorrektur – die Werte
/// werden täglich aus den letzten rund 30 Tagen neu bestimmt, die Knotenfaktoren ändern sich in der Zeit kaum).
/// Partialtiden, die sich in 30 Tagen nicht trennen lassen, sind weggelassen bzw. gehen in ihren Nachbarn auf.
/// </summary>
public static class Harmonik
{
    /// <summary>Winkelgeschwindigkeiten in Grad je Stunde.</summary>
    public static readonly IReadOnlyDictionary<string, double> Geschwindigkeit = new Dictionary<string, double>(StringComparer.Ordinal)
    {
        ["M2"] = 28.9841042, ["S2"] = 30.0, ["N2"] = 28.4397295, ["K1"] = 15.0410686, ["O1"] = 13.9430356, ["Q1"] = 13.3986609,
        ["M4"] = 57.9682084, ["MS4"] = 58.9841042, ["MN4"] = 57.4238337, ["M6"] = 86.9523127, ["2MS6"] = 87.9682084,
        ["MK3"] = 44.0251729, ["M3"] = 43.4761563, ["M8"] = 115.9364166, ["MSF"] = 1.0158958, ["S4"] = 60.0,
        ["2MN6"] = 86.407938, ["SN4"] = 58.4397295,
    };

    /// <summary>Satz für rund 30 Tage Daten: Halbtags-, Eintags- und Flachwassertiden (Weser, Elbe, Watt).</summary>
    public static readonly IReadOnlyList<string> Standardsatz =
        ["M2", "S2", "N2", "K1", "O1", "Q1", "M4", "MS4", "MN4", "M6", "2MS6", "MK3", "M3", "M8", "MSF", "S4", "2MN6", "SN4"];

    /// <summary>Mindestens so viele Stunden Daten braucht die Analyse (N2 von M2 trennen: 27,6 Tage).</summary>
    public const double MindestStunden = 28 * 24;

    internal static double Winkel(string name, double stunden) => Geschwindigkeit[name] * Math.PI / 180 * stunden;

    /// <summary>Modell aus Messwerten (Zeit, cm) bestimmen.</summary>
    public static HarmonikModell Analysieren(IReadOnlyList<(DateTimeOffset Zeit, double Cm)> werte, IReadOnlyList<string>? satz = null)
    {
        ArgumentNullException.ThrowIfNull(werte);
        satz ??= Standardsatz;
        if (werte.Count < 100)
        {
            throw new ArgumentException("Zu wenige Messwerte für eine harmonische Analyse.", nameof(werte));
        }

        var bezug = werte[0].Zeit;
        var n = 1 + (2 * satz.Count);
        var ata = new double[n, n];
        var atb = new double[n];
        var zeile = new double[n];
        foreach (var (zeit, cm) in werte)
        {
            var h = (zeit - bezug).TotalHours;
            zeile[0] = 1;
            for (var i = 0; i < satz.Count; i++)
            {
                var w = Winkel(satz[i], h);
                zeile[1 + (2 * i)] = Math.Cos(w);
                zeile[2 + (2 * i)] = Math.Sin(w);
            }

            for (var r = 0; r < n; r++)
            {
                atb[r] += zeile[r] * cm;
                for (var c = r; c < n; c++)
                {
                    ata[r, c] += zeile[r] * zeile[c];
                }
            }
        }

        for (var r = 0; r < n; r++)
        {
            for (var c = 0; c < r; c++)
            {
                ata[r, c] = ata[c, r];
            }

            ata[r, r] += 1e-6 * werte.Count; // minimale Dämpfung gegen schlecht bestimmte Paare
        }

        var x = Loesen(ata, atb);
        var tiden = satz.Select((name, i) => new Partialtide(name, x[1 + (2 * i)], x[2 + (2 * i)])).ToList();
        return new HarmonikModell(bezug, x[0], tiden, Kalibrierung.Keine);
    }

    /// <summary>Gauß-Elimination mit Spaltenpivotsuche.</summary>
    private static double[] Loesen(double[,] a, double[] b)
    {
        var n = b.Length;
        var m = (double[,])a.Clone();
        var v = (double[])b.Clone();
        for (var k = 0; k < n; k++)
        {
            var p = k;
            for (var i = k + 1; i < n; i++)
            {
                if (Math.Abs(m[i, k]) > Math.Abs(m[p, k]))
                {
                    p = i;
                }
            }

            if (p != k)
            {
                for (var j = 0; j < n; j++)
                {
                    (m[k, j], m[p, j]) = (m[p, j], m[k, j]);
                }

                (v[k], v[p]) = (v[p], v[k]);
            }

            for (var i = k + 1; i < n; i++)
            {
                var f = m[i, k] / m[k, k];
                for (var j = k; j < n; j++)
                {
                    m[i, j] -= f * m[k, j];
                }

                v[i] -= f * v[k];
            }
        }

        var x = new double[n];
        for (var i = n - 1; i >= 0; i--)
        {
            var s = v[i];
            for (var j = i + 1; j < n; j++)
            {
                s -= m[i, j] * x[j];
            }

            x[i] = s / m[i, i];
        }

        return x;
    }

    /// <summary>
    /// Hoch- und Niedrigwasser einer Kurve: Extremstellen im Minutenraster, mindestens 3 Stunden auseinander und
    /// abwechselnd HW/NW (Doppelhochwasser in Flussmündungen zählen als ein HW).
    /// </summary>
    public static IReadOnlyList<TideEreignis> Extreme(Func<DateTimeOffset, double> kurve, DateTimeOffset von, DateTimeOffset bis)
    {
        ArgumentNullException.ThrowIfNull(kurve);
        var start = new DateTimeOffset(von.Year, von.Month, von.Day, von.Hour, von.Minute, 0, von.Offset);
        var minuten = (int)Math.Ceiling((bis - start).TotalMinutes);
        if (minuten < 3)
        {
            return [];
        }

        var y = new double[minuten + 1];
        for (var i = 0; i <= minuten; i++)
        {
            y[i] = kurve(start.AddMinutes(i));
        }

        const int Fenster = 90; // ±1,5 h
        var roh = new List<TideEreignis>();
        for (var i = 1; i < minuten; i++)
        {
            var istMax = y[i] >= y[i - 1] && y[i] > y[i + 1];
            var istMin = y[i] <= y[i - 1] && y[i] < y[i + 1];
            if (!istMax && !istMin)
            {
                continue;
            }

            var a = Math.Max(0, i - Fenster);
            var b = Math.Min(minuten, i + Fenster);
            var ok = true;
            for (var j = a; j <= b && ok; j++)
            {
                ok = istMax ? y[j] <= y[i] : y[j] >= y[i];
            }

            if (ok)
            {
                roh.Add(new TideEreignis(istMax ? TideArt.HW : TideArt.NW, start.AddMinutes(i), y[i]));
            }
        }

        // Gleiche Art direkt hintereinander (Doppel-HW, Stauwasser) zusammenfassen: das ausgeprägtere behalten.
        var erg = new List<TideEreignis>();
        foreach (var e in roh)
        {
            if (erg.Count > 0 && (erg[^1].Art == e.Art || (e.Zeit - erg[^1].Zeit).TotalHours < 3))
            {
                var letzt = erg[^1];
                if (letzt.Art == e.Art && (e.Art == TideArt.HW ? e.Cm > letzt.Cm : e.Cm < letzt.Cm))
                {
                    erg[^1] = e;
                }

                continue;
            }

            erg.Add(e);
        }

        return erg;
    }

    /// <summary>
    /// Versatz zwischen Modell und Referenzereignissen (z. B. BSH-Vorausberechnung) bestimmen: je Referenz das nächste
    /// Modellereignis gleicher Art innerhalb von 2 Stunden.
    /// </summary>
    public static Kalibrierung Kalibrieren(HarmonikModell modell, IReadOnlyList<TideEreignis> referenz)
    {
        ArgumentNullException.ThrowIfNull(modell);
        ArgumentNullException.ThrowIfNull(referenz);
        if (referenz.Count == 0)
        {
            return Kalibrierung.Keine;
        }

        var roh = modell with { Kalibrierung = Kalibrierung.Keine };
        var eigene = roh.Ereignisse(referenz.Min(r => r.Zeit).AddHours(-3), referenz.Max(r => r.Zeit).AddHours(3));
        var hw = new List<(double Min, double Cm)>();
        var nw = new List<(double Min, double Cm)>();
        foreach (var r in referenz)
        {
            var e = eigene.Where(x => x.Art == r.Art && Math.Abs((x.Zeit - r.Zeit).TotalHours) < 2)
                .OrderBy(x => Math.Abs((x.Zeit - r.Zeit).TotalMinutes)).FirstOrDefault();
            if (e is not null)
            {
                (r.Art == TideArt.HW ? hw : nw).Add(((e.Zeit - r.Zeit).TotalMinutes, e.Cm - r.Cm));
            }
        }

        static double Mittel(List<(double Min, double Cm)> l, Func<(double Min, double Cm), double> f) => l.Count == 0 ? 0 : l.Average(f);
        return new Kalibrierung(Mittel(hw, x => x.Min), Mittel(hw, x => x.Cm), Mittel(nw, x => x.Min), Mittel(nw, x => x.Cm), hw.Count + nw.Count);
    }

    /// <summary>Messwerte auf ein festes Raster mitteln (z. B. Minutenwerte auf 10 Minuten), Lücken bleiben leer.</summary>
    public static IReadOnlyList<(DateTimeOffset Zeit, double Cm)> Raster(IEnumerable<(DateTimeOffset Zeit, double Cm)> werte, TimeSpan schritt)
    {
        ArgumentNullException.ThrowIfNull(werte);
        var t = schritt.Ticks;
        return werte
            .GroupBy(w => w.Zeit.UtcTicks / t)
            .OrderBy(g => g.Key)
            .Select(g => (new DateTimeOffset((g.Key * t) + (t / 2), TimeSpan.Zero), g.Average(x => x.Cm)))
            .ToList();
    }
}
