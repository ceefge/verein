using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Kassenbuch;
using Verein.Core.Kassenbuch;
using Verein.Core.Plattform;

namespace Verein.Tests.Unit;

/// <summary>Kassenbuch (Barkasse) gegen die echte API: Modulschalter, Rechte, Nummern, Saldo, Storno, Kassenzählung, CSV.</summary>
public class KassenbuchTests
{
    private const string Basis = "/api/kassenbuch";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static DateOnly Heute => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow,
        TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin")).DateTime);

    private static KassenbuchModul.BuchungRequest Buchung(KassenArt art, decimal betrag, string text, DateOnly? datum = null,
        KassenKategorie kategorie = KassenKategorie.Sonstiges) => new(datum, art, betrag, kategorie, text, null);

    /// <summary>App mit eingeschaltetem Modul und einem Client mit beiden Kassenbuch-Rechten.</summary>
    private static async Task<(TestApp App, HttpClient Kasse)> StartAsync()
    {
        var app = new TestApp();
        var ich = await app.KontoAsync("kasse@verein.test", "Karl Kasse");
        var admin = app.Als(ich, Rechte.SystemModule);
        (await admin.PutAsJsonAsync("/api/module/kassenbuch", new { aktiv = true })).EnsureSuccessStatusCode();
        return (app, app.Als(ich, Rechte.KassenbuchLesen, Rechte.KassenbuchBearbeiten));
    }

    private static async Task<KassenbuchModul.BuchungDto> BuchenAsync(HttpClient c, KassenbuchModul.BuchungRequest req)
    {
        var antwort = await c.PostAsJsonAsync($"{Basis}/buchungen", req);
        Assert.True(antwort.IsSuccessStatusCode, await antwort.Content.ReadAsStringAsync());
        return (await antwort.Content.ReadFromJsonAsync<KassenbuchModul.BuchungDto>(Json))!;
    }

    private static async Task<KassenbuchModul.KassenbuchDto> ListeAsync(HttpClient c, int? jahr = null) =>
        (await c.GetFromJsonAsync<KassenbuchModul.KassenbuchDto>(jahr is null ? Basis : $"{Basis}?jahr={jahr}", Json))!;

    [Fact]
    public async Task Modul_ist_zunaechst_aus_und_antwortet_dann_mit_404()
    {
        await using var app = new TestApp();
        var ich = await app.KontoAsync();
        var c = app.Als(ich, Rechte.KassenbuchLesen, Rechte.KassenbuchBearbeiten, Rechte.SystemModule);

        var module = await c.GetFromJsonAsync<List<JsonElement>>("/api/module");
        var kasse = Assert.Single(module!, m => m.GetProperty("key").GetString() == "kassenbuch");
        Assert.False(kasse.GetProperty("aktiv").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync(Basis)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsJsonAsync($"{Basis}/buchungen", Buchung(KassenArt.Einnahme, 1, "x"))).StatusCode);

        (await c.PutAsJsonAsync("/api/module/kassenbuch", new { aktiv = true })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync(Basis)).StatusCode);

        (await c.PutAsJsonAsync("/api/module/kassenbuch", new { aktiv = false })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync(Basis)).StatusCode);
    }

    [Fact]
    public async Task Rechte_werden_geprueft()
    {
        var (app, kasse) = await StartAsync();
        await using var _ = app;
        var anderer = await app.KontoAsync("m@verein.test", "Mia Mitglied");

        var ohne = app.Als(anderer, Rechte.MitgliederLesen, Rechte.BeitraegeLesen);
        Assert.Equal(HttpStatusCode.Forbidden, (await ohne.GetAsync(Basis)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ohne.GetAsync($"{Basis}/export.csv")).StatusCode);

        var leser = app.Als(anderer, Rechte.KassenbuchLesen);
        Assert.Equal(HttpStatusCode.OK, (await leser.GetAsync(Basis)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await leser.PostAsJsonAsync($"{Basis}/buchungen",
            Buchung(KassenArt.Einnahme, 10, "Anfang", kategorie: KassenKategorie.Anfangsbestand))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await leser.PostAsJsonAsync($"{Basis}/zaehlungen", new { gezaehlt = 0m })).StatusCode);

        var b = await BuchenAsync(kasse, Buchung(KassenArt.Einnahme, 10, "Anfang", kategorie: KassenKategorie.Anfangsbestand));
        Assert.Equal(HttpStatusCode.Forbidden, (await leser.PostAsJsonAsync($"{Basis}/buchungen/{b.Id}/storno", new { grund = "x" })).StatusCode);
        Assert.Equal(1, await app.MitDbAsync(db => db.Kassenbuchungen.CountAsync()));
    }

    [Fact]
    public async Task Nummern_sind_je_Jahr_fortlaufend_und_der_Saldo_laeuft_mit()
    {
        var (app, c) = await StartAsync();
        await using var _ = app;
        var vorjahr = new DateOnly(Heute.Year - 1, 6, 1);

        var anfang = await BuchenAsync(c, Buchung(KassenArt.Einnahme, 100m, "Anfangsbestand Barkasse", vorjahr, KassenKategorie.Anfangsbestand));
        Assert.Equal((Heute.Year - 1, 1, 100m), (anfang.Jahr, anfang.Nummer, anfang.Saldo));
        var getraenke = await BuchenAsync(c, Buchung(KassenArt.Einnahme, 12.50m, "Getränkekasse Absegeln", vorjahr.AddDays(1), KassenKategorie.Getraenke));
        Assert.Equal(2, getraenke.Nummer);

        var a = await BuchenAsync(c, Buchung(KassenArt.Ausgabe, 30m, "Schäkel und Tauwerk", Heute, KassenKategorie.Material));
        var e = await BuchenAsync(c, Buchung(KassenArt.Einnahme, 5.25m, "Spende Kaffeekasse", Heute, KassenKategorie.Spenden));
        Assert.Equal((Heute.Year, 1, 82.50m), (a.Jahr, a.Nummer, a.Saldo));
        Assert.Equal((2, 87.75m), (e.Nummer, e.Saldo));

        var jahr = await ListeAsync(c);
        Assert.Equal(112.50m, jahr.Vortrag);
        Assert.Equal(5.25m, jahr.Einnahmen);
        Assert.Equal(30m, jahr.Ausgaben);
        Assert.Equal(87.75m, jahr.Endbestand);
        Assert.Equal(87.75m, jahr.Bestand);
        Assert.False(jahr.AnfangsbestandFehlt);
        Assert.Equal([82.50m, 87.75m], jahr.Buchungen.Select(b => b.Saldo));
        Assert.Contains(Heute.Year - 1, jahr.Jahre);

        var vj = await ListeAsync(c, Heute.Year - 1);
        Assert.Equal(0m, vj.Vortrag);
        Assert.Equal([1, 2], vj.Buchungen.Select(b => b.Nummer));
        Assert.Equal(112.50m, vj.Endbestand);

        // Nachträglich erfasste Buchung: nächste Nummer ihres Jahres, Saldo nach Datum eingereiht.
        var nach = await BuchenAsync(c, Buchung(KassenArt.Ausgabe, 2.50m, "Briefmarken", vorjahr, KassenKategorie.Gebuehren));
        Assert.Equal(3, nach.Nummer);
        Assert.Equal(97.50m, nach.Saldo);
        vj = await ListeAsync(c, Heute.Year - 1);
        Assert.Equal([1, 3, 2], vj.Buchungen.Select(b => b.Nummer));
        Assert.Equal([100m, 97.50m, 110m], vj.Buchungen.Select(b => b.Saldo));
    }

    [Fact]
    public async Task Ungueltige_Buchungen_und_negativer_Bestand_werden_abgelehnt()
    {
        var (app, c) = await StartAsync();
        await using var _ = app;

        Assert.True((await ListeAsync(c)).AnfangsbestandFehlt);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync($"{Basis}/buchungen", Buchung(KassenArt.Ausgabe, 1m, "ohne Bestand"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync($"{Basis}/buchungen", Buchung(KassenArt.Einnahme, 0m, "null"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync($"{Basis}/buchungen", Buchung(KassenArt.Einnahme, -5m, "negativ"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync($"{Basis}/buchungen", Buchung(KassenArt.Einnahme, 1.234m, "drei Stellen"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync($"{Basis}/buchungen", Buchung(KassenArt.Einnahme, 5m, "  "))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync($"{Basis}/buchungen",
            Buchung(KassenArt.Einnahme, 5m, "Zukunft", Heute.AddDays(1)))).StatusCode);

        await BuchenAsync(c, Buchung(KassenArt.Einnahme, 50m, "Anfangsbestand", Heute, KassenKategorie.Anfangsbestand));
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync($"{Basis}/buchungen",
            Buchung(KassenArt.Einnahme, 50m, "noch ein Anfang", Heute, KassenKategorie.Anfangsbestand))).StatusCode);
        var zuViel = await c.PostAsJsonAsync($"{Basis}/buchungen", Buchung(KassenArt.Ausgabe, 50.01m, "zu viel"));
        Assert.Equal(HttpStatusCode.BadRequest, zuViel.StatusCode);
        Assert.Contains("negativ", await zuViel.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        await BuchenAsync(c, Buchung(KassenArt.Ausgabe, 50m, "alles raus", kategorie: KassenKategorie.Bank));
        Assert.Equal(0m, (await ListeAsync(c)).Bestand);
        Assert.Equal(2, await app.MitDbAsync(db => db.Kassenbuchungen.CountAsync()));
    }

    [Fact]
    public async Task Storno_bucht_gegen_und_ist_nur_einmal_moeglich()
    {
        var (app, c) = await StartAsync();
        await using var _ = app;
        await BuchenAsync(c, Buchung(KassenArt.Einnahme, 200m, "Anfangsbestand", Heute, KassenKategorie.Anfangsbestand));
        var falsch = await BuchenAsync(c, Buchung(KassenArt.Ausgabe, 45m, "Tippfehler", Heute, KassenKategorie.Material));
        Assert.Equal(155m, falsch.Saldo);

        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync($"{Basis}/buchungen/{falsch.Id}/storno", new { grund = " " })).StatusCode);
        var antwort = await c.PostAsJsonAsync($"{Basis}/buchungen/{falsch.Id}/storno", new { grund = "Betrag falsch" });
        Assert.True(antwort.IsSuccessStatusCode, await antwort.Content.ReadAsStringAsync());
        var storno = (await antwort.Content.ReadFromJsonAsync<KassenbuchModul.BuchungDto>(Json))!;
        Assert.Equal(KassenArt.Einnahme, storno.Art);
        Assert.Equal(45m, storno.Betrag);
        Assert.Equal(3, storno.Nummer);
        Assert.Equal(falsch.Id, storno.StornoVonId);
        Assert.Equal($"{Heute.Year}-0002", storno.StornoVon);
        Assert.StartsWith($"Storno Nr. {Heute.Year}-0002: Betrag falsch", storno.Text, StringComparison.Ordinal);
        Assert.Equal(200m, storno.Saldo);

        var liste = await ListeAsync(c);
        var original = Assert.Single(liste.Buchungen, b => b.Id == falsch.Id);
        Assert.Equal(storno.Id, original.StorniertDurchId);
        Assert.Equal($"{Heute.Year}-0003", original.StorniertDurch);
        Assert.Equal(200m, liste.Bestand);
        Assert.Equal(3, liste.Buchungen.Count); // nichts gelöscht

        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsJsonAsync($"{Basis}/buchungen/{falsch.Id}/storno", new { grund = "nochmal" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsJsonAsync($"{Basis}/buchungen/{storno.Id}/storno", new { grund = "zurück" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsJsonAsync($"{Basis}/buchungen/{Guid.NewGuid()}/storno", new { grund = "x" })).StatusCode);

        // Es gibt weder Ändern noch Löschen.
        Assert.Equal(HttpStatusCode.NotFound, (await c.DeleteAsync($"{Basis}/buchungen/{falsch.Id}")).StatusCode);

        var protokoll = await app.MitDbAsync(db => db.Protokoll.AsNoTracking().Where(p => p.ObjektTyp == "Kassenbuchung").Select(p => p.Art).ToListAsync());
        Assert.Equal(3, protokoll.Count(a => a == ProtokollArt.Angelegt));
        Assert.Contains(ProtokollArt.Geaendert, protokoll); // Original: „storniert durch“
    }

    [Fact]
    public async Task Kassenzaehlung_zeigt_die_Differenz_zum_Buchbestand()
    {
        var (app, c) = await StartAsync();
        await using var _ = app;
        await BuchenAsync(c, Buchung(KassenArt.Einnahme, 80m, "Anfangsbestand", Heute, KassenKategorie.Anfangsbestand));

        var antwort = await c.PostAsJsonAsync($"{Basis}/zaehlungen", new { gezaehlt = 78.5m, bemerkung = "Kassensturz Vorstandssitzung" });
        Assert.True(antwort.IsSuccessStatusCode, await antwort.Content.ReadAsStringAsync());
        var z = (await antwort.Content.ReadFromJsonAsync<KassenbuchModul.ZaehlungDto>(Json))!;
        Assert.Equal((80m, -1.5m), (z.Buchbestand, z.Differenz));
        Assert.Equal("Karl Kasse", z.ErfasstVon);
        Assert.Single((await ListeAsync(c)).Zaehlungen);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync($"{Basis}/zaehlungen", new { gezaehlt = -1m })).StatusCode);
    }

    [Fact]
    public async Task Csv_Export_enthaelt_Vortrag_Buchungen_und_Endbestand()
    {
        var (app, c) = await StartAsync();
        await using var _ = app;
        await BuchenAsync(c, Buchung(KassenArt.Einnahme, 1234.5m, "Anfangsbestand", new DateOnly(Heute.Year - 1, 3, 1), KassenKategorie.Anfangsbestand));
        await BuchenAsync(c, Buchung(KassenArt.Ausgabe, 10m, "Porto; Briefe \"Einladung\"", Heute, KassenKategorie.Gebuehren));

        var antwort = await c.GetAsync($"{Basis}/export.csv?jahr={Heute.Year}");
        antwort.EnsureSuccessStatusCode();
        Assert.Equal("text/csv", antwort.Content.Headers.ContentType?.MediaType);
        var text = Encoding.UTF8.GetString(await antwort.Content.ReadAsByteArrayAsync()).TrimStart('﻿');
        var zeilen = text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.StartsWith("Jahr;Nr.;Datum;Art;Kategorie;Verwendungszweck", zeilen[0], StringComparison.Ordinal);
        Assert.Contains(";Vortrag;;;;1234,50;", zeilen[1], StringComparison.Ordinal);
        Assert.StartsWith($"{Heute.Year};1;", zeilen[2], StringComparison.Ordinal);
        Assert.Contains(";Ausgabe;Gebühren;\"Porto; Briefe \"\"Einladung\"\"\";;;10,00;1224,50;", zeilen[2], StringComparison.Ordinal);
        Assert.Contains(";Endbestand;;;;1224,50;", zeilen[3], StringComparison.Ordinal);
        Assert.Equal(4, zeilen.Length);

        Assert.True(await app.MitDbAsync(db => db.Protokoll.AnyAsync(p => p.Art == ProtokollArt.Export && p.ObjektName == "Kassenbuch (CSV)")));
    }
}
