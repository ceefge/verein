using MigraDoc.DocumentObjectModel;
using PdfSharp.Pdf.IO;
using static Verein.Api.Dokumente.Pdf;

namespace Verein.Api.Dokumente;

/// <summary>Bootsakte als PDF (A4): wählbar Stammdaten, Beschreibung, Historie, Bilder und das aktuelle Foto der Haftpflicht-Police.</summary>
public static class BootAktePdf
{
    public sealed record Feld(string Name, string Wert);

    public sealed record HistorieEintrag(DateTime Zeit, string Art, string Text, string Autor);

    public sealed record BildEintrag(byte[] Daten, string Unterschrift);

    public sealed record Haftpflicht(string Stand, IReadOnlyList<Feld> Angaben, byte[]? Foto, bool PdfAngehaengt);

    public sealed record AnhangEintrag(string Dateiname, long Groesse, bool Oeffentlich);

    /// <summary>„Beschreibung des Boots“ (als Blöcke) und die Liste der Anhänge.</summary>
    public sealed record Beschreibung(IReadOnlyList<HtmlBloecke.Block> Bloecke, bool Oeffentlich, IReadOnlyList<AnhangEintrag> Anhaenge);

    public sealed record Inhalt(string Boot, IReadOnlyList<Feld>? Stammdaten, IReadOnlyList<HistorieEintrag>? Historie,
        IReadOnlyList<BildEintrag>? Bilder, Haftpflicht? Haftpflicht, Beschreibung? Beschreibung = null);

    public static byte[] Erzeugen(Inhalt inhalt, DateTime erstellt, VereinsDaten verein)
    {
        var doc = Dokument(9.5);
        var s = Abschnitt(doc, quer: false, 16, kopfHoehe: 50);
        Kopf(s, $"Bootsakte „{inhalt.Boot}“", $"{verein.Name} · erstellt {erstellt.ToString("dd.MM.yyyy HH:mm", De)}", titelGroesse: 15, unterGroesse: 9.5);
        FussSeiten(s);
        var breite = Breite(s);
        var erster = true;

        void Titel(string text)
        {
            var p = s.AddParagraph();
            p.Format.SpaceBefore = erster ? 0 : 14;
            p.Format.KeepWithNext = true;
            p.Format.Borders.Bottom.Width = 0.8;
            p.Format.Borders.Bottom.Color = Navy;
            p.Format.Borders.DistanceFromBottom = 4;
            p.Format.SpaceAfter = 4;
            Lauf(p, text, 12, Navy, halbfett: true);
            erster = false;
        }

        if (inhalt.Stammdaten is { } felder)
        {
            Titel("Stammdaten");
            Felder(s, felder);
        }

        if (inhalt.Beschreibung is { } be)
        {
            Titel("Beschreibung des Boots" + (be.Oeffentlich && be.Bloecke.Count > 0 ? " (für alle Mitglieder sichtbar)" : ""));
            if (be.Bloecke.Count == 0)
            {
                Absatz(s, "Keine Beschreibung.", farbe: GrauDunkel);
            }

            var ersterBlock = true;
            foreach (var b in be.Bloecke)
            {
                BlockZeichnen(s, b, breite, ersterBlock ? 0 : 4);
                ersterBlock = false;
            }

            Absatz(s, $"Anhänge ({be.Anhaenge.Count})", farbe: Navy, halbfett: true, abstandOben: 8).Format.KeepWithNext = true;
            if (be.Anhaenge.Count == 0)
            {
                Absatz(s, "Keine Anhänge.", farbe: GrauDunkel);
            }

            foreach (var a in be.Anhaenge)
            {
                var p = s.AddParagraph();
                p.Format.SpaceBefore = 1;
                p.Format.SpaceAfter = 1;
                Lauf(p, a.Dateiname);
                Lauf(p, $"  {Groesse(a.Groesse)}{(a.Oeffentlich ? " · öffentlich" : "")}", 8.5, GrauDunkel);
            }
        }

        if (inhalt.Historie is { } historie)
        {
            Titel($"Historie ({historie.Count} Einträge)");
            if (historie.Count == 0)
            {
                Absatz(s, "Keine Einträge.", farbe: GrauDunkel);
            }
            else
            {
                var t = Tabelle(s, breite, 78, 70, -1);
                foreach (var e in historie)
                {
                    var z = Zeile(t, 3, 6);
                    Absatz(z.Cells[0], e.Zeit.ToString("dd.MM.yyyy HH:mm", De), 8.5);
                    Absatz(z.Cells[1], e.Art, 8.5, GrauDunkel);
                    Absatz(z.Cells[2], e.Text);
                    if (e.Autor.Length > 0)
                    {
                        Absatz(z.Cells[2], e.Autor, 8, GrauDunkel);
                    }
                }
            }
        }

        if (inhalt.Bilder is { } bilder)
        {
            Titel($"Bilder ({bilder.Count})");
            if (bilder.Count == 0)
            {
                Absatz(s, "Keine Bilder.", farbe: GrauDunkel);
            }
            else
            {
                var t = Tabelle(s, breite, -1, 10, -1);
                var spalte = t.Columns[0].Width.Point;
                foreach (var paar in bilder.Chunk(2))
                {
                    var r = t.AddRow();
                    r.BottomPadding = 8;
                    r.KeepWith = 0;
                    for (var i = 0; i < paar.Length; i++)
                    {
                        var c = r.Cells[i * 2];
                        var p = c.AddParagraph();
                        p.Format.Alignment = ParagraphAlignment.Center;
                        BildEinpassen(p, paar[i].Daten, spalte, 180);
                        if (paar[i].Unterschrift.Length > 0)
                        {
                            Absatz(c, paar[i].Unterschrift, 8.5, GrauDunkel).Format.SpaceBefore = 2;
                        }
                    }
                }
            }
        }

        if (inhalt.Haftpflicht is { } h)
        {
            Titel($"Haftpflichtversicherung – {h.Stand}");
            Felder(s, h.Angaben);
            if (h.Foto is { } foto)
            {
                var p = s.AddParagraph();
                p.Format.SpaceBefore = 6;
                p.Format.Alignment = ParagraphAlignment.Center;
                BildEinpassen(p, foto, breite, 560);
            }
            else if (h.PdfAngehaengt)
            {
                Absatz(s, "Die Police liegt als PDF vor und ist am Ende dieses Dokuments angehängt.", farbe: GrauDunkel, kursiv: true, abstandOben: 4);
            }
        }

        return Rendern(doc);
    }

    private static string Groesse(long b) => b >= 1024 * 1024
        ? (b / 1024d / 1024d).ToString("0.0", De) + " MB"
        : Math.Max(1, (int)Math.Round(b / 1024d)).ToString(De) + " KB";

    private static void BlockZeichnen(Section s, HtmlBloecke.Block b, double breite, double abstand)
    {
        var p = s.AddParagraph();
        p.Format.SpaceBefore = abstand;
        switch (b.Art)
        {
            case HtmlBloecke.Art.Bild:
                p.Format.Alignment = ParagraphAlignment.Center;
                p.Format.SpaceBefore = abstand + 2;
                p.Format.SpaceAfter = 2;
                BildEinpassen(p, b.Bild!, breite, 380);
                return;
            case HtmlBloecke.Art.Linie:
                p.Format.Font.Size = 2;
                p.Format.SpaceBefore = abstand + 3;
                p.Format.SpaceAfter = 3;
                p.Format.Borders.Bottom.Width = 0.5;
                p.Format.Borders.Bottom.Color = LinieMittel;
                return;
            case HtmlBloecke.Art.Listenpunkt:
                var einzug = 10 * Math.Max(0, b.Ebene - 1) + 16;
                p.Format.LeftIndent = einzug;
                if (b.Marke is { } marke)
                {
                    p.Format.FirstLineIndent = -16;
                    p.Format.TabStops.AddTabStop(Unit.FromPoint(einzug));
                    p.AddText(marke);
                    p.AddTab();
                }

                Laeufe(p, b.Laeufe);
                return;
            case HtmlBloecke.Art.Zitat:
                p.Format.Borders.Left.Width = 2;
                p.Format.Borders.Left.Color = LinieMittel;
                p.Format.Borders.DistanceFromLeft = 6;
                p.Format.LeftIndent = 2;
                p.Format.Font.Italic = true;
                p.Format.Font.Color = GrauDunkler;
                Laeufe(p, b.Laeufe);
                return;
            case HtmlBloecke.Art.Ueberschrift2 or HtmlBloecke.Art.Ueberschrift3 or HtmlBloecke.Art.Ueberschrift4:
                p.Format.SpaceBefore = abstand + 4;
                p.Format.KeepWithNext = true;
                p.Format.Font.Size = b.Art switch { HtmlBloecke.Art.Ueberschrift2 => 13, HtmlBloecke.Art.Ueberschrift3 => 11.5, _ => 10.5 };
                p.Format.Font.Name = Halbfett;
                p.Format.Font.Color = Navy;
                Laeufe(p, b.Laeufe, Halbfett);
                return;
            default:
                Laeufe(p, b.Laeufe);
                return;
        }
    }

    /// <summary>Formatierte Läufe; Durchgestrichenes erscheint grau (MigraDoc kennt kein Durchstreichen).</summary>
    private static void Laeufe(Paragraph p, IReadOnlyList<HtmlBloecke.Lauf> laeufe, string? schrift = null)
    {
        foreach (var l in laeufe)
        {
            FormattedText f;
            if (l.Link is { Length: > 0 } link)
            {
                var h = p.AddHyperlink(link, HyperlinkType.Url);
                f = h.AddFormattedText();
                f.Font.Color = Accent;
                f.Font.Underline = Underline.Single;
            }
            else
            {
                f = p.AddFormattedText();
            }

            if (schrift is not null)
            {
                f.Font.Name = schrift;
            }

            var teile = Sauber(l.Text).Split('\n');
            for (var i = 0; i < teile.Length; i++)
            {
                if (i > 0)
                {
                    f.AddLineBreak();
                }

                if (teile[i].Length > 0)
                {
                    f.AddText(teile[i]);
                }
            }

            if (l.Fett)
            {
                f.Font.Bold = true;
            }

            if (l.Kursiv)
            {
                f.Font.Italic = true;
            }

            if (l.Unterstrichen)
            {
                f.Font.Underline = Underline.Single;
            }

            if (l.Durchgestrichen)
            {
                f.Font.Color = GrauMittel;
            }
        }
    }

    private static void Felder(Section s, IReadOnlyList<Feld> felder)
    {
        var t = Tabelle(s, Breite(s), 120, -1);
        foreach (var f in felder)
        {
            var r = t.AddRow();
            r.TopPadding = 2;
            r.BottomPadding = 2;
            Absatz(r.Cells[0], f.Name, farbe: GrauDunkel);
            Absatz(r.Cells[1], f.Wert);
        }
    }

    /// <summary>PDF-Police an die Akte anhängen (PDFsharp); ein unlesbares PDF löst eine <see cref="InvalidOperationException"/> aus.</summary>
    public static byte[] Anhaengen(byte[] akte, byte[] anhang)
    {
        try
        {
            return Pdf.Anhaengen(akte, anhang);
        }
        catch (PdfReaderException e)
        {
            throw new InvalidOperationException("Der PDF-Anhang ist nicht lesbar.", e);
        }
    }
}
