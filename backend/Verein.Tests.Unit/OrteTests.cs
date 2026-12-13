using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Plattform;
using Verein.Api.Tiden;
using Verein.Core.Hafen;
using Verein.Core.Mitglieder;
using Verein.Core.Plattform;
using Verein.Core.Tiden;

namespace Verein.Tests.Unit;

/// <summary>Markierte Orte der Karte: Sichtbarkeit, Bewertung im Schnitt, Einträge mit Fotos, Logbuch des Bootes, Chat [O].</summary>
public class OrteTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static string Jpeg()
    {
        using var bild = new SkiaSharp.SKBitmap(8, 8);
        bild.Erase(new SkiaSharp.SKColor(10, 120, 200));
        using var daten = bild.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 90);
        return Convert.ToBase64String(daten.ToArray());
    }

    private static async Task<Orte.OrtDetailDto> AnlegenAsync(HttpClient c, object req)
    {
        var r = await c.PostAsJsonAsync("/api/tiden/orte", req, Json);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<Orte.OrtDetailDto>(Json))!;
    }

    [Fact]
    public void Schnitt_aus_der_neuesten_Bewertung_je_Konto()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var t = DateTimeOffset.UtcNow;
        var (schnitt, anzahl) = Orte.Bewertung([(a, 1, t.AddDays(-2)), (a, 5, t), (b, 2, t), (b, null, t.AddDays(1))]);
        Assert.Equal((3.5, 2), (schnitt, anzahl));
        Assert.Equal((null, 0), Orte.Bewertung([(a, null, t)]));
    }

    [Fact]
    public void Logbuchtext_mit_Kategorie_und_Sternen()
    {
        var ort = new Ort { Name = "Schilksee", Kategorie = OrtKategorie.Marina };
        Assert.Equal("📍 Schilksee (Marina) ★★★★☆\nGute Duschen", Orte.LogbuchText(ort, 4, "Gute Duschen"));
        Assert.Equal("📍 Schilksee (Marina)", Orte.LogbuchText(ort, null, ""));
    }

    [Fact]
    public async Task Privat_nur_fuer_mich_oeffentlich_fuer_alle()
    {
        await using var app = new TestApp();
        var ich = await app.KontoAsync("ich@verein.test", "Ida Ich");
        var andere = await app.KontoAsync("andere@verein.test", "Otto Andere");
        var c = app.Als(ich);
        var o = app.Als(andere);

        var privat = await AnlegenAsync(c, new { name = "Geheime Bucht", kategorie = "StrandBucht", breite = 54.5, laenge = 10.2, oeffentlich = false });
        var oeffentlich = await AnlegenAsync(c, new
        {
            name = "Hafen Maasholm", kategorie = "Hafen", breite = 54.68, laenge = 9.99, oeffentlich = true, text = "Ruhig, Fischbrötchen", sterne = 4,
            fotos = new[] { new { daten = Jpeg(), dateiname = "steg.jpg" } },
        });
        Assert.Single(oeffentlich.Eintraege);
        Assert.Single(oeffentlich.Eintraege[0].Fotos);
        Assert.Equal(4.0, oeffentlich.Ort.Schnitt);

        var meine = await c.GetFromJsonAsync<List<Orte.OrtDto>>("/api/tiden/orte", Json);
        Assert.Equal(2, meine!.Count);
        var fremd = await o.GetFromJsonAsync<List<Orte.OrtDto>>("/api/tiden/orte", Json);
        Assert.Equal(["Hafen Maasholm"], fremd!.Select(x => x.Name));
        Assert.Equal("Ida Ich", fremd[0].Autor);
        Assert.False(fremd[0].Eigener);
        Assert.Equal(HttpStatusCode.NotFound, (await o.GetAsync($"/api/tiden/orte/{privat.Ort.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await o.PostAsJsonAsync($"/api/tiden/orte/{privat.Ort.Id}/eintraege", new { text = "x" }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await o.GetAsync($"/api/tiden/orte/fotos/{oeffentlich.Eintraege[0].Fotos[0]}")).StatusCode);

        // Andere bewerten den öffentlichen Ort: Schnitt aus beiden.
        var r = await o.PostAsJsonAsync($"/api/tiden/orte/{oeffentlich.Ort.Id}/eintraege", new { text = "Voll im Sommer", sterne = 1 }, Json);
        var d = await r.Content.ReadFromJsonAsync<Orte.OrtDetailDto>(Json);
        Assert.Equal((2.5, 2, 2), (d!.Ort.Schnitt, d.Ort.Bewertungen, d.Ort.Eintraege));
        Assert.False(d.DarfAendern);

        // Fremdes ändern oder löschen geht nicht; mit chat.moderieren darf man löschen.
        Assert.Equal(HttpStatusCode.NotFound, (await o.PutAsJsonAsync($"/api/tiden/orte/{oeffentlich.Ort.Id}",
            new { name = "X", kategorie = "Hafen", breite = 54.0, laenge = 10.0, oeffentlich = true }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await o.DeleteAsync($"/api/tiden/orte/{oeffentlich.Ort.Id}")).StatusCode);

        // Privat stellen geht nicht mehr, seit andere dort geschrieben haben.
        var zuruek = await c.PutAsJsonAsync($"/api/tiden/orte/{oeffentlich.Ort.Id}",
            new { name = "Hafen Maasholm", kategorie = "Hafen", breite = 54.68, laenge = 9.99, oeffentlich = false }, Json);
        Assert.Equal(HttpStatusCode.BadRequest, zuruek.StatusCode);

        var mod = app.Als(await app.KontoAsync("mod@verein.test", "Mia Moderation"), Rechte.ChatModerieren);
        Assert.Equal(HttpStatusCode.NoContent, (await mod.DeleteAsync($"/api/tiden/orte/{oeffentlich.Ort.Id}")).StatusCode);
        // Einträge und Fotos löscht PostgreSQL per Kaskade (Fremdschlüssel); die InMemory-Datenbank der Tests kann das nicht.
        Assert.Equal(1, await app.MitDbAsync(db => db.Orte.CountAsync()));
    }

    [Fact]
    public async Task Pruefungen_beim_Anlegen()
    {
        await using var app = new TestApp();
        var c = app.Als(await app.KontoAsync());
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/tiden/orte", new { name = "", kategorie = "Hafen", breite = 54.0, laenge = 10.0 }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/tiden/orte", new { name = "A", breite = 54.0, laenge = 10.0 }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/tiden/orte", new { name = "A", kategorie = "Hafen", breite = 95.0, laenge = 10.0 }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/tiden/orte", new { name = "A", kategorie = "Hafen", breite = 54.0, laenge = 10.0, sterne = 6 }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/tiden/orte",
            new { name = "A", kategorie = "Hafen", breite = 54.0, laenge = 10.0, fotos = new[] { new { daten = Convert.ToBase64String("%PDF-1.4"u8.ToArray()) } } }, Json)).StatusCode);
        // Nichts angelegt, auch nicht teilweise.
        Assert.Equal(0, await app.MitDbAsync(db => db.Orte.CountAsync()));
        // 0 Sterne sind eine Bewertung.
        var d = await AnlegenAsync(c, new { name = "Kneipe", kategorie = "Gaststaette", breite = 54.3, laenge = 10.1, sterne = 0 });
        Assert.Equal((0.0, 1), (d.Ort.Schnitt, d.Ort.Bewertungen));
    }

    [Fact]
    public async Task Eintrag_mit_Boot_steht_im_Logbuch_und_im_Chat()
    {
        await using var app = new TestApp();
        var ich = await app.KontoAsync("ich@verein.test", "Ida Ich");
        var andere = await app.KontoAsync("andere@verein.test", "Otto Andere");
        Guid boot = default, fremdesBoot = default;
        await app.MitDbAsync(async db =>
        {
            var m = new Mitglied { Vorname = "Ida", Nachname = "Ich", Mitgliedsnummer = 4711, KontoId = ich, Ort = "Kiel" };
            var m2 = new Mitglied { Vorname = "Otto", Nachname = "Andere", Mitgliedsnummer = 4712, KontoId = andere, Ort = "Kiel" };
            db.Mitglieder.AddRange(m, m2);
            var b = new Boot { Name = "Möwe", EignerId = m.Id };
            var b2 = new Boot { Name = "Fremd", EignerId = m2.Id };
            db.Boote.AddRange(b, b2);
            await db.SaveChangesAsync();
            boot = b.Id;
            fremdesBoot = b2.Id;
        });
        var c = app.Als(ich);

        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/tiden/orte",
            new { name = "Bucht", kategorie = "Ankerplatz", breite = 54.4, laenge = 10.3, bootId = fremdesBoot, text = "x" }, Json)).StatusCode);

        var d = await AnlegenAsync(c, new
        {
            name = "Strander Bucht", kategorie = "Ankerplatz", breite = 54.4321, laenge = 10.3456, oeffentlich = true, text = "Guter Halt auf Sand",
            sterne = 5, bootId = boot, fotos = new[] { new { daten = Jpeg(), dateiname = "anker.jpg" }, new { daten = Jpeg(), dateiname = "abend.jpg" } },
        });
        Assert.Equal("Möwe", d.Eintraege[0].Boot);
        Assert.Equal(2, d.Eintraege[0].Fotos.Count);

        var log = await app.MitDbAsync(db => db.BootEreignisse.SingleAsync(e => e.BootId == boot && e.Art == BootEreignisArt.Logbuch));
        Assert.Equal("📍 Strander Bucht (Ankerplatz) ★★★★★\nGuter Halt auf Sand", log.Text);
        Assert.Equal((54.4321, 10.3456, false, ich), (log.Breite!.Value, log.Laenge!.Value, log.Oeffentlich, log.KontoId!.Value));
        Assert.True(await app.MitDbAsync(db => db.BootAnhaenge.AnyAsync(a => a.EreignisId == log.Id)));

        // Chat [O]: für alle sichtbar (öffentlicher Ort), mit Ort, Sternen und Fotos.
        var feed = await app.Als(andere).GetFromJsonAsync<List<Kommentare.FeedZeile>>("/api/kommentare/alle?quelle=orte", Json);
        var z = Assert.Single(feed!);
        Assert.Equal(($"ort:{d.Ort.Id}", "Strander Bucht", "Ankerplatz", (int?)5, 2, "Möwe"), (z.Thema, z.Ort, z.Kategorie, z.Sterne, z.Fotos, z.Boot));
        Assert.NotNull(z.Foto);

        // Fotos zählen zum Speicherplatz.
        var speicher = await c.GetFromJsonAsync<Speicher.UebersichtDto>("/api/konto/speicher", Json);
        Assert.Equal(2, speicher!.Anhaenge.Count(a => a.Art == "ort"));

        // Ein privater Ort erscheint nur im eigenen Feed.
        await AnlegenAsync(c, new { name = "Mein Platz", kategorie = "Ankerplatz", breite = 54.1, laenge = 10.1, text = "nur ich" });
        Assert.Equal(2, (await c.GetFromJsonAsync<List<Kommentare.FeedZeile>>("/api/kommentare/alle?quelle=orte", Json))!.Count);
        Assert.Single((await app.Als(andere).GetFromJsonAsync<List<Kommentare.FeedZeile>>("/api/kommentare/alle?quelle=orte", Json))!);
    }

    [Fact]
    public async Task Eigenen_Eintrag_aendern_und_loeschen()
    {
        await using var app = new TestApp();
        var ich = await app.KontoAsync("ich@verein.test", "Ida Ich");
        var c = app.Als(ich);
        var d = await AnlegenAsync(c, new { name = "Fischhalle", kategorie = "Gaststaette", breite = 54.3, laenge = 10.1, oeffentlich = true, text = "lecker", sterne = 3 });
        var eid = d.Eintraege[0].Id;
        var r = await c.PutAsJsonAsync($"/api/tiden/orte/eintraege/{eid}", new { text = "sehr lecker", sterne = 5 }, Json);
        var n = await r.Content.ReadFromJsonAsync<Orte.OrtDetailDto>(Json);
        Assert.Equal(("sehr lecker", (int?)5, 5.0), (n!.Eintraege[0].Text, n.Eintraege[0].Sterne, n.Ort.Schnitt));
        Assert.NotNull(n.Eintraege[0].Bearbeitet);

        var fremd = app.Als(await app.KontoAsync("andere@verein.test", "Otto Andere"));
        Assert.Equal(HttpStatusCode.NotFound, (await fremd.PutAsJsonAsync($"/api/tiden/orte/eintraege/{eid}", new { text = "x" }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await fremd.DeleteAsync($"/api/tiden/orte/eintraege/{eid}")).StatusCode);

        var l = await (await c.DeleteAsync($"/api/tiden/orte/eintraege/{eid}")).Content.ReadFromJsonAsync<Orte.OrtDetailDto>(Json);
        Assert.Empty(l!.Eintraege);
        Assert.Null(l.Ort.Schnitt);
    }
}
