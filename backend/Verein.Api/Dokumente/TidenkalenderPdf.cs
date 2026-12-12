using MigraDoc.DocumentObjectModel;
using Verein.Api.Tiden;
using static Verein.Api.Dokumente.Pdf;

namespace Verein.Api.Dokumente;

/// <summary>
/// Tidenkalender eines Hafens (A4 hoch, eine Seite je Monat): je Tag Hoch- und Niedrigwasser mit Uhrzeit und Höhe. Monate
/// ab <see cref="TidenModul.KalenderDto.LangfristAb"/> tragen den Hinweis auf die langfristige Vorausberechnung.
/// </summary>
public static class TidenkalenderPdf
{
    private static readonly Color Hell = Hex("#EEF3F7");
    private static readonly string[] Spalten = ["Tag", "", "", "", "", "Mond"];

    // Halbmond-Zeichen fehlen in Lato; die Viertel stehen deshalb ohne Symbol.
    private static readonly Dictionary<string, string> MondText = new()
    {
        ["Neumond"] = "● Neumond", ["ErstesViertel"] = "erstes Viertel", ["Vollmond"] = "○ Vollmond", ["LetztesViertel"] = "letztes Viertel",
    };

    /// <summary>Ein Monat des Kalenders: Daten, Monatserster und der lieferbare Ausschnitt.</summary>
    public sealed record Monat(TidenModul.KalenderDto Kalender, DateOnly Erster, DateOnly Von, DateOnly Bis);

    public static byte[] Erzeugen(TidenModul.KalenderDto k, DateOnly monat, DateOnly von, DateOnly bis, TimeZoneInfo zone, VereinsDaten verein) =>
        Erzeugen([new Monat(k, monat, von, bis)], zone, verein);

    public static byte[] Erzeugen(IReadOnlyList<Monat> monate, TimeZoneInfo zone, VereinsDaten verein)
    {
        ArgumentNullException.ThrowIfNull(monate);
        ArgumentNullException.ThrowIfNull(verein);
        var doc = Dokument(8.5);
        foreach (var m in monate)
        {
            Seite(doc, m.Kalender, m.Erster, m.Von, m.Bis, zone, verein);
        }

        if (doc.Sections.Count == 0)
        {
            doc.AddSection();
        }

        return Rendern(doc);
    }

    private static void Seite(Document doc, TidenModul.KalenderDto k, DateOnly monat, DateOnly von, DateOnly bis, TimeZoneInfo zone,
        VereinsDaten verein)
    {
        DateTimeOffset L(DateTimeOffset z) => TimeZoneInfo.ConvertTime(z, zone);
        var tage = Enumerable.Range(0, bis.DayNumber - von.DayNumber + 1).Select(von.AddDays).ToList();
        var jeTag = k.Ereignisse.ToLookup(e => DateOnly.FromDateTime(L(e.Zeit).DateTime));
        var mondJeTag = k.Mond.ToLookup(m => DateOnly.FromDateTime(L(m.Zeit).DateTime));
        string M(int cm) => (cm / 100.0).ToString("0.00", De);
        var bezug = k.Bezug == "SKN" ? "m über Seekartennull (SKN)" : "m über Pegelnull";
        var langfrist = k.LangfristAb is { } ab && bis >= ab ? (von >= ab ? von : ab) : (DateOnly?)null;

        var s = Abschnitt(doc, quer: false, 12, kopfHoehe: 42, fussHoehe: 56);
        Kopf(s, $"Tidenkalender {k.Name} – {monat.ToString("MMMM yyyy", De)}",
            $"Revier {k.Revier} · Zeiten in gesetzlicher Zeit (MEZ/MESZ) · Höhen in {bezug}"
            + (k.MthwCm is { } mhw && k.MtnwCm is { } mnw ? $" · mittleres HW {M(mhw)} m, NW {M(mnw)} m" : ""), standerBreite: 30, unterGroesse: 8.5);

        if (langfrist is { } lf)
        {
            var box = Box(s, Hex("#FDF3E7"), 5, 0);
            var p = box.AddParagraph();
            p.Format.Font.Size = 7.5;
            Lauf(p, lf == von ? "Langfristige Vorausberechnung: " : $"Ab {lf.ToString("dd.MM.", De)} langfristige Vorausberechnung: ", farbe: Accent,
                fett: true);
            Lauf(p, TidenModul.LangfristHinweis);
            Abstand(s, 5);
        }

        var t = Tabelle(s, Breite(s), 58, -1, -1, -1, -1, 100);
        KopfZeile(t, Spalten, Navy, abstand: 3, rechts: 0, linie: Grau);
        foreach (var tag in tage)
        {
            var hintergrund = tag.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? Hell : Weiss;
            var z = t.AddRow();
            z.TopPadding = 2.5;
            z.BottomPadding = 2.5;
            z.Shading.Color = hintergrund;
            Absatz(z.Cells[0], tag.ToString("ddd dd.MM.", De), halbfett: true);
            var ev = jeTag[tag].OrderBy(e => e.Zeit).ToList();
            for (var i = 0; i < 4 && i < ev.Count; i++)
            {
                var e = ev[i];
                var p = z.Cells[i + 1].AddParagraph();
                Lauf(p, e.Art + " ", farbe: e.Art == "HW" ? Navy : Grau, fett: true);
                Lauf(p, L(e.Zeit).ToString("HH:mm", De) + " ");
                Lauf(p, (e.Mond ? "≈" : "") + M(e.Cm), farbe: Grau);
                if (!e.Amtlich && !e.Mond)
                {
                    Lauf(p, "*", farbe: Accent);
                }
            }

            var mond = mondJeTag[tag].FirstOrDefault();
            Absatz(z.Cells[5], mond is null ? "" : $"{MondText[mond.Phase]} {L(mond.Zeit).ToString("HH:mm", De)}", 7.5, Grau);
        }

        var f = s.Footers.Primary.AddParagraph();
        f.Format.Font.Size = 7;
        f.Format.Font.Color = Grau;
        f.AddText((k.AmtlichBis is null ? "" : $"Ohne {(k.MondTage is null ? "*" : "≈")} : astronomische Vorausberechnung des BSH. ")
            + (k.MondTage is null
                ? $"* : eigene Berechnung (harmonische Analyse, am {k.AbgleichAn ?? "BSH"} abgeglichen) – "
                  + "nicht amtlich, in den ersten Tagen meist 10–20 Minuten, zeitweise bis 40 Minuten und einige Dezimeter daneben, Wind verschiebt Zeiten und Höhen zusätzlich. "
                : "≈ : grobe Näherung aus dem Mondlauf (Meridiandurchgang des Mondes plus Hafenzeit, Spring-/Nipptide, Mondentfernung "
                  + "und -deklination, am BSH abgeglichen) – meist auf 15 Minuten und 15 cm, vereinzelt bis eine Stunde und einen halben Meter "
                  + "daneben; Wind nicht berücksichtigt. ")
            + "Nicht zur Navigation; maßgeblich sind die Gezeitentafeln und Wasserstandsvorhersagen des BSH. "
            + "Daten: © Bundesamt für Seeschifffahrt und Hydrographie (BSH), CC BY 4.0, verändert; PEGELONLINE (WSV), DL-DE/Zero-2.0.");
        var f2 = s.Footers.Primary.AddParagraph();
        f2.Format.Alignment = ParagraphAlignment.Right;
        f2.Format.Font.Size = 7;
        f2.Format.Font.Color = Grau;
        f2.AddText($"{verein.Name} · erstellt {DateTime.Now.ToString("dd.MM.yyyy", De)}");
    }
}
