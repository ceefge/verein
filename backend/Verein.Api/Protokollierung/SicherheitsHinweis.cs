using Microsoft.EntityFrameworkCore;
using Verein.Api.Auth;
using Verein.Api.Chat;
using Verein.Core.Chat;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Protokollierung;

/// <summary>
/// Hinweise an die Admins im Systemkanal „Sicherheit“ (docs/PROTOKOLL.md 2.3). Mitglieder des Kanals sind alle Konten mit
/// <c>system.benutzer</c>; die Mail kommt über die normale Chat-Benachrichtigung. Höchstens 10 Hinweise je Stunde,
/// danach eine Sammelmeldung.
/// </summary>
public sealed class SicherheitsHinweis(VereinDbContext db, ChatService chat, TimeProvider clock)
{
    public const string KanalName = "Sicherheit";
    public const int MaxJeStunde = 10;

    public async Task SendenAsync(string text, CancellationToken ct)
    {
        var einstellung = await Protokoll.EinstellungAsync(db, ct);
        if (!einstellung.HinweisChat)
        {
            return;
        }

        var system = await SystemKontoAsync(db, ct);
        var kanal = await KanalAsync(ct);
        var seit = clock.GetUtcNow().AddHours(-1);
        var anzahl = await db.Nachrichten.CountAsync(n => n.KanalId == kanal.Id && n.KontoId == system.Id && n.Erstellt > seit, ct);
        if (anzahl > MaxJeStunde)
        {
            return;
        }

        if (anzahl == MaxJeStunde)
        {
            text = "⚠️ Viele Sperren in der letzten Stunde. Weitere Hinweise werden für diese Stunde zurückgehalten – bitte das Protokoll (Verwaltung → Protokoll → Sperren) ansehen.";
        }

        await chat.SendenAsync(kanal.Id, system.Id, text, ct);
    }

    private async Task<Kanal> KanalAsync(CancellationToken ct)
    {
        var kanal = await db.Kanaele.FirstOrDefaultAsync(k => k.Art == KanalArt.System && k.Name == KanalName, ct);
        if (kanal is null)
        {
            kanal = new Kanal { Art = KanalArt.System, Name = KanalName };
            db.Kanaele.Add(kanal);
            await db.SaveChangesAsync(ct);
        }

        // Mitglieder abgleichen: alle Konten mit system.benutzer (über eine gültige Rolle), nicht gesperrt.
        var heute = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var soll = await db.KontoRollen
            .Where(r => (r.GueltigBis == null || r.GueltigBis >= heute) && r.Rolle!.Rechte.Contains(Rechte.SystemBenutzer))
            .Select(r => r.KontoId).Distinct()
            .Where(id => db.Konten.Any(k => k.Id == id && !k.Gesperrt))
            .ToListAsync(ct);
        var ist = await db.KanalMitglieder.Where(m => m.KanalId == kanal.Id).Select(m => m.KontoId).ToListAsync(ct);
        foreach (var id in soll.Except(ist))
        {
            db.KanalMitglieder.Add(new KanalMitglied { KanalId = kanal.Id, KontoId = id });
        }

        var weg = ist.Except(soll).ToList();
        if (weg.Count > 0)
        {
            await db.KanalMitglieder.Where(m => m.KanalId == kanal.Id && weg.Contains(m.KontoId)).ExecuteDeleteAsync(ct);
        }

        await db.SaveChangesAsync(ct);
        return kanal;
    }

    /// <summary>Technisches Konto „System“ als Absender (gesperrt, ohne nutzbares Kennwort, in Listen ausgeblendet).</summary>
    public static async Task<Konto> SystemKontoAsync(VereinDbContext db, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        var konto = await db.Konten.FirstOrDefaultAsync(k => k.Email == Konto.SystemEmail, ct);
        if (konto is null)
        {
            konto = new Konto { Email = Konto.SystemEmail, Name = "System", PasswordHash = "!", Gesperrt = true };
            db.Konten.Add(konto);
            await db.SaveChangesAsync(ct);
        }

        return konto;
    }
}
