using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using static Verein.Api.Dokumente.Pdf;

namespace Verein.Api.Dokumente;

/// <summary>
/// Stundenzettel als PDF-Liste (A4 hoch): je Zettel Kopf mit Datum, Bezeichnung und Summe, darunter die Zeilen. Für die
/// Jahresliste zusätzlich eine Zusammenfassung je Mitglied.
/// </summary>
public static class StundenzettelPdf
{
    public sealed record Zeile(int Mitgliedsnummer, string Name, DateOnly Datum, decimal Stunden, string Taetigkeit, bool Bestaetigt);

    public sealed record Zettel(DateOnly Datum, string Bezeichnung, string? Termin, string Bemerkung, string? ErfasstVon, IReadOnlyList<Zeile> Zeilen);

    private static string Std(decimal s) => s.ToString("0.##", De);

    private static string Tag(DateOnly d) => d.ToString("dd.MM.yyyy", De);

    /// <param name="titel">Überschrift, z. B. „Stundenzettel 2026“ oder die Bezeichnung eines einzelnen Zettels.</param>
    /// <param name="jahresliste">Liste mehrerer Zettel (je Zettel eine Überschrift, am Ende die Stunden je Mitglied) statt eines einzelnen Zettels.</param>
    public static byte[] Erzeugen(string titel, IReadOnlyList<Zettel> zettel, bool jahresliste, DateOnly stand, VereinsDaten verein)
    {
        var doc = Dokument(9);
        var s = Pdf.Abschnitt(doc, quer: false, 14, kopfHoehe: 46);
        var zeilen = zettel.Sum(z => z.Zeilen.Count);
        var stunden = zettel.Sum(z => z.Zeilen.Sum(x => x.Stunden));
        Kopf(s, $"{titel} – {verein.Name}", $"Stand {Tag(stand)} · {(jahresliste ? $"{zettel.Count} Zettel · " : "")}{zeilen} Einträge · {Std(stunden)} Stunden");
        FussSeiten(s, "Nur für den internen Gebrauch · ");

        if (zettel.Count == 0)
        {
            Absatz(s, "Keine Stundenzettel.", farbe: GrauDunkel);
        }

        var erster = true;
        foreach (var z in zettel)
        {
            Abschnitt(s, z, jahresliste, erster ? 0 : 12);
            erster = false;
        }

        if (jahresliste && zettel.Count > 0)
        {
            s.AddPageBreak();
            JeMitglied(s, zettel);
        }

        return Rendern(doc);
    }

    private static void Abschnitt(Section s, Zettel z, bool mitTitel, double abstand)
    {
        var breite = Breite(s);
        Paragraph? letzter = null;
        if (mitTitel)
        {
            var p = s.AddParagraph();
            p.Format.SpaceBefore = abstand;
            p.Format.KeepWithNext = true;
            p.Format.TabStops.AddTabStop(Unit.FromPoint(breite), TabAlignment.Right);
            Lauf(p, $"{Tag(z.Datum)}  {z.Bezeichnung}", farbe: Navy, halbfett: true);
            p.AddTab();
            Lauf(p, $"{z.Zeilen.Count} Einträge · {Std(z.Zeilen.Sum(x => x.Stunden))} Std.", halbfett: true);
            letzter = p;
        }

        var info = new List<string>();
        if (!mitTitel)
        {
            info.Add($"Datum {Tag(z.Datum)}");
        }

        if (z.Termin is { Length: > 0 } termin && termin != z.Bezeichnung)
        {
            info.Add($"Arbeitsdienst: {termin}");
        }

        if (z.ErfasstVon is { Length: > 0 } von)
        {
            info.Add($"eingegeben von {von}");
        }

        if (z.Bemerkung.Length > 0)
        {
            info.Add($"Bemerkung: {z.Bemerkung}");
        }

        if (info.Count > 0)
        {
            var p = Absatz(s, string.Join(" · ", info), 8.5, GrauDunkel, abstandOben: letzter is null ? abstand : 0);
            p.Format.KeepWithNext = true;
        }

        Abstand(s, 3);
        var abweichendesDatum = z.Zeilen.Any(x => x.Datum != z.Datum);
        var spalten = new List<double> { 22, 44, -2.2, -3 };
        if (abweichendesDatum)
        {
            spalten.Add(58);
        }

        spalten.Add(46);
        var t = Tabelle(s, breite, [.. spalten]);
        var kopf = new List<string> { "#", "Nr.", "Mitglied", "Tätigkeit" };
        if (abweichendesDatum)
        {
            kopf.Add("Datum");
        }

        kopf.Add("Stunden");
        KopfZeile(t, kopf, abstand: 3, rechtsbuendig: new HashSet<int> { kopf.Count - 1 }).KeepWith = Math.Min(3, z.Zeilen.Count);
        foreach (var (x, i) in z.Zeilen.Select((x, i) => (x, i)))
        {
            var r = Zeile(t, 2.5);
            var c = 0;
            Absatz(r.Cells[c++], (i + 1).ToString(De), farbe: GrauDunkel);
            Absatz(r.Cells[c++], x.Mitgliedsnummer.ToString(De));
            Absatz(r.Cells[c++], x.Bestaetigt ? x.Name : $"{x.Name} (nicht bestätigt)");
            Absatz(r.Cells[c++], x.Taetigkeit == z.Bezeichnung ? "" : x.Taetigkeit);
            if (abweichendesDatum)
            {
                Absatz(r.Cells[c++], x.Datum == z.Datum ? "" : Tag(x.Datum));
            }

            Absatz(r.Cells[c], Std(x.Stunden), ausrichtung: ParagraphAlignment.Right);
        }

        if (!mitTitel)
        {
            Absatz(s, $"Summe {Std(z.Zeilen.Sum(x => x.Stunden))} Std.", fett: true, abstandOben: 3, ausrichtung: ParagraphAlignment.Right);
        }
    }

    private static void JeMitglied(Section s, IReadOnlyList<Zettel> zettel)
    {
        var vergleich = StringComparer.Create(De, true);
        var je = zettel.SelectMany(z => z.Zeilen).GroupBy(x => (x.Mitgliedsnummer, x.Name))
            .Select(g => (g.Key.Mitgliedsnummer, g.Key.Name, Anzahl: g.Count(), Stunden: g.Sum(x => x.Stunden)))
            .OrderBy(x => x.Name, vergleich).ToList();
        Absatz(s, $"Stunden je Mitglied ({je.Count} Mitglieder)", 12, Navy, fett: true);
        Absatz(s, "Summe aller Einträge auf den Stundenzetteln oben (ohne online eingereichte Stunden).", 8.5, GrauDunkel);
        Abstand(s, 4);
        var t = Tabelle(s, Breite(s), 44, -1, 60, 60);
        KopfZeile(t, ["Nr.", "Mitglied", "Einträge", "Stunden"], abstand: 3, rechtsbuendig: new HashSet<int> { 2, 3 });
        foreach (var x in je)
        {
            var r = Zeile(t, 2.5);
            Absatz(r.Cells[0], x.Mitgliedsnummer.ToString(De));
            Absatz(r.Cells[1], x.Name);
            Absatz(r.Cells[2], x.Anzahl.ToString(De), ausrichtung: ParagraphAlignment.Right);
            Absatz(r.Cells[3], Std(x.Stunden), ausrichtung: ParagraphAlignment.Right);
        }

        var summe = t.AddRow();
        summe.TopPadding = 4;
        summe.Cells[0].MergeRight = 2;
        Absatz(summe.Cells[0], "Summe", fett: true);
        Absatz(summe.Cells[3], Std(je.Sum(x => x.Stunden)), fett: true, ausrichtung: ParagraphAlignment.Right);
    }
}
