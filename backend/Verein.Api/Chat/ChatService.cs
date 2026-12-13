using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Verein.Core.Chat;
using Verein.Core.Events;
using Verein.Data;

namespace Verein.Api.Chat;

/// <param name="Ausgeblendet">Von einem Moderator ausgeblendet; Inhalt sehen nur Absender, Moderatoren und Admin.</param>
/// <param name="AdminEntfernt">Von der Administration endgültig entfernt.</param>
public sealed record NachrichtDto(Guid Id, Guid KanalId, Guid KontoId, string Autor, string Text, DateTimeOffset Erstellt, bool Geloescht,
    Guid? BootId, string BootName, double? Breite, double? Laenge, IReadOnlyList<AnhangDto>? Anhaenge, DateTimeOffset? AufnahmeZeit = null,
    bool Ausgeblendet = false, AusblendGrund? Grund = null, bool AdminEntfernt = false, IReadOnlyList<ReaktionDto>? Reaktionen = null);

/// <summary>Reaktionen mit einem Symbol: wer (Konto-Ids, damit der Browser „ich“ selbst erkennt) und Namen für den Tooltip.</summary>
public sealed record ReaktionDto(string Symbol, IReadOnlyList<Guid> KontoIds, IReadOnlyList<string> Namen);

/// <summary>Anhang einer Nachricht ohne Inhalt (der kommt über <c>GET /chat/anhaenge/{id}</c>); ausgeblendet ohne Name und Typ.</summary>
public sealed record AnhangDto(Guid Id, string Dateiname, string MimeTyp, int Groesse, bool Ausgeblendet = false, AusblendGrund? Grund = null);

/// <summary>Was ein Konto in einem Kanal darf.</summary>
public sealed record KanalRolle(Kanal Kanal, bool Mitglied, bool Moderator, bool Admin);

/// <summary>Ein hochgeladener Anhang: Inhalt als Base64.</summary>
public sealed record NeuerAnhang(byte[] Daten, string MimeTyp, string Dateiname);

/// <summary>Kanalmitgliedschaften abgleichen und Nachrichten verteilen.</summary>
public sealed class ChatService(VereinDbContext db, IHubContext<ChatHub> hub, TimeProvider clock)
{
    /// <summary>
    /// Mitgliedschaften eines Kontos mit Verein, Gruppen und Anmeldungen abgleichen (Architektur 5.5). Fehlende
    /// Gruppenkanäle werden angelegt; aus Gruppenkanälen fällt heraus, wer nicht mehr in der Gruppe ist.
    /// </summary>
    public async Task SyncAsync(Guid kontoId, CancellationToken ct)
    {
        var gruppen = await db.Mitglieder.Where(m => m.KontoId == kontoId)
            .SelectMany(m => m.Gruppen.Select(z => new { z.GruppeId, z.Gruppe!.Name })).ToListAsync(ct);
        var gruppenIds = gruppen.Select(g => g.GruppeId).ToList();

        var vorhandeneGruppenKanaele = await db.Kanaele.Where(k => k.Art == KanalArt.Gruppe && k.BezugId != null && gruppenIds.Contains(k.BezugId.Value))
            .Select(k => k.BezugId!.Value).ToListAsync(ct);
        foreach (var g in gruppen.Where(g => !vorhandeneGruppenKanaele.Contains(g.GruppeId)))
        {
            db.Kanaele.Add(new Kanal { Art = KanalArt.Gruppe, Name = g.Name, BezugId = g.GruppeId });
        }

        await db.SaveChangesAsync(ct);

        var anmeldungen = db.Anmeldungen.Where(a => a.KontoId == kontoId).Select(a => a.TerminId);
        var soll = await db.Kanaele.Where(k => !k.Archiviert && (
                k.Art == KanalArt.Verein
                || (k.Art == KanalArt.Gruppe && k.BezugId != null && gruppenIds.Contains(k.BezugId.Value))
                || (k.Art == KanalArt.Event && k.BezugId != null && anmeldungen.Contains(k.BezugId.Value))))
            .Select(k => k.Id).ToListAsync(ct);
        var ist = await db.KanalMitglieder.Where(m => m.KontoId == kontoId).Select(m => m.KanalId).ToListAsync(ct);

        foreach (var id in soll.Except(ist))
        {
            db.KanalMitglieder.Add(new KanalMitglied { KanalId = id, KontoId = kontoId });
        }

        await db.KanalMitglieder
            .Where(m => m.KontoId == kontoId && !soll.Contains(m.KanalId)
                && db.Kanaele.Any(k => k.Id == m.KanalId && k.Art == KanalArt.Gruppe))
            .ExecuteDeleteAsync(ct);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Kanal zu einem Termin holen oder anlegen; Angemeldete und der Ersteller werden Mitglied.</summary>
    public async Task<Guid> TerminKanalAsync(Termin termin, Guid kontoId, TimeZoneInfo zone, CancellationToken ct)
    {
        var kanal = await db.Kanaele.FirstOrDefaultAsync(k => k.Art == KanalArt.Event && k.BezugId == termin.Id, ct);
        if (kanal is null)
        {
            var datum = TimeZoneInfo.ConvertTime(termin.Beginn, zone).ToString("dd.MM.yyyy", System.Globalization.CultureInfo.InvariantCulture);
            kanal = new Kanal { Art = KanalArt.Event, Name = $"{termin.Titel} ({datum})", BezugId = termin.Id };
            db.Kanaele.Add(kanal);
        }

        var konten = await db.Anmeldungen.Where(a => a.TerminId == termin.Id).Select(a => a.KontoId).ToListAsync(ct);
        konten.Add(termin.ErstelltVon);
        konten.Add(kontoId);
        var vorhanden = await db.KanalMitglieder.Where(m => m.KanalId == kanal.Id).Select(m => m.KontoId).ToListAsync(ct);
        foreach (var k in konten.Distinct().Except(vorhanden))
        {
            if (await db.Konten.AnyAsync(x => x.Id == k, ct))
            {
                // Wer den Termin angelegt hat, moderiert den Terminkanal.
                db.KanalMitglieder.Add(new KanalMitglied { KanalId = kanal.Id, KontoId = k, Moderator = k == termin.ErstelltVon });
            }
        }

        await db.SaveChangesAsync(ct);
        return kanal.Id;
    }

    public async Task<Guid> DirektKanalAsync(Guid ich, Guid andere, CancellationToken ct)
    {
        var id = await db.Kanaele.Where(k => k.Art == KanalArt.Direkt
                && db.KanalMitglieder.Count(m => m.KanalId == k.Id) == 2
                && db.KanalMitglieder.Any(m => m.KanalId == k.Id && m.KontoId == ich)
                && db.KanalMitglieder.Any(m => m.KanalId == k.Id && m.KontoId == andere))
            .Select(k => (Guid?)k.Id).FirstOrDefaultAsync(ct);
        if (id is { } vorhanden)
        {
            return vorhanden;
        }

        // Im Direktkanal moderieren beide.
        var kanal = new Kanal { Art = KanalArt.Direkt, Name = "Direkt" };
        db.Kanaele.Add(kanal);
        db.KanalMitglieder.Add(new KanalMitglied { KanalId = kanal.Id, KontoId = ich, Moderator = true });
        db.KanalMitglieder.Add(new KanalMitglied { KanalId = kanal.Id, KontoId = andere, Moderator = true });
        await db.SaveChangesAsync(ct);
        return kanal.Id;
    }

    public Task<bool> IstMitgliedAsync(Guid kanalId, Guid kontoId, CancellationToken ct) =>
        db.KanalMitglieder.AnyAsync(m => m.KanalId == kanalId && m.KontoId == kontoId, ct);

    /// <summary>
    /// Moderator ist, wer im Kanal als Moderator eingetragen ist; im Direktkanal beide; in Vereins-, Gruppen-, Termin- und
    /// Systemkanälen außerdem, wer das Recht „Chat moderieren“ hat. Admin = Recht „Chat verwalten“ (auch ohne Mitgliedschaft).
    /// </summary>
    public async Task<KanalRolle?> RolleAsync(Guid kanalId, System.Security.Claims.ClaimsPrincipal user, CancellationToken ct)
    {
        var k = await db.Kanaele.FirstOrDefaultAsync(x => x.Id == kanalId, ct);
        if (k is null)
        {
            return null;
        }

        var konto = Auth.Berechtigung.KontoId(user);
        var eintrag = await db.KanalMitglieder.Where(m => m.KanalId == kanalId && m.KontoId == konto).Select(m => (bool?)m.Moderator)
            .FirstOrDefaultAsync(ct);
        var mitglied = eintrag is not null;
        var moderator = mitglied && (eintrag == true || k.Art == KanalArt.Direkt
            || (k.Art is not KanalArt.Eigener && Auth.Berechtigung.HatRecht(user, Core.Plattform.Rechte.ChatModerieren)));
        return new KanalRolle(k, mitglied, moderator, Auth.Berechtigung.HatRecht(user, Core.Plattform.Rechte.ChatVerwalten));
    }

    /// <summary>Kanäle (aus <paramref name="kanaele"/>), in denen das Konto moderiert.</summary>
    public async Task<HashSet<Guid>> ModeriertAsync(IEnumerable<Guid> kanaele, System.Security.Claims.ClaimsPrincipal user, CancellationToken ct)
    {
        var ids = kanaele.Distinct().ToList();
        var konto = Auth.Berechtigung.KontoId(user);
        var global = Auth.Berechtigung.HatRecht(user, Core.Plattform.Rechte.ChatModerieren);
        return (await (from m in db.KanalMitglieder
                       join k in db.Kanaele on m.KanalId equals k.Id
                       where ids.Contains(m.KanalId) && m.KontoId == konto
                             && (m.Moderator || k.Art == KanalArt.Direkt || (global && k.Art != KanalArt.Eigener))
                       select m.KanalId).ToListAsync(ct)).ToHashSet();
    }

    /// <summary>Ausgeblendetes nur für Absender, Moderatoren des Kanals und Admin; für alle anderen ohne Inhalt.</summary>
    public static List<NachrichtDto> Filtern(List<NachrichtDto> seite, Guid ich, IReadOnlySet<Guid> moderiert, bool admin) =>
        seite.Select(n =>
        {
            var darf = admin || n.KontoId == ich || moderiert.Contains(n.KanalId);
            if (n.Ausgeblendet && !darf)
            {
                return n with { Text = "", Anhaenge = null, BootId = null, BootName = "", Breite = null, Laenge = null, AufnahmeZeit = null };
            }

            return darf || n.Anhaenge is null || !n.Anhaenge.Any(a => a.Ausgeblendet)
                ? n
                : n with { Anhaenge = n.Anhaenge.Select(a => a.Ausgeblendet ? a with { Dateiname = "", MimeTyp = "", Groesse = 0 } : a).ToList() };
        }).ToList();

    /// <summary>Anhänge (ohne Inhalt) und Reaktionen zu einer Seite Nachrichten ergänzen.</summary>
    public async Task<List<NachrichtDto>> MitAnhaengenAsync(List<NachrichtDto> seite, CancellationToken ct)
    {
        var ids = seite.Where(n => !n.Geloescht).Select(n => n.Id).ToList();
        if (ids.Count == 0)
        {
            return seite;
        }

        var anhaenge = (await db.NachrichtAnhaenge.AsNoTracking().Where(a => ids.Contains(a.NachrichtId)).OrderBy(a => a.Nr)
                .Select(a => new { a.NachrichtId, Dto = new AnhangDto(a.Id, a.Dateiname, a.MimeTyp, a.Groesse, a.Ausgeblendet != null, a.Grund) }).ToListAsync(ct))
            .ToLookup(a => a.NachrichtId, a => a.Dto);
        var reaktionen = await ReaktionenAsync(ids, ct);
        return seite.Select(n =>
        {
            var x = anhaenge.Contains(n.Id) ? n with { Anhaenge = anhaenge[n.Id].ToList() } : n;
            return reaktionen.TryGetValue(n.Id, out var r) ? x with { Reaktionen = r } : x;
        }).ToList();
    }

    /// <summary>Reaktionen je Nachricht, Symbole in der Reihenfolge der Auswahl, je Symbol in der Reihenfolge des Reagierens.</summary>
    public async Task<Dictionary<Guid, IReadOnlyList<ReaktionDto>>> ReaktionenAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var roh = await (from r in db.NachrichtReaktionen.AsNoTracking()
                         join k in db.Konten on r.KontoId equals k.Id
                         where ids.Contains(r.NachrichtId)
                         orderby r.Zeit
                         select new { r.NachrichtId, r.Symbol, r.KontoId, k.Name }).ToListAsync(ct);
        int Rang(string s)
        {
            var i = NachrichtReaktion.Symbole.ToList().IndexOf(s);
            return i < 0 ? int.MaxValue : i;
        }

        return roh.GroupBy(r => r.NachrichtId).ToDictionary(g => g.Key, g => (IReadOnlyList<ReaktionDto>)g.GroupBy(r => r.Symbol)
            .OrderBy(s => Rang(s.Key))
            .Select(s => new ReaktionDto(s.Key, s.Select(r => r.KontoId).ToList(), s.Select(r => r.Name).ToList())).ToList());
    }

    /// <summary>
    /// Reaktion umschalten (setzen bzw. zurücknehmen): nur in Kanälen, in denen das Konto Mitglied ist, nicht bei gelöschten oder
    /// ausgeblendeten Nachrichten und nicht in inaktiven Kanälen. Verteilt die neuen Reaktionen an alle im Kanal.
    /// </summary>
    public async Task<IReadOnlyList<ReaktionDto>?> ReagierenAsync(Guid nachrichtId, Guid kontoId, string symbol, CancellationToken ct)
    {
        var n = await (from x in db.Nachrichten
                       join k in db.Kanaele on x.KanalId equals k.Id
                       where x.Id == nachrichtId && x.Geloescht == null && x.Ausgeblendet == null && !k.Inaktiv && !k.Archiviert
                             && db.KanalMitglieder.Any(m => m.KanalId == x.KanalId && m.KontoId == kontoId)
                       select new { x.Id, x.KanalId }).FirstOrDefaultAsync(ct);
        if (n is null)
        {
            return null;
        }

        var da = await db.NachrichtReaktionen.FirstOrDefaultAsync(r => r.NachrichtId == nachrichtId && r.KontoId == kontoId && r.Symbol == symbol, ct);
        if (da is null)
        {
            db.NachrichtReaktionen.Add(new NachrichtReaktion { NachrichtId = nachrichtId, KontoId = kontoId, Symbol = symbol, Zeit = clock.GetUtcNow() });
        }
        else
        {
            db.NachrichtReaktionen.Remove(da);
        }

        await db.SaveChangesAsync(ct);
        var liste = (await ReaktionenAsync([nachrichtId], ct)).GetValueOrDefault(nachrichtId) ?? [];
        await VerteilenAsync(n.KanalId, "reaktion", new { n.Id, n.KanalId, Reaktionen = liste }, ct);
        return liste;
    }

    public async Task<NachrichtDto> SendenAsync(Guid kanalId, Guid kontoId, string text, CancellationToken ct,
        Guid? bootId = null, string? bootName = null, (double Breite, double Laenge)? position = null, IReadOnlyList<NeuerAnhang>? anhaenge = null,
        DateTimeOffset? aufnahmeZeit = null)
    {
        var jetzt = clock.GetUtcNow();
        // ID aus demselben Zeitstempel wie „Erstellt“, damit Sortierung nach ID und Zeit übereinstimmen.
        var n = new Nachricht
        {
            Id = Guid.CreateVersion7(jetzt), KanalId = kanalId, KontoId = kontoId, Text = text, Erstellt = jetzt,
            BootId = bootId, BootName = bootName ?? "", Breite = position?.Breite, Laenge = position?.Laenge,
            AufnahmeZeit = aufnahmeZeit,
        };
        db.Nachrichten.Add(n);
        var liste = (anhaenge ?? []).Select((a, i) => new NachrichtAnhang
        {
            NachrichtId = n.Id, Daten = a.Daten, MimeTyp = a.MimeTyp, Dateiname = a.Dateiname, Groesse = a.Daten.Length, Nr = i,
        }).ToList();
        db.NachrichtAnhaenge.AddRange(liste);
        // Eigene Nachricht gilt als gelesen.
        await db.KanalMitglieder.Where(m => m.KanalId == kanalId && m.KontoId == kontoId)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.ZuletztGelesen, n.Id), ct);
        await db.SaveChangesAsync(ct);

        var autor = await db.Konten.Where(k => k.Id == kontoId).Select(k => k.Name).FirstAsync(ct);
        var dto = new NachrichtDto(n.Id, kanalId, kontoId, autor, n.Text, n.Erstellt, false, n.BootId, n.BootName, n.Breite, n.Laenge,
            liste.Count == 0 ? null : liste.Select(a => new AnhangDto(a.Id, a.Dateiname, a.MimeTyp, a.Groesse)).ToList(), n.AufnahmeZeit);
        await VerteilenAsync(kanalId, "nachricht", dto, ct);
        return dto;
    }

    /// <summary>
    /// Nachricht löschen: die eigene (als Mitglied) oder – mit <paramref name="admin"/> – jede, auch ohne Mitgliedschaft. Was die
    /// Administration entfernt, ist als solches gekennzeichnet und steht (ohne Inhalt) im Protokoll.
    /// </summary>
    public async Task<bool> LoeschenAsync(Guid nachrichtId, Guid kontoId, bool admin, CancellationToken ct)
    {
        var n = await db.Nachrichten.FirstOrDefaultAsync(x => x.Id == nachrichtId, ct);
        var eigene = n is not null && n.KontoId == kontoId && await IstMitgliedAsync(n.KanalId, kontoId, ct);
        if (n is null || n.Geloescht is not null || (!eigene && !admin))
        {
            return false;
        }

        n.Geloescht = clock.GetUtcNow();
        n.Text = string.Empty;
        n.Breite = null;
        n.Laenge = null;
        n.AufnahmeZeit = null;
        n.BootId = null;
        n.BootName = "";
        if (!eigene)
        {
            n.AdminEntfernt = true;
            var kanal = await db.Kanaele.Where(k => k.Id == n.KanalId).Select(k => k.Name).FirstOrDefaultAsync(ct) ?? "";
            Protokollierung.Protokoll.Ereignis(db, Core.Plattform.ProtokollArt.Geloescht, "Chat-Beitrag", n.Id, kanal,
                "Beitrag von der Administration entfernt" + (n.Grund is { } g ? $" (Grund: {g})" : ""));
        }

        await db.NachrichtAnhaenge.Where(a => a.NachrichtId == n.Id).ExecuteDeleteAsync(ct);
        await db.SaveChangesAsync(ct);
        await VerteilenAsync(n.KanalId, "geloescht", new { n.Id, n.KanalId }, ct);
        return true;
    }

    internal async Task VerteilenAsync(Guid kanalId, string ereignis, object daten, CancellationToken ct)
    {
        var empfaenger = await db.KanalMitglieder.Where(m => m.KanalId == kanalId).Select(m => m.KontoId.ToString()).ToListAsync(ct);
        await hub.Clients.Users(empfaenger).SendAsync(ereignis, daten, ct);
    }
}
