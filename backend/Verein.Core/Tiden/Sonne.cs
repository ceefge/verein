namespace Verein.Core.Tiden;

/// <summary>Sonnenauf- und -untergang (Sonnenaufgangsgleichung, Refraktion −0,833°; Genauigkeit etwa ±2 Minuten).</summary>
public static class Sonne
{
    private const double Grad = Math.PI / 180;

    /// <summary>Auf- und Untergang am Kalendertag (UTC-Zeitpunkte); null in Polartag oder -nacht.</summary>
    public static (DateTimeOffset Auf, DateTimeOffset Unter)? Zeiten(DateOnly tag, double breite, double laenge)
    {
        var n = tag.DayNumber - new DateOnly(2000, 1, 1).DayNumber + 0.0008;
        var mittag = n - laenge / 360;
        var m = Norm(357.5291 + 0.98560028 * mittag);
        var c = 1.9148 * Sin(m) + 0.02 * Sin(2 * m) + 0.0003 * Sin(3 * m);
        var lambda = Norm(m + c + 180 + 102.9372);
        var transit = 2451545.0 + mittag + 0.0053 * Sin(m) - 0.0069 * Sin(2 * lambda);
        var sinDelta = Sin(lambda) * Sin(23.4397);
        var cosDelta = Math.Sqrt(1 - sinDelta * sinDelta);
        var cosOmega = (Sin(-0.833) - Sin(breite) * sinDelta) / (Math.Cos(breite * Grad) * cosDelta);
        if (cosOmega is < -1 or > 1)
        {
            return null;
        }

        var omega = Math.Acos(cosOmega) / Grad;
        return (Zeit(transit - omega / 360), Zeit(transit + omega / 360));
    }

    private static double Sin(double grad) => Math.Sin(grad * Grad);

    private static double Norm(double grad) => ((grad % 360) + 360) % 360;

    private static DateTimeOffset Zeit(double jd) =>
        DateTimeOffset.FromUnixTimeMilliseconds((long)Math.Round((jd - 2440587.5) * 86400000));
}
