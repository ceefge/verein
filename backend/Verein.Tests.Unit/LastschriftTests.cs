using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Verein.Api;
using Verein.Api.Beitraege;
using Verein.Api.Dokumente;
using Verein.Api.Ki;
using Verein.Api.Plattform;
using Verein.Api.Seed;
using Verein.Core.Finanzen;
using Verein.Core.Mitglieder;
using Verein.Core.Plattform;
using Verein.Data.Protokollierung;

namespace Verein.Tests.Unit;

/// <summary>SEPA-Lastschrift: IBAN/BIC/Gläubiger-ID, Mandatsregeln, Verschlüsselung, Rechte, Protokoll und Vorabankündigung auf der Rechnung.</summary>
public class LastschriftTests
{
    private const string Iban = "DE89370400440532013000";
    private const string IbanZiffern = "370400440532013000";
    private const string Basis = "/api/beitraege/lastschrift";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static DateOnly Heute => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow,
        TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin")).DateTime);

    // ---------- Prüfungen ohne Datenbank ----------

    [Theory]
    [InlineData("DE89370400440532013000")]
    [InlineData("de89 3704 0044 0532 0130 00")]
    [InlineData("DE02120300000000202051")]
    [InlineData("AT611904300234573201")]
    [InlineData("NL91ABNA0417164300")]
    public void Gueltige_Iban_wird_angenommen(string iban) => Assert.Null(Sepa.IbanFehler(iban));

    [Theory]
    [InlineData("DE88370400440532013000", "Prüfsumme")]
    [InlineData("DE8937040044053201300", "22 Stellen")]
    [InlineData("XX89370400440532013000", "Ländercode")]
    [InlineData("DE89 3704 0044 0532 0130 0!", "Ländercode und zwei Prüfziffern")]
    [InlineData("", "angeben")]
    public void Ungueltige_Iban_wird_abgelehnt(string iban, string grund) => Assert.Contains(grund, Sepa.IbanFehler(iban), StringComparison.Ordinal);

    [Fact]
    public void Iban_wird_normalisiert_formatiert_und_maskiert()
    {
        Assert.Equal(Iban, Sepa.Normalisieren(" de89-3704 0044.0532 0130 00 "));
        Assert.Equal("DE89 3704 0044 0532 0130 00", Sepa.IbanFormatieren(Iban));
        Assert.Equal("DE•• •••• •••• •••• ••30 00", Sepa.IbanMaskieren(Iban));
        Assert.DoesNotContain("0532", Sepa.IbanMaskieren(Iban), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("DE98ZZZ09999999999", true)]
    [InlineData("de98 zzz0 9999 9999 99", true)]
    [InlineData("DE97ZZZ09999999999", false)]
    [InlineData("DE98ZZZ19999999999", false)]
    [InlineData("DE98ZZZ0999999999", false)]
    [InlineData("", false)]
    public void Glaeubiger_Id_Format_und_Pruefziffern(string id, bool gueltig) => Assert.Equal(gueltig, Sepa.GlaeubigerIdFehler(id) is null);

    [Theory]
    [InlineData("COBADEFFXXX", true)]
    [InlineData("COBADEFF", true)]
    [InlineData("", true)]
    [InlineData("COBADE", false)]
    [InlineData("1OBADEFFXXX", false)]
    public void Bic_ist_optional_aber_geprueft(string bic, bool gueltig) => Assert.Equal(gueltig, Sepa.BicFehler(bic) is null);

    [Theory]
    [InlineData("M1001-01", true)]
    [InlineData("SVW/2026/0815", true)]
    [InlineData("mit Leerzeichen", false)]
    [InlineData("Ümlaut", false)]
    [InlineData("123456789012345678901234567890123456", false)]
    public void Mandatsreferenz_im_SEPA_Zeichensatz(string referenz, bool gueltig) => Assert.Equal(gueltig, Sepa.MandatsreferenzFehler(referenz) is null);

    [Fact]
    public void Demo_Ibans_haben_gueltige_Pruefsumme()
    {
        Assert.Equal(Iban, DemoDaten.DemoIban("37040044", 532013000));
        Assert.All(Enumerable.Range(1000, 50), n => Assert.Null(Sepa.IbanFehler(DemoDaten.DemoIban("37040044", 3_000_000 + n))));
    }

    [Fact]
    public void Mandat_verfaellt_nach_36_Monaten_ohne_Nutzung_und_Einmal_Mandat_nach_einer_Nutzung()
    {
        var m = new Lastschriftmandat
        {
            Mandatsreferenz = "M1-01", Kontoinhaber = "X", IbanGeschuetzt = "-", IbanMaskiert = "-", Unterschrieben = new DateOnly(2020, 1, 10),
            LetzteNutzung = new DateOnly(2023, 3, 31),
        };
        Assert.Equal(new DateOnly(2026, 3, 31), m.Verfall);
        Assert.True(m.Nutzbar(new DateOnly(2026, 3, 30)));
        Assert.False(m.Nutzbar(new DateOnly(2026, 3, 31)));
        Assert.Contains("verfallen", m.Hinderungsgrund(new DateOnly(2026, 4, 1)), StringComparison.Ordinal);

        var ohneNutzung = new Lastschriftmandat
        {
            Mandatsreferenz = "M1-02", Kontoinhaber = "X", IbanGeschuetzt = "-", IbanMaskiert = "-", Unterschrieben = new DateOnly(2024, 5, 1),
        };
        Assert.Equal(new DateOnly(2027, 5, 1), ohneNutzung.Verfall);

        var einmal = new Lastschriftmandat
        {
            Mandatsreferenz = "M1-03", Kontoinhaber = "X", IbanGeschuetzt = "-", IbanMaskiert = "-", Unterschrieben = new DateOnly(2026, 1, 1),
            Art = MandatArt.Einmalig,
        };
        Assert.True(einmal.Nutzbar(new DateOnly(2026, 2, 1)));
        einmal.ErsteNutzung = new DateOnly(2026, 2, 1);
        Assert.False(einmal.Nutzbar(new DateOnly(2026, 2, 2)));
    }

    [Fact]
    public void Rechnung_mit_Lastschrift_kuendigt_den_Einzug_an_statt_um_Ueberweisung_zu_bitten()
    {
        var angaben = new LastschriftAngaben("M1001-01", new DateOnly(2026, 1, 5), Sepa.IbanMaskieren(Iban), "DE98ZZZ09999999999", "Gesa Peters");
        var r = new RechnungInhalt("2026-00001", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 15), 1001, "Gesa Peters", "Uferstraße 1",
            "28197 Bremen", "gesa@example.org", [new RechnungPosition("Mitgliedsbeitrag 2026", Herkunft.Beitrag, 240m, 0m)],
            RechnungArt.Beitrag, Zahlweg.Lastschrift, angaben);

        var hinweis = RechnungPdf.Zahlungshinweis(r);
        Assert.Contains("Der Betrag von 240,00 € wird am 15.12.2026 per SEPA-Lastschrift", hinweis, StringComparison.Ordinal);
        Assert.Contains("DE•• •••• •••• •••• ••30 00", hinweis, StringComparison.Ordinal);
        Assert.Contains("Mandatsreferenz M1001-01", hinweis, StringComparison.Ordinal);
        Assert.Contains("Gläubiger-ID DE98ZZZ09999999999", hinweis, StringComparison.Ordinal);
        Assert.DoesNotContain("überweise", hinweis, StringComparison.Ordinal);

        var mail = Rechnungen.MailText(r, 2026, new AppOptions());
        Assert.Contains("per SEPA-Lastschrift von deinem Konto IBAN DE•• •••• •••• •••• ••30 00", mail, StringComparison.Ordinal);
        Assert.DoesNotContain("Bankverbindung", mail, StringComparison.Ordinal);
        Assert.DoesNotContain("zahlbar bis", mail, StringComparison.Ordinal);
        Assert.DoesNotContain(IbanZiffern, mail, StringComparison.Ordinal);

        var pdf = RechnungPdf.Erzeugen(r, 2026, new VereinsDaten());
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));

        var ueberweisung = r with { Zahlweg = Zahlweg.Ueberweisung, Lastschrift = null };
        Assert.Contains("Bitte überweise 240,00 €", RechnungPdf.Zahlungshinweis(ueberweisung), StringComparison.Ordinal);
        Assert.Contains("Bankverbindung: IBAN", Rechnungen.MailText(ueberweisung, 2026, new AppOptions()), StringComparison.Ordinal);
    }

    [Fact]
    public void Eingefrorener_Inhalt_ohne_Zahlweg_bleibt_lesbar()
    {
        const string alt = """{"Nummer":"2026-00001","Datum":"2026-03-01","Faellig":"2026-03-15","Mitgliedsnummer":1001,"Name":"A","Strasse":"","PlzOrt":"","Email":"","Positionen":[],"Art":0}""";
        var r = JsonSerializer.Deserialize<RechnungInhalt>(alt)!;
        Assert.Equal(Zahlweg.Ueberweisung, r.Zahlweg);
        Assert.Null(r.Lastschrift);
    }

    [Fact]
    public void Protokoll_und_KI_sehen_keine_IBAN()
    {
        Assert.Contains("IbanGeschuetzt", ProtokollRegistry.Geheim);
        Assert.Equal("IBAN", ProtokollRegistry.Feldname("IbanMaskiert"));
        Assert.Equal(typeof(Lastschriftmandat), ProtokollRegistry.Verweis("MandatId"));

        var json = AssistentWerkzeuge.Serialisieren(new
        {
            Zahlungsweise = Zahlweg.Lastschrift, IbanMaskiert = "DE•• ••30 00", Mandate = new[] { new { Iban, Bic = "COBADEFFXXX", Kontoinhaber = "X" } },
            Lastschrift = new { Mandatsreferenz = "M1-01", GlaeubigerId = "DE98ZZZ09999999999" },
        });
        Assert.DoesNotContain("DE89", json, StringComparison.Ordinal);
        Assert.DoesNotContain("30 00", json, StringComparison.Ordinal);
        Assert.DoesNotContain("M1-01", json, StringComparison.Ordinal);
        Assert.DoesNotContain("ZZZ", json, StringComparison.Ordinal);
    }

    // ---------- gegen die echte API ----------

    private sealed record Start(TestApp App, HttpClient Kasse, Guid KontoId, Guid MitgliedId);

    private static async Task<Start> StartAsync()
    {
        var app = new TestApp();
        var ich = await app.KontoAsync("kasse@verein.test", "Karl Kasse");
        (await app.Als(ich, Rechte.SystemModule).PutAsJsonAsync("/api/module/beitraege", new { aktiv = true })).EnsureSuccessStatusCode();
        var m = new Mitglied { Vorname = "Gesa", Nachname = "Peters", Mitgliedsnummer = 1001, Eintritt = new DateOnly(2020, 1, 1) };
        await app.MitDbAsync(async db =>
        {
            db.Mitglieder.Add(m);
            await db.SaveChangesAsync();
        });
        return new Start(app, app.Als(ich, Rechte.BeitraegeLesen, Rechte.BeitraegeBearbeiten), ich, m.Id);
    }

    private static object Mandat(string? referenz = null, string iban = "DE89 3704 0044 0532 0130 00", bool aktivieren = true, bool ersetzen = false) =>
        new { mandatsreferenz = referenz, unterschrieben = Heute.AddDays(-3), kontoinhaber = (string?)null, iban, bic = "cobadeffxxx", art = "Wiederkehrend",
            lastschriftAktivieren = aktivieren, ersetzen };

    private static async Task<Lastschriftmandate.Uebersicht> UebersichtAsync(HttpResponseMessage r)
    {
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<Lastschriftmandate.Uebersicht>(Json))!;
    }

    [Fact]
    public async Task Lastschrift_nur_mit_aktivem_Mandat_und_Widerruf_stellt_auf_Ueberweisung()
    {
        var (app, kasse, _, id) = await StartAsync();
        await using var aufraeumen = app;
        var entwurf = new Rechnung { Jahr = Heute.Year, MitgliedId = id, Status = RechnungStatus.Geprueft, Erstellt = DateTimeOffset.UtcNow };
        await app.MitDbAsync(async db =>
        {
            db.Rechnungen.Add(entwurf);
            await db.SaveChangesAsync();
        });

        var ohne = await kasse.PutAsJsonAsync($"{Basis}/mitglied/{id}/zahlungsweise", new { zahlungsweise = "Lastschrift" });
        Assert.Equal(HttpStatusCode.Conflict, ohne.StatusCode);
        Assert.Contains("Lastschriftmandat", await ohne.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var falsch = await kasse.PostAsJsonAsync($"{Basis}/mitglied/{id}/mandate", Mandat(iban: "DE88370400440532013000"));
        Assert.Equal(HttpStatusCode.BadRequest, falsch.StatusCode);

        var antwort = await kasse.PostAsJsonAsync($"{Basis}/mitglied/{id}/mandate", Mandat());
        var roh = await antwort.Content.ReadAsStringAsync();
        var u = await UebersichtAsync(antwort);
        Assert.DoesNotContain(IbanZiffern, roh, StringComparison.Ordinal);
        Assert.Equal(Zahlweg.Lastschrift, u.Zahlungsweise);
        var aktiv = Assert.Single(u.Mandate);
        Assert.Equal("M1001-01", aktiv.Mandatsreferenz);
        Assert.Equal("DE•• •••• •••• •••• ••30 00", aktiv.IbanMaskiert);
        Assert.Equal("COBADEFFXXX", aktiv.Bic);
        Assert.Equal("Gesa Peters", aktiv.Kontoinhaber);
        Assert.True(aktiv.Nutzbar);
        Assert.Equal("M1001-02", u.ReferenzVorschlag);
        // Der unversendete Entwurf folgt der Zahlungsweise und muss neu geprüft werden.
        var r1 = await app.MitDbAsync(db => db.Rechnungen.AsNoTracking().SingleAsync(x => x.Id == entwurf.Id));
        Assert.Equal((Zahlweg.Lastschrift, RechnungStatus.Entwurf), (r1.Zahlweg, r1.Status));

        // Ein zweites Mandat nur ausdrücklich als Ersatz; danach genau eines aktiv.
        Assert.Equal(HttpStatusCode.Conflict, (await kasse.PostAsJsonAsync($"{Basis}/mitglied/{id}/mandate", Mandat(iban: "DE02120300000000202051"))).StatusCode);
        var doppelt = await kasse.PostAsJsonAsync($"{Basis}/mitglied/{id}/mandate", Mandat(referenz: "M1001-01", iban: "DE02120300000000202051", ersetzen: true));
        Assert.Equal(HttpStatusCode.BadRequest, doppelt.StatusCode); // Referenz vergeben
        u = await UebersichtAsync(await kasse.PostAsJsonAsync($"{Basis}/mitglied/{id}/mandate", Mandat(iban: "DE02120300000000202051", ersetzen: true)));
        Assert.Equal(2, u.Mandate.Count);
        var neu = Assert.Single(u.Mandate, x => x.Status == MandatStatus.Aktiv);
        Assert.Equal("M1001-02", neu.Mandatsreferenz);
        Assert.Contains("Ersetzt", u.Mandate.Single(x => x.Status == MandatStatus.Widerrufen).WiderrufNotiz, StringComparison.Ordinal);
        Assert.Equal(Zahlweg.Lastschrift, u.Zahlungsweise);

        // Widerruf: zurück auf Überweisung, auch für den Entwurf; Lastschrift lässt sich nicht wieder aktivieren.
        u = await UebersichtAsync(await kasse.PostAsJsonAsync($"{Basis}/mandate/{neu.Id}/widerruf", new { notiz = "per Mail widerrufen" }));
        Assert.Equal(Zahlweg.Ueberweisung, u.Zahlungsweise);
        Assert.All(u.Mandate, x => Assert.Equal(MandatStatus.Widerrufen, x.Status));
        Assert.Equal(Zahlweg.Ueberweisung, (await app.MitDbAsync(db => db.Rechnungen.AsNoTracking().SingleAsync(x => x.Id == entwurf.Id))).Zahlweg);
        Assert.Equal(HttpStatusCode.Conflict, (await kasse.PutAsJsonAsync($"{Basis}/mitglied/{id}/zahlungsweise", new { zahlungsweise = "Lastschrift" })).StatusCode);
        Assert.Equal(Zahlweg.Ueberweisung, (await app.MitDbAsync(db => db.Mitglieder.AsNoTracking().SingleAsync(x => x.Id == id))).Zahlungsweise);
        Assert.Contains("widerrufen", await app.MitDbAsync(db => db.Ereignisse.Where(e => e.MitgliedId == id).Select(e => e.Text).ToListAsync())
            .ContinueWith(t => string.Join("|", t.Result)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Iban_liegt_verschluesselt_vor_und_das_Protokoll_kennt_sie_nur_maskiert()
    {
        var (app, kasse, _, id) = await StartAsync();
        await using var aufraeumen = app;
        await UebersichtAsync(await kasse.PostAsJsonAsync($"{Basis}/mitglied/{id}/mandate", Mandat()));

        var mandat = await app.MitDbAsync(db => db.Lastschriftmandate.AsNoTracking().SingleAsync());
        Assert.DoesNotContain(IbanZiffern, mandat.IbanGeschuetzt, StringComparison.Ordinal);
        Assert.DoesNotContain("0532", mandat.IbanGeschuetzt, StringComparison.Ordinal);
        Assert.DoesNotContain("0532", mandat.IbanMaskiert, StringComparison.Ordinal);
        Assert.Equal(Iban, app.Services.GetRequiredService<GeheimnisSchutz>().Lesen(GeheimnisSchutz.Iban, mandat.IbanGeschuetzt));

        var protokoll = await app.MitDbAsync(db => db.Protokoll.AsNoTracking().Where(p => p.ObjektTyp == "Lastschriftmandat").ToListAsync());
        var eintrag = Assert.Single(protokoll);
        Assert.Contains("DE…3000", eintrag.Aenderungen, StringComparison.Ordinal);
        Assert.Contains("(neu gesetzt)", eintrag.Aenderungen, StringComparison.Ordinal);
        Assert.DoesNotContain("0532", eintrag.Aenderungen + eintrag.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(mandat.IbanGeschuetzt, eintrag.Aenderungen, StringComparison.Ordinal);

        // „Anzeigen“ liefert die volle IBAN und steht im Protokoll (ohne die IBAN selbst).
        var anzeigen = await kasse.GetFromJsonAsync<JsonElement>($"{Basis}/mandate/{mandat.Id}/iban");
        Assert.Equal("DE89 3704 0044 0532 0130 00", anzeigen.GetProperty("iban").GetString());
        var gezeigt = await app.MitDbAsync(db => db.Protokoll.AsNoTracking().SingleAsync(p => p.Art == ProtokollArt.Export && p.ObjektId == mandat.Id));
        Assert.Equal(id, gezeigt.BezugId);
        Assert.DoesNotContain("0532", gezeigt.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rechte_lesen_bearbeiten_und_eigenes_Mitglied()
    {
        var (app, kasse, _, id) = await StartAsync();
        await using var aufraeumen = app;
        var u = await UebersichtAsync(await kasse.PostAsJsonAsync($"{Basis}/mitglied/{id}/mandate", Mandat()));
        var mandatId = u.Mandate[0].Id;

        var leser = app.Als(Guid.NewGuid(), Rechte.BeitraegeLesen);
        var gelesen = await UebersichtAsync(await leser.GetAsync($"{Basis}/mitglied/{id}"));
        Assert.False(gelesen.DarfBearbeiten);
        Assert.Null(gelesen.ReferenzVorschlag);
        Assert.Equal(HttpStatusCode.Forbidden, (await leser.PostAsJsonAsync($"{Basis}/mitglied/{id}/mandate", Mandat(ersetzen: true))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await leser.GetAsync($"{Basis}/mandate/{mandatId}/iban")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await leser.PostAsJsonAsync($"{Basis}/mandate/{mandatId}/widerruf", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await leser.PutAsJsonAsync($"{Basis}/mitglied/{id}/zahlungsweise", new { zahlungsweise = "Ueberweisung" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await leser.GetAsync($"{Basis}/einzug.csv")).StatusCode);

        // Das Mitglied selbst sieht Zahlungsweise und maskiertes Mandat, aber nichts Internes; fremde Mitglieder nicht.
        var selbstKonto = await app.KontoAsync("gesa@verein.test", "Gesa Peters");
        var fremd = new Mitglied { Vorname = "Fritz", Nachname = "Fremd", Mitgliedsnummer = 1002, Eintritt = new DateOnly(2020, 1, 1) };
        await app.MitDbAsync(async db =>
        {
            (await db.Mitglieder.SingleAsync(m => m.Id == id)).KontoId = selbstKonto;
            db.Mitglieder.Add(fremd);
            await db.SaveChangesAsync();
        });
        var selbst = app.Als(selbstKonto);
        var eigen = await UebersichtAsync(await selbst.GetAsync($"{Basis}/mitglied/{id}"));
        Assert.Equal(Zahlweg.Lastschrift, eigen.Zahlungsweise);
        Assert.Equal("DE•• •••• •••• •••• ••30 00", eigen.Mandate[0].IbanMaskiert);
        Assert.False(eigen.DarfBearbeiten);
        Assert.Equal(HttpStatusCode.NotFound, (await selbst.GetAsync($"{Basis}/mitglied/{fremd.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await selbst.PutAsJsonAsync($"{Basis}/mitglied/{id}/zahlungsweise", new { zahlungsweise = "Ueberweisung" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await selbst.GetAsync($"{Basis}/mandate/{mandatId}/scan")).StatusCode);
    }

    [Fact]
    public async Task Rechnungsentwurf_mit_Lastschrift_zeigt_Vorabankuendigung_und_Zahlweg_ist_je_Rechnung_aenderbar()
    {
        var (app, kasse, _, id) = await StartAsync();
        await using var aufraeumen = app;
        var r = new Rechnung { Jahr = Heute.Year, MitgliedId = id, Status = RechnungStatus.Entwurf, Erstellt = DateTimeOffset.UtcNow };
        await app.MitDbAsync(async db =>
        {
            db.Rechnungen.Add(r);
            db.Sollbuchungen.Add(new Sollbuchung { MitgliedId = id, Jahr = Heute.Year, Herkunft = Herkunft.Beitrag, Zweck = "Beitrag", Betrag = 240m,
                Faellig = Heute, RechnungId = r.Id });
            await db.SaveChangesAsync();
        });

        // Ohne Mandat lässt sich Lastschrift auch je Rechnung nicht wählen.
        Assert.Equal(HttpStatusCode.Conflict, (await kasse.PutAsJsonAsync($"/api/beitraege/rechnungen/{r.Id}/zahlweg", new { zahlweg = "Lastschrift" })).StatusCode);

        await UebersichtAsync(await kasse.PostAsJsonAsync($"{Basis}/mitglied/{id}/mandate", Mandat()));
        // Neue Rechnungen übernehmen die Zahlungsweise des Mitglieds als Vorgabe.
        var zahlwege = await app.MitDbAsync(db => Rechnungen.ZahlwegeAsync(db, [id], CancellationToken.None));
        Assert.Equal(Zahlweg.Lastschrift, zahlwege[id]);

        var detail = await kasse.GetFromJsonAsync<Rechnungen.DetailDto>($"/api/beitraege/rechnungen/{r.Id}", Json);
        Assert.Equal(Zahlweg.Lastschrift, detail!.Zahlweg);
        Assert.Equal(Zahlweg.Lastschrift, detail.Inhalt.Zahlweg);
        Assert.Equal("M1001-01", detail.Inhalt.Lastschrift!.Mandatsreferenz);
        Assert.Equal("DE98ZZZ09999999999", detail.Inhalt.Lastschrift.GlaeubigerId);
        Assert.True(detail.Inhalt.Faellig >= detail.Inhalt.Datum.AddDays(Lastschriftmandat.MindestVorlaufTage));
        Assert.Null(detail.LastschriftHinweis);
        Assert.Contains("per SEPA-Lastschrift", RechnungPdf.Zahlungshinweis(detail.Inhalt), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, (await kasse.GetAsync($"/api/beitraege/rechnungen/{r.Id}/pdf")).StatusCode);

        // Je Rechnung überschreibbar: zurück auf Überweisung.
        Assert.Equal(HttpStatusCode.NoContent, (await kasse.PutAsJsonAsync($"/api/beitraege/rechnungen/{r.Id}/zahlweg", new { zahlweg = "Ueberweisung" })).StatusCode);
        detail = await kasse.GetFromJsonAsync<Rechnungen.DetailDto>($"/api/beitraege/rechnungen/{r.Id}", Json);
        Assert.Equal(Zahlweg.Ueberweisung, detail!.Inhalt.Zahlweg);
        Assert.Null(detail.Inhalt.Lastschrift);

        // Die Liste zeigt den Zahlweg und filtert danach.
        var liste = await kasse.GetFromJsonAsync<JsonElement>("/api/beitraege/rechnungen?status=Entwurf&zahlweg=Lastschrift");
        Assert.Equal(0, liste.GetProperty("gesamt").GetInt32());
        liste = await kasse.GetFromJsonAsync<JsonElement>("/api/beitraege/rechnungen?status=Entwurf&zahlweg=Ueberweisung");
        Assert.Equal("Ueberweisung", liste.GetProperty("eintraege")[0].GetProperty("zahlweg").GetString());
    }

    [Fact]
    public async Task Scan_des_Mandats_hochladen_und_ansehen()
    {
        var (app, kasse, _, id) = await StartAsync();
        await using var aufraeumen = app;
        var u = await UebersichtAsync(await kasse.PostAsJsonAsync($"{Basis}/mitglied/{id}/mandate", Mandat()));
        var pdf = "%PDF-1.4\n1 0 obj << /Type /Catalog >> endobj\ntrailer << /Root 1 0 R >>\n%%EOF"u8.ToArray();
        using var form = new MultipartFormDataContent { { new ByteArrayContent(pdf), "datei", "mandat.pdf" } };
        u = await UebersichtAsync(await kasse.PostAsync($"{Basis}/mandate/{u.Mandate[0].Id}/scan", form));
        Assert.True(u.Mandate[0].HatScan);
        Assert.Equal("mandat.pdf", u.Mandate[0].ScanDateiname);
        var scan = await kasse.GetAsync($"{Basis}/mandate/{u.Mandate[0].Id}/scan");
        Assert.Equal("application/pdf", scan.Content.Headers.ContentType?.MediaType);

        using var falsch = new MultipartFormDataContent { { new ByteArrayContent("hallo"u8.ToArray()), "datei", "x.txt" } };
        Assert.Equal(HttpStatusCode.BadRequest, (await kasse.PostAsync($"{Basis}/mandate/{u.Mandate[0].Id}/scan", falsch)).StatusCode);
    }
}
