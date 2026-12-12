using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using SkiaSharp;

namespace Verein.Api.Plattform;

/// <summary>
/// Serverseitige Prüfung aller hochgeladenen Dateien, nachdem das Format an den ersten Bytes erkannt ist:
/// <list type="bullet">
/// <item>Bilder (JPEG, PNG, WebP) werden neu kodiert – versteckte Inhalte und Metadaten (auch GPS) fallen dabei weg, die
/// Ausrichtung aus EXIF wird vorher angewendet. GIF wird vollständig dekodiert (Animation bleibt erhalten).</item>
/// <item>PDF mit JavaScript, Startbefehlen, eingebetteten Dateien oder Multimedia wird abgelehnt (auch in komprimierten Objekten).</item>
/// <item>Office/OpenDocument: keine Makros und keine eingebetteten Programmpakete; ZIP/KMZ: keine ausführbaren Dateien, keine
/// verschachtelten Archive, nichts Verschlüsseltes, Grenzen gegen „ZIP-Bomben“.</item>
/// </list>
/// Liefert die (ggf. neu kodierten) Daten oder einen Fehlertext für den Benutzer.
/// </summary>
public static partial class Upload
{
    public sealed record Ergebnis(byte[]? Daten, string? Fehler)
    {
        public static Ergebnis Ok(byte[] daten) => new(daten, null);

        public static Ergebnis Nein(string fehler) => new(null, fehler);
    }

    /// <summary>Größtes Bild in Pixeln (Schutz gegen Dekompressionsbomben): 60 Megapixel.</summary>
    private const long MaxPixel = 60_000_000;

    private const int MaxZipEintraege = 2_000;

    private const long MaxZipEntpackt = 300_000_000;

    private const int MaxKompression = 200;

    /// <summary>Prüft bzw. bereinigt eine Datei, deren MIME-Typ schon an den ersten Bytes erkannt wurde.</summary>
    public static Ergebnis Pruefen(byte[] daten, string mime, string dateiname)
    {
        ArgumentNullException.ThrowIfNull(daten);
        ArgumentNullException.ThrowIfNull(mime);
        try
        {
            return mime switch
            {
                "image/jpeg" or "image/png" or "image/webp" => BildNeuKodieren(daten, mime, dateiname),
                "image/gif" => GifPruefen(daten, dateiname),
                "application/pdf" => PdfPruefen(daten, dateiname),
                _ when mime.StartsWith("application/vnd.openxmlformats", StringComparison.Ordinal)
                    || mime.StartsWith("application/vnd.oasis.opendocument", StringComparison.Ordinal)
                    || mime is "application/zip" or "application/vnd.google-earth.kmz" => ZipPruefen(daten, mime, dateiname),
                _ when mime.StartsWith("text/", StringComparison.Ordinal) || mime.EndsWith("+xml", StringComparison.Ordinal) => Ergebnis.Ok(daten),
                _ => Ergebnis.Nein($"„{dateiname}“: Dieses Format ist nicht erlaubt."),
            };
        }
        catch (Exception e) when (e is InvalidDataException or IOException or ArgumentException or NotSupportedException or OutOfMemoryException)
        {
            return Ergebnis.Nein($"„{dateiname}“ ist beschädigt oder lässt sich nicht prüfen.");
        }
    }

    // ---------- Bilder ----------

    private static Ergebnis BildNeuKodieren(byte[] daten, string mime, string name)
    {
        using var codec = SKCodec.Create(new SKMemoryStream(daten));
        if (codec is null)
        {
            return Ergebnis.Nein($"„{name}“ ist kein lesbares Bild.");
        }

        if ((long)codec.Info.Width * codec.Info.Height > MaxPixel)
        {
            return Ergebnis.Nein($"„{name}“ ist zu groß (höchstens {MaxPixel / 1_000_000} Megapixel).");
        }

        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888,
            mime == "image/jpeg" ? SKAlphaType.Opaque : SKAlphaType.Premul);
        using var bitmap = new SKBitmap(info);
        var r = codec.GetPixels(info, bitmap.GetPixels());
        if (r is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
        {
            return Ergebnis.Nein($"„{name}“ ist kein lesbares Bild.");
        }

        using var gedreht = Ausrichten(bitmap, codec.EncodedOrigin);
        using var bild = SKImage.FromBitmap(gedreht ?? bitmap);
        var format = mime switch
        {
            "image/png" => SKEncodedImageFormat.Png,
            "image/webp" => SKEncodedImageFormat.Webp,
            _ => SKEncodedImageFormat.Jpeg,
        };
        using var neu = bild.Encode(format, 88);
        return neu is null ? Ergebnis.Nein($"„{name}“ ließ sich nicht verarbeiten.") : Ergebnis.Ok(neu.ToArray());
    }

    /// <summary>EXIF-Ausrichtung in die Pixel übernehmen (die Metadaten fallen beim Neukodieren weg); <c>null</c> = schon richtig.</summary>
    private static SKBitmap? Ausrichten(SKBitmap b, SKEncodedOrigin origin)
    {
        if (origin is SKEncodedOrigin.TopLeft or SKEncodedOrigin.Default)
        {
            return null;
        }

        var quer = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var ziel = new SKBitmap(new SKImageInfo(quer ? b.Height : b.Width, quer ? b.Width : b.Height, b.ColorType, b.AlphaType));
        using var c = new SKCanvas(ziel);
        float w = b.Width, h = b.Height;
        // x' = sx·x + kx·y + tx, y' = ky·x + sy·y + ty
        var m = origin switch
        {
            SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1),
            SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightTop => new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, h, -1, 0, w, 0, 0, 1),
            _ => new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1), // LeftBottom
        };
        c.SetMatrix(m);
        c.DrawBitmap(b, 0, 0);
        return ziel;
    }

    private static Ergebnis GifPruefen(byte[] daten, string name)
    {
        using var codec = SKCodec.Create(new SKMemoryStream(daten));
        if (codec is null || (long)codec.Info.Width * codec.Info.Height * Math.Max(1, codec.FrameCount) > MaxPixel * 4)
        {
            return Ergebnis.Nein($"„{name}“ ist kein lesbares oder ein zu großes GIF.");
        }

        using var bitmap = new SKBitmap(new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        return codec.GetPixels(bitmap.Info, bitmap.GetPixels()) is SKCodecResult.Success or SKCodecResult.IncompleteInput
            ? Ergebnis.Ok(daten)
            : Ergebnis.Nein($"„{name}“ ist kein lesbares GIF.");
    }

    // ---------- PDF ----------

    /// <summary>PDF-Namen, die aktive Inhalte bedeuten.</summary>
    private static readonly HashSet<string> PdfVerboten = new(StringComparer.Ordinal)
    {
        "JavaScript", "JS", "Launch", "EmbeddedFile", "EmbeddedFiles", "RichMedia", "GoToE",
    };

    [GeneratedRegex(@"/([A-Za-z0-9#]+)")]
    private static partial Regex PdfName();

    [GeneratedRegex(@"stream\r?\n")]
    private static partial Regex StreamAnfang();

    private static Ergebnis PdfPruefen(byte[] daten, string name)
    {
        var text = Encoding.Latin1.GetString(daten);
        if (PdfAktiv(text) is { } gefunden)
        {
            return PdfFehler(name, gefunden);
        }

        // Komprimierte Streams (u. a. Objektströme) entpacken und ebenso prüfen; insgesamt begrenzt.
        long entpackt = 0;
        foreach (Match m in StreamAnfang().Matches(text))
        {
            var start = m.Index + m.Length;
            var ende = text.IndexOf("endstream", start, StringComparison.Ordinal);
            if (ende < 0 || entpackt > 200_000_000)
            {
                break;
            }

            if (Entpacken(daten.AsSpan(start, ende - start), 50_000_000 - (int)Math.Min(entpackt, 50_000_000)) is { } inhalt)
            {
                entpackt += inhalt.Length;
                if (PdfAktiv(Encoding.Latin1.GetString(inhalt)) is { } im)
                {
                    return PdfFehler(name, im);
                }
            }
        }

        return Ergebnis.Ok(daten);
    }

    private static Ergebnis PdfFehler(string name, string was) =>
        Ergebnis.Nein($"„{name}“ enthält aktive Inhalte ({was}) und wird aus Sicherheitsgründen nicht angenommen. "
            + "Tipp: das Dokument öffnen und als PDF drucken bzw. „Als PDF speichern“ – das ergibt ein PDF ohne Skripte.");

    private static string? PdfAktiv(string text)
    {
        foreach (Match m in PdfName().Matches(text))
        {
            var n = m.Groups[1].Value;
            if (n.Contains('#', StringComparison.Ordinal))
            {
                n = Regex.Replace(n, "#([0-9A-Fa-f]{2})", x => ((char)Convert.ToInt32(x.Groups[1].Value, 16)).ToString());
            }

            if (PdfVerboten.Contains(n))
            {
                return n switch
                {
                    "JavaScript" or "JS" => "JavaScript",
                    "Launch" => "Startbefehl",
                    "RichMedia" => "Multimedia",
                    _ => "eingebettete Datei",
                };
            }
        }

        return null;
    }

    private static byte[]? Entpacken(ReadOnlySpan<byte> roh, int max)
    {
        if (roh.Length < 2 || max <= 0)
        {
            return null;
        }

        try
        {
            using var ein = new MemoryStream(roh.ToArray());
            using var z = new ZLibStream(ein, CompressionMode.Decompress);
            using var aus = new MemoryStream();
            var puffer = new byte[81920];
            int n;
            while ((n = z.Read(puffer)) > 0)
            {
                aus.Write(puffer, 0, n);
                if (aus.Length > max)
                {
                    break;
                }
            }

            return aus.ToArray();
        }
        catch (InvalidDataException)
        {
            return null; // nicht Flate-komprimiert
        }
    }

    // ---------- ZIP, Office, OpenDocument ----------

    private static readonly HashSet<string> Ausfuehrbar = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".com", ".scr", ".pif", ".bat", ".cmd", ".ps1", ".psm1", ".psd1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh", ".hta",
        ".msi", ".msp", ".mst", ".lnk", ".url", ".jar", ".dll", ".sys", ".cpl", ".reg", ".inf", ".scf", ".iso", ".img", ".vhd", ".vhdx",
        ".apk", ".app", ".dmg", ".pkg", ".sh", ".appimage", ".deb", ".rpm", ".chm", ".application", ".gadget", ".msc", ".settingcontent-ms",
        ".docm", ".dotm", ".xlsm", ".xltm", ".xlam", ".pptm", ".potm", ".ppsm", ".sldm", ".ppam", ".svg", ".html", ".htm", ".xhtml", ".mht",
        ".zip", ".7z", ".rar", ".gz", ".tgz", ".tar", ".bz2", ".xz", ".cab", ".arj", ".lzh", ".ace", ".zipx",
    };

    private static Ergebnis ZipPruefen(byte[] daten, string mime, string name)
    {
        using var zip = new ZipArchive(new MemoryStream(daten), ZipArchiveMode.Read);
        if (zip.Entries.Count > MaxZipEintraege)
        {
            return Ergebnis.Nein($"„{name}“ enthält zu viele Dateien.");
        }

        var office = mime.StartsWith("application/vnd.openxmlformats", StringComparison.Ordinal);
        var odf = mime.StartsWith("application/vnd.oasis.opendocument", StringComparison.Ordinal);
        long summe = 0;
        foreach (var e in zip.Entries)
        {
            var pfad = e.FullName.Replace('\\', '/');
            if (e.IsEncrypted)
            {
                return Ergebnis.Nein($"„{name}“ enthält verschlüsselte Dateien, die sich nicht prüfen lassen.");
            }

            summe += e.Length;
            if (summe > MaxZipEntpackt || (e.Length > 1_000_000 && e.Length > (long)MaxKompression * Math.Max(1, e.CompressedLength)))
            {
                return Ergebnis.Nein($"„{name}“ ist entpackt zu groß.");
            }

            if (pfad.StartsWith('/') || pfad.Split('/').Contains(".."))
            {
                return Ergebnis.Nein($"„{name}“ enthält ungültige Pfade.");
            }

            var datei = pfad[(pfad.LastIndexOf('/') + 1)..];
            if (office && (datei.Equals("vbaProject.bin", StringComparison.OrdinalIgnoreCase) || datei.Equals("vbaData.xml", StringComparison.OrdinalIgnoreCase)
                || (pfad.Contains("/embeddings/", StringComparison.OrdinalIgnoreCase) && datei.EndsWith(".bin", StringComparison.OrdinalIgnoreCase))
                || pfad.Contains("/activeX/", StringComparison.OrdinalIgnoreCase)))
            {
                return Ergebnis.Nein($"„{name}“ enthält Makros oder eingebettete Programme und wird nicht angenommen. Bitte ohne Makros speichern.");
            }

            if (odf && (pfad.StartsWith("Basic/", StringComparison.Ordinal) || pfad.StartsWith("Scripts/", StringComparison.Ordinal))
                && datei is not ("script-lc.xml" or "dialog-lc.xml" or "manifest.xml"))
            {
                return Ergebnis.Nein($"„{name}“ enthält Makros und wird nicht angenommen. Bitte ohne Makros speichern.");
            }

            if (!office && !odf && datei.Length > 0 && Ausfuehrbar.Contains(Path.GetExtension(datei)))
            {
                return Ergebnis.Nein($"„{name}“ enthält „{datei}“ – ausführbare Dateien, Makro-Dokumente und weitere Archive sind nicht erlaubt.");
            }
        }

        if (office && zip.GetEntry("[Content_Types].xml") is { } typen)
        {
            using var s = typen.Open();
            using var r = new StreamReader(s);
            var inhalt = r.ReadToEnd();
            if (inhalt.Contains("macroEnabled", StringComparison.OrdinalIgnoreCase) || inhalt.Contains("vbaProject", StringComparison.OrdinalIgnoreCase))
            {
                return Ergebnis.Nein($"„{name}“ ist ein Dokument mit Makros und wird nicht angenommen.");
            }
        }

        return Ergebnis.Ok(daten);
    }
}
