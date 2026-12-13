using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Verein.Api.Tiden.Karte;
using Verein.Core.Plattform;

namespace Verein.Tests.Unit;

/// <summary>Flüsse, Kanäle und Schleusen der Karte: Auswertung der Overpass-Antwort, Vereinfachung, Vereinsangaben.</summary>
public class GewaesserTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private const string Antwort = """
        {"elements":[
          {"type":"way","id":1,"tags":{"waterway":"river","name":"Hunte","CEMT":"Va"},
           "geometry":[{"lat":53.0,"lon":8.2},{"lat":53.00001,"lon":8.21},{"lat":53.0,"lon":8.22},{"lat":53.05,"lon":8.3}]},
          {"type":"way","id":2,"tags":{"waterway":"canal","name":"Küstenkanal","width":"45 m"},
           "geometry":[{"lat":53.1,"lon":7.9},{"lat":53.1,"lon":8.0}]},
          {"type":"way","id":3,"tags":{"waterway":"stream","name":"Graben"},"geometry":[{"lat":53.1,"lon":7.9},{"lat":53.2,"lon":8.0}]},
          {"type":"way","id":10,"tags":{"lock":"yes","lock_name":"Schleuse Oldenburg","name":"Oldenburger Schleuse","vhf":"20","opening_hours":"Mo-Sa 05:00-21:00","phone":"+49 441 503924"},
           "center":{"lat":53.1420,"lon":8.2330}},
          {"type":"way","id":11,"tags":{"seamark:type":"lock_basin","seamark:name":"Schleuse Oldenburg"},"center":{"lat":53.1425,"lon":8.2340}},
          {"type":"way","id":12,"tags":{"lock":"yes","lock_name":"Schleuse Brunsbüttel","name":"Nord-Ostsee-Kanal","vhf":"13"},"center":{"lat":53.89,"lon":9.14}},
          {"type":"node","id":13,"tags":{"seamark:type":"lock_basin"},"lat":54.0,"lon":9.0}
        ]}
        """;

    [Fact]
    public void Lesen_Fluesse_und_Schleusen()
    {
        var (fluesse, schleusen) = Gewaesser.Lesen(Antwort);

        Assert.Equal(["Hunte", "Küstenkanal"], fluesse.Select(f => f.Name));
        var hunte = fluesse[0];
        Assert.Equal(150, hunte.Meter);
        // Der Punkt 1 m neben der Geraden fällt bei der Vereinfachung weg.
        Assert.Equal(6, hunte.P.Length);
        Assert.Equal(45, fluesse[1].Meter);

        Assert.Equal(["Schleuse", "Schleuse Brunsbüttel", "Schleuse Oldenburg"], schleusen.Select(s => s.Name));
        var ol = schleusen.Single(s => s.Name == "Schleuse Oldenburg");
        Assert.Equal(2, ol.Kammern);
        Assert.Equal("20", ol.Ukw);
        Assert.Equal("Mo-Sa 05:00-21:00", ol.Zeiten);
        Assert.Equal("Oldenburger Schleuse", ol.Gewaesser);
        Assert.Equal("schleuse oldenburg@53.14,8.23", ol.Schluessel);
        Assert.Equal("Nord-Ostsee-Kanal", schleusen.Single(s => s.Name == "Schleuse Brunsbüttel").Gewaesser);
    }

    [Fact]
    public void Marinas_lesen()
    {
        const string json = """
            {"elements":[
              {"type":"way","id":20,"tags":{"leisure":"marina","name":"Marina Lesum","capacity":"120","vhf":"69","website":"https://example.org"},"center":{"lat":53.17,"lon":8.68}},
              {"type":"node","id":21,"tags":{"leisure":"marina"},"lat":53.5,"lon":8.1}
            ]}
            """;
        var (_, schleusen, marinas) = Gewaesser.LesenAlles(json);
        Assert.Empty(schleusen);
        Assert.Equal(["Marina", "Marina Lesum"], marinas.Select(m => m.Name));
        var m = marinas[1];
        Assert.Equal(("120", "69", "https://example.org"), (m.Liegeplaetze, m.Ukw, m.Web));
    }

    [Fact]
    public void Flaechen_Ringe_aus_Wegstuecken_und_Mindestgroesse()
    {
        // Becken ~ 1 km × 1 km aus zwei Wegstücken (eins verkehrt herum), dazu ein kleiner Teich (fällt weg) und ein unbenanntes kleines Becken.
        const string json = """
            {"elements":[
              {"type":"relation","id":30,"tags":{"natural":"water","water":"harbour"},"members":[
                {"type":"way","role":"outer","geometry":[{"lat":53.0,"lon":8.0},{"lat":53.0,"lon":8.015},{"lat":53.009,"lon":8.015}]},
                {"type":"way","role":"outer","geometry":[{"lat":53.0,"lon":8.0},{"lat":53.009,"lon":8.0},{"lat":53.009,"lon":8.015}]}
              ]},
              {"type":"way","id":31,"tags":{"natural":"water","water":"lock"},"geometry":[{"lat":53.1,"lon":8.1},{"lat":53.1,"lon":8.1001},{"lat":53.1001,"lon":8.1001},{"lat":53.1,"lon":8.1}]},
              {"type":"way","id":32,"tags":{"natural":"water","water":"basin"},"geometry":[{"lat":53.2,"lon":8.2},{"lat":53.2,"lon":8.201},{"lat":53.201,"lon":8.201},{"lat":53.201,"lon":8.2},{"lat":53.2,"lon":8.2}]}
            ]}
            """;
        var liste = Gewaesser.LesenFlaechen(json);
        var f = Assert.Single(liste);
        var ring = Assert.Single(f.R);
        Assert.Equal(ring[0], ring[^2]);
        Assert.Equal(ring[1], ring[^1]);
        Assert.InRange(Math.Abs(Gewaesser.RingFlaeche([(53.0, 8.0), (53.0, 8.015), (53.009, 8.015), (53.009, 8.0), (53.0, 8.0)])), 990_000, 1_010_000);
    }

    [Theory]
    [InlineData("VIb", 6)]
    [InlineData("Va", 5)]
    [InlineData("IV", 4)]
    [InlineData("x", -1)]
    [InlineData(null, -1)]
    public void Cemt(string? cemt, int rang) => Assert.Equal(rang, Gewaesser.CemtRang(cemt));

    [Theory]
    [InlineData("Graben 2.09", true)]
    [InlineData("Gr. 6.18", true)]
    [InlineData("Doorgraben Ost", true)]
    [InlineData("Dünsener Bach", true)]
    [InlineData("Heidkruger Bäke", true)]
    [InlineData("Wümme", false)]
    [InlineData("Hamme-Oste-Kanal", false)]
    [InlineData("Bachmannfleet", false)]
    [InlineData(null, false)]
    public void Graben_erkennen(string? name, bool graben) => Assert.Equal(graben, Gewaesser.Graben(name));

    [Fact]
    public void Kleine_Fluesse_nach_dem_Zaehler()
    {
        const string json = """
            {"elements":[
              {"type":"way","id":1,"tags":{"waterway":"river","name":"Weser","CEMT":"Vb"},"geometry":[{"lat":53.0,"lon":8.6},{"lat":53.1,"lon":8.5}]},
              {"type":"count","id":0,"tags":{"ways":"2"}},
              {"type":"way","id":2,"tags":{"waterway":"river","name":"Wümme"},"geometry":[{"lat":53.1,"lon":8.8},{"lat":53.15,"lon":8.7}]},
              {"type":"way","id":3,"tags":{"waterway":"canal","name":"Hamme-Oste-Kanal","width":"8"},"geometry":[{"lat":53.4,"lon":9.0},{"lat":53.45,"lon":9.1}]}
            ]}
            """;
        var (fluesse, _, _) = Gewaesser.LesenAlles(json);
        Assert.Equal(3, fluesse.Count);
        Assert.False(fluesse[0].K);
        Assert.Equal(150, fluesse[0].Meter);
        Assert.True(fluesse[1].K);
        Assert.Equal(12, fluesse[1].Meter);
        Assert.True(fluesse[2].K);
        Assert.Equal(8, fluesse[2].Meter);
    }

    [Fact]
    public void Abfrage_enthaelt_Gebiet_und_Schleusen()
    {
        var q = Gewaesser.Abfrage(Gewaesser.Gebiet);
        Assert.Contains("52.9,6.5,55.2,14.5", q, StringComparison.Ordinal);
        Assert.Contains("lock_basin", q, StringComparison.Ordinal);
        Assert.Contains("out tags geom qt;", q, StringComparison.Ordinal);
        Assert.Contains(".rest out count;", q, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Vereinsangaben_pflegen_nur_mit_Recht()
    {
        await using var app = new TestApp();
        var (fluesse, schleusen) = Gewaesser.Lesen(Antwort);
        app.Services.GetRequiredService<Gewaesser>().Setzen(fluesse, schleusen);
        var mitglied = app.Als(await app.KontoAsync("m@verein.test", "Mia Mitglied"));
        var hafen = app.Als(await app.KontoAsync("h@verein.test", "Hanno Hafen"), Rechte.HafenBearbeiten);
        var schluessel = "schleuse oldenburg@53.14,8.23";
        var info = new { schluessel, ukw = "20", zeiten = "Sommer Mo–Sa 5–21 Uhr", hinweis = "Vorher anrufen", quelle = "WSA Weser-Jade-Nordsee", geprueft = "2026-12-01" };

        Assert.Equal(HttpStatusCode.Forbidden, (await mitglied.PutAsJsonAsync("/api/tiden/karte/schleusen", info, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await hafen.PutAsJsonAsync("/api/tiden/karte/schleusen", info, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await hafen.PutAsJsonAsync("/api/tiden/karte/schleusen", info with { schluessel = "gibt es nicht" }, Json)).StatusCode);

        var antwort = await mitglied.GetFromJsonAsync<GewaesserAntwort>("/api/tiden/karte/gewaesser", Json);
        Assert.True(antwort!.Bereit);
        Assert.Equal(2, antwort.Fluesse);
        var ol = antwort.Schleusen.Single(s => s.Schluessel == schluessel);
        Assert.Equal("Vorher anrufen", ol.Verein!.Hinweis);
        Assert.Equal("Hanno Hafen", ol.Verein.Von);
        Assert.Equal(new DateOnly(2026, 12, 1), ol.Verein.Geprueft);

        var linien = await mitglied.GetFromJsonAsync<List<FlussDto>>("/api/tiden/karte/fluesse", Json);
        Assert.Equal(2, linien!.Count);

        // Binnenwasserflächen je Kachel (Zoom 8).
        var flaeche = new FlaecheDto([[53.0, 8.0, 53.0, 8.015, 53.009, 8.015, 53.0, 8.0]]);
        app.Services.GetRequiredService<Gewaesser>().Setzen(fluesse, schleusen, [new MarinaDto("Marina Lesum", 53.17, 8.68, null, null, null, null)], [flaeche]);
        var (kx, ky) = Seezeichen.KachelVon(53.005, 8.007);
        Assert.Single((await mitglied.GetFromJsonAsync<List<FlaecheDto>>($"/api/tiden/karte/flaechen/{kx}/{ky}", Json))!);
        Assert.Empty((await mitglied.GetFromJsonAsync<List<FlaecheDto>>($"/api/tiden/karte/flaechen/{kx + 3}/{ky}", Json))!);
        var mitMarinas = await mitglied.GetFromJsonAsync<GewaesserAntwort>("/api/tiden/karte/gewaesser", Json);
        Assert.Equal("Marina Lesum", Assert.Single(mitMarinas!.Marinas!).Name);
        Assert.NotNull(mitMarinas.FlaechenStand);

        Assert.Equal(HttpStatusCode.NoContent, (await hafen.DeleteAsync($"/api/tiden/karte/schleusen?schluessel={Uri.EscapeDataString(schluessel)}")).StatusCode);
        antwort = await mitglied.GetFromJsonAsync<GewaesserAntwort>("/api/tiden/karte/gewaesser", Json);
        Assert.Null(antwort!.Schleusen.Single(s => s.Schluessel == schluessel).Verein);
    }
}
