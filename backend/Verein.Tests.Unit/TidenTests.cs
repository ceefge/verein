using Verein.Core.Tiden;

namespace Verein.Tests.Unit;

public class TidenTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Künstliche Tide: M2 120 cm, S2 30 cm, M4 15 cm, K1 10 cm um 500 cm Mittelwasser.</summary>
    private static double Kunst(DateTimeOffset t)
    {
        var h = (t - Start).TotalHours;
        double W(string n) => Harmonik.Geschwindigkeit[n] * Math.PI / 180 * h;
        return 500 + (120 * Math.Cos(W("M2") - 1.0)) + (30 * Math.Cos(W("S2") - 1.6)) + (15 * Math.Cos(W("M4") - 0.4)) + (10 * Math.Cos(W("K1") - 2.2));
    }

    private static List<(DateTimeOffset, double)> Reihe(int tage) =>
        Enumerable.Range(0, tage * 144).Select(i => Start.AddMinutes(10 * i)).Select(t => (t, Kunst(t))).ToList();

    [Fact]
    public void Analyse_findet_kuenstliche_Tide_wieder()
    {
        var m = Harmonik.Analysieren(Reihe(31));
        Assert.Equal(500, m.Z0, 0.5);
        var m2 = m.Tiden.Single(t => t.Name == "M2");
        Assert.Equal(120, Math.Sqrt((m2.A * m2.A) + (m2.B * m2.B)), 0.5);

        // Vorhersage 30 Tage nach Ende der Daten
        var t = Start.AddDays(61).AddHours(5);
        Assert.Equal(Kunst(t), m.Wert(t), 1.0);
    }

    [Fact]
    public void Erkennt_Hoch_und_Niedrigwasser_im_Wechsel()
    {
        var m = Harmonik.Analysieren(Reihe(31));
        var e = m.Ereignisse(Start.AddDays(40), Start.AddDays(41));
        Assert.InRange(e.Count, 3, 5);
        for (var i = 1; i < e.Count; i++)
        {
            Assert.NotEqual(e[i - 1].Art, e[i].Art);
            Assert.InRange((e[i].Zeit - e[i - 1].Zeit).TotalHours, 4.5, 8);
        }

        Assert.All(e.Where(x => x.Art == TideArt.HW), x => Assert.True(x.Cm > 600));
        Assert.All(e.Where(x => x.Art == TideArt.NW), x => Assert.True(x.Cm < 400));
    }

    [Fact]
    public void Kalibrierung_gleicht_festen_Versatz_aus()
    {
        var m = Harmonik.Analysieren(Reihe(31));
        var echt = m.Ereignisse(Start.AddDays(31), Start.AddDays(37));
        // Referenz liegt 15 min später und 20 cm tiefer (HW) bzw. 10 min später (NW)
        var referenz = echt.Select(e => e.Art == TideArt.HW ? e with { Zeit = e.Zeit.AddMinutes(15), Cm = e.Cm - 20 } : e with { Zeit = e.Zeit.AddMinutes(10) })
            .ToList();
        var k = Harmonik.Kalibrieren(m, referenz);
        Assert.Equal(-15, k.HwMinuten, 1.0);
        Assert.Equal(20, k.HwCm, 1.0);
        Assert.Equal(-10, k.NwMinuten, 1.0);

        var kal = (m with { Kalibrierung = k }).Ereignisse(Start.AddDays(31), Start.AddDays(37));
        var hw = kal.First(e => e.Art == TideArt.HW);
        var refHw = referenz.First(e => e.Art == TideArt.HW);
        Assert.InRange(Math.Abs((hw.Zeit - refHw.Zeit).TotalMinutes), 0, 2);
    }

    [Fact]
    public void Raster_mittelt_auf_zehn_Minuten()
    {
        var werte = Enumerable.Range(0, 20).Select(i => (Start.AddMinutes(i), (double)i)).ToList();
        var r = Harmonik.Raster(werte, TimeSpan.FromMinutes(10));
        Assert.Equal(2, r.Count);
        Assert.Equal(4.5, r[0].Cm, 3);
        Assert.Equal(Start.AddMinutes(5), r[0].Zeit);
    }

    [Theory]
    [InlineData("2025-01-13T22:27:00Z", Mondphase.Vollmond)]
    [InlineData("2025-01-29T12:36:00Z", Mondphase.Neumond)]
    [InlineData("2024-04-08T18:21:00Z", Mondphase.Neumond)] // Sonnenfinsternis
    [InlineData("2025-02-05T08:02:00Z", Mondphase.ErstesViertel)]
    public void Mondphasen_stimmen_auf_wenige_Minuten(string zeit, Mondphase phase)
    {
        var soll = DateTimeOffset.Parse(zeit, System.Globalization.CultureInfo.InvariantCulture);
        var gefunden = Mond.Phasen(soll.AddDays(-2), soll.AddDays(2)).Single(p => p.Phase == phase);
        Assert.InRange(Math.Abs((gefunden.Zeit - soll).TotalMinutes), 0, 10);
    }

    [Theory]
    [InlineData("2026-06-21", "2026-06-21T04:52:00+02:00", "2026-06-21T21:53:00+02:00")]
    [InlineData("2026-12-21", "2026-12-21T08:34:00+01:00", "2026-12-21T15:59:00+01:00")]
    public void Sonne_Hamburg_stimmt_auf_wenige_Minuten(string tag, string auf, string unter)
    {
        var z = Sonne.Zeiten(DateOnly.Parse(tag, System.Globalization.CultureInfo.InvariantCulture), 53.55, 9.99);
        Assert.NotNull(z);
        Assert.InRange(Math.Abs((z.Value.Auf - DateTimeOffset.Parse(auf, System.Globalization.CultureInfo.InvariantCulture)).TotalMinutes), 0, 4);
        Assert.InRange(Math.Abs((z.Value.Unter - DateTimeOffset.Parse(unter, System.Globalization.CultureInfo.InvariantCulture)).TotalMinutes), 0, 4);
    }

    [Fact]
    public void Sonne_Polarnacht_liefert_nichts() =>
        Assert.Null(Sonne.Zeiten(new DateOnly(2026, 12, 21), 78.2, 15.6));
}
