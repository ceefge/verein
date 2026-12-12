using System.Net.Mail;
using System.Security.Claims;
using MailKit.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Verein.Api.Auth;
using Verein.Api.Protokollierung;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Plattform;

/// <summary>
/// SMTP-Einstellungen unter Verwaltung → Mail-Versand (Recht <c>system.mail</c>). Vorrang: Hat ein Admin die Einstellungen
/// gespeichert, gelten sie vollständig; sonst die Werte aus Umgebung bzw. appsettings (<c>App:Mail</c>, im Container
/// <c>SMTP_*</c>). Das Kennwort wird mit Data Protection verschlüsselt gespeichert und nie an die Oberfläche gegeben.
/// „Verbindung testen“ und „Testmail an mich“ sind ausdrückliche Admin-Aktionen; ohne Host wird nie etwas verschickt.
/// </summary>
public static class MailEinstellungen
{
    public const string QuelleVerwaltung = "Verwaltung";
    public const string QuelleKonfiguration = "Konfiguration";

    /// <summary>Gültige Einstellungen und woher sie kommen.</summary>
    public sealed record Wirksam(MailOptions Optionen, bool AusVerwaltung, bool KennwortUnlesbar)
    {
        public bool KennwortGesetzt => Optionen.Kennwort.Length > 0;
    }

    public sealed record WerteDto(string Host, int Port, bool StartTls, string Benutzer, bool KennwortGesetzt, string Von, string VonName, int JeMinute);

    public sealed record EinstellungDto(string Quelle, WerteDto Wirksam, WerteDto Konfiguration, bool KennwortUnlesbar, string Ablage,
        string? GeaendertVon, DateTimeOffset? GeaendertAm);

    /// <summary>Kennwort leer = bisheriges bleibt; <see cref="KennwortLoeschen"/> entfernt es ausdrücklich.</summary>
    public sealed record EinstellungRequest(string? Host, int Port, bool StartTls, string? Benutzer, string? Kennwort, bool KennwortLoeschen,
        string? Von, string? VonName, int JeMinute);

    public sealed record TestErgebnis(bool Ok, string Meldung);

    /// <summary>Vorrang als reine Funktion: gespeicherte Zeile vollständig, sonst die Konfiguration. Die Ablage kommt immer aus der Konfiguration.</summary>
    public static MailOptions Zusammenfuehren(MailEinstellung? e, MailOptions konfiguration, string? kennwort)
    {
        ArgumentNullException.ThrowIfNull(konfiguration);
        if (e is null)
        {
            return konfiguration;
        }

        return new MailOptions
        {
            Host = e.Host, Port = e.Port, StartTls = e.StartTls, Benutzer = e.Benutzer, Kennwort = kennwort ?? string.Empty,
            Von = e.Von.Length > 0 ? e.Von : konfiguration.Von, VonName = e.VonName.Length > 0 ? e.VonName : konfiguration.VonName,
            JeMinute = e.JeMinute, Ablage = konfiguration.Ablage,
        };
    }

    public static async Task<Wirksam> WirksamAsync(VereinDbContext db, MailOptions konfiguration, GeheimnisSchutz schutz, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(schutz);
        var e = await db.MailEinstellungen.AsNoTracking().FirstOrDefaultAsync(x => x.Id == MailEinstellung.EinzigeId, ct);
        var kennwort = schutz.Lesen(GeheimnisSchutz.MailKennwort, e?.KennwortGeschuetzt);
        var unlesbar = e is not null && e.KennwortGeschuetzt.Length > 0 && kennwort is null;
        return new Wirksam(Zusammenfuehren(e, konfiguration, kennwort), e is not null, unlesbar);
    }

    private static WerteDto Werte(MailOptions o) => new(o.Host, o.Port, o.StartTls, o.Benutzer, o.Kennwort.Length > 0, o.Von, o.VonName, o.JeMinute);

    private static async Task<IResult> LesenAsync(VereinDbContext db, IOptions<AppOptions> options, GeheimnisSchutz schutz, CancellationToken ct)
    {
        var konfig = options.Value.Mail;
        var w = await WirksamAsync(db, konfig, schutz, ct);
        var e = await db.MailEinstellungen.AsNoTracking().FirstOrDefaultAsync(x => x.Id == MailEinstellung.EinzigeId, ct);
        var von = e?.GeaendertVon is { } k ? await db.Konten.Where(x => x.Id == k).Select(x => x.Name).FirstOrDefaultAsync(ct) : null;
        return Results.Ok(new EinstellungDto(w.AusVerwaltung ? QuelleVerwaltung : QuelleKonfiguration, Werte(w.Optionen), Werte(konfig),
            w.KennwortUnlesbar, konfig.Ablage, von, e?.GeaendertAm));
    }

    private static Dictionary<string, string[]> Pruefen(EinstellungRequest req)
    {
        var f = new Dictionary<string, string[]>();
        var host = req.Host?.Trim() ?? "";
        if (host.Length > 255 || host.Any(c => char.IsWhiteSpace(c) || c is '/' or '@'))
        {
            f["host"] = ["Nur den Servernamen angeben, z. B. smtp.example.org (ohne smtp://)."];
        }

        if (req.Port is < 1 or > 65535) f["port"] = ["Port 1 bis 65535 (meist 587)."];
        if ((req.Benutzer?.Length ?? 0) > 320) f["benutzer"] = ["Höchstens 320 Zeichen."];
        if ((req.Kennwort?.Length ?? 0) > 1000) f["kennwort"] = ["Höchstens 1.000 Zeichen."];
        if (string.IsNullOrWhiteSpace(req.Von) || req.Von.Trim().Length > 320 || !MailAddress.TryCreate(req.Von.Trim(), out _))
        {
            f["von"] = ["Bitte eine gültige Absenderadresse angeben."];
        }

        if ((req.VonName?.Length ?? 0) > 200) f["vonName"] = ["Höchstens 200 Zeichen."];
        if (req.JeMinute is < 1 or > 1000) f["jeMinute"] = ["1 bis 1.000 Mails je Minute."];
        return f;
    }

    /// <summary>Werte aus dem Formular mit dem bisher gültigen Kennwort, wenn das Feld leer bleibt.</summary>
    private static MailOptions AusFormular(EinstellungRequest req, Wirksam bisher) => new()
    {
        Host = req.Host?.Trim() ?? "", Port = req.Port, StartTls = req.StartTls, Benutzer = req.Benutzer?.Trim() ?? "",
        Kennwort = req.KennwortLoeschen ? "" : string.IsNullOrEmpty(req.Kennwort) ? bisher.Optionen.Kennwort : req.Kennwort,
        Von = req.Von?.Trim() ?? "", VonName = req.VonName?.Trim() ?? "", JeMinute = req.JeMinute, Ablage = bisher.Optionen.Ablage,
    };

    private static async Task<IResult> SpeichernAsync(EinstellungRequest req, ClaimsPrincipal user, VereinDbContext db, IOptions<AppOptions> options,
        GeheimnisSchutz schutz, TimeProvider clock, CancellationToken ct)
    {
        var fehler = Pruefen(req);
        if (fehler.Count > 0)
        {
            return Results.ValidationProblem(fehler);
        }

        var bisher = await WirksamAsync(db, options.Value.Mail, schutz, ct);
        var neu = AusFormular(req, bisher);
        var e = await db.MailEinstellungen.FirstOrDefaultAsync(x => x.Id == MailEinstellung.EinzigeId, ct);
        if (e is null)
        {
            e = new MailEinstellung();
            db.MailEinstellungen.Add(e);
        }

        e.Host = neu.Host;
        e.Port = neu.Port;
        e.StartTls = neu.StartTls;
        e.Benutzer = neu.Benutzer;
        e.Von = neu.Von;
        e.VonName = neu.VonName;
        e.JeMinute = neu.JeMinute;
        // Nur bei einer Änderung neu verschlüsseln (jedes Verschlüsseln ergibt einen anderen Text → sonst stets „geändert“ im Protokoll).
        if (req.KennwortLoeschen)
        {
            e.KennwortGeschuetzt = "";
        }
        else if (!string.IsNullOrEmpty(req.Kennwort) || (e.KennwortGeschuetzt.Length == 0 && neu.Kennwort.Length > 0))
        {
            e.KennwortGeschuetzt = schutz.Schuetzen(GeheimnisSchutz.MailKennwort, neu.Kennwort);
        }

        e.GeaendertVon = user.KontoId();
        e.GeaendertAm = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return await LesenAsync(db, options, schutz, ct);
    }

    /// <summary>Gespeicherte Einstellungen verwerfen: danach gelten wieder Umgebung bzw. appsettings.</summary>
    private static async Task<IResult> ZuruecksetzenAsync(VereinDbContext db, IOptions<AppOptions> options, GeheimnisSchutz schutz, CancellationToken ct)
    {
        var e = await db.MailEinstellungen.FirstOrDefaultAsync(x => x.Id == MailEinstellung.EinzigeId, ct);
        if (e is not null)
        {
            db.MailEinstellungen.Remove(e);
            await db.SaveChangesAsync(ct);
        }

        return await LesenAsync(db, options, schutz, ct);
    }

    private static async Task<IResult> TestenAsync(EinstellungRequest req, VereinDbContext db, IOptions<AppOptions> options, GeheimnisSchutz schutz,
        ISmtpPruefung smtp, CancellationToken ct)
    {
        var fehler = Pruefen(req);
        fehler.Remove("von");
        if (fehler.Count > 0)
        {
            return Results.ValidationProblem(fehler);
        }

        var o = AusFormular(req, await WirksamAsync(db, options.Value.Mail, schutz, ct));
        if (o.Host.Length == 0)
        {
            return Results.Ok(new TestErgebnis(false, "Kein SMTP-Server eingetragen – es wird nichts verschickt."));
        }

        try
        {
            return Results.Ok(new TestErgebnis(true, await smtp.VerbindungTestenAsync(o, ct)));
        }
        catch (Exception ex) when (SmtpPruefung.IstVerbindungsfehler(ex) && !ct.IsCancellationRequested)
        {
            return Results.Ok(new TestErgebnis(false, $"Verbindung fehlgeschlagen: {ex.Message}"));
        }
    }

    private static async Task<IResult> TestmailAsync(EinstellungRequest req, ClaimsPrincipal user, VereinDbContext db, IOptions<AppOptions> options,
        GeheimnisSchutz schutz, ISmtpPruefung smtp, CancellationToken ct)
    {
        var fehler = Pruefen(req);
        if (fehler.Count > 0)
        {
            return Results.ValidationProblem(fehler);
        }

        var o = AusFormular(req, await WirksamAsync(db, options.Value.Mail, schutz, ct));
        if (o.Host.Length == 0)
        {
            return Results.Ok(new TestErgebnis(false, "Kein SMTP-Server eingetragen – es wird nichts verschickt."));
        }

        var konto = await db.Konten.AsNoTracking().FirstAsync(k => k.Id == user.KontoId(), ct);
        if (!MailAddress.TryCreate(konto.Email, out _))
        {
            return Results.Ok(new TestErgebnis(false, "Dein Konto hat keine gültige E-Mail-Adresse."));
        }

        try
        {
            await smtp.TestmailSendenAsync(o, konto.Email, konto.Name, "Testmail der Vereinsverwaltung",
                $"Moin {konto.Name},\n\ndiese Testmail hast du unter Verwaltung → Mail-Versand angefordert. Der Versand über {o.Host}:{o.Port} funktioniert.\n\n"
                + "Diese Mail wurde direkt verschickt, nicht über den Postausgang.", ct);
        }
        catch (Exception ex) when (SmtpPruefung.IstVerbindungsfehler(ex) && !ct.IsCancellationRequested)
        {
            return Results.Ok(new TestErgebnis(false, $"Versand fehlgeschlagen: {ex.Message}"));
        }

        Protokoll.Ereignis(db, ProtokollArt.System, "MailEinstellung", null, "Mail-Versand", $"Testmail an {konto.Email} über {o.Host}:{o.Port}");
        await db.SaveChangesAsync(ct);
        return Results.Ok(new TestErgebnis(true, $"Testmail an {konto.Email} verschickt."));
    }

    public static void Map(RouteGroupBuilder g)
    {
        g.MapGet("/", LesenAsync);
        g.MapPut("/", SpeichernAsync);
        g.MapDelete("/", ZuruecksetzenAsync);
        g.MapPost("/test", TestenAsync);
        g.MapPost("/testmail", TestmailAsync);
    }
}

/// <summary>Ausdrückliche Admin-Aktionen gegen den SMTP-Server. In Tests ersetzt – nie gegen einen echten Server.</summary>
public interface ISmtpPruefung
{
    /// <summary>Nur verbinden, STARTTLS und Anmeldung (EHLO/STARTTLS/AUTH), keine Mail. Meldung bei Erfolg, Ausnahme sonst.</summary>
    Task<string> VerbindungTestenAsync(MailOptions o, CancellationToken ct);

    /// <summary>Eine Mail direkt verschicken (auf demselben Weg wie der Postausgang).</summary>
    Task TestmailSendenAsync(MailOptions o, string an, string anName, string betreff, string text, CancellationToken ct);
}

public sealed class SmtpPruefung(IHostEnvironment env) : ISmtpPruefung
{
    public static bool IstVerbindungsfehler(Exception ex) => ex is MailKit.ServiceNotConnectedException or MailKit.ServiceNotAuthenticatedException
        or MailKit.Net.Smtp.SmtpCommandException or MailKit.Net.Smtp.SmtpProtocolException or MailKit.Security.AuthenticationException
        or MailKit.Security.SslHandshakeException or System.Security.Authentication.AuthenticationException or System.Net.Sockets.SocketException
        or IOException or SmtpException or TimeoutException or OperationCanceledException or InvalidOperationException or FormatException
        or NotSupportedException;

    public async Task<string> VerbindungTestenAsync(MailOptions o, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(o);
        using var zeit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        zeit.CancelAfter(TimeSpan.FromSeconds(20));
        using var client = new MailKit.Net.Smtp.SmtpClient { Timeout = 15_000 };
        // Wie der Postausgang (System.Net.Mail): STARTTLS oder unverschlüsselt; SSL ab Verbindungsbeginn (Port 465) kann er nicht.
        await client.ConnectAsync(o.Host, o.Port, o.StartTls ? SecureSocketOptions.StartTls : SecureSocketOptions.None, zeit.Token);
        var verschluesselt = client.IsSecure ? "verschlüsselt (STARTTLS)" : "unverschlüsselt";
        var anmeldung = "ohne Anmeldung (kein Benutzer eingetragen)";
        if (!string.IsNullOrEmpty(o.Benutzer))
        {
            await client.AuthenticateAsync(o.Benutzer, o.Kennwort, zeit.Token);
            anmeldung = $"Anmeldung als {o.Benutzer} erfolgreich";
        }

        await client.DisconnectAsync(true, zeit.Token);
        return $"Verbindung zu {o.Host}:{o.Port} {verschluesselt}, {anmeldung}. Es wurde keine Mail verschickt.";
    }

    public async Task TestmailSendenAsync(MailOptions o, string an, string anName, string betreff, string text, CancellationToken ct)
    {
        using var client = SmtpVersand.Client(o, env.ContentRootPath);
        using var msg = SmtpVersand.Nachricht(o, an, anName, betreff, text);
        await client.SendMailAsync(msg, ct);
    }
}
