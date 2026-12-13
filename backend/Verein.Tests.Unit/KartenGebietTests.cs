using Verein.Api.Tiden.Karte;

namespace Verein.Tests.Unit;

public class KartenGebietTests
{
    [Fact]
    public void Revier_reicht_vom_IJsselmeer_bis_Stockholm()
    {
        Assert.True(KartenGebiet.Revier.Enthaelt(52.7, 5.3));   // IJsselmeer
        Assert.True(KartenGebiet.Revier.Enthaelt(59.33, 18.07)); // Stockholm
        Assert.True(KartenGebiet.Revier.Enthaelt(54.18, 7.89));  // Helgoland
    }

    [Fact]
    public void Teile_decken_das_Gebiet_ohne_Luecke()
    {
        var teile = KartenGebiet.Revier.Teile(6, 4).ToList();
        Assert.Equal(6, teile.Count);
        Assert.Equal(KartenGebiet.Revier.West, teile.Min(t => t.West));
        Assert.Equal(KartenGebiet.Revier.Ost, teile.Max(t => t.Ost));
        Assert.Equal(KartenGebiet.Revier.Nord, teile.Max(t => t.Nord));
        Assert.All(teile, t => Assert.True(t.Ost - t.West <= 6 && t.Nord - t.Sued <= 4));
        var flaeche = teile.Sum(t => (t.Ost - t.West) * (t.Nord - t.Sued));
        Assert.Equal((19.5 - 3.5) * (60.0 - 52.2), flaeche, 6);
    }

    [Fact]
    public void Schnitt()
    {
        Assert.Equal(new KartenGebiet(6.5, 52.9, 9.5, 55.2), new KartenGebiet(3.5, 52.2, 9.5, 56.2).Schnitt(Gewaesser.KleinGebiet));
        Assert.Null(new KartenGebiet(15.5, 56.2, 19.5, 60).Schnitt(Gewaesser.KleinGebiet));
    }

    [Fact]
    public void Kleine_Fluesse_nur_im_deutschen_Teil()
    {
        var schweden = Gewaesser.Abfrage(new KartenGebiet(15.5, 56.2, 19.5, 60));
        Assert.DoesNotContain("way[\"waterway\"=\"river\"](", schweden, StringComparison.Ordinal);
        Assert.Contains(".rest out count;", schweden, StringComparison.Ordinal);
        var nord = Gewaesser.Abfrage(new KartenGebiet(3.5, 52.2, 9.5, 56.2));
        Assert.Contains("way[\"waterway\"=\"river\"](52.9,6.5,55.2,9.5)", nord, StringComparison.Ordinal);
    }

    [Fact]
    public void Windpunkte_entlang_breiter_Fluesse()
    {
        // Gerade Linie von 53,0° bis 53,5° Breite (≈ 56 km) bei 8,6° Länge, Punkte alle 0,01°.
        var p = Enumerable.Range(0, 51).SelectMany(i => new[] { 53.0 + (i * 0.01), 8.6 }).ToArray();
        var punkte = WindModelle.FlussPunkte([new FlussDto("Weser", "river", 150, p), new FlussDto("Graben", "canal", 10, p, true)]);
        Assert.InRange(punkte.Count, 5, 6);
        Assert.All(punkte, x => Assert.Equal("Weser", x.Name));
        Assert.Empty(WindModelle.FlussPunkte([new FlussDto("Hamme", "river", 20, p)]));
    }

    [Fact]
    public async Task OpenMeteo_Takt_zaehlt_Punkte_und_Groessen()
    {
        Assert.Equal(100, OpenMeteoTakt.Gewicht(100, 2));
        Assert.Equal(210, OpenMeteoTakt.Gewicht(100, 21), 6);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        await OpenMeteoTakt.WartenAsync(10, CancellationToken.None);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void Seen_nach_Namen_ohne_kleine_Inseln()
    {
        var q = Gewaesser.AbfrageSeen(KartenGebiet.Revier);
        Assert.Contains("IJsselmeer|", q, StringComparison.Ordinal);
        Assert.Contains("Mälaren", q, StringComparison.Ordinal);
        // See 0,1° × 0,1° mit einer großen und einer winzigen Insel.
        const string json = """
            {"elements":[{"type":"relation","tags":{"natural":"water","name":"Testsee"},"members":[
              {"type":"way","role":"outer","geometry":[{"lat":59,"lon":17},{"lat":59,"lon":17.1},{"lat":59.1,"lon":17.1},{"lat":59.1,"lon":17},{"lat":59,"lon":17}]},
              {"type":"way","role":"inner","geometry":[{"lat":59.02,"lon":17.02},{"lat":59.02,"lon":17.05},{"lat":59.05,"lon":17.05},{"lat":59.05,"lon":17.02},{"lat":59.02,"lon":17.02}]},
              {"type":"way","role":"inner","geometry":[{"lat":59.08,"lon":17.08},{"lat":59.08,"lon":17.081},{"lat":59.081,"lon":17.081},{"lat":59.081,"lon":17.08},{"lat":59.08,"lon":17.08}]}
            ]}]}
            """;
        var l = Gewaesser.LesenFlaechen(json, Gewaesser.ToleranzSee, Gewaesser.MinInsel);
        Assert.Single(l);
        Assert.Equal(2, l[0].R.Count);
    }
}
