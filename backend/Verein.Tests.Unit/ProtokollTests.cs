using Verein.Core.Hafen;
using Verein.Core.Mitglieder;
using Verein.Core.Plattform;
using Verein.Data.Protokollierung;

namespace Verein.Tests.Unit;

public class ProtokollTests
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    [Fact]
    public void Zusammenfassung_zeigt_alt_und_neu()
    {
        var text = ProtokollRegeln.Zusammenfassen(ProtokollArt.Geaendert,
            [new FeldAenderung("E-Mail", "a@x.de", "b@x.de"), new FeldAenderung("Telefon", null, "0421")]);
        Assert.Equal("E-Mail: a@x.de → b@x.de; Telefon: – → 0421", text);
    }

    [Fact]
    public void Zusammenfassung_bei_Anlegen_und_Loeschen()
    {
        Assert.Equal("Name: Seeadler", ProtokollRegeln.Zusammenfassen(ProtokollArt.Angelegt, [new FeldAenderung("Name", null, "Seeadler")]));
        Assert.Equal("Name: Seeadler", ProtokollRegeln.Zusammenfassen(ProtokollArt.Geloescht, [new FeldAenderung("Name", "Seeadler", null)]));
        Assert.Equal("gelöscht", ProtokollRegeln.Zusammenfassen(ProtokollArt.Geloescht, []));
    }

    [Theory]
    [InlineData("DE02 1203 0000 0000 2020 51", "DE…2051")]
    [InlineData("DE02120300000000202051", "DE…2051")]
    [InlineData("", "")]
    public void Iban_wird_maskiert(string iban, string erwartet) => Assert.Equal(erwartet, ProtokollRegeln.IbanMaskieren(iban));

    [Fact]
    public void Werte_werden_deutsch_und_in_Vereinszeit_formatiert()
    {
        Assert.Equal("ja", ProtokollRegeln.Formatieren(true, Berlin));
        Assert.Equal("12,5", ProtokollRegeln.Formatieren(12.5m, Berlin));
        Assert.Equal("01.05.2027", ProtokollRegeln.Formatieren(new DateOnly(2027, 5, 1), Berlin));
        Assert.Equal("01.05.2027 14:00", ProtokollRegeln.Formatieren(new DateTimeOffset(2027, 5, 1, 12, 0, 0, TimeSpan.Zero), Berlin));
        Assert.Equal("a, b", ProtokollRegeln.Formatieren(new List<string> { "a", "b" }, Berlin));
        Assert.Null(ProtokollRegeln.Formatieren(null, Berlin));
    }

    [Fact]
    public void Lange_Werte_werden_gekuerzt()
    {
        var lang = new string('x', 600);
        Assert.Equal(ProtokollRegeln.MaxWert + 2, ProtokollRegeln.Kuerzen(lang)!.Length);
    }

    [Fact]
    public void Zaehlung_beginnt_nach_letzter_Anmeldung_oder_Sperre()
    {
        var jetzt = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
        Assert.Equal(jetzt.AddMinutes(-60), ProtokollRegeln.ZaehlenAb(jetzt, 60));
        Assert.Equal(jetzt.AddMinutes(-60), ProtokollRegeln.ZaehlenAb(jetzt, 60, jetzt.AddHours(-3)));
        Assert.Equal(jetzt.AddMinutes(-10), ProtokollRegeln.ZaehlenAb(jetzt, 60, null, jetzt.AddMinutes(-10)));
    }

    [Fact]
    public void Bearbeiter_wird_fuer_Mitglieder_anonymisiert()
    {
        var ich = Guid.NewGuid();
        Assert.Equal("Sie", ProtokollRegeln.Anonymisieren(ich, "Admin", ich));
        Assert.Equal("Geschäftsstelle", ProtokollRegeln.Anonymisieren(Guid.NewGuid(), "Geschäftsstelle, Kassenwart", ich));
        Assert.Equal("Verein", ProtokollRegeln.Anonymisieren(Guid.NewGuid(), "", ich));
        Assert.Equal("System", ProtokollRegeln.Anonymisieren(null, "", ich));
    }

    [Fact]
    public void Platzhalter_werden_ersetzt_unbekannte_bleiben()
    {
        var text = ProtokollRegeln.PlatzhalterErsetzen("{{verein.name}} – {{ frist.anmeldungen }} – {{unbekannt}}",
            new Dictionary<string, string> { ["verein.name"] = "SV Weser", ["frist.anmeldungen"] = "90 Tage" });
        Assert.Equal("SV Weser – 90 Tage – {{unbekannt}}", text);
    }

    [Theory]
    [InlineData("MitgliedId", typeof(Mitglied))]
    [InlineData("EignerId", typeof(Mitglied))]
    [InlineData("PlatzId", typeof(Platz))]
    [InlineData("ErstelltVon", typeof(Konto))]
    [InlineData("SerieId", null)]
    [InlineData("Name", null)]
    public void Verweise_nach_Namenskonvention(string feld, Type? erwartet) => Assert.Equal(erwartet, ProtokollRegistry.Verweis(feld));

    [Fact]
    public void Feldnamen_sind_lesbar()
    {
        Assert.Equal("E-Mail", ProtokollRegistry.Feldname("Email"));
        Assert.Equal("Beitragsgruppe", ProtokollRegistry.Feldname("BeitragsgruppeId"));
        Assert.Equal("Nachname", ProtokollRegistry.Feldname("Nachname"));
    }

    [Fact]
    public void Bezeichnung_nutzt_Verweise()
    {
        var mitglied = Guid.NewGuid();
        var z = new GruppenZugehoerigkeit { MitgliedId = mitglied, GruppeId = Guid.NewGuid() };
        var info = ProtokollRegistry.Typen[typeof(GruppenZugehoerigkeit)];
        var name = info.Bezeichnung!(z, (t, id) => t == typeof(Mitglied) ? "1042 Max Muster" : "Jugend", Berlin);
        Assert.Equal("1042 Max Muster in Jugend", name);
        Assert.Equal((typeof(Mitglied), (Guid?)mitglied), info.Bezug!(z));
    }

    [Fact]
    public void Geheime_und_technische_Daten_sind_ausgenommen()
    {
        Assert.Contains("PasswordHash", ProtokollRegistry.Geheim);
        Assert.Contains(typeof(AuthToken), ProtokollRegistry.Ausgenommen);
        Assert.Contains(typeof(ProtokollEintrag), ProtokollRegistry.Ausgenommen);
        Assert.Contains(nameof(Konto.ZuletztAktiv), ProtokollRegistry.Typen[typeof(Konto)].Ignorieren);
    }
}
