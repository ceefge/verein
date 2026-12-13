using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using Verein.Api;
using Verein.Api.Beitraege;
using Verein.Api.Ki;
using Verein.Core.Finanzen;
using Verein.Core.Mitglieder;
using Verein.Core.Plattform;

namespace Verein.Tests.Unit;

/// <summary>
/// SEPA-Einzug: Bankverbindung in der Verwaltung (vor der Konfiguration), pain.008-Datei (Struktur, Summen, Sammler, Zeichensatz), Lastschriftlauf
/// (keine Doppelten, gebucht → Zahlungen, FRST → RCUR), Rücklastschrift (Gegenbuchung, Gebühr, Mandat, Mahnwesen) und die Selbstpflege der
/// Bankverbindung durch Mitglieder (zu prüfen, bestätigen, ablehnen, widerrufen, Rechte) – Protokoll und KI ohne IBAN.
/// </summary>
public class SepaEinzugTests
{
    private const string Iban = "DE89370400440532013000";
    private const string IbanZiffern = "370400440532013000";
    private const string Iban2 = "AT611904300234573201";
    private const string Basis = "/api/beitraege/lastschrift";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static DateOnly Heute => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow,
        TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin")).DateTime);

    // ---------- ohne Datenbank ----------

    [Fact]
    public void Transliteration_in_den_SEPA_Zeichensatz()
    {
        Assert.Equal("Groesse + Uebung Weser e.V. Rene", Sepa.Transliterieren("Größe & Übung »Weser« e.V. René"));
        Assert.Equal("Strasse 1/2 - Haeuser", Sepa.Transliterieren("Straße 1/2 – Häuser"));
        Assert.Equal("a b", Sepa.Transliterieren("a  @#  b"));
        Assert.Equal(10, Sepa.Transliterieren("Ääääääääää", 10).Length);
        Assert.All(Sepa.Transliterieren("Ünïcödé ✓ – „Test“ <x> & ł"), c => Assert.True(Sepa.Erlaubt(c), $"Zeichen {c}"));
    }

    [Fact]
    public void Fruehester_Einzug_ueberspringt_Wochenende_und_TARGET_Feiertage()
    {
        Assert.Equal(new DateOnly(2026, 4, 5), Sepa.Ostersonntag(2026));
        Assert.Equal(new DateOnly(2026, 12, 15), Sepa.FruehesterEinzug(new DateOnly(2026, 12, 11))); // Fr → Di
        Assert.Equal(new DateOnly(2026, 4, 8), Sepa.FruehesterEinzug(new DateOnly(2026, 4, 2))); // Karfreitag, Ostermontag
        Assert.Equal(new DateOnly(2026, 12, 28), Sepa.FruehesterEinzug(new DateOnly(2026, 12, 23))); // 24. ja, 25./26. Feiertag, dann Wochenende
        Assert.False(Sepa.Bankarbeitstag(new DateOnly(2027, 1, 1)));
        Assert.False(Sepa.Bankarbeitstag(new DateOnly(2026, 5, 1)));
    }

    [Fact]
    public void Bankverbindung_aus_der_Verwaltung_hat_Vorrang_vor_der_Konfiguration()
    {
        var konfig = new VereinsDaten();
        var ohne = Bankverbindung.Zusammenfuehren(null, konfig);
        Assert.Equal(konfig.Iban, ohne.Iban);
        Assert.Equal(Bankverbindung.TestGlaeubigerId, ohne.GlaeubigerId);
        Assert.NotSame(konfig, ohne);

        var e = new BankEinstellung { Iban = Iban, Bic = "COBADEFFXXX", Bank = "Commerzbank", GlaeubigerId = "DE98ZZZ09999999999", Kontoinhaber = "SVW Kasse",
            VorlaufTage = 7, RuecklastschriftGebuehr = 3.5m };
        var mit = Bankverbindung.Zusammenfuehren(e, konfig);
        Assert.Equal("DE89 3704 0044 0532 0130 00", mit.Iban);
        Assert.Equal("Commerzbank", mit.Bank);
        Assert.Equal("SVW Kasse", mit.Glaeubiger);
        Assert.Equal(7, mit.LastschriftVorlaufTage);
        Assert.Equal(konfig.Name, mit.Name); // Briefkopf bleibt aus der Konfiguration

        Assert.Contains("glaeubigerId", Bankverbindung.Pruefen(new Bankverbindung.EinstellungRequest("X", Iban, "", "", "DE97ZZZ09999999999", 7, 0)).Keys);
        Assert.Contains("iban", Bankverbindung.Pruefen(new Bankverbindung.EinstellungRequest("X", "DE88370400440532013000", "", "", "DE98ZZZ09999999999", 7, 0)).Keys);
        Assert.Contains("vorlaufTage", Bankverbindung.Pruefen(new Bankverbindung.EinstellungRequest("X", Iban, "", "", "DE98ZZZ09999999999", 2, 0)).Keys);
        Assert.Contains("ruecklastschriftGebuehr", Bankverbindung.Pruefen(new Bankverbindung.EinstellungRequest("X", Iban, "", "", "DE98ZZZ09999999999", 5, 99)).Keys);
        Assert.Empty(Bankverbindung.Pruefen(new Bankverbindung.EinstellungRequest("X", Iban, "cobadeffxxx", "Bank", "DE98ZZZ09999999999", 5, 3)));
    }

    private static SepaLastschrift L(string e2e, decimal betrag, SequenzTyp seq, DateOnly datum, string bic = "", string zweck = "Rechnung") =>
        new(e2e, betrag, "M1001-01", new DateOnly(2026, 1, 5), seq, datum, "Jörg Müller-Lüdenscheidt", Iban, bic, zweck);

    [Fact]
    public void Pain008_Struktur_Summen_Sammler_und_Zeichensatz()
    {
        var d1 = new DateOnly(2026, 12, 20);
        var d2 = new DateOnly(2026, 12, 22);
        var langerZweck = "Rechnung 2026-00004 Beitragsrechnung 2026: Mitgliedsbeitrag Ordentliches Mitglied, Arbeitsdienst-Ersatz 6 h à 15 €, Liegeplatz Steg Ä Nr. 12";
        var datei = new SepaDatei("LS-20261213-093000", new DateTimeOffset(2026, 12, 13, 9, 30, 0, TimeSpan.FromHours(1)), "Segelverein »Weser« e.V.",
            "DE02 1203 0000 0000 2020 51", "BYLADEM1001", "DE98ZZZ09999999999",
            [L("2026-00001", 240m, SequenzTyp.FRST, d1, "COBADEFFXXX"), L("2026-00002", 120.5m, SequenzTyp.FRST, d1), L("2026-00003", 60m, SequenzTyp.RCUR, d1),
                L("2026-00004", 15.25m, SequenzTyp.RCUR, d2, zweck: langerZweck), L("2026-00005", 10m, SequenzTyp.OOFF, d2)]);
        var bytes = SepaXml.Erzeugen(datei);
        var xml = XDocument.Parse(System.Text.Encoding.UTF8.GetString(bytes));
        XNamespace ns = SepaXml.Namespace;
        Assert.Equal(ns + "Document", xml.Root!.Name);
        Assert.Equal("urn:iso:std:iso:20022:tech:xsd:pain.008.001.08", xml.Root.Name.NamespaceName);
        var initn = xml.Root.Element(ns + "CstmrDrctDbtInitn")!;
        var hdr = initn.Element(ns + "GrpHdr")!;
        Assert.Equal("5", hdr.Element(ns + "NbOfTxs")!.Value);
        Assert.Equal("445.75", hdr.Element(ns + "CtrlSum")!.Value);
        Assert.Equal("2026-12-13T09:30:00", hdr.Element(ns + "CreDtTm")!.Value);
        Assert.Equal("Segelverein Weser e.V.", hdr.Element(ns + "InitgPty")!.Element(ns + "Nm")!.Value);

        // Je Sequenz und Einzugstag ein Sammler: FRST/20., RCUR/20., RCUR/22., OOFF/22.
        var pmt = initn.Elements(ns + "PmtInf").ToList();
        Assert.Equal(4, pmt.Count);
        Assert.Equal(["FRST", "RCUR", "RCUR", "OOFF"], pmt.Select(p => p.Element(ns + "PmtTpInf")!.Element(ns + "SeqTp")!.Value));
        Assert.Equal(["2026-12-20", "2026-12-20", "2026-12-22", "2026-12-22"], pmt.Select(p => p.Element(ns + "ReqdColltnDt")!.Value));
        Assert.Equal(pmt.Count, pmt.Select(p => p.Element(ns + "PmtInfId")!.Value).Distinct().Count());
        foreach (var p in pmt)
        {
            var tx = p.Elements(ns + "DrctDbtTxInf").ToList();
            Assert.Equal(tx.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), p.Element(ns + "NbOfTxs")!.Value);
            Assert.Equal(tx.Sum(t => decimal.Parse(t.Element(ns + "InstdAmt")!.Value, System.Globalization.CultureInfo.InvariantCulture)),
                decimal.Parse(p.Element(ns + "CtrlSum")!.Value, System.Globalization.CultureInfo.InvariantCulture));
            // Reihenfolge laut XSD.
            Assert.Equal(["PmtInfId", "PmtMtd", "NbOfTxs", "CtrlSum", "PmtTpInf", "ReqdColltnDt", "Cdtr", "CdtrAcct", "CdtrAgt", "ChrgBr", "CdtrSchmeId"],
                p.Elements().Select(e => e.Name.LocalName).Where(n => n != "DrctDbtTxInf"));
            Assert.Equal("CORE", p.Element(ns + "PmtTpInf")!.Element(ns + "LclInstrm")!.Element(ns + "Cd")!.Value);
            Assert.Equal("SEPA", p.Element(ns + "PmtTpInf")!.Element(ns + "SvcLvl")!.Element(ns + "Cd")!.Value);
            Assert.Equal("DE02120300000000202051", p.Element(ns + "CdtrAcct")!.Descendants(ns + "IBAN").Single().Value);
            Assert.Equal("BYLADEM1001", p.Element(ns + "CdtrAgt")!.Descendants(ns + "BICFI").Single().Value);
            Assert.Equal("DE98ZZZ09999999999", p.Element(ns + "CdtrSchmeId")!.Descendants(ns + "Id").Last().Value);
            Assert.Equal("SEPA", p.Element(ns + "CdtrSchmeId")!.Descendants(ns + "Prtry").Single().Value);
            foreach (var t in tx)
            {
                Assert.Equal(["PmtId", "InstdAmt", "DrctDbtTx", "DbtrAgt", "Dbtr", "DbtrAcct", "RmtInf"], t.Elements().Select(e => e.Name.LocalName));
                Assert.Equal("EUR", t.Element(ns + "InstdAmt")!.Attribute("Ccy")!.Value);
                var mandat = t.Descendants(ns + "MndtRltdInf").Single();
                Assert.Equal("M1001-01", mandat.Element(ns + "MndtId")!.Value);
                Assert.Equal("2026-01-05", mandat.Element(ns + "DtOfSgntr")!.Value);
                Assert.Equal("false", mandat.Element(ns + "AmdmntInd")!.Value);
                Assert.Equal("Joerg Mueller-Luedenscheidt", t.Element(ns + "Dbtr")!.Element(ns + "Nm")!.Value);
                Assert.Equal(Iban, t.Element(ns + "DbtrAcct")!.Descendants(ns + "IBAN").Single().Value);
            }
        }

        var alle = initn.Descendants(ns + "DrctDbtTxInf").ToList();
        Assert.Equal(["2026-00001", "2026-00002", "2026-00003", "2026-00004", "2026-00005"],
            alle.Select(t => t.Element(ns + "PmtId")!.Element(ns + "EndToEndId")!.Value).Order(StringComparer.Ordinal));
        var mitBic = alle.Single(t => t.Descendants(ns + "EndToEndId").Single().Value == "2026-00001");
        Assert.Equal("COBADEFFXXX", mitBic.Element(ns + "DbtrAgt")!.Descendants(ns + "BICFI").Single().Value);
        var ohneBic = alle.Single(t => t.Descendants(ns + "EndToEndId").Single().Value == "2026-00002");
        Assert.Equal("NOTPROVIDED", ohneBic.Element(ns + "DbtrAgt")!.Element(ns + "FinInstnId")!.Element(ns + "Othr")!.Element(ns + "Id")!.Value);
        var ustrd = alle.Single(t => t.Descendants(ns + "EndToEndId").Single().Value == "2026-00004").Descendants(ns + "Ustrd").Single().Value;
        Assert.True(ustrd.Length <= 140);
        Assert.StartsWith("Rechnung 2026-00004", ustrd, StringComparison.Ordinal);
        Assert.Contains("Ae", ustrd, StringComparison.Ordinal);

        // Alle Texte im SEPA-Zeichensatz, Namen höchstens 70 Zeichen.
        foreach (var e in xml.Descendants().Where(e => !e.HasElements))
        {
            Assert.All(e.Value, c => Assert.True(Sepa.Erlaubt(c), $"{e.Name.LocalName}: Zeichen „{c}“"));
        }

        Assert.All(xml.Descendants(ns + "Nm"), n => Assert.True(n.Value.Length <= 70));
        Assert.All(xml.Descendants(ns + "EndToEndId").Concat(xml.Descendants(ns + "MsgId")).Concat(xml.Descendants(ns + "PmtInfId")),
            n => Assert.True(n.Value.Length <= 35));
        Assert.NotEqual(0xEF, bytes[0]); // ohne BOM
    }

    [Fact]
    public void Ki_und_Protokoll_kennen_keine_Lastschriftlaeufe_im_Klartext()
    {
        var json = AssistentWerkzeuge.Serialisieren(new
        {
            Rechnung = "2026-00001",
            Einzug = new { EndToEndId = "2026-00001", Verwendungszweck = "Rechnung 2026-00001" },
            Rueckgaben = new[] { new { Grund = "AM04", EndToEndId = "2026-00001" } },
            OnlineIp = "203.0.113.7", GlaeubigerIban = Iban,
        });
        Assert.DoesNotContain("203.0.113.7", json, StringComparison.Ordinal);
        Assert.DoesNotContain("DE89", json, StringComparison.Ordinal);
        Assert.DoesNotContain("AM04", json, StringComparison.Ordinal);
        Assert.DoesNotContain("Verwendungszweck", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("OnlineText", Verein.Data.Protokollierung.ProtokollRegistry.Typen[typeof(Lastschriftmandat)].Ignorieren);
    }

    // ---------- gegen die echte API ----------

    private sealed record Start(TestApp App, HttpClient Kasse, Guid KontoId, Guid MitgliedId, Guid MandatId);

    private static async Task<Start> StartAsync(bool mitMandat = true)
    {
        var app = new TestApp();
        var ich = await app.KontoAsync("kasse@verein.test", "Karl Kasse");
        (await app.Als(ich, Rechte.SystemModule).PutAsJsonAsync("/api/module/beitraege", new { aktiv = true })).EnsureSuccessStatusCode();
        var m = new Mitglied { Vorname = "Gesa", Nachname = "Peters", Mitgliedsnummer = 1001, Eintritt = new DateOnly(2020, 1, 1), Email = "gesa@example.org" };
        await app.MitDbAsync(async db =>
        {
            db.Mitglieder.Add(m);
            await db.SaveChangesAsync();
        });
        var kasse = app.Als(ich, Rechte.BeitraegeLesen, Rechte.BeitraegeBearbeiten);
        var mandatId = Guid.Empty;
        if (mitMandat)
        {
            var u = await UebersichtAsync(await kasse.PostAsJsonAsync($"{Basis}/mitglied/{m.Id}/mandate", new
            {
                unterschrieben = Heute.AddDays(-30), iban = Iban, bic = "", art = "Wiederkehrend", lastschriftAktivieren = true,
            }));
            mandatId = u.Mandate.Single().Id;
        }

        return new Start(app, kasse, ich, m.Id, mandatId);
    }

    private static async Task<Lastschriftmandate.Uebersicht> UebersichtAsync(HttpResponseMessage r)
    {
        Assert.True(r.StatusCode == HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<Lastschriftmandate.Uebersicht>(Json))!;
    }

    private static async Task<T> LesenAsync<T>(HttpResponseMessage r)
    {
        Assert.True(r.StatusCode == HttpStatusCode.OK, $"{r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
        return (await r.Content.ReadFromJsonAsync<T>(Json))!;
    }

    /// <summary>Versendete Lastschrift-Rechnung mit einer Forderung.</summary>
    private static async Task<Guid> RechnungAsync(TestApp app, Guid mitglied, Guid mandat, string nummer, decimal betrag, DateOnly faellig)
    {
        var inhalt = new RechnungInhalt(nummer, faellig.AddDays(-14), faellig, 1001, "Gesa Peters", "", "", "gesa@example.org",
            [new RechnungPosition("Mitgliedsbeitrag", Herkunft.Beitrag, betrag, 0)], RechnungArt.Beitrag, Zahlweg.Lastschrift);
        var r = new Rechnung
        {
            Nummer = nummer, Jahr = faellig.Year, MitgliedId = mitglied, Status = RechnungStatus.Versendet, Erstellt = DateTimeOffset.UtcNow, Datum = faellig.AddDays(-14),
            Faellig = faellig, Zahlweg = Zahlweg.Lastschrift, MandatId = mandat, Betrag = betrag, Inhalt = JsonSerializer.Serialize(inhalt),
        };
        await app.MitDbAsync(async db =>
        {
            db.Rechnungen.Add(r);
            db.Sollbuchungen.Add(new Sollbuchung { MitgliedId = mitglied, Jahr = faellig.Year, Herkunft = Herkunft.Beitrag, Zweck = "Mitgliedsbeitrag", Betrag = betrag,
                Faellig = faellig, RechnungId = r.Id });
            await db.SaveChangesAsync();
        });
        return r.Id;
    }

    [Fact]
    public async Task Bankverbindung_in_der_Verwaltung_speichern_zuruecksetzen_und_Rechte()
    {
        var (app, kasse, _, _, _) = await StartAsync(mitMandat: false);
        await using var aufraeumen = app;
        var dto = await LesenAsync<Bankverbindung.EinstellungDto>(await kasse.GetAsync("/api/beitraege/bankverbindung"));
        Assert.Equal(Bankverbindung.QuelleKonfiguration, dto.Quelle);
        Assert.True(dto.TestGlaeubigerIdAktiv);
        Assert.Null(dto.GlaeubigerIdFehler);

        var falsch = await kasse.PutAsJsonAsync("/api/beitraege/bankverbindung", new
        {
            kontoinhaber = "SVW", iban = Iban, bic = "", bank = "", glaeubigerId = "DE97ZZZ09999999999", vorlaufTage = 7, ruecklastschriftGebuehr = 0,
        });
        Assert.Equal(HttpStatusCode.BadRequest, falsch.StatusCode);

        // Echte (gültig gebildete) ID: DE + Prüfziffern + ZZZ + 0 + 10 Ziffern.
        var gid = GueltigeGlaeubigerId("0123456789");
        dto = await LesenAsync<Bankverbindung.EinstellungDto>(await kasse.PutAsJsonAsync("/api/beitraege/bankverbindung", new
        {
            kontoinhaber = "Segelverein Weser e.V.", iban = "de89 3704 0044 0532 0130 00", bic = "cobadeffxxx", bank = "Commerzbank", glaeubigerId = gid,
            vorlaufTage = 7, ruecklastschriftGebuehr = 3.5m,
        }));
        Assert.Equal(Bankverbindung.QuelleVerwaltung, dto.Quelle);
        Assert.False(dto.TestGlaeubigerIdAktiv);
        Assert.Equal("DE89 3704 0044 0532 0130 00", dto.Wirksam.Iban);
        Assert.Equal(gid, dto.Wirksam.GlaeubigerId);
        Assert.Equal(7, dto.Wirksam.VorlaufTage);
        Assert.Equal("Karl Kasse", dto.GeaendertVon);

        // Rechnungstexte lesen die Verwaltung.
        var verein = await app.MitDbAsync(db => Bankverbindung.VereinsDatenAsync(db, new AppOptions(), default));
        var r = new RechnungInhalt("2026-00001", Heute, Heute.AddDays(14), 1001, "Gesa Peters", "", "", "", [new RechnungPosition("Beitrag", Herkunft.Beitrag, 10, 0)]);
        Assert.Contains("IBAN DE89 3704 0044 0532 0130 00, BIC COBADEFFXXX (Commerzbank)", Rechnungen.MailText(r, 2026, new AppOptions(), verein), StringComparison.Ordinal);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(Verein.Api.Dokumente.RechnungPdf.Erzeugen(r, 2026, verein), 0, 4));
        Assert.Equal(7, Lastschriftmandate.Ziel(Zahlweg.Lastschrift, 14, verein.LastschriftVorlaufTage));

        var protokoll = await app.MitDbAsync(db => db.Protokoll.Where(p => p.ObjektTyp == nameof(BankEinstellung)).ToListAsync());
        Assert.NotEmpty(protokoll);

        var leser = app.Als(Guid.NewGuid(), Rechte.BeitraegeLesen);
        var gelesen = await LesenAsync<Bankverbindung.EinstellungDto>(await leser.GetAsync("/api/beitraege/bankverbindung"));
        Assert.False(gelesen.DarfBearbeiten);
        Assert.Equal(HttpStatusCode.Forbidden, (await leser.PutAsJsonAsync("/api/beitraege/bankverbindung", new { iban = Iban })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await leser.DeleteAsync("/api/beitraege/bankverbindung")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Als(Guid.NewGuid()).GetAsync("/api/beitraege/bankverbindung")).StatusCode);

        dto = await LesenAsync<Bankverbindung.EinstellungDto>(await kasse.DeleteAsync("/api/beitraege/bankverbindung"));
        Assert.Equal(Bankverbindung.QuelleKonfiguration, dto.Quelle);
        Assert.True(dto.TestGlaeubigerIdAktiv);
    }

    /// <summary>Deutsche Gläubiger-ID mit korrekten Prüfziffern zur nationalen Kennung.</summary>
    private static string GueltigeGlaeubigerId(string zehnZiffern)
    {
        for (var p = 0; p < 100; p++)
        {
            var id = $"DE{p:00}ZZZ0{zehnZiffern}";
            if (Sepa.GlaeubigerIdFehler(id) is null)
            {
                return id;
            }
        }

        throw new InvalidOperationException();
    }

    [Fact]
    public async Task Lastschriftlauf_ohne_Doppelte_gebucht_mit_Zahlungen_und_danach_RCUR()
    {
        var (app, kasse, _, mitglied, mandat) = await StartAsync();
        await using var aufraeumen = app;
        var r1 = await RechnungAsync(app, mitglied, mandat, "2026-00001", 240m, Heute.AddDays(3));

        var vorschau = await LesenAsync<Lastschrifteinzuege.VorschauDto>(await kasse.GetAsync($"{Basis}/einzuege/vorschau?bis={Heute.AddDays(14):yyyy-MM-dd}"));
        var zeile = Assert.Single(vorschau.Zeilen);
        Assert.Equal(SequenzTyp.FRST, zeile.Sequenz);
        Assert.True(zeile.Einzugsdatum >= Sepa.FruehesterEinzug(Heute));
        Assert.True(vorschau.TestGlaeubigerId);

        var lauf = await LesenAsync<Lastschrifteinzuege.DetailDto>(await kasse.PostAsJsonAsync($"{Basis}/einzuege", new { bis = Heute.AddDays(14) }));
        Assert.Equal(EinzugStatus.Erstellt, lauf.Lauf.Status);
        Assert.Equal(240m, lauf.Lauf.Summe);
        Assert.Equal("2026-00001", Assert.Single(lauf.Posten).EndToEndId);

        // Dieselbe Rechnung kommt nicht in einen zweiten Lauf.
        Assert.Equal(HttpStatusCode.Conflict, (await kasse.PostAsJsonAsync($"{Basis}/einzuege", new { bis = Heute.AddDays(14) })).StatusCode);
        Assert.Empty((await LesenAsync<Lastschrifteinzuege.VorschauDto>(await kasse.GetAsync($"{Basis}/einzuege/vorschau"))).Zeilen);

        // Datei: IBAN im Klartext, Protokoll vermerkt das Herunterladen ohne IBAN.
        var xmlAntwort = await kasse.GetAsync($"{Basis}/einzuege/{lauf.Lauf.Id}/xml");
        Assert.Equal(HttpStatusCode.OK, xmlAntwort.StatusCode);
        var xml = await xmlAntwort.Content.ReadAsStringAsync();
        Assert.Contains(Iban, xml, StringComparison.Ordinal);
        Assert.Contains("<SeqTp>FRST</SeqTp>", xml, StringComparison.Ordinal);
        Assert.Contains("<EndToEndId>2026-00001</EndToEndId>", xml, StringComparison.Ordinal);
        Assert.Equal(xml, await (await kasse.GetAsync($"{Basis}/einzuege/{lauf.Lauf.Id}/xml")).Content.ReadAsStringAsync()); // identisch neu erzeugt
        var export = await app.MitDbAsync(db => db.Protokoll.Where(p => p.Art == ProtokollArt.Export && p.ObjektId == lauf.Lauf.Id).ToListAsync());
        Assert.Equal(2, export.Count);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Als(Guid.NewGuid(), Rechte.BeitraegeLesen).GetAsync($"{Basis}/einzuege/{lauf.Lauf.Id}/xml")).StatusCode);

        // Storniert: Rechnung wieder frei; neuer Lauf.
        Assert.Equal(HttpStatusCode.BadRequest, (await kasse.PostAsJsonAsync($"{Basis}/einzuege/{lauf.Lauf.Id}/stornieren", new { grund = "" })).StatusCode);
        var storniert = await LesenAsync<Lastschrifteinzuege.DetailDto>(await kasse.PostAsJsonAsync($"{Basis}/einzuege/{lauf.Lauf.Id}/stornieren", new { grund = "Betrag falsch" }));
        Assert.Equal(EinzugStatus.Storniert, storniert.Lauf.Status);
        Assert.Equal(HttpStatusCode.Conflict, (await kasse.GetAsync($"{Basis}/einzuege/{lauf.Lauf.Id}/xml")).StatusCode);
        lauf = await LesenAsync<Lastschrifteinzuege.DetailDto>(await kasse.PostAsJsonAsync($"{Basis}/einzuege", new { bis = Heute.AddDays(14) }));
        Assert.Single(lauf.Posten);

        // Übergeben, dann gebucht: Zahlung mit Quelle Lastschrift, Mandat genutzt, Lauf gebucht.
        lauf = await LesenAsync<Lastschrifteinzuege.DetailDto>(await kasse.PostAsync($"{Basis}/einzuege/{lauf.Lauf.Id}/uebergeben", null));
        Assert.Equal(EinzugStatus.Uebergeben, lauf.Lauf.Status);
        lauf = await LesenAsync<Lastschrifteinzuege.DetailDto>(await kasse.PostAsJsonAsync($"{Basis}/einzuege/{lauf.Lauf.Id}/gebucht", new { datum = Heute }));
        Assert.Equal(EinzugStatus.Gebucht, lauf.Lauf.Status);
        Assert.Equal(PostenStatus.Gebucht, lauf.Posten[0].Status);
        var zahlungen = await app.MitDbAsync(db => db.Zahlungen.Where(z => z.EinzugPostenId == lauf.Posten[0].Id).ToListAsync());
        var z = Assert.Single(zahlungen);
        Assert.Equal((240m, Zahlungsquelle.Lastschrift), (z.Betrag, z.Quelle));
        var m = await app.MitDbAsync(db => db.Lastschriftmandate.AsNoTracking().SingleAsync(x => x.Id == mandat));
        Assert.Equal(lauf.Posten[0].Einzugsdatum, m.ErsterEinzug);
        Assert.Equal(lauf.Posten[0].Einzugsdatum, m.LetzteNutzung);
        Assert.Equal(HttpStatusCode.Conflict, (await kasse.PostAsJsonAsync($"{Basis}/einzuege/{lauf.Lauf.Id}/gebucht", new { datum = Heute })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await kasse.PostAsJsonAsync($"{Basis}/einzuege/{lauf.Lauf.Id}/stornieren", new { grund = "x" })).StatusCode);

        // Die nächste Rechnung auf dasselbe Mandat ist eine Folgelastschrift.
        await RechnungAsync(app, mitglied, mandat, "2026-00002", 60m, Heute.AddDays(5));
        var naechste = await LesenAsync<Lastschrifteinzuege.VorschauDto>(await kasse.GetAsync($"{Basis}/einzuege/vorschau"));
        Assert.Equal(SequenzTyp.RCUR, Assert.Single(naechste.Zeilen).Sequenz);

        // Die Rechnungsansicht kennt die Lastschrift.
        var detail = await LesenAsync<Rechnungen.DetailDto>(await kasse.GetAsync($"/api/beitraege/rechnungen/{r1}"));
        Assert.Equal(PostenStatus.Gebucht, detail.Einzug!.Status);
        Assert.Equal("2026-00001", detail.Einzug.EndToEndId);

        await KeineIbanImProtokollAsync(app);
    }

    [Fact]
    public async Task Ruecklastschrift_bucht_zurueck_legt_Gebuehr_an_und_Mahnwesen_sieht_sie_offen()
    {
        var (app, kasse, _, mitglied, mandat) = await StartAsync();
        await using var aufraeumen = app;
        await RechnungAsync(app, mitglied, mandat, "2026-00001", 240m, Heute.AddDays(-10));
        var lauf = await LesenAsync<Lastschrifteinzuege.DetailDto>(await kasse.PostAsJsonAsync($"{Basis}/einzuege", new { bis = Heute }));
        await LesenAsync<Lastschrifteinzuege.DetailDto>(await kasse.PostAsJsonAsync($"{Basis}/einzuege/{lauf.Lauf.Id}/gebucht", new { datum = Heute }));

        Assert.Equal(HttpStatusCode.BadRequest, (await kasse.PostAsJsonAsync($"{Basis}/ruecklastschrift", new { endToEndId = "2026-00001", grund = "XX99" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await kasse.PostAsJsonAsync($"{Basis}/ruecklastschrift", new { endToEndId = "2026-09999", grund = "AM04" })).StatusCode);
        var r = await LesenAsync<Lastschrifteinzuege.Ergebnis>(await kasse.PostAsJsonAsync($"{Basis}/ruecklastschrift",
            new { endToEndId = "2026-00001", datum = Heute, grund = "AM04", gebuehr = 3.5m, mailSenden = true }));
        Assert.True(r.Ok);
        Assert.False(r.MandatUngueltig);
        Assert.NotNull(r.GebuehrSollId);

        // Gegenbuchung: netto nichts bezahlt; Rechnung und Gebühr sind offen und mahnbar.
        var soll = await app.MitDbAsync(db => db.Sollbuchungen.Include(s => s.Zahlungen).Where(s => s.MitgliedId == mitglied).ToListAsync());
        var beitrag = soll.Single(s => s.Herkunft == Herkunft.Beitrag);
        Assert.Equal(0m, beitrag.Bezahlt);
        Assert.Equal(2, beitrag.Zahlungen.Count);
        Assert.Contains(beitrag.Zahlungen, z => z.Betrag == -240m && z.Bemerkung.Contains("AM04", StringComparison.Ordinal));
        var gebuehr = soll.Single(s => s.Herkunft == Herkunft.Ruecklastschrift);
        Assert.Equal(3.5m, gebuehr.Betrag);
        var kandidaten = await app.MitDbAsync(db => Mahnwesen.KandidatenAsync(db, Heute, new MahnOptions(), true, mitglied, null, default));
        Assert.Contains(kandidaten.Single().Posten, k => k.SollId == beitrag.Id);

        // AM04 lässt das Mandat bestehen; Mail an das Mitglied liegt im Postausgang (wird nicht verschickt).
        var md = await app.MitDbAsync(db => db.Lastschriftmandate.AsNoTracking().SingleAsync(x => x.Id == mandat));
        Assert.Equal(MandatStatus.Aktiv, md.Status);
        Assert.Null(md.ErsterEinzug); // die Erstlastschrift kam zurück → nächste wieder FRST
        var mail = await app.MitDbAsync(db => db.MailAusgang.SingleAsync(x => x.Anlass == "ruecklastschrift"));
        Assert.Equal("gesa@example.org", mail.An);
        Assert.Contains("Deckung unzureichend", mail.Text, StringComparison.Ordinal);
        Assert.Contains("3,50 €", mail.Text, StringComparison.Ordinal);
        Assert.Equal(MailStatus.Wartend, mail.Status);

        // Doppelt geht nicht.
        Assert.Equal(HttpStatusCode.Conflict, (await kasse.PostAsJsonAsync($"{Basis}/ruecklastschrift", new { endToEndId = "2026-00001", grund = "AM04" })).StatusCode);

        // Zweite Rückgabe mit MD06 (Widerspruch): Mandat unbrauchbar, Überweisung, Hinweis nach 2 Rückgaben in 12 Monaten.
        await RechnungAsync(app, mitglied, mandat, "2026-00002", 50m, Heute.AddDays(-5));
        lauf = await LesenAsync<Lastschrifteinzuege.DetailDto>(await kasse.PostAsJsonAsync($"{Basis}/einzuege", new { bis = Heute }));
        Assert.DoesNotContain(lauf.Posten, p => p.EndToEndId == "2026-00001"); // zurückgegebene Rechnung nicht erneut im Lauf
        await LesenAsync<Lastschrifteinzuege.DetailDto>(await kasse.PostAsJsonAsync($"{Basis}/einzuege/{lauf.Lauf.Id}/gebucht", new { datum = Heute }));
        r = await LesenAsync<Lastschrifteinzuege.Ergebnis>(await kasse.PostAsJsonAsync($"{Basis}/ruecklastschrift",
            new { endToEndId = "2026-00002", datum = Heute, grund = "MD06", mailSenden = false }));
        Assert.True(r.MandatUngueltig);
        Assert.True(r.Warnung);
        var u = await UebersichtAsync(await kasse.GetAsync($"{Basis}/mitglied/{mitglied}"));
        Assert.Equal(Zahlweg.Ueberweisung, u.Zahlungsweise);
        Assert.Equal(MandatStatus.Widerrufen, u.Mandate.Single().Status);
        Assert.Contains("MD06", u.Mandate.Single().WiderrufNotiz, StringComparison.Ordinal);
        Assert.True(u.RueckgabeWarnung);
        Assert.Equal(2, u.Rueckgaben!.Count);
        Assert.Single(await app.MitDbAsync(db => db.MailAusgang.Where(x => x.Anlass == "ruecklastschrift").ToListAsync()));

        // Rechte: nur mit „Beiträge bearbeiten“.
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Als(Guid.NewGuid(), Rechte.BeitraegeLesen)
            .PostAsJsonAsync($"{Basis}/ruecklastschrift", new { endToEndId = "2026-00002", grund = "AM04" })).StatusCode);
        await KeineIbanImProtokollAsync(app);
    }

    [Fact]
    public async Task Ruecklastschrift_AC04_ueber_den_Dienst_wie_ein_spaeterer_Kontoimport()
    {
        var (app, kasse, ich, mitglied, mandat) = await StartAsync();
        await using var aufraeumen = app;
        await RechnungAsync(app, mitglied, mandat, "2026-00007", 80m, Heute.AddDays(-3));
        var lauf = await LesenAsync<Lastschrifteinzuege.DetailDto>(await kasse.PostAsJsonAsync($"{Basis}/einzuege", new { bis = Heute }));

        var gebucht = await app.MitDbAsync(db => Lastschrifteinzuege.EinzugBestaetigenAsync(db, lauf.Lauf.Id, ["2026-00007"], Heute, null, DateTimeOffset.UtcNow, default));
        Assert.True(gebucht.Ok);
        var r = await app.MitDbAsync(db => Lastschrifteinzuege.RuecklastschriftErfassenAsync(db, "2026-00007", Heute, "AC04", 0, false, ich, DateTimeOffset.UtcNow,
            new AppOptions(), default));
        Assert.True(r.Ok);
        Assert.True(r.MandatUngueltig);
        Assert.Null(r.GebuehrSollId);
        var m = await app.MitDbAsync(db => db.Mitglieder.AsNoTracking().SingleAsync(x => x.Id == mitglied));
        Assert.Equal(Zahlweg.Ueberweisung, m.Zahlungsweise);
        Assert.Contains("Konto erloschen", (await app.MitDbAsync(db => db.Ereignisse.Where(e => e.MitgliedId == mitglied).Select(e => e.Text).ToListAsync()))
            .Aggregate("", (a, b) => a + b), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Mitglied_erteilt_Mandat_online_Kassenwart_bestaetigt_oder_lehnt_ab_Mitglied_widerruft()
    {
        var (app, kasse, _, mitglied, alt) = await StartAsync();
        await using var aufraeumen = app;
        var selbstKonto = await app.KontoAsync("gesa@verein.test", "Gesa Peters");
        var fremd = new Mitglied { Vorname = "Fritz", Nachname = "Fremd", Mitgliedsnummer = 1002, Eintritt = new DateOnly(2020, 1, 1) };
        await app.MitDbAsync(async db =>
        {
            (await db.Mitglieder.SingleAsync(x => x.Id == mitglied)).KontoId = selbstKonto;
            db.Mitglieder.Add(fremd);
            await db.SaveChangesAsync();
        });
        var selbst = app.Als(selbstKonto);

        var text = await LesenAsync<MandatOnline.MandatTextDto>(await selbst.GetAsync($"{Basis}/ich"));
        Assert.Contains("acht Wochen", text.Text, StringComparison.Ordinal);
        Assert.Contains("DE98ZZZ09999999999", text.Text, StringComparison.Ordinal);
        Assert.Contains("Ich ermächtige", text.Text, StringComparison.Ordinal);
        Assert.Equal("M1001-02", text.Mandatsreferenz);

        Assert.Equal(HttpStatusCode.BadRequest, (await selbst.PostAsJsonAsync($"{Basis}/ich/mandat", new { iban = Iban2, zustimmung = false })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await selbst.PostAsJsonAsync($"{Basis}/ich/mandat", new { iban = "DE88370400440532013000", zustimmung = true })).StatusCode);
        var u = await UebersichtAsync(await selbst.PostAsJsonAsync($"{Basis}/ich/mandat", new { kontoinhaber = "Gesa Peters", iban = Iban2, zustimmung = true }));
        Assert.True(u.DarfSelbst);
        var neu = Assert.Single(u.Mandate, x => x.Status == MandatStatus.ZuPruefen);
        Assert.Equal(MandatQuelle.Online, neu.Quelle);
        Assert.Equal(MandatStatus.Aktiv, u.Mandate.Single(x => x.Id == alt).Status); // altes bleibt bis zur Bestätigung
        var gespeichert = await app.MitDbAsync(db => db.Lastschriftmandate.AsNoTracking().SingleAsync(x => x.Id == neu.Id));
        Assert.Contains("acht Wochen", gespeichert.OnlineText, StringComparison.Ordinal);
        Assert.NotNull(gespeichert.OnlineErteiltAm);
        Assert.DoesNotContain("04300234", gespeichert.OnlineText, StringComparison.Ordinal);
        Assert.Contains(await app.MitDbAsync(db => db.MailAusgang.Where(x => x.Anlass == "lastschrift-mandat").Select(x => x.Betreff).ToListAsync()),
            b => b.Contains("eingegangen", StringComparison.Ordinal));

        // Kassenwart: Liste „zu prüfen“, Mitglied darf das nicht; dann bestätigen → altes widerrufen, neues aktiv.
        var liste = await LesenAsync<List<MandatOnline.PruefZeile>>(await kasse.GetAsync($"{Basis}/zu-pruefen"));
        Assert.Equal(neu.Id, Assert.Single(liste).MandatId);
        Assert.Equal(HttpStatusCode.Forbidden, (await selbst.GetAsync($"{Basis}/zu-pruefen")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await selbst.PostAsync($"{Basis}/mandate/{neu.Id}/bestaetigen", null)).StatusCode);
        u = await UebersichtAsync(await kasse.PostAsync($"{Basis}/mandate/{neu.Id}/bestaetigen", null));
        Assert.Equal(MandatStatus.Aktiv, u.Mandate.Single(x => x.Id == neu.Id).Status);
        Assert.Equal(MandatStatus.Widerrufen, u.Mandate.Single(x => x.Id == alt).Status);
        Assert.Equal(Zahlweg.Lastschrift, u.Zahlungsweise);
        Assert.Equal(HttpStatusCode.Conflict, (await kasse.PostAsync($"{Basis}/mandate/{neu.Id}/bestaetigen", null)).StatusCode);

        // Nächste Online-Erteilung wird abgelehnt (mit Grund); das bestätigte bleibt aktiv.
        u = await UebersichtAsync(await selbst.PostAsJsonAsync($"{Basis}/ich/mandat", new { iban = Iban, zustimmung = true }));
        var zweit = u.Mandate.Single(x => x.Status == MandatStatus.ZuPruefen);
        Assert.Equal(HttpStatusCode.BadRequest, (await kasse.PostAsJsonAsync($"{Basis}/mandate/{zweit.Id}/ablehnen", new { grund = "" })).StatusCode);
        u = await UebersichtAsync(await kasse.PostAsJsonAsync($"{Basis}/mandate/{zweit.Id}/ablehnen", new { grund = "Kontoinhaber passt nicht" }));
        Assert.Equal(MandatStatus.Abgelehnt, u.Mandate.Single(x => x.Id == zweit.Id).Status);
        Assert.Equal("Kontoinhaber passt nicht", u.Mandate.Single(x => x.Id == zweit.Id).Ablehnungsgrund);
        Assert.Equal(MandatStatus.Aktiv, u.Mandate.Single(x => x.Id == neu.Id).Status);

        // Fremde Mitglieder: weder sehen noch ändern; Konten ohne Mitglied haben kein „ich“.
        Assert.Equal(HttpStatusCode.NotFound, (await selbst.GetAsync($"{Basis}/mitglied/{fremd.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await selbst.PostAsJsonAsync($"{Basis}/mitglied/{fremd.Id}/mandate", new { iban = Iban })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await app.Als(Guid.NewGuid()).PostAsJsonAsync($"{Basis}/ich/mandat", new { iban = Iban, zustimmung = true })).StatusCode);

        // Höchstens drei Online-Erteilungen je Tag.
        Assert.Equal(HttpStatusCode.OK, (await selbst.PostAsJsonAsync($"{Basis}/ich/mandat", new { iban = Iban, zustimmung = true })).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await selbst.PostAsJsonAsync($"{Basis}/ich/mandat", new { iban = Iban, zustimmung = true })).StatusCode);

        // Widerruf durch das Mitglied: aktives widerrufen, offenes zurückgezogen, Überweisung, Mail.
        u = await UebersichtAsync(await selbst.PostAsync($"{Basis}/ich/widerruf", null));
        Assert.Equal(Zahlweg.Ueberweisung, u.Zahlungsweise);
        Assert.DoesNotContain(u.Mandate, x => x.Status is MandatStatus.Aktiv or MandatStatus.ZuPruefen);
        Assert.Equal(HttpStatusCode.Conflict, (await selbst.PostAsync($"{Basis}/ich/widerruf", null)).StatusCode);
        var mails = await app.MitDbAsync(db => db.MailAusgang.Where(x => x.Anlass == "lastschrift-mandat").Select(x => x.Betreff).ToListAsync());
        Assert.Contains(mails, b => b.Contains("bestätigt", StringComparison.Ordinal));
        Assert.Contains(mails, b => b.Contains("nicht übernommen", StringComparison.Ordinal));
        Assert.Contains(mails, b => b.Contains("widerrufen", StringComparison.Ordinal));

        var protokoll = await app.MitDbAsync(db => db.Protokoll.Where(p => p.ObjektTyp == nameof(Lastschriftmandat)).ToListAsync());
        Assert.Contains(protokoll, p => p.KontoId == selbstKonto);
        await KeineIbanImProtokollAsync(app);
    }

    private static async Task KeineIbanImProtokollAsync(TestApp app)
    {
        var eintraege = await app.MitDbAsync(db => db.Protokoll.AsNoTracking().ToListAsync());
        Assert.NotEmpty(eintraege);
        foreach (var e in eintraege)
        {
            var alles = e.Text + e.Aenderungen + e.ObjektName;
            Assert.DoesNotContain(IbanZiffern, alles, StringComparison.Ordinal);
            Assert.DoesNotContain("1904300234573201", alles, StringComparison.Ordinal);
            Assert.DoesNotContain("0532 0130", alles, StringComparison.Ordinal);
        }
    }
}
