using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Verein.Core.Finanzen;

namespace Verein.Api.Dokumente;

/// <summary>Zahlungserinnerung bzw. Mahnung auf dem Briefbogen des Vereins (wie die Rechnung), im Vorschlag mit Wasserzeichen.</summary>
public static class MahnungPdf
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private const string Navy = "#012A3F";
    private const string Accent = "#A42327";

    public static byte[] Erzeugen(MahnInhalt m, bool entwurf, VereinsDaten verein) =>
        Document.Create(doc => Seite(doc, m, entwurf, verein)).GeneratePdf();

    public static byte[] Sammeldruck(IEnumerable<MahnInhalt> mahnungen, VereinsDaten verein) =>
        Document.Create(doc =>
        {
            foreach (var m in mahnungen)
            {
                Seite(doc, m, false, verein);
            }
        }).GeneratePdf();

    private static string Euro(decimal b) => RechnungPdf.Euro(b);

    private static string Tag(DateOnly d) => RechnungPdf.Tag(d);

    private static void Seite(IDocumentContainer doc, MahnInhalt m, bool entwurf, VereinsDaten verein)
    {
        RechnungPdf.Brief(doc, verein, entwurf, m.Name, m.Strasse, m.PlzOrt,
            [("Datum", Tag(m.Datum)), ("Mitgliedsnummer", m.Mitgliedsnummer.ToString(De)), ("Zahlbar bis", Tag(m.Frist))],
            col =>
            {
                col.Item().PaddingTop(6).Text(m.Titel).FontSize(16).Bold().FontColor(m.Stufe >= 2 ? Accent : Navy);
                col.Item().PaddingTop(4).Text($"Hallo {m.Name},");
                col.Item().Text(m.Stufe switch
                {
                    1 => "sicher ist es im Alltag untergegangen: Für die folgenden Posten haben wir bisher keinen (vollständigen) Zahlungseingang "
                        + "feststellen können. Bitte prüfe das und überweise den offenen Betrag.",
                    2 => "leider haben wir trotz unserer Zahlungserinnerung bisher keinen vollständigen Zahlungseingang für die folgenden Posten "
                        + "feststellen können. Bitte überweise den offenen Betrag bis zur unten genannten Frist.",
                    _ => "trotz Erinnerung und Mahnung sind die folgenden Posten weiterhin offen. Dies ist unsere letzte Mahnung. Bitte überweise "
                        + "den offenen Betrag umgehend, spätestens bis zur unten genannten Frist. Danach muss sich der Vorstand mit dem Vorgang befassen.",
                });

                col.Item().PaddingTop(8).Table(t =>
                {
                    t.ColumnsDefinition(c =>
                    {
                        c.ConstantColumn(78);
                        c.RelativeColumn();
                        c.ConstantColumn(62);
                        c.ConstantColumn(62);
                        c.ConstantColumn(62);
                        c.ConstantColumn(62);
                    });
                    static IContainer Kopf(IContainer c) => c.BorderBottom(1).BorderColor(Navy).PaddingVertical(4);
                    static IContainer Zelle(IContainer c) => c.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(4);
                    t.Header(h =>
                    {
                        h.Cell().Element(Kopf).Text("Rechnung").SemiBold();
                        h.Cell().Element(Kopf).Text("Bezeichnung").SemiBold();
                        h.Cell().Element(Kopf).AlignRight().Text("fällig seit").SemiBold();
                        h.Cell().Element(Kopf).AlignRight().Text("Betrag").SemiBold();
                        h.Cell().Element(Kopf).AlignRight().Text("bezahlt").SemiBold();
                        h.Cell().Element(Kopf).AlignRight().Text("offen").SemiBold();
                    });
                    foreach (var p in m.Positionen)
                    {
                        t.Cell().Element(Zelle).Text(p.Rechnung is null ? "" : $"{p.Rechnung}\n{(p.Rechnungsdatum is { } d ? Tag(d) : "")}").FontSize(8.5f);
                        t.Cell().Element(Zelle).Text(p.Zweck);
                        t.Cell().Element(Zelle).AlignRight().Text(Tag(p.Faellig));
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

                    Summe("offene Posten", m.Offen);
                    if (m.Gebuehr > 0)
                    {
                        Summe("Mahngebühr", m.Gebuehr);
                    }

                    s.Item().PaddingVertical(2).LineHorizontal(1).LineColor(Navy);
                    Summe("Zu zahlen", m.Summe, fett: true);
                });

                col.Item().PaddingTop(10).Text($"Bitte überweise {Euro(m.Summe)} bis zum {Tag(m.Frist)} auf das unten genannte Vereinskonto. "
                    + $"Verwendungszweck: {string.Join(", ", m.Positionen.Select(p => p.Rechnung).OfType<string>().Distinct().Append($"Mitglied {m.Mitgliedsnummer}"))}.");
                col.Item().Text("Hast du inzwischen bezahlt, betrachte dieses Schreiben bitte als gegenstandslos. Bei Fragen oder wenn es gerade "
                    + "schwierig ist, melde dich gern – wir finden eine Lösung.").FontColor(Colors.Grey.Darken1);
                col.Item().PaddingTop(6).Background(Colors.Grey.Lighten4).Padding(8).Column(b =>
                {
                    b.Item().Text("Bankverbindung").SemiBold().FontColor(Navy);
                    b.Item().Text($"IBAN {verein.Iban} · BIC {verein.Bic} · {verein.Bank}");
                });
            });
    }
}
