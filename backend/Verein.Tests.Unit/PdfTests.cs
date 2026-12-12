using PdfSharp.Pdf.IO;
using Verein.Api;
using Verein.Api.Dokumente;
using Verein.Core.Finanzen;

namespace Verein.Tests.Unit;

/// <summary>PDF-Erzeugung mit PDFsharp/MigraDoc: Dokumente entstehen ohne Systemschriften, Seitenzahlen und Anhänge stimmen.</summary>
public class PdfTests
{
    private static readonly VereinsDaten Verein = new();

    private static int Seiten(byte[] pdf)
    {
        using var d = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Import);
        return d.PageCount;
    }

    private static RechnungInhalt Rechnung(string? nummer) => new(nummer, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 15), 1001, "Gesa Peters",
        "Uferstraße 1", "28197 Bremen", "gesa@example.org",
        [new RechnungPosition("Mitgliedsbeitrag 2026 📅", Herkunft.Beitrag, 240m, 0m), new RechnungPosition("Arbeitsstunden", Herkunft.Beitrag, 60m, 20m)]);

    [Fact]
    public void Sammeldruck_ein_Brief_je_Rechnung_auch_mit_Entwurf()
    {
        var pdf = RechnungPdf.Sammeldruck([(Rechnung("2026-0001"), 2026), (Rechnung(null), 2026), (Rechnung("2026-0002"), 2026)], Verein);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
        Assert.Equal(3, Seiten(pdf));
    }

    [Fact]
    public void Emojis_und_Symbole_kommen_aus_den_Ersatzschriften()
    {
        var pdf = System.Text.Encoding.Latin1.GetString(RechnungPdf.Erzeugen(Rechnung("2026-0001") with
        {
            Positionen = [new RechnungPosition("Liegeplatz ⛵ ✓ ◐", Herkunft.Beitrag, 100m, 0m)],
        }, 2026, Verein));
        Assert.Contains("+Noto#20Emoji", pdf);
        Assert.Contains("+Noto#20Sans#20Symbols#202", pdf);
    }

    [Fact]
    public void Mahnung_und_Bootsliste_mit_langen_Werten()
    {
        var m = new MahnInhalt(2, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 15), 1001, "Gesa Peters", "Uferstraße 1", "28197 Bremen", "g@example.org",
            [new MahnZeile("2026-0001", new DateOnly(2026, 3, 1), "Beitrag", new DateOnly(2026, 3, 31), 240m, 0m)], 5m);
        Assert.Equal(1, Seiten(MahnungPdf.Erzeugen(m, true, Verein)));

        var boote = Enumerable.Range(1, 60).Select(i => new BootslistePdf.Eintrag(Guid.NewGuid(), $"Boot {i}", "Folkeboot", "SVW 1", 7.64m, 2.2m, 1.2m, i,
            "Eignerin mit einem ausgesprochen langen Doppelnamen-Nachnamen", "0421 123456", $"eine.sehr.lange.adresse.nummer{i}@beispiel-segelverein.example.org",
            "")).ToList();
        Assert.True(Seiten(BootslistePdf.Erzeugen(boote, new DateOnly(2026, 12, 1), false, Verein)) > 1);
    }

    [Fact]
    public void Bootsakte_mit_Beschreibung_und_angehaengter_Police()
    {
        var bloecke = HtmlBloecke.Lesen("<h2>Titel</h2><p>Text <b>fett</b> <a href=\"https://example.org\">Link</a><br>Zeile</p><ul><li>eins</li></ul><hr>",
            _ => null);
        var inhalt = new BootAktePdf.Inhalt("Testboot", [new("Name", "Testboot")], [new(new DateTime(2026, 12, 1), "Änderung", "📅 Reserviert", "Gesa")],
            [], null, new BootAktePdf.Beschreibung(bloecke, true, [new("Anleitung.pdf", 2_000_000, true)]));
        var akte = BootAktePdf.Erzeugen(inhalt, new DateTime(2026, 12, 1, 12, 0, 0), Verein);
        var police = KalenderPdf.Erzeugen(KalenderAnsicht.Jahr, new DateOnly(2026, 1, 1), [], null, new DateOnly(2026, 1, 1), Verein);
        var zusammen = BootAktePdf.Anhaengen(akte, police);
        Assert.Equal(Seiten(akte) + Seiten(police), Seiten(zusammen));
        Assert.Throws<InvalidOperationException>(() => BootAktePdf.Anhaengen(akte, [1, 2, 3]));
    }

    [Fact]
    public void Belegungsliste_mit_Lageplan_als_Svg()
    {
        const string svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"200\" height=\"100\"><rect x=\"10\" y=\"10\" width=\"50\" height=\"80\" fill=\"#2E8B57\"/></svg>";
        var zeilen = new[] { new BelegungslistePdf.Zeile("1", "Ausleger", "Strom", false, null, null, null, null, null, null) };
        var pdf = BelegungslistePdf.Erzeugen("Belegung Hafen", new DateOnly(2026, 7, 1), [new("Oststeg", zeilen)], true, svg, Verein);
        Assert.Equal(2, Seiten(pdf));
    }
}
