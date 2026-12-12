using System.Globalization;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using static Verein.Api.Dokumente.Pdf;

namespace Verein.Api.Dokumente;

public enum KalenderAnsicht
{
    Tag = 0,
    Woche = 1,
    Monat = 2,
    Jahr = 3,
}

/// <summary>
/// Kalender als PDF: Tag (Terminliste, A4 hoch), Woche (7 Spalten), Monat (Raster) und Jahr (Jahresplaner 12 × 31), jeweils
/// A4 quer. Zeiten in Vereinszeit; Farben je Kategorie wie im Kalender der Oberfläche. Abgesagte Termine grau mit „×“.
/// </summary>
public static class KalenderPdf
{
    private static readonly Color Wochenende = Hex("#F1F3F5");
    private static readonly Color WochenendeJahr = Hex("#E4E8EC");

    // Wie KATEGORIE_FARBEN im Frontend.
    private static readonly Dictionary<string, string> Farben = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Regatta"] = "#a42327", ["Jugend"] = "#1f8a4c", ["Geselliges"] = "#b7791f", ["Arbeitsdienst"] = "#6b4f2a", ["Hafen"] = "#2b6cb0",
        ["Verein"] = "#012a3f",
    };

    /// <summary>Ein Termin mit Beginn und Ende in Vereinszeit (Wanduhr).</summary>
    public sealed record Eintrag(DateTime Beginn, DateTime Ende, bool Ganztags, string Titel, string Ort, string Kategorie, string Beschreibung,
        bool Abgesagt);

    /// <summary>Kategorie für Bootsreservierungen (keine Terminkategorie; erscheint nur, wenn Reservierungen im PDF stehen).</summary>
    public const string Reservierung = "Reservierung";

    private const string ReservierungFarbe = "#0e7c86";

    private static Color Farbe(string kategorie) =>
        Hex(kategorie == Reservierung ? ReservierungFarbe : Farben.GetValueOrDefault(kategorie, "#66707a"));

    /// <summary>Zeitraum der Ansicht (Ende exklusiv), z. B. die Woche Mo–So um das Datum.</summary>
    public static (DateOnly Von, DateOnly Bis) Zeitraum(KalenderAnsicht ansicht, DateOnly datum) => ansicht switch
    {
        KalenderAnsicht.Tag => (datum, datum.AddDays(1)),
        KalenderAnsicht.Woche => (Montag(datum), Montag(datum).AddDays(7)),
        KalenderAnsicht.Monat => (new DateOnly(datum.Year, datum.Month, 1), new DateOnly(datum.Year, datum.Month, 1).AddMonths(1)),
        _ => (new DateOnly(datum.Year, 1, 1), new DateOnly(datum.Year + 1, 1, 1)),
    };

    private static DateOnly Montag(DateOnly d) => d.AddDays(-(((int)d.DayOfWeek + 6) % 7));

    /// <summary>Termine an einem Tag: alles, was den Tag berührt (mehrtägige an jedem Tag).</summary>
    private static List<Eintrag> AmTag(IReadOnlyList<Eintrag> termine, DateOnly tag)
    {
        var anfang = tag.ToDateTime(TimeOnly.MinValue);
        var ende = anfang.AddDays(1);
        return termine.Where(t => t.Beginn < ende && (t.Ende > anfang || t.Beginn >= anfang))
            .OrderBy(t => !t.Ganztags && t.Beginn >= anfang ? 1 : 0).ThenBy(t => t.Beginn).ToList();
    }

    /// <summary>Uhrzeit für einen Tag: „ganztags“, „18:00–20:00“, bei mehrtägigen „ab 18:00“ / „bis 12:00“ / „durchgehend“.</summary>
    private static string Zeit(Eintrag t, DateOnly tag)
    {
        if (t.Ganztags)
        {
            return "ganztags";
        }

        var startTag = DateOnly.FromDateTime(t.Beginn);
        var endTag = DateOnly.FromDateTime(t.Ende);
        return (startTag == tag, endTag == tag) switch
        {
            (true, true) => $"{t.Beginn:HH:mm}–{t.Ende:HH:mm}",
            (true, false) => $"ab {t.Beginn:HH:mm}",
            (false, true) => $"bis {t.Ende:HH:mm}",
            _ => "durchgehend",
        };
    }

    private static string KurzZeit(Eintrag t, DateOnly tag) =>
        t.Ganztags || DateOnly.FromDateTime(t.Beginn) != tag ? "" : t.Beginn.ToString("HH:mm", De) + " ";

    public static byte[] Erzeugen(KalenderAnsicht ansicht, DateOnly datum, IReadOnlyList<Eintrag> termine, string? hinweis, DateOnly stand,
        VereinsDaten verein)
    {
        var (von, bis) = Zeitraum(ansicht, datum);
        var titel = ansicht switch
        {
            KalenderAnsicht.Tag => datum.ToString("dddd, d. MMMM yyyy", De),
            KalenderAnsicht.Woche => $"Woche {ISOWeek.GetWeekOfYear(von.ToDateTime(TimeOnly.MinValue))}: {von:dd.MM.} – {bis.AddDays(-1):dd.MM.yyyy}",
            KalenderAnsicht.Monat => von.ToString("MMMM yyyy", De),
            _ => $"Jahresübersicht {von.Year}",
        };
        var res = termine.Count(t => t.Kategorie == Reservierung);
        var anzahl = termine.Count - res;
        var untertitel = $"{verein.Name} · {anzahl} {(anzahl == 1 ? "Termin" : "Termine")}"
            + (res > 0 ? $" · {res} {(res == 1 ? "Reservierung" : "Reservierungen")}" : "")
            + $"{(hinweis is null ? "" : $" · {hinweis}")} · Stand {stand:dd.MM.yyyy}";

        var doc = Dokument(9);
        var s = Abschnitt(doc, quer: ansicht != KalenderAnsicht.Tag, ansicht == KalenderAnsicht.Jahr ? 9 : 12, kopfHoehe: 40, fussHoehe: 14);
        Kopf(s, titel, untertitel, standerBreite: 30, unterGroesse: 8.5);

        var fuss = s.Footers.Primary.AddParagraph();
        fuss.Format.Font.Size = 7.5;
        fuss.Format.Font.Color = GrauDunkel;
        fuss.Format.TabStops.AddTabStop(Unit.FromPoint(Breite(s)), TabAlignment.Right);
        foreach (var (name, farbe) in Farben)
        {
            Lauf(fuss, "■ ", farbe: Hex(farbe));
            Lauf(fuss, $"{name}   ");
        }

        if (termine.Any(x => x.Kategorie == Reservierung))
        {
            Lauf(fuss, "■ ", farbe: Hex(ReservierungFarbe));
            Lauf(fuss, "Bootsreservierung");
        }

        fuss.AddTab();
        fuss.AddText("Seite ");
        fuss.AddPageField();
        fuss.AddText(" von ");
        fuss.AddNumPagesField();

        switch (ansicht)
        {
            case KalenderAnsicht.Tag:
                Tag(s, datum, termine);
                break;
            case KalenderAnsicht.Woche:
                Woche(s, von, termine);
                break;
            case KalenderAnsicht.Monat:
                Monat(s, von, termine);
                break;
            default:
                Jahr(s, von.Year, termine);
                break;
        }

        return Rendern(doc);
    }

    /// <summary>Termin mit farbigem Balken links (Absatzrahmen); abgesagte grau mit „×“ und „abgesagt“.</summary>
    private static void Kachel(Cell c, Eintrag t, string zeit, bool details)
    {
        var farbe = Farbe(t.Kategorie);
        Paragraph Neu()
        {
            var p = c.AddParagraph();
            p.Format.Borders.Left.Width = 2.5;
            p.Format.Borders.Left.Color = farbe;
            p.Format.Borders.DistanceFromLeft = 4;
            p.Format.LeftIndent = 2.5;
            return p;
        }

        var p1 = Neu();
        p1.Format.Borders.DistanceFromTop = 1.5;
        if (zeit.Length > 0)
        {
            Lauf(p1, zeit + "  ", details ? 9 : 7.5, GrauDunkler);
        }

        Lauf(p1, (t.Abgesagt ? "× " : "") + t.Titel, details ? 10 : 8, t.Abgesagt ? GrauDunkel : null, halbfett: true);
        if (t.Abgesagt)
        {
            Lauf(p1, " abgesagt", details ? 9 : 7, Accent);
        }

        var letzter = p1;
        if (t.Ort.Length > 0)
        {
            letzter = Neu();
            Lauf(letzter, t.Ort, details ? 9 : 7, GrauDunkel);
        }

        if (details && t.Beschreibung.Length > 0)
        {
            letzter = Neu();
            letzter.Format.SpaceBefore = 1;
            Lauf(letzter, t.Beschreibung.Length > 400 ? t.Beschreibung[..400] + " …" : t.Beschreibung, 8.5, GrauDunkler);
        }

        letzter.Format.Borders.DistanceFromBottom = 1.5;
    }

    /// <summary>Abstand ohne Rahmen, damit aufeinanderfolgende Kacheln nicht zu einem Kasten verschmelzen.</summary>
    private static void Luecke(Cell c, double pt)
    {
        var p = c.AddParagraph();
        p.Format.Font.Size = 1;
        p.Format.LineSpacingRule = LineSpacingRule.Exactly;
        p.Format.LineSpacing = Unit.FromPoint(pt);
    }

    private static void Tag(Section s, DateOnly tag, IReadOnlyList<Eintrag> termine)
    {
        var liste = AmTag(termine, tag);
        if (liste.Count == 0)
        {
            Absatz(s, "Keine Termine.", farbe: GrauDunkel, abstandOben: 10);
            return;
        }

        var t = Tabelle(s, Breite(s), 70, -1);
        foreach (var e in liste)
        {
            var r = t.AddRow();
            r.BottomPadding = 6;
            var z = Absatz(r.Cells[0], Zeit(e, tag), farbe: Navy, halbfett: true);
            z.Format.SpaceBefore = 1.5;
            Kachel(r.Cells[1], e, "", details: true);
        }
    }

    private static void Woche(Section s, DateOnly montag, IReadOnlyList<Eintrag> termine)
    {
        var t = Tabelle(s, Breite(s), -1, -1, -1, -1, -1, -1, -1);
        Innen(t, 3);
        var kopf = t.AddRow();
        kopf.TopPadding = kopf.BottomPadding = 3;
        var inhalt = t.AddRow();
        inhalt.TopPadding = inhalt.BottomPadding = 3;
        inhalt.Height = 430;
        inhalt.HeightRule = RowHeightRule.AtLeast;
        for (var i = 0; i < 7; i++)
        {
            var tag = montag.AddDays(i);
            var k = kopf.Cells[i];
            k.Shading.Color = i >= 5 ? Wochenende : Weiss;
            k.Borders.Bottom.Width = 1;
            k.Borders.Bottom.Color = Navy;
            Absatz(k, tag.ToString("ddd dd.MM.", De), farbe: Navy, halbfett: true);

            var c = inhalt.Cells[i];
            c.Shading.Color = i >= 5 ? Wochenende : Weiss;
            if (i < 6)
            {
                c.Borders.Right.Width = 0.5;
                c.Borders.Right.Color = Linie;
            }

            var erster = true;
            foreach (var e in AmTag(termine, tag))
            {
                if (!erster)
                {
                    Luecke(c, 4);
                }

                erster = false;
                Kachel(c, e, Zeit(e, tag), details: false);
            }
        }
    }

    private static void Monat(Section s, DateOnly erster, IReadOnlyList<Eintrag> termine)
    {
        const int maxJeTag = 5;
        var start = Montag(erster);
        var ende = erster.AddMonths(1);
        var wochen = (int)Math.Ceiling((ende.DayNumber - start.DayNumber) / 7.0);
        var hoehe = wochen == 6 ? 70.0 : wochen == 5 ? 84.0 : 105.0;
        var t = Tabelle(s, Breite(s), -1, -1, -1, -1, -1, -1, -1);
        var spalte = Breite(s) / 7;
        Innen(t, 2.5);
        var kopf = t.AddRow();
        kopf.TopPadding = kopf.BottomPadding = 3;
        var namen = new[] { "Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag", "Sonntag" };
        for (var i = 0; i < 7; i++)
        {
            var k = kopf.Cells[i];
            k.Borders.Bottom.Width = 1;
            k.Borders.Bottom.Color = Navy;
            Absatz(k, namen[i], farbe: Navy, halbfett: true);
        }

        for (var w = 0; w < wochen; w++)
        {
            var r = t.AddRow();
            r.Height = hoehe;
            r.HeightRule = RowHeightRule.Exactly;
            r.TopPadding = r.BottomPadding = 2.5;
            for (var i = 0; i < 7; i++)
            {
                var tag = start.AddDays(w * 7 + i);
                var imMonat = tag.Month == erster.Month;
                var liste = imMonat ? AmTag(termine, tag) : [];
                var c = r.Cells[i];
                Rahmen(c, 0.5, Linie);
                c.Shading.Color = i >= 5 ? Wochenende : Weiss;
                Absatz(c, tag.Day.ToString(De), 8, imMonat ? Navy : LinieMittel, halbfett: true, ausrichtung: ParagraphAlignment.Right);
                foreach (var e in liste.Take(liste.Count > maxJeTag ? maxJeTag - 1 : maxJeTag))
                {
                    var p = c.AddParagraph();
                    p.Format.SpaceAfter = 1;
                    p.Format.Borders.Left.Width = 2;
                    p.Format.Borders.Left.Color = Farbe(e.Kategorie);
                    p.Format.Borders.DistanceFromLeft = 2;
                    p.Format.LeftIndent = 2;
                    var zeit = KurzZeit(e, tag);
                    if (zeit.Length > 0)
                    {
                        Lauf(p, zeit, 6.5, GrauDunkler);
                    }

                    var rest = spalte - 5 - 6 - (zeit.Length > 0 ? 22 : 0);
                    Lauf(p, Kuerzen((e.Abgesagt ? "× " : "") + e.Titel, 7, rest), 7, e.Abgesagt ? GrauDunkel : null);
                    Luecke(c, 1);
                }

                if (liste.Count > maxJeTag)
                {
                    Absatz(c, $"+ {liste.Count - maxJeTag + 1} weitere", 6.5, GrauDunkel);
                }
            }
        }
    }

    private static void Jahr(Section s, int jahr, IReadOnlyList<Eintrag> termine)
    {
        // Je Monat zwei Spalten: Wochentag (schmal) und erster Termin.
        var spalten = new List<double> { 16 };
        for (var m = 0; m < 12; m++)
        {
            spalten.Add(9);
            spalten.Add(-1);
        }

        var t = Tabelle(s, Breite(s), [.. spalten]);
        var terminBreite = t.Columns[2].Width.Point;
        var kopf = t.AddRow();
        kopf.BottomPadding = 2;
        for (var m = 1; m <= 12; m++)
        {
            var k = kopf.Cells[m * 2 - 1];
            k.MergeRight = 1;
            k.Borders.Bottom.Width = 1;
            k.Borders.Bottom.Color = Navy;
            Absatz(k, new DateOnly(jahr, m, 1).ToString("MMMM", De), 8, Navy, halbfett: true, ausrichtung: ParagraphAlignment.Center);
        }

        for (var tagNr = 1; tagNr <= 31; tagNr++)
        {
            var r = t.AddRow();
            r.Height = 14.2;
            r.HeightRule = RowHeightRule.Exactly;
            r.VerticalAlignment = VerticalAlignment.Center;
            var nr = Absatz(r.Cells[0], tagNr.ToString(De), 6.5, GrauDunkel, ausrichtung: ParagraphAlignment.Right);
            nr.Format.RightIndent = 3;
            for (var m = 1; m <= 12; m++)
            {
                var wt = r.Cells[m * 2 - 1];
                var zelle = r.Cells[m * 2];
                foreach (var (c, links) in new[] { (wt, true), (zelle, false) })
                {
                    c.Borders.Top.Width = c.Borders.Bottom.Width = 0.3;
                    c.Borders.Top.Color = c.Borders.Bottom.Color = Linie;
                    if (links)
                    {
                        c.Borders.Left.Width = 0.3;
                        c.Borders.Left.Color = Linie;
                    }
                    else
                    {
                        c.Borders.Right.Width = 0.3;
                        c.Borders.Right.Color = Linie;
                    }
                }

                if (tagNr > DateTime.DaysInMonth(jahr, m))
                {
                    wt.Shading.Color = zelle.Shading.Color = GrauHell3;
                    continue;
                }

                var tag = new DateOnly(jahr, m, tagNr);
                var we = tag.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
                wt.Shading.Color = zelle.Shading.Color = we ? WochenendeJahr : Weiss;
                var w = Absatz(wt, tag.ToString("ddd", De)[..2], 5, we ? Navy : GrauMittel);
                w.Format.LeftIndent = 1;
                var liste = AmTag(termine, tag).Where(e => !e.Abgesagt).ToList();
                if (liste.Count == 0)
                {
                    continue;
                }

                var erster = liste[0];
                var p = zelle.AddParagraph();
                p.Format.Borders.Left.Width = 2;
                p.Format.Borders.Left.Color = Farbe(erster.Kategorie);
                p.Format.Borders.DistanceFromLeft = 1.5;
                p.Format.LeftIndent = 2;
                var mehr = liste.Count > 1 ? $" +{liste.Count - 1}" : "";
                Lauf(p, Kuerzen(erster.Titel, 5.5, terminBreite - 6 - mehr.Length * 3.2), 5.5);
                if (mehr.Length > 0)
                {
                    Lauf(p, mehr, 5.5, Accent, halbfett: true);
                }
            }
        }
    }
}
