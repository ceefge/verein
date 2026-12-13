using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Verein.Api.Tiden.Karte;

namespace Verein.Tests.Unit;

public class WindModelleTests
{
    [Fact]
    public void Mischung_braucht_zwei_Modelle()
    {
        Assert.Null(WindModelle.Mischen([(3, (10, 270, 14)), (2, null)]));
    }

    [Fact]
    public void Mischung_gleicher_Werte_ohne_Streuung()
    {
        var w = WindModelle.Mischen([(3, (10.0, 270.0, 14.0)), (1, (10.0, 270.0, 14.0))])!;
        Assert.Equal(19, w.Kn);       // 10 m/s ≈ 19,4 kn
        Assert.Equal(270, w.Grad);
        Assert.Equal(0, w.StreuungKn);
        Assert.Equal(0, w.StreuungGrad);
        Assert.Equal(2, w.Modelle);
        Assert.Equal(27, w.BoeKn);
    }

    [Fact]
    public void Mischung_gewichtet_und_Richtung_ueber_Vektoren()
    {
        // 350° und 10°: Mittel ist Nord (0°), nicht 180°.
        var w = WindModelle.Mischen([(1, (8.0, 350.0, null)), (1, (8.0, 10.0, null))])!;
        Assert.True(w.Grad is <= 1 or >= 359, $"Richtung {w.Grad}");
        Assert.InRange(w.StreuungGrad!.Value, 5, 15);
        Assert.Null(w.BoeKn);

        // Gewichte: 3 × 10 m/s und 1 × 2 m/s → 8 m/s ≈ 16 kn, Streuung ≈ 3,5 m/s ≈ 6,7 kn.
        var g = WindModelle.Mischen([(3, (10.0, 200.0, null)), (1, (2.0, 200.0, null))])!;
        Assert.Equal(16, g.Kn);
        Assert.InRange(g.StreuungKn!.Value, 6.0, 7.5);
    }

    [Fact]
    public void Gegenwind_der_Modelle_gibt_grosse_Richtungsstreuung()
    {
        var w = WindModelle.Mischen([(1, (6.0, 90.0, null)), (1, (6.0, 270.0, null))])!;
        Assert.True(w.StreuungGrad >= 70, $"Streuung {w.StreuungGrad}");
    }

    [Fact]
    public void Antwort_mit_mehreren_Modellen_lesen()
    {
        const string json = """
            [{"latitude":54.19,"longitude":7.81,"hourly":{"time":["2026-12-13T20:00","2026-12-13T21:00"],
              "wind_speed_10m_icon_d2":[8.0,9.0],"wind_direction_10m_icon_d2":[250,260],"wind_gusts_10m_icon_d2":[12.0,null],
              "wind_speed_10m_gfs_seamless":[null,7.5],"wind_direction_10m_gfs_seamless":[null,-10]}},
             {"latitude":55.3,"longitude":13.5,"hourly":{"time":["2026-12-13T20:00"],"wind_speed_10m_icon_d2":[null],"wind_direction_10m_icon_d2":[null]}}]
            """;
        var erg = WindModelle.Lesen(json).ToDictionary(x => x.Id, x => x.Reihen);
        Assert.Single(erg["icon_d2"]);
        var d2 = erg["icon_d2"][0];
        Assert.Equal(2, d2.Werte.Count);
        Assert.Equal(new DateTimeOffset(2026, 12, 13, 20, 0, 0, TimeSpan.Zero), d2.Werte[0].Zeit);
        Assert.Equal(12.0, d2.Werte[0].BoeMs);
        Assert.Null(d2.Werte[1].BoeMs);
        var gfs = Assert.Single(erg["gfs_seamless"]);
        Assert.Equal(350, Assert.Single(gfs.Werte).Grad);
        Assert.Empty(erg["ecmwf_ifs025"]);
    }

    [Fact]
    public void Abfrage_alle_Modelle_und_Stunden()
    {
        var url = WindModelle.AbfrageUrl([(54.2, 7.8), (55.3, 13.5)], 52);
        Assert.Contains("latitude=54.2,55.3", url, StringComparison.Ordinal);
        Assert.Contains("forecast_hours=52", url, StringComparison.Ordinal);
        Assert.Contains("models=icon_d2,", url, StringComparison.Ordinal);
        Assert.Contains("meteofrance_arpege_europe", url, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Quellen_mit_Prognoseangaben_und_unbekannte_Quelle()
    {
        await using var app = new TestApp();
        var konto = await app.KontoAsync("wind@test.local", "Wind");
        using var c = app.Als(konto);
        var quellen = await c.GetFromJsonAsync<List<WindModelle.WindQuelleDto>>(new Uri("/api/tiden/karte/wind/quellen", UriKind.Relative));
        Assert.NotNull(quellen);
        Assert.Equal(WindModelle.Stationen, quellen![0].Id);
        Assert.Equal(WindModelle.Mischung, quellen[^1].Id);
        Assert.Equal(WindModelle.Modelle.Count + 2, quellen.Count);
        Assert.All(quellen, q => Assert.False(string.IsNullOrWhiteSpace(q.Prognose)));
        var res = await c.GetAsync(new Uri("/api/tiden/karte/wind/modell/gibtsnicht", UriKind.Relative));
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }
}
