using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Verein.Api.Modulsystem;
using Verein.Api.Plattform;
using Verein.Core.Chat;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Chat;

/// <summary>
/// Mail-Benachrichtigung bei ungelesenen Chat-Nachrichten (Architektur 4.5) je Kontoeinstellung: „sofort“ wird um
/// einige Minuten verzögert und gebündelt, „täglich“ kommt als Zusammenfassung zur gewählten Uhrzeit. Wer inzwischen
/// gelesen hat, bekommt keine Mail; jede Nachricht wird höchstens einmal gemeldet. Je nach <see cref="Konto.ChatWeg"/> geht die
/// Benachrichtigung per Mail, per Signal (mit vollem Nachrichtentext) oder auf beiden Wegen raus.
/// </summary>
public sealed partial class ChatMailDienst(IServiceScopeFactory scopes, ModulStatus module, IOptions<AppOptions> options, TimeProvider clock,
    ILogger<ChatMailDienst> log) : BackgroundService
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            if (!module.IstAktiv("chat"))
            {
                continue;
            }

            try
            {
                await RundeAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFehler(log, ex);
            }
        }
    }

    public async Task RundeAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VereinDbContext>();
        var o = options.Value;
        var jetzt = clock.GetUtcNow();
        var lokal = TimeZoneInfo.ConvertTime(jetzt, o.Zone);
        var heute = DateOnly.FromDateTime(lokal.DateTime);
        var konten = await db.Konten.Where(k => k.ChatMail != ChatMail.Keine).ToListAsync(ct);
        var signalAktiv = konten.Any(k => k.ChatWeg != Benachrichtigungsweg.Mail)
            && (await SignalEinstellungen.WirksamAsync(db, o.Signal, ct)).Optionen.Aktiv;

        foreach (var konto in konten)
        {
            if (konto.ChatMail == ChatMail.Taeglich
                && (konto.ChatMailLetzterTag == heute || TimeOnly.FromDateTime(lokal.DateTime) < konto.ChatMailUhrzeit))
            {
                continue;
            }

            var offen = await UngemeldetAsync(db, konto, ct);
            if (konto.ChatMail == ChatMail.Sofort)
            {
                // Bündeln: erst melden, wenn die älteste ungemeldete Nachricht die Verzögerung erreicht hat.
                if (offen.Count == 0 || offen.Min(n => n.Erstellt) > jetzt.AddMinutes(-o.ChatMailVerzoegerungMinuten))
                {
                    continue;
                }
            }
            else
            {
                konto.ChatMailLetzterTag = heute;
            }

            Melden(db, konto, offen, heute, o, signalAktiv, jetzt);

            await db.SaveChangesAsync(ct);
        }
    }

    /// <summary>
    /// Ungemeldete Nachrichten eines Kontos in den Postausgang stellen – per Mail, Signal oder beides. Signal nur mit bestätigter
    /// Nummer und eingerichtetem Dienst; sonst per Mail, damit niemand Nachrichten verpasst.
    /// </summary>
    public static void Melden(VereinDbContext db, Konto konto, IReadOnlyList<Offen> offen, DateOnly heute, AppOptions o, bool signalAktiv, DateTimeOffset jetzt)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(konto);
        ArgumentNullException.ThrowIfNull(offen);
        ArgumentNullException.ThrowIfNull(o);
        if (offen.Count == 0)
        {
            return;
        }

        konto.ChatMailGemeldetBis = offen.Max(n => n.Id);
        var betreff = konto.ChatMail == ChatMail.Taeglich
            ? $"Chat: Zusammenfassung vom {heute.ToString("dd.MM.yyyy", De)} ({offen.Count} ungelesen)"
            : offen.Count == 1 ? $"Chat: neue Nachricht von {offen[0].Autor}" : $"Chat: {offen.Count} neue Nachrichten";
        var perSignal = konto.ChatWeg != Benachrichtigungsweg.Mail && signalAktiv && konto.SignalBestaetigtAm is not null && konto.SignalNummer.Length > 0;
        if (perSignal)
        {
            Postausgang.EinreihenSignal(db, konto.SignalNummer, konto.Name, betreff, SignalText(offen, o), "chat", jetzt);
        }

        if (!perSignal || konto.ChatWeg == Benachrichtigungsweg.Beide)
        {
            Postausgang.Einreihen(db, konto.Email, konto.Name, betreff, Text(konto, offen, o), "chat", jetzt);
        }
    }

    /// <summary>Signal-Text: kurz, ohne Anrede, mit vollem Nachrichtentext (höchstens 10 je Kanal, je 2000 Zeichen).</summary>
    public static string SignalText(IReadOnlyList<Offen> offen, AppOptions o)
    {
        ArgumentNullException.ThrowIfNull(offen);
        ArgumentNullException.ThrowIfNull(o);
        var sb = new StringBuilder();
        foreach (var kanal in offen.GroupBy(n => n.KanalId))
        {
            var erste = kanal.First();
            var name = erste.Art == KanalArt.Direkt ? $"Direktnachricht von {erste.Autor}" : erste.Kanal;
            if (sb.Length > 0)
            {
                sb.Append('\n');
            }

            sb.Append(CultureInfo.InvariantCulture, $"💬 {name}\n");
            if (kanal.Count() > 10)
            {
                sb.Append(CultureInfo.InvariantCulture, $"… {kanal.Count() - 10} ältere\n");
            }

            foreach (var n in kanal.TakeLast(10))
            {
                var zeit = TimeZoneInfo.ConvertTime(n.Erstellt, o.Zone).ToString("HH:mm", De);
                var text = n.Text.Length == 0 ? "(Foto, Dokument oder Position)" : n.Text.Trim();
                sb.Append(CultureInfo.InvariantCulture, $"{n.Autor} ({zeit}): {(text.Length > 2000 ? text[..2000] + " …" : text)}\n");
            }

            sb.Append(CultureInfo.InvariantCulture, $"{o.BasisUrl.TrimEnd('/')}/chat/{erste.KanalId}\n");
        }

        return sb.ToString().TrimEnd();
    }

    /// <summary>Zeile der Abfrage ungelesener, noch nicht gemeldeter Nachrichten (Spalten in snake_case).</summary>
    public sealed record Offen(Guid Id, Guid KanalId, KanalArt Art, string Kanal, string Autor, string Text, DateTimeOffset Erstellt);

    private static Task<List<Offen>> UngemeldetAsync(VereinDbContext db, Konto konto, CancellationToken ct)
    {
        // UUIDv7 sind zeitlich sortierbar: „id > zuletzt_gelesen“ bzw. „> gemeldet_bis“ statt Zeitvergleich.
        var bis = konto.ChatMailGemeldetBis;
        return db.Database.SqlQuery<Offen>($"""
            SELECT n.id, n.kanal_id, k.art, k.name AS kanal, a.name AS autor, n.text, n.erstellt
            FROM chat.kanal_mitglieder m
            JOIN chat.nachrichten n ON n.kanal_id = m.kanal_id
            JOIN chat.kanaele k ON k.id = n.kanal_id
            JOIN platform.konten a ON a.id = n.konto_id
            WHERE m.konto_id = {konto.Id} AND n.konto_id <> {konto.Id} AND n.geloescht IS NULL
              AND (m.zuletzt_gelesen IS NULL OR n.id > m.zuletzt_gelesen)
              AND ({bis}::uuid IS NULL OR n.id > {bis}::uuid)
            ORDER BY n.id
            LIMIT 500
            """).ToListAsync(ct);
    }

    private static string Text(Konto konto, IReadOnlyList<Offen> offen, AppOptions o)
    {
        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture, $"Hallo {konto.Name},\n\n");
        sb.Append(offen.Count == 1 ? "du hast eine ungelesene Nachricht im Vereins-Chat:\n" : $"du hast {offen.Count} ungelesene Nachrichten im Vereins-Chat:\n");
        foreach (var kanal in offen.GroupBy(n => n.KanalId))
        {
            var erste = kanal.First();
            var name = erste.Art == KanalArt.Direkt ? $"Direktnachricht von {erste.Autor}" : erste.Kanal;
            sb.Append(CultureInfo.InvariantCulture, $"\n» {name} ({kanal.Count()} neu)\n");
            foreach (var n in kanal.TakeLast(5))
            {
                var zeit = TimeZoneInfo.ConvertTime(n.Erstellt, o.Zone).ToString("dd.MM. HH:mm", De);
                var text = n.Text.Length == 0 ? "(Foto, Dokument oder Position)" : n.Text.ReplaceLineEndings(" ");
                sb.Append(CultureInfo.InvariantCulture, $"  {n.Autor}, {zeit}: {(text.Length > 200 ? text[..200] + " …" : text)}\n");
            }

            if (kanal.Count() > 5)
            {
                sb.Append(CultureInfo.InvariantCulture, $"  … und {kanal.Count() - 5} weitere\n");
            }

            sb.Append(CultureInfo.InvariantCulture, $"  {o.BasisUrl.TrimEnd('/')}/chat/{erste.KanalId}\n");
        }

        sb.Append(CultureInfo.InvariantCulture, $"\nBenachrichtigungen ändern: {o.BasisUrl.TrimEnd('/')}/profil?tab=einstellungen\n");
        return sb.ToString();
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Chat-Benachrichtigung fehlgeschlagen")]
    private static partial void LogFehler(ILogger logger, Exception ex);
}
