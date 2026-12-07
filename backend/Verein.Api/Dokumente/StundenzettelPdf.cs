using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Verein.Api.Dokumente;

/// <summary>
/// Stundenzettel als PDF-Liste (A4 hoch): je Zettel Kopf mit Datum, Bezeichnung und Summe, darunter die Zeilen. Für die
/// Jahresliste zusätzlich eine Zusammenfassung je Mitglied.
/// </summary>
public static class StundenzettelPdf
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private const string Navy = "#012A3F";
    private const string Accent = "#A42327";

    public sealed record Zeile(int Mitgliedsnummer, string Name, DateOnly Datum, decimal Stunden, string Taetigkeit, bool Bestaetigt);

    public sealed record Zettel(DateOnly Datum, string Bezeichnung, string? Termin, string Bemerkung, string? ErfasstVon, IReadOnlyList<Zeile> Zeilen);

    private static string Std(decimal s) => s.ToString("0.##", De);

    private static string Tag(DateOnly d) => d.ToString("dd.MM.yyyy", De);

    /// <param name="titel">Überschrift, z. B. „Stundenzettel 2026“ oder die Bezeichnung eines einzelnen Zettels.</param>
    /// <param name="jahresliste">Liste mehrerer Zettel (je Zettel eine Überschrift, am Ende die Stunden je Mitglied) statt eines einzelnen Zettels.</param>
    public static byte[] Erzeugen(string titel, IReadOnlyList<Zettel> zettel, bool jahresliste, DateOnly stand, VereinsDaten verein) =>
        Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(14, Unit.Millimetre);
            page.DefaultTextStyle(t => t.FontSize(9).FontColor("#1d2733"));
            var zeilen = zettel.Sum(z => z.Zeilen.Count);
            var stunden = zettel.Sum(z => z.Zeilen.Sum(x => x.Stunden));
            page.Header().PaddingBottom(6).BorderBottom(1.5f).BorderColor(Accent).Row(row =>
            {
                if (RechnungPdf.Stander.Value is { } bild)
                {
                    row.ConstantItem(34).PaddingRight(8).Image(bild).FitArea();
                }

                row.RelativeItem().Column(c =>
                {
                    c.Item().Text($"{titel} – {verein.Name}").FontSize(14).Bold().FontColor(Navy);
                    c.Item().Text($"Stand {Tag(stand)} · {(jahresliste ? $"{zettel.Count} Zettel · " : "")}{zeilen} Einträge · {Std(stunden)} Stunden")
                        .FontColor(Colors.Grey.Darken1);
                });
            });
            page.Content().PaddingTop(8).Column(col =>
            {
                if (zettel.Count == 0)
                {
                    col.Item().Text("Keine Stundenzettel.").FontColor(Colors.Grey.Darken1);
                }

                foreach (var z in zettel)
                {
                    col.Item().PaddingBottom(12).EnsureSpace(110).Element(e => Abschnitt(e, z, jahresliste));
                }

                if (jahresliste && zettel.Count > 0)
                {
                    col.Item().PageBreak();
                    col.Item().Element(e => JeMitglied(e, zettel));
                }
            });
            page.Footer().AlignRight().Text(t =>
            {
                t.DefaultTextStyle(s => s.FontSize(8).FontColor(Colors.Grey.Darken1));
                t.Span("Nur für den internen Gebrauch · Seite ");
                t.CurrentPageNumber();
                t.Span(" von ");
                t.TotalPages();
            });
        })).GeneratePdf();

    private static IContainer Kopf(IContainer c) => c.BorderBottom(1).BorderColor(Navy).PaddingVertical(3).PaddingRight(4);

    private static IContainer Zelle(IContainer c) => c.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(2.5f).PaddingRight(4);

    private static void Abschnitt(IContainer container, Zettel z, bool mitTitel) => container.Column(c =>
    {
        if (mitTitel)
        {
            c.Item().Row(r =>
            {
                r.RelativeItem().Text(t =>
                {
                    t.Span($"{Tag(z.Datum)}  ").SemiBold().FontColor(Navy);
                    t.Span(z.Bezeichnung).SemiBold().FontColor(Navy);
                });
                r.ConstantItem(110).AlignRight().Text($"{z.Zeilen.Count} Einträge · {Std(z.Zeilen.Sum(x => x.Stunden))} Std.").SemiBold();
            });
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
            c.Item().Text(string.Join(" · ", info)).FontSize(8.5f).FontColor(Colors.Grey.Darken1);
        }

        var abweichendesDatum = z.Zeilen.Any(x => x.Datum != z.Datum);
        c.Item().PaddingTop(3).Table(t =>
        {
            t.ColumnsDefinition(d =>
            {
                d.ConstantColumn(22);
                d.ConstantColumn(44);
                d.RelativeColumn(2.2f);
                d.RelativeColumn(3);
                if (abweichendesDatum)
                {
                    d.ConstantColumn(58);
                }

                d.ConstantColumn(46);
            });
            t.Header(h =>
            {
                h.Cell().Element(Kopf).Text("#").SemiBold();
                h.Cell().Element(Kopf).Text("Nr.").SemiBold();
                h.Cell().Element(Kopf).Text("Mitglied").SemiBold();
                h.Cell().Element(Kopf).Text("Tätigkeit").SemiBold();
                if (abweichendesDatum)
                {
                    h.Cell().Element(Kopf).Text("Datum").SemiBold();
                }

                h.Cell().Element(Kopf).AlignRight().Text("Stunden").SemiBold();
            });
            foreach (var (x, i) in z.Zeilen.Select((x, i) => (x, i)))
            {
                t.Cell().Element(Zelle).Text((i + 1).ToString(De)).FontColor(Colors.Grey.Darken1);
                t.Cell().Element(Zelle).Text(x.Mitgliedsnummer.ToString(De));
                t.Cell().Element(Zelle).Text(x.Bestaetigt ? x.Name : $"{x.Name} (nicht bestätigt)");
                t.Cell().Element(Zelle).Text(x.Taetigkeit == z.Bezeichnung ? "" : x.Taetigkeit);
                if (abweichendesDatum)
                {
                    t.Cell().Element(Zelle).Text(x.Datum == z.Datum ? "" : Tag(x.Datum));
                }

                t.Cell().Element(Zelle).AlignRight().Text(Std(x.Stunden));
            }
        });
        if (!mitTitel)
        {
            c.Item().AlignRight().PaddingTop(3).Text($"Summe {Std(z.Zeilen.Sum(x => x.Stunden))} Std.").Bold();
        }
    });

    private static void JeMitglied(IContainer container, IReadOnlyList<Zettel> zettel) => container.Column(c =>
    {
        var vergleich = StringComparer.Create(De, true);
        var je = zettel.SelectMany(z => z.Zeilen).GroupBy(x => (x.Mitgliedsnummer, x.Name))
            .Select(g => (g.Key.Mitgliedsnummer, g.Key.Name, Anzahl: g.Count(), Stunden: g.Sum(x => x.Stunden)))
            .OrderBy(x => x.Name, vergleich).ToList();
        c.Item().Text($"Stunden je Mitglied ({je.Count} Mitglieder)").FontSize(12).Bold().FontColor(Navy);
        c.Item().Text("Summe aller Einträge auf den Stundenzetteln oben (ohne online eingereichte Stunden).").FontSize(8.5f).FontColor(Colors.Grey.Darken1);
        c.Item().PaddingTop(4).Table(t =>
        {
            t.ColumnsDefinition(d =>
            {
                d.ConstantColumn(44);
                d.RelativeColumn();
                d.ConstantColumn(60);
                d.ConstantColumn(60);
            });
            t.Header(h =>
            {
                h.Cell().Element(Kopf).Text("Nr.").SemiBold();
                h.Cell().Element(Kopf).Text("Mitglied").SemiBold();
                h.Cell().Element(Kopf).AlignRight().Text("Einträge").SemiBold();
                h.Cell().Element(Kopf).AlignRight().Text("Stunden").SemiBold();
            });
            foreach (var x in je)
            {
                t.Cell().Element(Zelle).Text(x.Mitgliedsnummer.ToString(De));
                t.Cell().Element(Zelle).Text(x.Name);
                t.Cell().Element(Zelle).AlignRight().Text(x.Anzahl.ToString(De));
                t.Cell().Element(Zelle).AlignRight().Text(Std(x.Stunden));
            }

            t.Cell().ColumnSpan(3).PaddingTop(4).Text("Summe").Bold();
            t.Cell().PaddingTop(4).AlignRight().Text(Std(je.Sum(x => x.Stunden))).Bold();
        });
    });
}
