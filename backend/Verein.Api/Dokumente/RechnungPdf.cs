using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using Verein.Core.Finanzen;
using static Verein.Api.Dokumente.Pdf;

namespace Verein.Api.Dokumente;

/// <summary>Rechnung als PDF (A4, Anschrift im Fensterbereich nach DIN 5008), im Entwurf mit Wasserzeichen.</summary>
public static class RechnungPdf
{
    public static byte[] Erzeugen(RechnungInhalt r, int jahr, VereinsDaten verein)
    {
        var doc = Dokument(10, Schwarz);
        Seite(doc, r, jahr, verein);
        return Rendern(doc);
    }

    /// <summary>Mehrere Rechnungen in einem PDF (Druck für den Postversand).</summary>
    public static byte[] Sammeldruck(IEnumerable<(RechnungInhalt Inhalt, int Jahr)> rechnungen, VereinsDaten verein)
    {
        var doc = Dokument(10, Schwarz);
        foreach (var (inhalt, jahr) in rechnungen)
        {
            Seite(doc, inhalt, jahr, verein);
        }

        if (doc.Sections.Count == 0)
        {
            doc.AddSection();
        }

        return Rendern(doc);
    }

    internal static string Euro(decimal b) => b.ToString("#,##0.00 €", De);

    internal static string Tag(DateOnly d) => d.ToString("dd.MM.yyyy", De);

    private static void Seite(Document doc, RechnungInhalt r, int jahr, VereinsDaten verein)
    {
        ArgumentNullException.ThrowIfNull(r);
        var entwurf = r.Nummer is null;
        Brief(doc, verein, entwurf, r.Name, r.Strasse, r.PlzOrt,
            [("Rechnungsnummer", r.Nummer ?? "– Entwurf –"), ("Rechnungsdatum", Tag(r.Datum)), ("Mitgliedsnummer", r.Mitgliedsnummer.ToString(De)),
                ("Zahlbar bis", Tag(r.Faellig))],
            s =>
            {
                Absatz(s, entwurf ? r.Titel(jahr) : $"{r.Titel(jahr)} – Nr. {r.Nummer}", 16, Navy, fett: true, abstandOben: 10);
                Absatz(s, $"Hallo {r.Name},", abstandOben: 8);
                Absatz(s, r.Art == RechnungArt.Liegeplatz
                    ? $"für deinen Liegeplatz bzw. Winterlagerplatz {jahr} berechnen wir nach der Gebührenordnung (Bootslänge):"
                    : $"für das Jahr {jahr} stellen wir dir die folgenden Beträge in Rechnung:", abstandOben: 4);

                Abstand(s, 12);
                var t = Tabelle(s, Breite(s), 24, -1, 70, 70, 70);
                KopfZeile(t, ["Pos.", "Bezeichnung", "Betrag", "bezahlt", "offen"], rechtsbuendig: new HashSet<int> { 2, 3, 4 }, rechts: 0);
                var nr = 1;
                foreach (var p in r.Positionen)
                {
                    var z = Zeile(t, 4, 0);
                    Absatz(z.Cells[0], (nr++).ToString(De));
                    Absatz(z.Cells[1], p.Zweck).Format.RightIndent = 4;
                    Absatz(z.Cells[2], Euro(p.Betrag), ausrichtung: ParagraphAlignment.Right);
                    Absatz(z.Cells[3], p.Bezahlt > 0 ? Euro(p.Bezahlt) : "", ausrichtung: ParagraphAlignment.Right);
                    Absatz(z.Cells[4], Euro(p.Betrag - p.Bezahlt), ausrichtung: ParagraphAlignment.Right);
                }

                var summen = new List<(string, decimal, bool)> { ("Summe", r.Summe, false) };
                if (r.Bezahlt > 0)
                {
                    summen.Add(("abzüglich bereits bezahlt", -r.Bezahlt, false));
                }

                summen.Add(("Zu zahlen", r.Offen, true));
                Summen(s, summen);

                Absatz(s, Zahlungshinweis(r), abstandOben: 14);
                if (r.Lastschrift is { } l && r.Offen > 0)
                {
                    Lastschrift(s, l);
                }
                else
                {
                    Bank(s, verein);
                }

                if (!string.IsNullOrWhiteSpace(verein.Hinweis))
                {
                    Absatz(s, verein.Hinweis, 8.5, GrauDunkel, abstandOben: 10);
                }
            });
    }

    /// <summary>
    /// Was zu tun ist: bei Lastschrift die SEPA-Vorabankündigung (Betrag, Einzugstag = Fälligkeit, maskierte IBAN, Mandatsreferenz,
    /// Gläubiger-ID), sonst die Bitte um Überweisung. Auch für den Mailtext.
    /// </summary>
    public static string Zahlungshinweis(RechnungInhalt r)
    {
        ArgumentNullException.ThrowIfNull(r);
        if (r.Offen <= 0)
        {
            return "Der Betrag ist bereits vollständig bezahlt – vielen Dank!";
        }

        if (r.Lastschrift is { } l)
        {
            return $"Der Betrag von {Euro(r.Offen)} wird am {Tag(r.Faellig)} per SEPA-Lastschrift von deinem Konto IBAN {l.IbanMaskiert} eingezogen. "
                + $"Mandatsreferenz {l.Mandatsreferenz}, Gläubiger-ID {l.GlaeubigerId}. Bitte sorge für ausreichende Deckung; fällt der Tag auf ein "
                + "Wochenende oder einen Feiertag, wird am folgenden Bankarbeitstag eingezogen.";
        }

        return $"Bitte überweise {Euro(r.Offen)} bis zum {Tag(r.Faellig)} auf das unten genannte Vereinskonto. "
            + $"Verwendungszweck: {r.Nummer ?? "(Rechnungsnummer)"} / Mitglied {r.Mitgliedsnummer}.";
    }

    private static void Lastschrift(Section s, LastschriftAngaben l)
    {
        var box = Box(s, HellGrau, 8, 8);
        Absatz(box, "SEPA-Lastschrift", farbe: Navy, halbfett: true);
        Absatz(box, $"Gläubiger-ID {l.GlaeubigerId} · Mandatsreferenz {l.Mandatsreferenz} (unterschrieben am {Tag(l.Unterschrieben)})");
        Absatz(box, $"Konto {l.Kontoinhaber} · IBAN {l.IbanMaskiert}");
    }

    /// <summary>Summenblock rechts (230 pt breit); die letzte Zeile fett mit Linie darüber.</summary>
    internal static void Summen(Section s, IReadOnlyList<(string Name, decimal Wert, bool Fett)> zeilen)
    {
        Abstand(s, 6);
        var t = Tabelle(s, 230, -1, 90);
        t.Rows.LeftIndent = Unit.FromPoint(Breite(s) - 230);
        foreach (var (name, wert, fett) in zeilen)
        {
            var z = t.AddRow();
            if (fett)
            {
                z.TopPadding = 3;
                z.Borders.Top.Width = 1;
                z.Borders.Top.Color = Navy;
            }

            z.BottomPadding = fett ? 0 : 3;
            Absatz(z.Cells[0], name, fett: fett);
            Absatz(z.Cells[1], Euro(wert), fett: fett, ausrichtung: ParagraphAlignment.Right);
        }
    }

    internal static void Bank(Section s, VereinsDaten verein)
    {
        var box = Box(s, HellGrau, 8, 8);
        Absatz(box, "Bankverbindung", farbe: Navy, halbfett: true);
        Absatz(box, $"IBAN {verein.Iban} · BIC {verein.Bic} · {verein.Bank}");
    }

    /// <summary>
    /// Briefbogen des Vereins (Kopf mit Stander, Anschriftfeld im Fenster, Datenblock rechts, Fuß mit Bank/Register);
    /// <paramref name="rumpf"/> füllt den Text, Gruß folgt. Im Entwurf mit Wasserzeichen. Seitenzahlen je Brief.
    /// </summary>
    internal static void Brief(Document doc, VereinsDaten verein, bool entwurf, string name, string strasse, string plzOrt,
        IReadOnlyList<(string Name, string Wert)> daten, Action<Section> rumpf)
    {
        ArgumentNullException.ThrowIfNull(verein);
        var s = doc.AddSection();
        var ps = s.PageSetup;
        ps.PageFormat = PageFormat.A4;
        ps.PageWidth = Unit.FromMillimeter(210);
        ps.PageHeight = Unit.FromMillimeter(297);
        ps.LeftMargin = Unit.FromMillimeter(20);
        ps.RightMargin = Unit.FromMillimeter(20);
        ps.HeaderDistance = Unit.FromMillimeter(12);
        ps.FooterDistance = Unit.FromMillimeter(12);
        ps.TopMargin = Unit.FromPoint(Unit.FromMillimeter(12 + 14).Point + 47);
        ps.BottomMargin = Unit.FromPoint(Unit.FromMillimeter(12).Point + 40);
        ps.StartingNumber = 1;
        var breite = Breite(s);

        if (entwurf)
        {
            Wasserzeichen(s);
        }

        // Kopf: dunkelblauer Balken mit Stander und Vereinsname, rote Linie.
        var kopf = s.Headers.Primary.AddTable();
        Spalten(kopf, breite, breite);
        var balken = kopf.AddRow();
        balken.Height = 44;
        balken.HeightRule = RowHeightRule.Exactly;
        balken.VerticalAlignment = VerticalAlignment.Center;
        var zelle = balken.Cells[0];
        zelle.Shading.Color = Navy;
        kopf.Columns[0].LeftPadding = 12;
        var p = zelle.AddParagraph();
        if (Stander.Value is { } bild)
        {
            BildEinpassen(p, bild, 30 * 72 / 55d, 30);
            p.AddText("   ");
        }

        Lauf(p, verein.Name, 15, Weiss, fett: true);
        p.Format.Font.Size = 15;
        var linie = kopf.AddRow();
        linie.Height = 3;
        linie.HeightRule = RowHeightRule.Exactly;
        linie.Cells[0].Shading.Color = Accent;

        // Anschriftfeld (Fenster) links, Daten rechts.
        var oben = Tabelle(s, breite, -3, -2);
        var zeile = oben.AddRow();
        zeile.Height = Unit.FromMillimeter(40);
        zeile.HeightRule = RowHeightRule.AtLeast;
        var a = zeile.Cells[0];
        Lauf(a.AddParagraph(), $"{verein.Name} · {verein.Strasse} · {verein.PlzOrt}", 7, GrauDunkel, unterstrichen: true);
        var an = a.AddParagraph();
        an.Format.SpaceBefore = 4;
        Lauf(an, $"{name}\n{strasse}\n{plzOrt}", 11);
        var rechts = zeile.Cells[1];
        var spalte = oben.Columns[1].Width.Point;
        foreach (var (n, w) in daten)
        {
            var d = rechts.AddParagraph();
            d.Format.TabStops.AddTabStop(Unit.FromPoint(spalte), TabAlignment.Right);
            Lauf(d, n, farbe: GrauDunkel);
            d.AddTab();
            Lauf(d, w, halbfett: true);
        }

        rumpf(s);

        Absatz(s, "Mit seglerischen Grüßen", abstandOben: 14);
        Absatz(s, $"Kassenwart, {verein.Name}");

        // Fuß: Anschrift, Bank, Register, Seitenzahl.
        var fuss = s.Footers.Primary.AddTable();
        Spalten(fuss, breite, -1, -1, -1, 40);
        var f = fuss.AddRow();
        f.TopPadding = 4;
        f.Borders.Top.Width = 0.5;
        f.Borders.Top.Color = LinieMittel;

        Absatz(f.Cells[0], $"{verein.Name}\n{verein.Strasse}, {verein.PlzOrt}\n{verein.Email}", 7, GrauDunkel);
        Absatz(f.Cells[1], $"{verein.Bank}\nIBAN {verein.Iban}\nBIC {verein.Bic}", 7, GrauDunkel);
        Absatz(f.Cells[2], $"{verein.Register}\n{verein.Vorstand}", 7, GrauDunkel);
        f.Cells[3].VerticalAlignment = VerticalAlignment.Bottom;
        var nr = f.Cells[3].AddParagraph();
        nr.Format.Alignment = ParagraphAlignment.Right;
        nr.Format.Font.Size = 7;
        nr.Format.Font.Color = GrauDunkel;
        nr.AddPageField();
        nr.AddText(" / ");
        nr.AddSectionPagesField();
    }
}
