namespace Verein.Core.Tiden;

/// <summary>
/// Näherung der Gezeiten aus dem Mondlauf, wie in alten Gezeitentafeln: Hochwasser folgt dem Meridiandurchgang des Mondes nach
/// dem Mondflutintervall des Hafens (Hafenzeit), Niedrigwasser ebenso nach dem Ebbintervall. Berücksichtigt werden
/// <list type="bullet">
/// <item>die halbmonatliche Ungleichheit (Spring- und Nipptide): Sonnentide im Verhältnis <see cref="Verhaeltnis"/> zur Mondtide,
/// um das Alter der Gezeit (<see cref="AlterTage"/>) verspätet,</item>
/// <item>die Entfernung des Mondes (Perigäum, Apogäum: Gezeitenkraft wie 1/Abstand³),</item>
/// <item>die tägliche Ungleichheit aus der Monddeklination (oberer und unterer Durchgang verschieden).</item>
/// </list>
/// Gedacht für Häfen und Tage ohne bessere Daten; Genauigkeit an Häfen der Deutschen Bucht geprüft (siehe Architektur 4.1a).
/// </summary>
/// <param name="Laenge">Geographische Länge des Hafens (Grad Ost).</param>
/// <param name="IntervallHw">Mittleres Mondflutintervall (Stunden nach dem Meridiandurchgang).</param>
/// <param name="IntervallNw">Mittleres Intervall bis Niedrigwasser.</param>
/// <param name="TagZeitHw">Zeitverschiebung (h) je Einheit der täglichen Ungleichheit (± sin 2δ) beim HW.</param>
/// <param name="TagZeitNw">Ebenso beim NW.</param>
/// <param name="HwMitte">HW bei mittlerer Gezeitenkraft (cm, Bezug wie die Abgleichsdaten).</param>
/// <param name="HwHub">Änderung des HW je Einheit relativer Gezeitenkraft.</param>
/// <param name="HwTag">Änderung des HW je Einheit der täglichen Ungleichheit.</param>
/// <param name="NwMitte">NW bei mittlerer Gezeitenkraft.</param>
/// <param name="NwHub">Absenkung des NW je Einheit relativer Gezeitenkraft.</param>
/// <param name="NwTag">Änderung des NW je Einheit der täglichen Ungleichheit.</param>
/// <param name="Verhaeltnis">Amplitudenverhältnis Sonnen- zu Mondtide (S2/M2).</param>
/// <param name="AlterTage">Alter der Gezeit: Springtide so viele Tage nach Voll- bzw. Neumond.</param>
/// <param name="Grundlage">Anzahl HW/NW, an denen abgeglichen wurde.</param>
/// <param name="SpanneTage">Zeitraum dieser Daten in Tagen.</param>
public sealed record MondModell(
    double Laenge, double IntervallHw, double IntervallNw, double TagZeitHw, double TagZeitNw,
    double HwMitte, double HwHub, double HwTag, double NwMitte, double NwHub, double NwTag,
    double Verhaeltnis, double AlterTage, int Grundlage, double SpanneTage)
{
    /// <summary>Übliche Werte der Deutschen Bucht, solange die Daten für eigene nicht reichen.</summary>
    public const double StandardVerhaeltnis = 0.22;

    public const double StandardAlterTage = 1.75;

    /// <summary>Ab dieser Spanne (gut ein halber Monat) werden Verhältnis, Alter und tägliche Ungleichheit selbst bestimmt.</summary>
    public const double TageFuerUngleichheit = 14;

    private const double M2GradJeStunde = 360 / Mondlauf.HalberMondtag;

    /// <summary>Größen eines Meridiandurchgangs: Zeitverschiebung (h), relative Gezeitenkraft (≈ 1) und tägliche Ungleichheit (± sin 2δ).</summary>
    private readonly record struct Lage(DateTimeOffset Durchgang, double Versatz, double Kraft, double Tag);

    private static Lage Rechnen(DateTimeOffset durchgang, double laenge, double r, double alterTage)
    {
        // Die Gezeit antwortet verspätet: Lage von Mond und Sonne um das Alter der Gezeit früher.
        var t = durchgang.AddDays(-alterTage);
        var d = Math.PI / 180 * 2 * Mondlauf.Elongation(t);
        var mond = Math.Pow(Mondlauf.Parallaxe(t) / Mondlauf.MittlereParallaxe, 3);
        // Mond- und Sonnentide als Zeiger: Phase und Betrag der Summe, bezogen auf die mittlere Mondtide.
        var re = mond + (r * Math.Cos(d));
        var im = r * Math.Sin(d);
        var phase = Math.Atan2(im, re) * 180 / Math.PI;
        var kraft = Math.Sqrt((re * re) + (im * im)) / (1 + (r * r / 4));
        var tag = Math.Sin(2 * Math.PI / 180 * Mondlauf.Deklination(t)) * (Mondlauf.Oberer(durchgang, laenge) ? 1 : -1);
        return new Lage(durchgang, -phase / M2GradJeStunde, kraft, tag);
    }

    /// <summary>Hoch- und Niedrigwasser im Zeitraum.</summary>
    public IReadOnlyList<TideEreignis> Ereignisse(DateTimeOffset von, DateTimeOffset bis)
    {
        var erg = new List<TideEreignis>();
        var vorlauf = TimeSpan.FromHours(2 * Mondlauf.HalberMondtag);
        foreach (var d in Mondlauf.Durchgaenge(von - vorlauf, bis, Laenge))
        {
            var l = Rechnen(d, Laenge, Verhaeltnis, AlterTage);
            var hw = d.AddHours(IntervallHw + l.Versatz + (TagZeitHw * l.Tag));
            var nw = d.AddHours(IntervallNw + l.Versatz + (TagZeitNw * l.Tag));
            if (hw >= von && hw < bis)
            {
                erg.Add(new TideEreignis(TideArt.HW, hw, HwMitte + (HwHub * (l.Kraft - 1)) + (HwTag * l.Tag)));
            }

            if (nw >= von && nw < bis)
            {
                erg.Add(new TideEreignis(TideArt.NW, nw, NwMitte - (NwHub * (l.Kraft - 1)) + (NwTag * l.Tag)));
            }
        }

        return [.. erg.OrderBy(e => e.Zeit)];
    }

    /// <summary>
    /// Hafenkonstanten aus vorhandenen HW/NW bestimmen (z. B. gesammelte BSH-Vorausberechnung). Mindestens je vier HW und NW;
    /// Verhältnis, Alter und tägliche Ungleichheit erst ab <see cref="TageFuerUngleichheit"/> Tagen, sonst übliche Werte.
    /// </summary>
    public static MondModell? Anpassen(IReadOnlyList<TideEreignis> ereignisse, double laenge)
    {
        ArgumentNullException.ThrowIfNull(ereignisse);
        var alle = ereignisse.OrderBy(e => e.Zeit).ToList();
        if (alle.Count(e => e.Art == TideArt.HW) < 4 || alle.Count(e => e.Art == TideArt.NW) < 4)
        {
            return null;
        }

        var spanne = (alle[^1].Zeit - alle[0].Zeit).TotalDays;
        var durchgaenge = Mondlauf.Durchgaenge(alle[0].Zeit.AddHours(-2 * Mondlauf.HalberMondtag), alle[^1].Zeit.AddHours(1), laenge);
        var zuordnung = alle.Select(e => (E: e, D: Vorher(durchgaenge, e.Zeit))).Where(x => x.D is not null)
            .Select(x => (x.E, D: x.D!.Value)).ToList();
        if (zuordnung.Count < 8)
        {
            return null;
        }

        var voll = spanne >= TageFuerUngleichheit;
        MondModell Bestimmen(double r, double alter)
        {
            var liste = zuordnung.Select(x => (x.E, L: Rechnen(x.D, laenge, r, alter))).ToList();
            var hw = liste.Where(x => x.E.Art == TideArt.HW).ToList();
            var nw = liste.Where(x => x.E.Art == TideArt.NW).ToList();
            var (ihw, thw) = Intervall(hw, voll);
            var (inw, tnw) = Intervall(nw, voll);
            var (hm, hh, ht) = Hoehen(hw, nw, true, voll);
            var (nm, nh, nt) = Hoehen(nw, hw, false, voll);
            return new MondModell(laenge, ihw, inw, thw, tnw, hm, hh, ht, nm, nh, nt, r, alter, alle.Count, Math.Round(spanne, 1));
        }

        if (!voll)
        {
            return Bestimmen(StandardVerhaeltnis, StandardAlterTage);
        }

        MondModell? bestes = null;
        var fehler = double.MaxValue;
        for (var r = 0.10; r <= 0.401; r += 0.02)
        {
            for (var alter = 0.5; alter <= 3.01; alter += 0.25)
            {
                var m = Bestimmen(r, alter);
                var f = m.Fehler(alle);
                if (f < fehler)
                {
                    fehler = f;
                    bestes = m;
                }
            }
        }

        // Feiner um das beste Paar.
        var (r0, a0) = (bestes!.Verhaeltnis, bestes.AlterTage);
        for (var r = r0 - 0.02; r <= r0 + 0.0201; r += 0.005)
        {
            for (var alter = a0 - 0.25; alter <= a0 + 0.251; alter += 0.0625)
            {
                var m = Bestimmen(Math.Round(r, 3), Math.Round(alter, 4));
                var f = m.Fehler(alle);
                if (f < fehler)
                {
                    fehler = f;
                    bestes = m;
                }
            }
        }

        return bestes;
    }

    /// <summary>Gütemaß: Zeitfehler in Stunden und Höhenfehler in Zehnteln des Tidenhubs, quadratisch gemittelt.</summary>
    internal double Fehler(IReadOnlyList<TideEreignis> soll)
    {
        var ist = Ereignisse(soll[0].Zeit.AddHours(-4), soll[^1].Zeit.AddHours(4));
        var hub = Math.Max(10, HwMitte - NwMitte);
        double summe = 0;
        var j = 0;
        foreach (var s in soll)
        {
            // Beide Listen sind nach Zeit sortiert: das nächste Ereignis gleicher Art liegt in der Nähe.
            while (j < ist.Count - 1 && ist[j].Zeit < s.Zeit.AddHours(-7))
            {
                j++;
            }

            TideEreignis? naechstes = null;
            for (var k = j; k < ist.Count && ist[k].Zeit <= s.Zeit.AddHours(7); k++)
            {
                if (ist[k].Art == s.Art && (naechstes is null || Math.Abs((ist[k].Zeit - s.Zeit).Ticks) < Math.Abs((naechstes.Zeit - s.Zeit).Ticks)))
                {
                    naechstes = ist[k];
                }
            }

            if (naechstes is null)
            {
                summe += 36;
                continue;
            }

            var dt = (naechstes.Zeit - s.Zeit).TotalHours;
            var dh = (naechstes.Cm - s.Cm) / (hub / 10);
            summe += (dt * dt) + (dh * dh);
        }

        return summe / soll.Count;
    }

    /// <summary>
    /// Intervall als Kreismittel (um die Ungleichheit bereinigt); mit genug Daten dazu die Zeitverschiebung je Einheit täglicher
    /// Ungleichheit (lineare Regression der Reste).
    /// </summary>
    private static (double Intervall, double TagZeit) Intervall(List<(TideEreignis E, Lage L)> liste, bool voll)
    {
        double Roh((TideEreignis E, Lage L) x) => (x.E.Zeit - x.L.Durchgang).TotalHours - x.L.Versatz;
        double sx = 0, sy = 0;
        foreach (var x in liste)
        {
            var w = 2 * Math.PI * Roh(x) / Mondlauf.HalberMondtag;
            sx += Math.Cos(w);
            sy += Math.Sin(w);
        }

        var mittel = Math.Atan2(sy, sx) / (2 * Math.PI) * Mondlauf.HalberMondtag;
        if (!voll)
        {
            return ((mittel + Mondlauf.HalberMondtag) % Mondlauf.HalberMondtag, 0);
        }

        // Reste auf ± einen halben Mondtag um das Mittel, dann Rest = α + β·Tag.
        var reste = liste.Select(x =>
        {
            var e = (Roh(x) - mittel) % Mondlauf.HalberMondtag;
            e = e > Mondlauf.HalberMondtag / 2 ? e - Mondlauf.HalberMondtag : e < -Mondlauf.HalberMondtag / 2 ? e + Mondlauf.HalberMondtag : e;
            return (x.L.Tag, e);
        }).ToList();
        var (a, b) = Gerade(reste);
        return ((mittel + a + Mondlauf.HalberMondtag) % Mondlauf.HalberMondtag, b);
    }

    /// <summary>
    /// Höhe = Mitte ± Hub·(Kraft − 1) + Tag·Ungleichheit. Mit wenigen Tagen ändert sich die Kraft kaum: dann wächst der Abstand von
    /// HW bzw. NW zur Mitte beider einfach mit der Kraft.
    /// </summary>
    private static (double Mitte, double Hub, double Tag) Hoehen(List<(TideEreignis E, Lage L)> eigene, List<(TideEreignis E, Lage L)> andere,
        bool hoch, bool voll)
    {
        var vorz = hoch ? 1 : -1;
        if (voll)
        {
            var (m, h, t) = Ebene(eigene.Select(x => (x.L.Kraft - 1, x.L.Tag, x.E.Cm)).ToList());
            return (m, vorz * h, t);
        }

        var nullLinie = (eigene.Average(x => x.E.Cm) + andere.Average(x => x.E.Cm)) / 2;
        var abstand = eigene.Average(x => vorz * (x.E.Cm - nullLinie)) / eigene.Average(x => x.L.Kraft);
        return (nullLinie + (vorz * abstand), abstand, 0);
    }

    /// <summary>Kleinste Quadrate y = a + b·x.</summary>
    private static (double A, double B) Gerade(IReadOnlyList<(double X, double Y)> p)
    {
        var mx = p.Average(q => q.X);
        var my = p.Average(q => q.Y);
        var sxx = p.Sum(q => (q.X - mx) * (q.X - mx));
        var b = sxx < 1e-9 ? 0 : p.Sum(q => (q.X - mx) * (q.Y - my)) / sxx;
        return (my - (b * mx), b);
    }

    /// <summary>Kleinste Quadrate z = a + b·x + c·y (Normalgleichungen, 3×3).</summary>
    private static (double A, double B, double C) Ebene(IReadOnlyList<(double X, double Y, double Z)> p)
    {
        var mx = p.Average(q => q.X);
        var my = p.Average(q => q.Y);
        var mz = p.Average(q => q.Z);
        double sxx = 0, sxy = 0, syy = 0, sxz = 0, syz = 0;
        foreach (var (x0, y0, z0) in p)
        {
            var (x, y, z) = (x0 - mx, y0 - my, z0 - mz);
            sxx += x * x;
            sxy += x * y;
            syy += y * y;
            sxz += x * z;
            syz += y * z;
        }

        var det = (sxx * syy) - (sxy * sxy);
        if (Math.Abs(det) < 1e-12)
        {
            var (a1, b1) = Gerade(p.Select(q => (q.X, q.Z)).ToList());
            return (a1, b1, 0);
        }

        var b = ((sxz * syy) - (syz * sxy)) / det;
        var c = ((syz * sxx) - (sxz * sxy)) / det;
        return (mz - (b * mx) - (c * my), b, c);
    }

    private static DateTimeOffset? Vorher(IReadOnlyList<DateTimeOffset> durchgaenge, DateTimeOffset zeit)
    {
        DateTimeOffset? erg = null;
        foreach (var d in durchgaenge)
        {
            if (d > zeit)
            {
                break;
            }

            erg = d;
        }

        return erg;
    }
}
