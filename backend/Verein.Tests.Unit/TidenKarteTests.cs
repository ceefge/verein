using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Clipper2Lib;
using Microsoft.Extensions.DependencyInjection;
using Verein.Api;
using Verein.Api.Tiden;
using Verein.Api.Tiden.Karte;
using Verein.Core.Tiden;

namespace Verein.Tests.Unit;

/// <summary>Seekarte im Tidenkalender: Kachelbau mit künstlichen Wasserflächen, Shapefile-Leser, Datenverzeichnis, Kachel- und Kartenendpunkt.</summary>
public class TidenKarteTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    /// <summary>Rechteck in Grad als Wasserfläche.</summary>
    private static WasserPolygon Rechteck(double west, double sued, double ost, double nord) =>
        WasserPolygon.AusGrad([[west, sued, ost, sued, ost, nord, west, nord]]);

    /// <summary>Kachel, die den Punkt enthält.</summary>
    private static (int X, int Y) KachelVon(double breite, double laenge, int z)
    {
        var t = WebMercator.KachelGroesse(z);
        return ((int)Math.Floor(WebMercator.X(laenge) / t), (int)Math.Floor(WebMercator.Y(breite) / t));
    }

    private static string TempDir() => Path.Combine(Path.GetTempPath(), "verein-karte-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Mercator_hin_und_zurueck()
    {
        Assert.Equal(54.18, WebMercator.Breite(WebMercator.Y(54.18)), 9);
        Assert.Equal(7.89, WebMercator.Laenge(WebMercator.X(7.89)), 9);
        Assert.Equal(WebMercator.X(8.0), WebMercator.XAusMeter(890555.926), 4);
        Assert.Equal(128, WebMercator.Y(0), 9);
    }

    [Fact]
    public void Gebiet_enthaelt_alle_Haefen_des_Katalogs_und_die_Ostsee_bis_Ruegen()
    {
        var g = KartenGebiet.Revier;
        Assert.True(g.Enthaelt(53.06, 8.81)); // Bremen
        Assert.True(g.Enthaelt(55.02, 8.44)); // List
        Assert.True(g.Enthaelt(53.09, 7.39)); // Papenburg
        Assert.True(g.Enthaelt(54.6, 13.4)); // Rügen
        Assert.True(g.Enthaelt(53.68, 6.67)); // Borkum
        Assert.False(g.HatKachel(8, 0, 0));
    }

    [Fact]
    public void Kachel_ganz_Wasser_ganz_Land_und_Kueste()
    {
        const int z = 8;
        var (x, y) = KachelVon(54.5, 7.5, z);
        var t = WebMercator.KachelGroesse(z);
        var wl = WebMercator.Laenge(x * t);
        var ol = WebMercator.Laenge((x + 1) * t);
        var nb = WebMercator.Breite(y * t);
        var sb = WebMercator.Breite((y + 1) * t);

        // Weit über die Kachel hinaus: ganz Wasser.
        var meer = Rechteck(wl - 1, sb - 1, ol + 1, nb + 1);
        Assert.Equal("{\"v\":1}", RevierKarteBau.Kachel([meer.Ringe], z, x, y));

        // Nichts: Land.
        Assert.Null(RevierKarteBau.Kachel([], z, x, y));

        // Westliche Hälfte Wasser: ein Ring, Küste nur die senkrechte Linie in der Mitte (Ränder fallen weg).
        var mitte = WebMercator.Laenge((x + 0.5) * t);
        var halb = Rechteck(wl - 1, sb - 1, mitte, nb + 1);
        var json = RevierKarteBau.Kachel([halb.Ringe], z, x, y);
        Assert.NotNull(json);
        using var doc = JsonDocument.Parse(json!);
        var ringe = doc.RootElement.GetProperty("w");
        Assert.Equal(1, ringe.GetArrayLength());
        var kueste = doc.RootElement.GetProperty("k");
        Assert.Equal(1, kueste.GetArrayLength());
        var linie = kueste[0].EnumerateArray().Select(e => e.GetInt32()).ToArray();
        Assert.Equal(4, linie.Length);
        Assert.All(new[] { linie[0], linie[2] }, v => Assert.InRange(v, 2047, 2049));
    }

    [Fact]
    public void Benachbarte_Teilpolygone_werden_vereinigt_und_vereinfacht()
    {
        const int z = 7;
        var (x, y) = KachelVon(54.3, 7.0, z);
        var t = WebMercator.KachelGroesse(z);
        // Zwei aneinanderstoßende Stücke (wie in den geteilten OSM-Daten), Ostkante mit vielen fast geraden Punkten.
        var a = new PathD { new(x * t - 1, y * t + (t * 0.2)), new(x * t + (t * 0.5), y * t + (t * 0.2)), new(x * t + (t * 0.5), y * t + (t * 0.8)), new(x * t - 1, y * t + (t * 0.8)) };
        var b = new PathD { new(x * t + (t * 0.5), y * t + (t * 0.2)) };
        for (var i = 0; i <= 100; i++)
        {
            // Zickzack um weniger als 0,05 Bildpunkte.
            b.Add(new PointD(x * t + (t * 0.7) + ((i % 2) * 0.05 / (1 << z)), y * t + (t * 0.2) + (t * 0.6 * i / 100)));
        }

        b.Add(new PointD(x * t + (t * 0.5), y * t + (t * 0.8)));
        var json = RevierKarteBau.Kachel([new PathsD { a }, new PathsD { b }], z, x, y);
        using var doc = JsonDocument.Parse(json!);
        var ringe = doc.RootElement.GetProperty("w");
        Assert.Equal(1, ringe.GetArrayLength());
        Assert.InRange(ringe[0].GetArrayLength() / 2, 4, 8);
        // Die Teilungslinie in der Mitte ist keine Küste.
        foreach (var l in doc.RootElement.GetProperty("k").EnumerateArray())
        {
            var p = l.EnumerateArray().Select(e => e.GetInt32()).ToArray();
            for (var i = 0; i + 3 < p.Length; i += 2)
            {
                Assert.False(p[i] == 2048 && p[i + 2] == 2048, "Teilungslinie als Küste");
            }
        }
    }

    [Fact]
    public void Ebene_liefert_nur_Kacheln_im_Gebiet_mit_Wasser()
    {
        var g = new KartenGebiet(7.0, 54.0, 8.0, 54.5);
        var meer = WasserPolygon.AusGrad([[6.5, 53.8, 8.5, 53.8, 8.5, 54.8, 6.5, 54.8], [7.4, 54.15, 7.4, 54.25, 7.6, 54.25, 7.6, 54.15]]);
        var ebene = RevierKarteBau.Ebene([meer], g, 9);
        var (x0, y0, x1, y1) = g.Kacheln(9);
        Assert.Equal((x1 - x0 + 1) * (y1 - y0 + 1), ebene.Count);
        Assert.Contains(ebene.Values, v => v == "{\"v\":1}");
        // Die Kachel mit der Insel hat Küste.
        var (ix, iy) = KachelVon(54.2, 7.5, 9);
        Assert.Contains("\"k\":[[", ebene[RevierKarteBau.Schluessel(ix, iy)], StringComparison.Ordinal);
    }

    /// <summary>Shapefile mit einem Polygon (Typ 5) in Bytes.</summary>
    private static byte[] Shapefile(double[][] ringe)
    {
        var punkte = ringe.Sum(r => r.Length / 2);
        var inhalt = 44 + (4 * ringe.Length) + (16 * punkte);
        var buf = new byte[100 + 8 + inhalt];
        BinaryPrimitives.WriteInt32BigEndian(buf, 9994);
        BinaryPrimitives.WriteInt32BigEndian(buf.AsSpan(24), buf.Length / 2);
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(32), 5);
        var xs = ringe.SelectMany(r => r.Where((_, i) => i % 2 == 0)).ToArray();
        var ys = ringe.SelectMany(r => r.Where((_, i) => i % 2 == 1)).ToArray();
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(36), xs.Min());
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(44), ys.Min());
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(52), xs.Max());
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(60), ys.Max());
        var s = buf.AsSpan(100);
        BinaryPrimitives.WriteInt32BigEndian(s, 1);
        BinaryPrimitives.WriteInt32BigEndian(s[4..], inhalt / 2);
        var c = s[8..];
        BinaryPrimitives.WriteInt32LittleEndian(c, 5);
        BinaryPrimitives.WriteDoubleLittleEndian(c[4..], xs.Min());
        BinaryPrimitives.WriteDoubleLittleEndian(c[12..], ys.Min());
        BinaryPrimitives.WriteDoubleLittleEndian(c[20..], xs.Max());
        BinaryPrimitives.WriteDoubleLittleEndian(c[28..], ys.Max());
        BinaryPrimitives.WriteInt32LittleEndian(c[36..], ringe.Length);
        BinaryPrimitives.WriteInt32LittleEndian(c[40..], punkte);
        var at = 0;
        for (var i = 0; i < ringe.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(c[(44 + (4 * i))..], at);
            at += ringe[i].Length / 2;
        }

        var p = 44 + (4 * ringe.Length);
        foreach (var v in ringe.SelectMany(r => r))
        {
            BinaryPrimitives.WriteDoubleLittleEndian(c[p..], v);
            p += 8;
        }

        return buf;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Shapefile_in_Grad_und_Mercator_wird_gelesen_und_gefiltert(bool meter)
    {
        double M(double grad, bool x) => x ? grad * 20037508.342789244 / 180
            : Math.Log(Math.Tan((90 + grad) * Math.PI / 360)) / (Math.PI / 180) * 20037508.342789244 / 180;
        double[] Ring(params double[] grad) => meter ? grad.Select((v, i) => M(v, i % 2 == 0)).ToArray() : grad;

        var drin = Shapefile([Ring(7, 54, 8, 54, 8, 55, 7, 55)]);
        using var ms = new MemoryStream(drin);
        var liste = RevierKarteBau.ShapefileLesen(ms, p => RevierKarteBau.Relevant(p, KartenGebiet.Revier, 5)).ToList();
        var p = Assert.Single(liste);
        Assert.Equal(WebMercator.X(7), p.MinX, 6);
        Assert.Equal(WebMercator.Y(55), p.MinY, 6);
        Assert.Equal(WebMercator.Y(54), p.MaxY, 6);
        Assert.Equal(4, p.Ringe[0].Count);

        // Weit außerhalb (Mittelmeer): nicht behalten.
        using var weg = new MemoryStream(Shapefile([Ring(15, 38, 16, 38, 16, 39, 15, 39)]));
        Assert.Empty(RevierKarteBau.ShapefileLesen(weg, p2 => RevierKarteBau.Relevant(p2, KartenGebiet.Revier, 5)));
    }

    [Fact]
    public void Wasserflaechen_speichern_und_laden()
    {
        var a = Rechteck(7, 54, 8, 55);
        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            RevierKarteBau.Speichern(w, [a]);
        }

        ms.Position = 0;
        using var r = new BinaryReader(ms);
        var b = Assert.Single(RevierKarteBau.Laden(r));
        Assert.Equal(a.MinX, b.MinX, 9);
        Assert.Equal(a.Ringe[0].Count, b.Ringe[0].Count);
    }

    [Fact]
    public void Datenverzeichnis_wird_angelegt_auch_relativ()
    {
        var dir = TempDir();
        var o = new AppOptions { DatenVerzeichnis = dir };
        var pfad = o.DatenPfad("karte");
        Assert.True(Directory.Exists(pfad));
        Assert.Equal(Path.Combine(dir, "karte"), pfad);
        Directory.Delete(dir, true);

        var relativ = "daten-test-" + Guid.NewGuid().ToString("N");
        var unter = new AppOptions { DatenVerzeichnis = relativ }.DatenPfad("karte");
        Assert.True(Path.IsPathRooted(unter));
        Assert.Equal(Path.Combine(Path.GetFullPath(relativ), "karte"), unter);
        Directory.Delete(Path.GetFullPath(relativ), true);
    }

    private static TestApp App(string dir) => new()
    {
        Ersetzen = s => s.PostConfigure<AppOptions>(o =>
        {
            o.DatenVerzeichnis = dir;
            o.Karte.AutoLaden = false;
        }),
    };

    [Fact]
    public async Task Kachelendpunkt_mit_ETag_und_404_ausserhalb()
    {
        var dir = TempDir();
        await using var app = App(dir);
        var c = app.Als(await app.KontoAsync());
        var (x, y) = KachelVon(54.18, 7.89, 8);

        // Noch nicht gebaut.
        var status = await c.GetFromJsonAsync<KartenStatus>("/api/tiden/karte/status", Json);
        Assert.False(status!.Bereit);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/tiden/karte/kachel/8/{x}/{y}")).StatusCode);

        var karte = app.Services.GetRequiredService<RevierKarte>();
        var insel = new[] { 7.85, 54.16, 7.85, 54.20, 7.92, 54.20, 7.92, 54.16 };
        await karte.BauenAsync([WasserPolygon.AusGrad([[3, 52.5, 16, 52.5, 16, 56.6, 3, 56.6], insel])], "test", null, CancellationToken.None);
        Assert.True(File.Exists(Path.Combine(dir, "karte", $"revier-v{RevierKarte.Format}", "z8.json.gz")));

        status = await c.GetFromJsonAsync<KartenStatus>("/api/tiden/karte/status", Json);
        Assert.True(status!.Bereit);
        Assert.Equal(5, status.MinZoom);
        Assert.Equal(10, status.MaxZoom);

        var res = await c.GetAsync($"/api/tiden/karte/kachel/8/{x}/{y}");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var etag = res.Headers.ETag;
        Assert.NotNull(etag);
        Assert.Contains("max-age", res.Headers.CacheControl!.ToString(), StringComparison.Ordinal);
        Assert.Contains("\"k\"", await res.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        using var wieder = new HttpRequestMessage(HttpMethod.Get, $"/api/tiden/karte/kachel/8/{x}/{y}");
        wieder.Headers.IfNoneMatch.Add(etag!);
        Assert.Equal(HttpStatusCode.NotModified, (await c.SendAsync(wieder)).StatusCode);

        // Offene See: ganz Wasser.
        var (sx, sy) = KachelVon(54.8, 5.0, 8);
        Assert.Equal("{\"v\":1}", await c.GetStringAsync($"/api/tiden/karte/kachel/8/{sx}/{sy}"));

        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/api/tiden/karte/kachel/8/0/0")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/tiden/karte/kachel/4/{x >> 4}/{y >> 4}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/tiden/karte/kachel/11/{x * 8}/{y * 8}")).StatusCode);

        // Ohne Anmeldung nichts.
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.CreateClient().GetAsync($"/api/tiden/karte/kachel/8/{x}/{y}")).StatusCode);
        Directory.Delete(dir, true);
    }

    [Fact]
    public async Task Karte_liefert_Haefen_mit_Lage_und_Wasserstand_der_naechsten_72_Stunden()
    {
        var dir = TempDir();
        await using var app = App(dir);
        var c = app.Als(await app.KontoAsync());
        var jetzt = DateTimeOffset.UtcNow;
        var ereignisse = Enumerable.Range(-2, 16)
            .Select(i => new BshEreignis(i % 2 == 0 ? TideArt.HW : TideArt.NW, jetzt.AddHours(6.2 * i), i % 2 == 0 ? 800 : 450, null)).ToList();
        await app.MitDbAsync(async db =>
        {
            db.TidePegel.Add(new TidePegel
            {
                Id = "helgoland_binnenhafen", Name = "Helgoland", Revier = "Helgoland und Nordfriesland", Breite = 54.18, Laenge = 7.89,
                SknUeberPnpCm = 500, BshEreignisse = JsonSerializer.Serialize(ereignisse, TidenDienst.Json),
            });
            db.TidePegel.Add(new TidePegel { Id = "ohne_lage", Name = "Ohne Lage", Revier = "Weser" });
            db.TidePegel.Add(new TidePegel { Id = "aus", Name = "Aus", Revier = "Weser", Breite = 53, Laenge = 8, Aktiv = false });
            await db.SaveChangesAsync();
        });

        var k = await c.GetFromJsonAsync<TidenKarte.KarteDto>("/api/tiden/karte", Json);
        var s = Assert.Single(k!.Stationen);
        Assert.Equal("helgoland_binnenhafen", s.Id);
        Assert.Equal(54.18, s.Breite);
        Assert.Equal("SKN", s.Bezug);
        Assert.Equal(TidenKarte.Stunden * 60 / TidenKarte.SchrittMinuten + 1, s.Cm.Count);
        Assert.All(s.Cm, v => Assert.InRange(v!.Value, -51, 301)); // 450…800 über PNP = −50…300 über SKN
        Assert.InRange(s.Ereignisse.Count, 11, 13);
        Assert.True(s.Start <= jetzt && jetzt - s.Start < TimeSpan.FromMinutes(30));
        Assert.False(k.Karte.Bereit);
    }

    [Fact]
    public void Seezeichen_aus_Overpass_lesen()
    {
        const string json = """
            {"elements":[
              {"type":"node","lat":54.1823,"lon":7.8826,"tags":{"man_made":"lighthouse","seamark:name":"Helgoland","seamark:light:character":"Fl","seamark:light:colour":"white","seamark:light:period":"5"}},
              {"type":"node","lat":54.0,"lon":7.5,"tags":{"seamark:type":"buoy_safe_water","seamark:name":"Elbe","seamark:light:character":"Iso","seamark:light:colour":"white","seamark:light:period":"8s"}},
              {"type":"node","lat":54.5,"lon":7.1,"tags":{"seamark:type":"light_vessel","seamark:light:1:character":"Fl","seamark:light:1:group":"2","seamark:light:1:colour":"red;white"}},
              {"type":"way","id":1}
            ]}
            """;
        var l = Seezeichen.Lesen(json);
        Assert.Equal(3, l.Count);
        Assert.Equal(("leuchtturm", "Helgoland", "Fl W 5s"), (l[0].Art, l[0].Name, l[0].Kennung));
        Assert.Equal(("tonne", "Iso W 8s"), (l[1].Art, l[1].Kennung));
        Assert.Equal(("feuerschiff", "Fl(2) R"), (l[2].Art, l[2].Kennung));
        Assert.Contains("lighthouse", Seezeichen.Abfrage(KartenGebiet.Revier), StringComparison.Ordinal);
    }
}
