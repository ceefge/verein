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

    public sealed record AnhangEintrag(string Dateiname, long Groesse, bool Oeffentlich);

    /// <summary>„Beschreibung des Boots“ (als Blöcke) und die Liste der Anhänge.</summary>
    public sealed record Beschreibung(IReadOnlyList<HtmlBloecke.Block> Bloecke, bool Oeffentlich, IReadOnlyList<AnhangEintrag> Anhaenge);

    public sealed record Inhalt(string Boot, IReadOnlyList<Feld>? Stammdaten, IReadOnlyList<HistorieEintrag>? Historie,
        IReadOnlyList<BildEintrag>? Bilder, Haftpflicht? Haftpflicht, Beschreibung? Beschreibung = null);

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

                if (inhalt.Beschreibung is { } be)
                {
                    col.Item().Column(c =>
                    {
                        c.Item().Element(x => Abschnitt(x, "Beschreibung des Boots" + (be.Oeffentlich && be.Bloecke.Count > 0 ? " (für alle Mitglieder sichtbar)" : "")));
                        if (be.Bloecke.Count == 0)
                        {
                            c.Item().PaddingTop(4).Text("Keine Beschreibung.").FontColor(Colors.Grey.Darken1);
                        }

                        c.Item().PaddingTop(4).Column(z =>
                        {
                            z.Spacing(4);
                            foreach (var b in be.Bloecke)
                            {
                                z.Item().Element(x => BlockZeichnen(x, b));
                            }
                        });
                        c.Item().PaddingTop(8).Text($"Anhänge ({be.Anhaenge.Count})").SemiBold().FontColor(Navy);
                        if (be.Anhaenge.Count == 0)
                        {
                            c.Item().Text("Keine Anhänge.").FontColor(Colors.Grey.Darken1);
                        }

                        foreach (var a in be.Anhaenge)
                        {
                            c.Item().PaddingVertical(1).Text(t =>
                            {
                                t.Span(a.Dateiname);
                                t.Span($"  {Groesse(a.Groesse)}{(a.Oeffentlich ? " · öffentlich" : "")}").FontSize(8.5f).FontColor(Colors.Grey.Darken1);
                            });
                        }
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

    private static string Groesse(long b) => b >= 1024 * 1024
        ? (b / 1024d / 1024d).ToString("0.0", De) + " MB"
        : Math.Max(1, (int)Math.Round(b / 1024d)).ToString(De) + " KB";

    private static void BlockZeichnen(IContainer c, HtmlBloecke.Block b)
    {
        switch (b.Art)
        {
            case HtmlBloecke.Art.Bild:
                c.PaddingVertical(2).MaxHeight(380).AlignCenter().Image(b.Bild!).FitArea();
                return;
            case HtmlBloecke.Art.Linie:
                c.PaddingVertical(3).LineHorizontal(0.5f).LineColor(Colors.Grey.Lighten1);
                return;
            case HtmlBloecke.Art.Listenpunkt:
                c.PaddingLeft(10 * Math.Max(0, b.Ebene - 1)).Row(r =>
                {
                    r.ConstantItem(16).Text(b.Marke ?? "");
                    r.RelativeItem().Text(t => Laeufe(t, b.Laeufe));
                });
                return;
            case HtmlBloecke.Art.Zitat:
                c.BorderLeft(2).BorderColor(Colors.Grey.Lighten1).PaddingLeft(6).Text(t =>
                {
                    t.DefaultTextStyle(s => s.Italic().FontColor(Colors.Grey.Darken2));
                    Laeufe(t, b.Laeufe);
                });
                return;
            case HtmlBloecke.Art.Ueberschrift2 or HtmlBloecke.Art.Ueberschrift3 or HtmlBloecke.Art.Ueberschrift4:
                var groesse = b.Art switch { HtmlBloecke.Art.Ueberschrift2 => 13f, HtmlBloecke.Art.Ueberschrift3 => 11.5f, _ => 10.5f };
                c.PaddingTop(4).Text(t =>
                {
                    t.DefaultTextStyle(s => s.FontSize(groesse).SemiBold().FontColor(Navy));
                    Laeufe(t, b.Laeufe);
                });
                return;
            default:
                c.Text(t => Laeufe(t, b.Laeufe));
                return;
        }
    }

    private static void Laeufe(TextDescriptor t, IReadOnlyList<HtmlBloecke.Lauf> laeufe)
    {
        foreach (var l in laeufe)
        {
            var span = l.Link is { Length: > 0 } link ? t.Hyperlink(l.Text, link).FontColor(Accent).Underline() : t.Span(l.Text);
            if (l.Fett)
            {
                span.Bold();
            }

            if (l.Kursiv)
            {
                span.Italic();
            }

            if (l.Unterstrichen)
            {
                span.Underline();
            }

            if (l.Durchgestrichen)
            {
                span.Strikethrough();
            }
        }
    }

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
