using Verein.Api.Modulsystem;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Auth;
using Verein.Core.Mitglieder;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Mitglieder;

/// <summary>Mitglieder und Gruppen. Immer aktiv – alle anderen Module bauen darauf auf.</summary>
public sealed class MitgliederModul : IVereinModul
{
    public string Key => "mitglieder";

    public string Name => "Mitglieder";

    public bool AlwaysOn => true;

    public sealed record GruppeDto(Guid Id, string Name, string Beschreibung, int Anzahl);

    public sealed record ListeEintrag(Guid Id, int Mitgliedsnummer, string Vorname, string Nachname, string Ort, string Email,
        DateOnly Eintritt, DateOnly? Austritt, bool HatKonto, IReadOnlyList<string> Gruppen);

    public sealed record Seite<T>(IReadOnlyList<T> Eintraege, int Gesamt, int SeiteNr, int Groesse);

    public sealed record MitgliedDto(Guid Id, int Mitgliedsnummer, string Vorname, string Nachname, DateOnly? Geburtsdatum,
        string Strasse, string Plz, string Ort, string Email, string Telefon, DateOnly Eintritt, DateOnly? Austritt,
        bool HatKonto, IReadOnlyList<Guid> GruppenIds, uint Version, bool DarfBearbeiten);

    public sealed record MitgliedRequest(string? Vorname, string? Nachname, DateOnly? Geburtsdatum, string? Strasse, string? Plz,
        string? Ort, string? Email, string? Telefon, DateOnly? Eintritt, DateOnly? Austritt, IReadOnlyList<Guid>? GruppenIds, uint Version);

    public void MapEndpoints(RouteGroupBuilder group)
    {
        ArgumentNullException.ThrowIfNull(group);

        group.MapGet("/", ListeAsync).RequireRecht(Rechte.MitgliederLesen);
        group.MapGet("/gruppen", GruppenAsync);
        group.MapGet("/ich", async (ClaimsPrincipal user, VereinDbContext db, CancellationToken ct) =>
        {
            var id = user.KontoId();
            var m = await db.Mitglieder.AsNoTracking().Include(x => x.Gruppen).FirstOrDefaultAsync(x => x.KontoId == id, ct);
            return m is null ? Results.NotFound() : Results.Ok(Dto(m, darfBearbeiten: true));
        });
        group.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, VereinDbContext db, CancellationToken ct) =>
        {
            var m = await db.Mitglieder.AsNoTracking().Include(x => x.Gruppen).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (m is null || !(user.HatRecht(Rechte.MitgliederLesen) || m.KontoId == user.KontoId()))
            {
                return Results.NotFound();
            }

            return Results.Ok(Dto(m, user.HatRecht(Rechte.MitgliederBearbeiten) || m.KontoId == user.KontoId()));
        });
        group.MapPost("/", AnlegenAsync).RequireRecht(Rechte.MitgliederBearbeiten);
        group.MapPut("/{id:guid}", AendernAsync);
    }

    private static async Task<IResult> ListeAsync(VereinDbContext db, string? suche, Guid? gruppe, string? status,
        int seite = 1, int groesse = 50, CancellationToken ct = default)
    {
        groesse = Math.Clamp(groesse, 10, 200);
        seite = Math.Max(1, seite);
        var heute = DateOnly.FromDateTime(DateTime.Today);

        var q = db.Mitglieder.AsNoTracking();
        q = status switch
        {
            "ausgetreten" => q.Where(m => m.Austritt != null && m.Austritt < heute),
            "alle" => q,
            _ => q.Where(m => m.Austritt == null || m.Austritt >= heute),
        };

        if (gruppe is { } g)
        {
            q = q.Where(m => m.Gruppen.Any(z => z.GruppeId == g));
        }

        if (!string.IsNullOrWhiteSpace(suche))
        {
            var s = suche.Trim();
            if (int.TryParse(s, out var nr))
            {
                q = q.Where(m => m.Mitgliedsnummer == nr);
            }
            else
            {
                var muster = $"%{s.Replace("%", "", StringComparison.Ordinal)}%";
                q = q.Where(m => EF.Functions.ILike(m.Nachname, muster) || EF.Functions.ILike(m.Vorname, muster)
                    || EF.Functions.ILike(m.Vorname + " " + m.Nachname, muster) || EF.Functions.ILike(m.Email, muster)
                    || EF.Functions.ILike(m.Ort, muster));
            }
        }

        var gesamt = await q.CountAsync(ct);
        var eintraege = await q.OrderBy(m => m.Nachname).ThenBy(m => m.Vorname).ThenBy(m => m.Mitgliedsnummer)
            .Skip((seite - 1) * groesse).Take(groesse)
            .Select(m => new ListeEintrag(m.Id, m.Mitgliedsnummer, m.Vorname, m.Nachname, m.Ort, m.Email, m.Eintritt, m.Austritt,
                m.KontoId != null, m.Gruppen.Select(z => z.Gruppe!.Name).Order().ToList()))
            .ToListAsync(ct);
        return Results.Ok(new Seite<ListeEintrag>(eintraege, gesamt, seite, groesse));
    }

    private static async Task<IResult> GruppenAsync(VereinDbContext db, CancellationToken ct) =>
        Results.Ok(await db.Gruppen.AsNoTracking().OrderBy(g => g.Name)
            .Select(g => new GruppeDto(g.Id, g.Name, g.Beschreibung, db.GruppenZugehoerigkeiten.Count(z => z.GruppeId == g.Id)))
            .ToListAsync(ct));

    private static async Task<IResult> AnlegenAsync(MitgliedRequest req, VereinDbContext db, CancellationToken ct)
    {
        if (Pruefen(req) is { } fehler)
        {
            return Results.ValidationProblem(fehler);
        }

        var nummer = (await db.Mitglieder.MaxAsync(m => (int?)m.Mitgliedsnummer, ct) ?? 1000) + 1;
        var m = new Mitglied { Vorname = "", Nachname = "", Mitgliedsnummer = nummer };
        Uebernehmen(m, req, alles: true);
        db.Mitglieder.Add(m);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/mitglieder/{m.Id}", new { m.Id });
    }

    private static async Task<IResult> AendernAsync(Guid id, MitgliedRequest req, ClaimsPrincipal user, VereinDbContext db, CancellationToken ct)
    {
        var m = await db.Mitglieder.Include(x => x.Gruppen).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (m is null)
        {
            return Results.NotFound();
        }

        var alles = user.HatRecht(Rechte.MitgliederBearbeiten);
        if (!alles && m.KontoId != user.KontoId())
        {
            return Results.Forbid();
        }

        if (Pruefen(req) is { } fehler)
        {
            return Results.ValidationProblem(fehler);
        }

        // Optimistische Nebenläufigkeit: Version aus dem Formular gegen xmin prüfen.
        db.Entry(m).Property(x => x.Version).OriginalValue = req.Version;
        Uebernehmen(m, req, alles);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Results.Problem("Der Datensatz wurde inzwischen von jemand anderem geändert. Bitte neu laden.",
                statusCode: StatusCodes.Status409Conflict);
        }

        return Results.NoContent();
    }

    private static Dictionary<string, string[]>? Pruefen(MitgliedRequest req)
    {
        var fehler = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(req.Vorname))
        {
            fehler["vorname"] = ["Bitte den Vornamen angeben."];
        }

        if (string.IsNullOrWhiteSpace(req.Nachname))
        {
            fehler["nachname"] = ["Bitte den Nachnamen angeben."];
        }

        if (req.Austritt is { } a && req.Eintritt is { } e && a < e)
        {
            fehler["austritt"] = ["Der Austritt liegt vor dem Eintritt."];
        }

        return fehler.Count > 0 ? fehler : null;
    }

    /// <summary>Ohne Recht „bearbeiten“ (eigener Datensatz) nur Kontaktdaten.</summary>
    private static void Uebernehmen(Mitglied m, MitgliedRequest req, bool alles)
    {
        m.Strasse = (req.Strasse ?? "").Trim();
        m.Plz = (req.Plz ?? "").Trim();
        m.Ort = (req.Ort ?? "").Trim();
        m.Email = (req.Email ?? "").Trim();
        m.Telefon = (req.Telefon ?? "").Trim();
        if (!alles)
        {
            return;
        }

        m.Vorname = req.Vorname!.Trim();
        m.Nachname = req.Nachname!.Trim();
        m.Geburtsdatum = req.Geburtsdatum;
        m.Eintritt = req.Eintritt ?? DateOnly.FromDateTime(DateTime.Today);
        m.Austritt = req.Austritt;
        if (req.GruppenIds is { } ids)
        {
            m.Gruppen.RemoveAll(z => !ids.Contains(z.GruppeId));
            foreach (var gid in ids.Where(gid => m.Gruppen.All(z => z.GruppeId != gid)))
            {
                m.Gruppen.Add(new GruppenZugehoerigkeit { MitgliedId = m.Id, GruppeId = gid });
            }
        }
    }

    private static MitgliedDto Dto(Mitglied m, bool darfBearbeiten) =>
        new(m.Id, m.Mitgliedsnummer, m.Vorname, m.Nachname, m.Geburtsdatum, m.Strasse, m.Plz, m.Ort, m.Email, m.Telefon,
            m.Eintritt, m.Austritt, m.KontoId != null, m.Gruppen.Select(z => z.GruppeId).ToList(), m.Version, darfBearbeiten);
}
