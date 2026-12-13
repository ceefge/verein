using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Auth;
using Verein.Api.Plattform;
using Verein.Core.Plattform;

namespace Verein.Tests.Unit;

/// <summary>Zugangsdaten weitergeben, Pflicht zum Kennwortwechsel, Admin-Reset und „Kennwort vergessen“.</summary>
public partial class KennwortTests
{
    private const string NeuesKennwort = "Mein-eigenes-Kennwort-42";

    private const string StartKennwort = "abcd-EFGH-2345";

    /// <summary>
    /// Wie „Benutzer anlegen“ (Startkennwort, Pflicht zum Wechsel). Das Anlegen selbst läuft nicht gegen EF InMemory
    /// (Transaktion, ExecuteUpdate), daher direkt in der DB.
    /// </summary>
    private static async Task<(Guid Id, string Kennwort)> AnlegenAsync(TestApp app, string email = "neu@verein.test")
    {
        var k = new Konto { Email = email, Name = "Nele Neu", PasswordHash = AuthService.HashPassword(StartKennwort), MussKennwortAendern = true };
        await app.MitDbAsync(async db =>
        {
            db.Konten.Add(k);
            await db.SaveChangesAsync();
        });
        return (k.Id, StartKennwort);
    }

    private static async Task<Guid> KontoMitKennwortAsync(TestApp app, string email, string kennwort, bool gesperrt = false)
    {
        var k = new Konto { Email = email, Name = "Karl Konto", PasswordHash = AuthService.HashPassword(kennwort), Gesperrt = gesperrt };
        await app.MitDbAsync(async db =>
        {
            db.Konten.Add(k);
            await db.SaveChangesAsync();
        });
        return k.Id;
    }

    [Fact]
    public async Task Zugang_senden_reiht_Mail_mit_Login_Url_ein()
    {
        await using var app = new TestApp();
        var admin = app.Als(await app.KontoAsync(), Rechte.SystemBenutzer);
        var (id, kennwort) = await AnlegenAsync(app);

        var r = await admin.PostAsJsonAsync($"/api/verwaltung/benutzer/{id}/zugang-senden", new { kennwort, zurueckgesetzt = false });
        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);

        var mail = await app.MitDbAsync(db => db.MailAusgang.SingleAsync());
        Assert.Equal("neu@verein.test", mail.An);
        Assert.Equal(Benutzer.AnlassZugang, mail.Anlass);
        Assert.Contains("/anmelden?email=neu%40verein.test", mail.Text, StringComparison.Ordinal);
        Assert.Contains("Benutzer: neu@verein.test", mail.Text, StringComparison.Ordinal);
        Assert.Contains(kennwort, mail.Text, StringComparison.Ordinal);

        // Im Postausgang (Anzeige) ist das Kennwort maskiert.
        var mailer = app.Als(Guid.NewGuid(), Rechte.SystemMail);
        var detail = await mailer.GetStringAsync($"/api/verwaltung/mails/{mail.Id}");
        Assert.DoesNotContain(kennwort, detail, StringComparison.Ordinal);
        Assert.Contains("neu%40verein.test", detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Zugang_senden_mit_falschem_Kennwort_oder_ohne_Recht_abgewiesen()
    {
        await using var app = new TestApp();
        var admin = app.Als(await app.KontoAsync(), Rechte.SystemBenutzer);
        var (id, kennwort) = await AnlegenAsync(app);

        var falsch = await admin.PostAsJsonAsync($"/api/verwaltung/benutzer/{id}/zugang-senden", new { kennwort = "falsch", zurueckgesetzt = false });
        Assert.Equal(HttpStatusCode.BadRequest, falsch.StatusCode);

        var ohne = app.Als(Guid.NewGuid(), Rechte.MitgliederBearbeiten);
        Assert.Equal(HttpStatusCode.Forbidden, (await ohne.PostAsJsonAsync($"/api/verwaltung/benutzer/{id}/zugang-senden", new { kennwort })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await app.CreateClient().PostAsJsonAsync($"/api/verwaltung/benutzer/{id}/zugang-senden", new { kennwort })).StatusCode);
        Assert.Equal(0, await app.MitDbAsync(db => db.MailAusgang.CountAsync()));
    }

    [Fact]
    public async Task Pflicht_sperrt_andere_Schnittstellen_bis_zum_Kennwortwechsel_dann_409_beim_Senden()
    {
        await using var app = new TestApp();
        var admin = app.Als(await app.KontoAsync(), Rechte.SystemBenutzer);
        var (id, kennwort) = await AnlegenAsync(app);
        var nutzer = app.Als(id, Rechte.SystemBenutzer);

        var gesperrt = await nutzer.GetAsync("/api/verwaltung/benutzer");
        Assert.Equal(HttpStatusCode.Forbidden, gesperrt.StatusCode);
        Assert.Contains(KennwortPflicht.Code, await gesperrt.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Forbidden, (await nutzer.GetAsync("/api/konto/einstellungen")).StatusCode);

        var ich = await nutzer.GetFromJsonAsync<AuthEndpoints.KontoDto>("/api/auth/ich");
        Assert.True(ich!.MussKennwortAendern);
        Assert.Equal(HttpStatusCode.OK, (await nutzer.GetAsync("/api/health")).StatusCode);

        // Zu kurz bzw. gleich dem Startkennwort: abgewiesen.
        Assert.Equal(HttpStatusCode.BadRequest, (await nutzer.PostAsJsonAsync("/api/auth/kennwort", new { neuesKennwort = "kurz" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await nutzer.PostAsJsonAsync("/api/auth/kennwort", new { neuesKennwort = kennwort })).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await nutzer.PostAsJsonAsync("/api/auth/kennwort", new { neuesKennwort = NeuesKennwort })).StatusCode);
        Assert.False(await app.MitDbAsync(db => db.Konten.Where(k => k.Id == id).Select(k => k.MussKennwortAendern).SingleAsync()));
        Assert.Equal(HttpStatusCode.OK, (await nutzer.GetAsync("/api/verwaltung/benutzer")).StatusCode);

        // Startkennwort gilt nicht mehr → Zugangsdaten nicht mehr verschickbar.
        var spaet = await admin.PostAsJsonAsync($"/api/verwaltung/benutzer/{id}/zugang-senden", new { kennwort, zurueckgesetzt = false });
        Assert.Equal(HttpStatusCode.Conflict, spaet.StatusCode);

        // Danach braucht ein Wechsel das bisherige Kennwort.
        Assert.Equal(HttpStatusCode.BadRequest,
            (await nutzer.PostAsJsonAsync("/api/auth/kennwort", new { altesKennwort = "falsch", neuesKennwort = "Noch-ein-Kennwort-1" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await nutzer.PostAsJsonAsync("/api/auth/kennwort", new { altesKennwort = NeuesKennwort, neuesKennwort = "Noch-ein-Kennwort-1" })).StatusCode);
    }

    [Fact]
    public async Task Admin_Reset_setzt_Pflicht_wieder_beendet_Sitzungen_und_Mail_sagt_zurueckgesetzt()
    {
        await using var app = new TestApp();
        var admin = app.Als(await app.KontoAsync(), Rechte.SystemBenutzer);
        var id = await KontoMitKennwortAsync(app, "alt@verein.test", NeuesKennwort);
        await app.MitDbAsync(async db =>
        {
            db.AuthTokens.Add(new AuthToken { KontoId = id, TokenHash = "x1", ExpiresAt = DateTimeOffset.UtcNow.AddDays(1) });
            await db.SaveChangesAsync();
        });

        var r = await admin.PostAsync($"/api/verwaltung/benutzer/{id}/kennwort", null);
        r.EnsureSuccessStatusCode();
        var neu = (await r.Content.ReadFromJsonAsync<Benutzer.KennwortDto>())!.Kennwort;
        Assert.True(await app.MitDbAsync(db => db.Konten.Where(k => k.Id == id).Select(k => k.MussKennwortAendern).SingleAsync()));
        Assert.True(await app.MitDbAsync(db => db.AuthTokens.Where(t => t.KontoId == id).AllAsync(t => t.RevokedAt != null)));
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Als(id).GetAsync("/api/konto/einstellungen")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent,
            (await admin.PostAsJsonAsync($"/api/verwaltung/benutzer/{id}/zugang-senden", new { kennwort = neu, zurueckgesetzt = true })).StatusCode);
        var mail = await app.MitDbAsync(db => db.MailAusgang.SingleAsync());
        Assert.Contains("zurückgesetzt", mail.Betreff, StringComparison.Ordinal);
        Assert.Contains("wurde zurückgesetzt", mail.Text, StringComparison.Ordinal);
        Assert.Contains(neu, mail.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Maskieren_entfernt_Kennwort_und_Token()
    {
        var text = Benutzer.ZugangsText("A", "V", "https://x.test/verein/", "a@b.de", "abcd-efgh-jkmn", false)
            + "\n" + KennwortEndpoints.ResetText("A", "V", "https://x.test/verein", "0123abcdef");
        var m = Postausgang.Maskieren(text);
        Assert.DoesNotContain("abcd-efgh-jkmn", m, StringComparison.Ordinal);
        Assert.DoesNotContain("0123abcdef", m, StringComparison.Ordinal);
        Assert.Contains("https://x.test/verein/anmelden?email=a%40b.de", m, StringComparison.Ordinal);
    }

    // --- Kennwort vergessen ---

    private static async Task<string> VergessenAsync(HttpClient c, string email)
    {
        var r = await c.PostAsJsonAsync("/api/auth/kennwort-vergessen", new { email });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return await r.Content.ReadAsStringAsync();
    }

    [GeneratedRegex("kennwort-neu\\?token=([A-Za-z0-9_\\-]+)")]
    private static partial Regex TokenMuster();

    private static async Task<string> TokenAsync(TestApp app) =>
        TokenMuster().Match(await app.MitDbAsync(db => db.MailAusgang.OrderByDescending(m => m.Id).Select(m => m.Text).FirstAsync())).Groups[1].Value;

    [Fact]
    public async Task Vergessen_antwortet_immer_gleich_und_schickt_nur_an_vorhandene_ungesperrte_Konten()
    {
        await using var app = new TestApp();
        await KontoMitKennwortAsync(app, "da@verein.test", NeuesKennwort);
        await KontoMitKennwortAsync(app, "zu@verein.test", NeuesKennwort, gesperrt: true);
        var c = app.CreateClient();

        var vorhanden = await VergessenAsync(c, "Da@Verein.test");
        var unbekannt = await VergessenAsync(c, "gibtsnicht@verein.test");
        var gesperrt = await VergessenAsync(c, "zu@verein.test");
        Assert.Equal(vorhanden, unbekannt);
        Assert.Equal(vorhanden, gesperrt);

        var mails = await app.MitDbAsync(db => db.MailAusgang.ToListAsync());
        var mail = Assert.Single(mails);
        Assert.Equal("da@verein.test", mail.An);
        Assert.Equal(KennwortEndpoints.AnlassReset, mail.Anlass);
        Assert.Matches(TokenMuster(), mail.Text);

        // Nur der Hash liegt in der DB, und das Protokoll enthält das Token nicht.
        var token = await TokenAsync(app);
        Assert.False(await app.MitDbAsync(db => db.KennwortResets.AnyAsync(r => r.TokenHash == token)));
        Assert.False(await app.MitDbAsync(db => db.Protokoll.AnyAsync(p => p.Text.Contains(token))));
        Assert.Equal(3, await app.MitDbAsync(db => db.Protokoll.CountAsync(p => p.Text.StartsWith("Kennwort vergessen"))));
    }

    [Fact]
    public async Task Reset_Token_einmalig_beendet_Sitzungen_hebt_Pflicht_auf_und_neuer_Antrag_entwertet_alten()
    {
        await using var app = new TestApp();
        var id = await KontoMitKennwortAsync(app, "da@verein.test", "Altes-Kennwort-123");
        await app.MitDbAsync(async db =>
        {
            (await db.Konten.SingleAsync(k => k.Id == id)).MussKennwortAendern = true;
            db.AuthTokens.Add(new AuthToken { KontoId = id, TokenHash = "s1", ExpiresAt = DateTimeOffset.UtcNow.AddDays(1) });
            await db.SaveChangesAsync();
        });
        var c = app.CreateClient();

        await VergessenAsync(c, "da@verein.test");
        var erstes = await TokenAsync(app);
        await VergessenAsync(c, "da@verein.test");
        var zweites = await TokenAsync(app);
        Assert.NotEqual(erstes, zweites);

        // Älterer Link gilt nicht mehr.
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/auth/kennwort-neu", new { token = erstes, kennwort = NeuesKennwort })).StatusCode);
        // Regeln gelten.
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/auth/kennwort-neu", new { token = zweites, kennwort = "kurz" })).StatusCode);

        var ok = await c.PostAsJsonAsync("/api/auth/kennwort-neu", new { token = zweites, kennwort = NeuesKennwort });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        using (var json = JsonDocument.Parse(await ok.Content.ReadAsStringAsync()))
        {
            Assert.Equal("da@verein.test", json.RootElement.GetProperty("email").GetString());
        }

        var konto = await app.MitDbAsync(db => db.Konten.AsNoTracking().SingleAsync(k => k.Id == id));
        Assert.True(AuthService.VerifyPassword(NeuesKennwort, konto.PasswordHash));
        Assert.False(konto.MussKennwortAendern);
        Assert.True(await app.MitDbAsync(db => db.AuthTokens.Where(t => t.KontoId == id).AllAsync(t => t.RevokedAt != null)));

        // Einmalig.
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/auth/kennwort-neu", new { token = zweites, kennwort = "Noch-ein-Kennwort-9" })).StatusCode);
    }

    [Fact]
    public async Task Abgelaufener_Link_wird_abgewiesen()
    {
        await using var app = new TestApp();
        await KontoMitKennwortAsync(app, "da@verein.test", "Altes-Kennwort-123");
        var c = app.CreateClient();
        await VergessenAsync(c, "da@verein.test");
        var token = await TokenAsync(app);
        await app.MitDbAsync(async db =>
        {
            (await db.KennwortResets.SingleAsync()).ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
        });

        var r = await c.PostAsJsonAsync("/api/auth/kennwort-neu", new { token, kennwort = NeuesKennwort });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Contains("abgelaufen", await r.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Vergessen_ist_je_Konto_und_je_IP_begrenzt()
    {
        await using var app = new TestApp();
        await KontoMitKennwortAsync(app, "da@verein.test", NeuesKennwort);
        var c = app.CreateClient();

        for (var i = 0; i < KennwortEndpoints.MaxMailsJeStunde + 2; i++)
        {
            await VergessenAsync(c, "da@verein.test");
        }

        Assert.Equal(KennwortEndpoints.MaxMailsJeStunde, await app.MitDbAsync(db => db.MailAusgang.CountAsync()));

        // IP-Limit der Anmeldung (Standard 20 je Minute) gilt auch hier.
        var status = new List<HttpStatusCode>();
        for (var i = 0; i < 25; i++)
        {
            status.Add((await c.PostAsJsonAsync("/api/auth/kennwort-vergessen", new { email = "x@verein.test" })).StatusCode);
        }

        Assert.Contains(HttpStatusCode.TooManyRequests, status);
    }
}
