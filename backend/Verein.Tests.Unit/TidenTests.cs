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

    [Fact]
    public void Mondlauf_Elongation_passt_zu_den_Mondphasen()
    {
        foreach (var (phase, zeit) in Mond.Phasen(Start, Start.AddDays(60)))
        {
            var soll = phase switch { Mondphase.Neumond => 0, Mondphase.ErstesViertel => 90, Mondphase.Vollmond => 180, _ => 270 };
            var abw = Math.Abs(((Mondlauf.Elongation(zeit) - soll + 540) % 360) - 180);
            Assert.True(abw < 1.5, $"{phase} {zeit:u}: {abw:0.00}°");
        }
    }

    [Fact]
    public void Mondlauf_Durchgaenge_im_Abstand_eines_halben_Mondtags_und_bei_Vollmond_um_Mitternacht()
    {
        const double laenge = 8.8;
        var d = Mondlauf.Durchgaenge(Start, Start.AddDays(30), laenge);
        Assert.InRange(d.Count, 57, 59);
        var mittel = (d[^1] - d[0]).TotalHours / (d.Count - 1);
        Assert.InRange(mittel, 12.35, 12.50);
        Assert.All(d.Zip(d.Skip(1)), x => Assert.InRange((x.Second - x.First).TotalHours, 11.9, 13.0));

        // Bei Vollmond steht der Mond um Mitternacht (Ortszeit nach der Sonne) im Süden, mittags unter dem Horizont im Norden.
        var voll = Mond.Phasen(Start, Start.AddDays(30)).First(p => p.Phase == Mondphase.Vollmond).Zeit;
        var naechster = d.MinBy(x => Math.Abs((x - voll).TotalHours));
        var ortszeit = (naechster.UtcDateTime.TimeOfDay.TotalHours + (laenge / 15) + 24) % 12;
        Assert.True(ortszeit < 1 || ortszeit > 11, $"Durchgang {naechster:u}, Ortszeit mod 12 = {ortszeit:0.00} h");
    }

    [Fact]
    public void MondModell_findet_Hafenkonstanten_wieder()
    {
        var soll = new MondModell(8.0, 1.5, 7.8, 0.3, 0.2, 440, 140, 15, 150, 150, -10, 0.30, 2.25, 0, 0);
        var ereignisse = soll.Ereignisse(Start, Start.AddDays(30));
        var ist = MondModell.Anpassen(ereignisse, 8.0);
        Assert.NotNull(ist);
        Assert.InRange(ist.IntervallHw, 1.5 - 0.05, 1.5 + 0.05);
        Assert.InRange(ist.IntervallNw, 7.8 - 0.05, 7.8 + 0.05);
        Assert.InRange(ist.Verhaeltnis, 0.28, 0.32);
        Assert.InRange(ist.AlterTage, 2.0, 2.5);

        // Vorhersage für den Folgemonat: Zeiten auf wenige Minuten, Höhen auf wenige Zentimeter.
        var vor = ist.Ereignisse(Start.AddDays(30), Start.AddDays(60));
        var ref2 = soll.Ereignisse(Start.AddDays(30), Start.AddDays(60));
        Assert.Equal(ref2.Count, vor.Count);
        Assert.All(vor.Zip(ref2), x =>
        {
            Assert.Equal(x.Second.Art, x.First.Art);
            Assert.InRange(Math.Abs((x.First.Zeit - x.Second.Zeit).TotalMinutes), 0, 6);
            Assert.InRange(Math.Abs(x.First.Cm - x.Second.Cm), 0, 5);
        });
    }

    [Fact]
    public void MondModell_mit_wenigen_Tagen_nimmt_uebliche_Ungleichheit()
    {
        var soll = new MondModell(7.5, 0.8, 7.1, 0, 0, 370, 120, 0, 120, 130, 0, 0.22, 1.75, 0, 0);
        var ist = MondModell.Anpassen(soll.Ereignisse(Start, Start.AddDays(6)), 7.5);
        Assert.NotNull(ist);
        Assert.Equal(MondModell.StandardVerhaeltnis, ist.Verhaeltnis);
        Assert.Equal(MondModell.StandardAlterTage, ist.AlterTage);
        Assert.InRange(ist.IntervallHw, 0.8 - 0.25, 0.8 + 0.25);
        Assert.Null(MondModell.Anpassen(soll.Ereignisse(Start, Start.AddDays(1)), 7.5));
    }
}
