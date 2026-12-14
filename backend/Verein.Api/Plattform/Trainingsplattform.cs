using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Auth;
using Verein.Api.Protokollierung;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Plattform;

/// <summary>
/// Absprung zur Trainingsplattform (OnlineTraining) ohne zweite Anmeldung. Verwaltung → Trainingsplattform (Recht
/// <c>system.module</c>) pflegt Adresse und gemeinsames Geheimnis (wird auf der Trainingsplattform erzeugt, hier eingetragen,
/// verschlüsselt gespeichert und nie angezeigt). Der Menüpunkt holt ein Anmelde-Token und öffnet
/// <c>{Url}/sso#token=…</c> (im Fragment, damit es in keinem Server-Log landet).
/// <para>
/// Token: <c>base64url(JSON) + "." + base64url(HMAC-SHA256(Geheimnis, base64url(JSON)))</c>, JSON
/// <c>{"v":1,"iss":"verein","sub":Konto-Id,"email","name","iat","exp","jti"}</c> (Unix-Sekunden, zwei Minuten gültig, einmalig
/// über <c>jti</c>). Die Plattform meldet den Benutzer mit dieser E-Mail an und legt ihn an, wenn es ihn noch nicht gibt.
/// </para>
/// </summary>
public static class Trainingsplattform
{
    public const string Aussteller = "verein";

    public static readonly TimeSpan Gueltig = TimeSpan.FromMinutes(2);

    public sealed record EinstellungDto(bool Aktiv, string Url, bool GeheimnisGesetzt, bool GeheimnisUnlesbar, string? GeaendertVon, DateTimeOffset? GeaendertAm);

    public sealed record EinstellungRequest(bool Aktiv, string? Url, string? Geheimnis, bool GeheimnisLoeschen);

    public sealed record StatusDto(bool Aktiv);

    public sealed record AbsprungDto(string Url);

    /// <summary>Inhalt des Tokens.</summary>
    public sealed record Nutzlast(int V, string Iss, string Sub, string Email, string Name, long Iat, long Exp, string Jti);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Signiertes Anmelde-Token für ein Konto.</summary>
    public static string Token(string geheimnis, Guid kontoId, string email, string name, DateTimeOffset jetzt)
    {
        var n = new Nutzlast(1, Aussteller, kontoId.ToString(), email, name, jetzt.ToUnixTimeSeconds(), jetzt.Add(Gueltig).ToUnixTimeSeconds(),
            Guid.NewGuid().ToString("N"));
        var teil = WebEncoders.Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(n, Json));
        return teil + "." + Signatur(geheimnis, teil);
    }

    /// <summary>Token prüfen (Signatur, Aussteller, Zeit); <c>null</c>, wenn ungültig. Gegenstück der Trainingsplattform, hier für Tests.</summary>
    public static Nutzlast? Pruefen(string geheimnis, string token, DateTimeOffset jetzt)
    {
        var teile = token.Split('.');
        if (teile.Length != 2 || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Signatur(geheimnis, teile[0])),
                Encoding.ASCII.GetBytes(teile[1])))
        {
            return null;
        }

        var n = JsonSerializer.Deserialize<Nutzlast>(WebEncoders.Base64UrlDecode(teile[0]), Json);
        var t = jetzt.ToUnixTimeSeconds();
        return n is { V: 1, Iss: Aussteller } && n.Exp >= t && n.Iat <= t + 60 ? n : null;
    }

    private static string Signatur(string geheimnis, string teil) =>
        WebEncoders.Base64UrlEncode(HMACSHA256.HashData(Encoding.UTF8.GetBytes(geheimnis), Encoding.ASCII.GetBytes(teil)));

    /// <summary>Adresse prüfen und vereinheitlichen (http/https, ohne Abfrage, ohne abschließenden Schrägstrich); <c>null</c>, wenn ungültig.</summary>
    public static string? Adresse(string? url)
    {
        if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var u) || (u.Scheme != Uri.UriSchemeHttps && u.Scheme != Uri.UriSchemeHttp)
            || !string.IsNullOrEmpty(u.Query) || !string.IsNullOrEmpty(u.Fragment))
        {
            return null;
        }

        return u.GetLeftPart(UriPartial.Path).TrimEnd('/');
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var verwaltung = app.MapGroup("/api/verwaltung/training").RequireRecht(Rechte.SystemModule);
        verwaltung.MapGet("/", LesenAsync);
        verwaltung.MapPut("/", SpeichernAsync);

        var training = app.MapGroup("/api/training").RequireAuthorization();
        training.MapGet("/status", async (VereinDbContext db, CancellationToken ct) =>
            Results.Ok(new StatusDto(await db.TrainingEinstellungen.AsNoTracking()
                .AnyAsync(x => x.Id == TrainingEinstellung.EinzigeId && x.Aktiv && x.Url != "" && x.GeheimnisGeschuetzt != "", ct))));
        training.MapPost("/absprung", AbsprungAsync);
    }

    private static async Task<IResult> LesenAsync(VereinDbContext db, GeheimnisSchutz schutz, CancellationToken ct)
    {
        var e = await db.TrainingEinstellungen.AsNoTracking().FirstOrDefaultAsync(x => x.Id == TrainingEinstellung.EinzigeId, ct)
                ?? new TrainingEinstellung();
        var von = e.GeaendertVon is { } k ? await db.Konten.Where(x => x.Id == k).Select(x => x.Name).FirstOrDefaultAsync(ct) : null;
        var gesetzt = e.GeheimnisGeschuetzt.Length > 0;
        return Results.Ok(new EinstellungDto(e.Aktiv, e.Url, gesetzt, gesetzt && schutz.Lesen(GeheimnisSchutz.TrainingGeheimnis, e.GeheimnisGeschuetzt) is null,
            von, e.GeaendertAm));
    }

    private static async Task<IResult> SpeichernAsync(EinstellungRequest req, ClaimsPrincipal user, VereinDbContext db, GeheimnisSchutz schutz,
        Vereinszeit zeit, CancellationToken ct)
    {
        var f = new Dictionary<string, string[]>();
        var url = string.IsNullOrWhiteSpace(req.Url) ? "" : Adresse(req.Url);
        if (url is null || url.Length > 500)
        {
            f["url"] = ["Bitte die vollständige Adresse der Trainingsplattform angeben, z. B. https://training.example.org."];
        }

        if (!string.IsNullOrEmpty(req.Geheimnis) && (req.Geheimnis.Trim().Length is < 32 or > 500 || req.Geheimnis.Trim().Any(char.IsWhiteSpace)))
        {
            f["geheimnis"] = ["Das Geheimnis von der Trainingsplattform vollständig einfügen (mindestens 32 Zeichen, ohne Leerzeichen)."];
        }

        if (req.Aktiv && string.IsNullOrEmpty(url))
        {
            f["url"] = ["Zum Einschalten wird die Adresse gebraucht."];
        }

        if (f.Count > 0)
        {
            return Results.ValidationProblem(f);
        }

        var e = await db.TrainingEinstellungen.FirstOrDefaultAsync(x => x.Id == TrainingEinstellung.EinzigeId, ct);
        if (e is null)
        {
            e = new TrainingEinstellung();
            db.TrainingEinstellungen.Add(e);
        }

        e.Aktiv = req.Aktiv;
        e.Url = url!;
        if (req.GeheimnisLoeschen)
        {
            e.GeheimnisGeschuetzt = "";
        }
        else if (!string.IsNullOrEmpty(req.Geheimnis))
        {
            e.GeheimnisGeschuetzt = schutz.Schuetzen(GeheimnisSchutz.TrainingGeheimnis, req.Geheimnis.Trim());
        }

        if (e.Aktiv && e.GeheimnisGeschuetzt.Length == 0)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["geheimnis"] = ["Zum Einschalten wird das Geheimnis gebraucht."] });
        }

        e.GeaendertVon = user.KontoId();
        e.GeaendertAm = zeit.Jetzt;
        await db.SaveChangesAsync(ct);
        return await LesenAsync(db, schutz, ct);
    }

    private static async Task<IResult> AbsprungAsync(ClaimsPrincipal user, VereinDbContext db, GeheimnisSchutz schutz, Vereinszeit zeit, CancellationToken ct)
    {
        var e = await db.TrainingEinstellungen.AsNoTracking().FirstOrDefaultAsync(x => x.Id == TrainingEinstellung.EinzigeId, ct);
        var geheimnis = e is { Aktiv: true } && e.Url.Length > 0 ? schutz.Lesen(GeheimnisSchutz.TrainingGeheimnis, e.GeheimnisGeschuetzt) : null;
        if (e is null || geheimnis is null)
        {
            return Results.Problem("Der Absprung zur Trainingsplattform ist nicht eingerichtet.", statusCode: StatusCodes.Status409Conflict);
        }

        var id = user.KontoId();
        var konto = await db.Konten.AsNoTracking().FirstOrDefaultAsync(k => k.Id == id, ct);
        if (konto is null || string.IsNullOrWhiteSpace(konto.Email) || konto.Email == Konto.SystemEmail)
        {
            return Results.Problem("Für dieses Konto ist keine E-Mail-Adresse hinterlegt.", statusCode: StatusCodes.Status409Conflict);
        }

        var token = Token(geheimnis, konto.Id, konto.Email.Trim().ToLowerInvariant(), konto.Name, zeit.Jetzt);
        Protokoll.Ereignis(db, ProtokollArt.System, "Trainingsplattform", konto.Id, konto.Name, $"Absprung zur Trainingsplattform ({e.Url})");
        await db.SaveChangesAsync(ct);
        return Results.Ok(new AbsprungDto($"{e.Url}/sso#token={token}"));
    }
}
