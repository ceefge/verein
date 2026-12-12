using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Auth;
using Verein.Core.Chat;
using Verein.Core.Plattform;
using Verein.Data;
using Protokoll = Verein.Api.Protokollierung.Protokoll;

namespace Verein.Api.Chat;

/// <summary>
/// Kanäle anlegen und moderieren. Jeder legt eigene Kanäle an und moderiert sie; Moderatoren benennen weitere Moderatoren,
/// pflegen die Mitglieder eigener Kanäle, blenden Beiträge und Anhänge aus (Verstoß gegen die Nutzungsbedingungen) und setzen
/// den Kanal inaktiv. Die Administration (Recht „Chat verwalten“) setzt jeden Kanal inaktiv, löscht Kanäle und entfernt Beiträge
/// und Anhänge endgültig. Jede Maßnahme steht – ohne den Inhalt – im Protokoll.
/// </summary>
public static class Moderation
{
    public sealed record AnlegenRequest(string? Name, List<Guid>? Mitglieder);

    public sealed record MitgliedDto(Guid KontoId, string Name, bool Moderator);

    /// <param name="InaktivAb">Moderatoren wurden gewarnt: an diesem Tag wird der Kanal automatisch inaktiv, wenn niemand schreibt.</param>
    public sealed record KanalInfoDto(Guid Id, KanalArt Art, string Name, bool Inaktiv, bool Moderator, bool Admin, bool MitgliederPflegen,
        IReadOnlyList<MitgliedDto> Mitglieder, DateTimeOffset? InaktivAb = null);

    public sealed record ChatEinstellungDto(int ChatInaktivMonate);

    public sealed record KontoRequest(Guid KontoId);

    public sealed record ModeratorRequest(bool Moderator);

    public sealed record NameRequest(string? Name);

    public sealed record InaktivRequest(bool Inaktiv);

    public sealed record AusblendenRequest(AusblendGrund Grund);

    public sealed record VerwaltungKanalDto(Guid Id, KanalArt Art, string Name, bool Inaktiv, int Mitglieder, int Nachrichten,
        DateTimeOffset? LetzteZeit, IReadOnlyList<string> Moderatoren);

    public sealed record AusgeblendetDto(Guid NachrichtId, Guid? AnhangId, Guid KanalId, string Kanal, string Autor, DateTimeOffset Erstellt,
        string Text, string? Dateiname, string? MimeTyp, int Groesse, AusblendGrund? Grund, DateTimeOffset Ausgeblendet, string Von);

    private static Dictionary<string, string[]> Fehler(string feld, string text) => new() { [feld] = [text] };

    public static void Map(RouteGroupBuilder g)
    {
        ArgumentNullException.ThrowIfNull(g);
        g.MapPost("/kanaele", AnlegenAsync);
        g.MapGet("/kanaele/{id:guid}/info", InfoAsync);
        g.MapPost("/kanaele/{id:guid}/mitglieder", MitgliedHinzuAsync);
        g.MapDelete("/kanaele/{id:guid}/mitglieder/{kontoId:guid}", MitgliedEntfernenAsync);
        g.MapPut("/kanaele/{id:guid}/moderatoren/{kontoId:guid}", ModeratorAsync);
        g.MapPut("/kanaele/{id:guid}/name", NameAsync);
        g.MapPut("/kanaele/{id:guid}/inaktiv", InaktivAsync);
        g.MapDelete("/kanaele/{id:guid}", KanalLoeschenAsync).RequireRecht(Rechte.ChatVerwalten);
        g.MapPost("/nachrichten/{id:guid}/ausblenden", (Guid id, AusblendenRequest req, ClaimsPrincipal user, VereinDbContext db, ChatService chat,
            TimeProvider clock, CancellationToken ct) => NachrichtAusblendenAsync(id, req.Grund, user, db, chat, clock, ct));
        g.MapDelete("/nachrichten/{id:guid}/ausblenden", (Guid id, ClaimsPrincipal user, VereinDbContext db, ChatService chat, TimeProvider clock,
            CancellationToken ct) => NachrichtAusblendenAsync(id, null, user, db, chat, clock, ct));
        g.MapPost("/anhaenge/{id:guid}/ausblenden", (Guid id, AusblendenRequest req, ClaimsPrincipal user, VereinDbContext db, ChatService chat,
            TimeProvider clock, CancellationToken ct) => AnhangAusblendenAsync(id, req.Grund, user, db, chat, clock, ct));
        g.MapDelete("/anhaenge/{id:guid}/ausblenden", (Guid id, ClaimsPrincipal user, VereinDbContext db, ChatService chat, TimeProvider clock,
            CancellationToken ct) => AnhangAusblendenAsync(id, null, user, db, chat, clock, ct));

        var v = g.MapGroup("/verwaltung").RequireRecht(Rechte.ChatVerwalten);
        v.MapGet("/kanaele", VerwaltungKanaeleAsync);
        v.MapGet("/ausgeblendet", AusgeblendetAsync);
        v.MapDelete("/anhaenge/{id:guid}", AnhangEntfernenAsync);
        v.MapGet("/einstellung", async (VereinDbContext db, CancellationToken ct) =>
            Results.Ok(new ChatEinstellungDto((await Protokoll.EinstellungAsync(db, ct)).ChatInaktivMonate)));
        v.MapPut("/einstellung", async (ChatEinstellungDto req, ClaimsPrincipal user, VereinDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            if (req.ChatInaktivMonate is < 0 or > 120)
            {
                return Results.ValidationProblem(Fehler("chatInaktivMonate", "Bitte 0 (nie) bis 120 Monate angeben."));
            }

            var e = await db.ProtokollEinstellungen.FirstOrDefaultAsync(ct);
            if (e is null)
            {
                e = new ProtokollEinstellung();
                db.ProtokollEinstellungen.Add(e);
            }

            e.ChatInaktivMonate = req.ChatInaktivMonate;
            e.GeaendertVon = user.KontoId();
            e.GeaendertAm = clock.GetUtcNow();
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }

    internal static string GrundText(AusblendGrund? g) => g switch
    {
        AusblendGrund.Hassrede => "Hassrede, Beleidigung oder Hetze",
        AusblendGrund.Rechtswidrig => "rechtswidriger Inhalt",
        AusblendGrund.Urheberrecht => "Verletzung von Urheber- oder Bildrechten",
        AusblendGrund.MoralEthik => "Verstoß gegen Moral und Ethik",
        _ => "Verstoß gegen die Nutzungsbedingungen",
    };

    /// <summary>Wer die aktuellen Nutzungsbedingungen nicht angenommen hat, schreibt nicht im Chat: 400 mit dem Feld „nutzungsbedingungen“.</summary>
    internal static async Task<IResult?> BedingungenOffenAsync(VereinDbContext db, Guid kontoId, CancellationToken ct)
    {
        var am = await db.Konten.Where(k => k.Id == kontoId).Select(k => k.NutzungsbedingungenAm).FirstOrDefaultAsync(ct);
        return await Protokollierung.Rechtstexte.NutzungsbedingungenOffenAsync(db, am, ct)
            ? Results.ValidationProblem(Fehler("nutzungsbedingungen", "Bitte zuerst die Nutzungsbedingungen für Chat und Uploads annehmen."))
            : null;
    }

    // ---------- Kanäle ----------

    private static async Task<IResult> AnlegenAsync(AnlegenRequest req, ClaimsPrincipal user, VereinDbContext db, CancellationToken ct)
    {
        var name = (req.Name ?? "").Trim();
        if (name.Length is 0 or > Kanal.MaxName)
        {
            return Results.ValidationProblem(Fehler("name", $"Bitte einen Namen mit höchstens {Kanal.MaxName} Zeichen angeben."));
        }

        var ich = user.KontoId();
        if (await BedingungenOffenAsync(db, ich, ct) is { } offen)
        {
            return offen;
        }

        var andere = (req.Mitglieder ?? []).Where(k => k != ich).Distinct().Take(500).ToList();
        andere = await db.Konten.Where(k => andere.Contains(k.Id) && k.Email != Konto.SystemEmail).Select(k => k.Id).ToListAsync(ct);
        var kanal = new Kanal { Art = KanalArt.Eigener, Name = name, ErstelltVon = ich };
        db.Kanaele.Add(kanal);
        db.KanalMitglieder.Add(new KanalMitglied { KanalId = kanal.Id, KontoId = ich, Moderator = true });
        db.KanalMitglieder.AddRange(andere.Select(k => new KanalMitglied { KanalId = kanal.Id, KontoId = k }));
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { kanal.Id });
    }

    private static async Task<IResult> InfoAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, ChatService chat, CancellationToken ct)
    {
        if (await chat.RolleAsync(id, user, ct) is not { } r || (!r.Mitglied && !r.Admin))
        {
            return Results.NotFound();
        }

        var global = await db.Konten.AsNoTracking().Where(k => db.KanalMitglieder.Any(m => m.KanalId == id && m.KontoId == k.Id))
            .OrderBy(k => k.Name)
            .Select(k => new { k.Id, k.Name, Mod = db.KanalMitglieder.Where(m => m.KanalId == id && m.KontoId == k.Id).Select(m => m.Moderator).First() })
            .ToListAsync(ct);
        var mitglieder = global.Select(k => new MitgliedDto(k.Id, k.Name, k.Mod || r.Kanal.Art == KanalArt.Direkt)).ToList();
        DateTimeOffset? inaktivAb = null;
        if (!r.Kanal.Inaktiv && r.Kanal.InaktivHinweisAm is { } hinweis)
        {
            var system = await Protokollierung.SicherheitsHinweis.SystemKontoAsync(db, ct);
            var beitrag = await db.Nachrichten.Where(n => n.KanalId == id && n.KontoId != system.Id).MaxAsync(n => (DateTimeOffset?)n.Erstellt, ct);
            var letzte = new[] { r.Kanal.ErstelltAm, r.Kanal.AktivSeit ?? DateTimeOffset.MinValue, beitrag ?? DateTimeOffset.MinValue }.Max();
            var monate = (await Protokoll.EinstellungAsync(db, ct)).ChatInaktivMonate;
            if (letzte <= hinweis && monate > 0)
            {
                inaktivAb = KanalInaktivDienst.InaktivAb(letzte, hinweis, monate);
            }
        }

        return Results.Ok(new KanalInfoDto(r.Kanal.Id, r.Kanal.Art, r.Kanal.Name, r.Kanal.Inaktiv, r.Moderator, r.Admin,
            r.Moderator && r.Kanal.Art == KanalArt.Eigener, mitglieder, inaktivAb));
    }

    private static async Task<IResult> MitgliedHinzuAsync(Guid id, KontoRequest req, ClaimsPrincipal user, VereinDbContext db, ChatService chat,
        CancellationToken ct)
    {
        if (await chat.RolleAsync(id, user, ct) is not { Mitglied: true } r)
        {
            return Results.NotFound();
        }

        if (!r.Moderator || r.Kanal.Art != KanalArt.Eigener)
        {
            return Results.Forbid();
        }

        if (!await db.Konten.AnyAsync(k => k.Id == req.KontoId && k.Email != Konto.SystemEmail, ct))
        {
            return Results.NotFound();
        }

        if (!await db.KanalMitglieder.AnyAsync(m => m.KanalId == id && m.KontoId == req.KontoId, ct))
        {
            db.KanalMitglieder.Add(new KanalMitglied { KanalId = id, KontoId = req.KontoId });
            await db.SaveChangesAsync(ct);
        }

        return Results.NoContent();
    }

    /// <summary>Mitglied entfernen (Moderator) oder selbst austreten. Der letzte Moderator muss vorher einen weiteren benennen.</summary>
    private static async Task<IResult> MitgliedEntfernenAsync(Guid id, Guid kontoId, ClaimsPrincipal user, VereinDbContext db, ChatService chat,
        CancellationToken ct)
    {
        if (await chat.RolleAsync(id, user, ct) is not { Mitglied: true } r)
        {
            return Results.NotFound();
        }

        var selbst = kontoId == user.KontoId();
        if (r.Kanal.Art != KanalArt.Eigener || (!selbst && !r.Moderator))
        {
            return Results.Forbid();
        }

        var eintrag = await db.KanalMitglieder.FirstOrDefaultAsync(m => m.KanalId == id && m.KontoId == kontoId, ct);
        if (eintrag is null)
        {
            return Results.NotFound();
        }

        var uebrig = await db.KanalMitglieder.CountAsync(m => m.KanalId == id && m.KontoId != kontoId, ct);
        if (uebrig == 0)
        {
            // Letztes Mitglied geht: der Kanal wird mit allen Nachrichten gelöscht.
            db.Kanaele.Remove(r.Kanal);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        }

        if (eintrag.Moderator && !await db.KanalMitglieder.AnyAsync(m => m.KanalId == id && m.KontoId != kontoId && m.Moderator, ct))
        {
            return Results.ValidationProblem(Fehler("moderator", "Jeder Kanal braucht einen Moderator – bitte zuerst ein anderes Mitglied zum Moderator machen."));
        }

        db.KanalMitglieder.Remove(eintrag);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> ModeratorAsync(Guid id, Guid kontoId, ModeratorRequest req, ClaimsPrincipal user, VereinDbContext db,
        ChatService chat, CancellationToken ct)
    {
        if (await chat.RolleAsync(id, user, ct) is not { Mitglied: true } r)
        {
            return Results.NotFound();
        }

        if (!r.Moderator || r.Kanal.Art == KanalArt.Direkt)
        {
            return Results.Forbid();
        }

        var eintrag = await db.KanalMitglieder.FirstOrDefaultAsync(m => m.KanalId == id && m.KontoId == kontoId, ct);
        if (eintrag is null)
        {
            return Results.NotFound();
        }

        if (!req.Moderator && eintrag.Moderator && r.Kanal.Art == KanalArt.Eigener
            && !await db.KanalMitglieder.AnyAsync(m => m.KanalId == id && m.KontoId != kontoId && m.Moderator, ct))
        {
            return Results.ValidationProblem(Fehler("moderator", "Jeder Kanal braucht einen Moderator – bitte zuerst ein anderes Mitglied zum Moderator machen."));
        }

        eintrag.Moderator = req.Moderator;
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> NameAsync(Guid id, NameRequest req, ClaimsPrincipal user, VereinDbContext db, ChatService chat, CancellationToken ct)
    {
        if (await chat.RolleAsync(id, user, ct) is not { Mitglied: true } r)
        {
            return Results.NotFound();
        }

        if (!r.Moderator || r.Kanal.Art != KanalArt.Eigener)
        {
            return Results.Forbid();
        }

        var name = (req.Name ?? "").Trim();
        if (name.Length is 0 or > Kanal.MaxName)
        {
            return Results.ValidationProblem(Fehler("name", $"Bitte einen Namen mit höchstens {Kanal.MaxName} Zeichen angeben."));
        }

        r.Kanal.Name = name;
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>Inaktiv: Moderator oder Administration. Ein inaktiver Kanal bleibt lesbar, nimmt aber keine Nachrichten mehr an.</summary>
    private static async Task<IResult> InaktivAsync(Guid id, InaktivRequest req, ClaimsPrincipal user, VereinDbContext db, ChatService chat,
        TimeProvider clock, CancellationToken ct)
    {
        if (await chat.RolleAsync(id, user, ct) is not { } r || (!r.Mitglied && !r.Admin))
        {
            return Results.NotFound();
        }

        if (!r.Moderator && !r.Admin)
        {
            return Results.Forbid();
        }

        if (r.Kanal.Art is KanalArt.Verein or KanalArt.System)
        {
            return Results.ValidationProblem(Fehler("inaktiv", "Vereins- und Systemkanal bleiben immer aktiv."));
        }

        r.Kanal.Inaktiv = req.Inaktiv;
        if (!req.Inaktiv)
        {
            // Wieder aktiviert: zählt wie ein Beitrag, sonst setzt die tägliche Prüfung ihn gleich wieder inaktiv.
            r.Kanal.AktivSeit = clock.GetUtcNow();
            r.Kanal.InaktivHinweisAm = null;
        }

        await db.SaveChangesAsync(ct);
        await chat.VerteilenAsync(id, "kanal", new { id }, ct);
        return Results.NoContent();
    }

    private static async Task<IResult> KanalLoeschenAsync(Guid id, VereinDbContext db, ChatService chat, ClaimsPrincipal user, CancellationToken ct)
    {
        var k = await db.Kanaele.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (k is null)
        {
            return Results.NotFound();
        }

        if (k.Art is KanalArt.Verein or KanalArt.System)
        {
            return Results.ValidationProblem(Fehler("kanal", "Vereins- und Systemkanal lassen sich nicht löschen."));
        }

        var anzahl = await db.Nachrichten.CountAsync(n => n.KanalId == id, ct);
        await chat.VerteilenAsync(id, "kanal", new { id }, ct);
        db.Kanaele.Remove(k);
        Protokoll.Ereignis(db, ProtokollArt.Geloescht, "Chat-Kanal", k.Id, k.Name, $"Kanal mit {anzahl} Nachrichten von der Administration gelöscht");
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    // ---------- Ausblenden ----------

    private static async Task<KanalRolle?> ModeratorFuerAsync(VereinDbContext db, ChatService chat, ClaimsPrincipal user, Guid kanalId, CancellationToken ct) =>
        await chat.RolleAsync(kanalId, user, ct) is { } r && (r.Moderator || r.Admin) ? r : null;

    /// <summary>Beitrag ausblenden (<paramref name="grund"/>) bzw. wieder einblenden (<c>null</c>).</summary>
    private static async Task<IResult> NachrichtAusblendenAsync(Guid id, AusblendGrund? grund, ClaimsPrincipal user, VereinDbContext db,
        ChatService chat, TimeProvider clock, CancellationToken ct)
    {
        var n = await db.Nachrichten.FirstOrDefaultAsync(x => x.Id == id && x.Geloescht == null, ct);
        if (n is null || await ModeratorFuerAsync(db, chat, user, n.KanalId, ct) is not { } r)
        {
            return Results.NotFound();
        }

        if (grund is { } g && !Enum.IsDefined(g))
        {
            return Results.ValidationProblem(Fehler("grund", "Unbekannter Grund."));
        }

        n.Ausgeblendet = grund is null ? null : clock.GetUtcNow();
        n.AusgeblendetVon = grund is null ? null : user.KontoId();
        n.Grund = grund;
        Protokoll.Ereignis(db, ProtokollArt.Geaendert, "Chat-Beitrag", n.Id, r.Kanal.Name,
            grund is null ? "Beitrag wieder eingeblendet" : $"Beitrag ausgeblendet: {GrundText(grund)}");
        await db.SaveChangesAsync(ct);
        await chat.VerteilenAsync(n.KanalId, "geaendert", new { n.Id, n.KanalId }, ct);
        return Results.NoContent();
    }

    private static async Task<IResult> AnhangAusblendenAsync(Guid id, AusblendGrund? grund, ClaimsPrincipal user, VereinDbContext db,
        ChatService chat, TimeProvider clock, CancellationToken ct)
    {
        var t = await (from a in db.NachrichtAnhaenge
                       join n in db.Nachrichten on a.NachrichtId equals n.Id
                       where a.Id == id && n.Geloescht == null
                       select new { a, n.KanalId }).FirstOrDefaultAsync(ct);
        if (t is null || await ModeratorFuerAsync(db, chat, user, t.KanalId, ct) is not { } r)
        {
            return Results.NotFound();
        }

        if (grund is { } g && !Enum.IsDefined(g))
        {
            return Results.ValidationProblem(Fehler("grund", "Unbekannter Grund."));
        }

        t.a.Ausgeblendet = grund is null ? null : clock.GetUtcNow();
        t.a.AusgeblendetVon = grund is null ? null : user.KontoId();
        t.a.Grund = grund;
        Protokoll.Ereignis(db, ProtokollArt.Geaendert, "Chat-Anhang", t.a.Id, r.Kanal.Name,
            grund is null ? $"Anhang „{t.a.Dateiname}“ wieder eingeblendet" : $"Anhang „{t.a.Dateiname}“ ausgeblendet: {GrundText(grund)}");
        await db.SaveChangesAsync(ct);
        await chat.VerteilenAsync(t.KanalId, "geaendert", new { Id = t.a.NachrichtId, t.KanalId }, ct);
        return Results.NoContent();
    }

    // ---------- Verwaltung (Chat verwalten) ----------

    private static async Task<IResult> VerwaltungKanaeleAsync(VereinDbContext db, CancellationToken ct)
    {
        var liste = await db.Kanaele.AsNoTracking().Where(k => !k.Archiviert)
            .Select(k => new
            {
                k.Id, k.Art, k.Name, k.Inaktiv,
                Mitglieder = db.KanalMitglieder.Count(m => m.KanalId == k.Id),
                Nachrichten = db.Nachrichten.Count(n => n.KanalId == k.Id && n.Geloescht == null),
                Letzte = db.Nachrichten.Where(n => n.KanalId == k.Id).Max(n => (DateTimeOffset?)n.Erstellt),
                Leute = db.KanalMitglieder.Where(m => m.KanalId == k.Id && (m.Moderator || k.Art == KanalArt.Direkt))
                    .Join(db.Konten, m => m.KontoId, x => x.Id, (m, x) => x.Name).ToList(),
            })
            .ToListAsync(ct);
        return Results.Ok(liste
            .Select(k => new VerwaltungKanalDto(k.Id, k.Art, k.Art == KanalArt.Direkt ? "Direkt: " + string.Join(" ↔ ", k.Leute) : k.Name, k.Inaktiv,
                k.Mitglieder, k.Nachrichten, k.Letzte, k.Leute))
            .OrderBy(k => k.Art).ThenBy(k => k.Name, StringComparer.CurrentCulture));
    }

    /// <summary>Alles, was Moderatoren ausgeblendet haben – zum endgültigen Entfernen oder Wiedereinblenden.</summary>
    private static async Task<IResult> AusgeblendetAsync(VereinDbContext db, CancellationToken ct)
    {
        var nachrichten = await (from n in db.Nachrichten.AsNoTracking()
                                 join k in db.Kanaele on n.KanalId equals k.Id
                                 join a in db.Konten on n.KontoId equals a.Id
                                 where n.Ausgeblendet != null && n.Geloescht == null
                                 select new AusgeblendetDto(n.Id, null, k.Id, k.Name, a.Name, n.Erstellt, n.Text, null, null, 0, n.Grund, n.Ausgeblendet!.Value,
                                     db.Konten.Where(x => x.Id == n.AusgeblendetVon).Select(x => x.Name).FirstOrDefault() ?? ""))
            .ToListAsync(ct);
        var anhaenge = await (from x in db.NachrichtAnhaenge.AsNoTracking()
                              join n in db.Nachrichten on x.NachrichtId equals n.Id
                              join k in db.Kanaele on n.KanalId equals k.Id
                              join a in db.Konten on n.KontoId equals a.Id
                              where x.Ausgeblendet != null && n.Geloescht == null
                              select new AusgeblendetDto(n.Id, x.Id, k.Id, k.Name, a.Name, n.Erstellt, n.Text, x.Dateiname, x.MimeTyp, x.Groesse, x.Grund,
                                  x.Ausgeblendet!.Value, db.Konten.Where(y => y.Id == x.AusgeblendetVon).Select(y => y.Name).FirstOrDefault() ?? ""))
            .ToListAsync(ct);
        return Results.Ok(nachrichten.Concat(anhaenge).OrderByDescending(x => x.Ausgeblendet));
    }

    private static async Task<IResult> AnhangEntfernenAsync(Guid id, VereinDbContext db, ChatService chat, CancellationToken ct)
    {
        var t = await (from a in db.NachrichtAnhaenge
                       join n in db.Nachrichten on a.NachrichtId equals n.Id
                       join k in db.Kanaele on n.KanalId equals k.Id
                       where a.Id == id
                       select new { a, n.KanalId, Kanal = k.Name }).FirstOrDefaultAsync(ct);
        if (t is null)
        {
            return Results.NotFound();
        }

        db.NachrichtAnhaenge.Remove(t.a);
        Protokoll.Ereignis(db, ProtokollArt.Geloescht, "Chat-Anhang", t.a.Id, t.Kanal,
            $"Anhang „{t.a.Dateiname}“ von der Administration entfernt" + (t.a.Grund is { } g ? $" ({GrundText(g)})" : ""));
        await db.SaveChangesAsync(ct);
        await chat.VerteilenAsync(t.KanalId, "geaendert", new { Id = t.a.NachrichtId, t.KanalId }, ct);
        return Results.NoContent();
    }
}
