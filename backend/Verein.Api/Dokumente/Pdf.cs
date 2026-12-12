using System.Globalization;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Shapes;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using SkiaSharp;

namespace Verein.Api.Dokumente;

/// <summary>
/// Gemeinsame Bausteine für alle PDFs (PDFsharp/MigraDoc, MIT-Lizenz): Schrift Lato (eingebettet, OFL), Farben des Vereins,
/// Kopf mit Stander, Fuß mit Seitenzahlen, Tabellen mit Linien wie bisher, Bilder (JPEG/PNG, anderes wird umgewandelt).
/// </summary>
internal static class Pdf
{
    public static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    public const string Schrift = "Lato";

    /// <summary>Halbfett als eigene Familie (MigraDoc kennt nur fett/normal).</summary>
    public const string Halbfett = "Lato SemiBold";

    /// <summary>Ersatzschriften (OFL) für Zeichen, die Lato fehlen: Symbole (◐ ■ ✓ …) und einfarbige Emojis.</summary>
    public const string Symbole = "Noto Sans Symbols 2";

    public const string Emoji = "Noto Emoji";

    public static readonly Color Navy = Hex("#012A3F");
    public static readonly Color Accent = Hex("#A42327");
    public static readonly Color Text = Hex("#1d2733");
    public static readonly Color Grau = Hex("#6B7480");
    /// <summary>Grautöne wie bisher (Material: Darken1/2/4, Medium, Lighten1–4).</summary>
    public static readonly Color GrauDunkel = Hex("#757575");
    public static readonly Color GrauDunkler = Hex("#616161");
    public static readonly Color Schwarz = Hex("#212121");
    public static readonly Color GrauMittel = Hex("#9E9E9E");
    public static readonly Color GrauHell3 = Hex("#EEEEEE");
    public static readonly Color Linie = Hex("#E0E0E0");
    public static readonly Color LinieMittel = Hex("#BDBDBD");
    public static readonly Color HellGrau = Hex("#F5F5F5");
    public static readonly Color Weiss = Hex("#FFFFFF");

    private static readonly object Sperre = new();
    private static bool bereit;

    public static Color Hex(string hex)
    {
        var h = hex.TrimStart('#');
        return new Color(byte.Parse(h[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(h[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture), byte.Parse(h[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
    }

    internal static readonly Lazy<byte[]?> Stander = new(() => Ressource("Verein.Api.Brand.stander.png"));

    private static byte[]? Ressource(string name)
    {
        using var stream = typeof(Pdf).Assembly.GetManifestResourceStream(name);
        if (stream is null)
        {
            return null;
        }

        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    /// <summary>Schrift einmalig anmelden (auch unter Linux ohne Systemschriften).</summary>
    public static void Vorbereiten()
    {
        lock (Sperre)
        {
            if (bereit)
            {
                return;
            }

            GlobalFontSettings.FontResolver ??= new LatoAufloeser();
            bereit = true;
        }
    }

    private sealed class LatoAufloeser : IFontResolver
    {
        public FontResolverInfo? ResolveTypeface(string familyName, bool bold, bool italic)
        {
            if (familyName == Symbole)
            {
                return new FontResolverInfo("NotoSansSymbols2-Regular", bold, italic);
            }

            if (familyName == Emoji)
            {
                return new FontResolverInfo("NotoEmoji-Regular", bold, italic);
            }

            var halb = familyName.Contains("SemiBold", StringComparison.OrdinalIgnoreCase);
            var schnitt = (halb, bold, italic) switch
            {
                (true, _, true) => "SemiBoldItalic",
                (true, _, false) => "SemiBold",
                (false, true, true) => "BoldItalic",
                (false, true, false) => "Bold",
                (false, false, true) => "Italic",
                _ => "Regular",
            };
            return new FontResolverInfo("Lato-" + schnitt);
        }

        public byte[]? GetFont(string faceName) => Ressource($"Verein.Api.Brand.Fonts.{faceName}.ttf");
    }

    /// <summary>Neues Dokument mit Grundschrift.</summary>
    public static Document Dokument(double groesse = 9, Color? farbe = null)
    {
        Vorbereiten();
        var doc = new Document();
        var normal = doc.Styles[StyleNames.Normal]!;
        normal.Font.Name = Schrift;
        normal.Font.Size = groesse;
        normal.Font.Color = farbe ?? Text;
        normal.ParagraphFormat.SpaceAfter = 0;
        return doc;
    }

    /// <summary>Neue Seite(nfolge) A4; Ränder in mm, <paramref name="kopfHoehe"/> = Platz für den Kopf in pt.</summary>
    public static Section Abschnitt(Document doc, bool quer, double randMm, double kopfHoehe = 40, double fussHoehe = 16)
    {
        var s = doc.AddSection();
        var p = s.PageSetup;
        p.PageFormat = PageFormat.A4;
        p.PageWidth = quer ? Unit.FromMillimeter(297) : Unit.FromMillimeter(210);
        p.PageHeight = quer ? Unit.FromMillimeter(210) : Unit.FromMillimeter(297);
        p.Orientation = Orientation.Portrait;
        var rand = Unit.FromMillimeter(randMm);
        p.LeftMargin = rand;
        p.RightMargin = rand;
        p.HeaderDistance = rand;
        p.FooterDistance = rand;
        p.TopMargin = Unit.FromPoint(rand.Point + kopfHoehe);
        p.BottomMargin = Unit.FromPoint(rand.Point + fussHoehe);
        return s;
    }

    /// <summary>Nutzbare Breite in pt.</summary>
    public static double Breite(Section s) => s.PageSetup.PageWidth.Point - s.PageSetup.LeftMargin.Point - s.PageSetup.RightMargin.Point;

    /// <summary>Kopf: Stander links, Titel und Unterzeile, darunter rote Linie (wie bisher).</summary>
    public static void Kopf(Section s, string titel, string unterzeile, double standerBreite = 34, double titelGroesse = 14,
        double unterGroesse = 9)
    {
        var t = s.Headers.Primary.AddTable();
        t.Borders.Visible = false;
        t.LeftPadding = 0;
        t.RightPadding = 0;
        var breite = Breite(s);
        var bild = Stander.Value;
        if (bild is not null)
        {
            t.AddColumn(Unit.FromPoint(standerBreite));
        }

        t.AddColumn(Unit.FromPoint(breite - (bild is null ? 0 : standerBreite)));
        var r = t.AddRow();
        r.BottomPadding = 6;
        r.Borders.Bottom.Width = 1.5;
        r.Borders.Bottom.Color = Accent;
        var i = 0;
        if (bild is not null)
        {
            t.Columns[0].RightPadding = 8;
            var img = r.Cells[0].AddImage(BildQuelle(bild));
            img.LockAspectRatio = true;
            img.Width = Unit.FromPoint(standerBreite - 8);
            i = 1;
        }

        var p1 = r.Cells[i].AddParagraph();
        Lauf(p1, titel, titelGroesse, Navy, fett: true);
        var p2 = r.Cells[i].AddParagraph();
        Lauf(p2, unterzeile, unterGroesse, GrauDunkel);
    }

    /// <summary>Fuß rechts: „{text}Seite x von y“ (y = Seiten dieses Abschnitts).</summary>
    public static void FussSeiten(Section s, string text = "", double groesse = 8, Color? farbe = null, bool abschnittsSeiten = false)
    {
        var p = s.Footers.Primary.AddParagraph();
        p.Format.Alignment = ParagraphAlignment.Right;
        p.Format.Font.Size = groesse;
        p.Format.Font.Color = farbe ?? GrauDunkel;
        p.AddText(text + "Seite ");
        p.AddPageField();
        p.AddText(" von ");
        if (abschnittsSeiten)
        {
            p.AddSectionPagesField();
        }
        else
        {
            p.AddNumPagesField();
        }
    }

    /// <summary>Text mit Format anhängen; „\n“ wird zum Zeilenumbruch.</summary>
    public static FormattedText Lauf(Paragraph p, string text, double? groesse = null, Color? farbe = null, bool fett = false,
        bool halbfett = false, bool kursiv = false, bool unterstrichen = false)
    {
        var f = p.AddFormattedText();
        foreach (var (teil, schrift) in Segmente(text))
        {
            if (teil == "\n")
            {
                f.AddLineBreak();
            }
            else if (schrift is null)
            {
                f.AddText(teil);
            }
            else
            {
                f.AddFormattedText(teil).Font.Name = schrift;
            }
        }

        if (groesse is { } g)
        {
            f.Font.Size = g;
        }

        if (farbe is { } c)
        {
            f.Font.Color = c;
        }

        if (halbfett)
        {
            f.Font.Name = Halbfett;
        }

        if (fett)
        {
            f.Font.Bold = true;
        }

        if (kursiv)
        {
            f.Font.Italic = true;
        }

        if (unterstrichen)
        {
            f.Font.Underline = Underline.Single;
        }

        return f;
    }

    private static readonly Lazy<SKFont> Lato = new(() => Skia("Lato-Regular"));
    private static readonly Lazy<SKFont> SymbolSkia = new(() => Skia("NotoSansSymbols2-Regular"));
    private static readonly Lazy<SKFont> EmojiSkia = new(() => Skia("NotoEmoji-Regular"));

    private static SKFont Skia(string name) => new(
        Ressource($"Verein.Api.Brand.Fonts.{name}.ttf") is { } ttf ? SKTypeface.FromData(SKData.CreateCopy(ttf)) : SKTypeface.Default);

    private static bool Einfach(string text) =>
        text.All(c => c < 0x2000 || c is '–' or '—' or '…' or '€' or '„' or '“' or '”' or '‚' or '‘' or '’' or '•');

    /// <summary>
    /// Text in Stücke je Schrift zerlegen: Lato (null), sonst die erste Ersatzschrift mit Glyphe (Symbole, Emoji). Zeichen, die keine
    /// der Schriften hat (Variationsselektoren, Verbinder), fallen weg – sonst erscheinen leere Kästchen. „\n“ ist ein eigenes Stück.
    /// </summary>
    public static List<(string Text, string? Schrift)> Segmente(string text)
    {
        var stuecke = new List<(string, string?)>();
        if (Einfach(text))
        {
            var zeilen = text.Split('\n');
            for (var i = 0; i < zeilen.Length; i++)
            {
                if (i > 0)
                {
                    stuecke.Add(("\n", null));
                }

                if (zeilen[i].Length > 0)
                {
                    stuecke.Add((zeilen[i], null));
                }
            }

            return stuecke;
        }

        var sb = new System.Text.StringBuilder();
        string? aktuell = null;
        void Abschliessen()
        {
            if (sb.Length > 0)
            {
                stuecke.Add((sb.ToString(), aktuell));
                sb.Clear();
            }
        }

        lock (Sperre)
        {
            foreach (var r in text.EnumerateRunes())
            {
                if (r.Value is >= 0xFE00 and <= 0xFE0F)
                {
                    // Variationsselektoren (Emoji-/Textdarstellung) haben keine sichtbare Form.
                    continue;
                }

                if (r.Value == '\n')
                {
                    Abschliessen();
                    stuecke.Add(("\n", null));
                    continue;
                }

                string? schrift;
                if (r.Value < 0x2000 || Lato.Value.GetGlyph(r.Value) != 0)
                {
                    // Leerzeichen und Grundzeichen immer aus Lato (die Ersatzschriften haben breitere Leerzeichen).
                    schrift = null;
                }
                else if (SymbolSkia.Value.GetGlyph(r.Value) != 0)
                {
                    schrift = Symbole;
                }
                else if (EmojiSkia.Value.GetGlyph(r.Value) != 0)
                {
                    schrift = Emoji;
                }
                else
                {
                    continue;
                }

                if (schrift != aktuell)
                {
                    Abschliessen();
                    aktuell = schrift;
                }

                sb.Append(r.ToString());
            }

            Abschliessen();
        }

        return stuecke;
    }

    /// <summary>Text ohne Zeichen, die keine der eingebetteten Schriften darstellen kann.</summary>
    public static string Sauber(string text) => Einfach(text) ? text : string.Concat(Segmente(text).Select(t => t.Text));

    /// <summary>Absatz in einer Zelle oder einem Abschnitt.</summary>
    public static Paragraph Absatz(Cell c, string text, double? groesse = null, Color? farbe = null, bool fett = false, bool halbfett = false,
        bool kursiv = false, ParagraphAlignment ausrichtung = ParagraphAlignment.Left)
    {
        var p = c.AddParagraph();
        p.Format.Alignment = ausrichtung;
        Lauf(p, text, groesse, farbe, fett, halbfett, kursiv);
        return p;
    }

    public static Paragraph Absatz(Section s, string text, double? groesse = null, Color? farbe = null, bool fett = false, bool halbfett = false,
        bool kursiv = false, double abstandOben = 0, ParagraphAlignment ausrichtung = ParagraphAlignment.Left)
    {
        var p = s.AddParagraph();
        p.Format.SpaceBefore = abstandOben;
        p.Format.Alignment = ausrichtung;
        Lauf(p, text, groesse, farbe, fett, halbfett, kursiv);
        return p;
    }

    /// <summary>
    /// Tabelle mit Spalten: positive Werte = feste Breite in pt, negative = relativer Anteil (z. B. -2.2) am Rest der Breite.
    /// </summary>
    public static Table Tabelle(Section s, double breite, params double[] spalten)
    {
        var t = s.AddTable();
        Spalten(t, breite, spalten);
        return t;
    }

    public static void Spalten(Table t, double breite, params double[] spalten)
    {
        t.Borders.Visible = false;
        t.LeftPadding = 0;
        t.RightPadding = 0;
        t.TopPadding = 0;
        t.BottomPadding = 0;
        var fest = spalten.Where(x => x > 0).Sum();
        var anteile = -spalten.Where(x => x < 0).Sum();
        foreach (var x in spalten)
        {
            t.AddColumn(Unit.FromPoint(x > 0 ? x : (breite - fest) * (-x / anteile)));
        }
    }

    /// <summary>Kopfzeile einer Liste: halbfett, Linie unten (wiederholt sich auf Folgeseiten).</summary>
    public static Row KopfZeile(Table t, IEnumerable<string> namen, Color? farbe = null, double abstand = 4, double rechts = 4,
        Color? linie = null, ISet<int>? rechtsbuendig = null)
    {
        var r = t.AddRow();
        r.HeadingFormat = true;
        r.TopPadding = abstand;
        r.BottomPadding = abstand;
        Rechts(t, rechts);
        var i = 0;
        foreach (var n in namen)
        {
            var c = r.Cells[i];
            c.Borders.Bottom.Width = 1;
            c.Borders.Bottom.Color = linie ?? Navy;
            Absatz(c, n, farbe: farbe, halbfett: true, ausrichtung: rechtsbuendig?.Contains(i) == true ? ParagraphAlignment.Right : ParagraphAlignment.Left);
            i++;
        }

        return r;
    }

    /// <summary>Datenzeile: dünne graue Linie unten.</summary>
    public static Row Zeile(Table t, double abstand = 3, double rechts = 4)
    {
        var r = t.AddRow();
        r.TopPadding = abstand;
        r.BottomPadding = abstand;
        Rechts(t, rechts);
        for (var i = 0; i < t.Columns.Count; i++)
        {
            var c = r.Cells[i];
            c.Borders.Bottom.Width = 0.5;
            c.Borders.Bottom.Color = Linie;
        }

        return r;
    }

    /// <summary>Innenabstand rechts für alle Spalten (MigraDoc kennt Abstände nur je Spalte und Zeile).</summary>
    public static void Rechts(Table t, double rechts)
    {
        for (var i = 0; i < t.Columns.Count; i++)
        {
            t.Columns[i].RightPadding = rechts;
        }
    }

    /// <summary>Rahmen auf allen vier Seiten einer Zelle.</summary>
    public static void Rahmen(Cell c, double breite, Color farbe)
    {
        foreach (var b in new[] { c.Borders.Left, c.Borders.Right, c.Borders.Top, c.Borders.Bottom })
        {
            b.Width = breite;
            b.Color = farbe;
        }
    }

    /// <summary>
    /// Zu lange Wörter (E-Mail-Adressen u. ä.) für eine Spalte umbrechbar machen: MigraDoc trennt Wörter nicht, daher Umbruch
    /// nach „@“, „.“, „-“ oder notfalls mitten im Wort.
    /// </summary>
    public static string Umbruch(string text, double groesse, double breite)
    {
        if (text.Length == 0)
        {
            return text;
        }

        Vorbereiten();
        lock (Sperre)
        {
            var font = new XFont(Schrift, groesse, XFontStyleEx.Regular);
            double W(string x) => Messen.Value.MeasureString(x, font).Width;
            var aus = new List<string>();
            foreach (var wort in text.Split(' '))
            {
                var rest = wort;
                while (W(rest) > breite && rest.Length > 1)
                {
                    var n = rest.Length - 1;
                    while (n > 1 && W(rest[..n]) > breite)
                    {
                        n--;
                    }

                    var schnitt = rest[..n].LastIndexOfAny(['@', '.', '-', '_']);
                    if (schnitt > 0)
                    {
                        n = rest[schnitt] == '@' ? schnitt : schnitt + 1;
                    }

                    aus.Add(rest[..n] + "\n");
                    rest = rest[n..];
                }

                aus.Add(rest + " ");
            }

            return string.Concat(aus).Replace("\n ", "\n", StringComparison.Ordinal).TrimEnd();
        }
    }

    /// <summary>Innenabstand links und rechts für alle Spalten; die Tabelle bleibt bündig mit dem Rand.</summary>
    public static void Innen(Table t, double pt)
    {
        t.Rows.LeftIndent = pt;
        for (var i = 0; i < t.Columns.Count; i++)
        {
            t.Columns[i].LeftPadding = pt;
            t.Columns[i].RightPadding = pt;
        }
    }

    /// <summary>Graue Box (eine Zelle mit Hintergrund).</summary>
    public static Cell Box(Section s, Color hintergrund, double innen = 8, double abstandOben = 6)
    {
        if (abstandOben > 0)
        {
            Abstand(s, abstandOben);
        }

        var t = Tabelle(s, Breite(s), Breite(s));
        Innen(t, innen);
        var r = t.AddRow();
        r.TopPadding = innen;
        r.BottomPadding = innen;
        var c = r.Cells[0];
        c.Shading.Color = hintergrund;
        return c;
    }

    public static void Abstand(Section s, double pt)
    {
        var p = s.AddParagraph();
        p.Format.Font.Size = 1;
        p.Format.LineSpacingRule = LineSpacingRule.Exactly;
        p.Format.LineSpacing = Unit.FromPoint(pt);
    }

    /// <summary>JPEG/PNG direkt, alles andere (WebP, GIF …) als PNG; als MigraDoc-Bildquelle.</summary>
    public static string BildQuelle(byte[] daten) => "base64:" + Convert.ToBase64String(Normalisieren(daten));

    public static byte[] Normalisieren(byte[] daten)
    {
        var jpeg = daten.Length > 3 && daten[0] == 0xFF && daten[1] == 0xD8;
        var png = daten.Length > 8 && daten[0] == 0x89 && daten[1] == 0x50 && daten[2] == 0x4E && daten[3] == 0x47;
        if (jpeg || png)
        {
            return daten;
        }

        using var bild = SKBitmap.Decode(daten);
        if (bild is null)
        {
            return daten;
        }

        using var img = SKImage.FromBitmap(bild);
        using var enc = img.Encode(SKEncodedImageFormat.Png, 100);
        return enc.ToArray();
    }

    /// <summary>Seitenverhältnis Breite/Höhe (1, wenn unlesbar).</summary>
    public static double Verhaeltnis(byte[] daten)
    {
        using var codec = SKCodec.Create(new SKMemoryStream(daten));
        if (codec is null || codec.Info.Height == 0)
        {
            return 1;
        }

        // EXIF-Drehung berücksichtigen.
        var gedreht = codec.EncodedOrigin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        return gedreht ? (double)codec.Info.Height / codec.Info.Width : (double)codec.Info.Width / codec.Info.Height;
    }

    /// <summary>Bild in einen Absatz einpassen (wie FitArea): höchstens <paramref name="maxBreite"/> × <paramref name="maxHoehe"/> pt.</summary>
    public static Image BildEinpassen(Paragraph p, byte[] daten, double maxBreite, double maxHoehe)
    {
        var v = Verhaeltnis(daten);
        var b = Math.Min(maxBreite, maxHoehe * v);
        var img = p.AddImage(BildQuelle(daten));
        img.LockAspectRatio = true;
        img.Width = Unit.FromPoint(b);
        return img;
    }

    private sealed class LatoFuerSvg : Svg.Skia.TypefaceProviders.ITypefaceProvider
    {
        private static readonly Lazy<SKTypeface> Normal = new(() => Typ("Regular"));
        private static readonly Lazy<SKTypeface> Fett = new(() => Typ("Bold"));

        private static SKTypeface Typ(string schnitt) =>
            Ressource($"Verein.Api.Brand.Fonts.Lato-{schnitt}.ttf") is { } ttf ? SKTypeface.FromData(SKData.CreateCopy(ttf)) : SKTypeface.Default;

        public SKTypeface? FromFamilyName(string fontFamily, SKFontStyleWeight fontWeight, SKFontStyleWidth fontWidth, SKFontStyleSlant fontStyle) =>
            fontWeight >= SKFontStyleWeight.SemiBold ? Fett.Value : Normal.Value;
    }

    /// <summary>SVG (z. B. Lageplan aus der Oberfläche) als PNG, so groß, dass es auf <paramref name="maxBreite"/> pt scharf druckt.</summary>
    public static byte[]? SvgAlsPng(string svg, double maxBreite, double maxHoehe)
    {
        using var s = new Svg.Skia.SKSvg();
        // Im Container gibt es keine Systemschriften: Texte im SVG immer in Lato.
        s.Settings.TypefaceProviders = [new LatoFuerSvg()];
        using var bild = s.FromSvg(svg);
        if (bild is null || bild.CullRect.Width <= 0 || bild.CullRect.Height <= 0)
        {
            return null;
        }

        var r = bild.CullRect;
        // Etwa 200 dpi für die Druckgröße.
        var masstab = (float)Math.Min(maxBreite / r.Width, maxHoehe / r.Height) * 200f / 72f;
        var (w, h) = ((int)Math.Ceiling(r.Width * masstab), (int)Math.Ceiling(r.Height * masstab));
        using var bmp = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var c = new SKCanvas(bmp);
        c.Clear(SKColors.White);
        c.Scale(masstab);
        c.Translate(-r.Left, -r.Top);
        c.DrawPicture(bild);
        using var img = SKImage.FromBitmap(bmp);
        using var enc = img.Encode(SKEncodedImageFormat.Png, 100);
        return enc.ToArray();
    }

    private static readonly Lazy<XGraphics> Messen = new(() => XGraphics.CreateMeasureContext(new XSize(2000, 2000), XGraphicsUnit.Point, XPageDirection.Downwards));

    /// <summary>Text auf eine Zeile kürzen (mit „…“), wenn er breiter als <paramref name="maxBreite"/> pt ist.</summary>
    public static string Kuerzen(string text, double groesse, double maxBreite, bool fett = false)
    {
        Vorbereiten();
        lock (Sperre)
        {
            var font = new XFont(Schrift, groesse, fett ? XFontStyleEx.Bold : XFontStyleEx.Regular);
            if (Messen.Value.MeasureString(text, font).Width <= maxBreite)
            {
                return text;
            }

            var lo = 0;
            var hi = text.Length;
            while (lo < hi)
            {
                var mid = (lo + hi + 1) / 2;
                if (Messen.Value.MeasureString(text[..mid].TrimEnd() + "…", font).Width <= maxBreite)
                {
                    lo = mid;
                }
                else
                {
                    hi = mid - 1;
                }
            }

            return text[..lo].TrimEnd() + "…";
        }
    }

    /// <summary>Dokument zu PDF.</summary>
    public static byte[] Rendern(Document doc)
    {
        Vorbereiten();
        var r = new PdfDocumentRenderer { Document = doc };
        r.RenderDocument();
        using var ms = new MemoryStream();
        r.PdfDocument.Save(ms, false);
        return ms.ToArray();
    }

    private static readonly Lazy<byte[]> EntwurfBild = new(() =>
    {
        // Seite A4 in doppelter Auflösung, „ENTWURF“ hellrot um −35° gedreht.
        const float s = 2f;
        var (w, h) = (595.28f * s, 841.89f * s);
        using var bmp = new SKBitmap((int)w, (int)h, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var c = new SKCanvas(bmp);
        c.Clear(SKColors.Transparent);
        using var schrift = Ressource("Verein.Api.Brand.Fonts.Lato-Bold.ttf") is { } ttf ? SKTypeface.FromData(SKData.CreateCopy(ttf)) : SKTypeface.Default;
        using var font = new SKFont(schrift, 110 * s);
        using var farbe = new SKPaint { Color = new SKColor(0xFF, 0xCD, 0xD2), IsAntialias = true };
        c.Translate(w / 2, h / 2);
        c.RotateDegrees(-35);
        c.DrawText("ENTWURF", 0, 110 * s * 0.36f, SKTextAlign.Center, font, farbe);
        using var img = SKImage.FromBitmap(bmp);
        using var enc = img.Encode(SKEncodedImageFormat.Png, 100);
        return enc.ToArray();
    });

    /// <summary>„ENTWURF“ hinter dem Inhalt jeder Seite dieses Abschnitts (über den Kopf).</summary>
    public static void Wasserzeichen(Section s)
    {
        var img = s.Headers.Primary.AddImage("base64:" + Convert.ToBase64String(EntwurfBild.Value));
        img.RelativeHorizontal = RelativeHorizontal.Page;
        img.RelativeVertical = RelativeVertical.Page;
        img.Left = 0;
        img.Top = 0;
        img.Width = s.PageSetup.PageWidth;
        img.Height = s.PageSetup.PageHeight;
        img.LockAspectRatio = false;
        img.WrapFormat.Style = WrapStyle.Through;
    }

    /// <summary>Ein PDF an ein anderes anhängen (z. B. die Police an die Bootsakte).</summary>
    public static byte[] Anhaengen(byte[] erstes, byte[] zweites)
    {
        using var a = PdfReader.Open(new MemoryStream(erstes), PdfDocumentOpenMode.Import);
        using var b = PdfReader.Open(new MemoryStream(zweites), PdfDocumentOpenMode.Import);
        using var ziel = new PdfDocument();
        foreach (var p in a.Pages)
        {
            ziel.AddPage(p);
        }

        foreach (var p in b.Pages)
        {
            ziel.AddPage(p);
        }

        using var ms = new MemoryStream();
        ziel.Save(ms, false);
        return ms.ToArray();
    }
}
