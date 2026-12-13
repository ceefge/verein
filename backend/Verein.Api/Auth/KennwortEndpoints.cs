using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Verein.Api.Plattform;
using Verein.Api.Protokollierung;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Auth;

/// <summary>
/// Eigenes Kennwort ändern (auch das Pflicht-Ändern nach Startkennwort bzw. Admin-Reset) und „Kennwort vergessen“ mit
/// einmal verwendbarem Link per Mail. Die Antwort auf „vergessen“ ist immer gleich – sie verrät nicht, ob es die Adresse gibt.
/// </summary>
public static class KennwortEndpoints
{
    public const int MinLaenge = 10;
    public const int MaxLaenge = 200;

    /// <summary>Höchstens so viele Reset-Mails je Konto und Stunde (zusätzlich zum IP-Limit der Anmeldung).</summary>
    public const int MaxMailsJeStunde = 3;

    public const string AnlassReset = "kennwort-reset";

    public const string VergessenMeldung =
        "Falls die Adresse bei uns registriert ist, bekommst du gleich eine Mail mit einem Link zum Festlegen eines neuen Kennworts. Der Link gilt 60 Minuten.";

    public sealed record AendernRequest(string? AltesKennwort, string? NeuesKennwort);

    public sealed record VergessenRequest(string? Email);

    public sealed record NeuRequest(string? Token, string? Kennwort);

    /// <summary>Kennwortregeln (eigene Kennwörter): Länge, nicht die E-Mail-Adresse, nicht das bisherige. <c>null</c> = in Ordnung.</summary>
    public static string? Pruefen(string? kennwort, string email, string? bisherigerHash)
    {
        if (string.IsNullOrEmpty(kennwort) || kennwort.Length < MinLaenge)
        {
            return $"Das Kennwort muss mindestens {MinLaenge} Zeichen lang sein.";
        }

        if (kennwort.Length > MaxLaenge)
        {
            return $"Das Kennwort darf höchstens {MaxLaenge} Zeichen lang sein.";
        }

        if (string.Equals(kennwort.Trim(), email, StringComparison.OrdinalIgnoreCase))
        {
            return "Das Kennwort darf nicht die E-Mail-Adresse sein.";
        }

        return bisherigerHash is not null && AuthService.VerifyPassword(kennwort, bisherigerHash)
            ? "Bitte ein neues Kennwort wählen, nicht das bisherige."
            : null;
    }

    public static void MapKennwort(this RouteGroupBuilder auth)
    {
        auth.MapPost("/kennwort", AendernAsync).RequireAuthorization();
        auth.MapPost("/kennwort-vergessen", VergessenAsync).RequireRateLimiting(AuthEndpoints.RateLimitPolicy);
        auth.MapPost("/kennwort-neu", NeuAsync).RequireRateLimiting(AuthEndpoints.RateLimitPolicy);
    }

    private static IResult Fehler(string feld, string text) => Results.ValidationProblem(new Dictionary<string, string[]> { [feld] = [text] });

    /// <summary>
    /// Eigenes Kennwort ändern. Das bisherige ist nötig – außer bei Pflicht-Änderung, da hat sich der Benutzer gerade eben
    /// mit dem Startkennwort angemeldet. Hebt die Pflicht auf.
    /// </summary>
    private static async Task<IResult> AendernAsync(AendernRequest req, ClaimsPrincipal user, VereinDbContext db, CancellationToken ct)
    {
        var k = await db.Konten.FirstAsync(x => x.Id == user.KontoId(), ct);
        if (!k.MussKennwortAendern && !AuthService.VerifyPassword(req.AltesKennwort ?? string.Empty, k.PasswordHash))
        {
            return Fehler("altesKennwort", "Das bisherige Kennwort stimmt nicht.");
        }

        if (Pruefen(req.NeuesKennwort, k.Email, k.PasswordHash) is { } fehler)
        {
            return Fehler("neuesKennwort", fehler);
        }

        k.PasswordHash = AuthService.HashPassword(req.NeuesKennwort!);
        k.MussKennwortAendern = false;
        var p = Protokoll.Ereignis(db, ProtokollArt.Sicherheit, "Konto", k.Id, k.Email, "Eigenes Kennwort geändert");
        p.KontoId = k.Id;
        p.KontoName = k.Name;
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> VergessenAsync(VergessenRequest req, HttpContext http, VereinDbContext db, IOptions<AppOptions> options,
        TimeProvider clock, CancellationToken ct)
    {
        var email = AuthService.NormalizeEmail(req.Email);
        var jetzt = clock.GetUtcNow();
        var ip = HttpProtokollKontext.IpVon(http);
        var konto = email.Length is > 0 and <= 320 ? await db.Konten.FirstOrDefaultAsync(k => k.Email == email, ct) : null;
        string ergebnis;
        if (konto is null || konto.Email == Konto.SystemEmail)
        {
            ergebnis = "Kennwort vergessen: unbekannte Adresse, keine Mail";
            konto = null;
        }
        else if (konto.Gesperrt)
        {
            ergebnis = "Kennwort vergessen: Konto gesperrt, keine Mail";
        }
        else if (await db.KennwortResets.CountAsync(r => r.KontoId == konto.Id && r.ErstelltAm > jetzt.AddHours(-1), ct) >= MaxMailsJeStunde)
        {
            ergebnis = "Kennwort vergessen: zu viele Anfragen, keine Mail";
        }
        else
        {
            foreach (var alt in await db.KennwortResets.Where(r => r.KontoId == konto.Id && r.VerbrauchtAm == null).ToListAsync(ct))
            {
                alt.VerbrauchtAm = jetzt;
            }

            var token = AuthService.RandomToken();
            db.KennwortResets.Add(new KennwortReset
            {
                KontoId = konto.Id, TokenHash = AuthService.Hash(token), ErstelltAm = jetzt, ExpiresAt = jetzt + KennwortReset.Gueltigkeit,
            });
            var o = options.Value;
            Postausgang.Einreihen(db, konto.Email, konto.Name, $"Neues Kennwort festlegen – {o.Verein.Name}",
                ResetText(konto.Name, o.Verein.Name, o.BasisUrl, token), AnlassReset, jetzt, konto.Id);
            ergebnis = "Kennwort vergessen: Link per Mail angefordert";
        }

        var p = Protokoll.Ereignis(db, ProtokollArt.Sicherheit, "Konto", konto?.Id, konto?.Email ?? Kurz(email), ergebnis);
        p.KontoName = Kurz(email);
        p.Ip = ip;
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { Meldung = VergessenMeldung });
    }

    private static async Task<IResult> NeuAsync(NeuRequest req, HttpContext http, VereinDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var jetzt = clock.GetUtcNow();
        var hash = AuthService.Hash(req.Token ?? string.Empty);
        var reset = string.IsNullOrWhiteSpace(req.Token) ? null : await db.KennwortResets.FirstOrDefaultAsync(r => r.TokenHash == hash, ct);
        var konto = reset is null ? null : await db.Konten.FirstOrDefaultAsync(k => k.Id == reset.KontoId, ct);
        if (reset is null || konto is null || reset.VerbrauchtAm is not null || reset.ExpiresAt <= jetzt || konto.Gesperrt)
        {
            return Results.Problem("Der Link ist abgelaufen oder wurde schon benutzt. Bitte fordere einen neuen an.",
                statusCode: StatusCodes.Status400BadRequest, extensions: new Dictionary<string, object?> { ["code"] = "token-ungueltig" });
        }

        if (Pruefen(req.Kennwort, konto.Email, null) is { } fehler)
        {
            return Fehler("kennwort", fehler);
        }

        konto.PasswordHash = AuthService.HashPassword(req.Kennwort!);
        konto.MussKennwortAendern = false;
        reset.VerbrauchtAm = jetzt;
        var p = Protokoll.Ereignis(db, ProtokollArt.Sicherheit, "Konto", konto.Id, konto.Email, "Kennwort über „Kennwort vergessen“ neu festgelegt; alle Sitzungen beendet");
        p.KontoId = konto.Id;
        p.KontoName = konto.Name;
        p.Ip = HttpProtokollKontext.IpVon(http);
        await db.SaveChangesAsync(ct);
        await Benutzer.SitzungenBeendenAsync(db, konto.Id, ct);
        return Results.Ok(new { konto.Email });
    }

    private static string Kurz(string email) => email.Length > 200 ? email[..200] : email;

    public static string ResetText(string name, string verein, string basisUrl, string token) => $"""
        Hallo {name},

        für deinen Zugang zur Vereinsverwaltung von {verein} wurde ein neues Kennwort angefordert.

        Neues Kennwort festlegen (der Link gilt 60 Minuten und nur einmal):
        {basisUrl.TrimEnd('/')}/kennwort-neu?token={token}

        Wenn du das nicht warst, kannst du diese Mail ignorieren – dein bisheriges Kennwort bleibt gültig.

        Viele Grüße
        {verein}
        """;
}
