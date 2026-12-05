using Verein.Core.Events;

namespace Verein.Tests.Unit;

public class SerienTermineTests
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    private static DateTimeOffset Lokal(int jahr, int monat, int tag, int stunde) =>
        new(new DateTime(jahr, monat, tag, stunde, 0, 0), Berlin.GetUtcOffset(new DateTime(jahr, monat, tag, stunde, 0, 0)));

    [Fact]
    public void Gleiche_Uhrzeit_ueber_die_Zeitumstellung()
    {
        // Mittwoch 18:00 vor der Umstellung auf Sommerzeit (29.03.2026).
        var beginn = Lokal(2026, 3, 18, 18);
        var termine = SerienTermine.Woechentlich(beginn, beginn.AddHours(2), 1, new DateOnly(2026, 4, 8), Berlin);

        Assert.Equal(4, termine.Count);
        Assert.All(termine, t => Assert.Equal(18, TimeZoneInfo.ConvertTime(t.Beginn, Berlin).Hour));
        Assert.All(termine, t => Assert.Equal(TimeSpan.FromHours(2), t.Ende - t.Beginn));
        Assert.Equal(TimeSpan.FromHours(1), termine[0].Beginn.Offset);
        Assert.Equal(TimeSpan.FromHours(2), termine[3].Beginn.Offset);
    }

    [Fact]
    public void Intervall_und_Enddatum_inklusive()
    {
        var beginn = Lokal(2026, 1, 3, 10);
        var termine = SerienTermine.Woechentlich(beginn, beginn.AddHours(3), 2, new DateOnly(2026, 1, 31), Berlin);
        Assert.Equal([3, 17, 31], termine.Select(t => t.Beginn.Day));
    }

    [Fact]
    public void Begrenzt_auf_ein_Jahr()
    {
        var beginn = Lokal(2026, 1, 1, 10);
        var termine = SerienTermine.Woechentlich(beginn, beginn.AddHours(1), 1, new DateOnly(2030, 1, 1), Berlin);
        Assert.Equal(SerienTermine.MaxTermine, termine.Count);
    }

    [Fact]
    public void Ungueltige_Eingaben()
    {
        var beginn = Lokal(2026, 1, 1, 10);
        Assert.Throws<ArgumentOutOfRangeException>(() => SerienTermine.Woechentlich(beginn, beginn, 0, new DateOnly(2026, 2, 1), Berlin));
        Assert.Throws<ArgumentException>(() => SerienTermine.Woechentlich(beginn, beginn.AddHours(-1), 1, new DateOnly(2026, 2, 1), Berlin));
    }
}
