using Verein.Core.Plattform;

namespace Verein.Tests.Unit;

public class AenderungshistorieTests
{
    [Fact]
    public void Liest_Eintraege_Commits_und_umbrochene_Punkte()
    {
        var h = Aenderungshistorie.Lesen("""
            # Erzeugt 2026-12-07T08:00:00Z aus abc1234
            @@ abc1234 2026-12-06T23:15:03+01:00 12
            T Mahnwesen
            - Mahnlauf mit Vorschlägen
            > - Zahlungserinnerung, 1. und
            >   2. Mahnung
            > - Sammeldruck
            - Test stabilisiert
            @@ def5678 2026-12-05T10:00:00+01:00
            T Stundenzettel
            > - Zentrale Eingabe
            @@ 9eebc60 2026-11-19T18:09:33Z
            T Erster Stand
            > Grundgerüst mit Mitgliedern
            > und Beiträgen.
            > - Hafen
            """.Split('\n'));

        Assert.Equal("2026-12-07T08:00:00Z aus abc1234", h.Erzeugt);
        Assert.Equal(3, h.Eintraege.Count);

        var erster = h.Eintraege[0];
        Assert.Equal(12, erster.PullRequest);
        Assert.Equal(new DateTimeOffset(2026, 12, 6, 23, 15, 3, TimeSpan.FromHours(1)), erster.Datum);
        Assert.Equal(2, erster.Aenderungen.Count);
        Assert.Equal(["Zahlungserinnerung, 1. und 2. Mahnung", "Sammeldruck"], erster.Aenderungen[0].Punkte);
        Assert.Empty(erster.Aenderungen[1].Punkte);

        Assert.Null(h.Eintraege[1].PullRequest);
        Assert.Equal(["Zentrale Eingabe"], h.Eintraege[1].Punkte);
        Assert.Equal(["Grundgerüst mit Mitgliedern und Beiträgen.", "Hafen"], h.Eintraege[2].Punkte);
    }

    [Fact]
    public void Fehlende_Datei_ergibt_leere_Historie() =>
        Assert.Empty(Aenderungshistorie.Laden(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).Eintraege);
}
