using System.Security.Claims;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Verein.Api.Auth;
using Verein.Api.Dokumente;
using Verein.Core.Hafen;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Hafen;

/// <summary>
/// Belegungsliste (PDF) für Hafen oder Winterlager/Halle zum Stichtag: nur Liste, Liste mit Lageplan oder nur Lageplan.
/// Den Lageplan zeichnet die Oberfläche; sie schickt ihn als SVG mit (dieselbe Darstellung wie am Bildschirm).
/// </summary>
public static class Belegungsliste
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private const int MaxSvg = 8 * 1024 * 1024;
    private static readonly string[] Verboten = ["<script", "<foreignObject", "<image", "<use", "href=", "<!ENTITY", "<!DOCTYPE", "@import"];

    public sealed record Anfrage(Anlage Anlage, DateOnly? Stichtag, string? Inhalt, string? Svg);

    private static readonly Dictionary<Platzart, string> ArtText = new()
    {
        [Platzart.Ausleger] = "Ausleger", [Platzart.Laengsseits] = "längsseits", [Platzart.Fingersteg] = "Fingersteg",
        [Platzart.Halle] = "Halle", [Platzart.Freiflaeche] = "Freifläche",
    };

    public static void Map(RouteGroupBuilder g) =>
        g.MapPost("/belegung.pdf", ErzeugenAsync).RequireRecht(Rechte.HafenLesen);

    /// <summary>Nur ein schlichtes SVG aus dem Lageplan: keine Skripte, keine externen Verweise.</summary>
    private static bool SvgErlaubt(string svg) =>
        svg.Length <= MaxSvg && svg.TrimStart().StartsWith("<svg", StringComparison.Ordinal)
        && !Verboten.Any(x => svg.Contains(x, StringComparison.OrdinalIgnoreCase));

    private static string M(decimal d) => d.ToString("0.00", De);

    private static async Task<IResult> ErzeugenAsync(Anfrage req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, IOptions<AppOptions> o,
        CancellationToken ct)
    {
        // Hafen lesen haben alle Mitglieder: Telefon nur mit „Mitglieder lesen“, Bootstyp und Maße nur mit „Boote lesen“.
        var kontakte = user.HatRecht(Rechte.MitgliederLesen);
        var bootsdaten = user.HatRecht(Rechte.BooteLesen);
        var inhalt = req.Inhalt ?? "liste";
        var mitGrafik = inhalt is "beides" or "grafik";
        if (inhalt is not ("liste" or "beides" or "grafik"))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["inhalt"] = ["Unbekannter Inhalt."] });
        }

        if (mitGrafik && (req.Svg is null || !SvgErlaubt(req.Svg)))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["svg"] = ["Der Lageplan fehlt oder ist ungültig."] });
        }

        var tag = req.Stichtag ?? zeit.Heute;
        var bereiche = await db.Bereiche.AsNoTracking().Where(b => b.Anlage == req.Anlage).OrderBy(b => b.Sortierung).ToListAsync(ct);
        var ids = bereiche.Select(b => b.Id).ToList();
        var plaetze = await db.Plaetze.AsNoTracking().Where(p => ids.Contains(p.BereichId)).OrderBy(p => p.Sortierung).ToListAsync(ct);
        var belegt = (await (from bl in db.Belegungen
                             join p in db.Plaetze on bl.PlatzId equals p.Id
                             join b in db.Boote on bl.BootId equals b.Id
                             join m in db.Mitglieder on b.EignerId equals (Guid?)m.Id into mm
                             from m in mm.DefaultIfEmpty()
                             where ids.Contains(p.BereichId) && bl.Von <= tag && (bl.Bis == null || bl.Bis >= tag)
                             select new
                             {
                                 bl.PlatzId, bl.Von, bl.Bis, bl.Art, BootId = b.Id, b.Name, b.Typ, b.Laenge, b.Breite, b.Tiefgang, b.Vereinsboot,
                                 Eigner = m == null ? null : m.Nachname + ", " + m.Vorname, Nr = m == null ? (int?)null : m.Mitgliedsnummer,
                                 Telefon = m == null ? "" : m.Telefon,
                             }).AsNoTracking().ToListAsync(ct))
            .GroupBy(x => x.PlatzId).ToDictionary(x => x.Key, x => x.First());
        var bootIds = belegt.Values.Where(x => x.Vereinsboot).Select(x => x.BootId).ToList();
        var leute = (await (from bm in db.Bootsleute
                            join m in db.Mitglieder on bm.MitgliedId equals m.Id
                            where bootIds.Contains(bm.BootId) && bm.Rolle != BootsmannRolle.Eingewiesen && bm.Von <= tag && (bm.Bis == null || bm.Bis >= tag)
                            orderby bm.Rolle, m.Nachname
                            select new { bm.BootId, Name = m.Vorname + " " + m.Nachname, m.Telefon }).ToListAsync(ct))
            .ToLookup(x => x.BootId);

        var abschnitte = bereiche.Select(be => new BelegungslistePdf.Abschnitt(be.Name, plaetze.Where(p => p.BereichId == be.Id).Select(p =>
        {
            var aus = new List<string>();
            if (p.Wassertiefe is { } wt)
            {
                aus.Add($"Tiefe {M(wt)} m{(p.FaelltTrocken ? ", fällt tr." : "")}");
            }

            if (p.Strom)
            {
                aus.Add("Strom");
            }

            if (p.Wasser)
            {
                aus.Add("Wasser");
            }

            var platz = $"{ArtText[p.Platzart]} · {M(p.MaxLaenge)} × {M(p.MaxBreite)}";
            if (!belegt.TryGetValue(p.Id, out var x))
            {
                return new BelegungslistePdf.Zeile(p.Nummer, platz, string.Join(", ", aus), p.Gesperrt, null, null, null, null, null,
                    p.Gesperrt && p.Bemerkung.Length > 0 ? p.Bemerkung : null);
            }

            var hinweis = new List<string>();
            if (x.Laenge > p.MaxLaenge)
            {
                hinweis.Add("Boot länger als Platz");
            }

            if (x.Breite > p.MaxBreite)
            {
                hinweis.Add("Boot breiter als Platz");
            }

            if (x.Art != BelegungsArt.Saison)
            {
                hinweis.Add(x.Art == BelegungsArt.Gast ? "Gastlieger" : "Vertretung");
            }

            var eigner = x.Vereinsboot
                ? $"{BootAkte.Verein}{(leute[x.BootId].Any() ? " – " + string.Join(", ", leute[x.BootId].Select(l => l.Name)) : "")}"
                : $"{x.Eigner} ({x.Nr})";
            var telefon = !kontakte ? "" : x.Vereinsboot ? leute[x.BootId].Select(l => l.Telefon).FirstOrDefault(t => t.Length > 0) ?? "" : x.Telefon;
            var zeitraum = x.Bis is { } bis ? $"{x.Von.ToString("dd.MM.yy", De)}–{bis.ToString("dd.MM.yy", De)}" : $"seit {x.Von.ToString("dd.MM.yyyy", De)}";
            return new BelegungslistePdf.Zeile(p.Nummer, platz, string.Join(", ", aus), p.Gesperrt,
                x.Typ.Length > 0 && bootsdaten ? $"{x.Name} ({x.Typ})" : x.Name,
                bootsdaten ? $"{M(x.Laenge)} × {M(x.Breite)} × {M(x.Tiefgang)}" : M(x.Laenge), eigner, telefon, zeitraum,
                hinweis.Count > 0 ? string.Join(", ", hinweis) : null);
        }).ToList())).ToList();

        var titel = req.Anlage == Anlage.Hafen ? "Belegung Hafen" : "Belegung Winterlager / Halle";
        var pdf = BelegungslistePdf.Erzeugen(titel, tag, abschnitte, inhalt != "grafik", mitGrafik ? req.Svg : null, o.Value.Verein);
        var name = $"Belegung-{(req.Anlage == Anlage.Hafen ? "Hafen" : "Winterlager")}-{tag:yyyy-MM-dd}.pdf";
        await Protokollierung.Protokoll.ExportAsync(db, titel + " (PDF)", $"Stand {tag:dd.MM.yyyy}", ct);
        return Results.File(pdf, "application/pdf", name);
    }
}
