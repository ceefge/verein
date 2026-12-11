using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Verein.Api.Dokumente;

public enum KalenderAnsicht
{
    Tag = 0,
    Woche = 1,
    Monat = 2,
    Jahr = 3,
}

/// <summary>
/// Kalender als PDF: Tag (Terminliste, A4 hoch), Woche (7 Spalten), Monat (Raster) und Jahr (Jahresplaner 12 × 31), jeweils
/// A4 quer. Zeiten in Vereinszeit; Farben je Kategorie wie im Kalender der Oberfläche.
/// </summary>
public static class KalenderPdf
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private const string Navy = "#012A3F";
    private const string Accent = "#A42327";
    private const string Text = "#1d2733";
    private const string Wochenende = "#F1F3F5";

    // Wie KATEGORIE_FARBEN im Frontend.
    private static readonly Dictionary<string, string> Farben = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Regatta"] = "#a42327", ["Jugend"] = "#1f8a4c", ["Geselliges"] = "#b7791f", ["Arbeitsdienst"] = "#6b4f2a", ["Hafen"] = "#2b6cb0",
        ["Verein"] = "#012a3f",
    };

    /// <summary>Ein Termin mit Beginn und Ende in Vereinszeit (Wanduhr).</summary>
    public sealed record Eintrag(DateTime Beginn, DateTime Ende, bool Ganztags, string Titel, string Ort, string Kategorie, string Beschreibung,
        bool Abgesagt);

    /// <summary>Kategorie für Bootsreservierungen (keine Terminkategorie; erscheint nur, wenn Reservierungen im PDF stehen).</summary>
    public const string Reservierung = "Reservierung";

    private const string ReservierungFarbe = "#0e7c86";

    private static string Farbe(string kategorie) =>
        kategorie == Reservierung ? ReservierungFarbe : Farben.GetValueOrDefault(kategorie, "#66707a");

    /// <summary>Zeitraum der Ansicht (Ende exklusiv), z. B. die Woche Mo–So um das Datum.</summary>
    public static (DateOnly Von, DateOnly Bis) Zeitraum(KalenderAnsicht ansicht, DateOnly datum) => ansicht switch
    {
        KalenderAnsicht.Tag => (datum, datum.AddDays(1)),
        KalenderAnsicht.Woche => (Montag(datum), Montag(datum).AddDays(7)),
        KalenderAnsicht.Monat => (new DateOnly(datum.Year, datum.Month, 1), new DateOnly(datum.Year, datum.Month, 1).AddMonths(1)),
        _ => (new DateOnly(datum.Year, 1, 1), new DateOnly(datum.Year + 1, 1, 1)),
    };

    private static DateOnly Montag(DateOnly d) => d.AddDays(-(((int)d.DayOfWeek + 6) % 7));

    /// <summary>Termine an einem Tag: alles, was den Tag berührt (mehrtägige an jedem Tag).</summary>
    private static List<Eintrag> AmTag(IReadOnlyList<Eintrag> termine, DateOnly tag)
    {
        var anfang = tag.ToDateTime(TimeOnly.MinValue);
        var ende = anfang.AddDays(1);
        return termine.Where(t => t.Beginn < ende && (t.Ende > anfang || t.Beginn >= anfang))
            .OrderBy(t => !t.Ganztags && t.Beginn >= anfang ? 1 : 0).ThenBy(t => t.Beginn).ToList();
    }

    /// <summary>Uhrzeit für einen Tag: „ganztags“, „18:00–20:00“, bei mehrtägigen „ab 18:00“ / „bis 12:00“ / „durchgehend“.</summary>
    private static string Zeit(Eintrag t, DateOnly tag)
    {
        if (t.Ganztags)
        {
            return "ganztags";
        }

        var startTag = DateOnly.FromDateTime(t.Beginn);
        var endTag = DateOnly.FromDateTime(t.Ende);
        return (startTag == tag, endTag == tag) switch
        {
            (true, true) => $"{t.Beginn:HH:mm}–{t.Ende:HH:mm}",
            (true, false) => $"ab {t.Beginn:HH:mm}",
            (false, true) => $"bis {t.Ende:HH:mm}",
            _ => "durchgehend",
        };
    }

    private static string KurzZeit(Eintrag t, DateOnly tag) =>
        t.Ganztags || DateOnly.FromDateTime(t.Beginn) != tag ? "" : t.Beginn.ToString("HH:mm", De) + " ";

    public static byte[] Erzeugen(KalenderAnsicht ansicht, DateOnly datum, IReadOnlyList<Eintrag> termine, string? hinweis, DateOnly stand,
        VereinsDaten verein)
    {
        var (von, bis) = Zeitraum(ansicht, datum);
        var titel = ansicht switch
        {
            KalenderAnsicht.Tag => datum.ToString("dddd, d. MMMM yyyy", De),
            KalenderAnsicht.Woche => $"Woche {ISOWeek.GetWeekOfYear(von.ToDateTime(TimeOnly.MinValue))}: {von:dd.MM.} – {bis.AddDays(-1):dd.MM.yyyy}",
            KalenderAnsicht.Monat => von.ToString("MMMM yyyy", De),
            _ => $"Jahresübersicht {von.Year}",
        };
        var res = termine.Count(t => t.Kategorie == Reservierung);
        var anzahl = termine.Count - res;
        var untertitel = $"{verein.Name} · {anzahl} {(anzahl == 1 ? "Termin" : "Termine")}"
            + (res > 0 ? $" · {res} {(res == 1 ? "Reservierung" : "Reservierungen")}" : "")
            + $"{(hinweis is null ? "" : $" · {hinweis}")} · Stand {stand:dd.MM.yyyy}";

        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(ansicht == KalenderAnsicht.Tag ? PageSizes.A4 : PageSizes.A4.Landscape());
            page.Margin(ansicht == KalenderAnsicht.Jahr ? 9 : 12, Unit.Millimetre);
            page.DefaultTextStyle(t => t.FontSize(9).FontColor(Text));
            page.Header().PaddingBottom(5).BorderBottom(1.5f).BorderColor(Accent).Row(row =>
            {
                if (RechnungPdf.Stander.Value is { } bild)
                {
                    row.ConstantItem(30).PaddingRight(8).Image(bild).FitArea();
                }

                row.RelativeItem().Column(c =>
                {
                    c.Item().Text(titel).FontSize(14).Bold().FontColor(Navy);
                    c.Item().Text(untertitel).FontSize(8.5f).FontColor(Colors.Grey.Darken1);
                });
            });
            page.Content().PaddingTop(6).Element(e =>
            {
                switch (ansicht)
                {
                    case KalenderAnsicht.Tag:
                        Tag(e, datum, termine);
                        break;
                    case KalenderAnsicht.Woche:
                        Woche(e, von, termine);
                        break;
                    case KalenderAnsicht.Monat:
                        Monat(e, von, termine);
                        break;
                    default:
                        Jahr(e, von.Year, termine);
                        break;
                }
            });
            page.Footer().Row(r =>
            {
                r.RelativeItem().Text(t =>
                {
                    t.DefaultTextStyle(s => s.FontSize(7.5f).FontColor(Colors.Grey.Darken1));
                    foreach (var (name, farbe) in Farben)
                    {
                        t.Span("■ ").FontColor(farbe);
                        t.Span($"{name}   ");
                    }

                    if (termine.Any(x => x.Kategorie == Reservierung))
                    {
                        t.Span("■ ").FontColor(ReservierungFarbe);
                        t.Span("Bootsreservierung");
                    }
                });
                r.AutoItem().AlignRight().Text(t =>
                {
                    t.DefaultTextStyle(s => s.FontSize(7.5f).FontColor(Colors.Grey.Darken1));
                    t.Span("Seite ");
                    t.CurrentPageNumber();
                    t.Span(" von ");
                    t.TotalPages();
                });
            });
        })).GeneratePdf();
    }

    /// <summary>Termin mit farbigem Balken links; abgesagte durchgestrichen.</summary>
    private static void Kachel(IContainer c, Eintrag t, string zeit, bool details) =>
        c.BorderLeft(2.5f).BorderColor(Farbe(t.Kategorie)).PaddingLeft(4).PaddingVertical(1.5f).Column(k =>
        {
            k.Item().Text(z =>
            {
                if (zeit.Length > 0)
                {
                    z.Span(zeit + "  ").FontColor(Colors.Grey.Darken2).FontSize(details ? 9 : 7.5f);
                }

                var titel = z.Span(t.Titel).SemiBold().FontSize(details ? 10 : 8);
                if (t.Abgesagt)
                {
                    titel.Strikethrough();
                    z.Span(" abgesagt").FontColor(Accent).FontSize(details ? 9 : 7);
                }
            });
            if (t.Ort.Length > 0)
            {
                k.Item().Text(t.Ort).FontSize(details ? 9 : 7).FontColor(Colors.Grey.Darken1);
            }

            if (details && t.Beschreibung.Length > 0)
            {
                k.Item().PaddingTop(1).Text(t.Beschreibung.Length > 400 ? t.Beschreibung[..400] + " …" : t.Beschreibung).FontSize(8.5f)
                    .FontColor(Colors.Grey.Darken2);
            }
        });

    private static void Tag(IContainer c, DateOnly tag, IReadOnlyList<Eintrag> termine) => c.Column(col =>
    {
        var liste = AmTag(termine, tag);
        if (liste.Count == 0)
        {
            col.Item().PaddingTop(10).Text("Keine Termine.").FontColor(Colors.Grey.Darken1);
        }

        foreach (var t in liste)
        {
            col.Item().PaddingBottom(6).Row(r =>
            {
                r.ConstantItem(70).PaddingTop(1.5f).Text(Zeit(t, tag)).SemiBold().FontColor(Navy);
                r.RelativeItem().Element(e => Kachel(e, t, "", details: true));
            });
        }
    });

    private static void Woche(IContainer c, DateOnly montag, IReadOnlyList<Eintrag> termine) => c.Table(t =>
    {
        t.ColumnsDefinition(d =>
        {
            for (var i = 0; i < 7; i++)
            {
                d.RelativeColumn();
            }
        });
        for (var i = 0; i < 7; i++)
        {
            var tag = montag.AddDays(i);
            t.Cell().Background(i >= 5 ? Wochenende : Colors.White).BorderBottom(1).BorderColor(Navy).Padding(3)
                .Text(tag.ToString("ddd dd.MM.", De)).SemiBold().FontColor(Navy);
        }

        for (var i = 0; i < 7; i++)
        {
            var tag = montag.AddDays(i);
            t.Cell().Background(i >= 5 ? Wochenende : Colors.White).BorderRight(i < 6 ? 0.5f : 0).BorderColor(Colors.Grey.Lighten2)
                .MinHeight(430).Padding(3).Column(col =>
                {
                    foreach (var e in AmTag(termine, tag))
                    {
                        col.Item().PaddingBottom(4).Element(x => Kachel(x, e, Zeit(e, tag), details: false));
                    }
                });
        }
    });

    private static void Monat(IContainer c, DateOnly erster, IReadOnlyList<Eintrag> termine)
    {
        const int maxJeTag = 5;
        var start = Montag(erster);
        var ende = erster.AddMonths(1);
        var wochen = (int)Math.Ceiling((ende.DayNumber - start.DayNumber) / 7.0);
        var hoehe = wochen == 6 ? 70f : wochen == 5 ? 84f : 105f;
        c.Table(t =>
        {
            t.ColumnsDefinition(d =>
            {
                for (var i = 0; i < 7; i++)
                {
                    d.RelativeColumn();
                }
            });
            foreach (var name in new[] { "Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag", "Sonntag" })
            {
                t.Cell().BorderBottom(1).BorderColor(Navy).Padding(3).Text(name).SemiBold().FontColor(Navy);
            }

            for (var i = 0; i < wochen * 7; i++)
            {
                var tag = start.AddDays(i);
                var imMonat = tag.Month == erster.Month;
                var liste = imMonat ? AmTag(termine, tag) : [];
                t.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(i % 7 >= 5 ? Wochenende : Colors.White).Height(hoehe)
                    .Padding(2.5f).Column(col =>
                    {
                        col.Item().AlignRight().Text(tag.Day.ToString(De)).FontSize(8).SemiBold()
                            .FontColor(imMonat ? Navy : Colors.Grey.Lighten1);
                        foreach (var e in liste.Take(liste.Count > maxJeTag ? maxJeTag - 1 : maxJeTag))
                        {
                            col.Item().PaddingBottom(1).BorderLeft(2).BorderColor(Farbe(e.Kategorie)).PaddingLeft(2).Text(z =>
                            {
                                z.ClampLines(1);
                                z.Span(KurzZeit(e, tag)).FontSize(6.5f).FontColor(Colors.Grey.Darken2);
                                var s = z.Span(e.Titel).FontSize(7);
                                if (e.Abgesagt)
                                {
                                    s.Strikethrough().FontColor(Colors.Grey.Darken1);
                                }
                            });
                        }

                        if (liste.Count > maxJeTag)
                        {
                            col.Item().Text($"+ {liste.Count - maxJeTag + 1} weitere").FontSize(6.5f).FontColor(Colors.Grey.Darken1);
                        }
                    });
            }
        });
    }

    private static void Jahr(IContainer c, int jahr, IReadOnlyList<Eintrag> termine) => c.Table(t =>
    {
        t.ColumnsDefinition(d =>
        {
            d.ConstantColumn(16);
            for (var m = 0; m < 12; m++)
            {
                d.RelativeColumn();
            }
        });
        t.Cell();
        for (var m = 1; m <= 12; m++)
        {
            t.Cell().BorderBottom(1).BorderColor(Navy).PaddingBottom(2).AlignCenter()
                .Text(new DateOnly(jahr, m, 1).ToString("MMMM", De)).FontSize(8).SemiBold().FontColor(Navy);
        }

        for (var tagNr = 1; tagNr <= 31; tagNr++)
        {
            t.Cell().Height(14.2f).AlignMiddle().AlignRight().PaddingRight(3).Text(tagNr.ToString(De)).FontSize(6.5f).FontColor(Colors.Grey.Darken1);
            for (var m = 1; m <= 12; m++)
            {
                var zelle = t.Cell().Height(14.2f).Border(0.3f).BorderColor(Colors.Grey.Lighten2);
                if (tagNr > DateTime.DaysInMonth(jahr, m))
                {
                    zelle.Background(Colors.Grey.Lighten3);
                    continue;
                }

                var tag = new DateOnly(jahr, m, tagNr);
                var we = tag.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
                var liste = AmTag(termine, tag).Where(e => !e.Abgesagt).ToList();
                zelle.Background(we ? "#E4E8EC" : Colors.White).Row(r =>
                {
                    r.ConstantItem(9).AlignMiddle().PaddingLeft(1).Text(tag.ToString("ddd", De)[..2]).FontSize(5).FontColor(we ? Navy : Colors.Grey.Medium);
                    if (liste.Count == 0)
                    {
                        r.RelativeItem();
                        return;
                    }

                    var erster = liste[0];
                    r.RelativeItem().AlignMiddle().BorderLeft(2).BorderColor(Farbe(erster.Kategorie)).PaddingLeft(1.5f).Text(z =>
                    {
                        z.ClampLines(1);
                        z.Span(erster.Titel).FontSize(5.5f);
                        if (liste.Count > 1)
                        {
                            z.Span($" +{liste.Count - 1}").FontSize(5.5f).SemiBold().FontColor(Accent);
                        }
                    });
                });
            }
        }
    });
}
