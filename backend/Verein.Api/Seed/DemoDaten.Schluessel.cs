using Microsoft.EntityFrameworkCore;
using Verein.Api.Mitglieder;
using Verein.Api.Schluessel;
using Verein.Core.Hafen;
using Verein.Core.Mitglieder;
using Verein.Core.Schluessel;
using Verein.Data;

namespace Verein.Api.Seed;

/// <summary>
/// Demo: vier Tore; Liegeplatzinhaber haben einen Chip (Haupttor + Steganlage bzw. Winterlager-Halle), Vorstand und Hafenwart
/// einen Generalschlüssel, im Bestand liegen Kombischlüssel und unprogrammierte Chips. Läuft einmal, solange es noch keinen
/// Schlüssel für mehrere Tore gibt.
/// </summary>
public static partial class DemoDaten
{
    public static async Task SeedSchluesselAsync(IServiceProvider services, TimeZoneInfo zone, ILogger logger, CancellationToken ct)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VereinDbContext>();
        if (!await db.Mitglieder.AnyAsync(ct)
            || await db.SchliessmittelTore.GroupBy(st => st.SchliessmittelId).AnyAsync(g => g.Count() > 1, ct))
        {
            return;
        }

        LogSchluessel(logger);
        var jetzt = DateTimeOffset.UtcNow;
        var heute = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(jetzt, zone).DateTime);
        var tore = await db.Tore.ToListAsync(ct);
        Tor TorNamens(string name, string beschreibung, int reihenfolge)
        {
            if (tore.FirstOrDefault(t => t.Name == name) is { } t)
            {
                t.Beschreibung = beschreibung;
                return t;
            }

            var neu = new Tor { Name = name, Beschreibung = beschreibung, Reihenfolge = reihenfolge };
            db.Tore.Add(neu);
            tore.Add(neu);
            return neu;
        }

        var haupttor = TorNamens("Haupttor Hafen", "Schiebetor an der Zufahrt, Chip", 10);
        var steg = TorNamens("Steganlage", "Pforte zu den Stegen A–C, Chip oder Schlüssel", 20);
        var clubhaus = TorNamens("Clubhaus", "Haupteingang und Küche, Schlüssel", 30);
        var halle = TorNamens("Winterlager-Halle", "Rolltor und Seitentür, Chip oder Schlüssel", 40);

        // Bisherige Demo-Einträge (je Tor ein Stück, aus der Umstellung) entfernen; von Hand erfasste Nummern bleiben.
        var demoNummer = new[] { "C-", "S-", "K-" };
        var alt = await db.Schliessmittelbestand.ToListAsync(ct);
        var weg = alt.Where(s => s.Nummer.Length == 0 || demoNummer.Any(p => s.Nummer.StartsWith(p, StringComparison.Ordinal))).Select(s => s.Id).ToList();
        db.SchluesselAusgaben.RemoveRange(await db.SchluesselAusgaben.Where(a => weg.Contains(a.SchliessmittelId)).ToListAsync(ct));
        db.SchliessmittelTore.RemoveRange(await db.SchliessmittelTore.Where(st => weg.Contains(st.SchliessmittelId)).ToListAsync(ct));
        db.Schliessmittelbestand.RemoveRange(alt.Where(s => weg.Contains(s.Id)));
        db.Ereignisse.RemoveRange(await db.Ereignisse.Where(e => e.Art == EreignisArt.Schluessel && e.ErstelltVon == null).ToListAsync(ct));
        await db.SaveChangesAsync(ct);

        Schliessmittel Stueck(string nummer, SchliessmittelArt art, string bezeichnung, params Tor[] fuer)
        {
            var s = new Schliessmittel { Nummer = nummer, Art = art, Bezeichnung = bezeichnung };
            db.Schliessmittelbestand.Add(s);
            db.SchliessmittelTore.AddRange(fuer.Select(t => new SchliessmittelTor { SchliessmittelId = s.Id, TorId = t.Id }));
            return s;
        }

        void Ausgeben(Schliessmittel s, Guid mitgliedId, DateOnly von, params Tor[] fuer)
        {
            db.SchluesselAusgaben.Add(new SchluesselAusgabe { SchliessmittelId = s.Id, MitgliedId = mitgliedId, Von = von });
            Historie.Eintragen(db, mitgliedId, von, EreignisArt.Schluessel, $"{SchluesselModul.Bezeichnen(s.Art, s.Nummer)} erhalten ab "
                + $"{Historie.Tag(von)}; öffnet {string.Join(", ", fuer.Select(t => t.Name))}.", null, jetzt);
        }

        // Eigner mit aktuellem Liegeplatz bzw. Winterlagerplatz: ein Chip für Haupttor und Steg bzw. Halle.
        var plaetze = await (from b in db.Belegungen
                             join boot in db.Boote on b.BootId equals boot.Id
                             join p in db.Plaetze on b.PlatzId equals p.Id
                             where b.Von <= heute && (b.Bis == null || b.Bis >= heute) && boot.EignerId != null
                             select new { MitgliedId = boot.EignerId!.Value, p.Bereich!.Anlage, b.Von }).ToListAsync(ct);
        var nr = 100;
        foreach (var g in plaetze.GroupBy(p => p.MitgliedId))
        {
            var fuer = new List<Tor> { haupttor };
            if (g.Any(p => p.Anlage == Anlage.Hafen))
            {
                fuer.Add(steg);
            }

            if (g.Any(p => p.Anlage != Anlage.Hafen))
            {
                fuer.Add(halle);
            }

            var chip = Stueck($"C-{nr++}", SchliessmittelArt.Chip, "", [.. fuer]);
            Ausgeben(chip, g.Key, g.Min(p => p.Von), [.. fuer]);
        }

        // Vorstand und Hafenwart: Chip fürs Haupttor und Generalschlüssel für alles andere.
        var funktion = await db.Mitglieder.Where(m => db.Konten.Any(k => k.Id == m.KontoId
                && (k.Email == "vorstand@verein.local" || k.Email == "hafenwart@verein.local")))
            .OrderBy(m => m.Mitgliedsnummer).Select(m => m.Id).ToListAsync(ct);
        var seit = heute.AddYears(-2);
        var g1 = 1;
        foreach (var id in funktion)
        {
            if (!plaetze.Any(p => p.MitgliedId == id))
            {
                var chip = Stueck($"C-{nr++}", SchliessmittelArt.Chip, "", haupttor);
                Ausgeben(chip, id, seit, haupttor);
            }

            var general = Stueck($"G-{g1++}", SchliessmittelArt.Schluessel, "Generalschlüssel", steg, clubhaus, halle);
            Ausgeben(general, id, seit, steg, clubhaus, halle);
        }

        // Im Bestand: Kombischlüssel Steg + Clubhaus und unprogrammierte Chips zum Ausgeben.
        for (var i = 1; i <= 3; i++)
        {
            Stueck($"K-{i}", SchliessmittelArt.Schluessel, "Kombi Steg + Clubhaus", steg, clubhaus);
        }

        for (var i = 900; i < 905; i++)
        {
            Stueck($"C-{i}", SchliessmittelArt.Chip, "");
        }

        await db.SaveChangesAsync(ct);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Demodaten: Tore, Schlüssel und Chips.")]
    private static partial void LogSchluessel(ILogger logger);
}
