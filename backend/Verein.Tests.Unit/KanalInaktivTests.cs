using Verein.Api.Chat;

namespace Verein.Tests.Unit;

public class KanalInaktivTests
{
    private static readonly DateTimeOffset Letzte = new(2025, 6, 1, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Frist_ab_letztem_Beitrag()
    {
        // Rechtzeitig gewarnt (einen Monat vorher): inaktiv genau nach 12 Monaten.
        var hinweis = Letzte.AddMonths(11);
        Assert.Equal(Letzte.AddMonths(12), KanalInaktivDienst.InaktivAb(Letzte, hinweis, 12));
    }

    [Fact]
    public void Spaeter_Hinweis_laesst_mindestens_14_Tage()
    {
        // Alter Kanal, Hinweis erst jetzt (z. B. direkt nach dem Ausliefern): nicht sofort inaktiv.
        var hinweis = Letzte.AddMonths(20);
        Assert.Equal(hinweis.AddDays(KanalInaktivDienst.MindestVorlauf), KanalInaktivDienst.InaktivAb(Letzte, hinweis, 12));
    }
}
