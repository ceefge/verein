using Verein.Core.Events;

namespace Verein.Tests.Unit;

public class AnmeldePruefungTests
{
    private static readonly DateTimeOffset Jetzt = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    private static Termin Termin(int? limit = null, DateTimeOffset? schluss = null, bool anmeldung = true, bool abgesagt = false) => new()
    {
        Titel = "Test", Beginn = Jetzt.AddDays(7), Ende = Jetzt.AddDays(7).AddHours(2),
        AnmeldungMoeglich = anmeldung, Teilnehmerlimit = limit, Anmeldeschluss = schluss, Abgesagt = abgesagt,
    };

    [Fact]
    public void Ohne_Limit_wird_angemeldet() =>
        Assert.Equal(AnmeldeErgebnisArt.Angemeldet, AnmeldePruefung.Pruefe(Termin(), 500, Jetzt).Art);

    [Fact]
    public void Volles_Limit_fuehrt_auf_die_Warteliste()
    {
        Assert.Equal(AnmeldeErgebnisArt.Angemeldet, AnmeldePruefung.Pruefe(Termin(limit: 3), 2, Jetzt).Art);
        Assert.Equal(AnmeldeErgebnisArt.Warteliste, AnmeldePruefung.Pruefe(Termin(limit: 3), 3, Jetzt).Art);
    }

    [Fact]
    public void Nach_Anmeldeschluss_abgelehnt()
    {
        var e = AnmeldePruefung.Pruefe(Termin(schluss: Jetzt.AddMinutes(-1)), 0, Jetzt);
        Assert.Equal(AnmeldeErgebnisArt.Abgelehnt, e.Art);
        Assert.Contains("Anmeldeschluss", e.Grund, StringComparison.Ordinal);
    }

    [Fact]
    public void Begonnener_abgesagter_oder_anmeldefreier_Termin_abgelehnt()
    {
        var begonnen = Termin();
        begonnen.Beginn = Jetzt.AddMinutes(-5);
        Assert.Equal(AnmeldeErgebnisArt.Abgelehnt, AnmeldePruefung.Pruefe(begonnen, 0, Jetzt).Art);
        Assert.Equal(AnmeldeErgebnisArt.Abgelehnt, AnmeldePruefung.Pruefe(Termin(abgesagt: true), 0, Jetzt).Art);
        Assert.Equal(AnmeldeErgebnisArt.Abgelehnt, AnmeldePruefung.Pruefe(Termin(anmeldung: false), 0, Jetzt).Art);
    }

    [Theory]
    [InlineData(3, 2, 5, 1)]   // ein Platz frei
    [InlineData(3, 3, 5, 0)]   // voll
    [InlineData(5, 1, 2, 2)]   // mehr Plätze als Warteliste
    [InlineData(3, 2, 0, 0)]   // keine Warteliste
    public void Nachruecker(int limit, int angemeldet, int warteliste, int erwartet) =>
        Assert.Equal(erwartet, AnmeldePruefung.Nachruecker(Termin(limit: limit), angemeldet, warteliste));

    [Fact]
    public void Ohne_Limit_ruecken_alle_nach() =>
        Assert.Equal(4, AnmeldePruefung.Nachruecker(Termin(), 10, 4));
}
