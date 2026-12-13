using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Auth;
using Verein.Core.Chat;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Chat;

/// <summary>
/// Chat-Nachrichten mit Ortsangabe ([P] eigene Position oder Position aus dem Foto) für die Karte im Tidenkalender. Es gelten
/// dieselben Regeln wie beim Lesen der Kanäle: nur Kanäle, in denen das Konto Mitglied ist (nicht archiviert, nicht unter
/// „Kanäle wählen“ ausgeblendet), keine gelöschten Nachrichten, von der Moderation Ausgeblendetes nur für Absender, Moderatoren
/// des Kanals und die Administration (<see cref="ChatService.Filtern"/>).
/// </summary>
public static class ChatOrte
{
    /// <summary>Höchstens so viele Tage zurück (danach ist ein Punkt auf der Karte ganz verblasst).</summary>
    public const int MaxTage = 21;

    public const int MaxAnzahl = 2000;

    public const int Auszug = 140;

    /// <param name="Bild">Erstes Foto der Nachricht (für ein Vorschaubild über <c>GET /api/chat/anhaenge/{id}</c>).</param>
    public sealed record OrtDto(
        Guid Id, Guid KanalId, string Kanal, KanalArt Art, double Breite, double Laenge, DateTimeOffset Zeit, string Autor, string Text,
        Guid? Bild, string BootName);

    public static async Task<IResult> OrteAsync(int? tage, ClaimsPrincipal user, VereinDbContext db, ChatService chat, TimeProvider uhr,
        CancellationToken ct)
    {
        var ich = user.KontoId();
        var seit = uhr.GetUtcNow().AddDays(-Math.Clamp(tage ?? MaxTage, 1, MaxTage));
        var ausgeblendet = (await db.Konten.AsNoTracking().Where(k => k.Id == ich).Select(k => k.ChatAusgeblendet).FirstOrDefaultAsync(ct) ?? [])
            .Select(e => Guid.TryParse(e, out var g) ? g : Guid.Empty).Where(g => g != Guid.Empty).ToList();

        var roh = await (from n in db.Nachrichten.AsNoTracking()
                         join k in db.Kanaele on n.KanalId equals k.Id
                         where n.Breite != null && n.Laenge != null && n.Geloescht == null && n.Erstellt >= seit && !k.Archiviert
                               && !ausgeblendet.Contains(k.Id)
                               && db.KanalMitglieder.Any(m => m.KanalId == n.KanalId && m.KontoId == ich)
                         orderby n.Erstellt descending
                         select new
                         {
                             n.Id, n.KanalId, k.Art, KanalName = k.Name, n.KontoId, n.Text, n.Erstellt, n.Breite, n.Laenge, n.BootName,
                             Aus = n.Ausgeblendet != null,
                             Autor = db.Konten.Where(x => x.Id == n.KontoId).Select(x => x.Name).FirstOrDefault(),
                         })
            .Take(MaxAnzahl).ToListAsync(ct);

        var moderiert = await chat.ModeriertAsync(roh.Select(r => r.KanalId), user, ct);
        var admin = user.HatRecht(Rechte.ChatVerwalten);
        var sichtbar = roh.Where(r => !r.Aus || admin || r.KontoId == ich || moderiert.Contains(r.KanalId)).ToList();

        // Direktkanäle heißen wie die andere Person; erstes nicht ausgeblendetes Foto je Nachricht als Vorschau.
        var direkt = sichtbar.Where(r => r.Art == KanalArt.Direkt).Select(r => r.KanalId).Distinct().ToList();
        var partner = direkt.Count == 0 ? new Dictionary<Guid, string>() : (await (from m in db.KanalMitglieder
                                                                                   join k in db.Konten on m.KontoId equals k.Id
                                                                                   where direkt.Contains(m.KanalId) && m.KontoId != ich
                                                                                   select new { m.KanalId, k.Name }).ToListAsync(ct))
            .GroupBy(x => x.KanalId).ToDictionary(g => g.Key, g => g.First().Name);
        var ids = sichtbar.Select(r => r.Id).ToList();
        var bilder = (await db.NachrichtAnhaenge.AsNoTracking()
                .Where(a => ids.Contains(a.NachrichtId) && a.Ausgeblendet == null && a.MimeTyp.StartsWith("image/"))
                .Select(a => new { a.NachrichtId, a.Id, a.Nr }).ToListAsync(ct))
            .GroupBy(a => a.NachrichtId).ToDictionary(g => g.Key, g => g.OrderBy(a => a.Nr).First().Id);

        return Results.Ok(sichtbar.Select(r => new OrtDto(r.Id, r.KanalId, partner.GetValueOrDefault(r.KanalId) ?? r.KanalName, r.Art,
            r.Breite!.Value, r.Laenge!.Value, r.Erstellt, r.Autor ?? "", r.Text.Length > Auszug ? r.Text[..Auszug] + "…" : r.Text,
            bilder.TryGetValue(r.Id, out var b) ? b : null, r.BootName)).ToList());
    }
}
