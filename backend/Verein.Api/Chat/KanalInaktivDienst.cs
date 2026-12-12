using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Protokollierung;
using Verein.Core.Chat;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Chat;

/// <summary>
/// Setzt eigene, Gruppen- und Terminkanäle ohne Beiträge seit <see cref="ProtokollEinstellung.ChatInaktivMonate"/> Monaten
/// automatisch inaktiv. Einen Monat vorher (mindestens <see cref="MindestVorlauf"/> Tage) bekommen die Moderatoren einen
/// Hinweis in ihrem Systemkanal „Hinweise“; schreibt bis dahin jemand oder aktiviert ein Moderator den Kanal, bleibt er aktiv.
/// Vereins-, System- und Direktkanäle sind ausgenommen. Nachrichten des System-Kontos zählen nicht als Beitrag.
/// </summary>
public sealed partial class KanalInaktivDienst(IServiceScopeFactory scopes, TimeProvider clock, ILogger<KanalInaktivDienst> logger) : BackgroundService
{
    public const int VorlaufTage = 30;
    public const int MindestVorlauf = 14;
    public const string HinweisKanal = "Hinweise";

    private static readonly KanalArt[] Arten = [KanalArt.Eigener, KanalArt.Gruppe, KanalArt.Event];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(3), clock, stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<VereinDbContext>();
                    var chat = scope.ServiceProvider.GetRequiredService<ChatService>();
                    var zone = scope.ServiceProvider.GetRequiredService<Vereinszeit>().Zone;
                    await PruefenAsync(db, chat, clock.GetUtcNow(), zone, stoppingToken);
                }
                catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException or Npgsql.NpgsqlException)
                {
                    LogFehler(logger, ex);
                }

                await Task.Delay(TimeSpan.FromHours(24), clock, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    /// <summary>Tag, ab dem der Kanal inaktiv wird: Ende der Frist, aber nie früher als <see cref="MindestVorlauf"/> Tage nach dem Hinweis.</summary>
    public static DateTimeOffset InaktivAb(DateTimeOffset letzte, DateTimeOffset hinweis, int monate)
    {
        var frist = letzte.AddMonths(monate);
        var mindest = hinweis.AddDays(MindestVorlauf);
        return frist > mindest ? frist : mindest;
    }

    public static async Task<(int Gewarnt, int Inaktiv)> PruefenAsync(VereinDbContext db, ChatService chat, DateTimeOffset jetzt, TimeZoneInfo zone,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(chat);
        var monate = (await Protokoll.EinstellungAsync(db, ct)).ChatInaktivMonate;
        if (monate <= 0)
        {
            return (0, 0);
        }

        var system = await SicherheitsHinweis.SystemKontoAsync(db, ct);
        var warnGrenze = jetzt.AddMonths(-monate).AddDays(VorlaufTage);
        var kandidaten = await db.Kanaele
            .Where(k => !k.Inaktiv && !k.Archiviert && Arten.Contains(k.Art))
            .Select(k => new
            {
                Kanal = k,
                Beitrag = db.Nachrichten.Where(n => n.KanalId == k.Id && n.KontoId != system.Id).Max(n => (DateTimeOffset?)n.Erstellt),
            })
            .ToListAsync(ct);

        int gewarnt = 0, inaktiv = 0;
        foreach (var x in kandidaten)
        {
            var k = x.Kanal;
            var letzte = new[] { k.ErstelltAm, k.AktivSeit ?? DateTimeOffset.MinValue, x.Beitrag ?? DateTimeOffset.MinValue }.Max();
            if (letzte >= warnGrenze)
            {
                continue;
            }

            // Hinweis fehlt oder stammt aus der Zeit vor dem letzten Beitrag: (erneut) warnen.
            if (k.InaktivHinweisAm is not { } hinweis || hinweis < letzte)
            {
                k.InaktivHinweisAm = jetzt;
                var ab = TimeZoneInfo.ConvertTime(InaktivAb(letzte, jetzt, monate), zone).ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
                await AnModeratorenAsync(db, chat, system.Id, k,
                    $"⏳ Im Kanal „{k.Name}“ gibt es seit {(x.Beitrag is null ? "der Anlage am " : "")}{TimeZoneInfo.ConvertTime(letzte, zone).ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)} "
                    + $"keine Beiträge. Er wird am {ab} automatisch inaktiv gesetzt (lesbar, aber keine neuen Nachrichten), wenn bis dahin niemand schreibt. "
                    + "Soll er aktiv bleiben, schreib einfach etwas hinein.", ct);
                gewarnt++;
                continue;
            }

            if (jetzt < InaktivAb(letzte, hinweis, monate))
            {
                continue;
            }

            k.Inaktiv = true;
            Protokoll.Ereignis(db, ProtokollArt.Geaendert, "Chat-Kanal", k.Id, k.Name, $"Automatisch inaktiv gesetzt: {monate} Monate ohne Beiträge");
            await AnModeratorenAsync(db, chat, system.Id, k,
                $"💤 Der Kanal „{k.Name}“ wurde nach {monate} Monaten ohne Beiträge automatisch inaktiv gesetzt. "
                + "Wieder aktivieren: im Kanal „🛡 Mitglieder & Moderation“ → „Wieder aktivieren“.", ct);
            await chat.VerteilenAsync(k.Id, "kanal", new { id = k.Id }, ct);
            inaktiv++;
        }

        await db.SaveChangesAsync(ct);
        return (gewarnt, inaktiv);
    }

    /// <summary>
    /// Wer den Hinweis bekommt: eingetragene Moderatoren; ohne solche die Mitglieder mit „Chat moderieren“; sonst wer „Chat verwalten“ hat.
    /// </summary>
    internal static async Task<List<Guid>> EmpfaengerAsync(VereinDbContext db, Kanal k, DateOnly heute, CancellationToken ct)
    {
        var mods = await db.KanalMitglieder.Where(m => m.KanalId == k.Id && m.Moderator).Select(m => m.KontoId).ToListAsync(ct);
        if (mods.Count > 0)
        {
            return mods;
        }

        var mitRecht = (string recht) => db.KontoRollen
            .Where(r => (r.GueltigBis == null || r.GueltigBis >= heute) && r.Rolle!.Rechte.Contains(recht))
            .Select(r => r.KontoId).Where(id => db.Konten.Any(x => x.Id == id && !x.Gesperrt));
        var moderierer = await mitRecht(Rechte.ChatModerieren)
            .Where(id => db.KanalMitglieder.Any(m => m.KanalId == k.Id && m.KontoId == id)).Distinct().ToListAsync(ct);
        return moderierer.Count > 0 ? moderierer : await mitRecht(Rechte.ChatVerwalten).Distinct().ToListAsync(ct);
    }

    private static async Task AnModeratorenAsync(VereinDbContext db, ChatService chat, Guid systemId, Kanal k, string text, CancellationToken ct)
    {
        foreach (var konto in await EmpfaengerAsync(db, k, DateOnly.FromDateTime(DateTime.UtcNow), ct))
        {
            await HinweisAsync(db, chat, systemId, konto, text, ct);
        }
    }

    /// <summary>Persönlicher Systemkanal „Hinweise“ eines Kontos (einziges Mitglied), angelegt beim ersten Hinweis.</summary>
    internal static async Task HinweisAsync(VereinDbContext db, ChatService chat, Guid systemId, Guid kontoId, string text, CancellationToken ct)
    {
        var kanal = await db.Kanaele.FirstOrDefaultAsync(x => x.Art == KanalArt.System && x.BezugId == kontoId && x.Name == HinweisKanal, ct);
        if (kanal is null)
        {
            kanal = new Kanal { Art = KanalArt.System, Name = HinweisKanal, BezugId = kontoId };
            db.Kanaele.Add(kanal);
            db.KanalMitglieder.Add(new KanalMitglied { KanalId = kanal.Id, KontoId = kontoId });
            await db.SaveChangesAsync(ct);
        }

        await chat.SendenAsync(kanal.Id, systemId, text, ct);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Prüfung inaktiver Chat-Kanäle fehlgeschlagen")]
    private static partial void LogFehler(ILogger logger, Exception ex);
}
