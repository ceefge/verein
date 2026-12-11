using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Auth;
using Verein.Api.Hafen;
using Verein.Api.Mitglieder;
using Verein.Core.Hafen;
using Verein.Core.Mitglieder;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Boote;

/// <summary>
/// Vereinsfremde Boote (Charter, Mitfahrt): jedes Mitglied legt eines an oder fährt bei einem vorhandenen mit und ist dann
/// Verwalter (Crew) mit Logbuch; „aussteigen“ beendet das. Die Boote bleiben zum Wiederverwenden im Bestand.
/// </summary>
public static class Fremdboote
{
    public sealed record FremdbootZeile(Guid Id, string Name, string Typ, string FremdEigner, string Liegeort, decimal Laenge, Guid? HauptbildId,
        int Crew, bool Ich, DateTimeOffset? ZuletztGenutzt, bool Frueher = false);

    public sealed record AnlegenRequest(string? Name, string? Typ, string? FremdEigner, string? Liegeort, decimal? Laenge);

    private static Dictionary<string, string[]> Fehler(string feld, string text) => new() { [feld] = [text] };

    public static void Map(RouteGroupBuilder g)
    {
        g.MapGet("/fremd", ListeAsync);
        g.MapPost("/fremd", AnlegenAsync);
        g.MapPost("/{id:guid}/mitfahren", MitfahrenAsync);
        g.MapPost("/{id:guid}/aussteigen", AussteigenAsync);
    }

    private static Task<Mitglied?> IchAsync(VereinDbContext db, ClaimsPrincipal user, CancellationToken ct)
    {
        var konto = user.KontoId();
        return db.Mitglieder.AsNoTracking().FirstOrDefaultAsync(m => m.KontoId == konto, ct);
    }

    /// <summary>Alle Fremdboote: eigene (aktive Crew) zuerst, dann zuletzt genutzte; mit Suche nach Name, Typ, Eigner/Vercharterer, Ort.</summary>
    private static async Task<IResult> ListeAsync(string? suche, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var heute = zeit.Heute;
        var ich = (await IchAsync(db, user, ct))?.Id;
        var konto = user.KontoId();
        var q = db.Boote.AsNoTracking().Where(b => b.Fremdboot);
        if (!string.IsNullOrWhiteSpace(suche))
        {
            var muster = $"%{suche.Trim().Replace("%", "", StringComparison.Ordinal)}%";
            q = q.Where(b => EF.Functions.ILike(b.Name, muster) || EF.Functions.ILike(b.Typ, muster) || EF.Functions.ILike(b.FremdEigner, muster)
                || EF.Functions.ILike(b.Liegeort, muster));
        }

        var zeilen = await q.Select(b => new
        {
            b.Id, b.Name, b.Typ, b.FremdEigner, b.Liegeort, b.Laenge,
            Bild = db.Bilder.Where(x => x.ObjektTyp == Bild.Boot && x.ObjektId == b.Id && x.Hauptbild).Select(x => (Guid?)x.Id).FirstOrDefault(),
            Crew = db.Bootsleute.Count(bm => bm.BootId == b.Id && bm.Von <= heute && (bm.Bis == null || bm.Bis >= heute)),
            Ich = ich != null && db.Bootsleute.Any(bm => bm.BootId == b.Id && bm.MitgliedId == ich && bm.Von <= heute && (bm.Bis == null || bm.Bis >= heute)),
            // Früher an Bord: alte Crew-Zuordnung oder eigene Einträge in der Bootsakte (z. B. am selben Tag ein- und ausgestiegen).
            Frueher = (ich != null && db.Bootsleute.Any(bm => bm.BootId == b.Id && bm.MitgliedId == ich))
                || db.BootEreignisse.Any(e => e.BootId == b.Id && e.KontoId == konto),
            Zuletzt = db.BootEreignisse.Where(e => e.BootId == b.Id).Max(e => (DateTimeOffset?)e.Zeit),
        }).ToListAsync(ct);
        return Results.Ok(zeilen
            .OrderByDescending(x => x.Ich).ThenByDescending(x => x.Zuletzt).ThenBy(x => x.Name).Take(200)
            .Select(x => new FremdbootZeile(x.Id, x.Name, x.Typ, x.FremdEigner, x.Liegeort, x.Laenge, x.Bild, x.Crew, x.Ich, x.Zuletzt, x.Frueher && !x.Ich)));
    }

    private static async Task<IResult> AnlegenAsync(AnlegenRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        if (await IchAsync(db, user, ct) is not { } m)
        {
            return Results.ValidationProblem(Fehler("name", "Fremdboote können nur Mitglieder anlegen."));
        }

        static string Kurz(string? s, int max) => (s ?? "").Trim() is var t && t.Length > max ? t[..max] : (s ?? "").Trim();
        var name = Kurz(req.Name, 100);
        var eigner = Kurz(req.FremdEigner, 100);
        if (name.Length == 0)
        {
            return Results.ValidationProblem(Fehler("name", "Bitte den Namen des Bootes angeben."));
        }

        if (req.Laenge is < 0 or > 40)
        {
            return Results.ValidationProblem(Fehler("laenge", "Länge in Metern (0–40)."));
        }

        // Wiederverwenden statt doppelt anlegen.
        var doppelt = await db.Boote.AsNoTracking().Where(b => b.Fremdboot && b.Name.ToLower() == name.ToLower() && b.FremdEigner.ToLower() == eigner.ToLower())
            .Select(b => (Guid?)b.Id).FirstOrDefaultAsync(ct);
        if (doppelt is { } vorhanden)
        {
            return Results.Problem($"„{name}“ gibt es schon – bitte dort „Mitfahren“ wählen.", statusCode: StatusCodes.Status409Conflict,
                extensions: new Dictionary<string, object?> { ["bootId"] = vorhanden });
        }

        var boot = new Boot
        {
            Name = name, Typ = Kurz(req.Typ, 100), Fremdboot = true, FremdEigner = eigner, Liegeort = Kurz(req.Liegeort, 200),
            Laenge = req.Laenge ?? 0, Kiel = true,
        };
        db.Boote.Add(boot);
        var heute = zeit.Heute;
        var konto = user.KontoId();
        BootAkte.Eintragen(db, boot.Id, BootEreignisArt.Aenderung,
            $"Vereinsfremdes Boot angelegt: „{name}“{(boot.Typ.Length > 0 ? $", {boot.Typ}" : "")}{(eigner.Length > 0 ? $", Eigner/Vercharterer {eigner}" : "")}.",
            konto, zeit.Jetzt);
        Einsteigen(db, boot, m, heute, konto, zeit.Jetzt);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/boote/{boot.Id}", new { boot.Id });
    }

    private static void Einsteigen(VereinDbContext db, Boot boot, Mitglied m, DateOnly heute, Guid? konto, DateTimeOffset jetzt)
    {
        db.Bootsleute.Add(new Bootsmann { BootId = boot.Id, MitgliedId = m.Id, Rolle = BootsmannRolle.Verwalter, Von = heute });
        BootAkte.Eintragen(db, boot.Id, BootEreignisArt.Bootsleute, $"Crew: {m.Vorname} {m.Nachname} an Bord ab {Historie.Tag(heute)}.", konto, jetzt);
        Historie.Eintragen(db, m.Id, heute, EreignisArt.Liegeplatz, $"Crew auf dem vereinsfremden Boot „{boot.Name}“ ab {Historie.Tag(heute)}.", konto, jetzt);
    }

    /// <summary>Jedes Mitglied darf bei einem Fremdboot einsteigen (Crew = Verwalter); schon an Bord → nichts zu tun.</summary>
    private static async Task<IResult> MitfahrenAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var boot = await db.Boote.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id && b.Fremdboot, ct);
        if (boot is null)
        {
            return Results.NotFound();
        }

        if (await IchAsync(db, user, ct) is not { } m)
        {
            return Results.ValidationProblem(Fehler("bootId", "Mitfahren können nur Mitglieder."));
        }

        var heute = zeit.Heute;
        if (!await db.Bootsleute.AnyAsync(bm => bm.BootId == id && bm.MitgliedId == m.Id && bm.Von <= heute && (bm.Bis == null || bm.Bis >= heute), ct))
        {
            Einsteigen(db, boot, m, heute, user.KontoId(), zeit.Jetzt);
            await db.SaveChangesAsync(ct);
        }

        return Results.NoContent();
    }

    /// <summary>Eigene Crew-Zuordnung zum heutigen Tag beenden; Logbuch und Boot bleiben erhalten.</summary>
    private static async Task<IResult> AussteigenAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var boot = await db.Boote.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id && b.Fremdboot, ct);
        if (boot is null || await IchAsync(db, user, ct) is not { } m)
        {
            return Results.NotFound();
        }

        var heute = zeit.Heute;
        var aktiv = await db.Bootsleute.Where(bm => bm.BootId == id && bm.MitgliedId == m.Id && (bm.Bis == null || bm.Bis >= heute)).ToListAsync(ct);
        if (aktiv.Count == 0)
        {
            return Results.NoContent();
        }

        // Die Crew-Rechte enden sofort (letzter Tag gestern); heute erst eingestiegen → Zuordnung entfällt ganz.
        // Ansehen (Boot, eigenes Logbuch) kann jedes Mitglied weiterhin.
        foreach (var bm in aktiv)
        {
            if (bm.Von >= heute)
            {
                db.Bootsleute.Remove(bm);
            }
            else
            {
                bm.Bis = heute.AddDays(-1);
            }
        }

        var konto = user.KontoId();
        BootAkte.Eintragen(db, id, BootEreignisArt.Bootsleute, $"Crew: {m.Vorname} {m.Nachname} ausgestiegen ({Historie.Tag(heute)}).", konto, zeit.Jetzt);
        Historie.Eintragen(db, m.Id, heute, EreignisArt.Liegeplatz, $"Vom vereinsfremden Boot „{boot.Name}“ ausgestiegen.", konto, zeit.Jetzt);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }
}
