using Verein.Core.Hafen;

namespace Verein.Tests.Unit;

public class ReservierungTests
{
    private static readonly DateTimeOffset Jetzt = new(2027, 6, 10, 10, 0, 0, TimeSpan.FromHours(2));
    private static readonly DateTimeOffset Tagesbeginn = new(2027, 6, 10, 0, 0, 0, TimeSpan.FromHours(2));
    private static readonly DateTimeOffset Spaetestens = new(2029, 1, 1, 0, 0, 0, TimeSpan.FromHours(1));

    private static string? Pruefen(DateTimeOffset von, DateTimeOffset bis) => Reservierung.Pruefen(von, bis, Jetzt, Tagesbeginn, Spaetestens);

    [Fact]
    public void Gueltiger_Zeitraum() => Assert.Null(Pruefen(Jetzt.AddDays(1), Jetzt.AddDays(2)));

    [Fact]
    public void Heute_frueher_begonnen_ist_erlaubt() => Assert.Null(Pruefen(Tagesbeginn.AddHours(8), Jetzt.AddHours(6)));

    [Fact]
    public void Ende_vor_Beginn() => Assert.Contains("nach dem Beginn", Pruefen(Jetzt.AddDays(2), Jetzt.AddDays(1)));

    [Fact]
    public void Vergangenheit() => Assert.Contains("Vergangenheit", Pruefen(Tagesbeginn.AddDays(-1), Tagesbeginn.AddHours(5)));

    [Fact]
    public void Hoechstens_vierzehn_Tage()
    {
        Assert.Null(Pruefen(Jetzt.AddDays(1), Jetzt.AddDays(15)));
        Assert.Contains("14 Tage", Pruefen(Jetzt.AddDays(1), Jetzt.AddDays(15).AddMinutes(1)));
    }

    [Fact]
    public void Nur_bis_Ende_des_naechsten_Jahres() => Assert.Contains("Ende 2028", Pruefen(Spaetestens.AddDays(-1), Spaetestens.AddHours(1)));

    [Fact]
    public void Ueberschneidung_halboffen()
    {
        var a = Jetzt.AddDays(1);
        Assert.True(Reservierung.Ueberschneiden(a, a.AddHours(4), a.AddHours(3), a.AddHours(6)));
        Assert.False(Reservierung.Ueberschneiden(a, a.AddHours(4), a.AddHours(4), a.AddHours(6)));
        Assert.True(Reservierung.Ueberschneiden(a, a.AddDays(3), a.AddHours(5), a.AddHours(6)));
    }
}
