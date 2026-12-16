using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Verein.Api.Auth;
using Verein.Api.Protokollierung;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Plattform;

/// <summary>
/// Signal-Anbindung unter Verwaltung → Signal-Versand (Recht <c>system.mail</c>), wie <see cref="MailEinstellungen"/>: Hat ein
/// Admin gespeichert, gelten die gespeicherten Werte vollständig; sonst die Konfiguration (<c>App:Signal</c>). Leere Adresse oder
/// Absendernummer = Signal aus. Dazu die ausdrücklichen Admin-Aktionen „Verbindung prüfen“, Absendernummer registrieren und
/// bestätigen sowie „Testnachricht an mich“ – alle mit den Werten im Formular, auch ungespeicherten.
/// </summary>
public static class SignalEinstellungen
{
    public sealed record Wirksam(SignalOptions Optionen, bool AusVerwaltung);

    public sealed record WerteDto(string Url, string Absender, int JeMinute, bool Aktiv);

    public sealed record EinstellungDto(string Quelle, WerteDto Wirksam, WerteDto Konfiguration, string? GeaendertVon, DateTimeOffset? GeaendertAm);

    public sealed record EinstellungRequest(string? Url, string? Absender, int JeMinute);

    public sealed record RegistrierenRequest(string? Url, string? Absender, int JeMinute, string? Captcha, bool Sprachanruf);

    public sealed record BestaetigenRequest(string? Url, string? Absender, int JeMinute, string? Code);

    /// <summary>Ergebnis einer Admin-Aktion; <see cref="Registriert"/> nur bei „Verbindung prüfen“.</summary>
    public sealed record TestErgebnis(bool Ok, string Meldung, bool? Registriert = null);

    /// <summary>Vorrang als reine Funktion: gespeicherte Zeile vollständig, sonst die Konfiguration.</summary>
    public static SignalOptions Zusammenfuehren(SignalEinstellung? e, SignalOptions konfiguration)
    {
        ArgumentNullException.ThrowIfNull(konfiguration);
        return e is null ? konfiguration : new SignalOptions { Url = e.Url, Absender = e.Absender, JeMinute = e.JeMinute };
    }

    public static async Task<Wirksam> WirksamAsync(VereinDbContext db, SignalOptions konfiguration, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        var e = await db.SignalEinstellungen.AsNoTracking().FirstOrDefaultAsync(x => x.Id == SignalEinstellung.EinzigeId, ct);
        return new Wirksam(Zusammenfuehren(e, konfiguration), e is not null);
    }

    private static WerteDto Werte(SignalOptions o) => new(o.Url, o.Absender, o.JeMinute, o.Aktiv);

    private static async Task<IResult> LesenAsync(VereinDbContext db, IOptions<AppOptions> options, CancellationToken ct)
    {
        var konfig = options.Value.Signal;
        var e = await db.SignalEinstellungen.AsNoTracking().FirstOrDefaultAsync(x => x.Id == SignalEinstellung.EinzigeId, ct);
        var von = e?.GeaendertVon is { } k ? await db.Konten.Where(x => x.Id == k).Select(x => x.Name).FirstOrDefaultAsync(ct) : null;
        return Results.Ok(new EinstellungDto(e is null ? MailEinstellungen.QuelleKonfiguration : MailEinstellungen.QuelleVerwaltung,
            Werte(Zusammenfuehren(e, konfig)), Werte(konfig), von, e?.GeaendertAm));
    }

    /// <summary>Formular prüfen und in Optionen bringen (Nummer in E.164); <c>null</c> mit Fehlern, wenn etwas nicht stimmt.</summary>
    private static (SignalOptions? Optionen, Dictionary<string, string[]> Fehler) AusFormular(string? url, string? absender, int jeMinute)
    {
        var f = new Dictionary<string, string[]>();
        var u = url?.Trim() ?? "";
        if (u.Length > 500 || (u.Length > 0 && !(Uri.TryCreate(u, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")))
        {
            f["url"] = ["Bitte die Adresse des Signal-Dienstes angeben, z. B. http://signal:8080."];
        }

        var a = absender?.Trim() ?? "";
        string? nummer = "";
        if (a.Length > 0 && (nummer = SignalNummer.Normalisieren(a)) is null)
        {
            f["absender"] = ["Bitte die Nummer des Vereins angeben, z. B. +49 421 123456."];
        }

        if (jeMinute is < 1 or > 300)
        {
            f["jeMinute"] = ["1 bis 300 Nachrichten je Minute."];
        }

        return f.Count > 0 ? (null, f) : (new SignalOptions { Url = u.TrimEnd('/'), Absender = nummer ?? "", JeMinute = jeMinute }, f);
    }

    private static async Task<IResult> SpeichernAsync(EinstellungRequest req, ClaimsPrincipal user, VereinDbContext db, IOptions<AppOptions> options,
        TimeProvider clock, CancellationToken ct)
    {
        var (neu, fehler) = AusFormular(req.Url, req.Absender, req.JeMinute);
        if (neu is null)
        {
            return Results.ValidationProblem(fehler);
        }

        var e = await db.SignalEinstellungen.FirstOrDefaultAsync(x => x.Id == SignalEinstellung.EinzigeId, ct);
        if (e is null)
        {
            e = new SignalEinstellung();
            db.SignalEinstellungen.Add(e);
        }

        e.Url = neu.Url;
        e.Absender = neu.Absender;
        e.JeMinute = neu.JeMinute;
        e.GeaendertVon = user.KontoId();
        e.GeaendertAm = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return await LesenAsync(db, options, ct);
    }

    /// <summary>Gespeicherte Einstellungen verwerfen: danach gilt wieder die Konfiguration.</summary>
    private static async Task<IResult> ZuruecksetzenAsync(VereinDbContext db, IOptions<AppOptions> options, CancellationToken ct)
    {
        var e = await db.SignalEinstellungen.FirstOrDefaultAsync(x => x.Id == SignalEinstellung.EinzigeId, ct);
        if (e is not null)
        {
            db.SignalEinstellungen.Remove(e);
            await db.SaveChangesAsync(ct);
        }

        return await LesenAsync(db, options, ct);
    }

    private static async Task<IResult> PruefenAsync(EinstellungRequest req, ISignalClient signal, CancellationToken ct)
    {
        var (o, fehler) = AusFormular(req.Url, req.Absender, req.JeMinute);
        if (o is null)
        {
            return Results.ValidationProblem(fehler);
        }

        if (o.Url.Length == 0)
        {
            return Results.Ok(new TestErgebnis(false, "Keine Adresse des Signal-Dienstes eingetragen – Signal ist aus."));
        }

        try
        {
            var s = await signal.StatusAsync(o, ct);
            var dienst = $"Signal-Dienst erreichbar{(s.Version.Length > 0 ? $" (Version {s.Version}{(s.Modus.Length > 0 ? $", Modus {s.Modus}" : "")})" : "")}.";
            if (o.Absender.Length == 0)
            {
                return Results.Ok(new TestErgebnis(true, $"{dienst} Noch keine Absendernummer eingetragen."));
            }

            var registriert = s.Konten.Contains(o.Absender, StringComparer.Ordinal);
            return Results.Ok(new TestErgebnis(true, registriert
                ? $"{dienst} Die Nummer {o.Absender} ist dort registriert – Signal kann verschicken."
                : $"{dienst} Die Nummer {o.Absender} ist dort noch nicht registriert. Bitte unten registrieren.", registriert));
        }
        catch (SignalException ex)
        {
            return Results.Ok(new TestErgebnis(false, ex.Message));
        }
    }

    private static async Task<IResult> RegistrierenAsync(RegistrierenRequest req, VereinDbContext db, ISignalClient signal, CancellationToken ct)
    {
        var (o, fehler) = AusFormular(req.Url, req.Absender, req.JeMinute);
        if (o is null)
        {
            return Results.ValidationProblem(fehler);
        }

        if (!o.Aktiv)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["absender"] = ["Bitte Adresse und Absendernummer eintragen."] });
        }

        var captcha = req.Captcha?.Trim() ?? "";
        if (captcha.Length > 4000)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["captcha"] = ["Das Captcha ist zu lang."] });
        }

        if (captcha.Length > 0 && !captcha.StartsWith("signalcaptcha://", StringComparison.Ordinal))
        {
            captcha = "signalcaptcha://" + captcha;
        }

        try
        {
            await signal.RegistrierenAsync(o, captcha, req.Sprachanruf, ct);
        }
        catch (SignalException ex)
        {
            var hinweis = ex.Message.Contains("captcha", StringComparison.OrdinalIgnoreCase) ? " Signal verlangt ein (neues) Captcha." : "";
            return Results.Ok(new TestErgebnis(false, $"Registrierung fehlgeschlagen: {ex.Message}{hinweis}"));
        }

        Protokoll.Ereignis(db, ProtokollArt.System, nameof(SignalEinstellung), null, "Signal-Versand",
            $"Registrierung von {o.Absender} angestoßen ({(req.Sprachanruf ? "Anruf" : "SMS")})");
        await db.SaveChangesAsync(ct);
        return Results.Ok(new TestErgebnis(true,
            $"Signal schickt jetzt einen Code {(req.Sprachanruf ? "per Anruf" : "per SMS")} an {o.Absender}. Bitte unten eingeben."));
    }

    private static async Task<IResult> BestaetigenAsync(BestaetigenRequest req, VereinDbContext db, ISignalClient signal, CancellationToken ct)
    {
        var (o, fehler) = AusFormular(req.Url, req.Absender, req.JeMinute);
        if (o is null)
        {
            return Results.ValidationProblem(fehler);
        }

        var code = new string((req.Code ?? "").Where(char.IsDigit).ToArray());
        if (!o.Aktiv || code.Length != 6)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["code"] = ["Bitte den 6-stelligen Code aus SMS bzw. Anruf eingeben."] });
        }

        try
        {
            await signal.VerifizierenAsync(o, code, ct);
        }
        catch (SignalException ex)
        {
            return Results.Ok(new TestErgebnis(false, $"Bestätigung fehlgeschlagen: {ex.Message}"));
        }

        Protokoll.Ereignis(db, ProtokollArt.System, nameof(SignalEinstellung), null, "Signal-Versand", $"{o.Absender} bei Signal registriert");
        await db.SaveChangesAsync(ct);
        return Results.Ok(new TestErgebnis(true, $"{o.Absender} ist bei Signal registriert. Speichern nicht vergessen, falls noch nicht geschehen."));
    }

    private static async Task<IResult> TestnachrichtAsync(EinstellungRequest req, ClaimsPrincipal user, VereinDbContext db, ISignalClient signal,
        IOptions<AppOptions> options, CancellationToken ct)
    {
        var (o, fehler) = AusFormular(req.Url, req.Absender, req.JeMinute);
        if (o is null)
        {
            return Results.ValidationProblem(fehler);
        }

        if (!o.Aktiv)
        {
            return Results.Ok(new TestErgebnis(false, "Bitte Adresse und Absendernummer eintragen."));
        }

        var konto = await db.Konten.AsNoTracking().FirstAsync(k => k.Id == user.KontoId(), ct);
        if (konto.SignalBestaetigtAm is null || konto.SignalNummer.Length == 0)
        {
            return Results.Ok(new TestErgebnis(false,
                "Du hast noch keine bestätigte Signal-Nummer. Speichere die Einstellungen und bestätige deine Nummer im Profil unter „Einstellungen“ – das ist zugleich der Test."));
        }

        try
        {
            await signal.SendenAsync(o, konto.SignalNummer,
                $"{options.Value.Verein.Name}: Testnachricht – diese Nachricht hast du unter Verwaltung → Signal-Versand angefordert. Der Versand funktioniert.", ct);
        }
        catch (SignalException ex)
        {
            return Results.Ok(new TestErgebnis(false, $"Versand fehlgeschlagen: {ex.Message}"));
        }

        Protokoll.Ereignis(db, ProtokollArt.System, nameof(SignalEinstellung), null, "Signal-Versand", $"Testnachricht an {konto.SignalNummer}");
        await db.SaveChangesAsync(ct);
        return Results.Ok(new TestErgebnis(true, $"Testnachricht an {konto.SignalNummer} verschickt."));
    }

    public static void Map(RouteGroupBuilder g)
    {
        ArgumentNullException.ThrowIfNull(g);
        g.MapGet("/", LesenAsync);
        g.MapPut("/", SpeichernAsync);
        g.MapDelete("/", ZuruecksetzenAsync);
        g.MapPost("/test", PruefenAsync);
        g.MapPost("/registrieren", RegistrierenAsync);
        g.MapPost("/bestaetigen", BestaetigenAsync);
        g.MapPost("/testnachricht", TestnachrichtAsync);
    }
}
