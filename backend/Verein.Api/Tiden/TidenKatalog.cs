using Microsoft.EntityFrameworkCore;
using Verein.Core.Tiden;
using Verein.Data;

namespace Verein.Api.Tiden;

/// <summary>
/// Vorauswahl wichtiger Häfen je Revier (Kennung = Stations-ID der BSH-Wasserstandsvorhersage). Fehlende Einträge legt der
/// Dienst beim Start an; ob ein Hafen angezeigt wird, steuert <see cref="TidePegel.Aktiv"/>.
/// </summary>
public static class TidenKatalog
{
    public sealed record Eintrag(string Id, string Name, string Revier);

    public static readonly IReadOnlyList<Eintrag> Haefen =
    [
        new("bremen_wilhelm-kaisen-bruecke", "Bremen (Wilhelm-Kaisen-Brücke)", "Weser"),
        new("bremen_vegesack", "Bremen-Vegesack", "Weser"),
        new("elsfleth", "Elsfleth", "Weser"),
        new("brake", "Brake", "Weser"),
        new("nordenham", "Nordenham", "Weser"),
        new("bremerhaven_alter_leuchtturm", "Bremerhaven", "Weser"),

        new("wilhelmshaven_alter_vorhafen", "Wilhelmshaven", "Jade und Ostfriesland"),
        new("hooksielplate", "Hooksiel (Hooksielplate)", "Jade und Ostfriesland"),
        new("wangerooge_hafen", "Wangerooge", "Jade und Ostfriesland"),
        new("harlesiel", "Harlesiel", "Jade und Ostfriesland"),
        new("spiekeroog", "Spiekeroog", "Jade und Ostfriesland"),
        new("langeoog_hafeneinfahrt", "Langeoog", "Jade und Ostfriesland"),
        new("bensersiel", "Bensersiel", "Jade und Ostfriesland"),
        new("norderney_riffgat", "Norderney", "Jade und Ostfriesland"),
        new("borkum_fischerbalje", "Borkum", "Jade und Ostfriesland"),

        new("emden_grosse_seeschleuse", "Emden", "Ems"),
        new("leerort", "Leer (Leerort)", "Ems"),
        new("papenburg", "Papenburg", "Ems"),

        new("cuxhaven_steubenhoeft", "Cuxhaven", "Elbe"),
        new("otterndorf", "Otterndorf", "Elbe"),
        new("brunsbuettel_ost", "Brunsbüttel", "Elbe"),
        new("glueckstadt", "Glückstadt", "Elbe"),
        new("stadersand", "Stade (Stadersand)", "Elbe"),
        new("schulau", "Wedel (Schulau)", "Elbe"),
        new("hamburg_st-pauli", "Hamburg (St. Pauli)", "Elbe"),

        new("helgoland_binnenhafen", "Helgoland", "Helgoland und Nordfriesland"),
        new("buesum_schleuse", "Büsum", "Helgoland und Nordfriesland"),
        new("husum_schleuse", "Husum", "Helgoland und Nordfriesland"),
        new("pellworm_anleger", "Pellworm", "Helgoland und Nordfriesland"),
        new("wittduen_hafen", "Wittdün (Amrum)", "Helgoland und Nordfriesland"),
        new("wyk", "Wyk (Föhr)", "Helgoland und Nordfriesland"),
        new("dagebuell", "Dagebüll", "Helgoland und Nordfriesland"),
        new("hoernum_hafen", "Hörnum (Sylt)", "Helgoland und Nordfriesland"),
        new("list_hafen", "List (Sylt)", "Helgoland und Nordfriesland"),
    ];

    /// <summary>Fehlende Häfen anlegen, Namen/Revier/Reihenfolge nachziehen (Aktiv bleibt unberührt).</summary>
    public static async Task AbgleichenAsync(VereinDbContext db, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        var vorhanden = await db.TidePegel.ToDictionaryAsync(p => p.Id, ct);
        for (var i = 0; i < Haefen.Count; i++)
        {
            var h = Haefen[i];
            if (vorhanden.TryGetValue(h.Id, out var p))
            {
                p.Name = h.Name;
                p.Revier = h.Revier;
                p.Reihenfolge = i;
            }
            else
            {
                db.TidePegel.Add(new TidePegel { Id = h.Id, Name = h.Name, Revier = h.Revier, Reihenfolge = i });
            }
        }

        await db.SaveChangesAsync(ct);
    }
}
