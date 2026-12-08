using Microsoft.EntityFrameworkCore;
using Verein.Api.Auth;
using Verein.Core.Chat;
using Verein.Core.Events;
using Verein.Core.Mitglieder;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Seed;

/// <summary>
/// Demodaten für den PoC: Rollen, Gruppen, 300 Mitglieder, Demo-Konten, Termine und Chat. Läuft nur, wenn
/// <c>App:DemoDaten</c> an ist und noch keine Mitglieder existieren. Alle Demo-Konten haben dasselbe Kennwort.
/// </summary>
public static partial class DemoDaten
{
    public const string Kennwort = "Demo-Verein-2026";

    private static readonly string[] Vornamen =
    [
        "Anna", "Ben", "Clara", "David", "Emma", "Felix", "Greta", "Hannes", "Ida", "Jonas", "Klara", "Lukas", "Mia", "Niklas",
        "Ole", "Paula", "Quentin", "Rieke", "Sönke", "Tjark", "Ulla", "Volker", "Wiebke", "Yannik", "Zoe", "Birgit", "Claus",
        "Dörte", "Erik", "Frauke", "Gerd", "Heike", "Inge", "Jan", "Karin", "Lars", "Meike", "Nils", "Okke", "Petra", "Rainer",
        "Silke", "Thomas", "Ute", "Wolfgang", "Antje", "Bernd", "Christiane", "Dirk", "Elke", "Frank", "Gesa", "Hauke", "Jens",
    ];

    private static readonly string[] Nachnamen =
    [
        "Albers", "Bruns", "Claassen", "Diekmann", "Eilers", "Fischer", "Gerdes", "Hinrichs", "Janssen", "Kruse", "Lüdemann",
        "Meyer", "Nordmann", "Oltmanns", "Peters", "Rademacher", "Schütte", "Tammen", "Ulrichs", "Vogt", "Wilkens", "Ahlers",
        "Behrens", "Cordes", "Dählmann", "Ehlers", "Frerichs", "Gröning", "Harms", "Iken", "Jürgens", "Köhler", "Lange",
        "Müller", "Niemann", "Ottens", "Prigge", "Renken", "Sander", "Thiele", "Warnken", "Wessels", "Zimmermann", "Bödeker",
    ];

    private static readonly string[] Orte = ["Bremen", "Bremen", "Bremen", "Delmenhorst", "Achim", "Lilienthal", "Stuhr", "Weyhe", "Oyten"];

    private static readonly string[] Strassen = ["Am Deich", "Weserstraße", "Hafenweg", "Lange Reihe", "Kirchweg", "Uferstraße", "Werderstraße"];

    public static async Task SeedAsync(IServiceProvider services, TimeZoneInfo zone, ILogger logger, CancellationToken ct)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VereinDbContext>();
        if (await db.Mitglieder.AnyAsync(ct))
        {
            return;
        }

        LogStart(logger);
        var rnd = new Random(42);
        var heute = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone).DateTime);
        var hash = AuthService.HashPassword(Kennwort);

        // Rollen
        var admin = new Rolle { Name = "Admin", Rechte = [.. Rechte.Alle] };
        var vorstand = new Rolle { Name = "Vorstand", Rechte = [Rechte.MitgliederLesen, Rechte.MitgliederBearbeiten, Rechte.EventsBearbeiten, Rechte.ChatModerieren] };
        var trainer = new Rolle { Name = "Trainingsleiter", Rechte = [Rechte.MitgliederLesen, Rechte.EventsBearbeiten] };
        var mitgliedRolle = new Rolle { Name = "Mitglied", Rechte = [Rechte.HafenLesen] };
        db.Rollen.AddRange(admin, vorstand, trainer, mitgliedRolle);

        // Gruppen
        var gruppen = new[]
        {
            new Gruppe { Name = "Vorstand", Beschreibung = "Geschäftsführender und erweiterter Vorstand" },
            new Gruppe { Name = "Jugend", Beschreibung = "Jugendabteilung (Opti, 420er)" },
            new Gruppe { Name = "Regatta", Beschreibung = "Regattasegler und Mittwochsregatta" },
            new Gruppe { Name = "Fahrtensegler", Beschreibung = "Törns auf Weser, Nord- und Ostsee" },
            new Gruppe { Name = "Hafen", Beschreibung = "Liegeplatzinhaber und Hafenteam" },
            new Gruppe { Name = "Jollen", Beschreibung = "Jollensegler" },
        };
        db.Gruppen.AddRange(gruppen);
        Gruppe G(string name) => gruppen.First(g => g.Name == name);

        // Mitglieder
        var mitglieder = new List<Mitglied>();
        for (var i = 0; i < 300; i++)
        {
            var vorname = Vornamen[rnd.Next(Vornamen.Length)];
            var nachname = Nachnamen[rnd.Next(Nachnamen.Length)];
            var geburt = heute.AddYears(-rnd.Next(8, 85)).AddDays(-rnd.Next(365));
            var eintritt = heute.AddYears(-rnd.Next(0, 40)).AddDays(-rnd.Next(365));
            if (eintritt < geburt.AddYears(6))
            {
                eintritt = geburt.AddYears(6);
            }

            var m = new Mitglied
            {
                Mitgliedsnummer = 1001 + i,
                Vorname = vorname,
                Nachname = nachname,
                Geburtsdatum = geburt,
                Strasse = $"{Strassen[rnd.Next(Strassen.Length)]} {rnd.Next(1, 120)}",
                Plz = $"28{rnd.Next(100, 999)}",
                Ort = Orte[rnd.Next(Orte.Length)],
                Email = $"{Ascii(vorname)}.{Ascii(nachname)}{i}@example.org",
                Telefon = $"0421 {rnd.Next(100000, 999999)}",
                Eintritt = eintritt,
                Austritt = rnd.Next(12) == 0 ? heute.AddDays(-rnd.Next(30, 1500)) : null,
            };
            var alter = heute.Year - geburt.Year;
            if (alter < 18)
            {
                m.Gruppen.Add(new GruppenZugehoerigkeit { MitgliedId = m.Id, GruppeId = G("Jugend").Id });
            }

            foreach (var (name, chance) in new[] { ("Regatta", 6), ("Fahrtensegler", 4), ("Hafen", 3), ("Jollen", 7) })
            {
                if (alter >= 16 && rnd.Next(chance) == 0)
                {
                    m.Gruppen.Add(new GruppenZugehoerigkeit { MitgliedId = m.Id, GruppeId = G(name).Id });
                }
            }

            mitglieder.Add(m);
        }

        db.Mitglieder.AddRange(mitglieder);

        // Demo-Konten (fest) und weitere Konten für aktive Erwachsene, damit Chat und Anmeldungen belebt sind.
        Konto KontoFuer(Mitglied m, string email, params Rolle[] rollen)
        {
            var k = new Konto { Email = email, Name = m.AnzeigeName, PasswordHash = hash };
            k.Rollen.AddRange(rollen.Select(r => new KontoRolle { KontoId = k.Id, RolleId = r.Id }));
            m.KontoId = k.Id;
            m.Austritt = null;
            db.Konten.Add(k);
            return k;
        }

        void InGruppe(Mitglied m, string gruppe)
        {
            if (m.Gruppen.All(z => z.GruppeId != G(gruppe).Id))
            {
                m.Gruppen.Add(new GruppenZugehoerigkeit { MitgliedId = m.Id, GruppeId = G(gruppe).Id });
            }
        }

        var erwachsene = mitglieder.Where(m => m.Austritt is null && heute.Year - m.Geburtsdatum!.Value.Year >= 25).ToList();
        var kAdmin = KontoFuer(erwachsene[0], "admin@verein.local", admin);
        var kVorstand = KontoFuer(erwachsene[1], "vorstand@verein.local", vorstand);
        var kTrainer = KontoFuer(erwachsene[2], "trainer@verein.local", trainer);
        var kMitglied = KontoFuer(erwachsene[3], "mitglied@verein.local", mitgliedRolle);
        InGruppe(erwachsene[0], "Vorstand");
        InGruppe(erwachsene[1], "Vorstand");
        InGruppe(erwachsene[2], "Jugend");
        InGruppe(erwachsene[2], "Regatta");
        InGruppe(erwachsene[3], "Regatta");
        InGruppe(erwachsene[3], "Hafen");

        var weitere = erwachsene.Skip(4).Take(40).Select(m => KontoFuer(m, m.Email, mitgliedRolle)).ToList();
        var alleKonten = new List<Konto> { kAdmin, kVorstand, kTrainer, kMitglied };
        alleKonten.AddRange(weitere);

        // Termine
        DateTimeOffset Zeit(DateOnly tag, int stunde, int minute = 0)
        {
            var lokal = tag.ToDateTime(new TimeOnly(stunde, minute));
            return new DateTimeOffset(lokal, zone.GetUtcOffset(lokal));
        }

        DateOnly Naechster(DayOfWeek tag, int abWochen = 0)
        {
            var d = heute.AddDays(7 * abWochen);
            while (d.DayOfWeek != tag)
            {
                d = d.AddDays(1);
            }

            return d;
        }

        var termine = new List<Termin>();

        void Serie(string titel, string kategorie, DateOnly start, int stunde, int minute, TimeSpan dauer, int wochen, int anzahlWochen,
            Gruppe? gruppe, int? limit, string ort, string beschreibung)
        {
            var beginn = Zeit(start, stunde, minute);
            var serieId = Guid.CreateVersion7();
            foreach (var (b, e) in SerienTermine.Woechentlich(beginn, beginn + dauer, wochen, start.AddDays(7 * anzahlWochen), zone))
            {
                termine.Add(new Termin
                {
                    Titel = titel, Kategorie = kategorie, Beginn = b, Ende = e, SerieId = serieId, Ort = ort, Beschreibung = beschreibung,
                    Sichtbarkeit = gruppe is null ? Sichtbarkeit.Mitglieder : Sichtbarkeit.Gruppe, GruppeId = gruppe?.Id,
                    AnmeldungMoeglich = true, Teilnehmerlimit = limit, ErstelltVon = kTrainer.Id,
                });
            }
        }

        Serie("Mittwochsregatta / Training", "Regatta", Naechster(DayOfWeek.Wednesday, -4), 18, 0, TimeSpan.FromHours(2.5), 1, 16,
            G("Regatta"), 12, "Vereinssteg", "Training auf der Weser, anschließend Nachbesprechung im Clubhaus.");
        Serie("Jugendtraining", "Jugend", Naechster(DayOfWeek.Saturday, -2), 10, 0, TimeSpan.FromHours(3), 1, 14,
            G("Jugend"), 16, "Jollenwiese", "Opti und 420er. Bitte Schwimmweste mitbringen.");
        Serie("Stammtisch", "Geselliges", Naechster(DayOfWeek.Friday, 0), 19, 30, TimeSpan.FromHours(3), 4, 20,
            null, null, "Clubhaus", "Offener Stammtisch für alle Mitglieder.");

        void Einzel(string titel, string kategorie, DateTimeOffset beginn, DateTimeOffset ende, bool anmeldung, int? limit, string ort,
            string beschreibung, DateTimeOffset? schluss = null, bool ganztags = false, Gruppe? gruppe = null)
        {
            termine.Add(new Termin
            {
                Titel = titel, Kategorie = kategorie, Beginn = beginn, Ende = ende, Ganztags = ganztags, AnmeldungMoeglich = anmeldung,
                Teilnehmerlimit = limit, Anmeldeschluss = schluss, Ort = ort, Beschreibung = beschreibung, ErstelltVon = kVorstand.Id,
                Sichtbarkeit = gruppe is null ? Sichtbarkeit.Mitglieder : Sichtbarkeit.Gruppe, GruppeId = gruppe?.Id,
            });
        }

        var weihnacht = Naechster(DayOfWeek.Saturday, 1);
        Einzel("Weihnachtsfeier", "Geselliges", Zeit(weihnacht, 18), Zeit(weihnacht, 23, 30), true, 60, "Clubhaus",
            "Gemeinsames Essen und Jahresrückblick. Bitte bis Mittwoch anmelden.", Zeit(weihnacht.AddDays(-3), 23, 59));
        var jhv = Naechster(DayOfWeek.Friday, 9);
        Einzel("Jahreshauptversammlung", "Verein", Zeit(jhv, 19), Zeit(jhv, 22), false, null, "Clubhaus",
            "Tagesordnung folgt mit der Einladung.");
        var arbeit = Naechster(DayOfWeek.Saturday, 14);
        Einzel("Arbeitsdienst Frühjahr", "Arbeitsdienst", Zeit(arbeit, 9), Zeit(arbeit, 15), true, 25, "Hafen",
            "Stege, Slipanlage und Clubhaus für die Saison vorbereiten. Werkzeug ist vorhanden.");
        var kran = Naechster(DayOfWeek.Saturday, 17);
        Einzel("Krantag (Einkranen)", "Hafen", Zeit(kran, 0), Zeit(kran.AddDays(1), 0), true, 30, "Kran", "Zeitfenster folgen.",
            ganztags: true, gruppe: G("Hafen"));
        var vorstandssitzung = Naechster(DayOfWeek.Tuesday, 2);
        Einzel("Vorstandssitzung", "Verein", Zeit(vorstandssitzung, 19, 30), Zeit(vorstandssitzung, 21, 30), false, null, "Clubhaus",
            "Nur für den Vorstand.", gruppe: G("Vorstand"));
        db.Termine.AddRange(termine);

        // Anmeldungen: zufällig, die Weihnachtsfeier gut gefüllt.
        foreach (var t in termine.Where(t => t.AnmeldungMoeglich))
        {
            var max = t.Titel == "Weihnachtsfeier" ? 35 : 9;
            foreach (var k in weitere.OrderBy(_ => rnd.Next()).Take(rnd.Next(2, max)))
            {
                db.Anmeldungen.Add(new Anmeldung { TerminId = t.Id, KontoId = k.Id, Zeitpunkt = t.Beginn.AddDays(-rnd.Next(2, 20)) });
            }
        }

        // Chat: Vereinskanal mit ein paar Nachrichten.
        var allgemein = new Kanal { Art = KanalArt.Verein, Name = "Allgemein" };
        db.Kanaele.Add(allgemein);
        var regatta = new Kanal { Art = KanalArt.Gruppe, Name = "Regatta", BezugId = G("Regatta").Id };
        db.Kanaele.Add(regatta);

        var zeit = DateTimeOffset.UtcNow.AddDays(-3);
        void Schreiben(Kanal kanal, Konto von, string text)
        {
            zeit = zeit.AddMinutes(rnd.Next(20, 400));
            db.Nachrichten.Add(new Nachricht { Id = Guid.CreateVersion7(zeit), KanalId = kanal.Id, KontoId = von.Id, Text = text, Erstellt = zeit });
        }

        Schreiben(allgemein, kVorstand, "Moin zusammen! Das ist der neue Vereins-Chat – hier landen künftig alle Infos für den ganzen Verein.");
        Schreiben(allgemein, weitere[0], "Super, endlich nicht mehr fünf WhatsApp-Gruppen 👍");
        Schreiben(allgemein, weitere[1], "Weiß jemand, ob das Clubhaus am Wochenende offen ist?");
        Schreiben(allgemein, kVorstand, "Samstag ab 14 Uhr, Sonntag geschlossen.");
        Schreiben(allgemein, kAdmin, "Denkt bitte an die Anmeldung zur Weihnachtsfeier – Anmeldeschluss ist Mittwoch.");
        Schreiben(regatta, kTrainer, "Mittwoch Training wie gewohnt, Treffen 17:45 am Steg.");
        Schreiben(regatta, kMitglied, "Bin dabei. Bringt jemand die Startbojen mit?");
        Schreiben(regatta, kTrainer, "Liegen schon im Motorboot.");

        await db.SaveChangesAsync(ct);
        LogFertig(logger, mitglieder.Count, alleKonten.Count, termine.Count, Kennwort);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Spiele Demodaten ein …")]
    private static partial void LogStart(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Demodaten: {Mitglieder} Mitglieder, {Konten} Konten, {Termine} Termine. Kennwort für alle Demo-Konten: {Kennwort}")]
    private static partial void LogFertig(ILogger logger, int mitglieder, int konten, int termine, string kennwort);

    private static string Ascii(string s) => s.ToLowerInvariant()
        .Replace("ä", "ae", StringComparison.Ordinal).Replace("ö", "oe", StringComparison.Ordinal)
        .Replace("ü", "ue", StringComparison.Ordinal).Replace("ß", "ss", StringComparison.Ordinal);
}
