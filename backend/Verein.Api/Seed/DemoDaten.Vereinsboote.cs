using Microsoft.EntityFrameworkCore;
using Verein.Api.Hafen;
using Verein.Api.Mitglieder;
using Verein.Core.Hafen;
using Verein.Core.Mitglieder;
using Verein.Data;

namespace Verein.Api.Seed;

/// <summary>Demo: drei Vereinsboote mit Bootsleuten, Historie und Schadensmeldungen (einmal, solange es kein Vereinsboot gibt).</summary>
public static partial class DemoDaten
{
    public static async Task SeedVereinsbooteAsync(IServiceProvider services, TimeZoneInfo zone, ILogger logger, CancellationToken ct)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VereinDbContext>();
        if (!await db.Mitglieder.AnyAsync(ct) || await db.Boote.AnyAsync(b => b.Vereinsboot, ct))
        {
            return;
        }

        var jetzt = DateTimeOffset.UtcNow;
        var heute = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(jetzt, zone).DateTime);
        var hafenwart = await db.Konten.Where(k => k.Email == "hafenwart@verein.local").Select(k => (Guid?)k.Id).FirstOrDefaultAsync(ct);
        var demo = await db.Mitglieder.Where(m => db.Konten.Any(k => k.Id == m.KontoId && k.Email == "mitglied@verein.local"))
            .Select(m => new { m.Id, m.KontoId, Name = m.Vorname + " " + m.Nachname }).FirstOrDefaultAsync(ct);
        var helfer = await db.Mitglieder.Where(m => m.Austritt == null && db.Konten.Any(k => k.Id == m.KontoId && k.Email.EndsWith("@example.org")))
            .OrderBy(m => m.Mitgliedsnummer).Skip(20).Take(4).Select(m => new { m.Id, m.KontoId, Name = m.Vorname + " " + m.Nachname }).ToListAsync(ct);
        if (demo is null || helfer.Count < 4)
        {
            return;
        }

        LogVereinsboote(logger);
        DateTimeOffset Vor(int tage) => jetzt.AddDays(-tage);
        var boote = new[]
        {
            new Boot { Name = "SVW Juniors", Typ = "J/70 (Regatta, Jugend)", Vereinsboot = true, Laenge = 6.93m, Breite = 2.25m, Tiefgang = 1.45m, Art = Bootsart.SegelKiel, GewichtKg = 794, Reservierbar = true },
            new Boot { Name = "Pinguin", Typ = "Laser Bahia (Ausbildung)", Vereinsboot = true, Laenge = 4.60m, Breite = 1.90m, Tiefgang = 0.95m, Art = Bootsart.SegelSchwert, GewichtKg = 165 },
            new Boot { Name = "Sicherung 1", Typ = "Motorboot (Sicherung)", Vereinsboot = true, Laenge = 5.20m, Breite = 2.10m, Tiefgang = 0.40m, Art = Bootsart.MotorGleiter, GewichtKg = 620, Kennzeichen = "SVW 1" },
        };
        db.Boote.AddRange(boote);
        foreach (var b in boote)
        {
            BootAkte.Eintragen(db, b.Id, BootEreignisArt.Aenderung,
                $"Boot angelegt: „{b.Name}“, {b.Typ}, Eigner {BootAkte.Verein}.", hafenwart, Vor(400));
        }

        void Leute(Boot b, Guid mitgliedId, string name, BootsmannRolle rolle, int vorTagen)
        {
            var von = heute.AddDays(-vorTagen);
            db.Bootsleute.Add(new Bootsmann { BootId = b.Id, MitgliedId = mitgliedId, Rolle = rolle, Von = von });
            var r = rolle == BootsmannRolle.Bootsmann ? "Bootsmann" : "Stellvertretung";
            BootAkte.Eintragen(db, b.Id, BootEreignisArt.Bootsleute, $"{r}: {name} ab {Historie.Tag(von)}.", hafenwart, Vor(vorTagen));
            db.Ereignisse.Add(new MitgliedEreignis
            {
                MitgliedId = mitgliedId, Datum = von, Art = EreignisArt.Liegeplatz, ErstelltVon = hafenwart, Erstellt = Vor(vorTagen),
                Text = $"{r} für das Vereinsboot „{b.Name}“ ab {Historie.Tag(von)}.",
            });
        }

        Leute(boote[0], demo.Id, demo.Name, BootsmannRolle.Bootsmann, 380);
        Leute(boote[0], helfer[0].Id, helfer[0].Name, BootsmannRolle.Stellvertreter, 380);
        Leute(boote[1], helfer[1].Id, helfer[1].Name, BootsmannRolle.Bootsmann, 390);
        Leute(boote[2], helfer[2].Id, helfer[2].Name, BootsmannRolle.Bootsmann, 395);
        Leute(boote[2], helfer[3].Id, helfer[3].Name, BootsmannRolle.Stellvertreter, 200);

        // Schäden: einer erledigt, einer in Arbeit, einer offen.
        var ruder = new Schaden
        {
            BootId = boote[1].Id, Titel = "Riss im Ruderblatt", Beschreibung = "Haarriss an der Unterkante, ca. 5 cm.", Status = SchadenStatus.Erledigt,
            GemeldetVon = helfer[1].KontoId, GemeldetAm = Vor(120), ErledigtAm = Vor(95),
        };
        var schot = new Schaden
        {
            BootId = boote[0].Id, Titel = "Großschot verschlissen", Beschreibung = "Mantel an zwei Stellen durchgescheuert.", Status = SchadenStatus.InArbeit,
            GemeldetVon = helfer[0].KontoId, GemeldetAm = Vor(21),
        };
        var lenz = new Schaden
        {
            BootId = boote[2].Id, Titel = "Lenzpumpe springt nicht an", Status = SchadenStatus.Offen, GemeldetVon = demo.KontoId, GemeldetAm = Vor(3),
        };
        db.Schaeden.AddRange(ruder, schot, lenz);
        BootAkte.Eintragen(db, boote[1].Id, BootEreignisArt.Schaden, $"Schaden gemeldet: {ruder.Titel} – {ruder.Beschreibung}", helfer[1].KontoId, Vor(120), ruder.Id);
        BootAkte.Eintragen(db, boote[1].Id, BootEreignisArt.Schaden, $"Schaden „{ruder.Titel}“: offen → erledigt – laminiert und geschliffen.", helfer[1].KontoId, Vor(95), ruder.Id);
        BootAkte.Eintragen(db, boote[0].Id, BootEreignisArt.Schaden, $"Schaden gemeldet: {schot.Titel} – {schot.Beschreibung}", helfer[0].KontoId, Vor(21), schot.Id);
        BootAkte.Eintragen(db, boote[0].Id, BootEreignisArt.Schaden, $"Schaden „{schot.Titel}“: offen → in Arbeit – neue Schot bestellt.", demo.KontoId, Vor(18), schot.Id);
        BootAkte.Eintragen(db, boote[2].Id, BootEreignisArt.Schaden, $"Schaden gemeldet: {lenz.Titel}", demo.KontoId, Vor(3), lenz.Id);

        BootAkte.Eintragen(db, boote[0].Id, BootEreignisArt.Notiz, "Unterwasserschiff vor der Saison poliert, Trimm-Markierungen erneuert.", demo.KontoId, Vor(240));
        BootAkte.Eintragen(db, boote[0].Id, BootEreignisArt.Notiz, "Bitte nach dem Segeln Fock aufrollen und Persenning drauf.", helfer[0].KontoId, Vor(60));
        BootAkte.Eintragen(db, boote[1].Id, BootEreignisArt.Notiz, "Jüngstenkurs nutzt den Pinguin dienstags und donnerstags ab 16 Uhr.", helfer[1].KontoId, Vor(150));
        BootAkte.Eintragen(db, boote[2].Id, BootEreignisArt.Notiz, "Tank voll, Ersatzkanister im Bootsschuppen.", helfer[2].KontoId, Vor(10));

        // Die SVW Juniors bekommt einen freien Liegeplatz, wenn einer passt.
        var plaetze = await db.Plaetze.Include(p => p.Bereich).Where(p => !p.Gesperrt && p.Bereich!.Anlage == Anlage.Hafen).ToListAsync(ct);
        var belegungen = (await db.Belegungen.ToListAsync(ct)).ToLookup(x => x.PlatzId);
        var von = new DateOnly(heute.Year, 4, 1) <= heute ? new DateOnly(heute.Year, 4, 1) : new DateOnly(heute.Year - 1, 4, 1);
        var platz = plaetze.Where(p => PlatzPruefung.Pruefe(p, boote[0], belegungen[p.Id], von, null).All(x => x.Schwere != Schwere.Fehler))
            .OrderBy(p => p.MaxLaenge).FirstOrDefault();
        if (platz is not null)
        {
            db.Belegungen.Add(new Belegung { PlatzId = platz.Id, BootId = boote[0].Id, Von = von, Art = BelegungsArt.Saison, ErstelltVon = hafenwart });
            BootAkte.Eintragen(db, boote[0].Id, BootEreignisArt.Liegeplatz, $"Liegeplatz {platz.Bereich!.Name} {platz.Nummer} vergeben (Saison, ab {Historie.Tag(von)}).",
                hafenwart, Vor(300));
        }

        await db.SaveChangesAsync(ct);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Demodaten: Vereinsboote mit Bootsleuten und Schadensmeldungen.")]
    private static partial void LogVereinsboote(ILogger logger);
}
