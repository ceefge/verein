using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Verein.Core.Finanzen;

namespace Verein.Api.Dokumente;

/// <summary>Rechnung als PDF (A4, Anschrift im Fensterbereich nach DIN 5008), im Entwurf mit Wasserzeichen.</summary>
public static class RechnungPdf
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private const string Navy = "#012A3F";
    private const string Accent = "#A42327";

    internal static readonly Lazy<byte[]?> Stander = new(() =>
    {
        using var stream = typeof(RechnungPdf).Assembly.GetManifestResourceStream("Verein.Api.Brand.stander.png");
        if (stream is null)
        {
            return null;
        }

        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    });

    public static byte[] Erzeugen(RechnungInhalt r, int jahr, VereinsDaten verein) =>
        Document.Create(doc => Seite(doc, r, jahr, verein)).GeneratePdf();

    /// <summary>Mehrere Rechnungen in einem PDF (Druck für den Postversand).</summary>
    public static byte[] Sammeldruck(IEnumerable<(RechnungInhalt Inhalt, int Jahr)> rechnungen, VereinsDaten verein) =>
        Document.Create(doc =>
        {
            foreach (var (inhalt, jahr) in rechnungen)
            {
                Seite(doc, inhalt, jahr, verein);
            }
        }).GeneratePdf();

    internal static string Euro(decimal b) => b.ToString("#,##0.00 €", De);

    internal static string Tag(DateOnly d) => d.ToString("dd.MM.yyyy", De);

    private static void Seite(IDocumentContainer doc, RechnungInhalt r, int jahr, VereinsDaten verein)
    {
        ArgumentNullException.ThrowIfNull(r);
        var entwurf = r.Nummer is null;
        Brief(doc, verein, entwurf, r.Name, r.Strasse, r.PlzOrt,
            [("Rechnungsnummer", r.Nummer ?? "– Entwurf –"), ("Rechnungsdatum", Tag(r.Datum)), ("Mitgliedsnummer", r.Mitgliedsnummer.ToString(De)),
                ("Zahlbar bis", Tag(r.Faellig))],
            col =>
            {
                col.Item().PaddingTop(6).Text(entwurf ? r.Titel(jahr) : $"{r.Titel(jahr)} – Nr. {r.Nummer}")
                    .FontSize(16).Bold().FontColor(Navy);
                col.Item().PaddingTop(4).Text($"Hallo {r.Name},");
                col.Item().Text(r.Art == RechnungArt.Liegeplatz
                    ? $"für deinen Liegeplatz bzw. Winterlagerplatz {jahr} berechnen wir nach der Gebührenordnung (Bootslänge):"
                    : $"für das Jahr {jahr} stellen wir dir die folgenden Beträge in Rechnung:");

                col.Item().PaddingTop(8).Table(t =>
                {
                    t.ColumnsDefinition(c =>
                    {
                        c.ConstantColumn(24);
                        c.RelativeColumn();
                        c.ConstantColumn(70);
                        c.ConstantColumn(70);
                        c.ConstantColumn(70);
                    });
                    static IContainer Kopf(IContainer c) => c.BorderBottom(1).BorderColor(Navy).PaddingVertical(4);
                    static IContainer Zelle(IContainer c) => c.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(4);
                    t.Header(h =>
                    {
                        h.Cell().Element(Kopf).Text("Pos.").SemiBold();
                        h.Cell().Element(Kopf).Text("Bezeichnung").SemiBold();
                        h.Cell().Element(Kopf).AlignRight().Text("Betrag").SemiBold();
                        h.Cell().Element(Kopf).AlignRight().Text("bezahlt").SemiBold();
                        h.Cell().Element(Kopf).AlignRight().Text("offen").SemiBold();
                    });
                    var nr = 1;
                    foreach (var p in r.Positionen)
                    {
                        t.Cell().Element(Zelle).Text((nr++).ToString(De));
                        t.Cell().Element(Zelle).Text(p.Zweck);
                        t.Cell().Element(Zelle).AlignRight().Text(Euro(p.Betrag));
                        t.Cell().Element(Zelle).AlignRight().Text(p.Bezahlt > 0 ? Euro(p.Bezahlt) : "");
                        t.Cell().Element(Zelle).AlignRight().Text(Euro(p.Betrag - p.Bezahlt));
                    }
                });

                col.Item().AlignRight().Width(230).PaddingTop(6).Column(s =>
                {
                    void Summe(string name, decimal wert, bool fett = false) => s.Item().Row(z =>
                    {
                        var n = z.RelativeItem().Text(name);
                        var w = z.ConstantItem(90).AlignRight().Text(Euro(wert));
                        if (fett)
                        {
                            n.Bold();
                            w.Bold();
                        }
                    });

                    Summe("Summe", r.Summe);
                    if (r.Bezahlt > 0)
                    {
                        Summe("abzüglich bereits bezahlt", -r.Bezahlt);
                    }

                    s.Item().PaddingVertical(2).LineHorizontal(1).LineColor(Navy);
                    Summe("Zu zahlen", r.Offen, fett: true);
                });

                col.Item().PaddingTop(10).Text(r.Offen > 0
                    ? $"Bitte überweise {Euro(r.Offen)} bis zum {Tag(r.Faellig)} auf das unten genannte Vereinskonto. "
                      + $"Verwendungszweck: {r.Nummer ?? "(Rechnungsnummer)"} / Mitglied {r.Mitgliedsnummer}."
                    : "Der Betrag ist bereits vollständig bezahlt – vielen Dank!");
                col.Item().PaddingTop(6).Background(Colors.Grey.Lighten4).Padding(8).Column(b =>
                {
                    b.Item().Text("Bankverbindung").SemiBold().FontColor(Navy);
                    b.Item().Text($"IBAN {verein.Iban} · BIC {verein.Bic} · {verein.Bank}");
                });
                if (!string.IsNullOrWhiteSpace(verein.Hinweis))
                {
                    col.Item().PaddingTop(6).Text(verein.Hinweis).FontSize(8.5f).FontColor(Colors.Grey.Darken1);
                }
            });
    }

    /// <summary>
    /// Briefbogen des Vereins (Kopf mit Stander, Anschriftfeld im Fenster, Datenblock rechts, Fuß mit Bank/Register);
    /// <paramref name="rumpf"/> füllt den Text, Gruß folgt. Im Entwurf mit Wasserzeichen.
    /// </summary>
    internal static void Brief(IDocumentContainer doc, VereinsDaten verein, bool entwurf, string name, string strasse, string plzOrt,
        IReadOnlyList<(string Name, string Wert)> daten, Action<ColumnDescriptor> rumpf)
    {
        ArgumentNullException.ThrowIfNull(verein);
        doc.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.MarginHorizontal(20, Unit.Millimetre);
            page.MarginTop(12, Unit.Millimetre);
            page.MarginBottom(12, Unit.Millimetre);
            page.DefaultTextStyle(t => t.FontSize(10).FontColor(Colors.Grey.Darken4));

            if (entwurf)
            {
                page.Background().AlignCenter().AlignMiddle().Rotate(-35)
                    .Text("ENTWURF").FontSize(110).Bold().FontColor(Colors.Red.Lighten4);
            }

            page.Header().Column(col =>
            {
                col.Item().Background(Navy).Height(44).PaddingVertical(7).PaddingHorizontal(12).Row(row =>
                {
                    row.Spacing(10);
                    if (Stander.Value is { } bild)
                    {
                        row.ConstantItem(30 * 72f / 55f).Image(bild).FitArea();
                    }

                    row.AutoItem().AlignMiddle().Text(verein.Name).FontSize(15).Bold().FontColor(Colors.White);
                });
                col.Item().Height(3).Background(Accent);
            });

            page.Content().PaddingTop(14, Unit.Millimetre).Column(col =>
            {
                col.Spacing(4);
                col.Item().Row(row =>
                {
                    // Anschriftfeld (Fenster) links, Daten rechts.
                    row.RelativeItem(3).Height(40, Unit.Millimetre).Column(a =>
                    {
                        a.Item().Text($"{verein.Name} · {verein.Strasse} · {verein.PlzOrt}").FontSize(7).Underline().FontColor(Colors.Grey.Darken1);
                        a.Item().PaddingTop(4).Text(name).FontSize(11);
                        a.Item().Text(strasse).FontSize(11);
                        a.Item().Text(plzOrt).FontSize(11);
                    });
                    row.RelativeItem(2).Column(info =>
                    {
                        foreach (var (n, w) in daten)
                        {
                            info.Item().Row(z =>
                            {
                                z.RelativeItem().Text(n).FontColor(Colors.Grey.Darken1);
                                z.RelativeItem().AlignRight().Text(w).SemiBold();
                            });
                        }
                    });
                });

                rumpf(col);

                col.Item().PaddingTop(10).Text("Mit seglerischen Grüßen");
                col.Item().Text($"Kassenwart, {verein.Name}");
            });

            page.Footer().BorderTop(0.5f).BorderColor(Colors.Grey.Lighten1).PaddingTop(4).Row(row =>
            {
                row.RelativeItem().Text($"{verein.Name}\n{verein.Strasse}, {verein.PlzOrt}\n{verein.Email}").FontSize(7).FontColor(Colors.Grey.Darken1);
                row.RelativeItem().Text($"{verein.Bank}\nIBAN {verein.Iban}\nBIC {verein.Bic}").FontSize(7).FontColor(Colors.Grey.Darken1);
                row.RelativeItem().Text($"{verein.Register}\n{verein.Vorstand}").FontSize(7).FontColor(Colors.Grey.Darken1);
                row.ConstantItem(40).AlignRight().AlignBottom().Text(t =>
                {
                    t.DefaultTextStyle(x => x.FontSize(7).FontColor(Colors.Grey.Darken1));
                    t.CurrentPageNumber();
                    t.Span(" / ");
                    t.TotalPages();
                });
            });
        });
    }
}
