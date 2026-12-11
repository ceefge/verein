namespace Verein.Core.Hafen;

/// <summary>
/// Reservierung eines Vereinsbootes für einen Zeitraum durch ein berechtigtes Mitglied (Bootsleute einschließlich Eingewiesene).
/// Reservierungen desselben Bootes dürfen sich nicht überschneiden.
/// </summary>
public sealed class Reservierung
{
    public const int MaxBemerkung = 200;

    /// <summary>Längste Reservierung am Stück.</summary>
    public const int MaxTage = 14;

    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid BootId { get; set; }

    /// <summary>Für wen reserviert ist.</summary>
    public Guid MitgliedId { get; set; }

    public DateTimeOffset Von { get; set; }

    public DateTimeOffset Bis { get; set; }

    public string Bemerkung { get; set; } = string.Empty;

    /// <summary>Konto, das die Reservierung angelegt hat (selbst oder Bootsmann für ein anderes Mitglied).</summary>
    public Guid? ErstelltVon { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }

    /// <summary>Halboffene Intervalle: eine Reservierung bis 14:00 und die nächste ab 14:00 überschneiden sich nicht.</summary>
    public static bool Ueberschneiden(DateTimeOffset von1, DateTimeOffset bis1, DateTimeOffset von2, DateTimeOffset bis2) => von1 < bis2 && von2 < bis1;

    /// <summary>Prüft den Zeitraum; <c>null</c> = in Ordnung, sonst die Fehlermeldung.</summary>
    /// <param name="tagesbeginn">Beginn des heutigen Tages (Vereinszeit): früher darf eine Reservierung nicht beginnen.</param>
    /// <param name="spaetestens">Letzter Zeitpunkt, bis zu dem reserviert werden kann.</param>
    public static string? Pruefen(DateTimeOffset von, DateTimeOffset bis, DateTimeOffset jetzt, DateTimeOffset tagesbeginn, DateTimeOffset spaetestens)
    {
        if (bis <= von)
        {
            return "Das Ende muss nach dem Beginn liegen.";
        }

        if (bis <= jetzt || von < tagesbeginn)
        {
            return "Eine Reservierung kann nicht in der Vergangenheit liegen.";
        }

        if ((bis - von).TotalDays > MaxTage)
        {
            return $"Eine Reservierung dauert höchstens {MaxTage} Tage.";
        }

        return bis > spaetestens ? $"Reservieren lässt sich bis Ende {spaetestens.AddTicks(-1).Year}." : null;
    }
}
