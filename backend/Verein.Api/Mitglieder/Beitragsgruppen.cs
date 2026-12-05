using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Auth;
using Verein.Core.Mitglieder;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Mitglieder;

/// <summary>
/// Beitragsgruppen pflegen (Verwaltung): anlegen, ändern, inaktiv setzen, zugeordnete Mitglieder auflisten.
/// Inaktiv heißt: keine neuen Zuordnungen mehr; bestehende Mitglieder behalten die Gruppe, bis sie umgestellt werden.
/// </summary>
public static class Beitragsgruppen
{
    public sealed record BeitragsgruppeDto(Guid Id, string Name, decimal Jahresbeitrag, decimal Sollstunden, decimal Stundensatz, bool Aktiv,
        int Mitglieder, int Gesamt);

    public sealed record BeitragsgruppeRequest(string? Name, decimal Jahresbeitrag, decimal Sollstunden, decimal Stundensatz, bool Aktiv = true);

    public sealed record MitgliedZeile(Guid Id, int Mitgliedsnummer, string Name, string? Ort, DateOnly Eintritt, DateOnly? Austritt, bool Aktiv);

    public static void Map(RouteGroupBuilder group)
    {
        // Lesen dürfen alle Angemeldeten (Auswahlliste im Mitgliedsformular); Mitgliederzahlen nur mit mitglieder.lesen.
        group.MapGet("/beitragsgruppen", ListeAsync);
        group.MapGet("/beitragsgruppen/{id:guid}/mitglieder", MitgliederAsync).RequireRecht(Rechte.MitgliederLesen);
        group.MapPost("/beitragsgruppen", AnlegenAsync);
        group.MapPut("/beitragsgruppen/{id:guid}", AendernAsync);
    }

    private static bool DarfBearbeiten(ClaimsPrincipal user) =>
        user.HatRecht(Rechte.MitgliederBearbeiten) || user.HatRecht(Rechte.BeitraegeBearbeiten);

    private static async Task<IResult> ListeAsync(ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var heute = zeit.Heute;
        var zahlen = user.HatRecht(Rechte.MitgliederLesen)
            ? await db.Mitglieder.AsNoTracking().Where(m => m.BeitragsgruppeId != null)
                .GroupBy(m => m.BeitragsgruppeId!.Value)
                .Select(g => new { g.Key, Aktiv = g.Count(m => m.Eintritt <= heute && (m.Austritt == null || m.Austritt >= heute)), Gesamt = g.Count() })
                .ToDictionaryAsync(x => x.Key, ct)
            : [];
        var gruppen = await db.Beitragsgruppen.AsNoTracking().OrderByDescending(b => b.Aktiv).ThenByDescending(b => b.Jahresbeitrag).ThenBy(b => b.Name).ToListAsync(ct);
        return Results.Ok(gruppen.Select(b => new BeitragsgruppeDto(b.Id, b.Name, b.Jahresbeitrag, b.Sollstunden, b.Stundensatz, b.Aktiv,
            zahlen.TryGetValue(b.Id, out var z) ? z.Aktiv : 0, z?.Gesamt ?? 0)));
    }

    private static async Task<IResult> MitgliederAsync(Guid id, bool? alle, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        if (!await db.Beitragsgruppen.AnyAsync(b => b.Id == id, ct))
        {
            return Results.NotFound();
        }

        var heute = zeit.Heute;
        var q = db.Mitglieder.AsNoTracking().Where(m => m.BeitragsgruppeId == id);
        if (alle != true)
        {
            q = q.Where(m => m.Eintritt <= heute && (m.Austritt == null || m.Austritt >= heute));
        }

        var liste = await q.OrderBy(m => m.Nachname).ThenBy(m => m.Vorname)
            .Select(m => new MitgliedZeile(m.Id, m.Mitgliedsnummer, m.Nachname + ", " + m.Vorname, m.Ort, m.Eintritt, m.Austritt,
                m.Eintritt <= heute && (m.Austritt == null || m.Austritt >= heute)))
            .ToListAsync(ct);
        return Results.Ok(liste);
    }

    private static Dictionary<string, string[]>? Pruefe(BeitragsgruppeRequest req)
    {
        var f = new Dictionary<string, string[]>();
        var name = req.Name?.Trim() ?? "";
        if (name.Length is 0 or > Beitragsgruppe.MaxName)
        {
            f["name"] = [$"Name fehlt oder ist länger als {Beitragsgruppe.MaxName} Zeichen."];
        }

        if (req.Jahresbeitrag is < 0 or > 100_000)
        {
            f["jahresbeitrag"] = ["Jahresbeitrag muss zwischen 0 und 100.000 € liegen."];
        }

        if (req.Sollstunden is < 0 or > 500)
        {
            f["sollstunden"] = ["Sollstunden müssen zwischen 0 und 500 liegen."];
        }

        if (req.Stundensatz is < 0 or > 1000)
        {
            f["stundensatz"] = ["Stundensatz muss zwischen 0 und 1.000 € liegen."];
        }

        return f.Count > 0 ? f : null;
    }

    private static async Task<IResult> AnlegenAsync(BeitragsgruppeRequest req, ClaimsPrincipal user, VereinDbContext db, CancellationToken ct)
    {
        if (!DarfBearbeiten(user))
        {
            return Results.Forbid();
        }

        if (Pruefe(req) is { } fehler)
        {
            return Results.ValidationProblem(fehler);
        }

        var name = req.Name!.Trim();
        if (await db.Beitragsgruppen.AnyAsync(b => b.Name == name, ct))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = ["Eine Beitragsgruppe mit diesem Namen gibt es schon."] });
        }

        var g = new Beitragsgruppe
        {
            Name = name, Jahresbeitrag = Math.Round(req.Jahresbeitrag, 2), Sollstunden = req.Sollstunden, Stundensatz = Math.Round(req.Stundensatz, 2), Aktiv = req.Aktiv,
        };
        db.Beitragsgruppen.Add(g);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/mitglieder/beitragsgruppen/{g.Id}", new { g.Id });
    }

    private static async Task<IResult> AendernAsync(Guid id, BeitragsgruppeRequest req, ClaimsPrincipal user, VereinDbContext db, CancellationToken ct)
    {
        if (!DarfBearbeiten(user))
        {
            return Results.Forbid();
        }

        var g = await db.Beitragsgruppen.FirstOrDefaultAsync(b => b.Id == id, ct);
        if (g is null)
        {
            return Results.NotFound();
        }

        if (Pruefe(req) is { } fehler)
        {
            return Results.ValidationProblem(fehler);
        }

        var name = req.Name!.Trim();
        if (await db.Beitragsgruppen.AnyAsync(b => b.Name == name && b.Id != id, ct))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = ["Eine Beitragsgruppe mit diesem Namen gibt es schon."] });
        }

        g.Name = name;
        g.Jahresbeitrag = Math.Round(req.Jahresbeitrag, 2);
        g.Sollstunden = req.Sollstunden;
        g.Stundensatz = Math.Round(req.Stundensatz, 2);
        g.Aktiv = req.Aktiv;
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>Neue Zuordnung zu einer inaktiven Gruppe ablehnen; die bisherige Gruppe darf bleiben.</summary>
    public static async Task<Dictionary<string, string[]>?> PruefeZuordnungAsync(VereinDbContext db, Guid? neu, Guid? bisher, CancellationToken ct)
    {
        if (neu is not { } id || id == bisher)
        {
            return null;
        }

        var aktiv = await db.Beitragsgruppen.Where(b => b.Id == id).Select(b => (bool?)b.Aktiv).FirstOrDefaultAsync(ct);
        return aktiv switch
        {
            null => new() { ["beitragsgruppeId"] = ["Unbekannte Beitragsgruppe."] },
            false => new() { ["beitragsgruppeId"] = ["Diese Beitragsgruppe ist inaktiv und kann nicht mehr zugeordnet werden."] },
            _ => null,
        };
    }
}
