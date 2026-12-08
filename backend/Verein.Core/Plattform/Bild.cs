namespace Verein.Core.Plattform;

/// <summary>
/// Bild zu einem Mitglied (Portrait) oder Boot. Der Browser verkleinert vor dem Hochladen (ohne Metadaten wie GPS) und
/// schickt Bild und Vorschau; gespeichert wird beides in der Datenbank.
/// </summary>
public sealed class Bild
{
    public const string Mitglied = "Mitglied";
    public const string Boot = "Boot";
    public const int MaxBytes = 2_500_000;
    public const int MaxVorschauBytes = 200_000;
    public const int MaxUnterschrift = 300;

    public static int MaxAnzahl(string typ) => typ == Mitglied ? 3 : 12;

    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary><see cref="Mitglied"/> oder <see cref="Boot"/>.</summary>
    public required string ObjektTyp { get; set; }

    public Guid ObjektId { get; set; }

    public required byte[] Daten { get; set; }

    public required byte[] Vorschau { get; set; }

    public required string MimeTyp { get; set; }

    public int Breite { get; set; }

    public int Hoehe { get; set; }

    /// <summary>Hauptbild (Portrait bzw. Titelbild des Bootes); höchstens eins je Objekt.</summary>
    public bool Hauptbild { get; set; }

    public string Unterschrift { get; set; } = "";

    public Guid? HochgeladenVon { get; set; }

    public DateTimeOffset HochgeladenAm { get; set; }

    /// <summary>Bildformat an den ersten Bytes erkennen (JPEG, PNG, WebP); <c>null</c> = kein erlaubtes Bild.</summary>
    public static string? Format(ReadOnlySpan<byte> b)
    {
        if (b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF)
        {
            return "image/jpeg";
        }

        if (b.Length > 8 && b[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
        {
            return "image/png";
        }

        if (b.Length > 12 && b[..4].SequenceEqual("RIFF"u8) && b[8..12].SequenceEqual("WEBP"u8))
        {
            return "image/webp";
        }

        return null;
    }
}
