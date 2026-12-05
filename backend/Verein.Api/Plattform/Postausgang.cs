using System.Net;
using System.Net.Mail;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Plattform;

/// <summary>Mails in den Postausgang stellen (gleiche Transaktion wie der Auslöser; gespeichert wird vom Aufrufer).</summary>
public static class Postausgang
{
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
}

/// <summary>
/// Verschickt den Postausgang mit Rate-Limit (<see cref="MailOptions.JeMinute"/>) und Wiederholung mit Backoff. Ohne
/// SMTP-Server schreibt er .eml-Dateien in die Ablage, damit der PoC ohne Mailserver vorführbar ist.
/// </summary>
public sealed partial class MailVersandDienst(IServiceScopeFactory scopes, IOptions<AppOptions> options, IHostEnvironment env,
    TimeProvider clock, ILogger<MailVersandDienst> log) : BackgroundService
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
        var o = options.Value.Mail;
        // Je Runde (10 s) ein Sechstel des Minutenlimits.
        var anzahl = Math.Max(1, o.JeMinute / 6);
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VereinDbContext>();
        var jetzt = clock.GetUtcNow();
        var mails = await db.MailAusgang.Include(m => m.Anhaenge)
            .Where(m => m.Status == MailStatus.Wartend && m.NaechsterVersuch <= jetzt)
            .OrderBy(m => m.NaechsterVersuch).Take(anzahl).ToListAsync(ct);
        if (mails.Count == 0)
        {
            return;
        }

        using var client = Client(o);
        foreach (var m in mails)
        {
            try
            {
                using var msg = new MailMessage(new MailAddress(o.Von, o.VonName), new MailAddress(m.An, m.AnName))
                {
                    Subject = m.Betreff, Body = m.Text, IsBodyHtml = false,
                    BodyEncoding = System.Text.Encoding.UTF8, SubjectEncoding = System.Text.Encoding.UTF8,
                };
                foreach (var a in m.Anhaenge)
                {
                    msg.Attachments.Add(new Attachment(new MemoryStream(a.Inhalt), a.Dateiname, a.MimeTyp));
                }

                await client.SendMailAsync(msg, ct);
                m.Status = MailStatus.Gesendet;
                m.Gesendet = clock.GetUtcNow();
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

    private SmtpClient Client(MailOptions o)
    {
        if (string.IsNullOrWhiteSpace(o.Host))
        {
            var ablage = Path.GetFullPath(Path.Combine(env.ContentRootPath, o.Ablage));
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

    [LoggerMessage(Level = LogLevel.Error, Message = "Mailversand fehlgeschlagen")]
    private static partial void LogFehler(ILogger logger, Exception ex);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Mail an {An} fehlgeschlagen ({Versuch}): {Fehler}")]
    private static partial void LogVersuch(ILogger logger, string an, int versuch, string fehler);
}
