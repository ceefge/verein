using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Auth;
using Verein.Api.Chat;
using Verein.Core.Hafen;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Plattform;

/// <summary>
/// Speicherplatz je Benutzer: was jemand selbst hochlädt – Chat-Anhänge, Logbuch-Anhänge, Fotos (Portrait, Boot, markierte Orte) – zählt gegen
/// sein Kontingent (Standard aus den Einstellungen, je Konto überschreibbar). Haftpflicht-Nachweise zählen nicht: sie sind Pflicht.
/// Unter „Meine Daten“ sieht jeder den Verbrauch und löscht eigene Anhänge gezielt.
/// </summary>
public static class Speicher
{
    public const int MinMb = 0;
    public const int MaxMb = 100_000;

    public sealed record AnhangZeile(string Art, Guid Id, string Dateiname, string MimeTyp, long Groesse, DateTimeOffset Datum, string Ort,
        Guid? OrtId);

    public sealed record UebersichtDto(long Belegt, long Max, long Chat, long Logbuch, long Bilder, IReadOnlyList<AnhangZeile> Anhaenge, long Boot = 0);

    public sealed record KontoZeile(Guid KontoId, string Name, string Email, long Belegt, int? MaxMb, long Max);

    public sealed record VerwaltungDto(int StandardMb, IReadOnlyList<KontoZeile> Konten);

    public sealed record MbRequest(int? Mb);

    private const long Mb = 1024 * 1024;

    private static Dictionary<string, string[]> Fehler(string feld, string text) => new() { [feld] = [text] };

    /// <summary>Belegter Platz je Konto (alle oder eines), in Bytes, nach Art.</summary>
    private static async Task<Dictionary<Guid, (long Chat, long Logbuch, long Bilder, long Boot)>> BelegtAsync(VereinDbContext db, Guid? konto, CancellationToken ct)
    {
        var chat = await (from a in db.NachrichtAnhaenge
                          join n in db.Nachrichten on a.NachrichtId equals n.Id
                          where n.Geloescht == null && (konto == null || n.KontoId == konto)
                          group a by n.KontoId into g
                          select new { g.Key, Summe = g.Sum(x => (long)x.Groesse) }).ToListAsync(ct);
        var logbuch = await (from a in db.BootAnhaenge
                             join e in db.BootEreignisse on a.EreignisId equals e.Id
                             where e.KontoId != null && (konto == null || e.KontoId == konto)
                             group a by e.KontoId!.Value into g
                             select new { g.Key, Summe = g.Sum(x => (long)x.Daten.Length) }).ToListAsync(ct);
        var bilder = await db.Bilder.Where(b => b.HochgeladenVon != null && (konto == null || b.HochgeladenVon == konto))
            .GroupBy(b => b.HochgeladenVon!.Value)
            .Select(g => new { g.Key, Summe = g.Sum(x => (long)x.Daten.Length + x.Vorschau.Length) }).ToListAsync(ct);
        var boot = await db.BootDateien.Where(d => d.KontoId != null && (konto == null || d.KontoId == konto))
            .GroupBy(d => d.KontoId!.Value)
            .Select(g => new { g.Key, Summe = g.Sum(x => (long)x.Groesse) }).ToListAsync(ct);
        // Fotos zu markierten Orten zählen zu den Fotos.
        var orte = await (from f in db.OrtFotos
                          join e in db.OrtEintraege on f.EintragId equals e.Id
                          where konto == null || e.KontoId == konto
                          group f by e.KontoId into g
                          select new { g.Key, Summe = g.Sum(x => (long)x.Daten.Length) }).ToListAsync(ct);
        var erg = new Dictionary<Guid, (long Chat, long Logbuch, long Bilder, long Boot)>();
        foreach (var x in chat)
        {
            erg[x.Key] = (x.Summe, 0, 0, 0);
        }

        foreach (var x in logbuch)
        {
            var v = erg.GetValueOrDefault(x.Key);
            erg[x.Key] = (v.Chat, x.Summe, v.Bilder, v.Boot);
        }

        foreach (var x in bilder)
        {
            var v = erg.GetValueOrDefault(x.Key);
            erg[x.Key] = (v.Chat, v.Logbuch, x.Summe, v.Boot);
        }

        foreach (var x in boot)
        {
            var v = erg.GetValueOrDefault(x.Key);
            erg[x.Key] = (v.Chat, v.Logbuch, v.Bilder, x.Summe);
        }

        foreach (var x in orte)
        {
            var v = erg.GetValueOrDefault(x.Key);
            erg[x.Key] = (v.Chat, v.Logbuch, v.Bilder + x.Summe, v.Boot);
        }

        return erg;
    }

    private static async Task<int> StandardMbAsync(VereinDbContext db, CancellationToken ct) =>
        (await Protokollierung.Protokoll.EinstellungAsync(db, ct)).SpeicherStandardMb;

    /// <summary>Kontingent in Bytes.</summary>
    public static async Task<long> MaxAsync(VereinDbContext db, Guid kontoId, CancellationToken ct)
    {
        var eigen = await db.Konten.Where(k => k.Id == kontoId).Select(k => k.SpeicherMaxMb).FirstOrDefaultAsync(ct);
        return (eigen ?? await StandardMbAsync(db, ct)) * Mb;
    }

    /// <summary>Passt <paramref name="neu"/> Bytes noch ins Kontingent? Sonst 400 mit Hinweis auf „Meine Daten“.</summary>
    public static async Task<IResult?> PruefenAsync(VereinDbContext db, Guid kontoId, long neu, string feld, CancellationToken ct)
    {
        if (neu <= 0)
        {
            return null;
        }

        var max = await MaxAsync(db, kontoId, ct);
        var b = (await BelegtAsync(db, kontoId, ct)).GetValueOrDefault(kontoId);
        var belegt = b.Chat + b.Logbuch + b.Bilder + b.Boot;
        return belegt + neu <= max
            ? null
            : Results.ValidationProblem(Fehler(feld,
                $"Dein Speicherplatz reicht nicht: {MbText(belegt)} von {MbText(max)} belegt, dieser Upload braucht {MbText(neu)}. "
                + "Unter „Meine Daten → Speicherplatz“ kannst du alte Anhänge löschen."));
    }

    public static string MbText(long bytes) => bytes >= 100 * Mb
        ? $"{bytes / Mb} MB"
        : $"{(bytes / (double)Mb).ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("de-DE"))} MB";

    public static void Map(IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var konto = app.MapGroup("/api/konto/speicher").RequireAuthorization();
        konto.MapGet("/", UebersichtAsync);
        konto.MapDelete("/chat/{id:guid}", ChatLoeschenAsync);
        konto.MapDelete("/logbuch/{id:guid}", LogbuchLoeschenAsync);
        konto.MapDelete("/ort/{id:guid}", OrtFotoLoeschenAsync);

        var v = app.MapGroup("/api/verwaltung/speicher").RequireRecht(Rechte.SystemBenutzer);
        v.MapGet("/", VerwaltungAsync);
        v.MapPut("/standard", async (MbRequest req, ClaimsPrincipal user, VereinDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            if (req.Mb is not { } mb || mb is < MinMb or > MaxMb)
            {
                return Results.ValidationProblem(Fehler("mb", $"Bitte 0 bis {MaxMb} MB angeben."));
            }

            var e = await db.ProtokollEinstellungen.FirstOrDefaultAsync(ct);
            if (e is null)
            {
                e = new ProtokollEinstellung();
                db.ProtokollEinstellungen.Add(e);
            }

            e.SpeicherStandardMb = mb;
            e.GeaendertVon = user.KontoId();
            e.GeaendertAm = clock.GetUtcNow();
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
        v.MapPut("/{kontoId:guid}", async (Guid kontoId, MbRequest req, VereinDbContext db, CancellationToken ct) =>
        {
            if (req.Mb is < MinMb or > MaxMb)
            {
                return Results.ValidationProblem(Fehler("mb", $"Bitte 0 bis {MaxMb} MB angeben oder leer lassen (Standard)."));
            }

            var k = await db.Konten.FirstOrDefaultAsync(x => x.Id == kontoId, ct);
            if (k is null)
            {
                return Results.NotFound();
            }

            k.SpeicherMaxMb = req.Mb;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }

    private static async Task<IResult> UebersichtAsync(ClaimsPrincipal user, VereinDbContext db, CancellationToken ct)
    {
        var ich = user.KontoId();
        var chat = await (from a in db.NachrichtAnhaenge.AsNoTracking()
                          join n in db.Nachrichten on a.NachrichtId equals n.Id
                          join k in db.Kanaele on n.KanalId equals k.Id
                          where n.KontoId == ich && n.Geloescht == null
                          select new AnhangZeile("chat", a.Id, a.Dateiname, a.MimeTyp, a.Groesse, n.Erstellt, k.Art == Core.Chat.KanalArt.Direkt ? "Direktnachricht" : k.Name,
                              k.Id)).ToListAsync(ct);
        var logbuch = await (from a in db.BootAnhaenge.AsNoTracking()
                             join e in db.BootEreignisse on a.EreignisId equals e.Id
                             join b in db.Boote on e.BootId equals b.Id
                             where e.KontoId == ich
                             select new AnhangZeile("logbuch", a.EreignisId, a.Dateiname == "" ? "Anhang" : a.Dateiname, a.MimeTyp, a.Daten.Length, e.Zeit,
                                 "Logbuch " + b.Name, b.Id)).ToListAsync(ct);
        var bilder = await db.Bilder.AsNoTracking().Where(b => b.HochgeladenVon == ich)
            .Select(b => new AnhangZeile("bild", b.Id, b.Unterschrift == "" ? "Foto" : b.Unterschrift, b.MimeTyp, (long)b.Daten.Length + b.Vorschau.Length,
                b.HochgeladenAm, b.ObjektTyp == Bild.Mitglied ? "Portrait" : "Bootsfoto", b.ObjektId)).ToListAsync(ct);
        var boot = await (from d in db.BootDateien.AsNoTracking()
                          join b in db.Boote on d.BootId equals b.Id
                          where d.KontoId == ich
                          select new AnhangZeile("boot", d.Id, d.Dateiname, d.MimeTyp, d.Groesse, d.Hochgeladen,
                              (d.Art == BootDateiArt.Bild ? "Beschreibung " : "Anhang ") + b.Name, b.Id)).ToListAsync(ct);
        var orte = await (from f in db.OrtFotos.AsNoTracking()
                          join e in db.OrtEintraege on f.EintragId equals e.Id
                          join o in db.Orte on e.OrtId equals o.Id
                          where e.KontoId == ich
                          select new AnhangZeile("ort", f.Id, f.Dateiname == "" ? "Foto" : f.Dateiname, f.MimeTyp, f.Daten.Length, e.Zeit,
                              "Ort " + o.Name, o.Id)).ToListAsync(ct);
        var alle = chat.Concat(logbuch).Concat(bilder).Concat(boot).Concat(orte).OrderByDescending(x => x.Groesse).ToList();
        return Results.Ok(new UebersichtDto(alle.Sum(x => x.Groesse), await MaxAsync(db, ich, ct), chat.Sum(x => x.Groesse),
            logbuch.Sum(x => x.Groesse), bilder.Sum(x => x.Groesse) + orte.Sum(x => x.Groesse), alle, boot.Sum(x => x.Groesse)));
    }

    /// <summary>Eigenen Chat-Anhang löschen; die Nachricht bleibt, im Kanal fehlt nur der Anhang.</summary>
    private static async Task<IResult> ChatLoeschenAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, ChatService chat, CancellationToken ct)
    {
        var ich = user.KontoId();
        var t = await (from a in db.NachrichtAnhaenge
                       join n in db.Nachrichten on a.NachrichtId equals n.Id
                       where a.Id == id && n.KontoId == ich
                       select new { a, n }).FirstOrDefaultAsync(ct);
        if (t is null)
        {
            return Results.NotFound();
        }

        db.NachrichtAnhaenge.Remove(t.a);
        await db.SaveChangesAsync(ct);
        await chat.VerteilenAsync(t.n.KanalId, "geaendert", new { t.n.Id, t.n.KanalId }, ct);
        return Results.NoContent();
    }

    /// <summary>Anhang eines eigenen Logbucheintrags löschen; der Eintrag bleibt.</summary>
    private static async Task<IResult> LogbuchLoeschenAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, CancellationToken ct)
    {
        var ich = user.KontoId();
        var a = await (from x in db.BootAnhaenge
                       join e in db.BootEreignisse on x.EreignisId equals e.Id
                       where x.EreignisId == id && e.KontoId == ich
                       select x).FirstOrDefaultAsync(ct);
        if (a is null)
        {
            return Results.NotFound();
        }

        db.BootAnhaenge.Remove(a);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>Foto eines eigenen Eintrags zu einem Ort löschen; der Eintrag bleibt.</summary>
    private static async Task<IResult> OrtFotoLoeschenAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, CancellationToken ct)
    {
        var ich = user.KontoId();
        var f = await (from x in db.OrtFotos
                       join e in db.OrtEintraege on x.EintragId equals e.Id
                       where x.Id == id && e.KontoId == ich
                       select x).FirstOrDefaultAsync(ct);
        if (f is null)
        {
            return Results.NotFound();
        }

        db.OrtFotos.Remove(f);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> VerwaltungAsync(VereinDbContext db, CancellationToken ct)
    {
        var standard = await StandardMbAsync(db, ct);
        var belegt = await BelegtAsync(db, null, ct);
        var konten = await db.Konten.AsNoTracking().Where(k => k.Email != Konto.SystemEmail)
            .Select(k => new { k.Id, k.Name, k.Email, k.SpeicherMaxMb }).ToListAsync(ct);
        return Results.Ok(new VerwaltungDto(standard, konten
            .Select(k =>
            {
                var b = belegt.GetValueOrDefault(k.Id);
                return new KontoZeile(k.Id, k.Name, k.Email, b.Chat + b.Logbuch + b.Bilder + b.Boot, k.SpeicherMaxMb, (k.SpeicherMaxMb ?? standard) * Mb);
            })
            .OrderByDescending(k => k.Belegt).ThenBy(k => k.Name, StringComparer.CurrentCulture).ToList()));
    }
}
