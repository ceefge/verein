using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Verein.Api;
using Verein.Api.Chat;
using Verein.Api.Plattform;
using Verein.Core.Chat;
using Verein.Core.Plattform;

namespace Verein.Tests.Unit;

public partial class SignalTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    /// <summary>Fängt Nachrichten ab, statt sie an eine signal-cli-rest-api zu schicken.</summary>
    private sealed class FakeSignal : ISignalClient
    {
        public bool Aktiv { get; init; } = true;

        public Exception? Fehler { get; set; }

        public List<(string An, string Text)> Gesendet { get; } = [];

        public Task SendenAsync(string an, string text, CancellationToken ct)
        {
            if (Fehler is not null)
            {
                throw Fehler;
            }

            Gesendet.Add((an, text));
            return Task.CompletedTask;
        }
    }

    private static TestApp App(FakeSignal signal) => new()
    {
        Ersetzen = s =>
        {
            s.RemoveAll<ISignalClient>();
            s.AddSingleton<ISignalClient>(signal);
        },
    };

    [Theory]
    [InlineData("0170 1234567", "+491701234567")]
    [InlineData("+49 (170) 123-45-67", "+491701234567")]
    [InlineData("0049/170/1234567", "+491701234567")]
    [InlineData("+43 664 1234567", "+436641234567")]
    [InlineData("1234", null)]
    [InlineData("abc", null)]
    [InlineData("", null)]
    public void Nummern_werden_nach_E164_gebracht(string eingabe, string? erwartet)
    {
        Assert.Equal(erwartet, SignalNummer.Normalisieren(eingabe));
    }

    private static ChatMailDienst.Offen Nachricht(string text, string autor = "Bente", string kanal = "Allgemein", KanalArt art = KanalArt.Verein) =>
        new(Guid.CreateVersion7(), Guid.Parse("11111111-1111-1111-1111-111111111111"), art, kanal, autor, text, DateTimeOffset.UtcNow);

    private static Konto Konto(Benachrichtigungsweg weg, bool bestaetigt) => new()
    {
        Email = "ada@verein.test", Name = "Ada", PasswordHash = "-", ChatMail = ChatMail.Sofort, ChatWeg = weg,
        SignalNummer = "+491701234567", SignalBestaetigtAm = bestaetigt ? DateTimeOffset.UtcNow : null,
    };

    private static async Task<List<MailAusgang>> MeldenAsync(Konto konto, bool signalAktiv, params ChatMailDienst.Offen[] offen)
    {
        await using var app = new TestApp();
        return await app.MitDbAsync(async db =>
        {
            ChatMailDienst.Melden(db, konto, offen, new DateOnly(2026, 12, 15), new AppOptions(), signalAktiv, DateTimeOffset.UtcNow);
            await db.SaveChangesAsync();
            return await db.MailAusgang.OrderBy(m => m.Kanal).ToListAsync();
        });
    }

    [Theory]
    [InlineData(Benachrichtigungsweg.Mail, true, true, new[] { AusgangKanal.Mail })]
    [InlineData(Benachrichtigungsweg.Signal, true, true, new[] { AusgangKanal.Signal })]
    [InlineData(Benachrichtigungsweg.Beide, true, true, new[] { AusgangKanal.Mail, AusgangKanal.Signal })]
    // Nummer unbestätigt oder Signal nicht eingerichtet: dann per Mail, damit niemand etwas verpasst.
    [InlineData(Benachrichtigungsweg.Signal, false, true, new[] { AusgangKanal.Mail })]
    [InlineData(Benachrichtigungsweg.Signal, true, false, new[] { AusgangKanal.Mail })]
    [InlineData(Benachrichtigungsweg.Beide, true, false, new[] { AusgangKanal.Mail })]
    public async Task Chat_Benachrichtigung_geht_auf_dem_gewaehlten_Weg(Benachrichtigungsweg weg, bool bestaetigt, bool signalAktiv, AusgangKanal[] erwartet)
    {
        var eintraege = await MeldenAsync(Konto(weg, bestaetigt), signalAktiv, Nachricht("Hallo"));
        Assert.Equal(erwartet, eintraege.Select(e => e.Kanal).ToArray());
        Assert.All(eintraege.Where(e => e.Kanal == AusgangKanal.Signal), e => Assert.Equal("+491701234567", e.An));
        Assert.All(eintraege.Where(e => e.Kanal == AusgangKanal.Mail), e => Assert.Equal("ada@verein.test", e.An));
    }

    [Fact]
    public async Task Signal_enthaelt_den_vollen_Text_auch_lange_Nachrichten()
    {
        var lang = "Kranen am Samstag: " + new string('x', 500) + " Ende.";
        var e = Assert.Single(await MeldenAsync(Konto(Benachrichtigungsweg.Signal, true), true,
            Nachricht(lang), Nachricht("Bringe Kaffee mit", "Hauke", "Hauke", KanalArt.Direkt)));
        Assert.Contains(lang, e.Text, StringComparison.Ordinal);
        Assert.Contains("Bente", e.Text, StringComparison.Ordinal);
        Assert.Contains("/chat/11111111-1111-1111-1111-111111111111", e.Text, StringComparison.Ordinal);
        Assert.Equal("Chat: 2 neue Nachrichten", e.Betreff);
    }

    [Fact]
    public async Task Versanddienst_schickt_nur_Signal_Eintraege_und_wiederholt_Fehler()
    {
        var signal = new FakeSignal();
        await using var app = new TestApp();
        await app.MitDbAsync(async db =>
        {
            var jetzt = DateTimeOffset.UtcNow;
            Postausgang.Einreihen(db, "ada@verein.test", "Ada", "Mail", "Text", "chat", jetzt);
            Postausgang.EinreihenSignal(db, "+491701234567", "Ada", "Signal", "Hallo per Signal", "chat", jetzt);
            await db.SaveChangesAsync();

            await SignalVersandDienst.RundeAsync(db, signal, new SignalOptions(), TimeProvider.System, NullLogger.Instance, default);
            Assert.Equal(("+491701234567", "Hallo per Signal"), Assert.Single(signal.Gesendet));
            Assert.Equal(MailStatus.Gesendet, (await db.MailAusgang.SingleAsync(m => m.Kanal == AusgangKanal.Signal)).Status);
            Assert.Equal(MailStatus.Wartend, (await db.MailAusgang.SingleAsync(m => m.Kanal == AusgangKanal.Mail)).Status);

            // Vorübergehender Fehler → später erneut; „nicht registriert“ → sofort Fehler.
            var zweite = Postausgang.EinreihenSignal(db, "+491709999999", "Bo", "Signal", "x", "chat", jetzt);
            var dritte = Postausgang.EinreihenSignal(db, "+491708888888", "Cy", "Signal", "y", "chat", jetzt);
            await db.SaveChangesAsync();
            signal.Fehler = new SignalException("nicht erreichbar");
            await SignalVersandDienst.RundeAsync(db, signal, new SignalOptions(), TimeProvider.System, NullLogger.Instance, default);
            Assert.Equal(MailStatus.Wartend, zweite.Status);
            Assert.Equal(1, zweite.Versuche);
            Assert.True(zweite.NaechsterVersuch > DateTimeOffset.UtcNow);

            dritte.NaechsterVersuch = DateTimeOffset.UtcNow.AddMinutes(-1);
            zweite.NaechsterVersuch = DateTimeOffset.UtcNow.AddHours(1);
            await db.SaveChangesAsync();
            signal.Fehler = new SignalException("Unregistered user", dauerhaft: true);
            await SignalVersandDienst.RundeAsync(db, signal, new SignalOptions(), TimeProvider.System, NullLogger.Instance, default);
            Assert.Equal(MailStatus.Fehler, dritte.Status);
        });
    }

    [Fact]
    public async Task Versanddienst_wartet_wenn_Signal_nicht_eingerichtet_ist()
    {
        var signal = new FakeSignal { Aktiv = false };
        await using var app = new TestApp();
        await app.MitDbAsync(async db =>
        {
            Postausgang.EinreihenSignal(db, "+491701234567", "Ada", "Signal", "Hallo", "chat", DateTimeOffset.UtcNow);
            await db.SaveChangesAsync();
            await SignalVersandDienst.RundeAsync(db, signal, new SignalOptions(), TimeProvider.System, NullLogger.Instance, default);
            Assert.Empty(signal.Gesendet);
            Assert.Equal(MailStatus.Wartend, (await db.MailAusgang.SingleAsync()).Status);
        });
    }

    [GeneratedRegex(@"\b(\d{6})\b")]
    private static partial Regex CodeMuster();

    [Fact]
    public async Task Nummer_wird_per_Code_bestaetigt_und_kann_entfernt_werden()
    {
        var signal = new FakeSignal();
        await using var app = App(signal);
        var id = await app.KontoAsync();
        var c = app.Als(id);

        var vorher = await c.GetFromJsonAsync<PlattformEndpoints.EinstellungenDto>("/api/konto/einstellungen", Json);
        Assert.True(vorher!.SignalVerfuegbar);
        Assert.False(vorher.SignalBestaetigt);

        // Ohne bestätigte Nummer lässt sich Signal nicht wählen.
        var unbestaetigt = await c.PutAsJsonAsync("/api/konto/einstellungen", new { chatMail = "Sofort", chatWeg = "Signal" });
        Assert.Equal(HttpStatusCode.BadRequest, unbestaetigt.StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/konto/signal/code", new { nummer = "12" })).StatusCode);
        (await c.PostAsJsonAsync("/api/konto/signal/code", new { nummer = "0170 1234567" })).EnsureSuccessStatusCode();
        var (an, text) = Assert.Single(signal.Gesendet);
        Assert.Equal("+491701234567", an);
        var code = CodeMuster().Match(text).Groups[1].Value;

        // Gleich noch einmal anfordern ist gesperrt.
        Assert.Equal(HttpStatusCode.TooManyRequests, (await c.PostAsJsonAsync("/api/konto/signal/code", new { nummer = "0170 1234567" })).StatusCode);

        var falsch = code == "000000" ? "000001" : "000000";
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/konto/signal/bestaetigen", new { code = falsch })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsJsonAsync("/api/konto/signal/bestaetigen", new { code })).StatusCode);

        var danach = await c.GetFromJsonAsync<PlattformEndpoints.EinstellungenDto>("/api/konto/einstellungen", Json);
        Assert.True(danach!.SignalBestaetigt);
        Assert.Equal("+491701234567", danach.SignalNummer);
        Assert.Equal(Benachrichtigungsweg.Beide, danach.ChatWeg);
        Assert.Equal(HttpStatusCode.NoContent, (await c.PutAsJsonAsync("/api/konto/einstellungen", new { chatMail = "Sofort", chatWeg = "Signal" })).StatusCode);

        await app.MitDbAsync(async db =>
        {
            Postausgang.EinreihenSignal(db, "+491701234567", "Ada", "Chat", "wartet noch", "chat", DateTimeOffset.UtcNow);
            await db.SaveChangesAsync();
        });
        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync("/api/konto/signal")).StatusCode);
        var k = await app.MitDbAsync(db => db.Konten.AsNoTracking().SingleAsync(x => x.Id == id));
        Assert.Equal("", k.SignalNummer);
        Assert.Null(k.SignalBestaetigtAm);
        Assert.Equal(Benachrichtigungsweg.Mail, k.ChatWeg);
        Assert.Equal(0, await app.MitDbAsync(db => db.MailAusgang.CountAsync()));
    }

    [Fact]
    public async Task Nach_fuenf_Fehlversuchen_ist_der_Code_verbraucht()
    {
        var signal = new FakeSignal();
        await using var app = App(signal);
        var c = app.Als(await app.KontoAsync());
        (await c.PostAsJsonAsync("/api/konto/signal/code", new { nummer = "+491701234567" })).EnsureSuccessStatusCode();
        var code = CodeMuster().Match(signal.Gesendet[0].Text).Groups[1].Value;
        var falsch = code == "000000" ? "000001" : "000000";
        for (var i = 0; i < SignalEndpoints.MaxVersuche; i++)
        {
            await c.PostAsJsonAsync("/api/konto/signal/bestaetigen", new { code = falsch });
        }

        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/konto/signal/bestaetigen", new { code })).StatusCode);
    }

    [Fact]
    public async Task Ohne_Einrichtung_ist_Signal_aus()
    {
        var signal = new FakeSignal { Aktiv = false };
        await using var app = App(signal);
        var c = app.Als(await app.KontoAsync());
        var e = await c.GetFromJsonAsync<PlattformEndpoints.EinstellungenDto>("/api/konto/einstellungen", Json);
        Assert.False(e!.SignalVerfuegbar);
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsJsonAsync("/api/konto/signal/code", new { nummer = "+491701234567" })).StatusCode);
        Assert.Empty(signal.Gesendet);
    }

    [Fact]
    public void Ohne_Adresse_oder_Absender_ist_Signal_nicht_eingerichtet()
    {
        Assert.False(new SignalOptions().Aktiv);
        Assert.False(new SignalOptions { Url = "http://signal:8080" }.Aktiv);
        Assert.True(new SignalOptions { Url = "http://signal:8080", Absender = "+4942112345" }.Aktiv);
    }

    [Fact]
    public void Vorgabe_ist_Mail()
    {
        // Mails ohne Angabe bleiben Mails (Altbestand per Migration ebenfalls „Mail“).
        Assert.Equal(AusgangKanal.Mail, new MailAusgang { An = "a@b.c", Betreff = "x", Text = "y" }.Kanal);
        Assert.Equal(Benachrichtigungsweg.Mail, new Konto { Email = "a@b.c", Name = "A", PasswordHash = "-" }.ChatWeg);
    }
}
