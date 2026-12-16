using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Verein.Core.Hafen;
using Verein.Core.Plattform;

namespace Verein.Tests.Unit;

/// <summary>Logbucheinträge aus der Warteschlange des Geräts (ohne Netz erfasst, später nachgesendet).</summary>
public class LogbuchOfflineTests
{
    private static async Task<(TestApp App, Guid Konto, Guid Boot)> AppAsync()
    {
        var app = new TestApp();
        var konto = await app.KontoAsync();
        var boot = new Boot { Name = "Seestern", Vereinsboot = true };
        await app.MitDbAsync(async db =>
        {
            db.Boote.Add(boot);
            await db.SaveChangesAsync();
        });
        return (app, konto, boot.Id);
    }

    [Fact]
    public async Task Nachgesendeter_Eintrag_mit_Id_wird_nicht_doppelt_angelegt()
    {
        var (app, konto, boot) = await AppAsync();
        await using var _ = app;
        var c = app.Als(konto, Rechte.BooteBearbeiten);
        var id = Guid.NewGuid();
        var zeit = DateTimeOffset.UtcNow.AddHours(-3);
        var eintrag = new { id, text = "Ankerplatz erreicht", oeffentlich = false, daten = (string?)null, dateiname = (string?)null,
            breite = 53.5, laenge = 8.1, zeit };

        (await c.PostAsJsonAsync($"/api/boote/{boot}/logbuch", eintrag)).EnsureSuccessStatusCode();
        // Antwort ging verloren, das Gerät sendet noch einmal.
        (await c.PostAsJsonAsync($"/api/boote/{boot}/logbuch", eintrag)).EnsureSuccessStatusCode();

        var gespeichert = await app.MitDbAsync(db => db.BootEreignisse.Where(e => e.BootId == boot && e.Art == BootEreignisArt.Logbuch).ToListAsync());
        var e = Assert.Single(gespeichert);
        Assert.Equal(id, e.Id);
        // Zeitpunkt der Eingabe auf dem Gerät, nicht der des Nachsendens.
        Assert.Equal(zeit.ToUnixTimeSeconds(), e.Zeit.ToUnixTimeSeconds());
        Assert.Equal(53.5, e.Breite);
    }

    [Fact]
    public async Task Fremde_Id_wird_abgelehnt()
    {
        var (app, konto, boot) = await AppAsync();
        await using var _ = app;
        var andere = await app.KontoAsync("b@verein.test", "Bea");
        var id = Guid.NewGuid();
        var eintrag = new { id, text = "Eintrag", oeffentlich = true };
        (await app.Als(konto, Rechte.BooteBearbeiten).PostAsJsonAsync($"/api/boote/{boot}/logbuch", eintrag)).EnsureSuccessStatusCode();

        var r = await app.Als(andere, Rechte.BooteBearbeiten).PostAsJsonAsync($"/api/boote/{boot}/logbuch", eintrag);
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        Assert.Equal(1, await app.MitDbAsync(db => db.BootEreignisse.CountAsync(e => e.Art == BootEreignisArt.Logbuch)));
    }

    [Fact]
    public async Task Ohne_Id_wie_bisher()
    {
        var (app, konto, boot) = await AppAsync();
        await using var _ = app;
        var c = app.Als(konto, Rechte.BooteBearbeiten);
        (await c.PostAsJsonAsync($"/api/boote/{boot}/logbuch", new { text = "eins" })).EnsureSuccessStatusCode();
        (await c.PostAsJsonAsync($"/api/boote/{boot}/logbuch", new { text = "eins" })).EnsureSuccessStatusCode();
        Assert.Equal(2, await app.MitDbAsync(db => db.BootEreignisse.CountAsync(e => e.Art == BootEreignisArt.Logbuch)));
    }
}
