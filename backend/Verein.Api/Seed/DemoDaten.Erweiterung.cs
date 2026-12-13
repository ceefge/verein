using Microsoft.EntityFrameworkCore;
using Verein.Api.Auth;
using Verein.Api.Beitraege;
using Verein.Api.Mitglieder;
using Verein.Core.Arbeitsdienst;
using Verein.Core.Finanzen;
using Verein.Core.Hafen;
using Verein.Core.Mitglieder;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Seed;

/// <summary>
/// Demodaten für Historie, Beitragsgruppen, Arbeitsstunden, Hafen und Beiträge. Läuft einmal, sobald es noch keine
/// Beitragsgruppen gibt – auch auf einer Datenbank, die schon die Grunddaten (Mitglieder, Termine, Chat) hat.
/// </summary>
public static partial class DemoDaten
{
    private static readonly string[] Bootsnamen =
    [
        "Möwe", "Seeschwalbe", "Albatros", "Wellenreiter", "Kehrwieder", "Lütte Deern", "Blauer Peter", "Windspiel", "Butt",
        "Klabautermann", "Nordlicht", "Weserperle", "Störtebeker", "Sturmvogel", "Hanseat", "Ebbe", "Flut", "Seestern",
        "Meerjungfrau", "Austernfischer", "Kormoran", "Brise", "Passat", "Smutje", "Moin", "Tide", "Pütt", "Kiek ut",
        "Fortuna", "Odin", "Freya", "Sirius", "Polaris", "Atlantis", "Seebär", "Wattwurm", "Krabbe", "Lotse",
    ];

    private sealed record Bootstyp(string Typ, decimal Laenge, decimal Breite, decimal Tiefgang, bool Kiel, int Gewicht);

    private static readonly Bootstyp[] Bootstypen =
    [
        new("Dehler 31", 9.60m, 3.20m, 1.70m, true, 4300),
        new("Hallberg-Rassy 34", 10.40m, 3.40m, 1.80m, true, 6400),
        new("Bavaria 32", 9.90m, 3.40m, 1.65m, true, 4800),
        new("Nordisches Folkeboot", 7.64m, 2.20m, 1.20m, true, 1930),
        new("Hiddensee", 7.95m, 2.40m, 1.30m, true, 2300),
        new("Varianta 65", 6.50m, 2.30m, 1.10m, true, 1500),
        new("Sun Odyssey 36i", 10.90m, 3.60m, 1.90m, true, 6100),
        new("Linssen Classic 29", 9.00m, 3.20m, 1.00m, true, 6500),
        new("Jollenkreuzer 20er", 6.50m, 2.00m, 0.30m, false, 600),
        new("Waarschip 570", 5.70m, 2.50m, 1.10m, true, 700),
        new("Sprinta Sport", 7.00m, 2.50m, 1.40m, true, 1300),
        new("X-99", 9.96m, 3.00m, 1.85m, true, 3000),
        new("Motorboot Marex 21", 6.40m, 2.40m, 0.60m, false, 1400),
    ];

    private static readonly string[] Taetigkeiten =
    [
        "Steg ausbessern", "Slipanlage reinigen", "Clubhaus streichen", "Rasen mähen und Hecke schneiden", "Kranvorbereitung",
        "Bojen auslegen", "Winterlager aufräumen", "Jollen reparieren", "Küchendienst Sommerfest", "Regatta-Startschiff",
        "Elektrik Steganlage prüfen", "Arbeitsdienst Frühjahr", "Arbeitsdienst Herbst",
    ];

    private static readonly string[] Notizen =
    [
        "Möchte sich im Hafenteam engagieren.", "Interesse am Jugendtraining als Helfer.", "Hat Fragen zur Beitragsermäßigung gestellt.",
        "Bittet um Zusendung der Satzung.", "Bietet Hilfe bei der Elektrik im Clubhaus an.", "Adresse wird nach Umzug geändert.",
    ];

    private static readonly string[] Kontakte =
    [
        "Telefonat: Rückfrage zur Rechnung Liegeplatz.", "E-Mail: Anfrage zum Winterlagerplatz.", "Gespräch beim Stammtisch: Interesse am Vorstand.",
        "Telefonat: Bootsverkauf angekündigt.", "E-Mail: Bescheinigung für Arbeitgeber gewünscht.",
    ];

    public static async Task SeedErweiterungAsync(IServiceProvider services, TimeZoneInfo zone, ILogger logger, CancellationToken ct)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VereinDbContext>();
        if (!await db.Mitglieder.AnyAsync(ct) || await db.Beitragsgruppen.AnyAsync(ct))
        {
            return;
        }

        LogErweiterung(logger);
        var rnd = new Random(7);
        var jetzt = DateTimeOffset.UtcNow;
        var heute = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(jetzt, zone).DateTime);
        DateTimeOffset Zeitpunkt(DateOnly d) => new(d.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero);

        // Rollen: neue Rechte verteilen, Hafenwart und Kassenwart dazu.
        var rollen = await db.Rollen.ToListAsync(ct);
        foreach (var r in rollen)
        {
            r.Rechte = r.Name switch
            {
                "Admin" => [.. Rechte.Alle],
                "Vorstand" => [Rechte.MitgliederLesen, Rechte.MitgliederBearbeiten, Rechte.GruppenBearbeiten, Rechte.EventsBearbeiten,
                    Rechte.ChatModerieren, Rechte.BeitraegeLesen, Rechte.ArbeitsstundenBestaetigen, Rechte.HafenLesen, Rechte.BooteLesen],
                _ => r.Rechte,
            };
        }

        var hafenwart = new Rolle { Name = "Hafenwart", Rechte = [Rechte.MitgliederLesen, Rechte.HafenLesen, Rechte.HafenBearbeiten, Rechte.BooteLesen,
            Rechte.BooteBearbeiten, Rechte.ArbeitsstundenBestaetigen] };
        db.Rollen.Add(hafenwart);
        // Den Kassenwart legt die Migration „Kassenbuch“ schon an (mit den Kassenbuch-Rechten) – dann ergänzen statt doppelt anlegen.
        string[] kassenRechte = [Rechte.MitgliederLesen, Rechte.BeitraegeLesen, Rechte.BeitraegeBearbeiten, Rechte.KassenbuchLesen, Rechte.KassenbuchBearbeiten];
        var kassenwart = rollen.FirstOrDefault(r => r.Name == Rechte.RolleKassenwart);
        if (kassenwart is null)
        {
            kassenwart = new Rolle { Name = Rechte.RolleKassenwart, Rechte = [.. kassenRechte] };
            db.Rollen.Add(kassenwart);
        }
        else
        {
            kassenwart.Rechte = [.. kassenwart.Rechte.Union(kassenRechte)];
        }
        var kVorstand = await db.Konten.FirstAsync(k => k.Email == "vorstand@verein.local", ct);

        var mitglieder = await db.Mitglieder.Include(m => m.Gruppen).ThenInclude(z => z.Gruppe).OrderBy(m => m.Mitgliedsnummer).ToListAsync(ct);
        int Alter(Mitglied m) => m.Geburtsdatum is { } g ? heute.Year - g.Year : 40;
        var aktiveErwachsene = mitglieder.Where(m => m.Austritt is null && Alter(m) >= 25).ToList();

        var hash = AuthService.HashPassword(Kennwort);
        void Konto(Mitglied m, string email, Rolle rolle)
        {
            var k = new Konto { Email = email, Name = m.AnzeigeName, PasswordHash = hash };
            k.Rollen.Add(new KontoRolle { KontoId = k.Id, RolleId = rolle.Id });
            db.Konten.Add(k);
            m.KontoId = k.Id;
        }

        var ohneKonto = aktiveErwachsene.Where(m => m.KontoId is null).ToList();
        Konto(ohneKonto[0], "hafenwart@verein.local", hafenwart);
        Konto(ohneKonto[1], "kasse@verein.local", kassenwart);
        var hafenGruppe = await db.Gruppen.FirstAsync(g => g.Name == "Hafen", ct);
        if (ohneKonto[0].Gruppen.All(z => z.GruppeId != hafenGruppe.Id))
        {
            ohneKonto[0].Gruppen.Add(new GruppenZugehoerigkeit { MitgliedId = ohneKonto[0].Id, GruppeId = hafenGruppe.Id, Gruppe = hafenGruppe });
        }

        // Beitragsgruppen
        var erwachsene = new Beitragsgruppe { Name = "Erwachsene", Jahresbeitrag = 240m, Sollstunden = 10m, Stundensatz = 25m };
        var familie = new Beitragsgruppe { Name = "Familie (Partner)", Jahresbeitrag = 150m, Sollstunden = 10m, Stundensatz = 25m };
        var jugend = new Beitragsgruppe { Name = "Jugend", Jahresbeitrag = 90m };
        var senioren = new Beitragsgruppe { Name = "Senioren (ab 70)", Jahresbeitrag = 150m };
        var passiv = new Beitragsgruppe { Name = "Passiv", Jahresbeitrag = 72m };
        var ehren = new Beitragsgruppe { Name = "Ehrenmitglied" };
        db.Beitragsgruppen.AddRange(erwachsene, familie, jugend, senioren, passiv, ehren);
        var gruppeVon = new Dictionary<Guid, Beitragsgruppe>();
        foreach (var m in mitglieder)
        {
            var alter = Alter(m);
            var x = rnd.Next(100);
            var g = alter < 18 ? jugend
                : alter >= 70 ? senioren
                : x < 70 ? erwachsene
                : x < 82 ? familie
                : x < 97 || heute.Year - m.Eintritt.Year < 25 ? passiv
                : ehren;
            if (m.KontoId is not null && g == passiv)
            {
                g = erwachsene;
            }

            m.BeitragsgruppeId = g.Id;
            gruppeVon[m.Id] = g;
        }

        // Historie: Eintritt, Austritt, Gruppen, ein paar Notizen und Kontakte.
        foreach (var m in mitglieder)
        {
            void E(DateOnly d, EreignisArt art, string text, Guid? von = null) =>
                db.Ereignisse.Add(new MitgliedEreignis { MitgliedId = m.Id, Datum = d, Art = art, Text = text, ErstelltVon = von, Erstellt = Zeitpunkt(d) });

            E(m.Eintritt, EreignisArt.Eintritt, "Eintritt in den Verein.");
            E(m.Eintritt, EreignisArt.Aenderung, $"Beitragsgruppe: {gruppeVon[m.Id].Name}.");
            foreach (var z in m.Gruppen)
            {
                var tage = Math.Max(1, heute.DayNumber - m.Eintritt.DayNumber);
                E(m.Eintritt.AddDays(rnd.Next(tage)), EreignisArt.GruppeBeigetreten, $"Gruppe „{z.Gruppe!.Name}“ beigetreten.");
            }

            if (m.Austritt is { } aus)
            {
                E(aus, EreignisArt.Austritt, rnd.Next(3) == 0 ? "Austritt aus dem Verein (Umzug)." : "Austritt aus dem Verein.");
            }

            if (rnd.Next(8) == 0)
            {
                E(heute.AddDays(-rnd.Next(10, 700)), EreignisArt.Notiz, Notizen[rnd.Next(Notizen.Length)], kVorstand.Id);
            }

            if (rnd.Next(10) == 0)
            {
                E(heute.AddDays(-rnd.Next(5, 400)), EreignisArt.Kontakt, Kontakte[rnd.Next(Kontakte.Length)], kVorstand.Id);
            }
        }

        // Arbeitsstunden: drei Jahre, damit der Beitragslauf den Ersatz für das Vorjahr berechnen kann.
        var pflichtige = mitglieder.Where(m => gruppeVon[m.Id].Sollstunden > 0).ToList();
        var einsaetze = 0;
        for (var jahr = heute.Year - 2; jahr <= heute.Year; jahr++)
        {
            foreach (var m in pflichtige.Where(m => m.IstAktiv(new DateOnly(jahr, 6, 30))))
            {
                var x = rnd.Next(100);
                var ziel = x < 55 ? 10m + rnd.Next(0, 3) * 2 : x < 85 ? rnd.Next(2, 9) : 0m;
                var summe = 0m;
                while (summe < ziel)
                {
                    var tag = Samstag(new DateOnly(jahr, rnd.Next(2) == 0 ? rnd.Next(3, 6) : rnd.Next(9, 11), rnd.Next(1, 28)));
                    if (tag > heute)
                    {
                        tag = Samstag(heute.AddDays(-rnd.Next(7, 60)));
                    }

                    var stunden = Math.Min(ziel - summe, rnd.Next(2, 7));
                    summe += stunden;
                    var offen = tag > heute.AddDays(-45) && rnd.Next(3) == 0;
                    db.Arbeitseinsaetze.Add(new Arbeitseinsatz
                    {
                        MitgliedId = m.Id, Datum = tag, Stunden = stunden, Taetigkeit = Taetigkeiten[rnd.Next(Taetigkeiten.Length)],
                        Status = offen ? EinsatzStatus.Erfasst : EinsatzStatus.Bestaetigt, ErfasstVon = m.KontoId ?? kVorstand.Id,
                        GeprueftVon = offen ? null : kVorstand.Id, GeprueftAm = offen ? null : Zeitpunkt(tag.AddDays(3)),
                    });
                    einsaetze++;
                    if (!offen)
                    {
                        db.Ereignisse.Add(new MitgliedEreignis
                        {
                            MitgliedId = m.Id, Datum = tag, Art = EreignisArt.Arbeitsstunden, ErstelltVon = kVorstand.Id, Erstellt = Zeitpunkt(tag.AddDays(3)),
                            Text = $"{stunden:0.##} Arbeitsstunden bestätigt.",
                        });
                    }
                }
            }
        }

        // Hafen: Stege und Winterlager mit Plätzen.
        var plaetze = new List<Platz>();
        Bereich Bereich(string name, Anlage anlage, int sort, int anzahl, Func<int, Platz> platz)
        {
            var b = new Bereich { Name = name, Anlage = anlage, Sortierung = sort };
            db.Bereiche.Add(b);
            for (var i = 1; i <= anzahl; i++)
            {
                var p = platz(i);
                p.BereichId = b.Id;
                p.Bereich = b;
                p.Sortierung = i;
                plaetze.Add(p);
            }

            return b;
        }

        Bereich("Oststeg", Anlage.Hafen, 1, 28, i => new Platz
        {
            Nummer = i.ToString(System.Globalization.CultureInfo.InvariantCulture), Platzart = Platzart.Ausleger,
            MaxLaenge = 8m + (i % 5), MaxBreite = 3.2m + (i % 3) * 0.2m, Wassertiefe = 2.0m + (i % 4) * 0.2m, Strom = true, Wasser = i % 2 == 0,
        });
        Bereich("Weststeg", Anlage.Hafen, 2, 22, i => new Platz
        {
            Nummer = (100 + i).ToString(System.Globalization.CultureInfo.InvariantCulture), Platzart = Platzart.Fingersteg,
            MaxLaenge = 9m + (i % 6), MaxBreite = 3.4m + (i % 3) * 0.3m, Wassertiefe = 2.4m + (i % 3) * 0.2m, Strom = true, Wasser = true,
            Gesperrt = i == 17, Bemerkung = i == 17 ? "Fingersteg defekt, Reparatur im Frühjahr." : "",
        });
        Bereich("Nordsteg", Anlage.Hafen, 3, 14, i => new Platz
        {
            Nummer = (200 + i).ToString(System.Globalization.CultureInfo.InvariantCulture), Platzart = Platzart.Laengsseits,
            MaxLaenge = 6m + (i % 4), MaxBreite = 2.6m, Wassertiefe = i <= 6 ? 0.9m : 1.6m, FaelltTrocken = i <= 6,
        });
        Bereich("Jollensteg", Anlage.Hafen, 4, 10, i => new Platz
        {
            Nummer = $"J{i}", Platzart = Platzart.Laengsseits, MaxLaenge = 6.5m, MaxBreite = 2.6m, Wassertiefe = 0.8m, FaelltTrocken = true,
        });
        Bereich("Halle", Anlage.Winterlager, 5, 16, i => new Platz
        {
            Nummer = $"H{i}", Platzart = Platzart.Halle, MaxLaenge = i <= 8 ? 10.5m : 12m, MaxBreite = 3.8m, Strom = true,
        });
        Bereich("Freifläche", Anlage.Winterlager, 6, 30, i => new Platz
        {
            Nummer = $"F{i}", Platzart = Platzart.Freiflaeche, MaxLaenge = 12m, MaxBreite = 4.5m,
        });
        db.Plaetze.AddRange(plaetze);

        // Boote: Hafengruppe zuerst, dann weitere aktive Erwachsene.
        var eigner = aktiveErwachsene.OrderByDescending(m => m.Gruppen.Any(z => z.GruppeId == hafenGruppe.Id)).ThenBy(_ => rnd.Next()).Take(92).ToList();
        var mitgliedDemo = await db.Konten.Where(k => k.Email == "mitglied@verein.local").Select(k => k.Id).FirstAsync(ct);
        var boote = new List<Boot>();
        foreach (var m in eigner)
        {
            var t = Bootstypen[rnd.Next(Bootstypen.Length)];
            if (m.KontoId == mitgliedDemo)
            {
                t = Bootstypen[0];
            }

            boote.Add(new Boot
            {
                Name = Bootsnamen[rnd.Next(Bootsnamen.Length)], Typ = t.Typ, EignerId = m.Id, Laenge = t.Laenge, Breite = t.Breite,
                Tiefgang = t.Tiefgang,
                Art = t.Typ.StartsWith("Motorboot", StringComparison.Ordinal) ? Bootsart.MotorGleiter : t.Typ.StartsWith("Linssen", StringComparison.Ordinal) ? Bootsart.MotorVerdraenger : t.Kiel ? Bootsart.SegelKiel : Bootsart.SegelSchwert,
                GewichtKg = t.Gewicht, Kennzeichen = rnd.Next(3) == 0 ? $"SVW {rnd.Next(100, 999)}" : "",
            });
        }

        db.Boote.AddRange(boote);
        var belegungen = new List<Belegung>();
        var anzahlBelegungen = 0;

        bool Vergeben(Boot boot, Anlage anlage, DateOnly von, DateOnly? bis, bool streng)
        {
            var kandidat = plaetze.Where(p => p.Bereich!.Anlage == anlage && !p.Gesperrt)
                .Select(p => (p, befunde: PlatzPruefung.Pruefe(p, boot, belegungen.Where(b => b.PlatzId == p.Id), von, bis)))
                .Where(x => streng ? x.befunde.Count == 0 : x.befunde.All(b => b.Schwere != Schwere.Fehler))
                .OrderBy(x => x.p.MaxLaenge).ThenBy(_ => rnd.Next()).Select(x => x.p).FirstOrDefault();
            if (kandidat is null)
            {
                return false;
            }

            var bl = new Belegung { PlatzId = kandidat.Id, BootId = boot.Id, Von = von, Bis = bis, Art = BelegungsArt.Saison, ErstelltVon = kVorstand.Id };
            belegungen.Add(bl);
            anzahlBelegungen++;
            var ort = anlage == Anlage.Hafen ? "Liegeplatz" : "Winterlagerplatz";
            var zeitraum = bis is { } b ? $"{Historie.Tag(von)}–{Historie.Tag(b)}" : $"ab {Historie.Tag(von)}";
            db.Ereignisse.Add(new MitgliedEreignis
            {
                MitgliedId = boot.EignerId!.Value, Datum = von, Art = EreignisArt.Liegeplatz, ErstelltVon = kVorstand.Id, Erstellt = Zeitpunkt(von.AddDays(-30)),
                Text = $"{ort} {kandidat.Bereich!.Name} {kandidat.Nummer} vergeben (Saison, {zeitraum}), Boot „{boot.Name}“.",
            });
            return true;
        }

        // Ein paar beendete Belegungen als Geschichte, dann die laufenden Dauerliegeplätze (etwa 10 % bleiben frei).
        foreach (var boot in boote.Take(6))
        {
            Vergeben(boot, Anlage.Hafen, new DateOnly(heute.Year - 6, 4, 1), new DateOnly(heute.Year - 3, 10, 31), streng: true);
        }

        var ohnePlatz = new List<Boot>();
        foreach (var boot in boote.Take(66))
        {
            if (!Vergeben(boot, Anlage.Hafen, new DateOnly(heute.Year - rnd.Next(0, 9), 4, 1), null, streng: true))
            {
                ohnePlatz.Add(boot);
            }
        }

        ohnePlatz.AddRange(boote.Skip(66));
        var winter = heute.Month >= 10 ? heute.Year : heute.Year - 1;
        foreach (var boot in boote.Where(b => b.Kiel).Take(42))
        {
            Vergeben(boot, Anlage.Winterlager, new DateOnly(winter - 1, 10, 15), new DateOnly(winter, 4, 15), streng: false);
            Vergeben(boot, Anlage.Winterlager, new DateOnly(winter, 10, 15), new DateOnly(winter + 1, 4, 15), streng: false);
        }

        db.Belegungen.AddRange(belegungen);

        // Warteliste: Bootseigner ohne Platz, dazu Mitglieder, die noch ein Boot suchen.
        var wartende = ohnePlatz.Take(8).Select(b => (m: b.EignerId!.Value, b.Laenge, b.Breite, b.Tiefgang))
            .Concat(aktiveErwachsene.Where(m => eigner.All(e => e.Id != m.Id)).Take(4).Select(m => (m: m.Id, Laenge: 9m, Breite: 3.2m, Tiefgang: 1.6m)))
            .ToList();
        foreach (var w in wartende)
        {
            var eingang = heute.AddDays(-rnd.Next(30, 1500));
            db.Warteliste.Add(new Wartelisteneintrag
            {
                MitgliedId = w.m, Anlage = Anlage.Hafen, Eingang = eingang, WunschLaenge = w.Laenge, WunschBreite = w.Breite, WunschTiefgang = w.Tiefgang,
                Status = WarteStatus.Wartend, Bemerkung = rnd.Next(3) == 0 ? "Bevorzugt Weststeg." : "",
            });
            db.Ereignisse.Add(new MitgliedEreignis
            {
                MitgliedId = w.m, Datum = eingang, Art = EreignisArt.Liegeplatz, Text = "Auf die Warteliste Liegeplatz aufgenommen.",
                ErstelltVon = kVorstand.Id, Erstellt = Zeitpunkt(eingang),
            });
        }

        await db.SaveChangesAsync(ct);

        // Beitragslauf Vorjahr und laufendes Jahr, danach Zahlungen (Vorjahr fast alles bezahlt).
        var lauf = scope.ServiceProvider.GetRequiredService<BeitragsLauf>();
        await lauf.AusfuehrenAsync(db, heute.Year - 1, speichern: true, von: null, jetzt, heute, ct);
        await lauf.AusfuehrenAsync(db, heute.Year, speichern: true, von: null, jetzt, heute, ct);
        await db.SaveChangesAsync(ct);

        var forderungen = await db.Sollbuchungen.ToListAsync(ct);
        foreach (var s in forderungen)
        {
            var x = rnd.Next(100);
            var vorjahr = s.Jahr < heute.Year;
            var betrag = vorjahr ? (x < 96 ? s.Betrag : 0) : x < 82 ? s.Betrag : x < 88 ? Math.Round(s.Betrag / 2, 2) : 0;
            if (betrag == 0)
            {
                continue;
            }

            var datum = s.Faellig.AddDays(rnd.Next(-20, 40));
            datum = datum > heute ? heute.AddDays(-rnd.Next(1, 20)) : datum;
            var quelle = rnd.Next(10) < 7 ? Zahlungsquelle.Lastschrift : rnd.Next(4) == 0 ? Zahlungsquelle.Bar : Zahlungsquelle.Ueberweisung;
            db.Zahlungen.Add(new Zahlung { SollbuchungId = s.Id, Betrag = betrag, Datum = datum, Quelle = quelle, ErfasstVon = kVorstand.Id });
            db.Ereignisse.Add(new MitgliedEreignis
            {
                MitgliedId = s.MitgliedId, Datum = datum, Art = EreignisArt.Zahlung, ErstelltVon = kVorstand.Id, Erstellt = Zeitpunkt(datum),
                Text = $"Zahlung {Historie.Euro(betrag)} ({quelle switch { Zahlungsquelle.Lastschrift => "Lastschrift", Zahlungsquelle.Bar => "bar", _ => "Überweisung" }}) auf „{s.Zweck}“"
                    + (betrag < s.Betrag ? $", offen noch {Historie.Euro(s.Betrag - betrag)}." : "."),
            });
        }

        await db.SaveChangesAsync(ct);
        LogErweiterungFertig(logger, boote.Count, anzahlBelegungen, einsaetze, forderungen.Count);
    }

    private static DateOnly Samstag(DateOnly d)
    {
        while (d.DayOfWeek != DayOfWeek.Saturday)
        {
            d = d.AddDays(1);
        }

        return d;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Spiele Demodaten für Historie, Beiträge, Arbeitsstunden und Hafen ein …")]
    private static partial void LogErweiterung(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Demodaten Erweiterung: {Boote} Boote, {Belegungen} Belegungen, {Einsaetze} Arbeitseinsätze, {Forderungen} Forderungen.")]
    private static partial void LogErweiterungFertig(ILogger logger, int boote, int belegungen, int einsaetze, int forderungen);
}
