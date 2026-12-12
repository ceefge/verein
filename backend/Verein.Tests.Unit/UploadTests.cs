using System.IO.Compression;
using System.Text;
using Verein.Api.Plattform;

namespace Verein.Tests.Unit;

public class UploadTests
{
    /// <summary>64×48-JPEG mit EXIF (Aufnahmezeit, GPS 53°10′30″ N 8°37′10″ E).</summary>
    private const string FotoMitGps = "/9j/4AAQSkZJRgABAQAAAQABAAD/4QDuRXhpZgAATU0AKgAAAAgAAwEyAAIAAAAUAAAAModpAAQAAAABAAAARoglAAQAAAABAAAAgAAAAAAyMDI2OjA4OjE1IDE0OjMyOjEwAAACkAMAAgAAABQAAABkkBEAAgAAAAcAAAB4AAAAADIwMjY6MDg6MTUgMTQ6MzI6MTAAKzAyOjAwAAAABAABAAIAAAACTgAAAAACAAUAAAADAAAAtgADAAIAAAACRQAAAAAEAAUAAAADAAAAzgAAAAAAAAA1AAAAAQAAAAoAAAABAAAC8QAAABkAAAAIAAAAAQAAACUAAAABAAAAFQAAAAL/2wBDAAgGBgcGBQgHBwcJCQgKDBQNDAsLDBkSEw8UHRofHh0aHBwgJC4nICIsIxwcKDcpLDAxNDQ0Hyc5PTgyPC4zNDL/2wBDAQkJCQwLDBgNDRgyIRwhMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjL/wAARCAAwAEADASIAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6/9oADAMBAAIRAxEAPwDFooor7E+RCiiigAooooAKKKKACiiigAooooAKKKKACiiigAooooAKKKKACiiigAooooA//9k=";

    [Fact]
    public void Foto_wird_neu_kodiert_ohne_Metadaten()
    {
        var foto = Convert.FromBase64String(FotoMitGps);
        Assert.Contains("Exif", Encoding.Latin1.GetString(foto), StringComparison.Ordinal);
        var r = Upload.Pruefen(foto, "image/jpeg", "hafen.jpg");
        Assert.Null(r.Fehler);
        Assert.Equal([0xFF, 0xD8, 0xFF], r.Daten![..3]);
        Assert.DoesNotContain("Exif", Encoding.Latin1.GetString(r.Daten), StringComparison.Ordinal);
    }

    /// <summary>40×20, linker Rand blau, EXIF-Ausrichtung 6 (Handy hochkant: 90° im Uhrzeigersinn drehen).</summary>
    private const string FotoGedreht = "/9j/4AAQSkZJRgABAQAAAQABAAD/4QAiRXhpZgAATU0AKgAAAAgAAQESAAMAAAABAAYAAAAAAAD/2wBDAAIBAQEBAQIBAQECAgICAgQDAgICAgUEBAMEBgUGBgYFBgYGBwkIBgcJBwYGCAsICQoKCgoKBggLDAsKDAkKCgr/2wBDAQICAgICAgUDAwUKBwYHCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgr/wAARCAAUACgDASIAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6/9oADAMBAAIRAxEAPwD8c6+jfgN/ySjSv+2//o+SvnKvo34Df8ko0r/tv/6Pkr+/f2jv/JkMu/7GNH/1GxZ/RX0B/wDk8OO/7AKv/qRhTr6KKK/xWP8AXIKKKKAPkOvo34Df8ko0r/tv/wCj5KKK/wBqf2jv/JkMu/7GNH/1GxZ/kb9Af/k8OO/7AKv/AKkYU6+iiiv8Vj/XIKKKKAP/2Q==";

    [Fact]
    public void Ausrichtung_wird_in_die_Pixel_uebernommen()
    {
        var r = Upload.Pruefen(Convert.FromBase64String(FotoGedreht), "image/jpeg", "hoch.jpg");
        using var bild = SkiaSharp.SKBitmap.Decode(r.Daten);
        Assert.Equal((20, 40), (bild.Width, bild.Height));
        Assert.True(bild.GetPixel(10, 2).Blue > 200, "oben blau");
        Assert.True(bild.GetPixel(10, 37).Red > 200, "unten rot");
    }

    [Fact]
    public void Kaputtes_Bild_wird_abgelehnt()
    {
        byte[] kaputt = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4, 5, 6, 7, 8];
        Assert.NotNull(Upload.Pruefen(kaputt, "image/jpeg", "x.jpg").Fehler);
    }

    private static byte[] Pdf(string inhalt) => Encoding.Latin1.GetBytes($"%PDF-1.4\n1 0 obj\n<< {inhalt} >>\nendobj\n%%EOF");

    [Theory]
    [InlineData("/Type /Catalog /OpenAction << /S /JavaScript /JS (app.alert(1)) >>")]
    [InlineData("/Type /Catalog /OpenAction << /S /J#61vaScript /JS (x) >>")]
    [InlineData("/Type /Action /S /Launch /F (cmd.exe)")]
    [InlineData("/Type /Filespec /EF << /F 2 0 R >> /Names << /EmbeddedFiles 3 0 R >>")]
    public void Pdf_mit_aktiven_Inhalten_wird_abgelehnt(string inhalt) =>
        Assert.NotNull(Upload.Pruefen(Pdf(inhalt), "application/pdf", "x.pdf").Fehler);

    [Fact]
    public void Pdf_mit_Skript_im_komprimierten_Objektstrom_wird_abgelehnt()
    {
        using var roh = new MemoryStream();
        using (var z = new ZLibStream(roh, CompressionLevel.Optimal, leaveOpen: true))
        {
            z.Write("<< /S /JavaScript /JS (app.alert(1)) >>"u8);
        }

        var kopf = Encoding.Latin1.GetBytes("%PDF-1.5\n2 0 obj\n<< /Type /ObjStm /Filter /FlateDecode >>\nstream\n");
        var ende = Encoding.Latin1.GetBytes("\nendstream\nendobj\n%%EOF");
        var pdf = kopf.Concat(roh.ToArray()).Concat(ende).ToArray();
        Assert.NotNull(Upload.Pruefen(pdf, "application/pdf", "x.pdf").Fehler);
    }

    [Fact]
    public void Normales_Pdf_ist_erlaubt() =>
        Assert.Null(Upload.Pruefen(Pdf("/Type /Catalog /Pages 2 0 R /OpenAction [3 0 R /Fit]"), "application/pdf", "brief.pdf").Fehler);

    private static byte[] Zip(params (string Name, byte[] Inhalt)[] eintraege)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, inhalt) in eintraege)
            {
                using var s = zip.CreateEntry(name).Open();
                s.Write(inhalt);
            }
        }

        return ms.ToArray();
    }

    private const string Docx = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

    [Fact]
    public void Word_ohne_Makros_ist_erlaubt() =>
        Assert.Null(Upload.Pruefen(Zip(("[Content_Types].xml", "<Types/>"u8.ToArray()), ("word/document.xml", "<w:document/>"u8.ToArray())), Docx, "a.docx").Fehler);

    [Fact]
    public void Word_mit_Makros_wird_abgelehnt()
    {
        Assert.NotNull(Upload.Pruefen(Zip(("[Content_Types].xml", "<Types/>"u8.ToArray()), ("word/vbaProject.bin", [1, 2, 3])), Docx, "a.docx").Fehler);
        Assert.NotNull(Upload.Pruefen(Zip(("[Content_Types].xml", "<Override ContentType=\"application/vnd.ms-word.document.macroEnabled.main+xml\"/>"u8.ToArray())),
            Docx, "a.docx").Fehler);
        Assert.NotNull(Upload.Pruefen(Zip(("word/embeddings/oleObject1.bin", [1, 2, 3])), Docx, "a.docx").Fehler);
    }

    [Theory]
    [InlineData("rechnung.pdf.exe")]
    [InlineData("ordner/start.lnk")]
    [InlineData("innen.zip")]
    [InlineData("makro.xlsm")]
    public void Zip_mit_Programmen_oder_Archiven_wird_abgelehnt(string name) =>
        Assert.NotNull(Upload.Pruefen(Zip((name, [1, 2, 3])), "application/zip", "a.zip").Fehler);

    [Fact]
    public void Zip_mit_Fotos_ist_erlaubt() =>
        Assert.Null(Upload.Pruefen(Zip(("bilder/a.jpg", [1, 2, 3]), ("liste.csv", "a;b"u8.ToArray())), "application/zip", "a.zip").Fehler);

    [Fact]
    public void Zip_Bombe_wird_abgelehnt() =>
        Assert.NotNull(Upload.Pruefen(Zip(("null.txt", new byte[5_000_000])), "application/zip", "a.zip").Fehler);
}
