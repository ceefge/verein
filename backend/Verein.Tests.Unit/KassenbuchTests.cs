using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using PdfSharp.Pdf.IO;
using SkiaSharp;
using Verein.Api.Kassenbuch;
using Verein.Core.Kassenbuch;
using Verein.Core.Plattform;

namespace Verein.Tests.Unit;

/// <summary>Kassenbuch (Barkasse) gegen die echte API: Modulschalter, Rechte, Nummern, Saldo, Storno, Kassenzählung, CSV, PDF, Belege.</summary>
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

    // ---------- Belege ----------

    private static byte[] Png()
    {
        using var bmp = new SKBitmap(40, 30);
        bmp.Erase(SKColors.SteelBlue);
        using var img = SKImage.FromBitmap(bmp);
        using var enc = img.Encode(SKEncodedImageFormat.Png, 100);
        return enc.ToArray();
    }

    private static byte[] PdfDatei(string inhalt = "/Type /Catalog") => Encoding.Latin1.GetBytes($"%PDF-1.4\n1 0 obj\n<< {inhalt} >>\nendobj\n%%EOF");

    private static MultipartFormDataContent Dateien(params (byte[] Daten, string Name)[] dateien)
    {
        var form = new MultipartFormDataContent();
        foreach (var (daten, name) in dateien)
        {
            var teil = new ByteArrayContent(daten);
            teil.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            form.Add(teil, "dateien", name);
        }

        return form;
    }

    private static async Task<KassenbuchModul.BuchungDto> HochladenAsync(HttpClient c, Guid id, params (byte[] Daten, string Name)[] dateien)
    {
        var antwort = await c.PostAsync($"{Basis}/buchungen/{id}/belege", Dateien(dateien));
        Assert.True(antwort.IsSuccessStatusCode, await antwort.Content.ReadAsStringAsync());
        return (await antwort.Content.ReadFromJsonAsync<KassenbuchModul.BuchungDto>(Json))!;
    }

    [Fact]
    public async Task Belege_hochladen_auflisten_und_herunterladen()
    {
        var (app, c) = await StartAsync();
        await using var _ = app;
        var b = await BuchenAsync(c, Buchung(KassenArt.Einnahme, 20m, "Anfangsbestand", Heute, KassenKategorie.Anfangsbestand));
        Assert.Empty(b.Belege);

        var pdf = PdfDatei();
        var mit = await HochladenAsync(c, b.Id, (pdf, "Quittung März.pdf"), (Png(), "foto.png"));
        Assert.Equal(2, mit.Belege.Count);
        var beleg = Assert.Single(mit.Belege, x => x.MimeTyp == "application/pdf");
        Assert.Equal(("Quittung März.pdf", pdf.Length, "Karl Kasse"), (beleg.Dateiname, beleg.Groesse, beleg.HochgeladenVon));
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(pdf)), beleg.Sha256);
        Assert.Contains(mit.Belege, x => x.MimeTyp == "image/png");

        // Liste (und damit das KI-Werkzeug) enthält die Belege ohne Inhalt.
        var liste = await ListeAsync(c);
        Assert.Equal(2, Assert.Single(liste.Buchungen).Belege.Count);

        // Nachreichen geht auch später und bei stornierten Buchungen; Lesen reicht zum Herunterladen.
        await HochladenAsync(c, b.Id, (PdfDatei("/Type /Pages"), "nachgereicht.pdf"));
        var anderer = await app.KontoAsync("pruefer@verein.test", "Paula Prüferin");
        var leser = app.Als(anderer, Rechte.KassenbuchLesen);
        var datei = await leser.GetAsync($"{Basis}/buchungen/{b.Id}/belege/{beleg.Id}");
        datei.EnsureSuccessStatusCode();
        Assert.Equal("application/pdf", datei.Content.Headers.ContentType?.MediaType);
        Assert.Equal(pdf, await datei.Content.ReadAsByteArrayAsync());
        Assert.Equal("nosniff", datei.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal(HttpStatusCode.NotFound, (await leser.GetAsync($"{Basis}/buchungen/{Guid.NewGuid()}/belege/{beleg.Id}")).StatusCode);

        // Im Änderungsprotokoll, bezogen auf die Buchung.
        var protokoll = await app.MitDbAsync(db => db.Protokoll.AsNoTracking().Where(p => p.ObjektTyp == "KassenBeleg").ToListAsync());
        Assert.Equal(3, protokoll.Count(p => p.Art == ProtokollArt.Angelegt));
        Assert.Contains(protokoll, p => p.ObjektName.Contains("Quittung März.pdf", StringComparison.Ordinal)
            && p.ObjektName.Contains($"Kassenbuchung {Heute.Year}-0001", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Belege_Rechte_Groesse_und_Format_werden_geprueft()
    {
        var (app, c) = await StartAsync();
        await using var _ = app;
        var b = await BuchenAsync(c, Buchung(KassenArt.Einnahme, 20m, "Anfangsbestand", Heute, KassenKategorie.Anfangsbestand));
        var anderer = await app.KontoAsync("m@verein.test", "Mia Mitglied");

        Assert.Equal(HttpStatusCode.Forbidden, (await app.Als(anderer, Rechte.KassenbuchLesen)
            .PostAsync($"{Basis}/buchungen/{b.Id}/belege", Dateien((PdfDatei(), "x.pdf")))).StatusCode);
        var mit = await HochladenAsync(c, b.Id, (PdfDatei(), "x.pdf"));
        var url = $"{Basis}/buchungen/{b.Id}/belege/{mit.Belege[0].Id}";
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Als(anderer, Rechte.MitgliederLesen).GetAsync(url)).StatusCode);

        var gross = new byte[KassenBeleg.MaxBytes + 1];
        PdfDatei().CopyTo(gross, 0);
        var zuGross = await c.PostAsync($"{Basis}/buchungen/{b.Id}/belege", Dateien((gross, "riesig.pdf")));
        Assert.Equal(HttpStatusCode.BadRequest, zuGross.StatusCode);
        Assert.Contains("zu groß", await zuGross.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsync($"{Basis}/buchungen/{b.Id}/belege",
            Dateien((Encoding.UTF8.GetBytes("MZ kein Beleg"), "virus.exe")))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsync($"{Basis}/buchungen/{b.Id}/belege",
            Dateien((PdfDatei("/S /JavaScript /JS (app.alert(1))"), "aktiv.pdf")))).StatusCode);
        // Alles oder nichts: eine ungültige Datei verhindert auch die gültige.
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsync($"{Basis}/buchungen/{b.Id}/belege",
            Dateien((PdfDatei(), "gut.pdf"), ([1, 2, 3, 4, 5, 6], "schlecht.bin")))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsync($"{Basis}/buchungen/{b.Id}/belege", Dateien())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsync($"{Basis}/buchungen/{Guid.NewGuid()}/belege", Dateien((PdfDatei(), "x.pdf")))).StatusCode);
        Assert.Equal(1, await app.MitDbAsync(db => db.KassenBelege.CountAsync()));
    }

    [Fact]
    public async Task Beleg_entfernen_nur_selbst_und_nur_innerhalb_von_24_Stunden()
    {
        var (app, c) = await StartAsync();
        await using var _ = app;
        var b = await BuchenAsync(c, Buchung(KassenArt.Einnahme, 20m, "Anfangsbestand", Heute, KassenKategorie.Anfangsbestand));
        var mit = await HochladenAsync(c, b.Id, (PdfDatei(), "falsch.pdf"), (PdfDatei("/Type /Pages"), "richtig.pdf"));
        var falsch = mit.Belege.Single(x => x.Dateiname == "falsch.pdf");
        var richtig = mit.Belege.Single(x => x.Dateiname == "richtig.pdf");

        var kollege = await app.KontoAsync("k2@verein.test", "Kurt Kollege");
        var fremd = app.Als(kollege, Rechte.KassenbuchLesen, Rechte.KassenbuchBearbeiten);
        Assert.Equal(HttpStatusCode.Forbidden, (await fremd.DeleteAsync($"{Basis}/buchungen/{b.Id}/belege/{falsch.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Als(kollege, Rechte.KassenbuchLesen)
            .DeleteAsync($"{Basis}/buchungen/{b.Id}/belege/{falsch.Id}")).StatusCode);

        var weg = await c.DeleteAsync($"{Basis}/buchungen/{b.Id}/belege/{falsch.Id}");
        Assert.True(weg.IsSuccessStatusCode, await weg.Content.ReadAsStringAsync());
        Assert.Equal([richtig.Id], (await weg.Content.ReadFromJsonAsync<KassenbuchModul.BuchungDto>(Json))!.Belege.Select(x => x.Id));

        // Nach 24 Stunden unveränderlich – auch für die Person, die hochgeladen hat.
        await app.MitDbAsync(async db =>
        {
            var a = await db.KassenBelege.SingleAsync(x => x.Id == richtig.Id);
            a.HochgeladenAm = DateTimeOffset.UtcNow.AddHours(-KassenBeleg.EntfernbarStunden).AddMinutes(-1);
            await db.SaveChangesAsync();
        });
        Assert.Equal(HttpStatusCode.Conflict, (await c.DeleteAsync($"{Basis}/buchungen/{b.Id}/belege/{richtig.Id}")).StatusCode);
        Assert.Equal(1, await app.MitDbAsync(db => db.KassenBelege.CountAsync()));
        Assert.True(await app.MitDbAsync(db => db.Protokoll.AnyAsync(p => p.ObjektTyp == "KassenBeleg" && p.Art == ProtokollArt.Geloescht)));
    }

    [Fact]
    public async Task Belege_und_Pdf_antworten_bei_abgeschaltetem_Modul_mit_404()
    {
        var (app, c) = await StartAsync();
        await using var _ = app;
        var b = await BuchenAsync(c, Buchung(KassenArt.Einnahme, 20m, "Anfangsbestand", Heute, KassenKategorie.Anfangsbestand));
        var mit = await HochladenAsync(c, b.Id, (PdfDatei(), "x.pdf"));
        var ich = await app.MitDbAsync(db => db.Konten.Where(k => k.Email == "kasse@verein.test").Select(k => k.Id).SingleAsync());
        (await app.Als(ich, Rechte.SystemModule).PutAsJsonAsync("/api/module/kassenbuch", new { aktiv = false })).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"{Basis}/buchungen/{b.Id}/belege/{mit.Belege[0].Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsync($"{Basis}/buchungen/{b.Id}/belege", Dateien((PdfDatei(), "y.pdf")))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.DeleteAsync($"{Basis}/buchungen/{b.Id}/belege/{mit.Belege[0].Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"{Basis}/export.pdf")).StatusCode);
    }

    // ---------- PDF ----------

    [Fact]
    public async Task Pdf_Ausdruck_mit_Kopf_Summen_und_Protokoll()
    {
        var (app, c) = await StartAsync();
        await using var _ = app;
        await BuchenAsync(c, Buchung(KassenArt.Einnahme, 100m, "Anfangsbestand", new DateOnly(Heute.Year - 1, 3, 1), KassenKategorie.Anfangsbestand));
        var falsch = await BuchenAsync(c, Buchung(KassenArt.Ausgabe, 12.5m, "Porto Einladungen", Heute, KassenKategorie.Gebuehren));
        (await c.PostAsJsonAsync($"{Basis}/buchungen/{falsch.Id}/storno", new { grund = "doppelt" })).EnsureSuccessStatusCode();
        await HochladenAsync(c, falsch.Id, (PdfDatei(), "porto.pdf"));
        for (var i = 0; i < 60; i++)
        {
            await BuchenAsync(c, Buchung(KassenArt.Einnahme, 1m, $"Getränk {i} – ein etwas längerer Verwendungszweck, der umbrechen darf", Heute,
                KassenKategorie.Getraenke));
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await app.Als(await app.KontoAsync("x@verein.test", "X"), Rechte.MitgliederLesen)
            .GetAsync($"{Basis}/export.pdf")).StatusCode);
        var antwort = await c.GetAsync($"{Basis}/export.pdf?jahr={Heute.Year}");
        antwort.EnsureSuccessStatusCode();
        Assert.Equal("application/pdf", antwort.Content.Headers.ContentType?.MediaType);
        var bytes = await antwort.Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF", Encoding.ASCII.GetString(bytes, 0, 4));
        using var pdf = PdfReader.Open(new MemoryStream(bytes), PdfDocumentOpenMode.Import);
        Assert.True(pdf.PageCount > 1);
        Assert.True(pdf.Pages[0].Width.Point > pdf.Pages[0].Height.Point, "A4 quer");
        Assert.Equal($"Kassenbuch Segelverein »Weser« e.V. – {Heute.Year}", pdf.Info.Title);
        Assert.Contains("Vortrag 100,00 €", pdf.Info.Subject, StringComparison.Ordinal);
        Assert.Contains("Einnahmen 72,50 €, Ausgaben 12,50 €, Endbestand 160,00 €", pdf.Info.Subject, StringComparison.Ordinal);
        Assert.Equal("Karl Kasse", pdf.Info.Author);

        Assert.True(await app.MitDbAsync(db => db.Protokoll.AnyAsync(p => p.Art == ProtokollArt.Export && p.ObjektName == "Kassenbuch (PDF)")));
        var monat = await c.GetAsync($"{Basis}/export.pdf?jahr={Heute.Year}&monat={Heute.Month}");
        Assert.Equal($"Kassenbuch-{Heute.Year}-{Heute.Month:00}.pdf", monat.Content.Headers.ContentDisposition?.FileNameStar
            ?? monat.Content.Headers.ContentDisposition?.FileName);
    }
}
