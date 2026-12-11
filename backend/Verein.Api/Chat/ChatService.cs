using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Verein.Core.Chat;
using Verein.Core.Events;
using Verein.Data;

namespace Verein.Api.Chat;

public sealed record NachrichtDto(Guid Id, Guid KanalId, Guid KontoId, string Autor, string Text, DateTimeOffset Erstellt, bool Geloescht,
    Guid? BootId, string BootName, double? Breite, double? Laenge);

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
                db.KanalMitglieder.Add(new KanalMitglied { KanalId = kanal.Id, KontoId = k });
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

        var kanal = new Kanal { Art = KanalArt.Direkt, Name = "Direkt" };
        db.Kanaele.Add(kanal);
        db.KanalMitglieder.Add(new KanalMitglied { KanalId = kanal.Id, KontoId = ich });
        db.KanalMitglieder.Add(new KanalMitglied { KanalId = kanal.Id, KontoId = andere });
        await db.SaveChangesAsync(ct);
        return kanal.Id;
    }

    public Task<bool> IstMitgliedAsync(Guid kanalId, Guid kontoId, CancellationToken ct) =>
        db.KanalMitglieder.AnyAsync(m => m.KanalId == kanalId && m.KontoId == kontoId, ct);

    public async Task<NachrichtDto> SendenAsync(Guid kanalId, Guid kontoId, string text, CancellationToken ct,
        Guid? bootId = null, string? bootName = null, (double Breite, double Laenge)? position = null)
    {
        var jetzt = clock.GetUtcNow();
        // ID aus demselben Zeitstempel wie „Erstellt“, damit Sortierung nach ID und Zeit übereinstimmen.
        var n = new Nachricht
        {
            Id = Guid.CreateVersion7(jetzt), KanalId = kanalId, KontoId = kontoId, Text = text, Erstellt = jetzt,
            BootId = bootId, BootName = bootName ?? "", Breite = position?.Breite, Laenge = position?.Laenge,
        };
        db.Nachrichten.Add(n);
        // Eigene Nachricht gilt als gelesen.
        await db.KanalMitglieder.Where(m => m.KanalId == kanalId && m.KontoId == kontoId)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.ZuletztGelesen, n.Id), ct);
        await db.SaveChangesAsync(ct);

        var autor = await db.Konten.Where(k => k.Id == kontoId).Select(k => k.Name).FirstAsync(ct);
        var dto = new NachrichtDto(n.Id, kanalId, kontoId, autor, n.Text, n.Erstellt, false, n.BootId, n.BootName, n.Breite, n.Laenge);
        await VerteilenAsync(kanalId, "nachricht", dto, ct);
        return dto;
    }

    public async Task<bool> LoeschenAsync(Guid nachrichtId, Guid kontoId, bool moderator, CancellationToken ct)
    {
        var n = await db.Nachrichten.FirstOrDefaultAsync(x => x.Id == nachrichtId, ct);
        if (n is null || n.Geloescht is not null || (n.KontoId != kontoId && !moderator) || !await IstMitgliedAsync(n.KanalId, kontoId, ct))
        {
            return false;
        }

        n.Geloescht = clock.GetUtcNow();
        n.Text = string.Empty;
        n.Breite = null;
        n.Laenge = null;
        await db.SaveChangesAsync(ct);
        await VerteilenAsync(n.KanalId, "geloescht", new { n.Id, n.KanalId }, ct);
        return true;
    }

    private async Task VerteilenAsync(Guid kanalId, string ereignis, object daten, CancellationToken ct)
    {
        var empfaenger = await db.KanalMitglieder.Where(m => m.KanalId == kanalId).Select(m => m.KontoId.ToString()).ToListAsync(ct);
        await hub.Clients.Users(empfaenger).SendAsync(ereignis, daten, ct);
    }
}
