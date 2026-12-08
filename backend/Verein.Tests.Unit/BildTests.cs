using Verein.Core.Plattform;

namespace Verein.Tests.Unit;

public class BildTests
{
    [Fact]
    public void Erkennt_erlaubte_Formate()
    {
        Assert.Equal("image/jpeg", Bild.Format([0xFF, 0xD8, 0xFF, 0xE0, 0, 0]));
        Assert.Equal("image/png", Bild.Format([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0]));
        Assert.Equal("image/webp", Bild.Format("RIFF\0\0\0\0WEBPVP8 "u8.ToArray()));
    }

    [Fact]
    public void Lehnt_andere_Dateien_ab()
    {
        Assert.Null(Bild.Format("<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>"u8.ToArray()));
        Assert.Null(Bild.Format("%PDF-1.7"u8.ToArray()));
        Assert.Null(Bild.Format([]));
    }

    [Fact]
    public void Mitglieder_haben_weniger_Bilder_als_Boote() =>
        Assert.True(Bild.MaxAnzahl(Bild.Mitglied) < Bild.MaxAnzahl(Bild.Boot));
}
