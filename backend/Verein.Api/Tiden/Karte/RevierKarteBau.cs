using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using Clipper2Lib;

namespace Verein.Api.Tiden.Karte;

/// <summary>
/// Web-Mercator wie bei Kartenkacheln: die ganze Welt ist bei Zoom 0 genau <see cref="Welt"/> Einheiten breit, x nach Osten,
/// y nach Süden. Bei Zoom z entspricht eine Einheit 2^z Bildpunkten.
/// </summary>
public static class WebMercator
{
    public const double Welt = 256;

    /// <summary>Halber Erdumfang in EPSG:3857-Metern.</summary>
    public const double HalbMeter = 20037508.342789244;

    public static double X(double laenge) => (laenge + 180) / 360 * Welt;

    public static double Y(double breite)
    {
        var phi = Math.Clamp(breite, -85.05112878, 85.05112878) * Math.PI / 180;
        return (1 - (Math.Log(Math.Tan((Math.PI / 4) + (phi / 2))) / Math.PI)) / 2 * Welt;
    }

    public static double Laenge(double x) => (x / Welt * 360) - 180;

    public static double Breite(double y) => Math.Atan(Math.Sinh(Math.PI * (1 - (2 * y / Welt)))) * 180 / Math.PI;

    /// <summary>EPSG:3857-Meter in Welteinheiten.</summary>
    public static double XAusMeter(double mx) => (mx + HalbMeter) / (2 * HalbMeter) * Welt;

    public static double YAusMeter(double my) => (HalbMeter - my) / (2 * HalbMeter) * Welt;

    public static double KachelGroesse(int z) => Welt / (1 << z);
}

/// <summary>Kartengebiet in Grad (WGS 84).</summary>
public sealed record KartenGebiet(double West, double Sued, double Ost, double Nord)
{
    /// <summary>
    /// „Revier Nordsee/Ostsee“ vom IJsselmeer bis Stockholm: niederländische und deutsche Nordseeküste, Dänemark mit Skagerrak und
    /// Kattegat, die westliche und mittlere Ostsee mit Bornholm und den Schären vor Stockholm – enthält alle Häfen des Tidenkatalogs.
    /// </summary>
    public static readonly KartenGebiet Revier = new(3.5, 52.2, 19.5, 60.0);

    /// <summary>In Stücke von höchstens <paramref name="laenge"/> × <paramref name="breite"/> Grad (für Abfragen, die sonst zu groß werden).</summary>
    public IEnumerable<KartenGebiet> Teile(double laenge, double breite)
    {
        for (var s = Sued; s < Nord - 1e-9; s += breite)
        {
            for (var w = West; w < Ost - 1e-9; w += laenge)
            {
                yield return new KartenGebiet(w, s, Math.Min(Ost, w + laenge), Math.Min(Nord, s + breite));
            }
        }
    }

    /// <summary>Überschneidung mit einem anderen Gebiet; <c>null</c>, wenn sie sich nicht überschneiden.</summary>
    public KartenGebiet? Schnitt(KartenGebiet o)
    {
        ArgumentNullException.ThrowIfNull(o);
        var (w, s, e, n) = (Math.Max(West, o.West), Math.Max(Sued, o.Sued), Math.Min(Ost, o.Ost), Math.Min(Nord, o.Nord));
        return w < e && s < n ? new KartenGebiet(w, s, e, n) : null;
    }

    public bool Enthaelt(double breite, double laenge) => breite >= Sued && breite <= Nord && laenge >= West && laenge <= Ost;

    /// <summary>Kachelbereich (einschließlich) bei Zoom <paramref name="z"/>.</summary>
    public (int X0, int Y0, int X1, int Y1) Kacheln(int z)
    {
        var t = WebMercator.KachelGroesse(z);
        return ((int)Math.Floor(WebMercator.X(West) / t), (int)Math.Floor(WebMercator.Y(Nord) / t),
            (int)Math.Floor(WebMercator.X(Ost) / t), (int)Math.Floor(WebMercator.Y(Sued) / t));
    }

    public bool HatKachel(int z, int x, int y)
    {
        var (x0, y0, x1, y1) = Kacheln(z);
        return x >= x0 && x <= x1 && y >= y0 && y <= y1;
    }

    /// <summary>Von den Kacheln bei Zoom <paramref name="z"/> abgedeckte Fläche in Welteinheiten (minX, minY, maxX, maxY).</summary>
    public (double MinX, double MinY, double MaxX, double MaxY) Abdeckung(int z)
    {
        var t = WebMercator.KachelGroesse(z);
        var (x0, y0, x1, y1) = Kacheln(z);
        return (x0 * t, y0 * t, (x1 + 1) * t, (y1 + 1) * t);
    }
}

/// <summary>Eine Wasserfläche in Welteinheiten: Hülle und Ringe (äußere und Löcher mit entgegengesetztem Umlauf).</summary>
public sealed record WasserPolygon(double MinX, double MinY, double MaxX, double MaxY, PathsD Ringe)
{
    public static WasserPolygon Aus(PathsD ringe)
    {
        ArgumentNullException.ThrowIfNull(ringe);
        var b = Clipper.GetBounds(ringe);
        return new WasserPolygon(b.left, b.top, b.right, b.bottom, ringe);
    }

    /// <summary>Aus Ringen in Grad (je Ring abwechselnd Länge, Breite).</summary>
    public static WasserPolygon AusGrad(IEnumerable<double[]> ringe)
    {
        ArgumentNullException.ThrowIfNull(ringe);
        var paths = new PathsD();
        foreach (var r in ringe)
        {
            var p = new PathD(r.Length / 2);
            for (var i = 0; i + 1 < r.Length; i += 2)
            {
                p.Add(new PointD(WebMercator.X(r[i]), WebMercator.Y(r[i + 1])));
            }

            paths.Add(p);
        }

        return Aus(paths);
    }
}

/// <summary>
/// Baut aus den Wasserflächen von OpenStreetMap (osmdata.openstreetmap.de, © OpenStreetMap-Mitwirkende, ODbL) die Kacheln der
/// Seekarte: je Zoomstufe und Kachel (256 Bildpunkte) die Wasserflächen (zugeschnitten, vereinigt, auf etwa einen halben Bildpunkt
/// vereinfacht) und die Küstenlinie als Linienzüge – Koordinaten ganzzahlig in Kachelkoordinaten 0…<see cref="Ausdehnung"/>.
/// Land ist der Hintergrund. Form einer Kachel als JSON: <c>{"w":[[x,y,x,y,…],…],"k":[[…],…]}</c>, ganz Wasser <c>{"v":1}</c>,
/// ganz Land ohne Eintrag.
/// </summary>
public static class RevierKarteBau
{
    /// <summary>Ganzzahlige Koordinaten je Kachelkante (wie bei Vektorkacheln).</summary>
    public const int Ausdehnung = 4096;

    /// <summary>Rand um jede Kachel (Kachelkoordinaten), damit zwischen den Kacheln keine Haarlinien bleiben.</summary>
    public const int Rand = 64;

    /// <summary>Nachkommastellen für Clipper (Welteinheiten sind klein: bei Zoom 12 ist eine Kachel 1/16 Einheit breit).</summary>
    private const int Genauigkeit = 8;

    /// <summary>Vereinfachung in Bildpunkten.</summary>
    public const double ToleranzPx = 0.5;

    /// <summary>Nur die Polygone, die die Kacheln des Gebiets bei <paramref name="minZoom"/> (größte Abdeckung) berühren.</summary>
    public static bool Relevant(WasserPolygon p, KartenGebiet g, int minZoom)
    {
        ArgumentNullException.ThrowIfNull(p);
        ArgumentNullException.ThrowIfNull(g);
        var a = g.Abdeckung(minZoom);
        return p.MaxX >= a.MinX && p.MinX <= a.MaxX && p.MaxY >= a.MinY && p.MinY <= a.MaxY;
    }

    /// <summary>Alle Kacheln einer Zoomstufe mit Inhalt (Schlüssel „x_y“ → JSON).</summary>
    public static Dictionary<string, string> Ebene(IReadOnlyList<WasserPolygon> wasser, KartenGebiet gebiet, int z, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(wasser);
        ArgumentNullException.ThrowIfNull(gebiet);
        var t = WebMercator.KachelGroesse(z);
        var tol = ToleranzPx / (1 << z);
        var (x0, y0, x1, y1) = gebiet.Kacheln(z);

        // Je Kachel die Polygone, deren Hülle sie berührt; vorher je Ebene einmal vereinfacht.
        var eimer = new Dictionary<(int, int), List<PathsD>>();
        foreach (var p in wasser)
        {
            ct.ThrowIfCancellationRequested();
            var ax = Math.Max(x0, (int)Math.Floor(p.MinX / t));
            var bx = Math.Min(x1, (int)Math.Floor(p.MaxX / t));
            var ay = Math.Max(y0, (int)Math.Floor(p.MinY / t));
            var by = Math.Min(y1, (int)Math.Floor(p.MaxY / t));
            if (ax > bx || ay > by)
            {
                continue;
            }

            var einfach = Clipper.SimplifyPaths(p.Ringe, tol / 2);
            for (var x = ax; x <= bx; x++)
            {
                for (var y = ay; y <= by; y++)
                {
                    if (!eimer.TryGetValue((x, y), out var liste))
                    {
                        eimer[(x, y)] = liste = [];
                    }

                    liste.Add(einfach);
                }
            }
        }

        var erg = new Dictionary<string, string>();
        foreach (var ((x, y), liste) in eimer)
        {
            ct.ThrowIfCancellationRequested();
            if (Kachel(liste, z, x, y) is { } json)
            {
                erg[Schluessel(x, y)] = json;
            }
        }

        return erg;
    }

    public static string Schluessel(int x, int y) => string.Create(CultureInfo.InvariantCulture, $"{x}_{y}");

    /// <summary>Eine Kachel aus den Polygonen, die sie berühren; <c>null</c> = nur Land.</summary>
    internal static string? Kachel(IEnumerable<PathsD> polygone, int z, int x, int y)
    {
        var t = WebMercator.KachelGroesse(z);
        var f = Ausdehnung / t;
        var rand = Rand / f;
        var rect = new RectD((x * t) - rand, (y * t) - rand, ((x + 1) * t) + rand, ((y + 1) * t) + rand);
        var alle = new PathsD();
        foreach (var p in polygone)
        {
            alle.AddRange(p);
        }

        // Zuschneiden, dann vereinigen: die Teilungslinien der Quelle (Polygone sind in Stücke zerlegt) verschwinden.
        var wasser = Clipper.Union(Clipper.RectClip(rect, alle, Genauigkeit), [], FillRule.NonZero, Genauigkeit);
        if (wasser.Count == 0)
        {
            return null;
        }

        var flaeche = Math.Abs(wasser.Sum(Clipper.Area));
        var rechteck = (rect.right - rect.left) * (rect.bottom - rect.top);
        if (flaeche >= rechteck * 0.999999)
        {
            return "{\"v\":1}";
        }

        var tol = ToleranzPx / (1 << z);
        wasser = Clipper.SimplifyPaths(wasser, tol);
        var minFlaeche = tol * tol * 4;
        var ringe = new List<int[]>();
        var kueste = new List<int[]>();
        var ox = x * t;
        var oy = y * t;
        foreach (var ring in wasser)
        {
            if (ring.Count < 3 || Math.Abs(Clipper.Area(ring)) < minFlaeche)
            {
                continue;
            }

            var ints = new int[ring.Count * 2];
            for (var i = 0; i < ring.Count; i++)
            {
                ints[i * 2] = (int)Math.Round((ring[i].x - ox) * f);
                ints[(i * 2) + 1] = (int)Math.Round((ring[i].y - oy) * f);
            }

            ringe.Add(ints);
            kueste.AddRange(Kuestenlinien(ints));
        }

        if (ringe.Count == 0)
        {
            return null;
        }

        var sb = new StringBuilder("{\"w\":");
        Schreiben(sb, ringe);
        sb.Append(",\"k\":");
        Schreiben(sb, kueste);
        return sb.Append('}').ToString();
    }

    /// <summary>
    /// Küstenlinie eines Wasserrings: der geschlossene Ring ohne die Kanten, die auf dem Kachelrand liegen (die entstehen nur
    /// durchs Zuschneiden).
    /// </summary>
    internal static List<int[]> Kuestenlinien(int[] ring)
    {
        const int Min = -Rand;
        const int Max = Ausdehnung + Rand;
        var n = ring.Length / 2;
        static bool AmRand(int a, int b) => (a <= Min + 1 && b <= Min + 1) || (a >= Max - 1 && b >= Max - 1);
        bool Randkante(int i)
        {
            var j = (i + 1) % n;
            return AmRand(ring[i * 2], ring[j * 2]) || AmRand(ring[(i * 2) + 1], ring[(j * 2) + 1]);
        }

        var erg = new List<int[]>();
        // Bei einer Kante beginnen, die auf dem Rand liegt, damit kein Linienzug über den Anfang des Rings hinweg geteilt wird.
        var start = Enumerable.Range(0, n).FirstOrDefault(Randkante, -1);
        if (start < 0)
        {
            var geschlossen = new int[(n + 1) * 2];
            Array.Copy(ring, geschlossen, n * 2);
            geschlossen[n * 2] = ring[0];
            geschlossen[(n * 2) + 1] = ring[1];
            erg.Add(geschlossen);
            return erg;
        }

        var zug = new List<int>();
        for (var k = 1; k <= n; k++)
        {
            var i = (start + k) % n;
            if (Randkante(i))
            {
                if (zug.Count >= 4)
                {
                    erg.Add([.. zug]);
                }

                zug.Clear();
                continue;
            }

            var j = (i + 1) % n;
            if (zug.Count == 0)
            {
                zug.Add(ring[i * 2]);
                zug.Add(ring[(i * 2) + 1]);
            }

            zug.Add(ring[j * 2]);
            zug.Add(ring[(j * 2) + 1]);
        }

        if (zug.Count >= 4)
        {
            erg.Add([.. zug]);
        }

        return erg;
    }

    private static void Schreiben(StringBuilder sb, List<int[]> liste)
    {
        sb.Append('[');
        for (var r = 0; r < liste.Count; r++)
        {
            if (r > 0)
            {
                sb.Append(',');
            }

            sb.Append('[');
            var a = liste[r];
            for (var i = 0; i < a.Length; i++)
            {
                if (i > 0)
                {
                    sb.Append(',');
                }

                sb.Append(a[i].ToString(CultureInfo.InvariantCulture));
            }

            sb.Append(']');
        }

        sb.Append(']');
    }

    // ---------- Shapefile ----------

    /// <summary>
    /// Polygone einer Shapefile (.shp, Typ 5) der Reihe nach lesen, in Welteinheiten umgerechnet. Die Projektion erkennt der
    /// Leser an der Hülle im Dateikopf: Werte über 360 = EPSG:3857 (Meter), sonst Grad (EPSG:4326). Nur Polygone, für die
    /// <paramref name="behalten"/> zutrifft.
    /// </summary>
    public static IEnumerable<WasserPolygon> ShapefileLesen(Stream shp, Func<WasserPolygon, bool> behalten)
    {
        ArgumentNullException.ThrowIfNull(shp);
        ArgumentNullException.ThrowIfNull(behalten);
        var kopf = new byte[100];
        GenauLesen(shp, kopf);
        if (BinaryPrimitives.ReadInt32BigEndian(kopf) != 9994)
        {
            throw new InvalidDataException("Keine Shapefile.");
        }

        var huelle = new[]
        {
            BinaryPrimitives.ReadDoubleLittleEndian(kopf.AsSpan(36)), BinaryPrimitives.ReadDoubleLittleEndian(kopf.AsSpan(44)),
            BinaryPrimitives.ReadDoubleLittleEndian(kopf.AsSpan(52)), BinaryPrimitives.ReadDoubleLittleEndian(kopf.AsSpan(60)),
        };
        var meter = huelle.Any(v => Math.Abs(v) > 360);
        Func<double, double> px = meter ? WebMercator.XAusMeter : WebMercator.X;
        Func<double, double> py = meter ? WebMercator.YAusMeter : WebMercator.Y;

        var satzKopf = new byte[8];
        while (VersuchLesen(shp, satzKopf))
        {
            var laenge = BinaryPrimitives.ReadInt32BigEndian(satzKopf.AsSpan(4)) * 2;
            var inhalt = new byte[laenge];
            GenauLesen(shp, inhalt);
            if (laenge < 44 || BinaryPrimitives.ReadInt32LittleEndian(inhalt) != 5)
            {
                continue;
            }

            var s = inhalt.AsSpan();
            // Hülle des Satzes (xmin, ymin, xmax, ymax) – y kehrt sich in Welteinheiten um.
            var vorab = new WasserPolygon(
                px(BinaryPrimitives.ReadDoubleLittleEndian(s[4..])), py(BinaryPrimitives.ReadDoubleLittleEndian(s[28..])),
                px(BinaryPrimitives.ReadDoubleLittleEndian(s[20..])), py(BinaryPrimitives.ReadDoubleLittleEndian(s[12..])), []);
            if (!behalten(vorab))
            {
                continue;
            }

            var teile = BinaryPrimitives.ReadInt32LittleEndian(s[36..]);
            var punkte = BinaryPrimitives.ReadInt32LittleEndian(s[40..]);
            var anfang = new int[teile + 1];
            for (var i = 0; i < teile; i++)
            {
                anfang[i] = BinaryPrimitives.ReadInt32LittleEndian(s[(44 + (i * 4))..]);
            }

            anfang[teile] = punkte;
            var ab = 44 + (teile * 4);
            var ringe = new PathsD(teile);
            for (var p = 0; p < teile; p++)
            {
                var ring = new PathD(anfang[p + 1] - anfang[p]);
                for (var i = anfang[p]; i < anfang[p + 1]; i++)
                {
                    var at = ab + (i * 16);
                    ring.Add(new PointD(px(BinaryPrimitives.ReadDoubleLittleEndian(s[at..])), py(BinaryPrimitives.ReadDoubleLittleEndian(s[(at + 8)..]))));
                }

                ringe.Add(ring);
            }

            yield return vorab with { Ringe = ringe };
        }
    }

    private static void GenauLesen(Stream s, byte[] puffer)
    {
        if (!VersuchLesen(s, puffer))
        {
            throw new EndOfStreamException();
        }
    }

    private static bool VersuchLesen(Stream s, byte[] puffer)
    {
        var fertig = 0;
        while (fertig < puffer.Length)
        {
            var n = s.Read(puffer, fertig, puffer.Length - fertig);
            if (n == 0)
            {
                return fertig == 0 ? false : throw new EndOfStreamException();
            }

            fertig += n;
        }

        return true;
    }

    // ---------- Zwischenablage der Wasserflächen ----------

    /// <summary>Polygone kompakt schreiben (Welteinheiten als double), damit ein Neubau keinen neuen Download braucht.</summary>
    public static void Speichern(BinaryWriter w, IReadOnlyCollection<WasserPolygon> polygone)
    {
        ArgumentNullException.ThrowIfNull(w);
        ArgumentNullException.ThrowIfNull(polygone);
        w.Write(polygone.Count);
        foreach (var p in polygone)
        {
            w.Write(p.Ringe.Count);
            foreach (var r in p.Ringe)
            {
                w.Write(r.Count);
                foreach (var pt in r)
                {
                    w.Write(pt.x);
                    w.Write(pt.y);
                }
            }
        }
    }

    public static List<WasserPolygon> Laden(BinaryReader r)
    {
        ArgumentNullException.ThrowIfNull(r);
        var n = r.ReadInt32();
        var erg = new List<WasserPolygon>(n);
        for (var k = 0; k < n; k++)
        {
            var rc = r.ReadInt32();
            var ringe = new PathsD(rc);
            for (var i = 0; i < rc; i++)
            {
                var pc = r.ReadInt32();
                var ring = new PathD(pc);
                for (var j = 0; j < pc; j++)
                {
                    ring.Add(new PointD(r.ReadDouble(), r.ReadDouble()));
                }

                ringe.Add(ring);
            }

            erg.Add(WasserPolygon.Aus(ringe));
        }

        return erg;
    }
}
