using Verein.Core.Hafen;

namespace Verein.Tests.Unit;

public class PlatzPruefungTests
{
    private static readonly DateOnly April = new(2027, 4, 1);

    private static Platz Platz(decimal laenge = 10m, decimal breite = 3.5m, decimal? tiefe = 2.5m, bool trocken = false, bool gesperrt = false) => new()
    {
        Nummer = "1", MaxLaenge = laenge, MaxBreite = breite, Wassertiefe = tiefe, FaelltTrocken = trocken, Gesperrt = gesperrt,
    };

    private static Boot Boot(decimal laenge = 9.6m, decimal breite = 3.2m, decimal tiefgang = 1.7m, Bootsart art = Bootsart.SegelKiel) => new()
    {
        Name = "Möwe", Laenge = laenge, Breite = breite, Tiefgang = tiefgang, Art = art,
    };

    private static IReadOnlyList<Befund> Pruefe(Platz p, Boot b, params Belegung[] andere) => PlatzPruefung.Pruefe(p, b, andere, April, null);

    [Fact]
    public void Passendes_Boot_ohne_Befund() => Assert.Empty(Pruefe(Platz(), Boot()));

    [Fact]
    public void Knapp_zu_lang_ist_Warnung_deutlich_zu_lang_Fehler()
    {
        Assert.Equal(Schwere.Warnung, Assert.Single(Pruefe(Platz(laenge: 9.3m), Boot(laenge: 9.6m))).Schwere);
        Assert.Equal(Schwere.Fehler, Assert.Single(Pruefe(Platz(laenge: 8m), Boot(laenge: 9.6m))).Schwere);
    }

    [Fact]
    public void Zu_breit_ist_Fehler() =>
        Assert.Equal(Schwere.Fehler, Assert.Single(Pruefe(Platz(breite: 2.8m), Boot(breite: 3.2m))).Schwere);

    [Fact]
    public void Kielboot_auf_trockenfallendem_Platz_ist_Warnung()
    {
        Assert.Contains(Pruefe(Platz(tiefe: 0.8m, trocken: true), Boot()), b => b.Schwere == Schwere.Warnung && b.Text.Contains("trocken", StringComparison.Ordinal));
        Assert.Empty(Pruefe(Platz(tiefe: 0.8m, trocken: true), Boot(laenge: 6.5m, breite: 2m, tiefgang: 0.3m, art: Bootsart.SegelSchwert)));
    }

    [Fact]
    public void Tiefgang_knapp_Warnung_zu_tief_Fehler()
    {
        Assert.Equal(Schwere.Warnung, Assert.Single(Pruefe(Platz(tiefe: 1.8m), Boot(tiefgang: 1.7m))).Schwere);
        Assert.Equal(Schwere.Fehler, Assert.Single(Pruefe(Platz(tiefe: 1.5m), Boot(tiefgang: 1.7m))).Schwere);
    }

    [Fact]
    public void An_Land_zaehlt_der_Tiefgang_nicht() => Assert.Empty(Pruefe(Platz(tiefe: null), Boot(tiefgang: 2.2m)));

    [Fact]
    public void Gesperrter_Platz_ist_Fehler() =>
        Assert.Contains(Pruefe(Platz(gesperrt: true), Boot()), b => b.Schwere == Schwere.Fehler);

    [Fact]
    public void Ueberschneidung_mit_anderer_Belegung()
    {
        var unbefristet = new Belegung { Von = new DateOnly(2020, 4, 1) };
        var beendet = new Belegung { Von = new DateOnly(2020, 4, 1), Bis = new DateOnly(2026, 10, 31) };
        Assert.Contains(Pruefe(Platz(), Boot(), unbefristet), b => b.Schwere == Schwere.Fehler);
        Assert.Empty(Pruefe(Platz(), Boot(), beendet));
    }

    [Fact]
    public void Ende_vor_Beginn_ist_Fehler() =>
        Assert.Contains(PlatzPruefung.Pruefe(Platz(), Boot(), [], April, April.AddDays(-1)), b => b.Schwere == Schwere.Fehler);
}
