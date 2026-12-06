using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Verein.Api.Dokumente;

/// <summary>
/// Belegungsliste für Hafen oder Winterlager zu einem Stichtag (A4 quer): je Steg/Halle alle Plätze mit Boot, Eigner und
/// Zeitraum; wahlweise mit dem Lageplan als Grafik (SVG aus der Oberfläche) oder nur der Lageplan.
/// </summary>
public static class BelegungslistePdf
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private const string Navy = "#012A3F";
    private const string Accent = "#A42327";
    private const string Grau = "#6B7480";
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

        void Rahmen(PageDescriptor page)
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(12, Unit.Millimetre);
            page.DefaultTextStyle(t => t.FontSize(8.5f).FontColor("#1d2733"));
            page.Header().PaddingBottom(6).BorderBottom(1.5f).BorderColor(Accent).Row(row =>
            {
                if (RechnungPdf.Stander.Value is { } bild)
                {
                    row.ConstantItem(34).PaddingRight(8).Image(bild).FitArea();
                }

                row.RelativeItem().Column(c =>
                {
                    c.Item().Text($"{titel} – {verein.Name}").FontSize(14).Bold().FontColor(Navy);
                    c.Item().Text(unterzeile).FontColor(Grau);
                });
            });
            page.Footer().AlignRight().Text(t =>
            {
                t.DefaultTextStyle(s => s.FontSize(8).FontColor(Grau));
                t.Span($"Erstellt {DateTime.Now.ToString("dd.MM.yyyy", De)} · nur für den internen Gebrauch · Seite ");
                t.CurrentPageNumber();
                t.Span(" von ");
                t.TotalPages();
            });
        }

        return Document.Create(doc =>
        {
            if (svg is not null)
            {
                doc.Page(page =>
                {
                    Rahmen(page);
                    page.Content().PaddingTop(6).Column(c =>
                    {
                        c.Item().Row(r =>
                        {
                            void Legende(string farbe, string text, bool rahmen = false) =>
                                r.AutoItem().PaddingRight(12).Row(x =>
                                {
                                    var k = x.ConstantItem(10).Height(8).Background(rahmen ? "#FFFFFF" : farbe);
                                    if (rahmen)
                                    {
                                        k.Border(1.5f).BorderColor(farbe);
                                    }

                                    x.AutoItem().PaddingLeft(4).Text(text).FontColor(Grau);
                                });
                            Legende("#2E8B57", "frei");
                            Legende(Navy, "belegt");
                            Legende("#C0392B", "gesperrt");
                            Legende("#C0392B", "Boot länger als Platz", rahmen: true);
                        });
                        c.Item().PaddingTop(6).Extend().AlignCenter().AlignMiddle().Svg(svg).FitArea();
                    });
                });
            }

            if (!liste)
            {
                return;
            }

            doc.Page(page =>
            {
                Rahmen(page);
                page.Content().PaddingTop(6).Column(col =>
                {
                    foreach (var a in abschnitte)
                    {
                        var b = a.Zeilen.Count(z => z.Boot is not null);
                        col.Item().PaddingTop(8).PaddingBottom(2).Text(t =>
                        {
                            t.Span(a.Name).FontSize(11).Bold().FontColor(Navy);
                            t.Span($"   {b} von {a.Zeilen.Count} belegt").FontColor(Grau);
                        });
                        col.Item().Table(t =>
                        {
                            t.ColumnsDefinition(c =>
                            {
                                c.ConstantColumn(34);
                                c.RelativeColumn(1.7f);
                                c.RelativeColumn(1.3f);
                                c.RelativeColumn(1.9f);
                                c.ConstantColumn(78);
                                c.RelativeColumn(2.2f);
                                c.RelativeColumn(1.5f);
                                c.RelativeColumn(1.4f);
                                c.RelativeColumn(1.6f);
                            });
                            static IContainer Kopf(IContainer c) => c.BorderBottom(1).BorderColor(Navy).PaddingVertical(3).PaddingRight(4);
                            static IContainer Zelle(IContainer c) => c.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(2.5f).PaddingRight(4);
                            t.Header(h =>
                            {
                                foreach (var k in Spalten)
                                {
                                    h.Cell().Element(Kopf).Text(k).SemiBold().FontColor(Navy);
                                }
                            });
                            foreach (var z in a.Zeilen)
                            {
                                var leer = z.Boot is null;
                                t.Cell().Element(Zelle).Text(z.Nummer).Bold();
                                t.Cell().Element(Zelle).Text(z.Platz);
                                t.Cell().Element(Zelle).Text(z.Ausstattung).FontColor(Grau);
                                if (leer)
                                {
                                    t.Cell().ColumnSpan(5).Element(Zelle).Text(z.Gesperrt ? "gesperrt" : "frei")
                                        .Italic().FontColor(z.Gesperrt ? "#C0392B" : "#2E8B57");
                                }
                                else
                                {
                                    t.Cell().Element(Zelle).Text(z.Boot).SemiBold();
                                    t.Cell().Element(Zelle).Text(z.BootMasse ?? "");
                                    t.Cell().Element(Zelle).Text(z.Eigner ?? "");
                                    t.Cell().Element(Zelle).Text(z.Kontakt ?? "");
                                    t.Cell().Element(Zelle).Text(z.Zeitraum ?? "");
                                }

                                t.Cell().Element(Zelle).Text(z.Hinweis ?? "").FontColor(Accent);
                            }
                        });
                    }
                });
            });
        }).GeneratePdf();
    }
}
