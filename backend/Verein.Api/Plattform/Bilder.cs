using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Auth;
using Verein.Api.Hafen;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Plattform;

/// <summary>
/// Bilder zu Mitgliedern (Portrait) und Booten. Hochladen: das Mitglied selbst bzw. der Eigner; bei Vereinsbooten die
/// Bootsleute und wer <c>bilder.verwalten</c> hat (Vorstand, Admin, Geschäftsstelle). Entfernen zusätzlich zur Moderation:
/// <c>bilder.verwalten</c>, bei Mitgliedern <c>mitglieder.bearbeiten</c>, bei Booten <c>hafen.bearbeiten</c>.
/// Sehen darf, wer das Mitglied bzw. das Boot sehen darf.
/// </summary>
public static class Bilder
{
    public sealed record BildDto(Guid Id, bool Hauptbild, string Unterschrift, int Breite, int Hoehe, string? Von, DateTimeOffset Am, bool DarfAendern);

    /// <param name="Zeigen">Nur bei Mitgliedern: Portrait auch in Mitgliederliste und Chat zeigen.</param>
    /// <param name="DarfZeigenAendern">Nur das Mitglied selbst.</param>
    public sealed record ListeDto(IReadOnlyList<BildDto> Bilder, bool DarfHochladen, int Max, bool? Zeigen = null, bool DarfZeigenAendern = false);

    public sealed record ZeigenRequest(bool Zeigen);

    /// <summary>Freigegebenes Portrait: Vorschau für alle Angemeldeten sichtbar (Mitgliederliste, Chat).</summary>
    public sealed record PortraitDto(Guid MitgliedId, Guid? KontoId, Guid BildId);

    public sealed record HochladenRequest(string? Daten, string? Vorschau, int Breite, int Hoehe, string? Unterschrift, bool Hauptbild);

    public sealed record AendernRequest(string? Unterschrift, bool? Hauptbild);

    private sealed record Rechte2(bool Lesen, bool Hochladen, bool Moderieren);

    public static void Map(RouteGroupBuilder g)
    {
        ArgumentNullException.ThrowIfNull(g);
        g.MapGet("/portraits", PortraitsAsync);
        g.MapPut("/Mitglied/{objektId:guid}/zeigen", ZeigenAsync);
        g.MapGet("/{typ}/{objektId:guid}", ListeAsync);
        g.MapPost("/{typ}/{objektId:guid}", HochladenAsync);
        g.MapGet("/{id:guid}/datei", DateiAsync);
        g.MapPut("/{id:guid}", AendernAsync);
        g.MapDelete("/{id:guid}", LoeschenAsync);
    }

    private static async Task<Rechte2?> RechteAsync(VereinDbContext db, ClaimsPrincipal user, string typ, Guid objektId, TimeProvider clock,
        CancellationToken ct)
    {
        var ich = user.KontoId();
        var verwalten = user.HatRecht(Rechte.BilderVerwalten);
        if (typ == Bild.Mitglied)
        {
            var m = await db.Mitglieder.AsNoTracking().Where(x => x.Id == objektId).Select(x => new { x.KontoId }).FirstOrDefaultAsync(ct);
            if (m is null)
            {
                return null;
            }

            var selbst = m.KontoId == ich;
            var moderieren = verwalten || user.HatRecht(Rechte.MitgliederBearbeiten);
            return new Rechte2(selbst || moderieren || user.HatRecht(Rechte.MitgliederLesen), selbst, moderieren);
        }

        if (typ == Bild.Boot)
        {
            var b = await db.Boote.AsNoTracking().Where(x => x.Id == objektId).Select(x => new { x.EignerId, x.Vereinsboot }).FirstOrDefaultAsync(ct);
            if (b is null)
            {
                return null;
            }

            var heute = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
            var bootsmann = await BootAkte.IstBootsmannAsync(db, user, objektId, heute, ct);
            var eigner = !b.Vereinsboot && b.EignerId is { } e && await db.Mitglieder.AnyAsync(m => m.Id == e && m.KontoId == ich, ct);
            var hochladen = bootsmann || (b.Vereinsboot ? verwalten : eigner);
            var moderieren = verwalten || user.HatRecht(Rechte.BooteBearbeiten);
            // Bootsbilder gehören zur Grundansicht, die jedes Mitglied sieht.
            var lesen = true;
            return new Rechte2(lesen, hochladen, moderieren);
        }

        return null;
    }

    private static async Task<IResult> ListeAsync(string typ, Guid objektId, ClaimsPrincipal user, VereinDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var r = await RechteAsync(db, user, typ, objektId, clock, ct);
        if (r is null || !r.Lesen)
        {
            return Results.NotFound();
        }

        var ich = user.KontoId();
        var liste = await db.Bilder.AsNoTracking().Where(b => b.ObjektTyp == typ && b.ObjektId == objektId)
            .OrderByDescending(b => b.Hauptbild).ThenBy(b => b.HochgeladenAm)
            .Select(b => new { b.Id, b.Hauptbild, b.Unterschrift, b.Breite, b.Hoehe, b.HochgeladenVon, b.HochgeladenAm,
                Von = db.Konten.Where(k => k.Id == b.HochgeladenVon).Select(k => k.Name).FirstOrDefault() })
            .ToListAsync(ct);
        bool? zeigen = typ == Bild.Mitglied
            ? await db.Mitglieder.AsNoTracking().Where(m => m.Id == objektId).Select(m => m.PortraitZeigen).FirstAsync(ct)
            : null;
        return Results.Ok(new ListeDto(
            liste.Select(b => new BildDto(b.Id, b.Hauptbild, b.Unterschrift, b.Breite, b.Hoehe, b.Von, b.HochgeladenAm,
                r.Hochladen || r.Moderieren || b.HochgeladenVon == ich)).ToList(),
            r.Hochladen, Bild.MaxAnzahl(typ), zeigen, typ == Bild.Mitglied && r.Hochladen));
    }

    /// <summary>Alle Portraits, die ihre Mitglieder für Liste und Chat freigegeben haben (Hauptbild, nur Vorschau).</summary>
    private static async Task<IResult> PortraitsAsync(VereinDbContext db, CancellationToken ct) =>
        Results.Ok(await FreigegebenePortraits(db)
            .Join(db.Mitglieder, b => b.ObjektId, m => m.Id, (b, m) => new PortraitDto(m.Id, m.KontoId, b.Id))
            .ToListAsync(ct));

    private static IQueryable<Bild> FreigegebenePortraits(VereinDbContext db) =>
        db.Bilder.AsNoTracking().Where(b => b.ObjektTyp == Bild.Mitglied && b.Hauptbild
            && db.Mitglieder.Any(m => m.Id == b.ObjektId && m.PortraitZeigen));

    private static async Task<IResult> ZeigenAsync(Guid objektId, ZeigenRequest req, ClaimsPrincipal user, VereinDbContext db, CancellationToken ct)
    {
        var m = await db.Mitglieder.FirstOrDefaultAsync(x => x.Id == objektId, ct);
        if (m is null)
        {
            return Results.NotFound();
        }

        if (m.KontoId != user.KontoId())
        {
            return Results.Forbid();
        }

        m.PortraitZeigen = req.Zeigen;
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> DateiAsync(Guid id, bool? vorschau, ClaimsPrincipal user, VereinDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var kopf = await db.Bilder.AsNoTracking().Where(b => b.Id == id).Select(b => new { b.ObjektTyp, b.ObjektId, b.MimeTyp }).FirstOrDefaultAsync(ct);
        if (kopf is null || (await RechteAsync(db, user, kopf.ObjektTyp, kopf.ObjektId, clock, ct) is not { Lesen: true }
            && !(vorschau == true && await FreigegebenePortraits(db).AnyAsync(b => b.Id == id, ct))))
        {
            return Results.NotFound();
        }

        var daten = vorschau == true
            ? await db.Bilder.AsNoTracking().Where(b => b.Id == id).Select(b => b.Vorschau).FirstAsync(ct)
            : await db.Bilder.AsNoTracking().Where(b => b.Id == id).Select(b => b.Daten).FirstAsync(ct);
        return Results.File(daten, Bild.Format(daten) ?? kopf.MimeTyp);
    }

    private static byte[]? Dekodieren(string? base64, int max)
    {
        if (string.IsNullOrEmpty(base64))
        {
            return null;
        }

        var komma = base64.IndexOf(',', StringComparison.Ordinal);
        if (base64.StartsWith("data:", StringComparison.Ordinal) && komma > 0)
        {
            base64 = base64[(komma + 1)..];
        }

        var puffer = new byte[base64.Length * 3 / 4 + 3];
        return Convert.TryFromBase64String(base64, puffer, out var n) && n <= max ? puffer[..n] : null;
    }

    private static async Task<IResult> HochladenAsync(string typ, Guid objektId, HochladenRequest req, ClaimsPrincipal user, VereinDbContext db,
        TimeProvider clock, CancellationToken ct)
    {
        var r = await RechteAsync(db, user, typ, objektId, clock, ct);
        if (r is null || !r.Lesen)
        {
            return Results.NotFound();
        }

        if (!r.Hochladen)
        {
            return Results.Forbid();
        }

        var daten = Dekodieren(req.Daten, Bild.MaxBytes);
        var vorschau = Dekodieren(req.Vorschau, Bild.MaxVorschauBytes);
        var format = daten is null ? null : Bild.Format(daten);
        if (daten is null || vorschau is null || format is null || Bild.Format(vorschau) is null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["daten"] = [$"Bitte ein Bild (JPEG, PNG oder WebP) mit höchstens {Bild.MaxBytes / 1_000_000.0:0.#} MB hochladen."],
            });
        }

        // Neu kodieren: entfernt versteckte Inhalte und Metadaten (GPS), auch wenn der Browser das nicht getan hat.
        var neu = Upload.Pruefen(daten, format, "Bild");
        var neuVorschau = Upload.Pruefen(vorschau, Bild.Format(vorschau)!, "Vorschau");
        if (neu.Daten is null || neuVorschau.Daten is null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["daten"] = [neu.Fehler ?? neuVorschau.Fehler!] });
        }

        daten = neu.Daten;
        vorschau = neuVorschau.Daten;
        if (await Speicher.PruefenAsync(db, user.KontoId(), daten.Length + vorschau.Length, "daten", ct) is { } voll)
        {
            return voll;
        }
        var anzahl = await db.Bilder.CountAsync(b => b.ObjektTyp == typ && b.ObjektId == objektId, ct);
        if (anzahl >= Bild.MaxAnzahl(typ))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["daten"] = [$"Höchstens {Bild.MaxAnzahl(typ)} Bilder. Bitte erst ein Bild entfernen."],
            });
        }

        var hauptbild = req.Hauptbild || anzahl == 0;
        if (hauptbild)
        {
            await HauptbildZuruecksetzenAsync(db, typ, objektId, ct);
        }

        var unterschrift = (req.Unterschrift ?? "").Trim();
        var bild = new Bild
        {
            ObjektTyp = typ, ObjektId = objektId, Daten = daten, Vorschau = vorschau, MimeTyp = format,
            Breite = Math.Clamp(req.Breite, 0, 20_000), Hoehe = Math.Clamp(req.Hoehe, 0, 20_000), Hauptbild = hauptbild,
            Unterschrift = unterschrift.Length > Bild.MaxUnterschrift ? unterschrift[..Bild.MaxUnterschrift] : unterschrift,
            HochgeladenVon = user.KontoId(), HochgeladenAm = clock.GetUtcNow(),
        };
        db.Bilder.Add(bild);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { bild.Id });
    }

    private static async Task HauptbildZuruecksetzenAsync(VereinDbContext db, string typ, Guid objektId, CancellationToken ct)
    {
        // Über den Tracker (nicht ExecuteUpdate), damit der Wechsel im Protokoll steht.
        foreach (var b in await db.Bilder.Where(b => b.ObjektTyp == typ && b.ObjektId == objektId && b.Hauptbild).ToListAsync(ct))
        {
            b.Hauptbild = false;
        }
    }

    private static async Task<(Bild? Bild, IResult? Fehler)> LadenMitRechtAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, TimeProvider clock,
        CancellationToken ct)
    {
        var bild = await db.Bilder.FirstOrDefaultAsync(b => b.Id == id, ct);
        if (bild is null)
        {
            return (null, Results.NotFound());
        }

        var r = await RechteAsync(db, user, bild.ObjektTyp, bild.ObjektId, clock, ct);
        if (r is null || !r.Lesen)
        {
            return (null, Results.NotFound());
        }

        return r.Hochladen || r.Moderieren || bild.HochgeladenVon == user.KontoId() ? (bild, null) : (null, Results.Forbid());
    }

    private static async Task<IResult> AendernAsync(Guid id, AendernRequest req, ClaimsPrincipal user, VereinDbContext db, TimeProvider clock,
        CancellationToken ct)
    {
        var (bild, fehler) = await LadenMitRechtAsync(id, user, db, clock, ct);
        if (bild is null)
        {
            return fehler!;
        }

        if (req.Unterschrift is { } u)
        {
            u = u.Trim();
            bild.Unterschrift = u.Length > Bild.MaxUnterschrift ? u[..Bild.MaxUnterschrift] : u;
        }

        if (req.Hauptbild == true && !bild.Hauptbild)
        {
            await HauptbildZuruecksetzenAsync(db, bild.ObjektTyp, bild.ObjektId, ct);
            bild.Hauptbild = true;
        }

        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> LoeschenAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var (bild, fehler) = await LadenMitRechtAsync(id, user, db, clock, ct);
        if (bild is null)
        {
            return fehler!;
        }

        db.Bilder.Remove(bild);
        if (bild.Hauptbild)
        {
            // Nächstes Bild wird Hauptbild.
            var naechstes = await db.Bilder.Where(b => b.ObjektTyp == bild.ObjektTyp && b.ObjektId == bild.ObjektId && b.Id != bild.Id)
                .OrderBy(b => b.HochgeladenAm).FirstOrDefaultAsync(ct);
            if (naechstes is not null)
            {
                naechstes.Hauptbild = true;
            }
        }

        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }
}
