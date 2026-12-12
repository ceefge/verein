using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Verein.Api;
using Verein.Api.Plattform;
using Verein.Core.Plattform;

namespace Verein.Tests.Unit;

public class MailEinstellungenTests
{
    private static readonly MailOptions Konfig = new()
    {
        Host = "smtp.konfig.test", Port = 25, StartTls = false, Benutzer = "konfig", Kennwort = "konfig-geheim",
        Von = "konfig@verein.test", VonName = "Konfig", Ablage = "ablage-konfig", JeMinute = 30,
    };

    private static MailEinstellungen.EinstellungRequest Formular(string host = "smtp.verwaltung.test", string? kennwort = null, bool loeschen = false) =>
        new(host, 587, true, "verwaltung", kennwort, loeschen, "verwaltung@verein.test", "Verwaltung", 60);

    [Fact]
    public void Ohne_gespeicherte_Einstellung_gilt_die_Konfiguration()
    {
        Assert.Same(Konfig, MailEinstellungen.Zusammenfuehren(null, Konfig, null));
    }

    [Fact]
    public void Gespeicherte_Einstellung_gilt_vollstaendig_vor_der_Konfiguration()
    {
        var e = new MailEinstellung { Host = "", Port = 587, StartTls = true, Benutzer = "", Von = "db@verein.test", VonName = "", JeMinute = 10 };
        var o = MailEinstellungen.Zusammenfuehren(e, Konfig, null);
        Assert.Equal("", o.Host); // leerer Host aus der Verwaltung = kein Versand, auch wenn die Konfiguration einen hat
        Assert.Equal(587, o.Port);
        Assert.True(o.StartTls);
        Assert.Equal("", o.Benutzer);
        Assert.Equal("", o.Kennwort); // kein Rückgriff auf das Kennwort der Konfiguration
        Assert.Equal("db@verein.test", o.Von);
        Assert.Equal("Konfig", o.VonName); // leerer Name → Vorgabe
        Assert.Equal(10, o.JeMinute);
        Assert.Equal("ablage-konfig", o.Ablage); // Ablage nur aus der Konfiguration
    }

    [Fact]
    public async Task Ohne_Recht_system_mail_gibt_es_403_und_ohne_Anmeldung_401()
    {
        await using var app = new TestApp();
        var ohne = app.Als(Guid.NewGuid(), Rechte.MitgliederLesen);
        Assert.Equal(HttpStatusCode.Forbidden, (await ohne.GetAsync("/api/verwaltung/mail-einstellungen")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ohne.PutAsJsonAsync("/api/verwaltung/mail-einstellungen", Formular())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ohne.PostAsJsonAsync("/api/verwaltung/mail-einstellungen/test", Formular())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ohne.PostAsJsonAsync("/api/verwaltung/mail-einstellungen/testmail", Formular())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.CreateClient().GetAsync("/api/verwaltung/mail-einstellungen")).StatusCode);
    }

    [Fact]
    public async Task Kennwort_wird_verschluesselt_gespeichert_und_nie_zurueckgegeben()
    {
        const string geheim = "Sehr-Geheimes-Smtp-Kennwort-4711";
        await using var app = new TestApp();
        var id = await app.KontoAsync();
        var c = app.Als(id, Rechte.SystemMail);

        var antwort = await c.PutAsJsonAsync("/api/verwaltung/mail-einstellungen", Formular(kennwort: geheim));
        antwort.EnsureSuccessStatusCode();
        var text = await antwort.Content.ReadAsStringAsync();
        var gespeichert = await app.MitDbAsync(db => db.MailEinstellungen.SingleAsync());
        Assert.DoesNotContain(geheim, text, StringComparison.Ordinal);
        Assert.DoesNotContain(gespeichert.KennwortGeschuetzt, text, StringComparison.Ordinal);
        Assert.NotEqual(geheim, gespeichert.KennwortGeschuetzt);
        Assert.Equal(geheim, app.Services.GetRequiredService<GeheimnisSchutz>().Lesen(GeheimnisSchutz.MailKennwort, gespeichert.KennwortGeschuetzt));

        var lesen = await c.GetStringAsync("/api/verwaltung/mail-einstellungen");
        Assert.DoesNotContain(geheim, lesen, StringComparison.Ordinal);
        var dto = await c.GetFromJsonAsync<MailEinstellungen.EinstellungDto>("/api/verwaltung/mail-einstellungen");
        Assert.Equal(MailEinstellungen.QuelleVerwaltung, dto!.Quelle);
        Assert.True(dto.Wirksam.KennwortGesetzt);
        Assert.Equal("smtp.verwaltung.test", dto.Wirksam.Host);

        // Im Protokoll steht das Kennwort nur als „neu gesetzt“.
        var protokoll = await app.MitDbAsync(db => db.Protokoll.Where(p => p.ObjektTyp == nameof(MailEinstellung)).ToListAsync());
        Assert.NotEmpty(protokoll);
        Assert.All(protokoll, p => Assert.DoesNotContain(geheim, p.Aenderungen + p.Text, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Leeres_Kennwortfeld_behaelt_das_Kennwort_und_Loeschen_entfernt_es()
    {
        await using var app = new TestApp();
        var c = app.Als(await app.KontoAsync(), Rechte.SystemMail);
        (await c.PutAsJsonAsync("/api/verwaltung/mail-einstellungen", Formular(kennwort: "eins"))).EnsureSuccessStatusCode();
        var vorher = await app.MitDbAsync(db => db.MailEinstellungen.AsNoTracking().SingleAsync());

        var dto = await (await c.PutAsJsonAsync("/api/verwaltung/mail-einstellungen", Formular(host: "smtp.neu.test")))
            .Content.ReadFromJsonAsync<MailEinstellungen.EinstellungDto>();
        Assert.True(dto!.Wirksam.KennwortGesetzt);
        Assert.Equal(vorher.KennwortGeschuetzt, (await app.MitDbAsync(db => db.MailEinstellungen.AsNoTracking().SingleAsync())).KennwortGeschuetzt);

        dto = await (await c.PutAsJsonAsync("/api/verwaltung/mail-einstellungen", Formular(loeschen: true)))
            .Content.ReadFromJsonAsync<MailEinstellungen.EinstellungDto>();
        Assert.False(dto!.Wirksam.KennwortGesetzt);
        Assert.Equal("", (await app.MitDbAsync(db => db.MailEinstellungen.AsNoTracking().SingleAsync())).KennwortGeschuetzt);
    }

    [Fact]
    public async Task Zuruecksetzen_stellt_die_Konfiguration_wieder_her()
    {
        await using var app = new TestApp();
        var c = app.Als(await app.KontoAsync(), Rechte.SystemMail);
        (await c.PutAsJsonAsync("/api/verwaltung/mail-einstellungen", Formular())).EnsureSuccessStatusCode();
        var dto = await (await c.DeleteAsync("/api/verwaltung/mail-einstellungen")).Content.ReadFromJsonAsync<MailEinstellungen.EinstellungDto>();
        Assert.Equal(MailEinstellungen.QuelleKonfiguration, dto!.Quelle);
        Assert.Equal("", dto.Wirksam.Host);
    }

    [Fact]
    public async Task Unlesbares_Kennwort_wird_erkannt()
    {
        await using var app = new TestApp();
        await app.MitDbAsync(async db =>
        {
            db.MailEinstellungen.Add(new MailEinstellung { Host = "smtp.test", Von = "a@verein.test", KennwortGeschuetzt = "kein-gueltiger-schutztext" });
            await db.SaveChangesAsync();
        });
        var w = await app.MitDbAsync(db => MailEinstellungen.WirksamAsync(db, Konfig, app.Services.GetRequiredService<GeheimnisSchutz>(), default));
        Assert.True(w.AusVerwaltung);
        Assert.True(w.KennwortUnlesbar);
        Assert.Equal("", w.Optionen.Kennwort);
    }

    [Fact]
    public async Task Verbindungstest_nutzt_das_gespeicherte_Kennwort_und_ohne_Host_wird_nichts_versucht()
    {
        var smtp = new FakeSmtp();
        await using var app = new TestApp { Ersetzen = s => s.Replace(ServiceDescriptor.Singleton<ISmtpPruefung>(smtp)) };
        var c = app.Als(await app.KontoAsync(), Rechte.SystemMail);
        (await c.PutAsJsonAsync("/api/verwaltung/mail-einstellungen", Formular(kennwort: "gespeichert"))).EnsureSuccessStatusCode();

        var ok = await (await c.PostAsJsonAsync("/api/verwaltung/mail-einstellungen/test", Formular()))
            .Content.ReadFromJsonAsync<MailEinstellungen.TestErgebnis>();
        Assert.True(ok!.Ok);
        Assert.Equal("gespeichert", Assert.Single(smtp.Tests).Kennwort);

        var ohne = await (await c.PostAsJsonAsync("/api/verwaltung/mail-einstellungen/test", Formular(host: "")))
            .Content.ReadFromJsonAsync<MailEinstellungen.TestErgebnis>();
        Assert.False(ohne!.Ok);
        var mail = await (await c.PostAsJsonAsync("/api/verwaltung/mail-einstellungen/testmail", Formular(host: "")))
            .Content.ReadFromJsonAsync<MailEinstellungen.TestErgebnis>();
        Assert.False(mail!.Ok);
        Assert.Single(smtp.Tests);
        Assert.Empty(smtp.Mails);
    }

    [Fact]
    public async Task Testmail_geht_an_das_eigene_Konto()
    {
        var smtp = new FakeSmtp();
        await using var app = new TestApp { Ersetzen = s => s.Replace(ServiceDescriptor.Singleton<ISmtpPruefung>(smtp)) };
        var c = app.Als(await app.KontoAsync("ich@verein.test", "Ich"), Rechte.SystemMail);
        var r = await (await c.PostAsJsonAsync("/api/verwaltung/mail-einstellungen/testmail", Formular(kennwort: "x")))
            .Content.ReadFromJsonAsync<MailEinstellungen.TestErgebnis>();
        Assert.True(r!.Ok);
        Assert.Equal("ich@verein.test", Assert.Single(smtp.Mails));
        // Ein Test speichert nichts.
        Assert.False(await app.MitDbAsync(db => db.MailEinstellungen.AnyAsync()));
    }

    private sealed class FakeSmtp : ISmtpPruefung
    {
        public List<MailOptions> Tests { get; } = [];

        public List<string> Mails { get; } = [];

        public Task<string> VerbindungTestenAsync(MailOptions o, CancellationToken ct)
        {
            Tests.Add(o);
            return Task.FromResult("ok (Fake)");
        }

        public Task TestmailSendenAsync(MailOptions o, string an, string anName, string betreff, string text, CancellationToken ct)
        {
            Mails.Add(an);
            return Task.CompletedTask;
        }
    }
}
