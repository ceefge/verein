using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Verein.Api.Auth;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Plattform;

/// <summary>
/// Zugriff auf eine <c>signal-cli-rest-api</c>. Die Einstellungen kommen je Aufruf mit (<see cref="SignalEinstellungen.WirksamAsync"/>),
/// damit Änderungen unter Verwaltung → Signal-Versand ohne Neustart gelten. In Tests durch einen Fake ersetzt.
/// </summary>
public interface ISignalClient
{
    /// <summary>Eine Textnachricht an eine Nummer (E.164) schicken; wirft <see cref="SignalException"/>.</summary>
    Task SendenAsync(SignalOptions o, string an, string text, CancellationToken ct);

    /// <summary>Version des Dienstes und die dort registrierten Nummern; wirft <see cref="SignalException"/>.</summary>
    Task<SignalStatus> StatusAsync(SignalOptions o, CancellationToken ct);

    /// <summary>Registrierung der Absendernummer anstoßen: Signal schickt einen Code per SMS bzw. Sprachanruf.</summary>
    Task RegistrierenAsync(SignalOptions o, string captcha, bool sprachanruf, CancellationToken ct);

    /// <summary>Registrierung mit dem Code aus SMS bzw. Anruf abschließen.</summary>
    Task VerifizierenAsync(SignalOptions o, string code, CancellationToken ct);
}

public sealed record SignalStatus(string Version, string Modus, IReadOnlyList<string> Konten);

public sealed class SignalException(string message, bool dauerhaft = false, Exception? inner = null) : Exception(message, inner)
{
    /// <summary>Wiederholen hilft nicht (z. B. Nummer nicht bei Signal registriert).</summary>
    public bool Dauerhaft { get; } = dauerhaft;
}

public sealed class SignalClient(HttpClient http) : ISignalClient
{
    public async Task SendenAsync(SignalOptions o, string an, string text, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(o);
        if (!o.Aktiv)
        {
            throw new SignalException("Signal ist nicht eingerichtet.");
        }

        using var antwort = await AufrufAsync(o, HttpMethod.Post, "v2/send", new { message = text, number = o.Absender, recipients = new[] { an } }, ct);
        await PruefenAsync(antwort, ct);
    }

    public async Task<SignalStatus> StatusAsync(SignalOptions o, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(o);
        using var about = await AufrufAsync(o, HttpMethod.Get, "v1/about", null, ct);
        await PruefenAsync(about, ct);
        var info = await about.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(ct);
        string Feld(string name) => info.ValueKind == System.Text.Json.JsonValueKind.Object && info.TryGetProperty(name, out var v) ? v.ToString() : "";
        using var konten = await AufrufAsync(o, HttpMethod.Get, "v1/accounts", null, ct);
        await PruefenAsync(konten, ct);
        var liste = await konten.Content.ReadFromJsonAsync<List<string>>(ct) ?? [];
        return new SignalStatus(Feld("version"), Feld("mode"), liste);
    }

    public async Task RegistrierenAsync(SignalOptions o, string captcha, bool sprachanruf, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(o);
        using var antwort = await AufrufAsync(o, HttpMethod.Post, $"v1/register/{Uri.EscapeDataString(o.Absender)}",
            new { captcha, use_voice = sprachanruf }, ct);
        await PruefenAsync(antwort, ct);
    }

    public async Task VerifizierenAsync(SignalOptions o, string code, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(o);
        using var antwort = await AufrufAsync(o, HttpMethod.Post,
            $"v1/register/{Uri.EscapeDataString(o.Absender)}/verify/{Uri.EscapeDataString(code)}", null, ct);
        await PruefenAsync(antwort, ct);
    }

    private async Task<HttpResponseMessage> AufrufAsync(SignalOptions o, HttpMethod methode, string pfad, object? inhalt, CancellationToken ct)
    {
        if (!Uri.TryCreate(o.Url.TrimEnd('/') + "/", UriKind.Absolute, out var basis))
        {
            throw new SignalException("Ungültige Adresse des Signal-Dienstes.");
        }

        using var anfrage = new HttpRequestMessage(methode, new Uri(basis, pfad));
        if (inhalt is not null)
        {
            anfrage.Content = JsonContent.Create(inhalt);
        }

        try
        {
            return await http.SendAsync(anfrage, ct);
        }
        catch (HttpRequestException ex)
        {
            throw new SignalException($"Signal-Dienst nicht erreichbar: {ex.Message}", inner: ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new SignalException("Signal-Dienst antwortet nicht (Zeitüberschreitung).", inner: ex);
        }
    }

    private static async Task PruefenAsync(HttpResponseMessage antwort, CancellationToken ct)
    {
        if (antwort.IsSuccessStatusCode)
        {
            return;
        }

        var inhalt = await antwort.Content.ReadAsStringAsync(ct);
        var meldung = $"Signal-Dienst: {(int)antwort.StatusCode} {(inhalt.Length > 500 ? inhalt[..500] : inhalt)}".Trim();
        // 400 mit „Unregistered user“ o. Ä.: die Nummer hat kein Signal – Wiederholen hilft nicht.
        var dauerhaft = antwort.StatusCode == System.Net.HttpStatusCode.BadRequest
            && inhalt.Contains("unregistered", StringComparison.OrdinalIgnoreCase);
        throw new SignalException(meldung, dauerhaft);
    }
}

/// <summary>Telefonnummern für Signal in E.164 bringen.</summary>
public static partial class SignalNummer
{
    /// <summary>
    /// Leerzeichen, Bindestriche, Schrägstriche und Klammern entfernen; <c>00</c> → <c>+</c>, führende <c>0</c> → <c>+49</c>.
    /// <c>null</c>, wenn danach keine gültige internationale Nummer übrig bleibt.
    /// </summary>
    public static string? Normalisieren(string? eingabe)
    {
        if (string.IsNullOrWhiteSpace(eingabe))
        {
            return null;
        }

        var n = Trenner().Replace(eingabe.Trim(), string.Empty);
        if (n.StartsWith("00", StringComparison.Ordinal))
        {
            n = "+" + n[2..];
        }
        else if (n.StartsWith('0'))
        {
            n = "+49" + n[1..];
        }

        return E164().IsMatch(n) ? n : null;
    }

    [GeneratedRegex(@"[\s\-/().]")]
    private static partial Regex Trenner();

    [GeneratedRegex(@"^\+[1-9]\d{6,14}$")]
    private static partial Regex E164();
}

/// <summary>
/// Verschickt die Signal-Einträge des Postausgangs (<see cref="AusgangKanal.Signal"/>) mit Rate-Limit
/// (<see cref="SignalOptions.JeMinute"/>) und Wiederholung mit Backoff – wie <see cref="MailVersandDienst"/> für Mails.
/// Ist Signal nicht eingerichtet, bleiben die Einträge wartend. Die Einstellungen liest er in jeder Runde neu.
/// </summary>
public sealed partial class SignalVersandDienst(IServiceScopeFactory scopes, IOptions<AppOptions> options, TimeProvider clock,
    ILogger<SignalVersandDienst> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10), clock);
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<VereinDbContext>();
                var o = (await SignalEinstellungen.WirksamAsync(db, options.Value.Signal, stoppingToken)).Optionen;
                await RundeAsync(db, scope.ServiceProvider.GetRequiredService<ISignalClient>(), o, clock, log, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFehler(log, ex);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public static async Task RundeAsync(VereinDbContext db, ISignalClient signal, SignalOptions o, TimeProvider clock, ILogger log, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(signal);
        ArgumentNullException.ThrowIfNull(o);
        ArgumentNullException.ThrowIfNull(clock);
        if (!o.Aktiv)
        {
            return;
        }

        // Je Runde (10 s) ein Sechstel des Minutenlimits.
        var anzahl = Math.Max(1, o.JeMinute / 6);
        var jetzt = clock.GetUtcNow();
        var liste = await db.MailAusgang
            .Where(m => m.Kanal == AusgangKanal.Signal && m.Status == MailStatus.Wartend && m.NaechsterVersuch <= jetzt)
            .OrderBy(m => m.NaechsterVersuch).Take(anzahl).ToListAsync(ct);
        foreach (var m in liste)
        {
            try
            {
                await signal.SendenAsync(o, m.An, m.Text, ct);
                m.Status = MailStatus.Gesendet;
                m.Gesendet = clock.GetUtcNow();
                m.Fehler = string.Empty;
            }
            catch (SignalException ex)
            {
                m.Versuche++;
                m.Fehler = ex.Message.Length > 1000 ? ex.Message[..1000] : ex.Message;
                m.Status = m.Versuche >= MailAusgang.MaxVersuche || ex.Dauerhaft ? MailStatus.Fehler : MailStatus.Wartend;
                m.NaechsterVersuch = clock.GetUtcNow().AddMinutes(Math.Pow(2, m.Versuche));
                LogVersuch(log, m.Versuche, m.Fehler);
            }
        }

        if (liste.Count > 0)
        {
            await db.SaveChangesAsync(ct);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Signal-Versand fehlgeschlagen")]
    private static partial void LogFehler(ILogger logger, Exception ex);

    // Ohne Nummer im Log (personenbezogen); sie steht im Postausgang.
    [LoggerMessage(Level = LogLevel.Warning, Message = "Signal-Nachricht fehlgeschlagen ({Versuch}): {Fehler}")]
    private static partial void LogVersuch(ILogger logger, int versuch, string fehler);
}

/// <summary>
/// Signal-Nummer im Profil hinterlegen: Code anfordern (geht sofort per Signal raus), Code bestätigen, Nummer entfernen. Erst nach
/// der Bestätigung gehen Benachrichtigungen an die Nummer – so kann niemand fremde Nummern vom Verein anschreiben lassen.
/// </summary>
public static class SignalEndpoints
{
    public const int CodeGueltigMinuten = 15;

    /// <summary>Mindestabstand zwischen zwei Code-Anforderungen.</summary>
    public const int CodeSperreSekunden = 60;

    public const int MaxVersuche = 5;

    public sealed record CodeRequest(string? Nummer);

    public sealed record BestaetigenRequest(string? Code);

    public static void Map(RouteGroupBuilder g)
    {
        ArgumentNullException.ThrowIfNull(g);
        g.MapPost("/code", async (CodeRequest req, ClaimsPrincipal user, VereinDbContext db, ISignalClient signal, IOptions<AppOptions> options,
            TimeProvider clock, CancellationToken ct) =>
        {
            var o = (await SignalEinstellungen.WirksamAsync(db, options.Value.Signal, ct)).Optionen;
            if (!o.Aktiv)
            {
                return Results.Problem("Signal ist in dieser Installation nicht eingerichtet.", statusCode: StatusCodes.Status409Conflict);
            }

            if (SignalNummer.Normalisieren(req.Nummer) is not { } nummer)
            {
                return Fehler("nummer", "Bitte eine Handynummer angeben, z. B. 0170 1234567 oder +49 170 1234567.");
            }

            var jetzt = clock.GetUtcNow();
            var k = await db.Konten.FirstAsync(x => x.Id == user.KontoId(), ct);
            if (k.SignalCodeAblauf is { } ablauf && ablauf - TimeSpan.FromMinutes(CodeGueltigMinuten) > jetzt.AddSeconds(-CodeSperreSekunden))
            {
                return Results.Problem("Bitte eine Minute warten, bevor du einen neuen Code anforderst.", statusCode: StatusCodes.Status429TooManyRequests);
            }

            var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
            try
            {
                await signal.SendenAsync(o, nummer,
                    $"{options.Value.Verein.Name}: Dein Bestätigungscode für Benachrichtigungen per Signal lautet {code}. Er gilt {CodeGueltigMinuten} Minuten.\n"
                    + "Hast du ihn nicht angefordert, kannst du diese Nachricht ignorieren.", ct);
            }
            catch (SignalException ex)
            {
                return ex.Dauerhaft
                    ? Fehler("nummer", "Diese Nummer ist nicht bei Signal registriert.")
                    : Results.Problem("Der Code konnte nicht verschickt werden. Bitte später erneut versuchen.", statusCode: StatusCodes.Status502BadGateway);
            }

            if (k.SignalNummer != nummer)
            {
                k.SignalNummer = nummer;
                k.SignalBestaetigtAm = null;
            }

            k.SignalCodeHash = Hash(k.Id, code);
            k.SignalCodeAblauf = jetzt.AddMinutes(CodeGueltigMinuten);
            k.SignalCodeVersuche = 0;
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { Nummer = nummer });
        });

        g.MapPost("/bestaetigen", async (BestaetigenRequest req, ClaimsPrincipal user, VereinDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var k = await db.Konten.FirstAsync(x => x.Id == user.KontoId(), ct);
            var jetzt = clock.GetUtcNow();
            if (k.SignalCodeHash.Length == 0 || k.SignalCodeAblauf is not { } ablauf || ablauf < jetzt || k.SignalCodeVersuche >= MaxVersuche)
            {
                return Fehler("code", "Kein gültiger Code offen. Bitte einen neuen anfordern.");
            }

            var eingabe = (req.Code ?? string.Empty).Trim().Replace(" ", string.Empty, StringComparison.Ordinal);
            if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Hash(k.Id, eingabe)), Encoding.ASCII.GetBytes(k.SignalCodeHash)))
            {
                k.SignalCodeVersuche++;
                await db.SaveChangesAsync(ct);
                return Fehler("code", k.SignalCodeVersuche >= MaxVersuche
                    ? "Zu viele Fehlversuche. Bitte einen neuen Code anfordern."
                    : "Der Code stimmt nicht.");
            }

            k.SignalBestaetigtAm = jetzt;
            k.SignalCodeHash = string.Empty;
            k.SignalCodeVersuche = 0;
            if (k.ChatWeg == Benachrichtigungsweg.Mail)
            {
                // Wer eine Nummer bestätigt, will Signal: als Vorgabe beides, im Profil änderbar.
                k.ChatWeg = Benachrichtigungsweg.Beide;
            }

            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        g.MapDelete("/", async (ClaimsPrincipal user, VereinDbContext db, CancellationToken ct) =>
        {
            var k = await db.Konten.FirstAsync(x => x.Id == user.KontoId(), ct);
            await Entfernen(db, k, ct);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }

    /// <summary>Nummer vergessen und noch wartende Signal-Nachrichten an sie verwerfen; Benachrichtigungen gehen wieder per Mail.</summary>
    public static async Task Entfernen(VereinDbContext db, Konto k, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(k);
        if (k.SignalNummer.Length > 0)
        {
            var nummer = k.SignalNummer;
            var wartend = await db.MailAusgang
                .Where(m => m.Kanal == AusgangKanal.Signal && m.An == nummer && m.Status == MailStatus.Wartend).ToListAsync(ct);
            db.MailAusgang.RemoveRange(wartend);
        }

        k.SignalNummer = string.Empty;
        k.SignalBestaetigtAm = null;
        k.SignalCodeHash = string.Empty;
        k.SignalCodeAblauf = null;
        k.SignalCodeVersuche = 0;
        k.ChatWeg = Benachrichtigungsweg.Mail;
    }

    private static string Hash(Guid kontoId, string code) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{kontoId:N}:{code}")));

    private static IResult Fehler(string feld, string text) => Results.ValidationProblem(new Dictionary<string, string[]> { [feld] = [text] });
}
