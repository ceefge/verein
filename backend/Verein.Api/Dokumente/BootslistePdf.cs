using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Verein.Api.Dokumente;

/// <summary>Bootsliste mit Eignern und aktuellem Platz (A4 quer), sortiert nach Eigner oder Bootsname.</summary>
public static class BootslistePdf
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private const string Navy = "#012A3F";
    private const string Accent = "#A42327";
    private static readonly string[] Spalten = ["Boot", "Typ / Kennzeichen", "L × B × T (m)", "Eigner", "Telefon", "E-Mail", "Platz"];

    public sealed record Eintrag(Guid Id, string Boot, string Typ, string Kennzeichen, decimal Laenge, decimal Breite, decimal Tiefgang,
        int? Mitgliedsnummer, string Eigner, string Telefon, string Email, string Plaetze, string Liegeort = "");

    public static byte[] Erzeugen(IReadOnlyList<Eintrag> boote, DateOnly stand, bool nachBoot, VereinsDaten verein) =>
        Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(14, Unit.Millimetre);
            page.DefaultTextStyle(t => t.FontSize(9).FontColor("#1d2733"));
            page.Header().PaddingBottom(6).BorderBottom(1.5f).BorderColor(Accent).Row(row =>
            {
                if (RechnungPdf.Stander.Value is { } bild)
                {
                    row.ConstantItem(34).PaddingRight(8).Image(bild).FitArea();
                }

                row.RelativeItem().Column(c =>
                {
                    c.Item().Text($"Bootsliste – {verein.Name}").FontSize(14).Bold().FontColor(Navy);
                    c.Item().Text($"Stand {stand.ToString("dd.MM.yyyy", De)} · {boote.Count} Boote · sortiert nach {(nachBoot ? "Bootsname" : "Eigner")}")
                        .FontColor(Colors.Grey.Darken1);
                });
            });
            page.Content().PaddingTop(8).Table(t =>
            {
                t.ColumnsDefinition(c =>
                {
                    c.RelativeColumn(2.2f);
                    c.RelativeColumn(1.8f);
                    c.ConstantColumn(78);
                    c.RelativeColumn(2.6f);
                    c.RelativeColumn(1.6f);
                    c.RelativeColumn(2.6f);
                    c.RelativeColumn(1.8f);
                });
                static IContainer Kopf(IContainer c) => c.BorderBottom(1).BorderColor(Navy).PaddingVertical(4).PaddingRight(4);
                static IContainer Zelle(IContainer c) => c.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(3).PaddingRight(4);
                t.Header(h =>
                {
                    foreach (var k in Spalten)
                    {
                        h.Cell().Element(Kopf).Text(k).SemiBold().FontColor(Navy);
                    }
                });
                foreach (var b in boote)
                {
                    t.Cell().Element(Zelle).Text(b.Boot).SemiBold();
                    t.Cell().Element(Zelle).Text(string.Join(" · ", new[] { b.Typ, b.Kennzeichen }.Where(x => x.Length > 0)));
                    t.Cell().Element(Zelle).Text($"{b.Laenge.ToString("0.00", De)} × {b.Breite.ToString("0.00", De)} × {b.Tiefgang.ToString("0.00", De)}");
                    t.Cell().Element(Zelle).Text(b.Mitgliedsnummer is { } nr ? $"{b.Eigner} ({nr})" : b.Eigner);
                    t.Cell().Element(Zelle).Text(b.Telefon);
                    t.Cell().Element(Zelle).Text(b.Email);
                    t.Cell().Element(Zelle).Text(b.Plaetze.Length > 0 ? b.Plaetze : b.Liegeort.Length > 0 ? b.Liegeort : "ohne Vereinsplatz")
                        .FontColor(b.Plaetze.Length > 0 ? "#1d2733" : Colors.Grey.Darken1);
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
}
