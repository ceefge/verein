using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Auth;
using Verein.Api.Hafen;
using Verein.Core.Hafen;
using Verein.Data;

namespace Verein.Api.Boote;

/// <summary>
/// An Bord: Jedes Mitglied steigt bei jedem Boot ein und aus (Zeitpunkt änderbar, optional Position) – außer der Verwalter
/// hat das in den Bootsdaten auf Verwalter beschränkt. Verwalter (Eigner, Bootsverwalter, Bootsleute, Crew) tragen
/// Mitfahrer ein und beenden die Fahrt („Fahrt Ende“: alle von Bord). Jeder Wechsel steht im Logbuch des Bootes (Art „An Bord“);
/// war die Fahrt aufgezeichnet, kommt beim Aussteigen ein Logbucheintrag „Fahrt“ dazu (<see cref="Fahrten"/>).
/// </summary>
public static class Bord
{
    public sealed record MitfahrerDto(Guid Id, string Name, bool Gast, Guid? MitgliedId, DateTimeOffset Ein, double? Breite, double? Laenge);

    /// <summary><c>Ich</c> = meine laufende Mitfahrt; <c>DarfSelbst</c> = selbst ein-/aussteigen; <c>DarfEintragen</c> = Mitfahrer eintragen.</summary>
    public sealed record BordDto(IReadOnlyList<MitfahrerDto> AnBord, Guid? Ich, bool DarfSelbst, bool DarfEintragen, bool NurVerwalter,
        string? WoandersAnBord, BordModus Modus = BordModus.Alle);

    public sealed record SteigenRequest(DateTimeOffset? Zeit = null, double? Breite = null, double? Laenge = null);

    public sealed record MitfahrerRequest(Guid? MitgliedId, string? Gast, Guid? KontoId = null, DateTimeOffset? Zeit = null, double? Breite = null, double? Laenge = null);

    private static Dictionary<string, string[]> Fehler(string feld, string text) => new() { [feld] = [text] };

    public static void Map(RouteGroupBuilder g)
    {
        g.MapGet("/{id:guid}/bord", StandAsync);
        g.MapPost("/{id:guid}/bord/einsteigen", EinsteigenAsync);
        g.MapPost("/{id:guid}/bord/aussteigen", AussteigenAsync);
        g.MapPost("/{id:guid}/bord", MitfahrerAsync);
        g.MapPost("/{id:guid}/bord/{fid:guid}/aussteigen", MitfahrerAussteigenAsync);
        g.MapPost("/{id:guid}/bord/ende", FahrtEndeAsync);
    }

    private sealed record Lage(Boot Boot, bool Verwalter, Guid? MitgliedId, string Name);

    /// <summary>Boot und Rolle des Benutzers; <c>null</c>, wenn es das Boot nicht gibt.</summary>
    private static async Task<Lage?> LageAsync(VereinDbContext db, ClaimsPrincipal user, Guid id, Vereinszeit zeit, CancellationToken ct)
    {
        var z = await BootAkte.ZugriffAsync(db, user, id, zeit.Heute, ct);
        var boot = z?.Boot ?? await db.Boote.FirstOrDefaultAsync(b => b.Id == id, ct);
        if (boot is null)
        {
            return null;
        }

        var konto = user.KontoId();
        var ich = await db.Mitglieder.AsNoTracking().Where(m => m.KontoId == konto).Select(m => new { m.Id, Name = m.Vorname + " " + m.Nachname })
            .FirstOrDefaultAsync(ct);
        // Verwalter: wer das Boot bearbeiten darf (Eigner, Bootsverwalter/Miteigentümer, Bootsleute, Crew, Boote-Bearbeiter).
        return new Lage(boot, z?.Bearbeiten == true, ich?.Id, ich?.Name ?? "");
    }

    private static string? PositionFehler(double? breite, double? laenge) =>
        breite is < -90 or > 90 || laenge is < -180 or > 180 || (breite is null) != (laenge is null) ? "Ungültige Position." : null;

    private static string? ZeitFehler(DateTimeOffset t, DateTimeOffset jetzt) =>
        t > jetzt.AddMinutes(5) ? "Der Zeitpunkt darf nicht in der Zukunft liegen." : t.Year < 1950 ? "Ungültiger Zeitpunkt." : null;

    private static double? Runden(double? w) => w is { } x ? Math.Round(x, 6) : null;

    private static void Eintragen(VereinDbContext db, Guid bootId, string text, Guid konto, DateTimeOffset zeit, double? breite, double? laenge,
        DateTimeOffset jetzt) =>
        db.BootEreignisse.Add(new BootEreignis
        {
            BootId = bootId, Art = BootEreignisArt.Bord, KontoId = konto, Zeit = zeit, Text = text, Breite = Runden(breite), Laenge = Runden(laenge),
            Eingetragen = Math.Abs((zeit - jetzt).TotalMinutes) > 1 ? jetzt : null,
        });

    private static async Task<IResult> StandAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        if (await LageAsync(db, user, id, zeit, ct) is not { } l)
        {
            return Results.NotFound();
        }

        var liste = await (from f in db.Mitfahrten.AsNoTracking()
                           join m in db.Mitglieder on f.MitgliedId equals m.Id into mm
                           from m in mm.DefaultIfEmpty()
                           where f.BootId == id && f.Aus == null
                           orderby f.Ein
                           select new MitfahrerDto(f.Id, m != null ? m.Vorname + " " + m.Nachname : f.Gast, m == null, f.MitgliedId, f.Ein,
                               f.EinBreite, f.EinLaenge)).ToListAsync(ct);
        var ich = l.MitgliedId is { } mid ? liste.FirstOrDefault(x => x.MitgliedId == mid)?.Id : null;
        var woanders = l.MitgliedId is { } mid2 && ich is null
            ? await (from f in db.Mitfahrten join b in db.Boote on f.BootId equals b.Id
                     where f.MitgliedId == mid2 && f.Aus == null select b.Name).FirstOrDefaultAsync(ct)
            : null;
        var aus = l.Boot.Bord == BordModus.Aus;
        var darfSelbst = !aus && l.MitgliedId is not null && (l.Boot.Bord == BordModus.Alle || l.Verwalter);
        return Results.Ok(new BordDto(liste, ich, darfSelbst, l.Verwalter, l.Boot.Bord == BordModus.NurVerwalter, woanders, l.Boot.Bord));
    }

    private static async Task<IResult> EinsteigenAsync(Guid id, SteigenRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        CancellationToken ct)
    {
        if (await LageAsync(db, user, id, zeit, ct) is not { } l)
        {
            return Results.NotFound();
        }

        if (l.MitgliedId is not { } mid)
        {
            return Results.ValidationProblem(Fehler("bootId", "Einsteigen können nur Mitglieder."));
        }

        if (l.Boot.Bord == BordModus.Aus)
        {
            return Results.ValidationProblem(Fehler("bootId", "Für dieses Boot wird Ein- und Aussteigen nicht angeboten."));
        }

        if (l.Boot.Bord == BordModus.NurVerwalter && !l.Verwalter)
        {
            return Results.ValidationProblem(Fehler("bootId", "Bei diesem Boot tragen die Bootsverwalter ein, wer an Bord ist."));
        }

        var t = req.Zeit ?? zeit.Jetzt;
        if ((ZeitFehler(t, zeit.Jetzt) ?? PositionFehler(req.Breite, req.Laenge)) is { } f)
        {
            return Results.ValidationProblem(Fehler("zeit", f));
        }

        var laufend = await (from x in db.Mitfahrten join b in db.Boote on x.BootId equals b.Id
                             where x.MitgliedId == mid && x.Aus == null select new { x.BootId, b.Name }).FirstOrDefaultAsync(ct);
        if (laufend is not null)
        {
            return Results.Problem(laufend.BootId == id ? "Du bist schon an Bord." : $"Du bist noch an Bord von „{laufend.Name}“ – bitte erst dort aussteigen.",
                statusCode: StatusCodes.Status409Conflict);
        }

        db.Mitfahrten.Add(new Mitfahrt { BootId = id, MitgliedId = mid, Ein = t, EinBreite = Runden(req.Breite), EinLaenge = Runden(req.Laenge), KontoId = user.KontoId() });
        Eintragen(db, id, $"⛵ an Bord: {l.Name}", user.KontoId(), t, req.Breite, req.Laenge, zeit.Jetzt);
        await db.SaveChangesAsync(ct);
        return await StandAsync(id, user, db, zeit, ct);
    }

    private static async Task<IResult> AussteigenAsync(Guid id, SteigenRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        CancellationToken ct)
    {
        if (await LageAsync(db, user, id, zeit, ct) is not { MitgliedId: { } mid })
        {
            return Results.NotFound();
        }

        var f = await db.Mitfahrten.FirstOrDefaultAsync(x => x.BootId == id && x.MitgliedId == mid && x.Aus == null, ct);
        return f is null ? Results.NotFound() : await BeendenAsync(f, req, user, db, zeit, ct);
    }

    /// <summary>Verwalter tragen Mitfahrer ein: Mitglied (aus der Suche) oder Gast mit freiem Namen.</summary>
    private static async Task<IResult> MitfahrerAsync(Guid id, MitfahrerRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        CancellationToken ct)
    {
        if (await LageAsync(db, user, id, zeit, ct) is not { } l)
        {
            return Results.NotFound();
        }

        if (!l.Verwalter)
        {
            return Results.Forbid();
        }

        if (l.Boot.Bord == BordModus.Aus)
        {
            return Results.ValidationProblem(Fehler("bootId", "Für dieses Boot wird Ein- und Aussteigen nicht angeboten."));
        }

        var t = req.Zeit ?? zeit.Jetzt;
        if ((ZeitFehler(t, zeit.Jetzt) ?? PositionFehler(req.Breite, req.Laenge)) is { } fehler)
        {
            return Results.ValidationProblem(Fehler("zeit", fehler));
        }

        var gast = (req.Gast ?? "").Trim();
        string name;
        // Mitglied direkt oder über sein Konto (Personensuche).
        var mitgliedId = req.MitgliedId ?? (req.KontoId is { } kid
            ? await db.Mitglieder.Where(m => m.KontoId == kid).Select(m => (Guid?)m.Id).FirstOrDefaultAsync(ct)
            : null);
        if (req.KontoId is not null && mitgliedId is null)
        {
            return Results.ValidationProblem(Fehler("mitgliedId", "Zu diesem Konto gibt es kein Mitglied."));
        }

        if (mitgliedId is { } mid)
        {
            var m = await db.Mitglieder.AsNoTracking().FirstOrDefaultAsync(x => x.Id == mid, ct);
            if (m is null)
            {
                return Results.ValidationProblem(Fehler("mitgliedId", "Bitte ein Mitglied wählen."));
            }

            var laufend = await (from x in db.Mitfahrten join b in db.Boote on x.BootId equals b.Id
                                 where x.MitgliedId == mid && x.Aus == null select b.Name).FirstOrDefaultAsync(ct);
            if (laufend is not null)
            {
                return Results.Problem($"{m.Vorname} {m.Nachname} ist schon an Bord von „{laufend}“.", statusCode: StatusCodes.Status409Conflict);
            }

            name = $"{m.Vorname} {m.Nachname}";
            gast = "";
        }
        else if (gast.Length is > 0 and <= Mitfahrt.MaxGast)
        {
            name = $"{gast} (Gast)";
        }
        else
        {
            return Results.ValidationProblem(Fehler("gast", $"Mitglied wählen oder den Namen des Gastes eingeben (bis {Mitfahrt.MaxGast} Zeichen)."));
        }

        db.Mitfahrten.Add(new Mitfahrt
        {
            BootId = id, MitgliedId = mitgliedId, Gast = gast, Ein = t, EinBreite = Runden(req.Breite), EinLaenge = Runden(req.Laenge), KontoId = user.KontoId(),
        });
        Eintragen(db, id, $"⛵ an Bord: {name}", user.KontoId(), t, req.Breite, req.Laenge, zeit.Jetzt);
        await db.SaveChangesAsync(ct);
        return await StandAsync(id, user, db, zeit, ct);
    }

    /// <summary>Mitfahrer von Bord: Verwalter für alle, sonst nur die eigene Mitfahrt.</summary>
    private static async Task<IResult> MitfahrerAussteigenAsync(Guid id, Guid fid, SteigenRequest req, ClaimsPrincipal user, VereinDbContext db,
        Vereinszeit zeit, CancellationToken ct)
    {
        if (await LageAsync(db, user, id, zeit, ct) is not { } l)
        {
            return Results.NotFound();
        }

        var f = await db.Mitfahrten.FirstOrDefaultAsync(x => x.Id == fid && x.BootId == id && x.Aus == null, ct);
        if (f is null)
        {
            return Results.NotFound();
        }

        return !l.Verwalter && (l.MitgliedId is null || f.MitgliedId != l.MitgliedId)
            ? Results.Forbid()
            : await BeendenAsync(f, req, user, db, zeit, ct);
    }

    /// <summary>
    /// Fahrt Ende: Ein Fahrer (Eigner, Verwalter, Bootsleute, Eingewiesene) bringt alle an Bord zugleich von Bord – ein
    /// Logbucheintrag mit allen Namen.
    /// </summary>
    private static async Task<IResult> FahrtEndeAsync(Guid id, SteigenRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        CancellationToken ct)
    {
        if (await LageAsync(db, user, id, zeit, ct) is not { } l)
        {
            return Results.NotFound();
        }

        if (!l.Verwalter)
        {
            return Results.Forbid();
        }

        var t = req.Zeit ?? zeit.Jetzt;
        if ((ZeitFehler(t, zeit.Jetzt) ?? PositionFehler(req.Breite, req.Laenge)) is { } fehler)
        {
            return Results.ValidationProblem(Fehler("zeit", fehler));
        }

        var liste = await (from f in db.Mitfahrten
                           join m in db.Mitglieder on f.MitgliedId equals m.Id into mm
                           from m in mm.DefaultIfEmpty()
                           where f.BootId == id && f.Aus == null
                           orderby f.Ein
                           select new { f, Name = m != null ? m.Vorname + " " + m.Nachname : f.Gast + " (Gast)" }).ToListAsync(ct);
        if (liste.Count == 0)
        {
            return Results.ValidationProblem(Fehler("bootId", "Es ist niemand an Bord."));
        }

        if (t < liste.Max(x => x.f.Ein))
        {
            return Results.ValidationProblem(Fehler("zeit", "Das Fahrtende kann nicht vor dem letzten Einsteigen liegen."));
        }

        foreach (var x in liste)
        {
            x.f.Aus = t;
            x.f.AusBreite = Runden(req.Breite);
            x.f.AusLaenge = Runden(req.Laenge);
            await Fahrten.LogbuchAsync(db, x.f, zeit, ct);
        }

        Eintragen(db, id, $"⛵ Fahrt Ende – von Bord: {string.Join(", ", liste.Select(x => x.Name))}", user.KontoId(), t, req.Breite, req.Laenge,
            zeit.Jetzt);
        await db.SaveChangesAsync(ct);
        return await StandAsync(id, user, db, zeit, ct);
    }

    private static async Task<IResult> BeendenAsync(Mitfahrt f, SteigenRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        CancellationToken ct)
    {
        var t = req.Zeit ?? zeit.Jetzt;
        if ((ZeitFehler(t, zeit.Jetzt) ?? PositionFehler(req.Breite, req.Laenge)) is { } fehler)
        {
            return Results.ValidationProblem(Fehler("zeit", fehler));
        }

        if (t < f.Ein)
        {
            return Results.ValidationProblem(Fehler("zeit", "Aussteigen kann nicht vor dem Einsteigen liegen."));
        }

        var name = f.MitgliedId is { } mid
            ? await db.Mitglieder.Where(m => m.Id == mid).Select(m => m.Vorname + " " + m.Nachname).FirstAsync(ct)
            : $"{f.Gast} (Gast)";
        f.Aus = t;
        f.AusBreite = Runden(req.Breite);
        f.AusLaenge = Runden(req.Laenge);
        Eintragen(db, f.BootId, $"⛵ von Bord: {name}", user.KontoId(), t, req.Breite, req.Laenge, zeit.Jetzt);
        await Fahrten.LogbuchAsync(db, f, zeit, ct);
        await db.SaveChangesAsync(ct);
        return await StandAsync(f.BootId, user, db, zeit, ct);
    }
}
