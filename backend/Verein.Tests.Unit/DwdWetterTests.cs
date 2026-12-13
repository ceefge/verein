using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Security.Authentication;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Verein.Api.Tiden;

namespace Verein.Tests.Unit;

/// <summary>Wettervorhersage im Tidenkalender: MOSMIX-KML lesen, umrechnen, zu Tagen verdichten – ohne Internet (künstliche KML).</summary>
public class DwdWetterTests
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    /// <summary>KML nach dem Aufbau der MOSMIX_L-Stationsdateien; Werte je Element als Text (fehlend „-“).</summary>
    private static string Kml(string station, DateTimeOffset start, int stunden, IReadOnlyDictionary<string, Func<int, string>> elemente)
    {
        var sb = new StringBuilder();
        sb.Append("""
            <?xml version="1.0" encoding="ISO-8859-1" standalone="no"?>
            <kml:kml xmlns:dwd="https://opendata.dwd.de/weather/lib/pointforecast_dwd_extension_V1_0.xsd" xmlns:gx="http://www.google.com/kml/ext/2.2" xmlns:xal="urn:oasis:names:tc:ciq:xsdschema:xAL:2.0" xmlns:kml="http://www.opengis.net/kml/2.2" xmlns:atom="http://www.w3.org/2005/Atom">
            <kml:Document><kml:ExtendedData><dwd:ProductDefinition>
            <dwd:Issuer>Deutscher Wetterdienst</dwd:Issuer><dwd:ProductID>MOSMIX</dwd:ProductID>
            <dwd:GeneratingProcess>DWD MOSMIX hourly, Version 1.0</dwd:GeneratingProcess>
            """);
        sb.Append(CultureInfo.InvariantCulture, $"<dwd:IssueTime>{start.AddHours(-1):yyyy-MM-ddTHH:mm:ss}.000Z</dwd:IssueTime>");
        sb.Append("<dwd:ReferencedModel><dwd:Model dwd:name=\"ICON\" dwd:referenceTime=\"2026-10-24T18:00:00Z\"/></dwd:ReferencedModel><dwd:ForecastTimeSteps>");
        for (var i = 0; i < stunden; i++)
        {
            sb.Append(CultureInfo.InvariantCulture, $"<dwd:TimeStep>{start.AddHours(i):yyyy-MM-ddTHH:mm:ss}.000Z</dwd:TimeStep>");
        }

        sb.Append("</dwd:ForecastTimeSteps></dwd:ProductDefinition></kml:ExtendedData>");
        sb.Append(CultureInfo.InvariantCulture, $"<kml:Placemark><kml:name>{station}</kml:name><kml:description>BREMERHAVEN</kml:description><kml:ExtendedData>");
        foreach (var (name, wert) in elemente)
        {
            sb.Append(CultureInfo.InvariantCulture, $"<dwd:Forecast dwd:elementName=\"{name}\"><dwd:value>");
            for (var i = 0; i < stunden; i++)
            {
                sb.Append("     ").Append(wert(i));
            }

            sb.Append("</dwd:value></dwd:Forecast>");
        }

        sb.Append("</kml:ExtendedData><kml:Point><kml:coordinates>8.58,53.53,7.0</kml:coordinates></kml:Point></kml:Placemark></kml:Document></kml:kml>");
        return sb.ToString();
    }

    private static byte[] Kmz(string kml)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            var e = zip.CreateEntry("MOSMIX_L_2026102503_10129.kml");
            using var s = e.Open();
            var bytes = Encoding.Latin1.GetBytes(kml);
            s.Write(bytes);
        }

        return ms.ToArray();
    }

    private static string F(double x) => x.ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>Gleichmäßiges Wetter: 10 °C, trocken, 6 m/s aus West, 10 % Bewölkung.</summary>
    private static Dictionary<string, Func<int, string>> Ruhig() => new()
    {
        ["TTT"] = _ => F(283.15),
        ["RR1c"] = _ => F(0),
        ["FF"] = _ => F(6),
        ["FX1"] = _ => F(9),
        ["DD"] = _ => F(270),
        ["ww"] = _ => F(0),
        ["N"] = _ => F(10),
    };

    private static MosmixVorhersage Lesen(string kml)
    {
        using var ms = new MemoryStream(Kmz(kml));
        return DwdWetter.KmzLesen(ms);
    }

    [Fact]
    public void Kmz_wird_gelesen_und_fehlende_Werte_bleiben_leer()
    {
        var start = new DateTimeOffset(2026, 12, 13, 4, 0, 0, TimeSpan.Zero);
        var el = Ruhig();
        el["TTT"] = i => i == 2 ? "-" : F(273.15 + i);
        el["RR1c"] = _ => "-";
        var v = Lesen(Kml("10129", start, 30, el));

        Assert.Equal("10129", v.Station);
        Assert.Equal("BREMERHAVEN", v.Name);
        Assert.Equal(new DateTimeOffset(2026, 12, 13, 3, 0, 0, TimeSpan.Zero), v.Ausgabe);
        Assert.Equal(30, v.Zeiten.Count);
        Assert.Equal(start, v.Zeiten[0]);
        Assert.Equal(TimeSpan.Zero, v.Zeiten[0].Offset);
        Assert.Equal(274.15, v.Wert("TTT", 1)!.Value, 3);
        Assert.Null(v.Wert("TTT", 2));
        Assert.Null(v.Wert("RR1c", 0));
        Assert.Null(v.Wert("SunD1", 0));

        var tage = DwdWetter.Tage(v, Berlin, new DateOnly(2026, 12, 13));
        Assert.Null(tage[0].RegenMm);
        Assert.Equal(0, tage[0].TempMin);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0.29, 0)]
    [InlineData(0.3, 1)]
    [InlineData(3.3, 2)]
    [InlineData(5.4, 3)]
    [InlineData(5.5, 4)]
    [InlineData(10.8, 6)]
    [InlineData(17.1, 7)]
    [InlineData(24.6, 10)]
    [InlineData(40, 12)]
    public void Beaufort_aus_Meter_je_Sekunde(double ms, int bft) => Assert.Equal(bft, DwdWetter.Beaufort(ms));

    [Fact]
    public void Umrechnungen()
    {
        Assert.Equal(0, DwdWetter.Celsius(273.15), 6);
        Assert.Equal(-10.5, DwdWetter.Celsius(262.65), 6);
        Assert.Equal(19, DwdWetter.Knoten(10));
        Assert.Equal(0, DwdWetter.Knoten(0));
        Assert.Equal("N", DwdWetter.Himmelsrichtung(0));
        Assert.Equal("N", DwdWetter.Himmelsrichtung(350));
        Assert.Equal("NO", DwdWetter.Himmelsrichtung(44));
        Assert.Equal("O", DwdWetter.Himmelsrichtung(90));
        Assert.Equal("SW", DwdWetter.Himmelsrichtung(225));
        Assert.Equal("NW", DwdWetter.Himmelsrichtung(315));
        Assert.Equal("N", DwdWetter.Himmelsrichtung(360));
    }

    [Fact]
    public void Tage_in_deutscher_Zeit_auch_bei_Zeitumstellung()
    {
        // 25.10.2026: Ende der Sommerzeit (03:00 MESZ → 02:00 MEZ), der Tag hat 25 Stunden.
        var start = new DateTimeOffset(2026, 10, 24, 22, 0, 0, TimeSpan.Zero); // 25.10. 00:00 MESZ
        var el = Ruhig();
        var spitze25 = new DateTimeOffset(2026, 10, 25, 23, 0, 0, TimeSpan.Zero); // 26.10. 00:00 MEZ: Stunde 23–24 Uhr des 25.
        var spitze26 = new DateTimeOffset(2026, 10, 26, 0, 0, 0, TimeSpan.Zero);  // 26.10. 01:00 MEZ
        el["TTT"] = i => start.AddHours(i) == spitze25 ? F(303.15) : start.AddHours(i) == spitze26 ? F(308.15) : F(283.15);
        el["RR1c"] = _ => F(0.1);
        var v = Lesen(Kml("10129", start, 72, el));

        var tage = DwdWetter.Tage(v, Berlin, new DateOnly(2026, 10, 25));
        Assert.Equal(new DateOnly(2026, 10, 25), tage[0].Datum);
        Assert.Equal(30, tage[0].TempMax);
        Assert.Equal(35, tage[1].TempMax);
        Assert.Equal(10, tage[1].TempMin);
        // 25 Stunden (01:00 MESZ bis 00:00 MEZ) zu 0,1 mm; Wert um 00:00 MESZ gehört zum 24.
        Assert.Equal(2.5, tage[0].RegenMm);
        // Acht Drei-Stunden-Abschnitte, der erste beginnt um 00:00 MESZ.
        Assert.Equal(8, tage[0].Abschnitte.Count);
        Assert.Equal(new DateTimeOffset(2026, 10, 25, 0, 0, 0, TimeSpan.FromHours(2)), tage[0].Abschnitte[0].Zeit);
        Assert.Equal(new DateTimeOffset(2026, 10, 25, 21, 0, 0, TimeSpan.FromHours(1)), tage[0].Abschnitte[7].Zeit);
    }

    [Fact]
    public void Vergangene_und_angebrochene_Tage()
    {
        var start = new DateTimeOffset(2026, 12, 13, 4, 0, 0, TimeSpan.Zero);
        var v = Lesen(Kml("10129", start, 240, Ruhig()));

        var tage = DwdWetter.Tage(v, Berlin, new DateOnly(2026, 12, 14), tage: 7);
        Assert.Equal(7, tage.Count);
        Assert.Equal(new DateOnly(2026, 12, 14), tage[0].Datum);

        // Letzter Tag mit nur wenigen Stunden fällt weg; heute zählt auch angebrochen.
        var alle = DwdWetter.Tage(v, Berlin, new DateOnly(2026, 12, 13));
        Assert.Equal(new DateOnly(2026, 12, 13), alle[0].Datum);
        Assert.Equal(new DateOnly(2026, 12, 22), alle[^1].Datum);
    }

    [Fact]
    public void Wind_Mittel_Boeen_und_Richtung()
    {
        var start = new DateTimeOffset(2026, 12, 13, 23, 0, 0, TimeSpan.Zero); // 14.12. 00:00
        var el = Ruhig();
        el["FF"] = _ => F(9);       // 5 Bft, 17 kn
        el["FX1"] = i => i == 3 ? F(20) : F(12); // Böe nachts 8 Bft, 39 kn
        el["DD"] = i => i % 2 == 0 ? F(350) : F(10);
        var tag = DwdWetter.Tage(Lesen(Kml("10129", start, 48, el)), Berlin, new DateOnly(2026, 12, 14))[0];

        Assert.Equal(5, tag.WindBft);
        Assert.Equal(17, tag.WindKn);
        Assert.Equal(8, tag.BoeBft);
        Assert.Equal(39, tag.BoeKn);
        Assert.Equal("N", tag.Richtung);
        Assert.True(tag.RichtungGrad is 0 or 1 or 359, $"{tag.RichtungGrad}");
    }

    [Fact]
    public void Regenwahrscheinlichkeit_aus_Zwoelfstundenwert_sonst_hoechster_Stundenwert()
    {
        var start = new DateTimeOffset(2026, 12, 13, 23, 0, 0, TimeSpan.Zero);
        var el = Ruhig();
        el["wwP"] = i => i == 10 ? F(40) : F(5);
        var ohne = DwdWetter.Tage(Lesen(Kml("10129", start, 48, el)), Berlin, new DateOnly(2026, 12, 14))[0];
        Assert.Equal(40, ohne.RegenRisiko);

        el["Rh00"] = i => start.AddHours(i).Hour == 18 ? F(70) : "-";
        var mit = DwdWetter.Tage(Lesen(Kml("10129", start, 48, el)), Berlin, new DateOnly(2026, 12, 14))[0];
        Assert.Equal(70, mit.RegenRisiko);
    }

    /// <summary>ww je lokaler Stunde (Stunde, die mit diesem Wert endet) für den 14.12.</summary>
    private static WetterTagDto TagMit(Func<int, int> ww, double wolken = 10)
    {
        var start = new DateTimeOffset(2026, 12, 13, 23, 0, 0, TimeSpan.Zero); // Wert 00:00 lokal
        var el = Ruhig();
        el["ww"] = i => F(ww(i)); // i = lokale Stunde des Wertes (0 = 00:00 des 14., zählt zum 13.)
        el["N"] = _ => F(wolken);
        return DwdWetter.Tage(Lesen(Kml("10129", start, 48, el)), Berlin, new DateOnly(2026, 12, 14))[0];
    }

    [Fact]
    public void Symbol_aus_markantestem_Wetter_tagsueber()
    {
        Assert.Equal("klar", TagMit(_ => 0).Symbol);
        Assert.Equal("bedeckt", TagMit(_ => 3, 95).Symbol);
        Assert.Equal("wolkig", TagMit(_ => 2, 60).Symbol);
        Assert.Equal("heiter", TagMit(_ => 1, 30).Symbol);

        // Drei Stunden Regen, ein einzelnes Gewitter → Regen; zwei Gewitterstunden → Gewitter.
        Assert.Equal("regen", TagMit(i => i is 10 or 11 or 12 ? 61 : i == 14 ? 95 : 2).Symbol);
        Assert.Equal("gewitter", TagMit(i => i is 10 or 11 or 12 ? 61 : i is 14 or 15 ? 95 : 2).Symbol);

        // Nachts zählt nicht für das Tagessymbol.
        Assert.Equal("klar", TagMit(i => i is 2 or 3 or 4 ? 63 : 0).Symbol);

        // Nebel nur am Morgen: Bewölkung; den halben Tag: Nebel.
        Assert.Equal("klar", TagMit(i => i is 7 or 8 ? 45 : 0).Symbol);
        Assert.Equal("nebel", TagMit(i => i is >= 7 and <= 14 ? 45 : 0).Symbol);

        Assert.Equal("schauer", TagMit(i => i is 12 or 13 ? 80 : 1).Symbol);
        Assert.Equal("schnee", TagMit(i => i is 12 or 13 ? 71 : 1).Symbol);
        Assert.Equal("spruehregen", TagMit(i => i is 12 or 13 ? 51 : 1).Symbol);
        Assert.Equal("schneeregen", TagMit(i => i is 12 or 13 ? 68 : 1).Symbol);

        // Abschnitt 12–15 Uhr zeigt schon ein einzelnes Gewitter.
        var t = TagMit(i => i == 14 ? 95 : 0);
        Assert.Equal("gewitter", t.Abschnitte.Single(a => a.Zeit.Hour == 12).Symbol);
    }

    [Theory]
    [InlineData(95, "gewitter")]
    [InlineData(57, "schneeregen")]
    [InlineData(86, "schnee")]
    [InlineData(82, "schauer")]
    [InlineData(75, "schnee")]
    [InlineData(65, "regen")]
    [InlineData(53, "spruehregen")]
    [InlineData(49, "nebel")]
    [InlineData(3, "")]
    public void Wetterschluessel(int ww, string symbol) => Assert.Equal(symbol, DwdWetter.Wetter(ww).Symbol);

    [Fact]
    public void Station_nach_Lage_oder_Einstellung()
    {
        var o = new WetterOptionen();
        Assert.Equal("10129", Wetterstationen.Fuer("bremerhaven_alter_leuchtturm", 53.545, 8.568, o));
        Assert.Equal("10224", Wetterstationen.Fuer("bremen_weserwehr", 53.06, 8.86, o));
        Assert.Equal("10131", Wetterstationen.Fuer("cuxhaven_steubenhoeft", 53.87, 8.72, o));
        Assert.Equal("10015", Wetterstationen.Fuer("helgoland_binnenhafen", 54.18, 7.89, o));
        Assert.Equal("10224", Wetterstationen.Fuer("unbekannt", null, null, o));

        o.Stationen["bremerhaven_alter_leuchtturm"] = "H123";
        o.Standard = "10131";
        Assert.Equal("H123", Wetterstationen.Fuer("bremerhaven_alter_leuchtturm", 53.545, 8.568, o));
        Assert.Equal("10131", Wetterstationen.Fuer("unbekannt", null, null, o));
    }

    private sealed class Fake(Func<int, HttpResponseMessage> antwort) : HttpMessageHandler
    {
        public int Aufrufe { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Aufrufe++;
            return Task.FromResult(antwort(Aufrufe));
        }
    }

    private static DwdWetter Dienst(HttpMessageHandler h) =>
        new(new HttpClient(new DwdHttp.TlsWiederholung { InnerHandler = h }), TimeProvider.System, NullLogger<DwdWetter>.Instance);

    [Fact]
    public async Task Abruf_wird_zwischengespeichert()
    {
        const string station = "T0001";
        DwdWetter.Vergessen(station);
        var kmz = Kmz(Kml(station, DateTimeOffset.UtcNow, 48, Ruhig()));
        var h = new Fake(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(kmz) });
        var dwd = Dienst(h);

        Assert.Equal(station, (await dwd.FuerAsync(station, default))?.Station);
        Assert.NotNull(await dwd.FuerAsync(station, default));
        Assert.Equal(1, h.Aufrufe);
    }

    [Fact]
    public async Task Ohne_DWD_kein_Wetter_aber_keine_Ausnahme()
    {
        const string station = "T0002";
        DwdWetter.Vergessen(station);
        var dwd = Dienst(new Fake(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError)));
        Assert.Null(await dwd.FuerAsync(station, default));

        const string kaputt = "T0003";
        DwdWetter.Vergessen(kaputt);
        var muell = Dienst(new Fake(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2, 3]) }));
        Assert.Null(await muell.FuerAsync(kaputt, default));
    }

    [Fact]
    public async Task TLS_Fehler_wird_einmal_wiederholt()
    {
        const string station = "T0004";
        DwdWetter.Vergessen(station);
        var kmz = Kmz(Kml(station, DateTimeOffset.UtcNow, 48, Ruhig()));
        var h = new Fake(n => n == 1
            ? throw new HttpRequestException("The SSL connection could not be established", new AuthenticationException("invalid session id"))
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(kmz) });

        Assert.NotNull(await Dienst(h).FuerAsync(station, default));
        Assert.Equal(2, h.Aufrufe);
    }

    [Fact]
    public void Handler_ohne_TLS_Wiederaufnahme()
    {
        using var h = DwdHttp.Handler();
        Assert.False(h.SslOptions.AllowTlsResume);
        Assert.Equal(TimeSpan.FromMinutes(2), h.PooledConnectionLifetime);
    }
}
