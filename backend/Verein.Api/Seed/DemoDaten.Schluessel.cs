using Microsoft.EntityFrameworkCore;
using Verein.Api.Mitglieder;
using Verein.Core.Hafen;
using Verein.Core.Mitglieder;
using Verein.Core.Schluessel;
using Verein.Data;

namespace Verein.Api.Seed;

/// <summary>Demo: vier Tore; Liegeplatzinhaber haben Chip fürs Haupttor und Schlüssel für die Steganlage (einmal, solange es kein Tor gibt).</summary>
public static partial class DemoDaten
{
    public static async Task SeedSchluesselAsync(IServiceProvider services, TimeZoneInfo zone, ILogger logger, CancellationToken ct)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VereinDbContext>();
        if (!await db.Mitglieder.AnyAsync(ct) || await db.Tore.AnyAsync(ct))
        {
            return;
        }

        LogSchluessel(logger);
        var jetzt = DateTimeOffset.UtcNow;
        var heute = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(jetzt, zone).DateTime);
        var haupttor = new Tor { Name = "Haupttor Hafen", Beschreibung = "Schiebetor an der Zufahrt, Chip", Reihenfolge = 10 };
        var steg = new Tor { Name = "Steganlage", Beschreibung = "Pforte zu den Stegen A–C, Schlüssel", Reihenfolge = 20 };
        var clubhaus = new Tor { Name = "Clubhaus", Beschreibung = "Haupteingang und Küche, Schlüssel", Reihenfolge = 30 };
        var halle = new Tor { Name = "Winterlager-Halle", Beschreibung = "Rolltor und Seitentür, Schlüssel", Reihenfolge = 40 };
        db.Tore.AddRange(haupttor, steg, clubhaus, halle);

        // Eigner mit aktuellem Liegeplatz bzw. Winterlagerplatz.
        var plaetze = await (from b in db.Belegungen
                             join boot in db.Boote on b.BootId equals boot.Id
                             join p in db.Plaetze on b.PlatzId equals p.Id
                             where b.Von <= heute && (b.Bis == null || b.Bis >= heute) && boot.EignerId != null
                             select new { MitgliedId = boot.EignerId!.Value, p.Bereich!.Anlage, b.Von }).ToListAsync(ct);
        var chip = 100;
        var schluessel = 1;
        var nummer = new Dictionary<(Guid, Guid), bool>();
        void Freischalten(Tor tor, Guid mitgliedId, DateOnly von, string nr)
        {
            if (!nummer.TryAdd((tor.Id, mitgliedId), true))
            {
                return;
            }

            db.TorFreischaltungen.Add(new TorFreischaltung { TorId = tor.Id, MitgliedId = mitgliedId, Von = von, Schluessel = nr });
            Historie.Eintragen(db, mitgliedId, von, EreignisArt.Schluessel, $"Für „{tor.Name}“ freigeschaltet ab {Historie.Tag(von)}"
                + (nr.Length > 0 ? $" (Schlüssel/Chip {nr})." : "."), null, jetzt);
        }

        foreach (var p in plaetze.OrderBy(p => p.Von))
        {
            Freischalten(haupttor, p.MitgliedId, p.Von, $"C-{chip++}");
            if (p.Anlage == Anlage.Hafen)
            {
                Freischalten(steg, p.MitgliedId, p.Von, $"S-{schluessel++:000}");
            }
            else
            {
                Freischalten(halle, p.MitgliedId, p.Von, "");
            }
        }

        // Vorstand und Hafenwart: alle Tore.
        var funktion = await db.Mitglieder.Where(m => db.Konten.Any(k => k.Id == m.KontoId
                && (k.Email == "vorstand@verein.local" || k.Email == "hafenwart@verein.local")))
            .Select(m => m.Id).ToListAsync(ct);
        var seit = heute.AddYears(-2);
        foreach (var id in funktion)
        {
            Freischalten(haupttor, id, seit, $"C-{chip++}");
            Freischalten(steg, id, seit, $"S-{schluessel++:000}");
            Freischalten(clubhaus, id, seit, $"K-{schluessel++:000}");
            Freischalten(halle, id, seit, "");
        }

        await db.SaveChangesAsync(ct);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Demodaten: Tore und Schlüssel-Freischaltungen.")]
    private static partial void LogSchluessel(ILogger logger);
}
