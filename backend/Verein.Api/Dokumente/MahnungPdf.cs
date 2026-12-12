using MigraDoc.DocumentObjectModel;
using Verein.Core.Finanzen;
using static Verein.Api.Dokumente.Pdf;

namespace Verein.Api.Dokumente;

/// <summary>Zahlungserinnerung bzw. Mahnung auf dem Briefbogen des Vereins (wie die Rechnung), im Vorschlag mit Wasserzeichen.</summary>
public static class MahnungPdf
{
    public static byte[] Erzeugen(MahnInhalt m, bool entwurf, VereinsDaten verein)
    {
        var doc = Dokument(10, Schwarz);
        Seite(doc, m, entwurf, verein);
        return Rendern(doc);
    }

    public static byte[] Sammeldruck(IEnumerable<MahnInhalt> mahnungen, VereinsDaten verein)
    {
        var doc = Dokument(10, Schwarz);
        foreach (var m in mahnungen)
        {
            Seite(doc, m, false, verein);
        }

        if (doc.Sections.Count == 0)
        {
            doc.AddSection();
        }

        return Rendern(doc);
    }

    private static string Euro(decimal b) => RechnungPdf.Euro(b);

    private static string Tag(DateOnly d) => RechnungPdf.Tag(d);

    private static void Seite(Document doc, MahnInhalt m, bool entwurf, VereinsDaten verein)
    {
        RechnungPdf.Brief(doc, verein, entwurf, m.Name, m.Strasse, m.PlzOrt,
            [("Datum", Tag(m.Datum)), ("Mitgliedsnummer", m.Mitgliedsnummer.ToString(De)), ("Zahlbar bis", Tag(m.Frist))],
            s =>
            {
                Absatz(s, m.Titel, 16, m.Stufe >= 2 ? Accent : Navy, fett: true, abstandOben: 10);
                Absatz(s, $"Hallo {m.Name},", abstandOben: 8);
                Absatz(s, m.Text ?? MahnOptions.StandardText(m.Stufe), abstandOben: 4);

                Abstand(s, 12);
                var t = Tabelle(s, Breite(s), 78, -1, 62, 62, 62, 62);
                KopfZeile(t, ["Rechnung", "Bezeichnung", "fällig seit", "Betrag", "bezahlt", "offen"], rechtsbuendig: new HashSet<int> { 2, 3, 4, 5 },
                    rechts: 0);
                foreach (var p in m.Positionen)
                {
                    var z = Zeile(t, 4, 0);
                    Absatz(z.Cells[0], p.Rechnung is null ? "" : $"{p.Rechnung}\n{(p.Rechnungsdatum is { } d ? Tag(d) : "")}", 8.5);
                    Absatz(z.Cells[1], p.Zweck).Format.RightIndent = 4;
                    Absatz(z.Cells[2], Tag(p.Faellig), ausrichtung: ParagraphAlignment.Right);
                    Absatz(z.Cells[3], Euro(p.Betrag), ausrichtung: ParagraphAlignment.Right);
                    Absatz(z.Cells[4], p.Bezahlt > 0 ? Euro(p.Bezahlt) : "", ausrichtung: ParagraphAlignment.Right);
                    Absatz(z.Cells[5], Euro(p.Betrag - p.Bezahlt), ausrichtung: ParagraphAlignment.Right);
                }

                var summen = new List<(string, decimal, bool)> { ("offene Posten", m.Offen, false) };
                if (m.Gebuehr > 0)
                {
                    summen.Add(("Mahngebühr", m.Gebuehr, false));
                }

                summen.Add(("Zu zahlen", m.Summe, true));
                RechnungPdf.Summen(s, summen);

                Absatz(s, $"Bitte überweise {Euro(m.Summe)} bis zum {Tag(m.Frist)} auf das unten genannte Vereinskonto. "
                    + $"Verwendungszweck: {string.Join(", ", m.Positionen.Select(p => p.Rechnung).OfType<string>().Distinct().Append($"Mitglied {m.Mitgliedsnummer}"))}.",
                    abstandOben: 14);
                Absatz(s, "Hast du inzwischen bezahlt, betrachte dieses Schreiben bitte als gegenstandslos. Bei Fragen oder wenn es gerade "
                    + "schwierig ist, melde dich gern – wir finden eine Lösung.", farbe: GrauDunkel, abstandOben: 4);
                RechnungPdf.Bank(s, verein);
            });
    }
}
