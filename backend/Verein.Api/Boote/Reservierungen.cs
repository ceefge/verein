using System.Globalization;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Auth;
using Verein.Api.Hafen;
using Verein.Core.Hafen;
using Verein.Data;

namespace Verein.Api.Boote;

/// <summary>
/// Reservierungen für Boote, die als reservierbar markiert sind (<see cref="Boot.Reservierbar"/>). Vereinsboot: sehen jedes Mitglied;
/// reservieren Bootsleute einschließlich Eingewiesener für sich; Bootsmann, Stellvertretung und Boote-Bearbeiter
/// (<see cref="BootAkte.Zugriff.Einweisen"/>) auch für andere und löschen fremde Reservierungen. Privat- und Fremdboot: sehen, wer das
/// Boot sieht; Eigner und Mit-Verwalter reservieren für sich und füreinander. Jede Änderung steht in der Historie.
/// </summary>
public static class Reservierungen
{
    public sealed record ReservierungDto(Guid Id, Guid MitgliedId, string Name, DateTimeOffset Von, DateTimeOffset Bis, string Bemerkung, bool Eigene,
        bool DarfLoeschen);

    public sealed record PersonDto(Guid MitgliedId, string Name, [property: System.Text.Json.Serialization.JsonIgnore] string Nachname = "",
        [property: System.Text.Json.Serialization.JsonIgnore] string Vorname = "");

    /// <param name="Berechtigte">Nur mit <c>DarfFuerAndere</c>: für wen reserviert werden kann.</param>
    public sealed record ListeDto(IReadOnlyList<ReservierungDto> Reservierungen, bool DarfReservieren, bool DarfFuerAndere, Guid? Ich,
        IReadOnlyList<PersonDto> Berechtigte);

    /// <summary>Reservierung im Vereinskalender: mit Boot, damit sie neben den Terminen steht.</summary>
    public sealed record KalenderDto(Guid Id, Guid BootId, string Boot, Guid MitgliedId, string Name, DateTimeOffset Von, DateTimeOffset Bis,
        string Bemerkung, bool Eigene);

    public sealed record AnlegenRequest(DateTimeOffset Von, DateTimeOffset Bis, Guid? MitgliedId = null, string? Bemerkung = null);

    public static void Map(RouteGroupBuilder g)
    {
        ArgumentNullException.ThrowIfNull(g);
        g.MapGet("/reservierungen", (DateTimeOffset von, DateTimeOffset bis, bool? nurMeine, ClaimsPrincipal user, VereinDbContext db,
            Vereinszeit zeit, CancellationToken ct) => KalenderListeAsync(von, bis, nurMeine == true, user, db, zeit, ct));
        g.MapGet("/{id:guid}/reservierungen", ListeAsync);
        g.MapPost("/{id:guid}/reservierungen", AnlegenAsync);
        g.MapDelete("/{id:guid}/reservierungen/{rid:guid}", LoeschenAsync);
    }

    private static Dictionary<string, string[]> Fehler(string feld, string text) => new() { [feld] = [text] };

    private sealed record Lage(Boot Boot, Guid? Ich, bool Reservieren, bool FuerAndere);

    /// <summary><c>null</c>, wenn das Boot nicht reservierbar ist oder der Benutzer es nicht sehen darf.</summary>
    private static async Task<Lage?> LageAsync(VereinDbContext db, ClaimsPrincipal user, Guid id, Vereinszeit zeit, CancellationToken ct)
    {
        var boot = await db.Boote.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, ct);
        if (boot is null || !boot.Reservierbar)
        {
            return null;
        }

        var konto = user.KontoId();
        var ich = await db.Mitglieder.Where(m => m.KontoId == konto).Select(m => (Guid?)m.Id).FirstOrDefaultAsync(ct);
        var z = await BootAkte.ZugriffAsync(db, user, id, zeit.Heute, ct);
        if (boot.Vereinsboot)
        {
            // Vereinsboot: Bootsleute (auch Eingewiesene) für sich selbst; Boote-Bearbeiter, Bootsmann und Stellvertretung auch für andere.
            var fuerAndere = z?.Einweisen == true;
            var selbst = ich is not null && await BootAkte.IstBootsmannAsync(db, user, id, zeit.Heute, ct);
            return new Lage(boot, ich, selbst || fuerAndere, fuerAndere);
        }

        // Privat- und Fremdboot: nur wer das Boot sieht. Eigner und Mit-Verwalter reservieren für sich und füreinander, Boote-Bearbeiter für sie.
        if (z is null)
        {
            return null;
        }

        var berechtigt = ich is { } i && (await BerechtigteAsync(db, boot, zeit.Heute, ct)).Any(p => p.MitgliedId == i);
        return new Lage(boot, ich, berechtigt || z.Verwalten, berechtigt || z.Verwalten);
    }

    /// <summary>
    /// Wer das Boot reservieren darf bzw. für wen reserviert werden kann: beim Vereinsboot die aktiven Bootsleute aller Rollen
    /// (einschließlich Eingewiesener), sonst der Eigner und die aktiven Mit-Verwalter (Bootsverwalter, Miteigentümer, Crew).
    /// </summary>
    private static async Task<List<PersonDto>> BerechtigteAsync(VereinDbContext db, Boot boot, DateOnly heute, CancellationToken ct)
    {
        var leute = await (from bm in db.Bootsleute
                           join m in db.Mitglieder on bm.MitgliedId equals m.Id
                           where bm.BootId == boot.Id && bm.Von <= heute && (bm.Bis == null || bm.Bis >= heute)
                                 && (boot.Vereinsboot || bm.Rolle == BootsmannRolle.Verwalter || bm.Rolle == BootsmannRolle.Miteigentuemer)
                           select new PersonDto(m.Id, m.Vorname + " " + m.Nachname, m.Nachname, m.Vorname)).ToListAsync(ct);
        if (!boot.Vereinsboot && boot.EignerId is { } e)
        {
            leute.AddRange(await db.Mitglieder.Where(m => m.Id == e)
                .Select(m => new PersonDto(m.Id, m.Vorname + " " + m.Nachname, m.Nachname, m.Vorname)).ToListAsync(ct));
        }

        return leute.DistinctBy(p => p.MitgliedId).OrderBy(p => p.Nachname, StringComparer.CurrentCulture)
            .ThenBy(p => p.Vorname, StringComparer.CurrentCulture).ToList();
    }

    private static async Task<IResult> KalenderListeAsync(DateTimeOffset von, DateTimeOffset bis, bool nurMeine, ClaimsPrincipal user,
        VereinDbContext db, Vereinszeit zeit, CancellationToken ct) =>
        bis <= von || bis - von > TimeSpan.FromDays(400)
            ? Results.Problem("Ungültiger Zeitraum.", statusCode: StatusCodes.Status400BadRequest)
            : Results.Ok(await KalenderAsync(db, user, von, bis, nurMeine, zeit.Heute, ct));

    /// <summary>
    /// Reservierungen im Zeitraum, die der Benutzer sehen darf: an reservierbaren Vereinsbooten alle, an anderen Booten nur, wenn er
    /// das Boot sieht (Eigner, Mit-Verwalter, Boote-Leser). <paramref name="nurMeine"/>: nur Reservierungen für ihn selbst.
    /// </summary>
    internal static async Task<List<KalenderDto>> KalenderAsync(VereinDbContext db, ClaimsPrincipal user, DateTimeOffset von, DateTimeOffset bis,
        bool nurMeine, DateOnly heute, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        var konto = user.KontoId();
        var ich = await db.Mitglieder.Where(m => m.KontoId == konto).Select(m => (Guid?)m.Id).FirstOrDefaultAsync(ct);
        if (nurMeine && ich is null)
        {
            return [];
        }

        var liste = await (from r in db.Reservierungen.AsNoTracking()
                           join b in db.Boote on r.BootId equals b.Id
                           join m in db.Mitglieder on r.MitgliedId equals m.Id
                           where b.Reservierbar && r.Von < bis && r.Bis > von && (!nurMeine || r.MitgliedId == ich)
                           orderby r.Von
                           select new { r, Boot = b.Name, b.Vereinsboot, Name = m.Vorname + " " + m.Nachname }).ToListAsync(ct);
        var sichtbar = new Dictionary<Guid, bool>();
        foreach (var bootId in liste.Where(x => !x.Vereinsboot).Select(x => x.r.BootId).Distinct())
        {
            sichtbar[bootId] = await BootAkte.ZugriffAsync(db, user, bootId, heute, ct) is not null;
        }

        return liste.Where(x => x.Vereinsboot || sichtbar[x.r.BootId])
            .Select(x => new KalenderDto(x.r.Id, x.r.BootId, x.Boot, x.r.MitgliedId, x.Name, x.r.Von, x.r.Bis, x.r.Bemerkung, x.r.MitgliedId == ich))
            .ToList();
    }

    private static async Task<IResult> ListeAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        if (await LageAsync(db, user, id, zeit, ct) is not { } l)
        {
            return Results.NotFound();
        }

        var jetzt = zeit.Jetzt;
        var liste = await (from r in db.Reservierungen.AsNoTracking()
                           join m in db.Mitglieder on r.MitgliedId equals m.Id
                           where r.BootId == id && r.Bis > jetzt
                           orderby r.Von
                           select new { r, Name = m.Vorname + " " + m.Nachname }).ToListAsync(ct);
        var konto = user.KontoId();
        var dtos = liste.Select(x => new ReservierungDto(x.r.Id, x.r.MitgliedId, x.Name, x.r.Von, x.r.Bis, x.r.Bemerkung, x.r.MitgliedId == l.Ich,
            l.FuerAndere || x.r.MitgliedId == l.Ich || x.r.ErstelltVon == konto)).ToList();
        var berechtigte = l.FuerAndere ? await BerechtigteAsync(db, l.Boot, zeit.Heute, ct) : [];
        return Results.Ok(new ListeDto(dtos, l.Reservieren, l.FuerAndere, l.Ich, berechtigte));
    }

    private static string Zeitraum(DateTimeOffset von, DateTimeOffset bis, TimeZoneInfo zone)
    {
        var de = CultureInfo.GetCultureInfo("de-DE");
        var v = TimeZoneInfo.ConvertTime(von, zone);
        var b = TimeZoneInfo.ConvertTime(bis, zone);
        return v.Date == b.Date
            ? $"{v.ToString("ddd dd.MM.yyyy HH:mm", de)} – {b.ToString("HH:mm", de)}"
            : $"{v.ToString("ddd dd.MM.yyyy HH:mm", de)} – {b.ToString("ddd dd.MM.yyyy HH:mm", de)}";
    }

    private static async Task<IResult> AnlegenAsync(Guid id, AnlegenRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        CancellationToken ct)
    {
        if (await LageAsync(db, user, id, zeit, ct) is not { } l)
        {
            return Results.NotFound();
        }

        if (!l.Reservieren)
        {
            return Results.Forbid();
        }

        var fuer = req.MitgliedId ?? l.Ich;
        if (fuer is not { } mitgliedId)
        {
            return Results.ValidationProblem(Fehler("mitgliedId", "Bitte angeben, für wen reserviert wird."));
        }

        if (mitgliedId != l.Ich && !l.FuerAndere)
        {
            return Results.Forbid();
        }

        // Auch Boote-Bearbeiter reservieren nur für jemanden, der das Boot führen darf (sich selbst nur, wenn eingewiesen).
        if (!(await BerechtigteAsync(db, l.Boot, zeit.Heute, ct)).Any(p => p.MitgliedId == mitgliedId))
        {
            return Results.ValidationProblem(Fehler("mitgliedId", l.Boot.Vereinsboot
                ? "Reservieren lässt sich nur für Mitglieder, die das Boot führen dürfen (Bootsleute und Eingewiesene)."
                : "Reservieren lässt sich nur für den Eigner und die Mit-Verwalter des Bootes."));
        }

        var bemerkung = (req.Bemerkung ?? "").Trim();
        if (bemerkung.Length > Reservierung.MaxBemerkung)
        {
            return Results.ValidationProblem(Fehler("bemerkung", $"Höchstens {Reservierung.MaxBemerkung} Zeichen."));
        }

        var zone = zeit.Zone;
        var heute = zeit.Heute;
        DateTimeOffset Lokal(DateOnly d)
        {
            var t = d.ToDateTime(TimeOnly.MinValue);
            return new DateTimeOffset(t, zone.GetUtcOffset(t));
        }

        if (Reservierung.Pruefen(req.Von, req.Bis, zeit.Jetzt, Lokal(heute), Lokal(new DateOnly(heute.Year + 2, 1, 1))) is { } fehler)
        {
            return Results.ValidationProblem(Fehler("zeitraum", fehler));
        }

        var konflikt = await (from r in db.Reservierungen
                              join m in db.Mitglieder on r.MitgliedId equals m.Id
                              where r.BootId == id && r.Von < req.Bis && req.Von < r.Bis
                              orderby r.Von
                              select new { r.Von, r.Bis, Name = m.Vorname + " " + m.Nachname }).FirstOrDefaultAsync(ct);
        if (konflikt is not null)
        {
            return Results.ValidationProblem(Fehler("zeitraum",
                $"Das Boot ist in diesem Zeitraum schon reserviert: {konflikt.Name}, {Zeitraum(konflikt.Von, konflikt.Bis, zone)}."));
        }

        var name = await db.Mitglieder.Where(m => m.Id == mitgliedId).Select(m => m.Vorname + " " + m.Nachname).FirstAsync(ct);
        var res = new Reservierung
        {
            BootId = id, MitgliedId = mitgliedId, Von = req.Von, Bis = req.Bis, Bemerkung = bemerkung, ErstelltVon = user.KontoId(), ErstelltAm = zeit.Jetzt,
        };
        db.Reservierungen.Add(res);
        BootAkte.Eintragen(db, id, BootEreignisArt.Reservierung,
            $"📅 Reserviert für {name}: {Zeitraum(req.Von, req.Bis, zone)}" + (bemerkung.Length > 0 ? $" ({bemerkung})" : ""), user.KontoId(), zeit.Jetzt);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { res.Id });
    }

    private static async Task<IResult> LoeschenAsync(Guid id, Guid rid, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        if (await LageAsync(db, user, id, zeit, ct) is not { } l)
        {
            return Results.NotFound();
        }

        var r = await db.Reservierungen.FirstOrDefaultAsync(x => x.Id == rid && x.BootId == id, ct);
        if (r is null)
        {
            return Results.NotFound();
        }

        if (!l.FuerAndere && r.MitgliedId != l.Ich && r.ErstelltVon != user.KontoId())
        {
            return Results.Forbid();
        }

        var name = await db.Mitglieder.Where(m => m.Id == r.MitgliedId).Select(m => m.Vorname + " " + m.Nachname).FirstAsync(ct);
        db.Reservierungen.Remove(r);
        BootAkte.Eintragen(db, id, BootEreignisArt.Reservierung, $"📅 Reservierung storniert ({name}: {Zeitraum(r.Von, r.Bis, zeit.Zone)})", user.KontoId(),
            zeit.Jetzt);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }
}
