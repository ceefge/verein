using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Verein.Api.Chat;
using Verein.Core.Chat;
using Verein.Core.Plattform;

namespace Verein.Tests.Unit;

/// <summary>Chat-Nachrichten mit Ortsangabe für die Karte: nur lesbare, nicht gelöschte, höchstens 21 Tage alte.</summary>
public class ChatOrteTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task Nur_lesbare_Nachrichten_mit_Position()
    {
        await using var app = new TestApp();
        var ich = await app.KontoAsync("ich@verein.test", "Ida Ich");
        var andere = await app.KontoAsync("andere@verein.test", "Otto Andere");
        var jetzt = DateTimeOffset.UtcNow;
        var ids = new Dictionary<string, Guid>();
        Guid bild = default;
        await app.MitDbAsync(async db =>
        {
            var lesbar = new Kanal { Art = KanalArt.Eigener, Name = "Törn" };
            var fremd = new Kanal { Art = KanalArt.Eigener, Name = "Vorstand" };
            var archiv = new Kanal { Art = KanalArt.Eigener, Name = "Alt", Archiviert = true };
            var gewaehlt = new Kanal { Art = KanalArt.Eigener, Name = "Ausgeblendet" };
            var direkt = new Kanal { Art = KanalArt.Direkt, Name = "Direkt" };
            db.Kanaele.AddRange(lesbar, fremd, archiv, gewaehlt, direkt);
            db.KanalMitglieder.AddRange(
                new KanalMitglied { KanalId = lesbar.Id, KontoId = ich }, new KanalMitglied { KanalId = lesbar.Id, KontoId = andere },
                new KanalMitglied { KanalId = fremd.Id, KontoId = andere },
                new KanalMitglied { KanalId = archiv.Id, KontoId = ich },
                new KanalMitglied { KanalId = gewaehlt.Id, KontoId = ich },
                new KanalMitglied { KanalId = direkt.Id, KontoId = ich }, new KanalMitglied { KanalId = direkt.Id, KontoId = andere });

            Nachricht N(string schluessel, Kanal k, Guid von, double? breite = 54.18, double alterTage = 1, Action<Nachricht>? mehr = null)
            {
                var n = new Nachricht { KanalId = k.Id, KontoId = von, Text = schluessel, Breite = breite, Laenge = breite is null ? null : 7.89, Erstellt = jetzt.AddDays(-alterTage) };
                mehr?.Invoke(n);
                ids[schluessel] = n.Id;
                db.Nachrichten.Add(n);
                return n;
            }

            var mitBild = N("lesbar", lesbar, andere);
            N("heute-eigene", lesbar, ich, alterTage: 0);
            N("ohne-position", lesbar, andere, breite: null);
            N("zu-alt", lesbar, andere, alterTage: 22);
            N("geloescht", lesbar, andere, mehr: n => n.Geloescht = jetzt);
            N("fremd-ausgeblendet", lesbar, andere, mehr: n => n.Ausgeblendet = jetzt);
            N("eigene-ausgeblendet", lesbar, ich, mehr: n => n.Ausgeblendet = jetzt);
            N("fremder-kanal", fremd, andere);
            N("archiv", archiv, andere);
            N("gewaehlt-aus", gewaehlt, ich);
            N("direkt", direkt, andere);
            var anhang = new NachrichtAnhang { NachrichtId = mitBild.Id, Daten = [1, 2, 3], MimeTyp = "image/jpeg", Dateiname = "foto.jpg", Groesse = 3 };
            bild = anhang.Id;
            db.NachrichtAnhaenge.Add(anhang);
            var konto = await db.Konten.FindAsync(ich);
            konto!.ChatAusgeblendet = [gewaehlt.Id.ToString()];
            await db.SaveChangesAsync();
        });

        var c = app.Als(ich);
        var orte = await c.GetFromJsonAsync<List<ChatOrte.OrtDto>>("/api/chat/orte", Json);
        var gefunden = orte!.Select(o => o.Text).OrderBy(t => t, StringComparer.Ordinal).ToList();
        Assert.Equal(["direkt", "eigene-ausgeblendet", "heute-eigene", "lesbar"], gefunden);

        Assert.NotNull(orte);
        var l = orte.Single(o => o.Text == "lesbar");
        Assert.Equal(("Törn", "Otto Andere", 54.18, 7.89, (Guid?)bild), (l.Kanal, l.Autor, l.Breite, l.Laenge, l.Bild));
        Assert.Equal("Otto Andere", orte.Single(o => o.Text == "direkt").Kanal);
        // Neueste zuerst.
        Assert.Equal("heute-eigene", orte[0].Text);

        // Kürzerer Zeitraum.
        var kurz = await c.GetFromJsonAsync<List<ChatOrte.OrtDto>>("/api/chat/orte?tage=0", Json);
        Assert.Equal(["heute-eigene"], kurz!.Select(o => o.Text));

        // Die andere Person sieht den fremden Kanal, aber nicht das von der Moderation Ausgeblendete der anderen.
        var sie = await app.Als(andere).GetFromJsonAsync<List<ChatOrte.OrtDto>>("/api/chat/orte", Json);
        Assert.Contains(sie!, o => o.Text == "fremder-kanal");
        Assert.DoesNotContain(sie!, o => o.Text == "eigene-ausgeblendet");

        // Moderation mit Recht „Chat verwalten“ (Admin) sieht auch Ausgeblendetes, aber nur in eigenen Kanälen.
        var admin = await app.Als(andere, Rechte.ChatVerwalten).GetFromJsonAsync<List<ChatOrte.OrtDto>>("/api/chat/orte", Json);
        Assert.Contains(admin!, o => o.Text == "eigene-ausgeblendet");
        Assert.DoesNotContain(admin!, o => o.Text == "archiv" || o.Text == "gewaehlt-aus");
    }
}
