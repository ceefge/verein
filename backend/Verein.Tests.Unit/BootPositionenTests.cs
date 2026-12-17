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
        // Jeder Punkt der Linie trägt seine Zeit (Unix-Sekunden) für die Anzeige beim Antippen.
        Assert.Equal(t.AddSeconds(10).ToUnixTimeSeconds(), b.Linie[0][1][2]);
        Assert.Equal(["Ada Admin"], b.AnBord);

        // Privat: ein anderes Mitglied sieht das Boot nicht.
        Assert.Empty((await w.App.Als(w.Fremd).GetFromJsonAsync<List<Positionen.BootPositionDto>>("/api/boote/positionen", Json))!);

        (await c.PostAsJsonAsync($"/api/boote/{w.Boot}/bord/aussteigen", new { })).EnsureSuccessStatusCode();
        r = await SendenAsync(w.App, schluessel, new { zeit = DateTimeOffset.UtcNow.AddMinutes(1), breite = 53.51, laenge = 8.1 });
        Assert.Equal(HttpStatusCode.Gone, r.StatusCode);
        Assert.Equal(2, await w.App.MitDbAsync(db => db.BootPositionen.CountAsync()));
    }

    [Fact]
    public async Task Liegen_verlaengert_den_Punkt_statt_neue_anzulegen()
    {
        var w = await WeltAsync(AisTracking.Privat);
        await using var _ = w.App;
        var c = w.App.Als(w.Konto);
        var schluessel = await StartAsync(c, w.Boot);
        var t = DateTimeOffset.UtcNow.AddMinutes(-4);

        // 90 s im Hafen (GPS-Zittern bis 8 m), dann 2 Minuten Fahrt über 222 m, dann wieder liegen.
        var r = await SendenAsync(w.App, schluessel,
            new { zeit = t, breite = 53.5, laenge = 8.1, genauigkeit = 8 },
            new { zeit = t.AddSeconds(30), breite = 53.50005, laenge = 8.1, genauigkeit = 8 },
            new { zeit = t.AddSeconds(60), breite = 53.49995, laenge = 8.1001, genauigkeit = 8 },
            new { zeit = t.AddSeconds(90), breite = 53.50007, laenge = 8.1, genauigkeit = 8 },
            new { zeit = t.AddSeconds(150), breite = 53.501, laenge = 8.1, genauigkeit = 5, fahrt = 1.9 },
            new { zeit = t.AddSeconds(210), breite = 53.502, laenge = 8.1, genauigkeit = 5, fahrt = 1.9 },
            new { zeit = t.AddSeconds(230), breite = 53.50201, laenge = 8.1, genauigkeit = 5 });
        r.EnsureSuccessStatusCode();
        Assert.Equal(3, (await r.Content.ReadFromJsonAsync<Positionen.PunkteDto>())!.Angenommen);
        var punkte = await w.App.MitDbAsync(db => db.BootPositionen.OrderBy(p => p.Zeit).ToListAsync());
        Assert.Equal(3, punkte.Count);
        Assert.Equal(t.AddSeconds(90), punkte[0].Bis);
        Assert.Null(punkte[1].Bis);
        Assert.Equal(t.AddSeconds(230), punkte[2].Bis);
        Assert.InRange(punkte.Sum(p => p.Strecke), 215, 230);

        // Nochmal derselbe letzte Punkt (Antwort verloren): ändert nichts.
        await SendenAsync(w.App, schluessel, new { zeit = t.AddSeconds(230), breite = 53.50201, laenge = 8.1, genauigkeit = 5 });
        Assert.Equal(3, await w.App.MitDbAsync(db => db.BootPositionen.CountAsync()));

        // Fahrzeit nur die 2 Minuten unterwegs; „zuletzt gesehen“ ist das Ende der Liegezeit; die Linie behält die Liegepunkte.
        var liste = await c.GetFromJsonAsync<Fahrten.FahrtenDto>($"/api/boote/{w.Boot}/fahrten", Json);
        var f = Assert.Single(liste!.Fahrten);
        Assert.Equal(120, f.Sekunden);
        Assert.Equal(t.AddSeconds(230), f.Ende);
        var b = Assert.Single((await c.GetFromJsonAsync<List<Positionen.BootPositionDto>>("/api/boote/positionen?strecke=heute", Json))!);
        Assert.Equal(t.AddSeconds(230), b.Letzte!.Zeit);
        var linie = Assert.Single(b.Linie);
        Assert.Equal(2, linie.Count); // der Punkt dazwischen liegt auf der Geraden und fällt beim Vereinfachen weg
        Assert.Equal(t.AddSeconds(90).ToUnixTimeSeconds(), linie[0][3]);
        Assert.Equal(t.AddSeconds(230).ToUnixTimeSeconds(), linie[1][3]);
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
    public async Task Fahrt_mit_Logbucheintrag_und_Sicht_fuer_Mitfahrer()
    {
        var w = await WeltAsync(AisTracking.Privat);
        await using var _ = w.App;
        var dritter = await w.App.KontoAsync("g@verein.test", "Gustav");
        var c = w.App.Als(w.Konto);
        var schluessel = await StartAsync(c, w.Boot);
        (await w.App.Als(w.Fremd).PostAsJsonAsync($"/api/boote/{w.Boot}/bord/einsteigen", new { })).EnsureSuccessStatusCode();
        var t = DateTimeOffset.UtcNow.AddMinutes(-3);
        (await SendenAsync(w.App, schluessel,
            new { zeit = t, breite = 53.5, laenge = 8.1, genauigkeit = 5 },
            new { zeit = t.AddSeconds(60), breite = 53.501, laenge = 8.1, genauigkeit = 5, fahrt = 1.9 })).EnsureSuccessStatusCode();

        (await c.PostAsJsonAsync($"/api/boote/{w.Boot}/bord/aussteigen", new { })).EnsureSuccessStatusCode();
        (await w.App.Als(w.Fremd).PostAsJsonAsync($"/api/boote/{w.Boot}/bord/aussteigen", new { })).EnsureSuccessStatusCode();
        var eintrag = await w.App.MitDbAsync(db => db.BootEreignisse.SingleAsync(e => e.MitfahrtId != null));
        Assert.Equal(BootEreignisArt.Logbuch, eintrag.Art);
        Assert.Equal(w.Konto, eintrag.KontoId);
        Assert.StartsWith("📡 Fahrt ", eintrag.Text);
        Assert.Contains("0,1 sm", eintrag.Text);
        Assert.Contains("mit Fritz Fremd", eintrag.Text);

        // Nach dem Aussteigen nachgesendet: Eintrag wird aktualisiert (Fahrzeit jetzt 2 min).
        Assert.Equal(HttpStatusCode.Gone, (await SendenAsync(w.App, schluessel,
            new { zeit = t.AddSeconds(120), breite = 53.502, laenge = 8.1, genauigkeit = 5 })).StatusCode);
        eintrag = await w.App.MitDbAsync(db => db.BootEreignisse.SingleAsync(e => e.MitfahrtId != null));
        Assert.Contains("Fahrzeit 0:02 h", eintrag.Text);

        // Fritz war dabei (nicht Verwalter, Boot nur privat freigegeben): sieht die Fahrt und ihre Linie; Gustav nicht.
        var f = await w.App.Als(w.Fremd).GetFromJsonAsync<Fahrten.FahrtenDto>($"/api/boote/{w.Boot}/fahrten", Json);
        var fahrt = Assert.Single(f!.Fahrten);
        Assert.False(f.Alle);
        Assert.InRange(fahrt.Meter, 215, 230);
        Assert.Equal(120, fahrt.Sekunden);
        Assert.Equal(3.7, fahrt.MaxKn);
        Assert.Equal(["Ada Admin", "Fritz Fremd"], fahrt.AnBord);
        Assert.Equal("Ada Admin", fahrt.Aufgezeichnet);
        var linie = await w.App.Als(w.Fremd).GetFromJsonAsync<List<Positionen.BootPositionDto>>($"/api/boote/positionen?fahrt={fahrt.Id}", Json);
        Assert.InRange(Assert.Single(linie!).StreckeMeter, 215, 230);
        Assert.Empty((await w.App.Als(dritter).GetFromJsonAsync<Fahrten.FahrtenDto>($"/api/boote/{w.Boot}/fahrten", Json))!.Fahrten);
        Assert.Equal(HttpStatusCode.NotFound, (await w.App.Als(dritter).GetAsync($"/api/boote/positionen?fahrt={fahrt.Id}")).StatusCode);

        // Zeitraum ohne diese Fahrt: leer.
        var gestern = DateOnly.FromDateTime(DateTime.Now.AddDays(-2)).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Empty((await c.GetFromJsonAsync<Fahrten.FahrtenDto>($"/api/boote/{w.Boot}/fahrten?von={gestern}&bis={gestern}", Json))!.Fahrten);
    }

    [Fact]
    public void Vereinfachen_behaelt_Ecken()
    {
        var p = new List<double[]> { new[] { 53.0, 8.0 }, new[] { 53.0005, 8.0 }, new[] { 53.001, 8.0 }, new[] { 53.001, 8.002 } };
        var v = Geo.Vereinfachen(p, 5);
        Assert.Equal(3, v.Count);
    }
}
