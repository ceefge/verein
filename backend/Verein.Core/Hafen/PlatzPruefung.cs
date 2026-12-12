using System.Globalization;

namespace Verein.Core.Hafen;

public enum Schwere
{
    Warnung,
    Fehler,
}

public sealed record Befund(Schwere Schwere, string Text);

/// <summary>
/// Passt das Boot auf den Platz (Architektur 5.3)? Fehler verhindern die Vergabe; Warnungen kann der Hafenwart mit
/// Begründung übergehen.
/// </summary>
public static class PlatzPruefung
{
    /// <summary>Spielraum, bis zu dem ein Maß nur eine Warnung ist (5 %).</summary>
    public const decimal Toleranz = 0.05m;

    /// <summary>Wasser unter dem Kiel bei mittlerem Niedrigwasser.</summary>
    public const decimal MinFlottWasser = 0.2m;

    public static IReadOnlyList<Befund> Pruefe(Platz platz, Boot boot, IEnumerable<Belegung> andereBelegungen, DateOnly von, DateOnly? bis)
    {
        ArgumentNullException.ThrowIfNull(platz);
        ArgumentNullException.ThrowIfNull(boot);
        ArgumentNullException.ThrowIfNull(andereBelegungen);
        var befunde = new List<Befund>();

        if (bis is { } b && b < von)
        {
            befunde.Add(new Befund(Schwere.Fehler, "Das Ende liegt vor dem Beginn."));
        }

        if (platz.Gesperrt)
        {
            befunde.Add(new Befund(Schwere.Fehler, "Der Platz ist gesperrt."));
        }

        Mass(befunde, "Länge", boot.Laenge, platz.MaxLaenge);
        Mass(befunde, "Breite", boot.Breite, platz.MaxBreite);

        if (platz.Wassertiefe is { } tiefe)
        {
            if (platz.FaelltTrocken && boot.Kiel)
            {
                befunde.Add(new Befund(Schwere.Warnung, "Das Boot sollte nicht trockenfallen, der Platz fällt trocken."));
            }
            else if (!platz.FaelltTrocken && boot.Tiefgang + MinFlottWasser > tiefe)
            {
                befunde.Add(new Befund(boot.Tiefgang > tiefe ? Schwere.Fehler : Schwere.Warnung,
                    $"Tiefgang {M(boot.Tiefgang)} bei {M(tiefe)} Wassertiefe (MNW)."));
            }
        }

        if (andereBelegungen.Any(x => x.Ueberschneidet(von, bis)))
        {
            befunde.Add(new Befund(Schwere.Fehler, "Der Platz ist im Zeitraum bereits belegt."));
        }

        return befunde;
    }

    private static void Mass(List<Befund> befunde, string name, decimal boot, decimal platz)
    {
        if (platz <= 0 || boot <= platz)
        {
            return;
        }

        befunde.Add(new Befund(boot <= platz * (1 + Toleranz) ? Schwere.Warnung : Schwere.Fehler,
            $"{name} {M(boot)} überschreitet {M(platz)}."));
    }

    private static string M(decimal wert) => wert.ToString("0.00", CultureInfo.GetCultureInfo("de-DE")) + " m";
}
