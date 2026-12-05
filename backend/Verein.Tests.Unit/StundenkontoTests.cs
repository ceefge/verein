using Verein.Core.Arbeitsdienst;

namespace Verein.Tests.Unit;

public class StundenkontoTests
{
    private static Arbeitseinsatz E(decimal stunden, EinsatzStatus status) => new() { Stunden = stunden, Status = status, Taetigkeit = "Steg" };

    [Fact]
    public void Nur_bestaetigte_Stunden_zaehlen()
    {
        var k = Stundenkonto.Berechnen(10, [E(4, EinsatzStatus.Bestaetigt), E(3, EinsatzStatus.Erfasst), E(5, EinsatzStatus.Abgelehnt)], 25);
        Assert.Equal(4, k.Bestaetigt);
        Assert.Equal(3, k.Offen);
        Assert.Equal(6, k.Fehlstunden);
        Assert.Equal(150, k.Ersatzbetrag);
    }

    [Fact]
    public void Mehrarbeit_ergibt_keinen_negativen_Ersatz()
    {
        var k = Stundenkonto.Berechnen(10, [E(12.5m, EinsatzStatus.Bestaetigt)], 25);
        Assert.Equal(0, k.Fehlstunden);
        Assert.Equal(0, k.Ersatzbetrag);
    }

    [Fact]
    public void Ohne_Soll_kein_Ersatz() => Assert.Equal(0, Stundenkonto.Berechnen(0, [], 25).Ersatzbetrag);

    [Fact]
    public void Viertelstunden_werden_korrekt_bewertet() =>
        Assert.Equal(56.25m, Stundenkonto.Berechnen(10, [E(7.75m, EinsatzStatus.Bestaetigt)], 25).Ersatzbetrag);
}
