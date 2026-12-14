using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Verein.Api;
using Verein.Api.Tiden;
using Verein.Api.Tiden.Karte;

namespace Verein.Tests.Unit;

/// <summary>Ebenen der Karte im Tidenkalender: Seezeichen aus OSM-Tags, Windpfeile aus MOSMIX, Strömung aus Open-Meteo bzw. OGC API.</summary>
public class KarteEbenenTests
{
    private static Func<string, string?> Tags(params (string K, string V)[] t)
    {
        var d = t.ToDictionary(x => x.K, x => x.V);
        return k => d.TryGetValue(k, out var v) ? v : null;
    }

    // ---------- Seezeichen ----------

    [Fact]
    public void Seezeichen_aus_synthetischer_Overpass_Antwort()
    {
        const string json = """
            {"version":0.6,"elements":[
              {"type":"node","id":1,"lat":53.87,"lon":8.7,"tags":{"seamark:type":"buoy_lateral","seamark:name":"31","seamark:buoy_lateral:category":"starboard",
                "seamark:buoy_lateral:shape":"conical","seamark:buoy_lateral:colour":"green","seamark:topmark:shape":"cone, point up","seamark:topmark:colour":"green",
                "seamark:light:character":"Fl","seamark:light:group":"2","seamark:light:colour":"green","seamark:light:period":"9"}},
              {"type":"node","id":2,"lat":54.0,"lon":8.0,"tags":{"seamark:type":"buoy_cardinal","seamark:buoy_cardinal:category":"west","seamark:buoy_cardinal:shape":"pillar",
                "seamark:light:character":"Q","seamark:light:group":"9","seamark:light:colour":"white","seamark:light:period":"15"}},
              {"type":"node","id":3,"lat":54.1,"lon":8.1,"tags":{"seamark:type":"beacon_lateral","seamark:beacon_lateral:category":"port","seamark:beacon_lateral:shape":"stake",
                "seamark:topmark:shape":"cylinder"}},
              {"type":"node","id":4,"lat":54.2,"lon":8.2,"tags":{"seamark:type":"light_minor","name":"Mole Ost",
                "seamark:light:1:character":"Oc","seamark:light:1:colour":"white","seamark:light:1:period":"6",
                "seamark:light:2:character":"Oc","seamark:light:2:colour":"red","seamark:light:3:colour":"green"}},
              {"type":"node","id":5,"lat":54.18,"lon":7.88,"tags":{"seamark:type":"light_major","man_made":"lighthouse","seamark:name":"Helgoland",
                "seamark:light:character":"Fl","seamark:light:colour":"white","seamark:light:period":"5s"}},
              {"type":"node","id":6,"lat":54.3,"lon":8.3,"tags":{"seamark:type":"mooring"}},
              {"type":"node","id":7,"lat":54.4,"lon":8.4,"tags":{"seamark:type":"buoy_isolated_danger","seamark:buoy_isolated_danger:shape":"spar"}},
              {"type":"node","id":8,"lat":"x","lon":8.4,"tags":{"seamark:type":"buoy_special_purpose"}},
              {"type":"way","id":9}
            ]}
            """;
        var l = Seezeichen.Lesen(json);
        Assert.Equal(6, l.Count);

        var gruen = l[0];
        Assert.Equal(("tonne", "buoy_lateral", "starboard", "conical", "green"), (gruen.Art, gruen.Typ, gruen.Kategorie, gruen.Form, gruen.Farben));
        Assert.Equal(("cone, point up", "green", "G", "Fl(2) G 9s"), (gruen.Topp, gruen.ToppFarben, gruen.Licht, gruen.Kennung));
        Assert.False(gruen.Wichtig);

        // Kardinalzeichen ohne Farben und Toppzeichen: nach IALA ergänzt.
        var west = l[1];
        Assert.Equal(("yellow;black;yellow", "horizontal", "2 cones point together", "black"), (west.Farben, west.Muster, west.Topp, west.ToppFarben));
        Assert.Equal("Q(9) W 15s", west.Kennung);

        var bake = l[2];
        Assert.Equal(("bake", "red", "stake", "cylinder", ""), (bake.Art, bake.Farben, bake.Form, bake.Topp, bake.Kennung));
        Assert.Null(bake.Licht);

        // Sektorenfeuer: Kennung des ersten Sektors, Farben aller Sektoren.
        var mole = l[3];
        Assert.Equal(("feuer", "Mole Ost", "Oc WRG 6s", "WRG"), (mole.Art, mole.Name, mole.Kennung, mole.Licht));

        var turm = l[4];
        Assert.Equal(("leuchtturm", "Helgoland", "Fl W 5s"), (turm.Art, turm.Name, turm.Kennung));
        Assert.True(turm.Wichtig);

        var einzel = l[5];
        Assert.Equal(("black;red;black", "horizontal", "spar"), (einzel.Farben, einzel.Muster, einzel.Form));
    }

    [Fact]
    public void Seezeichen_Einordnung_Farben_und_Kennung()
    {
        Assert.Null(Seezeichen.Einordnen(54, 8, Tags(("seamark:type", "wreck"))));
        Assert.Null(Seezeichen.Einordnen(54, 8, Tags(("name", "Kirche"))));

        var turm = Seezeichen.Einordnen(54, 8, Tags(("man_made", "lighthouse"), ("name", "Roter Sand")))!;
        Assert.Equal(("leuchtturm", "light_major", "Roter Sand", true), (turm.Art, turm.Typ, turm.Name, turm.Wichtig));

        var schiff = Seezeichen.Einordnen(54, 8, Tags(("seamark:type", "light_vessel")))!;
        Assert.Equal(("feuerschiff", true), (schiff.Art, schiff.Wichtig));

        var anst = Seezeichen.Einordnen(54, 8, Tags(("seamark:type", "buoy_safe_water"), ("seamark:light:character", "LFl"), ("seamark:light:period", "10 s")))!;
        Assert.Equal(("red;white", "vertical", "LFl 10s"), (anst.Farben, anst.Muster, anst.Kennung));

        var abzweig = Seezeichen.Einordnen(54, 8, Tags(("seamark:type", "buoy_lateral"), ("seamark:buoy_lateral:category", "preferred_channel_port")))!;
        Assert.Equal(("red;green;red", "horizontal"), (abzweig.Farben, abzweig.Muster));

        Assert.Equal("Or", Seezeichen.Lichtfarben(Tags(("seamark:light:colour", "orange"))));
        Assert.Equal("WR", Seezeichen.Lichtfarben(Tags(("seamark:light:colour", "red;white"))));
        Assert.Equal("Fl(3) Y 12s", Seezeichen.Kennung(Tags(("seamark:light:character", "Fl(3)"), ("seamark:light:group", "3"), ("seamark:light:colour", "yellow"), ("seamark:light:period", "12"))));
        Assert.Equal(string.Empty, Seezeichen.Kennung(Tags()));

        var lang = Seezeichen.Einordnen(54, 8, Tags(("seamark:type", "buoy_special_purpose"), ("seamark:name", new string('x', 80))))!;
        Assert.Equal(60, lang.Name.Length);
        Assert.Equal("yellow", lang.Farben);
    }

    [Fact]
    public async Task Seezeichen_je_Kachel_und_wichtige_im_Ueberblick()
    {
        var dir = Path.Combine(Path.GetTempPath(), "verein-sz-" + Guid.NewGuid().ToString("N"));
        var o = Options.Create(new AppOptions { DatenVerzeichnis = dir, Karte = { AutoLaden = false } });
        using var s = new Seezeichen(o, new Fabrik(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError)), TimeProvider.System,
            NullLogger<Seezeichen>.Instance);
        Assert.False(s.Liste().Bereit);
        s.Setzen(
        [
            new SeezeichenDto(54.18, 7.88, "leuchtturm", "light_major", "Helgoland", "Fl W 5s", Wichtig: true),
            new SeezeichenDto(54.0, 8.0, "tonne", "buoy_cardinal", "", "Q(9) W 15s"),
            new SeezeichenDto(54.01, 8.02, "tonne", "buoy_lateral", "", ""),
        ]);
        var a = s.Liste();
        Assert.True(a.Bereit);
        Assert.Equal(3, a.Anzahl);
        Assert.Equal(8, a.KachelZoom);
        Assert.Equal("Helgoland", Assert.Single(a.Liste).Name);
        var (x, y) = Seezeichen.KachelVon(54.0, 8.0);
        Assert.Equal(2, s.Kachel(x, y).Count);
        Assert.Empty(s.Kachel(x + 5, y));
        await Task.CompletedTask;
    }

    // ---------- Wind ----------

    private static MosmixVorhersage Mosmix(DateTimeOffset ab, int stunden, Func<int, double?> ff, Func<int, double?> dd)
    {
        var zeiten = Enumerable.Range(1, stunden).Select(i => ab.AddHours(i)).ToList();
        return new MosmixVorhersage("10046", "KIEL", ab, zeiten, new Dictionary<string, double?[]>
        {
            ["FF"] = [.. Enumerable.Range(0, stunden).Select(ff)],
            ["DD"] = [.. Enumerable.Range(0, stunden).Select(dd)],
            ["FX1"] = [.. Enumerable.Range(0, stunden).Select(i => ff(i) * 1.5)],
        });
    }

    [Fact]
    public void Windreihe_waehlt_die_Stunde_ab_dem_Zeitschritt()
    {
        var start = new DateTimeOffset(2026, 12, 13, 14, 0, 0, TimeSpan.Zero);
        // MOSMIX ab 12 Uhr: Wert i steht am Ende der Stunde (13:00 + i h); FF = Index in m/s (bei 8 fehlend), DD = 10 · Index (bei 11: 366°).
        var v = Mosmix(start.AddHours(-2), 40, i => i == 8 ? null : i, i => i == 11 ? 366 : i * 10);
        var w = WindKarte.Werte(v, start, [.. Enumerable.Range(0, 17).Select(i => i * 3)]);
        Assert.Equal(17, w.Count);
        Assert.Equal(new WindKarte.WindWertDto(DwdWetter.Knoten(2), DwdWetter.Beaufort(2), 20, DwdWetter.Knoten(3)), w[0]); // jetzt: 14–15 Uhr
        Assert.Equal((DwdWetter.Knoten(5), 50), (w[1]!.Kn, w[1]!.Grad)); // +3 h: 17–18 Uhr
        Assert.Null(w[2]); // +6 h: FF fehlt
        Assert.Equal(6, w[3]!.Grad); // +9 h: 366° → 6°
        Assert.NotNull(w[12]); // +36 h: letzter vorhandener Wert
        Assert.All(w.Skip(13), Assert.Null); // ab +39 h keine Werte mehr
    }

    [Fact]
    public void Zeitschritte_Mosmix_und_naechster()
    {
        var t0 = new DateTimeOffset(2026, 12, 13, 0, 0, 0, TimeSpan.Zero);
        var stuendlich = Enumerable.Range(0, 5).Select(i => t0.AddHours(i)).ToList();
        Assert.Equal(1, Zeitschritte.MosmixIndex(stuendlich, t0));
        Assert.Equal(2, Zeitschritte.MosmixIndex(stuendlich, t0.AddMinutes(70)));
        Assert.Equal(-1, Zeitschritte.MosmixIndex(stuendlich, t0.AddHours(4)));
        Assert.Equal(-1, Zeitschritte.MosmixIndex([t0.AddHours(5)], t0));
        Assert.Equal(2, Zeitschritte.NaechsterIndex(stuendlich, t0.AddMinutes(110)));
        Assert.Equal(-1, Zeitschritte.NaechsterIndex(stuendlich, t0.AddHours(6)));
        Assert.Equal(new DateTimeOffset(2026, 12, 13, 13, 0, 0, TimeSpan.Zero), Zeitschritte.Start(new DateTimeOffset(2026, 12, 13, 14, 59, 0, TimeSpan.FromHours(1))));
        Assert.Equal(48, Zeitschritte.Stunden[^1]);
    }

    [Fact]
    public void Windstationen_der_Karte_mit_Konfiguration()
    {
        var o = new WetterOptionen
        {
            KartenStationen = [new KartenWindStation { Id = " 10156 ", Name = "Test", Breite = 53.8, Laenge = 10.7 }, new KartenWindStation { Id = "" }],
            KartenOhne = ["10224"],
        };
        var l = Wetterstationen.Karte(o);
        Assert.Contains(l, s => s.Id == "10046" && s.Name == "Kiel-Holtenau");
        Assert.Contains(l, s => s.Id == "10091");
        Assert.Contains(l, s => s.Id == "10156" && s.Name == "Test");
        Assert.DoesNotContain(l, s => s.Id == "10224");
        Assert.Equal(l.Count, l.Select(s => s.Id).Distinct().Count());
        // Die Zuordnung der Häfen bleibt bei den Nordseestationen.
        Assert.DoesNotContain(Wetterstationen.Liste, s => s.Id == "10046");
    }

    // ---------- Strömung ----------

    private const string OpenMeteoJson = """
        [
          {"latitude":54.0,"longitude":7.5,"utc_offset_seconds":0,"hourly_units":{"time":"iso8601","ocean_current_velocity":"km/h","ocean_current_direction":"°"},
           "hourly":{"time":["2026-12-13T14:00","2026-12-13T15:00","2026-12-13T17:00"],"ocean_current_velocity":[1.852,3.704,null],"ocean_current_direction":[90,370,180]}},
          {"latitude":53.5,"longitude":8.9,"utc_offset_seconds":0,"hourly_units":{"ocean_current_velocity":"km/h"},
           "hourly":{"time":["2026-12-13T14:00"],"ocean_current_velocity":[null],"ocean_current_direction":[null]}}
        ]
        """;

    [Fact]
    public void OpenMeteo_Antwort_lesen()
    {
        var r = OpenMeteoStroemung.Lesen(OpenMeteoJson);
        Assert.Equal(2, r.Count);
        Assert.Equal(2, r[0].Werte.Count);
        Assert.Equal(new DateTimeOffset(2026, 12, 13, 14, 0, 0, TimeSpan.Zero), r[0].Werte[0].Zeit);
        Assert.Equal(0.5144, r[0].Werte[0].Ms, 3); // 1,852 km/h = 1 kn
        Assert.Equal(10, r[0].Werte[1].GradNach);
        Assert.Empty(r[1].Werte); // Land

        // Ein einzelner Ort als Objekt, Zeit mit Versatz, Einheit m/s.
        var einzeln = OpenMeteoStroemung.Lesen("""
            {"latitude":54,"longitude":8,"utc_offset_seconds":3600,"hourly_units":{"ocean_current_velocity":"m/s"},
             "hourly":{"time":["2026-12-13T15:00"],"ocean_current_velocity":[1],"ocean_current_direction":[45]}}
            """);
        Assert.Equal(new DateTimeOffset(2026, 12, 13, 14, 0, 0, TimeSpan.Zero), Assert.Single(Assert.Single(einzeln).Werte).Zeit);

        Assert.Throws<InvalidDataException>(() => OpenMeteoStroemung.Lesen("""{"error":true,"reason":"Cannot initialize"}"""));
        Assert.Throws<InvalidDataException>(() => OpenMeteoStroemung.Lesen("""{"latitude":54,"longitude":8,"hourly_units":{"ocean_current_velocity":"furlong"}}"""));
    }

    [Fact]
    public void OgcFeatures_Antwort_lesen()
    {
        const string json = """
            {"type":"FeatureCollection","features":[
              {"type":"Feature","geometry":{"type":"Point","coordinates":[7.5,54.0]},"properties":{"time":"2026-12-13T14:00:00Z","speed":0.5,"direction":270}},
              {"type":"Feature","geometry":{"type":"Point","coordinates":[7.5,54.0]},"properties":{"time":"2026-12-13T13:00:00Z","speed":"0.25","direction":90}},
              {"type":"Feature","geometry":{"type":"Point","coordinates":[8.0,54.2]},"properties":{"time":"2026-12-13T14:00:00Z","u":0.3,"v":-0.4}},
              {"type":"Feature","geometry":{"type":"Point","coordinates":[8.5,54.2]},"properties":{"time":"kaputt","speed":1,"direction":1}},
              {"type":"Feature","geometry":null,"properties":{}}
            ]}
            """;
        var r = OgcStroemung.Lesen(json, new StroemungOptionen());
        Assert.Equal(2, r.Count);
        var a = r.Single(x => x.Laenge == 7.5);
        Assert.Equal(13, a.Werte[0].Zeit.Hour); // sortiert
        Assert.Equal(0.25, a.Werte[0].Ms);
        var b = r.Single(x => x.Laenge == 8.0);
        Assert.Equal(0.5, b.Werte[0].Ms, 6);
        Assert.Equal(143.13, b.Werte[0].GradNach, 1); // nach Südosten

        var woher = OgcStroemung.Lesen(json, new StroemungOptionen { RichtungNach = false, Einheit = "cm/s" });
        Assert.Equal(90, woher.Single(x => x.Laenge == 7.5).Werte[1].GradNach);
        Assert.Equal(0.005, woher.Single(x => x.Laenge == 7.5).Werte[1].Ms, 6);
        Assert.Throws<InvalidDataException>(() => OgcStroemung.Lesen("""{"type":"FeatureCollection"}""", new StroemungOptionen()));
    }

    [Fact]
    public void Raster_ueber_den_Seegebieten()
    {
        var p = Stroemung.Raster(new StroemungOptionen { Gebiete = ["7,54,8,54.4", "kaputt"], RasterLaenge = 0.5, RasterBreite = 0.2 });
        Assert.Equal(4, p.Count); // 2 × 2
        Assert.Contains((54.1, 7.25), p);
        Assert.NotEmpty(Stroemung.Raster(new StroemungOptionen()));
    }

    private static Stroemung Dienst(StroemungOptionen so, Func<HttpRequestMessage, HttpResponseMessage> antwort, TimeProvider? uhr = null) =>
        new(Options.Create(new AppOptions { Karte = { Stroemung = so } }), new Fabrik(antwort), uhr ?? TimeProvider.System, NullLogger<Stroemung>.Instance);

    [Fact]
    public async Task Stroemung_meldet_waehrend_des_Abrufs_wird_geladen_mit_Fortschritt()
    {
        var start = Zeitschritte.Start(DateTimeOffset.UtcNow);
        string Zeit(int h) => start.AddHours(h).UtcDateTime.ToString("yyyy-MM-ddTHH:mm", System.Globalization.CultureInfo.InvariantCulture);
        var json = $$$"""
            [
              {"latitude":54.1,"longitude":7.25,"utc_offset_seconds":0,"hourly_units":{"ocean_current_velocity":"km/h"},
               "hourly":{"time":["{{{Zeit(0)}}}"],"ocean_current_velocity":[1.852],"ocean_current_direction":[90]}},
              {"latitude":54.1,"longitude":7.75,"utc_offset_seconds":0,"hourly_units":{"ocean_current_velocity":"km/h"},
               "hourly":{"time":["{{{Zeit(0)}}}"],"ocean_current_velocity":[1.852],"ocean_current_direction":[90]}}
            ]
            """;
        using var tor = new ManualResetEventSlim(false);
        using var s = Dienst(new StroemungOptionen { Quelle = "OpenMeteo", Gebiete = ["7,54,8,54.2"], RasterLaenge = 0.5, RasterBreite = 0.2 }, _ =>
        {
            tor.Wait(TimeSpan.FromSeconds(30));
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        });
        var d = await s.AbrufenAsync(CancellationToken.None);
        Assert.True(d.Laedt);
        Assert.False(d.Verfuegbar);
        Assert.Equal(Stroemung.WirdGeladen, d.Hinweis);
        Assert.Equal(0, d.Fortschritt);
        tor.Set();
        await s.Aktualisieren();
        var fertig = await s.AbrufenAsync(CancellationToken.None);
        Assert.False(fertig.Laedt);
        Assert.True(fertig.Verfuegbar);
        Assert.Null(fertig.Fortschritt);
    }

    [Fact]
    public async Task Stroemung_aus_ist_nicht_aktiv()
    {
        var aufrufe = 0;
        using var s = Dienst(new StroemungOptionen(), _ =>
        {
            aufrufe++;
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var d = await s.AbrufenAsync(CancellationToken.None);
        Assert.False(d.Aktiv);
        Assert.False(d.Verfuegbar);
        Assert.Equal(0, aufrufe);
    }

    [Fact]
    public async Task Stroemung_bei_Fehler_nicht_verfuegbar_und_Pause()
    {
        var aufrufe = 0;
        using var s = Dienst(new StroemungOptionen { Quelle = "OpenMeteo", Gebiete = ["7,54,8,54.4"] }, _ =>
        {
            aufrufe++;
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        });
        var d = await s.AbrufenAsync(CancellationToken.None);
        Assert.True(d.Aktiv);
        Assert.False(d.Verfuegbar);
        Assert.Equal(Stroemung.NichtVerfuegbar, d.Hinweis);
        Assert.Empty(d.Punkte);
        await s.AbrufenAsync(CancellationToken.None);
        Assert.Equal(1, aufrufe); // zehn Minuten Pause nach dem Fehlschlag

        // Kaputte Antwort (kein JSON) ebenso.
        using var k = Dienst(new StroemungOptionen { Quelle = "OpenMeteo", Gebiete = ["7,54,8,54.4"] },
            _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>", Encoding.UTF8, "text/html") });
        Assert.False((await k.AbrufenAsync(CancellationToken.None)).Verfuegbar);

        // OgcFeatures ohne Adresse.
        using var o = Dienst(new StroemungOptionen { Quelle = "OgcFeatures" }, _ => new HttpResponseMessage(HttpStatusCode.OK));
        Assert.False((await o.AbrufenAsync(CancellationToken.None)).Verfuegbar);
    }

    [Fact]
    public async Task Stroemung_aus_OpenMeteo_mit_Zeitschritten_und_Landpunkten()
    {
        var jetzt = DateTimeOffset.UtcNow;
        var start = Zeitschritte.Start(jetzt);
        string Zeit(int h) => start.AddHours(h).UtcDateTime.ToString("yyyy-MM-ddTHH:mm", System.Globalization.CultureInfo.InvariantCulture);
        var json = $$$"""
            [
              {"latitude":54.1,"longitude":7.25,"utc_offset_seconds":0,"hourly_units":{"ocean_current_velocity":"km/h"},
               "hourly":{"time":["{{{Zeit(0)}}}","{{{Zeit(3)}}}"],"ocean_current_velocity":[1.852,3.704],"ocean_current_direction":[90,180]}},
              {"latitude":54.1,"longitude":7.75,"utc_offset_seconds":0,"hourly_units":{"ocean_current_velocity":"km/h"},
               "hourly":{"time":["{{{Zeit(0)}}}"],"ocean_current_velocity":[null],"ocean_current_direction":[null]}}
            ]
            """;
        var urls = new List<string>();
        using var s = Dienst(new StroemungOptionen { Quelle = "OpenMeteo", Gebiete = ["7,54,8,54.2"], RasterLaenge = 0.5, RasterBreite = 0.2 }, r =>
        {
            urls.Add(r.RequestUri!.ToString());
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        });
        var d = await s.AbrufenAsync(CancellationToken.None);
        Assert.True(d.Verfuegbar);
        Assert.StartsWith(OpenMeteoStroemung.Standard, urls[0], StringComparison.Ordinal);
        Assert.Contains("latitude=54.1,54.1&longitude=7.25,7.75", urls[0], StringComparison.Ordinal);
        Assert.Contains("hourly=ocean_current_velocity,ocean_current_direction", urls[0], StringComparison.Ordinal);
        Assert.Contains("cell_selection=nearest", urls[0], StringComparison.Ordinal);
        var p = Assert.Single(d.Punkte);
        Assert.Equal(49, p.Werte.Count);
        Assert.Equal(new Stroemung.StromWertDto(1.0, 90), p.Werte[0]);
        Assert.Equal(new Stroemung.StromWertDto(2.0, 180), p.Werte[3]);
        Assert.Null(p.Werte[6]);
        Assert.Contains("Open-Meteo", d.Quelle, StringComparison.Ordinal);

        // Innerhalb der Stunde aus dem Speicher.
        await s.AbrufenAsync(CancellationToken.None);
        Assert.Single(urls);
    }

    /// <summary>HttpClient-Fabrik mit fester Antwort.</summary>
    private sealed class Fabrik(Func<HttpRequestMessage, HttpResponseMessage> antwort) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new Handler(antwort));

        private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> antwort) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
                Task.FromResult(antwort(request));
        }
    }
}
