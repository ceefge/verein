namespace Verein.Core.Tiden;

/// <summary>
/// Lauf von Mond und Sonne in niedriger Genauigkeit (Astronomical Almanac, „low precision formulae“): Mondlänge auf etwa 0,3°,
/// Meridiandurchgänge des Mondes damit auf wenige Minuten – genug für die Tidennäherung aus dem Mondlauf.
/// </summary>
public static class Mondlauf
{
    /// <summary>Mittlere Dauer zwischen zwei Meridiandurchgängen (oberer/unterer) des Mondes = Periode der Hauptmondtide M2, in Stunden.</summary>
    public const double HalberMondtag = 12.4206012;

    private static readonly DateTimeOffset J2000 = new(2000, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static double Tage(DateTimeOffset t) => (t - J2000).TotalDays;

    private static double Rad(double grad) => grad * Math.PI / 180;

    private static double Grad(double rad) => rad * 180 / Math.PI;

    /// <summary>Auf [0, 360) bringen.</summary>
    public static double Norm(double grad) => ((grad % 360) + 360) % 360;

    /// <summary>Ekliptikale Länge der Sonne (Grad).</summary>
    public static double SonnenLaenge(DateTimeOffset t)
    {
        var d = Tage(t);
        var l = 280.460 + (0.9856474 * d);
        var g = Rad(357.528 + (0.9856003 * d));
        return Norm(l + (1.915 * Math.Sin(g)) + (0.020 * Math.Sin(2 * g)));
    }

    /// <summary>Ekliptikale Länge und Breite des Mondes (Grad).</summary>
    public static (double Laenge, double Breite) MondOrt(DateTimeOffset t)
    {
        var d = Tage(t);
        var l0 = 218.316 + (13.176396 * d);
        var m = Rad(134.963 + (13.064993 * d));
        var f = Rad(93.272 + (13.229350 * d));
        var dd = Rad(297.850 + (12.190749 * d));
        var ms = Rad(357.529 + (0.985600 * d));
        var laenge = l0 + (6.289 * Math.Sin(m)) + (1.274 * Math.Sin((2 * dd) - m)) + (0.658 * Math.Sin(2 * dd)) + (0.214 * Math.Sin(2 * m))
                     - (0.186 * Math.Sin(ms)) - (0.114 * Math.Sin(2 * f));
        var breite = (5.128 * Math.Sin(f)) + (0.281 * Math.Sin(m + f)) + (0.278 * Math.Sin(m - f)) + (0.173 * Math.Sin((2 * dd) - f));
        return (Norm(laenge), breite);
    }

    /// <summary>Horizontalparallaxe des Mondes (Grad) – Maß für seine Entfernung; Mittel <see cref="MittlereParallaxe"/>.</summary>
    public static double Parallaxe(DateTimeOffset t)
    {
        var d = Tage(t);
        var m = Rad(134.963 + (13.064993 * d));
        var dd = Rad(297.850 + (12.190749 * d));
        return 0.9508 + (0.0518 * Math.Cos(m)) + (0.0095 * Math.Cos(m - (2 * dd))) + (0.0078 * Math.Cos(2 * dd)) + (0.0028 * Math.Cos(2 * m));
    }

    public const double MittlereParallaxe = 0.9507;

    /// <summary>Deklination des Mondes (Grad).</summary>
    public static double Deklination(DateTimeOffset t)
    {
        var (l, b) = MondOrt(t);
        var eps = Rad(23.439 - (0.0000004 * Tage(t)));
        return Grad(Math.Asin((Math.Sin(Rad(b)) * Math.Cos(eps)) + (Math.Cos(Rad(b)) * Math.Sin(eps) * Math.Sin(Rad(l)))));
    }

    /// <summary>Oberer Meridiandurchgang (Mond im Süden) – sonst unterer.</summary>
    public static bool Oberer(DateTimeOffset durchgang, double laenge)
    {
        var h = Stundenwinkel(durchgang, laenge);
        return h < 90 || h > 270;
    }

    /// <summary>Elongation des Mondes (Mondlänge − Sonnenlänge, Grad): 0 Neumond, 90 erstes Viertel, 180 Vollmond.</summary>
    public static double Elongation(DateTimeOffset t) => Norm(MondOrt(t).Laenge - SonnenLaenge(t));

    /// <summary>Stundenwinkel des Mondes für eine geographische Länge (Grad, Ost positiv).</summary>
    public static double Stundenwinkel(DateTimeOffset t, double laenge)
    {
        var d = Tage(t);
        var (l, b) = MondOrt(t);
        var eps = Rad(23.439 - (0.0000004 * d));
        var lr = Rad(l);
        var br = Rad(b);
        var ra = Grad(Math.Atan2((Math.Sin(lr) * Math.Cos(eps)) - (Math.Tan(br) * Math.Sin(eps)), Math.Cos(lr)));
        var gmst = 280.46061837 + (360.98564736629 * d);
        return Norm(gmst + laenge - ra);
    }

    /// <summary>Obere und untere Meridiandurchgänge des Mondes (Stundenwinkel 0° bzw. 180°) im Zeitraum.</summary>
    public static IReadOnlyList<DateTimeOffset> Durchgaenge(DateTimeOffset von, DateTimeOffset bis, double laenge)
    {
        var erg = new List<DateTimeOffset>();
        // Der Stundenwinkel wächst um rund 14,49° je Stunde.
        const double gradJeStunde = 360 / (2 * HalberMondtag);
        var t = von;
        while (t < bis)
        {
            var naechster = t;
            for (var i = 0; i < 4; i++)
            {
                var rest = 180 - (Stundenwinkel(naechster, laenge) % 180);
                if (rest > 179.999)
                {
                    rest = 0;
                }

                if (i == 0 && rest < 1e-3)
                {
                    rest = 180;
                }

                naechster = i == 0 ? t.AddHours(rest / gradJeStunde) : naechster.AddHours(Korrektur(Stundenwinkel(naechster, laenge)) / gradJeStunde);
            }

            if (naechster >= bis)
            {
                break;
            }

            if (naechster >= von)
            {
                erg.Add(naechster);
            }

            t = naechster.AddHours(1);
        }

        return erg;
    }

    /// <summary>Abstand zum nächsten Vielfachen von 180° (vorzeichenbehaftet, Grad).</summary>
    private static double Korrektur(double stundenwinkel)
    {
        var r = stundenwinkel % 180;
        return r > 90 ? 180 - r : -r;
    }
}
