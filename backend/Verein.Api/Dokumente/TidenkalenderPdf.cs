using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Verein.Api.Tiden;

namespace Verein.Api.Dokumente;

/// <summary>Tidenkalender eines Hafens für einen Monat (A4 hoch): je Tag Hoch- und Niedrigwasser mit Uhrzeit und Höhe.</summary>
public static class TidenkalenderPdf
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private const string Navy = "#012A3F";
    private const string Accent = "#A42327";
    private const string Grau = "#6B7480";
    private const string Hell = "#EEF3F7";
    private static readonly string[] Kopf = ["Tag", "", "", "", "", "Mond"];

    private static readonly Dictionary<string, string> MondText = new()
    {
        ["Neumond"] = "● Neumond", ["ErstesViertel"] = "◐ erstes Viertel", ["Vollmond"] = "○ Vollmond", ["LetztesViertel"] = "◑ letztes Viertel",
    };

    public static byte[] Erzeugen(TidenModul.KalenderDto k, DateOnly monat, DateOnly von, DateOnly bis, TimeZoneInfo zone, VereinsDaten verein)
    {
        ArgumentNullException.ThrowIfNull(k);
        ArgumentNullException.ThrowIfNull(verein);
        DateTimeOffset L(DateTimeOffset z) => TimeZoneInfo.ConvertTime(z, zone);
        var tage = Enumerable.Range(0, bis.DayNumber - von.DayNumber + 1).Select(von.AddDays).ToList();
        var jeTag = k.Ereignisse.ToLookup(e => DateOnly.FromDateTime(L(e.Zeit).DateTime));
        var mondJeTag = k.Mond.ToLookup(m => DateOnly.FromDateTime(L(m.Zeit).DateTime));
        string M(int cm) => (cm / 100.0).ToString("0.00", De);
        var bezug = k.Bezug == "SKN" ? "m über Seekartennull (SKN)" : "m über Pegelnull";

        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(12, Unit.Millimetre);
            page.DefaultTextStyle(t => t.FontSize(8.5f).FontColor("#1d2733"));
            page.Header().PaddingBottom(6).BorderBottom(1.5f).BorderColor(Accent).Row(row =>
            {
                if (RechnungPdf.Stander.Value is { } bild)
                {
                    row.ConstantItem(30).PaddingRight(8).Image(bild).FitArea();
                }

                row.RelativeItem().Column(c =>
                {
                    c.Item().Text($"Tidenkalender {k.Name} – {monat.ToString("MMMM yyyy", De)}").FontSize(14).Bold().FontColor(Navy);
                    c.Item().Text($"Revier {k.Revier} · Zeiten in gesetzlicher Zeit (MEZ/MESZ) · Höhen in {bezug}"
                        + (k.MthwCm is { } mhw && k.MtnwCm is { } mnw ? $" · mittleres HW {M(mhw)} m, NW {M(mnw)} m" : "")).FontColor(Grau);
                });
            });

            page.Content().PaddingTop(6).Table(t =>
            {
                t.ColumnsDefinition(c =>
                {
                    c.ConstantColumn(58);
                    c.RelativeColumn();
                    c.RelativeColumn();
                    c.RelativeColumn();
                    c.RelativeColumn();
                    c.ConstantColumn(100);
                });
                t.Header(h =>
                {
                    foreach (var s in Kopf)
                    {
                        h.Cell().PaddingVertical(3).BorderBottom(1).BorderColor(Grau).Text(s).Bold().FontColor(Navy);
                    }
                });

                foreach (var tag in tage)
                {
                    var hintergrund = tag.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? Hell : "#FFFFFF";
                    t.Cell().Background(hintergrund).PaddingVertical(2.5f).Text(tag.ToString("ddd dd.MM.", De)).SemiBold();
                    var ev = jeTag[tag].OrderBy(e => e.Zeit).ToList();
                    for (var i = 0; i < 4; i++)
                    {
                        var zelle = t.Cell().Background(hintergrund).PaddingVertical(2.5f);
                        if (i >= ev.Count)
                        {
                            zelle.Text("");
                            continue;
                        }

                        var e = ev[i];
                        zelle.Text(x =>
                        {
                            x.Span(e.Art + " ").FontColor(e.Art == "HW" ? Navy : Grau).Bold();
                            x.Span(L(e.Zeit).ToString("HH:mm", De) + " ");
                            x.Span((e.Mond ? "≈" : "") + M(e.Cm)).FontColor(Grau);
                            if (!e.Amtlich && !e.Mond)
                            {
                                x.Span("*").FontColor(Accent);
                            }
                        });
                    }

                    var mond = mondJeTag[tag].FirstOrDefault();
                    t.Cell().Background(hintergrund).PaddingVertical(2.5f)
                        .Text(mond is null ? "" : $"{MondText[mond.Phase]} {L(mond.Zeit).ToString("HH:mm", De)}").FontSize(7.5f).FontColor(Grau);
                }
            });

            page.Footer().Column(c =>
            {
                c.Item().Text(x =>
                {
                    x.DefaultTextStyle(s => s.FontSize(7).FontColor(Grau));
                    x.Span((k.AmtlichBis is null ? "" : $"Ohne {(k.MondTage is null ? "*" : "≈")} : astronomische Vorausberechnung des BSH. ")
                        + (k.MondTage is null
                            ? $"* : eigene Berechnung (harmonische Analyse, am {k.AbgleichAn ?? "BSH"} abgeglichen) – "
                              + "nicht amtlich, Abweichungen von 10–20 Minuten und Dezimetern möglich, Wind verschiebt Zeiten und Höhen zusätzlich. "
                            : "≈ : grobe Näherung aus dem Mondlauf (Meridiandurchgang des Mondes plus Hafenzeit, Spring-/Nipptide, Mondentfernung "
                              + "und -deklination, am BSH abgeglichen) – meist auf 15 Minuten und 15 cm, vereinzelt bis eine Stunde und einen halben Meter "
                              + "daneben; Wind nicht berücksichtigt. ")
                        + "Nicht zur Navigation; maßgeblich sind die Gezeitentafeln und Wasserstandsvorhersagen des BSH. "
                        + "Daten: © Bundesamt für Seeschifffahrt und Hydrographie (BSH), CC BY 4.0, verändert; PEGELONLINE (WSV), DL-DE/Zero-2.0.");
                });
                c.Item().AlignRight().Text(x =>
                {
                    x.DefaultTextStyle(s => s.FontSize(7).FontColor(Grau));
                    x.Span($"{verein.Name} · erstellt {DateTime.Now.ToString("dd.MM.yyyy", De)}");
                });
            });
        })).GeneratePdf();
    }
}
