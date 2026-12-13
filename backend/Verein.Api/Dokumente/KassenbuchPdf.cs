using MigraDoc.DocumentObjectModel;
using static Verein.Api.Dokumente.Pdf;

namespace Verein.Api.Dokumente;

/// <summary>
/// Ausdruck des Kassenbuchs (A4 quer): Vortrag, alle Buchungen eines Zeitraums mit laufendem Saldo, Summen der Einnahmen und
/// Ausgaben, Endbestand. Stornierte Buchungen und Stornobuchungen sind grau und beschriftet, Buchungen mit Beleg-Dateien markiert,
/// festgeschriebene Buchungen tragen ein Schloss.
/// </summary>
public static class KassenbuchPdf
{
    private static readonly string[] Spalten = ["Nr.", "Datum", "Beleg-Nr.", "Kategorie", "Text", "Einnahme", "Ausgabe", "Saldo"];

    private static readonly HashSet<int> Zahlen = [5, 6, 7];

    public sealed record Zeile(string Nr, DateOnly Datum, string BelegNr, string Kategorie, string Text, decimal? Einnahme, decimal? Ausgabe,
        decimal Saldo, string? StorniertDurch, string? StornoVon, int Belege, bool Festgeschrieben = false);

    public sealed record Inhalt(string Zeitraum, DateOnly Von, DateOnly Bis, decimal Vortrag, decimal Einnahmen, decimal Ausgaben, decimal Endbestand,
        IReadOnlyList<Zeile> Zeilen, DateTime GedrucktAm, string GedrucktVon, DateOnly? FestgeschriebenBis = null);

    private static string Euro(decimal d) => d.ToString("#,##0.00 €", De);

    private static string Tag(DateOnly d) => d.ToString("dd.MM.yyyy", De);

    public static byte[] Erzeugen(Inhalt inhalt, VereinsDaten verein)
    {
        ArgumentNullException.ThrowIfNull(inhalt);
        ArgumentNullException.ThrowIfNull(verein);
        var doc = Dokument(8.5);
        doc.Info.Title = $"Kassenbuch {verein.Name} – {inhalt.Zeitraum}";
        doc.Info.Subject = $"Vortrag {Euro(inhalt.Vortrag)}, Einnahmen {Euro(inhalt.Einnahmen)}, Ausgaben {Euro(inhalt.Ausgaben)}, "
            + $"Endbestand {Euro(inhalt.Endbestand)}";
        doc.Info.Author = inhalt.GedrucktVon;
        var s = Abschnitt(doc, quer: true, 14, kopfHoehe: 46);
        var gedruckt = $"gedruckt am {inhalt.GedrucktAm.ToString("dd.MM.yyyy HH:mm", De)}" + (inhalt.GedrucktVon.Length > 0 ? $" von {inhalt.GedrucktVon}" : "");
        var fest = inhalt.FestgeschriebenBis is { } f ? $" · 🔒 festgeschrieben bis {Tag(f)}" : " · nicht festgeschrieben";
        Kopf(s, $"Kassenbuch – {verein.Name}",
            $"Zeitraum {inhalt.Zeitraum} ({Tag(inhalt.Von)} – {Tag(inhalt.Bis)}) · {inhalt.Zeilen.Count} Buchungen{fest} · {gedruckt}");
        FussSeiten(s, $"Kassenbuch {inhalt.Zeitraum} · ");

        var t = Tabelle(s, Breite(s), 64, 52, 64, 96, -1, 64, 64, 70);
        KopfZeile(t, Spalten, Navy, rechtsbuendig: Zahlen);

        var vortrag = Zeile(t);
        vortrag.Shading.Color = HellGrau;
        Absatz(vortrag.Cells[1], Tag(inhalt.Von));
        Absatz(vortrag.Cells[4], "Vortrag (Bestand zu Beginn des Zeitraums)", kursiv: true);
        Absatz(vortrag.Cells[7], Euro(inhalt.Vortrag), halbfett: true, ausrichtung: ParagraphAlignment.Right);

        var textBreite = t.Columns[4].Width.Point - 4;
        foreach (var z in inhalt.Zeilen)
        {
            var grau = z.StorniertDurch is not null || z.StornoVon is not null;
            var farbe = grau ? GrauDunkel : Pdf.Text;
            var r = Zeile(t);
            Absatz(r.Cells[0], z.Festgeschrieben ? $"{z.Nr} 🔒" : z.Nr, farbe: farbe);
            Absatz(r.Cells[1], Tag(z.Datum), farbe: farbe);
            if (z.BelegNr.Length > 0)
            {
                Absatz(r.Cells[2], Umbruch(z.BelegNr, 8.5, t.Columns[2].Width.Point - 4), farbe: farbe);
            }

            if (z.Belege > 0)
            {
                Absatz(r.Cells[2], z.Belege == 1 ? "[1 Datei]" : $"[{z.Belege} Dateien]", 7, Grau);
            }

            Absatz(r.Cells[3], z.Kategorie, farbe: farbe);
            Absatz(r.Cells[4], Umbruch(z.Text, 8.5, textBreite), farbe: farbe);
            if (z.StorniertDurch is not null)
            {
                Absatz(r.Cells[4], $"STORNIERT durch Nr. {z.StorniertDurch}", 7, Accent, halbfett: true);
            }

            if (z.StornoVon is not null)
            {
                Absatz(r.Cells[4], $"STORNOBUCHUNG zu Nr. {z.StornoVon}", 7, Accent, halbfett: true);
            }

            if (z.Einnahme is { } e)
            {
                Absatz(r.Cells[5], Euro(e), farbe: farbe, ausrichtung: ParagraphAlignment.Right);
            }

            if (z.Ausgabe is { } a)
            {
                Absatz(r.Cells[6], Euro(a), farbe: farbe, ausrichtung: ParagraphAlignment.Right);
            }

            Absatz(r.Cells[7], Euro(z.Saldo), ausrichtung: ParagraphAlignment.Right);
        }

        if (inhalt.Zeilen.Count == 0)
        {
            Absatz(Zeile(t).Cells[4], "Keine Buchungen im Zeitraum.", farbe: GrauDunkel, kursiv: true);
        }

        var summen = Zeile(t);
        summen.Shading.Color = HellGrau;
        Absatz(summen.Cells[4], "Summen", halbfett: true);
        Absatz(summen.Cells[5], Euro(inhalt.Einnahmen), halbfett: true, ausrichtung: ParagraphAlignment.Right);
        Absatz(summen.Cells[6], Euro(inhalt.Ausgaben), halbfett: true, ausrichtung: ParagraphAlignment.Right);
        var ende = Zeile(t);
        ende.Shading.Color = HellGrau;
        Absatz(ende.Cells[1], Tag(inhalt.Bis));
        Absatz(ende.Cells[4], "Endbestand", fett: true);
        Absatz(ende.Cells[7], Euro(inhalt.Endbestand), fett: true, ausrichtung: ParagraphAlignment.Right);

        Absatz(s, "Stornierte Buchungen bleiben sichtbar und werden durch eine Gegenbuchung (Stornobuchung) ausgeglichen; beide sind grau gedruckt. "
            + "„[n Dateien]“: zur Buchung sind Beleg-Dateien im Kassenbuch hinterlegt. 🔒: Buchung liegt im festgeschriebenen Zeitraum.", 7, GrauDunkel, abstandOben: 8);
        return Rendern(doc);
    }
}
