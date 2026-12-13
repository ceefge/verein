using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Verein.Api.Chat;
using Verein.Core.Chat;

namespace Verein.Tests.Unit;

/// <summary>Reaktionen auf Chatnachrichten: umschalten, nur für Mitglieder, nur erlaubte Symbole, in der Nachrichtenliste enthalten.</summary>
public class ChatReaktionenTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task Reaktion_setzen_zuruecknehmen_und_anzeigen()
    {
        await using var app = new TestApp();
        var ich = await app.KontoAsync("ich@verein.test", "Ida Ich");
        var andere = await app.KontoAsync("andere@verein.test", "Otto Andere");
        var fremd = await app.KontoAsync("fremd@verein.test", "Frieda Fremd");
        Guid kanal = default, nachricht = default, geloescht = default;
        await app.MitDbAsync(async db =>
        {
            var k = new Kanal { Art = KanalArt.Eigener, Name = "Törn" };
            db.Kanaele.Add(k);
            db.KanalMitglieder.AddRange(new KanalMitglied { KanalId = k.Id, KontoId = ich }, new KanalMitglied { KanalId = k.Id, KontoId = andere });
            var n = new Nachricht { KanalId = k.Id, KontoId = andere, Text = "Leinen los um 10", Erstellt = DateTimeOffset.UtcNow };
            var g = new Nachricht { KanalId = k.Id, KontoId = andere, Text = "weg", Erstellt = DateTimeOffset.UtcNow, Geloescht = DateTimeOffset.UtcNow };
            db.Nachrichten.AddRange(n, g);
            await db.SaveChangesAsync();
            kanal = k.Id;
            nachricht = n.Id;
            geloescht = g.Id;
        });

        var c = app.Als(ich);
        var r = await c.PostAsJsonAsync($"/api/chat/nachrichten/{nachricht}/reaktion", new { symbol = "👍" }, Json);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        await app.Als(andere).PostAsJsonAsync($"/api/chat/nachrichten/{nachricht}/reaktion", new { symbol = "👍" }, Json);
        await c.PostAsJsonAsync($"/api/chat/nachrichten/{nachricht}/reaktion", new { symbol = "⛵" }, Json);

        var liste = await c.GetFromJsonAsync<List<NachrichtDto>>($"/api/chat/kanaele/{kanal}/nachrichten", Json);
        var n = liste!.Single(x => x.Id == nachricht);
        Assert.Equal(["👍", "⛵"], n.Reaktionen!.Select(x => x.Symbol));
        Assert.Equal(["Ida Ich", "Otto Andere"], n.Reaktionen![0].Namen);
        Assert.Equal([ich], n.Reaktionen![1].KontoIds);

        // Nochmals tippen nimmt die Reaktion zurück.
        var zurueck = await (await c.PostAsJsonAsync($"/api/chat/nachrichten/{nachricht}/reaktion", new { symbol = "⛵" }, Json))
            .Content.ReadFromJsonAsync<List<ReaktionDto>>(Json);
        Assert.Equal(["👍"], zurueck!.Select(x => x.Symbol));

        // Nicht Mitglied, gelöschte Nachricht, unbekanntes Symbol.
        Assert.Equal(HttpStatusCode.NotFound, (await app.Als(fremd).PostAsJsonAsync($"/api/chat/nachrichten/{nachricht}/reaktion", new { symbol = "👍" }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsJsonAsync($"/api/chat/nachrichten/{geloescht}/reaktion", new { symbol = "👍" }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync($"/api/chat/nachrichten/{nachricht}/reaktion", new { symbol = "💩" }, Json)).StatusCode);
    }
}
