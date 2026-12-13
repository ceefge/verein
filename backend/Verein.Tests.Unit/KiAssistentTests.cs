using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Verein.Api.Ki;
using Verein.Api.Plattform;
using Verein.Core.Mitglieder;
using Verein.Core.Plattform;

namespace Verein.Tests.Unit;

/// <summary>KI-Assistent gegen die echte API – der Anbieter ist immer ein Fake, es geht nichts nach außen.</summary>
public class KiAssistentTests
{
    private const string Schluessel = "sk-test-SEHR-GEHEIMER-SCHLUESSEL-0815";

    private static readonly HilfeInhalt Hilfe = new(
    [
        new HilfeAbschnitt("postausgang", "Postausgang",
            [new HilfeArtikel("postausgang-mails", "Versendete und wartende Mails", ["Der Postausgang zeigt alle Mails."], ["mail"])]),
        new HilfeAbschnitt("mitglieder", "Mitglieder",
            [new HilfeArtikel("mitglieder-liste", "Mitgliederliste und Suche", ["Unter „Mitglieder“ findest du alle Mitglieder."], ["suche"])]),
    ]);

    private static TestApp App(FakeKi ki) => new()
    {
        Ersetzen = s =>
        {
            s.Replace(ServiceDescriptor.Singleton<IKiClientFabrik>(ki));
            s.Replace(ServiceDescriptor.Singleton(Hilfe));
        },
    };

    private static AssistentEndpunkte.FrageRequest Frage(string text, string? art = null, Guid? id = null) =>
        new([new AssistentEndpunkte.Nachricht("user", text)], new AssistentEndpunkte.SeitenKontext("/start", "Übersicht", "start", art, id?.ToString()));

    private static async Task EinrichtenAsync(TestApp app, int limit = 0) =>
        await app.MitDbAsync(async db =>
        {
            var schutz = app.Services.GetRequiredService<GeheimnisSchutz>();
            db.KiEinstellungen.Add(new KiEinstellung
            {
                Aktiv = true, Anbieter = KiAnbieter.Mistral, TagesLimit = limit, SchluesselGeschuetzt = schutz.Schuetzen(GeheimnisSchutz.KiSchluessel, Schluessel),
            });
            await db.SaveChangesAsync();
        });

    private static async Task<Guid> MitgliedAsync(TestApp app, string vorname, string nachname, Guid? kontoId = null)
    {
        var m = new Mitglied { Vorname = vorname, Nachname = nachname, Mitgliedsnummer = Random.Shared.Next(1000, 9999), KontoId = kontoId, Ort = "Bremen" };
        await app.MitDbAsync(async db =>
        {
            db.Mitglieder.Add(m);
            await db.SaveChangesAsync();
        });
        return m.Id;
    }

    [Fact]
    public async Task Ohne_ki_nutzen_gibt_es_403_und_der_Anbieter_wird_nicht_gefragt()
    {
        var ki = new FakeKi("Hallo");
        await using var app = App(ki);
        await EinrichtenAsync(app);
        var c = app.Als(await app.KontoAsync(), Rechte.MitgliederLesen, Rechte.SystemKi);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsJsonAsync("/api/assistent/frage", Frage("Wie geht das?"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/assistent/status")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.CreateClient().PostAsJsonAsync("/api/assistent/frage", Frage("x"))).StatusCode);
        Assert.Empty(ki.Aufrufe);
    }

    [Fact]
    public async Task Verwaltung_braucht_system_ki()
    {
        var ki = new FakeKi("OK");
        await using var app = App(ki);
        var c = app.Als(await app.KontoAsync(), Rechte.KiNutzen, Rechte.SystemMail, Rechte.SystemModule);
        var req = new KiVerwaltung.EinstellungRequest(true, KiAnbieter.Mistral, "", Schluessel, false, 0);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/verwaltung/ki")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.PutAsJsonAsync("/api/verwaltung/ki", req)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsJsonAsync("/api/verwaltung/ki/test", req)).StatusCode);
        Assert.False(await app.MitDbAsync(db => db.KiEinstellungen.AnyAsync()));
        Assert.Empty(ki.Aufrufe);
    }

    [Fact]
    public async Task Api_Schluessel_wird_verschluesselt_gespeichert_und_nie_zurueckgegeben()
    {
        var ki = new FakeKi("OK");
        await using var app = App(ki);
        var c = app.Als(await app.KontoAsync(), Rechte.SystemKi);

        var antwort = await c.PutAsJsonAsync("/api/verwaltung/ki", new KiVerwaltung.EinstellungRequest(true, KiAnbieter.Anthropic, "", Schluessel, false, 5));
        antwort.EnsureSuccessStatusCode();
        var text = await antwort.Content.ReadAsStringAsync();
        var e = await app.MitDbAsync(db => db.KiEinstellungen.AsNoTracking().SingleAsync());
        Assert.DoesNotContain(Schluessel, text, StringComparison.Ordinal);
        Assert.DoesNotContain(e.SchluesselGeschuetzt, text, StringComparison.Ordinal);
        Assert.NotEqual(Schluessel, e.SchluesselGeschuetzt);

        var dto = await c.GetFromJsonAsync<KiVerwaltung.EinstellungDto>("/api/verwaltung/ki");
        Assert.True(dto!.SchluesselGesetzt);
        Assert.Equal("claude-opus-5-5", dto.WirksamesModell);
        Assert.DoesNotContain(Schluessel, await c.GetStringAsync("/api/verwaltung/ki"), StringComparison.Ordinal);

        // Test mit leerem Feld nimmt den gespeicherten Schlüssel – zurück kommt nur die Meldung.
        var test = await c.PostAsJsonAsync("/api/verwaltung/ki/test", new KiVerwaltung.EinstellungRequest(true, KiAnbieter.Anthropic, "", null, false, 5));
        var testText = await test.Content.ReadAsStringAsync();
        Assert.DoesNotContain(Schluessel, testText, StringComparison.Ordinal);
        Assert.Equal(Schluessel, Assert.Single(ki.Zugaenge).Schluessel);

        // Auch nicht an Benutzer des Assistenten und nicht ins Protokoll.
        var nutzer = app.Als(await app.KontoAsync("nutzer@verein.test", "Nina"), Rechte.KiNutzen);
        Assert.DoesNotContain(Schluessel, await nutzer.GetStringAsync("/api/assistent/status"), StringComparison.Ordinal);
        var protokoll = await app.MitDbAsync(db => db.Protokoll.Where(p => p.ObjektTyp == nameof(KiEinstellung)).ToListAsync());
        Assert.NotEmpty(protokoll);
        Assert.All(protokoll, p => Assert.DoesNotContain(Schluessel, p.Aenderungen + p.Text, StringComparison.Ordinal));

        // Löschen
        dto = await (await c.PutAsJsonAsync("/api/verwaltung/ki", new KiVerwaltung.EinstellungRequest(false, KiAnbieter.Anthropic, "", null, true, 5)))
            .Content.ReadFromJsonAsync<KiVerwaltung.EinstellungDto>();
        Assert.False(dto!.SchluesselGesetzt);
    }

    [Fact]
    public async Task Nicht_eingerichtet_gibt_409_ohne_Anbieter()
    {
        var ki = new FakeKi("Hallo");
        await using var app = App(ki);
        var c = app.Als(await app.KontoAsync(), Rechte.KiNutzen);
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsJsonAsync("/api/assistent/frage", Frage("Hallo?"))).StatusCode);
        var status = await c.GetFromJsonAsync<AssistentEndpunkte.StatusDto>("/api/assistent/status");
        Assert.False(status!.Verfuegbar);
        Assert.Empty(ki.Aufrufe);
    }

    [Fact]
    public async Task Antwort_mit_Hilfe_und_Seitenkontext()
    {
        var ki = new FakeKi("Schau unter Versendete und wartende Mails nach (/hilfe#postausgang-mails).");
        await using var app = App(ki);
        await EinrichtenAsync(app);
        var c = app.Als(await app.KontoAsync(), Rechte.KiNutzen);
        var r = await (await c.PostAsJsonAsync("/api/assistent/frage",
                new AssistentEndpunkte.FrageRequest([new("user", "Wo sehe ich wartende Mails?")],
                    new AssistentEndpunkte.SeitenKontext("/verwaltung/postausgang", "Postausgang", "postausgang", null, null))))
            .Content.ReadFromJsonAsync<AssistentEndpunkte.Antwort>();
        Assert.Contains("/hilfe#postausgang-mails", r!.Text, StringComparison.Ordinal);
        Assert.Contains(r.Quellen, q => q.Link == "/hilfe#postausgang-mails");
        var system = Assert.Single(ki.Aufrufe).System;
        Assert.Contains("Pfad: /verwaltung/postausgang", system, StringComparison.Ordinal);
        Assert.Contains("Der Postausgang zeigt alle Mails.", system, StringComparison.Ordinal);
        Assert.Contains("Deutsch", system, StringComparison.Ordinal);
        Assert.Equal(Schluessel, Assert.Single(ki.Zugaenge).Schluessel);
    }

    [Fact]
    public async Task Werkzeug_liefert_nur_was_der_Benutzer_sehen_darf()
    {
        await using var app = App(new FakeKi());
        var fremd = await MitgliedAsync(app, "Fritz", "Fremdmann");
        var ich = await app.KontoAsync("ich@verein.test", "Ida");
        await MitgliedAsync(app, "Ida", "Eigen", ich);
        await EinrichtenAsync(app);

        // Ohne „Mitglieder lesen“: fremdes Mitglied nicht sichtbar – weder per Werkzeug noch als angezeigter Datensatz.
        var ki = new FakeKi($"TOOL mitglied {{\"id\": \"{fremd}\"}}", "Dazu habe ich keine Daten.");
        await using (var ohne = App(ki))
        {
            await KopierenAsync(app, ohne);
            var c = ohne.Als(ich, Rechte.KiNutzen);
            (await c.PostAsJsonAsync("/api/assistent/frage", Frage("Wer ist das?", "mitglied", fremd))).EnsureSuccessStatusCode();
            Assert.Equal(2, ki.Aufrufe.Count);
            Assert.All(ki.Aufrufe, a => Assert.DoesNotContain("Fremdmann", a.System, StringComparison.Ordinal));
            Assert.Contains("keine Berechtigung", ki.Aufrufe[1].System, StringComparison.Ordinal);
            // Suche ist ohne das Recht gar nicht im Angebot und wird auch auf Zuruf nicht ausgeführt.
            Assert.DoesNotContain("- mitglieder_suchen:", ki.Aufrufe[0].System, StringComparison.Ordinal);
        }

        var ki2 = new FakeKi("TOOL mitglieder_suchen {\"suche\": \"Fremd\"}", "Weiß ich nicht.");
        await using (var ohne = App(ki2))
        {
            await KopierenAsync(app, ohne);
            (await ohne.Als(ich, Rechte.KiNutzen).PostAsJsonAsync("/api/assistent/frage", Frage("Suche Fremdmann"))).EnsureSuccessStatusCode();
            Assert.Contains("steht dem Benutzer nicht zur Verfügung", ki2.Aufrufe[1].System, StringComparison.Ordinal);
            Assert.DoesNotContain("Fremdmann", ki2.Aufrufe[1].System, StringComparison.Ordinal);
        }

        // Eigene Daten ja – mit „Mitglieder lesen“ auch fremde, aber ohne Kontaktdaten.
        var ki3 = new FakeKi("TOOL mein_profil {}", "Du bist Ida Eigen.");
        await using (var mit = App(ki3))
        {
            await KopierenAsync(app, mit);
            (await mit.Als(ich, Rechte.KiNutzen, Rechte.MitgliederLesen).PostAsJsonAsync("/api/assistent/frage", Frage("Wer ist das?", "mitglied", fremd)))
                .EnsureSuccessStatusCode();
            Assert.Contains("Fremdmann", ki3.Aufrufe[0].System, StringComparison.Ordinal);
            Assert.Contains("Eigen", ki3.Aufrufe[1].System, StringComparison.Ordinal);
            Assert.DoesNotContain("\"email\"", ki3.Aufrufe[1].System, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Tageslimit_je_Benutzer()
    {
        var ki = new FakeKi("Antwort");
        await using var app = App(ki);
        await EinrichtenAsync(app, limit: 2);
        var a = app.Als(await app.KontoAsync("a@verein.test", "A"), Rechte.KiNutzen);
        var b = app.Als(await app.KontoAsync("b@verein.test", "B"), Rechte.KiNutzen);

        var r1 = await (await a.PostAsJsonAsync("/api/assistent/frage", Frage("eins"))).Content.ReadFromJsonAsync<AssistentEndpunkte.Antwort>();
        Assert.Equal(1, r1!.AnfragenHeute);
        Assert.Equal(HttpStatusCode.OK, (await a.PostAsJsonAsync("/api/assistent/frage", Frage("zwei"))).StatusCode);
        var drei = await a.PostAsJsonAsync("/api/assistent/frage", Frage("drei"));
        Assert.Equal(HttpStatusCode.TooManyRequests, drei.StatusCode);
        Assert.Contains("Tageslimit", await drei.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(2, ki.Aufrufe.Count);

        // Anderer Benutzer hat sein eigenes Kontingent.
        Assert.Equal(HttpStatusCode.OK, (await b.PostAsJsonAsync("/api/assistent/frage", Frage("eins"))).StatusCode);
        var status = await a.GetFromJsonAsync<AssistentEndpunkte.StatusDto>("/api/assistent/status");
        Assert.Equal(2, status!.AnfragenHeute);
        Assert.Equal(2, status.TagesLimit);
    }

    [Fact]
    public void Werkzeugzeile_wird_erkannt()
    {
        var alle = AssistentWerkzeuge.Katalog;
        var a = AssistentEndpunkte.Werkzeugaufruf("TOOL hilfe_suchen {\"text\": \"Mail\"}", alle);
        Assert.Equal("hilfe_suchen", a!.Value.Name);
        Assert.Equal("Mail", a.Value.Args.GetProperty("text").GetString());
        Assert.Null(AssistentEndpunkte.Werkzeugaufruf("Einfach eine Antwort.", alle));
        Assert.Equal("boote_suchen", AssistentEndpunkte.Werkzeugaufruf("`TOOL boote_suchen {\"suche\": \"Gathmann\"}`", alle)?.Name);
        Assert.Equal("boote_suchen", AssistentEndpunkte.Werkzeugaufruf("**TOOL: boote_suchen {\"suche\": \"Gathmann\"}**", alle)?.Name);
        Assert.Null(AssistentEndpunkte.Werkzeugaufruf("TOOLS sind toll", alle));
        Assert.Null(AssistentEndpunkte.Werkzeugaufruf("TOOL loesche_alles {}", alle));
        Assert.Null(AssistentEndpunkte.Werkzeugaufruf("TOOL mitglieder_suchen {}", [.. alle.Where(w => w.Name != "mitglieder_suchen")]));
    }

    [Fact]
    public void Werkzeuge_sind_nur_lesend()
    {
        // Kein Werkzeugname deutet auf Schreiben hin; der Katalog ist bewusst klein.
        Assert.All(AssistentWerkzeuge.Katalog, w => Assert.DoesNotMatch("(anlegen|aendern|loeschen|senden|speichern|setzen)", w.Name));
    }

    [Fact]
    public void Hilfesuche_findet_mit_Umlauten()
    {
        var t = Hilfe.Suchen("Wo finde ich die Mitgliederliste?", 3);
        Assert.Equal("mitglieder-liste", t[0].Artikel.Id);
        Assert.Empty(Hilfe.Suchen("ich du", 3));
    }

    /// <summary>Daten einer App in die InMemory-DB einer anderen übernehmen (andere Fakes, gleiche Daten).</summary>
    private static async Task KopierenAsync(TestApp von, TestApp nach)
    {
        var konten = await von.MitDbAsync(db => db.Konten.AsNoTracking().ToListAsync());
        var mitglieder = await von.MitDbAsync(db => db.Mitglieder.AsNoTracking().ToListAsync());
        var ki = await von.MitDbAsync(db => db.KiEinstellungen.AsNoTracking().ToListAsync());
        var schutzVon = von.Services.GetRequiredService<GeheimnisSchutz>();
        var schutzNach = nach.Services.GetRequiredService<GeheimnisSchutz>();
        foreach (var e in ki)
        {
            e.SchluesselGeschuetzt = schutzNach.Schuetzen(GeheimnisSchutz.KiSchluessel, schutzVon.Lesen(GeheimnisSchutz.KiSchluessel, e.SchluesselGeschuetzt)!);
        }

        await nach.MitDbAsync(async db =>
        {
            db.Konten.AddRange(konten);
            db.Mitglieder.AddRange(mitglieder);
            db.KiEinstellungen.AddRange(ki);
            await db.SaveChangesAsync();
        });
    }

    /// <summary>Anbieter-Fake: liefert die Antworten der Reihe nach (die letzte wiederholt) und merkt sich jede Anfrage.</summary>
    private sealed class FakeKi(params string[] antworten) : IKiClientFabrik, IKiClient
    {
        public List<(string System, string Frage)> Aufrufe { get; } = [];

        public List<KiZugang> Zugaenge { get; } = [];

        public string Modell => "fake";

        public IKiClient Erzeugen(KiZugang zugang)
        {
            Zugaenge.Add(zugang);
            return this;
        }

        public Task<string> AntwortAsync(string system, string frage, CancellationToken ct)
        {
            Aufrufe.Add((system, frage));
            var i = Math.Min(Aufrufe.Count - 1, Math.Max(0, antworten.Length - 1));
            return Task.FromResult(antworten.Length == 0 ? "" : antworten[i]);
        }
    }
}
