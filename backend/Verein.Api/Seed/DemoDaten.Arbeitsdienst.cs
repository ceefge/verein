using Microsoft.EntityFrameworkCore;
using Verein.Api.Arbeitsstunden;
using Verein.Core.Arbeitsdienst;
using Verein.Core.Chat;
using Verein.Core.Events;
using Verein.Core.Plattform;
using Verein.Core.Hafen;
using Verein.Data;

namespace Verein.Api.Seed;

/// <summary>
/// Rechte für neue Funktionen auf bestehende Rollen verteilen (idempotent) und Demodaten für Arbeitsdienste mit
/// Einladung, Zusagen und eingereichten Stunden anlegen (einmal).
/// </summary>
public static partial class DemoDaten
{
    private static readonly decimal[] DemoStunden = [3m, 4m, 4.5m, 5m, 5m, 4m, 3.5m];

    private static readonly string?[] DemoTaetigkeiten = ["Fender eingesammelt", "Strom abgestellt, Kästen gesichert", null, "Leinen sortiert", null, "Stegbretter geprüft", null];

    public static async Task SeedArbeitsdienstAsync(IServiceProvider services, TimeZoneInfo zone, ILogger logger, CancellationToken ct)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VereinDbContext>();
        if (!await db.Mitglieder.AnyAsync(ct))
        {
            return;
        }

        // Rechte nachziehen.
        var zusatz = new Dictionary<string, string[]>
        {
            ["Admin"] = [.. Rechte.Alle],
            ["Vorstand"] = [Rechte.ArbeitsdienstEinladen, Rechte.ArbeitsstundenStundenzettel, Rechte.SystemProtokoll, Rechte.BilderVerwalten,
                Rechte.SchluesselLesen, Rechte.SchluesselBearbeiten, Rechte.VersicherungPruefen, Rechte.KiNutzen],
            [Rechte.RolleGeschaeftsstelle] = [Rechte.SystemProtokoll, Rechte.BilderVerwalten, Rechte.SchluesselLesen, Rechte.SchluesselBearbeiten, Rechte.VersicherungPruefen,
                Rechte.KassenbuchLesen, Rechte.KassenbuchBearbeiten],
            [Rechte.RolleKassenwart] = [Rechte.KassenbuchLesen, Rechte.KassenbuchBearbeiten],
            ["Hafenwart"] = [Rechte.ArbeitsdienstEinladen, Rechte.SchluesselLesen, Rechte.SchluesselBearbeiten, Rechte.VersicherungPruefen],
            ["Trainingsleiter"] = [Rechte.ArbeitsdienstEinladen],
        };
        foreach (var r in await db.Rollen.ToListAsync(ct))
        {
            if (zusatz.TryGetValue(r.Name, out var neu) && neu.Except(r.Rechte).Any())
            {
                r.Rechte = [.. r.Rechte.Union(neu)];
            }
        }

        await db.SaveChangesAsync(ct);

        // Demo-Gebührenordnung nach Bootslänge (einmalig, solange keine eigene gespeichert ist).
        if (!await db.Tarifstufen.AnyAsync(ct))
        {
            db.Tarifstufen.AddRange(
                new Tarifstufe { Anlage = Anlage.Hafen, BisLaenge = 7m, JeMeter = 38m },
                new Tarifstufe { Anlage = Anlage.Hafen, BisLaenge = 9m, JeMeter = 44m },
                new Tarifstufe { Anlage = Anlage.Hafen, BisLaenge = 11m, JeMeter = 50m },
                new Tarifstufe { Anlage = Anlage.Hafen, BisLaenge = null, Pauschale = 120m, JeMeter = 52m },
                new Tarifstufe { Anlage = Anlage.Winterlager, BisLaenge = 8m, Pauschale = 90m, JeMeter = 22m },
                new Tarifstufe { Anlage = Anlage.Winterlager, BisLaenge = null, Pauschale = 140m, JeMeter = 26m });
            await db.SaveChangesAsync(ct);
        }

        const string Marker = "Steganlage winterfest machen";
        if (await db.Termine.AnyAsync(t => t.Titel == Marker, ct))
        {
            return;
        }

        LogArbeitsdienst(logger);
        var rnd = new Random(11);
        var jetzt = DateTimeOffset.UtcNow;
        var heute = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(jetzt, zone).DateTime);
        DateTimeOffset Zeit(DateOnly tag, int stunde) =>
            new DateTimeOffset(tag.ToDateTime(new TimeOnly(stunde, 0)), zone.GetUtcOffset(tag.ToDateTime(new TimeOnly(stunde, 0)))).ToUniversalTime();

        var hafenwart = await db.Konten.FirstAsync(k => k.Email == "hafenwart@verein.local", ct);
        var vorstand = await db.Konten.FirstAsync(k => k.Email == "vorstand@verein.local", ct);
        var mitglied = await db.Konten.FirstAsync(k => k.Email == "mitglied@verein.local", ct);
        var helfer = await db.Konten.Where(k => k.Email.EndsWith("@example.org") && db.Mitglieder.Any(m => m.KontoId == k.Id && m.Austritt == null))
            .OrderBy(k => k.Email).Select(k => new { k.Id, MitgliedId = db.Mitglieder.Where(m => m.KontoId == k.Id).Select(m => m.Id).First() })
            .Take(16).ToListAsync(ct);
        var vereinsKanal = await db.Kanaele.Where(k => k.Art == KanalArt.Verein).Select(k => (Guid?)k.Id).FirstOrDefaultAsync(ct);
        var zeitpunkt = jetzt.AddDays(-12);

        Termin Dienst(string titel, string beschreibung, string ort, DateOnly tag, int von, int bis, int? limit, Konto einlader)
        {
            var t = new Termin
            {
                Titel = titel, Beschreibung = beschreibung, Ort = ort, Beginn = Zeit(tag, von), Ende = Zeit(tag, bis),
                Kategorie = Arbeitsdienste.Kategorie, Sichtbarkeit = Sichtbarkeit.Mitglieder, AnmeldungMoeglich = true, Teilnehmerlimit = limit,
                ErstelltVon = einlader.Id,
            };
            db.Termine.Add(t);
            var kanal = new Kanal { Art = KanalArt.Event, Name = $"{titel} ({tag:dd.MM.yyyy})", BezugId = t.Id };
            db.Kanaele.Add(kanal);
            db.KanalMitglieder.Add(new KanalMitglied { KanalId = kanal.Id, KontoId = einlader.Id });
            void Nachricht(Guid k, string text)
            {
                zeitpunkt = zeitpunkt.AddMinutes(37);
                db.Nachrichten.Add(new Nachricht { Id = Guid.CreateVersion7(zeitpunkt), KanalId = k, KontoId = einlader.Id, Text = text, Erstellt = zeitpunkt });
            }

            if (vereinsKanal is { } v)
            {
                Nachricht(v, $"📣 Einladung zum Arbeitsdienst „{titel}“ – {tag:dd.MM.yyyy}, {von}:00–{bis}:00 Uhr, {ort}."
                    + (limit is { } l ? $" Es werden {l} Helfer gesucht." : "") + $"\nBitte im Kalender zusagen: /arbeitsstunden/dienst/{t.Id}");
            }

            Nachricht(kanal.Id, $"Hier stimmen wir uns zum Arbeitsdienst ab. Nach dem Dienst bitte die Stunden einreichen: /arbeitsstunden/dienst/{t.Id}");
            return t;
        }

        void Zusage(Termin t, Guid kontoId, string kommentar = "")
        {
            db.Anmeldungen.Add(new Anmeldung { TerminId = t.Id, KontoId = kontoId, Status = AnmeldeStatus.Angemeldet, Kommentar = kommentar, Zeitpunkt = zeitpunkt });
            var kanal = db.Kanaele.Local.First(k => k.BezugId == t.Id);
            db.KanalMitglieder.Add(new KanalMitglied { KanalId = kanal.Id, KontoId = kontoId });
        }

        // Vergangen: Stunden teils eingereicht, warten auf den Hafenwart; „mitglied“ hat zugesagt, aber noch nicht eingereicht.
        var vorbei = Dienst(Marker, "Stege kontrollieren, Leinen und Fender einsammeln, Strom und Wasser am Steg abstellen. Arbeitshandschuhe mitbringen!",
            "Steganlage", heute.AddDays(-5), 9, 14, 15, hafenwart);
        Zusage(vorbei, mitglied.Id, "bringe Akkuschrauber mit");
        foreach (var (h, i) in helfer.Take(10).Select((h, i) => (h, i)))
        {
            Zusage(vorbei, h.Id);
            if (i < 7)
            {
                db.Arbeitseinsaetze.Add(new Arbeitseinsatz
                {
                    MitgliedId = h.MitgliedId, TerminId = vorbei.Id, Datum = heute.AddDays(-5), Stunden = DemoStunden[i],
                    Taetigkeit = DemoTaetigkeiten[i] ?? Marker,
                    Status = EinsatzStatus.Erfasst, ErfasstVon = h.Id,
                });
            }
        }

        // Kommend: zur Zusage.
        var planen = Dienst("Winterlager: Planen und Stützen prüfen", "Alle Planen nachspannen, Stützen kontrollieren, Halle fegen.",
            "Winterlager / Halle", heute.AddDays(8), 10, 13, 8, hafenwart);
        foreach (var h in helfer.Skip(10).Take(4))
        {
            Zusage(planen, h.Id);
        }

        var putz = Dienst("Clubhaus: Großputz vor Weihnachten", "Küche, Saal und Sanitärräume. Für Kaffee und Kuchen ist gesorgt.",
            "Clubhaus", heute.AddDays(15), 9, 12, 10, vorstand);
        foreach (var h in helfer.Skip(13).Take(3))
        {
            Zusage(putz, h.Id, rnd.Next(2) == 0 ? "bringe Kuchen mit" : "");
        }

        // Einige Mitglieder ohne Mailadresse: deren Rechnungen gehen in den Sammeldruck (Postversand).
        await db.Mitglieder.Where(m => m.KontoId == null && m.Austritt == null).OrderByDescending(m => m.Mitgliedsnummer).Take(8)
            .ExecuteUpdateAsync(x => x.SetProperty(m => m.Email, ""), ct);
        await db.SaveChangesAsync(ct);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Spiele Demodaten für Arbeitsdienste ein …")]
    private static partial void LogArbeitsdienst(ILogger logger);
}
