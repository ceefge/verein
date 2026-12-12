using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using static Verein.Api.Dokumente.Pdf;

namespace Verein.Api.Dokumente;

/// <summary>
/// Belegungsliste für Hafen oder Winterlager zu einem Stichtag (A4 quer): je Steg/Halle alle Plätze mit Boot, Eigner und
/// Zeitraum; wahlweise mit dem Lageplan als Grafik (SVG aus der Oberfläche) oder nur der Lageplan.
/// </summary>
public static class BelegungslistePdf
{
    private static readonly Color Gruen = Hex("#2E8B57");
    private static readonly Color Rot = Hex("#C0392B");
    private static readonly string[] Spalten = ["Platz", "Art · max. L × B", "Ausstattung", "Boot", "L × B × T (m)", "Eigner", "Telefon", "Zeitraum", "Hinweis"];

    public sealed record Zeile(string Nummer, string Platz, string Ausstattung, bool Gesperrt, string? Boot, string? BootMasse, string? Eigner,
        string? Kontakt, string? Zeitraum, string? Hinweis);

    public sealed record Abschnitt(string Name, IReadOnlyList<Zeile> Zeilen);

    public static byte[] Erzeugen(string titel, DateOnly stichtag, IReadOnlyList<Abschnitt> abschnitte, bool liste, string? svg, VereinsDaten verein)
    {
        var plaetze = abschnitte.Sum(a => a.Zeilen.Count);
        var belegt = abschnitte.Sum(a => a.Zeilen.Count(z => z.Boot is not null));
        var gesperrt = abschnitte.Sum(a => a.Zeilen.Count(z => z.Gesperrt && z.Boot is null));
        var unterzeile = $"Stichtag {stichtag.ToString("dd.MM.yyyy", De)} · {plaetze} Plätze · {belegt} belegt · {plaetze - belegt - gesperrt} frei · {gesperrt} gesperrt";
        var doc = Dokument(8.5);

        Section NeueSeite()
        {
            var s = Pdf.Abschnitt(doc, quer: true, 12, kopfHoehe: 44);
            Kopf(s, $"{titel} – {verein.Name}", unterzeile);
            FussSeiten(s, $"Erstellt {DateTime.Now.ToString("dd.MM.yyyy", De)} · nur für den internen Gebrauch · ", farbe: Grau);
            return s;
        }

        if (svg is not null)
        {
            var s = NeueSeite();
            var leg = Tabelle(s, Breite(s), 10, 34, 10, 44, 10, 56, 10, 140, -1);
            var r = leg.AddRow();
            void Legende(int i, Color farbe, string text, bool rahmen = false)
            {
                var k = r.Cells[i];
                if (rahmen)
                {
                    Rahmen(k, 1.5, farbe);
                }
                else
                {
                    k.Shading.Color = farbe;
                }

                var p = Absatz(r.Cells[i + 1], text, farbe: Grau);
                p.Format.LeftIndent = 4;
            }

            Legende(0, Gruen, "frei");
            Legende(2, Navy, "belegt");
            Legende(4, Rot, "gesperrt");
            Legende(6, Rot, "Boot länger als Platz", rahmen: true);

            var hoehe = s.PageSetup.PageHeight.Point - s.PageSetup.TopMargin.Point - s.PageSetup.BottomMargin.Point - 26;
            if (SvgAlsPng(svg, Breite(s), hoehe) is { } png)
            {
                var p = s.AddParagraph();
                p.Format.SpaceBefore = 6;
                p.Format.Alignment = ParagraphAlignment.Center;
                BildEinpassen(p, png, Breite(s), hoehe);
            }
        }

        if (liste || svg is null)
        {
            var s = NeueSeite();
            var erster = true;
            foreach (var a in abschnitte)
            {
                var b = a.Zeilen.Count(z => z.Boot is not null);
                var kopf = s.AddParagraph();
                kopf.Format.SpaceBefore = erster ? 2 : 10;
                kopf.Format.SpaceAfter = 2;
                kopf.Format.KeepWithNext = true;
                erster = false;
                Lauf(kopf, a.Name, 11, Navy, fett: true);
                Lauf(kopf, $"   {b} von {a.Zeilen.Count} belegt", farbe: Grau);

                var t = Tabelle(s, Breite(s), 34, -1.7, -1.3, -1.9, 78, -2.2, -1.5, -1.4, -1.6);
                KopfZeile(t, Spalten, Navy, abstand: 3);
                foreach (var z in a.Zeilen)
                {
                    var leer = z.Boot is null;
                    var r = Zeile(t, 2.5);
                    Absatz(r.Cells[0], z.Nummer, fett: true);
                    Absatz(r.Cells[1], z.Platz);
                    Absatz(r.Cells[2], z.Ausstattung, farbe: Grau);
                    if (leer)
                    {
                        r.Cells[3].MergeRight = 4;
                        Absatz(r.Cells[3], z.Gesperrt ? "gesperrt" : "frei", farbe: z.Gesperrt ? Rot : Gruen, kursiv: true);
                    }
                    else
                    {
                        Absatz(r.Cells[3], z.Boot!, halbfett: true);
                        Absatz(r.Cells[4], z.BootMasse ?? "");
                        Absatz(r.Cells[5], z.Eigner ?? "");
                        Absatz(r.Cells[6], z.Kontakt ?? "");
                        Absatz(r.Cells[7], z.Zeitraum ?? "");
                    }

                    Absatz(r.Cells[8], z.Hinweis ?? "", farbe: Accent);
                }
            }
        }

        return Rendern(doc);
    }
}
