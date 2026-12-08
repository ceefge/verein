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

    [Fact]
    public void Serie_verschieben_behaelt_die_Wanduhr()
    {
        // Ein Termin vor der Umstellung wird von 18:00 auf 19:30 gelegt; ein Serientermin nach der Umstellung folgt um 19:30.
        var delta = SerienTermine.LokalerAbstand(Lokal(2026, 3, 18, 18), Lokal(2026, 3, 18, 19).AddMinutes(30), Berlin);
        Assert.Equal(TimeSpan.FromMinutes(90), delta);
        var spaeter = SerienTermine.Verschieben(Lokal(2026, 4, 1, 18), delta, Berlin);
        Assert.Equal(new DateTime(2026, 4, 1, 19, 30, 0), TimeZoneInfo.ConvertTime(spaeter, Berlin).DateTime);
        Assert.Equal(TimeSpan.FromHours(2), spaeter.Offset);
    }
}
