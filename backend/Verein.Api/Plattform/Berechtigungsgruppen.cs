using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Auth;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Plattform;

/// <summary>
/// Berechtigungsgruppen (Rollen) unter Verwaltung → Berechtigungsgruppen: anlegen, umbenennen, Rechte ändern, löschen
/// (Recht <c>system.benutzer</c>). Die Gruppe <see cref="Rechte.RolleAdmin"/> ist geschützt und hat immer alle Rechte.
/// Rechte werden bei jeder Anfrage aus der Datenbank gelesen (<see cref="AuthService.RechteAsync"/>), Änderungen wirken
/// also sofort für alle angemeldeten Benutzer. Protokolliert wird automatisch über den Protokoll-Interceptor.
/// </summary>
public static class Berechtigungsgruppen
{
    public sealed record RolleDto(Guid Id, string Name, IReadOnlyList<string> Rechte, int Benutzer, uint Version, bool Geschuetzt);

    public sealed record RolleRequest(string? Name, IReadOnlyList<string>? Rechte, uint Version = 0);

    public const string AdminGeschuetzt =
        "Die Gruppe „Admin“ ist geschützt: Sie hat immer alle Rechte und kann weder umbenannt noch geändert oder gelöscht werden.";

    public const string SelbstAussperren =
        "Damit würdest du dir selbst die Benutzerverwaltung entziehen – keine andere deiner Gruppen enthält „Benutzer verwalten“.";

    public static void Map(RouteGroupBuilder g)
    {
        g.MapGet("/", ListeAsync);
        g.MapPost("/", AnlegenAsync);
        g.MapPut("/{id:guid}", AendernAsync);
        g.MapDelete("/{id:guid}", LoeschenAsync);
    }

    private static async Task<IResult> ListeAsync(VereinDbContext db, CancellationToken ct)
    {
        var anzahl = await db.KontoRollen.AsNoTracking().GroupBy(r => r.RolleId).Select(x => new { x.Key, N = x.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.N, ct);
        var rollen = await db.Rollen.AsNoTracking().OrderBy(r => r.Name).ToListAsync(ct);
        return Results.Ok(rollen.Select(r => Dto(r, anzahl.GetValueOrDefault(r.Id))));
    }

    private static RolleDto Dto(Rolle r, int benutzer)
    {
        var admin = r.Name == Rechte.RolleAdmin;
        return new RolleDto(r.Id, r.Name, admin ? Rechte.Alle : Sortiert(r.Rechte), benutzer, r.Version, admin);
    }

    /// <summary>In der Reihenfolge von <see cref="Rechte.Alle"/>, ohne Doppelte.</summary>
    private static List<string> Sortiert(IEnumerable<string> rechte)
    {
        var menge = rechte.ToHashSet(StringComparer.Ordinal);
        return Rechte.Alle.Where(menge.Contains).ToList();
    }

    /// <summary>Name und Rechte prüfen: Name nicht leer und eindeutig, nur bekannte Rechte.</summary>
    private static async Task<(string Name, List<string> Rechte, Dictionary<string, string[]>? Fehler)> PruefenAsync(RolleRequest req, Guid? id,
        VereinDbContext db, CancellationToken ct)
    {
        var f = new Dictionary<string, string[]>();
        var name = (req.Name ?? "").Trim();
        if (name.Length == 0)
        {
            f["name"] = ["Bitte einen Namen angeben."];
        }
        else if (name.Length > 100)
        {
            f["name"] = ["Der Name darf höchstens 100 Zeichen lang sein."];
        }
        else if (Rechte.IstAdmin(name))
        {
            f["name"] = ["Der Name „Admin“ ist für die geschützte Admin-Gruppe reserviert."];
        }
        else
        {
            // Wenige Gruppen: Vergleich ohne Groß-/Kleinschreibung im Speicher.
            var andere = await db.Rollen.AsNoTracking().Where(r => r.Id != id).Select(r => r.Name).ToListAsync(ct);
            if (andere.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)))
            {
                f["name"] = [$"Eine Berechtigungsgruppe „{name}“ gibt es schon."];
            }
        }

        var rechte = (req.Rechte ?? []).Select(r => (r ?? "").Trim()).ToList();
        var unbekannt = rechte.Where(r => !Rechte.Alle.Contains(r, StringComparer.Ordinal)).Distinct().ToList();
        if (unbekannt.Count > 0)
        {
            f["rechte"] = [$"Unbekanntes Recht: {string.Join(", ", unbekannt.Select(u => u.Length == 0 ? "(leer)" : u))}."];
        }

        return (name, Sortiert(rechte), f.Count > 0 ? f : null);
    }

    private static async Task<IResult> AnlegenAsync(RolleRequest req, VereinDbContext db, CancellationToken ct)
    {
        var (name, rechte, fehler) = await PruefenAsync(req, null, db, ct);
        if (fehler is not null)
        {
            return Results.ValidationProblem(fehler);
        }

        var r = new Rolle { Name = name, Rechte = rechte };
        db.Rollen.Add(r);
        await db.SaveChangesAsync(ct);
        return Results.Ok(Dto(r, 0));
    }

    private static async Task<IResult> AendernAsync(Guid id, RolleRequest req, ClaimsPrincipal user, VereinDbContext db, TimeProvider clock,
        CancellationToken ct)
    {
        var r = await db.Rollen.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (r is null)
        {
            return Results.NotFound();
        }

        if (r.Name == Rechte.RolleAdmin)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = [AdminGeschuetzt] });
        }

        var (name, rechte, fehler) = await PruefenAsync(req, id, db, ct);
        if (fehler is not null)
        {
            return Results.ValidationProblem(fehler);
        }

        // Sich nicht selbst aussperren: system.benutzer nicht aus der letzten eigenen Gruppe entfernen, die es gewährt.
        if (r.Rechte.Contains(Rechte.SystemBenutzer) && !rechte.Contains(Rechte.SystemBenutzer)
            && await WuerdeAussperrenAsync(db, user.KontoId(), id, clock, ct))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["rechte"] = [SelbstAussperren] });
        }

        db.Entry(r).Property(x => x.Version).OriginalValue = req.Version;
        r.Name = name;
        if (!r.Rechte.SequenceEqual(rechte, StringComparer.Ordinal))
        {
            r.Rechte = rechte;
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Results.Problem("Die Berechtigungsgruppe wurde inzwischen geändert. Bitte neu laden.", statusCode: StatusCodes.Status409Conflict);
        }

        var benutzer = await db.KontoRollen.CountAsync(k => k.RolleId == id, ct);
        return Results.Ok(Dto(r, benutzer));
    }

    /// <summary>Hat das Konto die Rolle <paramref name="rolleId"/> (gültig) und keine andere gültige Gruppe mit <c>system.benutzer</c>?</summary>
    private static async Task<bool> WuerdeAussperrenAsync(VereinDbContext db, Guid kontoId, Guid rolleId, TimeProvider clock, CancellationToken ct)
    {
        var heute = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var eigene = await db.KontoRollen.AsNoTracking()
            .Where(k => k.KontoId == kontoId && (k.GueltigBis == null || k.GueltigBis >= heute))
            .Select(k => new { k.RolleId, k.Rolle!.Name, k.Rolle.Rechte })
            .ToListAsync(ct);
        return eigene.Any(k => k.RolleId == rolleId)
            && !eigene.Any(k => k.RolleId != rolleId && (k.Name == Rechte.RolleAdmin || k.Rechte.Contains(Rechte.SystemBenutzer)));
    }

    private static async Task<IResult> LoeschenAsync(Guid id, VereinDbContext db, CancellationToken ct)
    {
        var r = await db.Rollen.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (r is null)
        {
            return Results.NotFound();
        }

        if (r.Name == Rechte.RolleAdmin)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = [AdminGeschuetzt] });
        }

        var benutzer = await db.KontoRollen.CountAsync(k => k.RolleId == id, ct);
        if (benutzer > 0)
        {
            var wem = benutzer == 1 ? "einem Benutzer" : $"{benutzer} Benutzern";
            return Results.Problem($"Die Berechtigungsgruppe „{r.Name}“ ist noch {wem} zugewiesen und kann nicht gelöscht werden. "
                + "Bitte zuerst die Zuweisung in der Benutzerverwaltung entfernen.", statusCode: StatusCodes.Status409Conflict);
        }

        db.Rollen.Remove(r);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>
    /// Beim Start: Die Gruppe „Admin“ bekommt alle Rechte, die es gibt (auch neu hinzugekommene). So finden auch Abfragen,
    /// die direkt in den gespeicherten Rechten suchen (z. B. Empfänger im Sicherheitskanal), die Admins.
    /// </summary>
    public static async Task AdminAbgleichenAsync(VereinDbContext db, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        var admin = await db.Rollen.FirstOrDefaultAsync(r => r.Name == Rechte.RolleAdmin, ct);
        if (admin is not null && !admin.Rechte.ToHashSet(StringComparer.Ordinal).SetEquals(Rechte.Alle))
        {
            admin.Rechte = [.. Rechte.Alle];
            await db.SaveChangesAsync(ct);
        }
    }
}
