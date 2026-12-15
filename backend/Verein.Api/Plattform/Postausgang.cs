using System.Net;
using System.Net.Mail;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Plattform;

/// <summary>Mails in den Postausgang stellen (gleiche Transaktion wie der Auslöser; gespeichert wird vom Aufrufer).</summary>
public static partial class Postausgang
{
    /// <summary>Anlässe mit Zugangsdaten bzw. Reset-Link: nach dem Versand wird die gespeicherte Kopie maskiert.</summary>
    public static readonly IReadOnlySet<string> MitGeheimnis = new HashSet<string>(StringComparer.Ordinal)
    {
        Benutzer.AnlassZugang, Auth.KennwortEndpoints.AnlassReset,
    };

    /// <summary>Startkennwort und Reset-Token im Text unkenntlich machen (Anzeige im Postausgang, gespeicherte Kopie nach Versand).</summary>
    public static string Maskieren(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        text = KennwortMuster().Replace(text, "${z}••••••••");
        return TokenMuster().Replace(text, "${z}••••••••");
    }

    [GeneratedRegex(@"(?<z>Kennwort \(nur für die [^)\r\n]*\): )[^\r\n]+")]
    private static partial Regex KennwortMuster();

    [GeneratedRegex(@"(?<z>kennwort-neu\?token=)[A-Za-z0-9_\-]+")]
    private static partial Regex TokenMuster();

    public static MailAusgang Einreihen(VereinDbContext db, string an, string anName, string betreff, string text, string anlass,
        DateTimeOffset jetzt, Guid? bezugId = null, params MailAnhang[] anhaenge)
    {
        ArgumentNullException.ThrowIfNull(db);
        var mail = new MailAusgang
        {
            An = an, AnName = anName, Betreff = betreff, Text = text, Anlass = anlass, BezugId = bezugId,
            Erstellt = jetzt, NaechsterVersuch = jetzt, Status = MailStatus.Wartend,
        };
        mail.Anhaenge.AddRange(anhaenge);
        db.MailAusgang.Add(mail);
        return mail;
    }

    /// <summary>Signal-Nachricht an eine bestätigte Nummer (E.164) einreihen; der Betreff erscheint nur in der Verwaltung.</summary>
    public static MailAusgang EinreihenSignal(VereinDbContext db, string nummer, string anName, string betreff, string text, string anlass,
        DateTimeOffset jetzt)
    {
        ArgumentNullException.ThrowIfNull(db);
        var eintrag = new MailAusgang
        {
            Kanal = AusgangKanal.Signal, An = nummer, AnName = anName, Betreff = betreff, Text = text, Anlass = anlass,
            Erstellt = jetzt, NaechsterVersuch = jetzt, Status = MailStatus.Wartend,
        };
        db.MailAusgang.Add(eintrag);
        return eintrag;
    }
}

/// <summary>
/// Verschickt den Postausgang mit Rate-Limit (<see cref="MailOptions.JeMinute"/>) und Wiederholung mit Backoff. Ohne
/// SMTP-Server schreibt er .eml-Dateien in die Ablage, damit der PoC ohne Mailserver vorführbar ist. Die SMTP-Einstellungen
/// liest er in jeder Runde neu (<see cref="MailEinstellungen.WirksamAsync"/>): Änderungen in der Verwaltung gelten ohne Neustart.
/// </summary>
public sealed partial class MailVersandDienst(IServiceScopeFactory scopes, IOptions<AppOptions> options, IHostEnvironment env,
    GeheimnisSchutz schutz, TimeProvider clock, ILogger<MailVersandDienst> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10), clock);
        do
        {
            try
            {
                await RundeAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFehler(log, ex);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task RundeAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VereinDbContext>();
        var o = (await MailEinstellungen.WirksamAsync(db, options.Value.Mail, schutz, ct)).Optionen;
        // Je Runde (10 s) ein Sechstel des Minutenlimits.
        var anzahl = Math.Max(1, o.JeMinute / 6);
        var jetzt = clock.GetUtcNow();
        var mails = await db.MailAusgang.Include(m => m.Anhaenge)
            .Where(m => m.Kanal == AusgangKanal.Mail && m.Status == MailStatus.Wartend && m.NaechsterVersuch <= jetzt)
            .OrderBy(m => m.NaechsterVersuch).Take(anzahl).ToListAsync(ct);
        if (mails.Count == 0)
        {
            return;
        }

        using var client = SmtpVersand.Client(o, env.ContentRootPath);
        foreach (var m in mails)
        {
            try
            {
                using var msg = SmtpVersand.Nachricht(o, m.An, m.AnName, m.Betreff, m.Text);
                foreach (var a in m.Anhaenge)
                {
                    msg.Attachments.Add(new Attachment(new MemoryStream(a.Inhalt), a.Dateiname, a.MimeTyp));
                }

                await client.SendMailAsync(msg, ct);
                m.Status = MailStatus.Gesendet;
                m.Gesendet = clock.GetUtcNow();
                if (Postausgang.MitGeheimnis.Contains(m.Anlass))
                {
                    m.Text = Postausgang.Maskieren(m.Text);
                }

                m.Fehler = string.Empty;
            }
            catch (Exception ex) when (ex is SmtpException or FormatException or IOException or InvalidOperationException)
            {
                m.Versuche++;
                m.Fehler = ex.Message.Length > 1000 ? ex.Message[..1000] : ex.Message;
                m.Status = m.Versuche >= MailAusgang.MaxVersuche || ex is FormatException ? MailStatus.Fehler : MailStatus.Wartend;
                m.NaechsterVersuch = clock.GetUtcNow().AddMinutes(Math.Pow(2, m.Versuche));
                LogVersuch(log, m.An, m.Versuche, m.Fehler);
            }
        }

        await db.SaveChangesAsync(ct);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Mailversand fehlgeschlagen")]
    private static partial void LogFehler(ILogger logger, Exception ex);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Mail an {An} fehlgeschlagen ({Versuch}): {Fehler}")]
    private static partial void LogVersuch(ILogger logger, string an, int versuch, string fehler);
}

/// <summary>SMTP-Client und Nachricht für Postausgang und Testmail – beide verschicken auf demselben Weg.</summary>
public static class SmtpVersand
{
    /// <summary>Ohne Host: .eml-Dateien in die Ablage (kein Versand); sonst SMTP mit optionalem STARTTLS und Anmeldung.</summary>
    public static SmtpClient Client(MailOptions o, string contentRoot)
    {
        ArgumentNullException.ThrowIfNull(o);
        if (string.IsNullOrWhiteSpace(o.Host))
        {
            var ablage = Path.GetFullPath(Path.Combine(contentRoot, o.Ablage));
            Directory.CreateDirectory(ablage);
            return new SmtpClient { DeliveryMethod = SmtpDeliveryMethod.SpecifiedPickupDirectory, PickupDirectoryLocation = ablage };
        }

        var client = new SmtpClient(o.Host, o.Port) { EnableSsl = o.StartTls, Timeout = 30_000 };
        if (!string.IsNullOrEmpty(o.Benutzer))
        {
            client.Credentials = new NetworkCredential(o.Benutzer, o.Kennwort);
        }

        return client;
    }

    public static MailMessage Nachricht(MailOptions o, string an, string anName, string betreff, string text)
    {
        ArgumentNullException.ThrowIfNull(o);
        return new MailMessage(new MailAddress(o.Von, o.VonName), new MailAddress(an, anName))
        {
            Subject = betreff, Body = text, IsBodyHtml = false,
            BodyEncoding = System.Text.Encoding.UTF8, SubjectEncoding = System.Text.Encoding.UTF8,
        };
    }
}
