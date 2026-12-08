namespace Verein.Core.Tiden;

public enum Mondphase
{
    Neumond,
    ErstesViertel,
    Vollmond,
    LetztesViertel,
}

/// <summary>
/// Zeitpunkte der Mondphasen nach J. Meeus, „Astronomical Algorithms“, Kap. 49 (gekürzte periodische Terme,
/// Genauigkeit wenige Minuten – für den Kalender mehr als genug).
/// </summary>
public static class Mond
{
    public static IReadOnlyList<(Mondphase Phase, DateTimeOffset Zeit)> Phasen(DateTimeOffset von, DateTimeOffset bis)
    {
        var erg = new List<(Mondphase, DateTimeOffset)>();
        var jahr = von.UtcDateTime.Year + ((von.UtcDateTime.DayOfYear - 1) / 365.25);
        var k0 = Math.Floor((jahr - 2000) * 12.3685) - 1;
        for (var k = k0; ; k += 0.25)
        {
            var z = Zeitpunkt(k);
            if (z >= bis)
            {
                break;
            }

            if (z >= von)
            {
                var phase = (Mondphase)(int)Math.Round((k - Math.Floor(k)) * 4 % 4);
                erg.Add((phase, z));
            }
        }

        return erg;
    }

    private static double Rad(double grad) => grad * Math.PI / 180;

    /// <summary>k ganzzahlig = Neumond, +0,25 erstes Viertel, +0,5 Vollmond, +0,75 letztes Viertel.</summary>
    private static DateTimeOffset Zeitpunkt(double k)
    {
        var t = k / 1236.85;
        var jde = 2451550.09766 + (29.530588861 * k) + (0.00015437 * t * t) - (0.000000150 * t * t * t) + (0.00000000073 * t * t * t * t);
        var e = 1 - (0.002516 * t) - (0.0000074 * t * t);
        var m = Rad(2.5534 + (29.10535670 * k) - (0.0000014 * t * t));
        var ms = Rad(201.5643 + (385.81693528 * k) + (0.0107582 * t * t));
        var f = Rad(160.7108 + (390.67050284 * k) - (0.0016118 * t * t));
        var om = Rad(124.7746 - (1.56375588 * k) + (0.0020672 * t * t));
        var bruch = k - Math.Floor(k);
        double korr;
        if (bruch < 0.01 || bruch > 0.99 || Math.Abs(bruch - 0.5) < 0.01)
        {
            var voll = Math.Abs(bruch - 0.5) < 0.01;
            korr = voll
                ? (-0.40614 * Math.Sin(ms)) + (0.17302 * e * Math.Sin(m)) + (0.01614 * Math.Sin(2 * ms)) + (0.01043 * Math.Sin(2 * f))
                  + (0.00734 * e * Math.Sin(ms - m)) - (0.00515 * e * Math.Sin(ms + m)) + (0.00209 * e * e * Math.Sin(2 * m))
                  - (0.00111 * Math.Sin(ms - (2 * f))) - (0.00057 * Math.Sin(ms + (2 * f))) + (0.00056 * e * Math.Sin((2 * ms) + m))
                  - (0.00042 * Math.Sin(3 * ms)) + (0.00042 * e * Math.Sin(m + (2 * f))) + (0.00038 * e * Math.Sin(m - (2 * f)))
                  - (0.00024 * e * Math.Sin((2 * ms) - m)) - (0.00017 * Math.Sin(om))
                : (-0.40720 * Math.Sin(ms)) + (0.17241 * e * Math.Sin(m)) + (0.01608 * Math.Sin(2 * ms)) + (0.01039 * Math.Sin(2 * f))
                  + (0.00739 * e * Math.Sin(ms - m)) - (0.00514 * e * Math.Sin(ms + m)) + (0.00208 * e * e * Math.Sin(2 * m))
                  - (0.00111 * Math.Sin(ms - (2 * f))) - (0.00057 * Math.Sin(ms + (2 * f))) + (0.00056 * e * Math.Sin((2 * ms) + m))
                  - (0.00042 * Math.Sin(3 * ms)) + (0.00042 * e * Math.Sin(m + (2 * f))) + (0.00038 * e * Math.Sin(m - (2 * f)))
                  - (0.00024 * e * Math.Sin((2 * ms) - m)) - (0.00017 * Math.Sin(om));
        }
        else
        {
            korr = (-0.62801 * Math.Sin(ms)) + (0.17172 * e * Math.Sin(m)) - (0.01183 * e * Math.Sin(ms + m)) + (0.00862 * Math.Sin(2 * ms))
                   + (0.00804 * Math.Sin(2 * f)) + (0.00454 * e * Math.Sin(ms - m)) + (0.00204 * e * e * Math.Sin(2 * m))
                   - (0.00180 * Math.Sin(ms - (2 * f))) - (0.00070 * Math.Sin(ms + (2 * f))) - (0.00040 * Math.Sin(3 * ms))
                   - (0.00034 * e * Math.Sin((2 * ms) - m)) + (0.00032 * e * Math.Sin(m + (2 * f))) + (0.00032 * e * Math.Sin(m - (2 * f)));
            var w = 0.00306 - (0.00038 * e * Math.Cos(m)) + (0.00026 * Math.Cos(ms)) - (0.00002 * Math.Cos(ms - m))
                    + (0.00002 * Math.Cos(ms + m)) + (0.00002 * Math.Cos(2 * f));
            korr += bruch < 0.5 ? w : -w;
        }

        jde += korr;
        // JDE (Ephemeridenzeit) → UTC: ΔT ≈ 70 s, für die Anzeige vernachlässigbar.
        var tage = jde - 2440587.5;
        return DateTimeOffset.UnixEpoch.AddDays(tage).AddSeconds(-70);
    }
}
