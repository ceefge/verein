namespace Verein.Core.Chat;

public enum KanalArt
{
    /// <summary>Ein Kanal für alle Konten.</summary>
    Verein = 0,

    /// <summary>Mitglieder werden mit der Gruppe abgeglichen.</summary>
    Gruppe = 1,

    /// <summary>Mitglieder werden mit den Anmeldungen abgeglichen.</summary>
    Event = 2,

    /// <summary>Direktnachricht zwischen zwei Konten.</summary>
    Direkt = 3,

    /// <summary>Systemkanal (z. B. „Sicherheit“); Mitglieder pflegt das System nach Rechten.</summary>
    System = 4,

    /// <summary>Von einem Mitglied angelegter Kanal; Mitglieder pflegen die Moderatoren.</summary>
    Eigener = 5,
}

/// <summary>Grund, aus dem ein Moderator einen Beitrag oder Anhang ausblendet (Nutzungsbedingungen).</summary>
public enum AusblendGrund
{
    Hassrede = 0,
    Rechtswidrig = 1,
    Urheberrecht = 2,
    MoralEthik = 3,
}

public sealed class Kanal
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public KanalArt Art { get; set; }

    public required string Name { get; set; }

    /// <summary>Gruppe bzw. Event, auf das sich der Kanal bezieht.</summary>
    public Guid? BezugId { get; set; }

    public bool Archiviert { get; set; }

    /// <summary>Inaktiv (Moderator oder Admin): lesbar, aber keine neuen Nachrichten.</summary>
    public bool Inaktiv { get; set; }

    public DateTimeOffset ErstelltAm { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Zuletzt (wieder) aktiviert – zählt für die automatische Inaktivität wie ein Beitrag.</summary>
    public DateTimeOffset? AktivSeit { get; set; }

    /// <summary>Wann die Moderatoren vor der automatischen Inaktivität gewarnt wurden.</summary>
    public DateTimeOffset? InaktivHinweisAm { get; set; }

    /// <summary>Wer den Kanal angelegt hat (bei <see cref="KanalArt.Eigener"/>).</summary>
    public Guid? ErstelltVon { get; set; }

    public const int MaxName = 80;
}

public sealed class KanalMitglied
{
    public Guid KanalId { get; set; }

    public Guid KontoId { get; set; }

    /// <summary>ID der zuletzt gelesenen Nachricht (UUIDv7, daher zeitlich sortierbar).</summary>
    public Guid? ZuletztGelesen { get; set; }

    /// <summary>Moderator des Kanals: blendet Beiträge aus, pflegt Mitglieder und Moderatoren, setzt den Kanal inaktiv.</summary>
    public bool Moderator { get; set; }
}

public sealed class Nachricht
{
    /// <summary>UUIDv7 – sortierbar, Grundlage für Paging und „ungelesen“.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid KanalId { get; set; }

    public Guid KontoId { get; set; }

    public required string Text { get; set; }

    public DateTimeOffset Erstellt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Gelöschte Nachrichten bleiben als Platzhalter stehen.</summary>
    public DateTimeOffset? Geloescht { get; set; }

    /// <summary>[B]: Boot, von dem aus geschrieben wurde (die Nachricht steht zusätzlich privat in dessen Logbuch).</summary>
    public Guid? BootId { get; set; }

    /// <summary>Name des Bootes zum Zeitpunkt der Nachricht (lesbar auch für Mitglieder ohne Zugriff auf das Boot).</summary>
    public string BootName { get; set; } = "";

    /// <summary>[P]: eigene Position (WGS84).</summary>
    public double? Breite { get; set; }

    public double? Laenge { get; set; }

    /// <summary>Aufnahmezeit aus einem angehängten Foto (EXIF), wenn der Absender sie übernommen hat.</summary>
    public DateTimeOffset? AufnahmeZeit { get; set; }

    /// <summary>Von einem Moderator ausgeblendet: nur Absender, Moderatoren und Admin sehen den Inhalt noch.</summary>
    public DateTimeOffset? Ausgeblendet { get; set; }

    public Guid? AusgeblendetVon { get; set; }

    public AusblendGrund? Grund { get; set; }

    /// <summary>Von der Administration endgültig entfernt (z. B. weil gesetzlich vorgeschrieben).</summary>
    public bool AdminEntfernt { get; set; }

    public const int MaxLaenge = 4000;

    public const int MaxBootName = 100;
}

/// <summary>
/// Anhang einer Chatnachricht: Foto (im Browser verkleinert, ohne Metadaten) oder Dokument. Getrennt gespeichert, damit
/// die Nachrichtenliste ohne Dateiinhalt lädt. Erlaubt sind nur Formate, die sich an ihren ersten Bytes erkennen lassen.
/// </summary>
public sealed class NachrichtAnhang
{
    public const int MaxBytes = 10_000_000;

    /// <summary>Alle Anhänge einer Nachricht zusammen (Kestrel nimmt höchstens rund 30 MB als Base64-JSON an).</summary>
    public const int MaxGesamt = 20_000_000;

    public const int MaxAnzahl = 10;

    public const int MaxDateiname = 200;

    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid NachrichtId { get; set; }

    public required byte[] Daten { get; set; }

    public required string MimeTyp { get; set; }

    public string Dateiname { get; set; } = "";

    public int Groesse { get; set; }

    /// <summary>Reihenfolge innerhalb der Nachricht.</summary>
    public int Nr { get; set; }

    /// <summary>Von einem Moderator ausgeblendet (einzelnes Bild/Dokument).</summary>
    public DateTimeOffset? Ausgeblendet { get; set; }

    public Guid? AusgeblendetVon { get; set; }

    public AusblendGrund? Grund { get; set; }

    /// <summary>Wird im Browser direkt angezeigt (Foto, PDF); alles andere wird heruntergeladen.</summary>
    public static bool Anzeigbar(string mime) => mime.StartsWith("image/", StringComparison.Ordinal) || mime == "application/pdf";

    /// <summary>
    /// Format aus den ersten Bytes, bei Office-Dateien (ZIP-basiert; alte Formate mit Makro-Risiko nicht) und Text zusätzlich aus der Endung;
    /// <c>null</c> = nicht erlaubt.
    /// </summary>
    public static string? Format(ReadOnlySpan<byte> b, string dateiname)
    {
        var endung = Path.GetExtension(dateiname).ToLowerInvariant();
        if (b.Length > 4 && b[..5].SequenceEqual("%PDF-"u8))
        {
            return "application/pdf";
        }

        if (Plattform.Bild.Format(b) is { } bild)
        {
            return bild;
        }

        if (b.Length > 6 && (b[..6].SequenceEqual("GIF87a"u8) || b[..6].SequenceEqual("GIF89a"u8)))
        {
            return "image/gif";
        }

        if (b.Length > 4 && b[..4].SequenceEqual("PK\u0003\u0004"u8))
        {
            return endung switch
            {
                ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                ".pptx" => "application/vnd.openxmlformats-officedocument.presentationml.presentation",
                ".odt" => "application/vnd.oasis.opendocument.text",
                ".ods" => "application/vnd.oasis.opendocument.spreadsheet",
                ".odp" => "application/vnd.oasis.opendocument.presentation",
                ".kmz" => "application/vnd.google-earth.kmz",
                ".zip" => "application/zip",
                _ => null,
            };
        }

        // Text (ohne Nullbytes, gültiges UTF-8): wird immer heruntergeladen, nie als Seite angezeigt.
        if (endung is ".txt" or ".csv" or ".gpx" or ".kml" && !b.Contains((byte)0) && Utf8(b))
        {
            return endung switch
            {
                ".csv" => "text/csv",
                ".txt" => "text/plain",
                ".gpx" => "application/gpx+xml",
                _ => "application/vnd.google-earth.kml+xml",
            };
        }

        return null;
    }

    private static bool Utf8(ReadOnlySpan<byte> b)
    {
        try
        {
            _ = new System.Text.UTF8Encoding(false, true).GetCharCount(b);
            return true;
        }
        catch (System.Text.DecoderFallbackException)
        {
            return false;
        }
    }
}

/// <summary>Reaktion eines Kontos auf eine Chatnachricht (z. B. 👍); je Konto und Symbol höchstens einmal, erneut tippen nimmt sie zurück.</summary>
public sealed class NachrichtReaktion
{
    /// <summary>Erlaubte Symbole, in der Reihenfolge der Auswahl.</summary>
    public static readonly IReadOnlyList<string> Symbole = ["👍", "❤️", "😂", "😮", "😢", "👏", "⛵", "⚓"];

    public const int MaxSymbol = 16;

    public Guid NachrichtId { get; set; }

    public Guid KontoId { get; set; }

    public required string Symbol { get; set; }

    public DateTimeOffset Zeit { get; set; }
}
