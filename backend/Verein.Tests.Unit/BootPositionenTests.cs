using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Boote;
using Verein.Core.Hafen;
using Verein.Core.Mitglieder;
using Verein.Core.Plattform;

namespace Verein.Tests.Unit;

/// <summary>Aufzeichnung per Handy-GPS an Bord und Anzeige von Position und Strecke auf der Karte.</summary>
public class BootPositionenTests
{
    private static readonly System.Text.Json.JsonSerializerOptions Json = new(System.Text.Json.JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    private sealed record Welt(TestApp App, Guid Konto, Guid Boot, Guid Fremd);

    private static async Task<Welt> WeltAsync(AisTracking freigabe)
    {
        var app = new TestApp();
        var konto = await app.KontoAsync();
        var fremd = await app.KontoAsync("f@verein.test", "Fritz");
        var boot = new Boot { Name = "Seestern", Vereinsboot = true, AisTracking = freigabe };
        await app.MitDbAsync(async db =>
        {
            db.Boote.Add(boot);
            db.Mitglieder.Add(new Mitglied { Vorname = "Ada", Nachname = "Admin", Mitgliedsnummer = 1, KontoId = konto, Ort = "Bremen" });
            db.Mitglieder.Add(new Mitglied { Vorname = "Fritz", Nachname = "Fremd", Mitgliedsnummer = 2, KontoId = fremd, Ort = "Bremen" });
            await db.SaveChangesAsync();
        });
        return new Welt(app, konto, boot.Id, fremd);
    }

    private static async Task<string> StartAsync(HttpClient c, Guid boot)
    {
        (await c.PostAsJsonAsync($"/api/boote/{boot}/bord/einsteigen", new { })).EnsureSuccessStatusCode();
        var r = await c.PostAsJsonAsync($"/api/boote/{boot}/position/start", new { });
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<Positionen.StartDto>())!.Schluessel;
    }

    private static Task<HttpResponseMessage> SendenAsync(TestApp app, string schluessel, params object[] punkte)
    {
        var c = app.CreateClient();
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/boote/position/punkte") { Content = JsonContent.Create(new { punkte }) };
        req.Headers.Add(Positionen.SchluesselKopf, schluessel);
        return c.SendAsync(req);
    }

    [Fact]
    public async Task Aufzeichnen_duennt_aus_zaehlt_Strecke_und_endet_mit_dem_Aussteigen()
    {
        var w = await WeltAsync(AisTracking.Privat);
        await using var _ = w.App;
        var c = w.App.Als(w.Konto);
        var schluessel = await StartAsync(c, w.Boot);
        var t = DateTimeOffset.UtcNow.AddMinutes(-2);

        // 0,001° Breite ≈ 111 m; der zweite Punkt liegt 5 m daneben und kurz danach → verworfen; ungenau → verworfen.
        var r = await SendenAsync(w.App, schluessel,
            new { zeit = t, breite = 53.5, laenge = 8.1, genauigkeit = 5 },
            new { zeit = t.AddSeconds(5), breite = 53.50004, laenge = 8.1, genauigkeit = 5 },
            new { zeit = t.AddSeconds(10), breite = 53.501, laenge = 8.1, genauigkeit = 5, fahrt = 2.5, kurs = 0 },
            new { zeit = t.AddSeconds(15), breite = 53.6, laenge = 8.1, genauigkeit = 500 });
        r.EnsureSuccessStatusCode();
        Assert.Equal(2, (await r.Content.ReadFromJsonAsync<Positionen.PunkteDto>())!.Angenommen);
        // Nochmal dasselbe (Antwort verloren): nichts doppelt.
        await SendenAsync(w.App, schluessel, new { zeit = t.AddSeconds(10), breite = 53.501, laenge = 8.1, genauigkeit = 5 });
        Assert.Equal(2, await w.App.MitDbAsync(db => db.BootPositionen.CountAsync()));

        var liste = await c.GetFromJsonAsync<List<Positionen.BootPositionDto>>("/api/boote/positionen?strecke=heute", Json);
        var b = Assert.Single(liste!);
        Assert.True(b.Eigen);
        Assert.InRange(b.GesamtMeter, 105, 118);
        Assert.Equal(53.501, b.Letzte!.Breite);
        Assert.Equal(2, Assert.Single(b.Linie).Count);
        Assert.Equal(["Ada Admin"], b.AnBord);

        // Privat: ein anderes Mitglied sieht das Boot nicht.
        Assert.Empty((await w.App.Als(w.Fremd).GetFromJsonAsync<List<Positionen.BootPositionDto>>("/api/boote/positionen", Json))!);

        (await c.PostAsJsonAsync($"/api/boote/{w.Boot}/bord/aussteigen", new { })).EnsureSuccessStatusCode();
        r = await SendenAsync(w.App, schluessel, new { zeit = DateTimeOffset.UtcNow.AddMinutes(1), breite = 53.51, laenge = 8.1 });
        Assert.Equal(HttpStatusCode.Gone, r.StatusCode);
        Assert.Equal(2, await w.App.MitDbAsync(db => db.BootPositionen.CountAsync()));
    }

    [Fact]
    public async Task Oeffentlich_sehen_alle_Mitglieder()
    {
        var w = await WeltAsync(AisTracking.Oeffentlich);
        await using var _ = w.App;
        var schluessel = await StartAsync(w.App.Als(w.Konto), w.Boot);
        (await SendenAsync(w.App, schluessel, new { zeit = DateTimeOffset.UtcNow, breite = 53.5, laenge = 8.1 })).EnsureSuccessStatusCode();

        var b = Assert.Single((await w.App.Als(w.Fremd).GetFromJsonAsync<List<Positionen.BootPositionDto>>("/api/boote/positionen", Json))!);
        Assert.False(b.Eigen);
        Assert.Empty(b.AnBord);
    }

    [Fact]
    public async Task Ohne_Freigabe_oder_nicht_an_Bord_keine_Aufzeichnung()
    {
        var w = await WeltAsync(AisTracking.Aus);
        await using var _ = w.App;
        var c = w.App.Als(w.Konto);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync($"/api/boote/{w.Boot}/position/start", new { })).StatusCode);
        (await c.PostAsJsonAsync($"/api/boote/{w.Boot}/bord/einsteigen", new { })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync($"/api/boote/{w.Boot}/position/start", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendenAsync(w.App, "falsch", new { zeit = DateTimeOffset.UtcNow, breite = 1, laenge = 1 })).StatusCode);
    }

    [Fact]
    public void Vereinfachen_behaelt_Ecken()
    {
        var p = new List<double[]> { new[] { 53.0, 8.0 }, new[] { 53.0005, 8.0 }, new[] { 53.001, 8.0 }, new[] { 53.001, 8.002 } };
        var v = Geo.Vereinfachen(p, 5);
        Assert.Equal(3, v.Count);
    }
}
