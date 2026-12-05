namespace Verein.Core.Events;

/// <summary>
/// Erzeugt die Termine einer wöchentlichen Serie. Gerechnet wird in Vereinszeit (Europe/Berlin), damit ein
/// Training um 18:00 auch nach der Zeitumstellung um 18:00 beginnt.
/// </summary>
public static class SerienTermine
{
    /// <summary>Obergrenze, damit eine Serie nicht versehentlich tausende Termine erzeugt (ein Jahr wöchentlich).</summary>
    public const int MaxTermine = 53;

    public static IReadOnlyList<(DateTimeOffset Beginn, DateTimeOffset Ende)> Woechentlich(
        DateTimeOffset beginn, DateTimeOffset ende, int intervallWochen, DateOnly bis, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        if (intervallWochen < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(intervallWochen), "Das Intervall muss mindestens eine Woche sein.");
        }

        if (ende < beginn)
        {
            throw new ArgumentException("Das Ende liegt vor dem Beginn.", nameof(ende));
        }

        var lokalBeginn = TimeZoneInfo.ConvertTime(beginn, zone).DateTime;
        var dauer = ende - beginn;
        var termine = new List<(DateTimeOffset, DateTimeOffset)>();

        for (var i = 0; termine.Count < MaxTermine; i++)
        {
            var lokal = lokalBeginn.AddDays(7 * intervallWochen * i);
            if (DateOnly.FromDateTime(lokal) > bis)
            {
                break;
            }

            var start = new DateTimeOffset(lokal, zone.GetUtcOffset(lokal));
            termine.Add((start, start + dauer));
        }

        return termine;
    }
}
