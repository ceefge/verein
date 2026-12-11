using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Verein.Api.Dokumente;

/// <summary>Bootsakte als PDF (A4): wählbar Stammdaten, Historie, Bilder und das aktuelle Foto der Haftpflicht-Police.</summary>
public static class BootAktePdf
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private const string Navy = "#012A3F";
    private const string Accent = "#A42327";

    public sealed record Feld(string Name, string Wert);

    public sealed record HistorieEintrag(DateTime Zeit, string Art, string Text, string Autor);

    public sealed record BildEintrag(byte[] Daten, string Unterschrift);

    public sealed record Haftpflicht(string Stand, IReadOnlyList<Feld> Angaben, byte[]? Foto, bool PdfAngehaengt);

    public sealed record Inhalt(string Boot, IReadOnlyList<Feld>? Stammdaten, IReadOnlyList<HistorieEintrag>? Historie,
        IReadOnlyList<BildEintrag>? Bilder, Haftpflicht? Haftpflicht);

    public static byte[] Erzeugen(Inhalt inhalt, DateTime erstellt, VereinsDaten verein) =>
        Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(16, Unit.Millimetre);
            page.DefaultTextStyle(t => t.FontSize(9.5f).FontColor("#1d2733"));
            page.Header().PaddingBottom(6).BorderBottom(1.5f).BorderColor(Accent).Row(row =>
            {
                if (RechnungPdf.Stander.Value is { } bild)
                {
                    row.ConstantItem(34).PaddingRight(8).Image(bild).FitArea();
                }

                row.RelativeItem().Column(c =>
                {
                    c.Item().Text($"Bootsakte „{inhalt.Boot}“").FontSize(15).Bold().FontColor(Navy);
                    c.Item().Text($"{verein.Name} · erstellt {erstellt.ToString("dd.MM.yyyy HH:mm", De)}").FontColor(Colors.Grey.Darken1);
                });
            });
            page.Content().PaddingTop(10).Column(col =>
            {
                col.Spacing(14);
                if (inhalt.Stammdaten is { } felder)
                {
                    col.Item().Column(c =>
                    {
                        c.Item().Element(x => Abschnitt(x, "Stammdaten"));
                        c.Item().Element(x => Felder(x, felder));
                    });
                }

                if (inhalt.Historie is { } historie)
                {
                    col.Item().Column(c =>
                    {
                        c.Item().Element(x => Abschnitt(x, $"Historie ({historie.Count} Einträge)"));
                        c.Item().Table(t =>
                        {
                            t.ColumnsDefinition(d =>
                            {
                                d.ConstantColumn(78);
                                d.ConstantColumn(70);
                                d.RelativeColumn();
                            });
                            static IContainer Zelle(IContainer x) => x.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(3).PaddingRight(6);
                            foreach (var e in historie)
                            {
                                t.Cell().Element(Zelle).Text(e.Zeit.ToString("dd.MM.yyyy HH:mm", De)).FontSize(8.5f);
                                t.Cell().Element(Zelle).Text(e.Art).FontSize(8.5f).FontColor(Colors.Grey.Darken1);
                                t.Cell().Element(Zelle).Column(z =>
                                {
                                    z.Item().Text(e.Text);
                                    if (e.Autor.Length > 0)
                                    {
                                        z.Item().Text(e.Autor).FontSize(8).FontColor(Colors.Grey.Darken1);
                                    }
                                });
                            }
                        });
                        if (historie.Count == 0)
                        {
                            c.Item().Text("Keine Einträge.").FontColor(Colors.Grey.Darken1);
                        }
                    });
                }
                if (inhalt.Bilder is { } bilder)
                {
                    col.Item().Column(c =>
                    {
                        c.Item().Element(x => Abschnitt(x, $"Bilder ({bilder.Count})"));
                        if (bilder.Count == 0)
                        {
                            c.Item().Text("Keine Bilder.").FontColor(Colors.Grey.Darken1);
                        }

                        foreach (var paar in bilder.Chunk(2))
                        {
                            c.Item().PaddingBottom(8).Row(r =>
                            {
                                r.Spacing(10);
                                foreach (var b in paar)
                                {
                                    r.RelativeItem().Column(z =>
                                    {
                                        z.Item().Height(180).AlignCenter().Image(b.Daten).FitArea();
                                        if (b.Unterschrift.Length > 0)
                                        {
                                            z.Item().PaddingTop(2).Text(b.Unterschrift).FontSize(8.5f).FontColor(Colors.Grey.Darken1);
                                        }
                                    });
                                }

                                if (paar.Length == 1)
                                {
                                    r.RelativeItem();
                                }
                            });
                        }
                    });
                }

                if (inhalt.Haftpflicht is { } h)
                {
                    col.Item().Column(c =>
                    {
                        c.Item().Element(x => Abschnitt(x, $"Haftpflichtversicherung – {h.Stand}"));
                        c.Item().Element(x => Felder(x, h.Angaben));
                        if (h.Foto is { } foto)
                        {
                            c.Item().PaddingTop(6).MaxHeight(560).AlignCenter().Image(foto).FitArea();
                        }
                        else if (h.PdfAngehaengt)
                        {
                            c.Item().PaddingTop(4).Text("Die Police liegt als PDF vor und ist am Ende dieses Dokuments angehängt.").Italic()
                                .FontColor(Colors.Grey.Darken1);
                        }
                    });
                }

            });
            page.Footer().AlignRight().Text(t =>
            {
                t.DefaultTextStyle(s => s.FontSize(8).FontColor(Colors.Grey.Darken1));
                t.Span("Seite ");
                t.CurrentPageNumber();
                t.Span(" von ");
                t.TotalPages();
            });
        })).GeneratePdf();

    private static void Abschnitt(IContainer c, string titel) =>
        c.PaddingBottom(4).BorderBottom(0.8f).BorderColor(Navy).Text(titel).FontSize(12).SemiBold().FontColor(Navy);

    private static void Felder(IContainer c, IReadOnlyList<Feld> felder) => c.PaddingTop(4).Table(t =>
    {
        t.ColumnsDefinition(d =>
        {
            d.ConstantColumn(120);
            d.RelativeColumn();
        });
        foreach (var f in felder)
        {
            t.Cell().PaddingVertical(2).Text(f.Name).FontColor(Colors.Grey.Darken1);
            t.Cell().PaddingVertical(2).Text(f.Wert);
        }
    });

    /// <summary>PDF-Police an die Akte anhängen (qpdf über QuestPDF); bei Fehlern bleibt die Akte ohne Anhang.</summary>
    public static byte[] Anhaengen(byte[] akte, byte[] anhang)
    {
        var ordner = Directory.CreateTempSubdirectory("bootakte-");
        try
        {
            var a = Path.Combine(ordner.FullName, "akte.pdf");
            var b = Path.Combine(ordner.FullName, "anhang.pdf");
            var ziel = Path.Combine(ordner.FullName, "ziel.pdf");
            File.WriteAllBytes(a, akte);
            File.WriteAllBytes(b, anhang);
            DocumentOperation.LoadFile(a).MergeFile(b).Save(ziel);
            return File.ReadAllBytes(ziel);
        }
        finally
        {
            ordner.Delete(true);
        }
    }
}
