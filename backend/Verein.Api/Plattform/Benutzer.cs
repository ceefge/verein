using System.Net.Mail;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Verein.Api.Auth;
using Verein.Api.Protokollierung;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Plattform;

/// <summary>
/// Benutzerverwaltung: Anmeldekonten anlegen, einem Mitglied zuordnen, Berechtigungsgruppen (Rollen, optional befristet)
/// zuweisen, sperren und Kennwort neu vergeben. Das Startkennwort wird einmalig angezeigt, nie im Klartext gespeichert; es gilt
/// nur für die erste Anmeldung (<see cref="Konto.MussKennwortAendern"/>). Weitergeben per Zwischenablage (Oberfläche) oder per
/// Mail (<c>zugang-senden</c>: die Oberfläche schickt das eben erzeugte Kennwort zurück, es wird gegen den Hash geprüft).
/// </summary>
public static class Benutzer
{
    public sealed record MitgliedKurz(Guid Id, int Mitgliedsnummer, string Name);

    public sealed record RolleZuordnung(Guid RolleId, DateOnly? GueltigBis);

    public sealed record BenutzerDto(Guid Id, string Email, string Name, bool Gesperrt, DateTimeOffset ErstelltAm, DateTimeOffset? ZuletztAktiv,
        MitgliedKurz? Mitglied, IReadOnlyList<RolleZuordnung> Rollen, DateTimeOffset? GesperrtBis = null, Guid? SperreId = null);

    public sealed record BenutzerRequest(string? Email, string? Name, Guid? MitgliedId, IReadOnlyList<RolleZuordnung>? Rollen, bool Gesperrt = false);

    public sealed record KennwortDto(Guid Id, string Kennwort, string Vereinsname);

    /// <param name="Zurueckgesetzt">Kennwort vom Admin neu vergeben (statt neuem Konto) – nur für den Wortlaut der Mail.</param>
    public sealed record ZugangRequest(string? Kennwort, bool Zurueckgesetzt);

    public sealed record MailversandDto(bool Eingerichtet);

    public const string AnlassZugang = "zugangsdaten";

    public static void Map(RouteGroupBuilder g)
    {
        g.MapGet("/", ListeAsync);
        g.MapPost("/", AnlegenAsync);
        g.MapPut("/{id:guid}", AendernAsync);
        g.MapPost("/{id:guid}/kennwort", KennwortAsync);
        g.MapPost("/{id:guid}/zugang-senden", ZugangSendenAsync);
        g.MapGet("/mailversand", MailversandAsync);
    }

    private static async Task<IResult> ListeAsync(VereinDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var konten = await db.Konten.AsNoTracking().Include(k => k.Rollen).Where(k => k.Email != Konto.SystemEmail).OrderBy(k => k.Name).ToListAsync(ct);
        var jetzt = clock.GetUtcNow();
        var sperren = (await db.Anmeldesperren.AsNoTracking()
                .Where(s => s.Art == SperrArt.Konto && s.AufgehobenAm == null && s.Bis > jetzt).ToListAsync(ct))
            .GroupBy(s => s.Schluessel).ToDictionary(g => g.Key, g => g.OrderByDescending(s => s.Bis).First());
        var mitglieder = await db.Mitglieder.AsNoTracking().Where(m => m.KontoId != null)
            .Select(m => new { KontoId = m.KontoId!.Value, m.Id, m.Mitgliedsnummer, Name = m.Vorname + " " + m.Nachname })
            .ToDictionaryAsync(m => m.KontoId, ct);
        return Results.Ok(konten.Select(k => new BenutzerDto(k.Id, k.Email, k.Name, k.Gesperrt, k.ErstelltAm, k.ZuletztAktiv,
            mitglieder.TryGetValue(k.Id, out var m) ? new MitgliedKurz(m.Id, m.Mitgliedsnummer, m.Name) : null,
            k.Rollen.Select(r => new RolleZuordnung(r.RolleId, r.GueltigBis)).ToList(),
            sperren.TryGetValue(k.Id.ToString(), out var s) ? s.Bis : null, sperren.TryGetValue(k.Id.ToString(), out var s2) ? s2.Id : null)));
    }

    private sealed record Geprueft(string Email, string Name, Guid? MitgliedId, List<RolleZuordnung> Rollen);

    /// <summary>Eingaben prüfen und vervollständigen (Name/E-Mail aus dem Mitglied, wenn leer).</summary>
    private static async Task<(Geprueft? Ok, Dictionary<string, string[]>? Fehler)> PruefenAsync(BenutzerRequest req, Guid? kontoId, VereinDbContext db,
        CancellationToken ct)
    {
        var f = new Dictionary<string, string[]>();
        var mitglied = req.MitgliedId is { } mid ? await db.Mitglieder.AsNoTracking().FirstOrDefaultAsync(m => m.Id == mid, ct) : null;
        if (req.MitgliedId is not null && mitglied is null)
        {
            f["mitgliedId"] = ["Mitglied nicht gefunden."];
        }
        else if (mitglied?.KontoId is { } vorhanden && vorhanden != kontoId)
        {
            f["mitgliedId"] = ["Diesem Mitglied ist bereits ein anderer Benutzer zugeordnet."];
        }

        var email = AuthService.NormalizeEmail(string.IsNullOrWhiteSpace(req.Email) ? mitglied?.Email : req.Email);
        if (email.Length is 0 or > 320 || !MailAddress.TryCreate(email, out _))
        {
            f["email"] = ["Bitte eine gültige E-Mail-Adresse angeben."];
        }
        else if (await db.Konten.AnyAsync(k => k.Email == email && k.Id != kontoId, ct))
        {
            f["email"] = ["Diese E-Mail-Adresse wird schon von einem anderen Benutzer verwendet."];
        }

        var name = (string.IsNullOrWhiteSpace(req.Name) ? mitglied is null ? "" : $"{mitglied.Vorname} {mitglied.Nachname}" : req.Name).Trim();
        if (name.Length is 0 or > 200)
        {
            f["name"] = ["Name fehlt (oder Mitglied wählen)."];
        }

        var rollen = (req.Rollen ?? []).GroupBy(r => r.RolleId).Select(x => x.First()).ToList();
        var ids = rollen.Select(r => r.RolleId).ToList();
        if (await db.Rollen.CountAsync(r => ids.Contains(r.Id), ct) != ids.Count)
        {
            f["rollen"] = ["Unbekannte Berechtigungsgruppe."];
        }

        return f.Count > 0 ? (null, f) : (new Geprueft(email, name, req.MitgliedId, rollen), null);
    }

    private static async Task MitgliedZuordnenAsync(VereinDbContext db, Guid kontoId, Guid? mitgliedId, CancellationToken ct)
    {
        await db.Mitglieder.Where(m => m.KontoId == kontoId && m.Id != mitgliedId).ExecuteUpdateAsync(s => s.SetProperty(m => m.KontoId, (Guid?)null), ct);
        if (mitgliedId is { } id)
        {
            await db.Mitglieder.Where(m => m.Id == id).ExecuteUpdateAsync(s => s.SetProperty(m => m.KontoId, kontoId), ct);
        }
    }

    private static async Task<IResult> AnlegenAsync(BenutzerRequest req, VereinDbContext db, IOptions<AppOptions> options, CancellationToken ct)
    {
        var (ok, fehler) = await PruefenAsync(req, null, db, ct);
        if (ok is null)
        {
            return Results.ValidationProblem(fehler!);
        }

        var kennwort = NeuesKennwort();
        var k = new Konto { Email = ok.Email, Name = ok.Name, PasswordHash = AuthService.HashPassword(kennwort), MussKennwortAendern = true };
        k.Rollen.AddRange(ok.Rollen.Select(r => new KontoRolle { KontoId = k.Id, RolleId = r.RolleId, GueltigBis = r.GueltigBis }));
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        db.Konten.Add(k);
        await db.SaveChangesAsync(ct);
        await MitgliedZuordnenAsync(db, k.Id, ok.MitgliedId, ct);
        await tx.CommitAsync(ct);
        return Results.Ok(new KennwortDto(k.Id, kennwort, options.Value.Verein.Name));
    }

    private static async Task<IResult> AendernAsync(Guid id, BenutzerRequest req, ClaimsPrincipal user, VereinDbContext db, CancellationToken ct)
    {
        var k = await db.Konten.Include(x => x.Rollen).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (k is null)
        {
            return Results.NotFound();
        }

        var (ok, fehler) = await PruefenAsync(req, id, db, ct);
        if (ok is null)
        {
            return Results.ValidationProblem(fehler!);
        }

        if (id == user.KontoId())
        {
            // Sich nicht selbst aussperren.
            var ids = ok.Rollen.Select(r => r.RolleId).ToList();
            var behaeltRecht = await db.Rollen.AnyAsync(r => ids.Contains(r.Id) && (r.Name == Rechte.RolleAdmin || r.Rechte.Contains(Rechte.SystemBenutzer)), ct);
            if (req.Gesperrt || !behaeltRecht)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["rollen"] = ["Du kannst dich nicht selbst sperren oder dir die Benutzerverwaltung entziehen."],
                });
            }
        }

        k.Email = ok.Email;
        k.Name = ok.Name;
        var sperren = req.Gesperrt && !k.Gesperrt;
        k.Gesperrt = req.Gesperrt;
        k.Rollen.RemoveAll(r => ok.Rollen.All(n => n.RolleId != r.RolleId));
        foreach (var n in ok.Rollen)
        {
            if (k.Rollen.FirstOrDefault(r => r.RolleId == n.RolleId) is { } r)
            {
                r.GueltigBis = n.GueltigBis;
            }
            else
            {
                k.Rollen.Add(new KontoRolle { KontoId = k.Id, RolleId = n.RolleId, GueltigBis = n.GueltigBis });
            }
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.SaveChangesAsync(ct);
        await MitgliedZuordnenAsync(db, k.Id, ok.MitgliedId, ct);
        if (sperren)
        {
            await SitzungenBeendenAsync(db, k.Id, ct);
        }

        await tx.CommitAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> KennwortAsync(Guid id, VereinDbContext db, IOptions<AppOptions> options, CancellationToken ct)
    {
        var k = await db.Konten.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (k is null)
        {
            return Results.NotFound();
        }

        var kennwort = NeuesKennwort();
        k.PasswordHash = AuthService.HashPassword(kennwort);
        k.MussKennwortAendern = true;
        await db.SaveChangesAsync(ct);
        await SitzungenBeendenAsync(db, id, ct);
        return Results.Ok(new KennwortDto(id, kennwort, options.Value.Verein.Name));
    }

    /// <summary>
    /// Zugangsdaten per Mail (Postausgang). Nur solange das Startkennwort noch gilt (sonst 409) und nur mit genau diesem
    /// Kennwort – im Klartext liegt es nirgends, die Oberfläche hat es gerade eben bekommen.
    /// </summary>
    private static async Task<IResult> ZugangSendenAsync(Guid id, ZugangRequest req, VereinDbContext db, IOptions<AppOptions> options,
        TimeProvider clock, CancellationToken ct)
    {
        var k = await db.Konten.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.Email != Konto.SystemEmail, ct);
        if (k is null)
        {
            return Results.NotFound();
        }

        if (!k.MussKennwortAendern)
        {
            return Results.Problem("Der Benutzer hat inzwischen ein eigenes Kennwort festgelegt – die Zugangsdaten gelten nicht mehr. "
                + "Bei Bedarf „Neues Kennwort“ erzeugen.", statusCode: StatusCodes.Status409Conflict);
        }

        if (!AuthService.VerifyPassword(req.Kennwort ?? string.Empty, k.PasswordHash))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["kennwort"] = ["Das Kennwort passt nicht (mehr) zu diesem Benutzer."],
            });
        }

        var o = options.Value;
        var jetzt = clock.GetUtcNow();
        Postausgang.Einreihen(db, k.Email, k.Name, (req.Zurueckgesetzt ? "Dein Kennwort wurde zurückgesetzt – " : "Dein Zugang – ") + o.Verein.Name,
            ZugangsText(k.Name, o.Verein.Name, o.BasisUrl, k.Email, req.Kennwort!, req.Zurueckgesetzt), AnlassZugang, jetzt, k.Id);
        Protokoll.Ereignis(db, ProtokollArt.Sicherheit, "Konto", k.Id, k.Email, "Zugangsdaten per Mail verschickt");
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>Ob Mails wirklich verschickt werden (SMTP-Server eingetragen) – ohne landen sie nur in der Ablage.</summary>
    private static async Task<IResult> MailversandAsync(VereinDbContext db, IOptions<AppOptions> options, GeheimnisSchutz schutz, CancellationToken ct)
    {
        var w = await MailEinstellungen.WirksamAsync(db, options.Value.Mail, schutz, ct);
        return Results.Ok(new MailversandDto(!string.IsNullOrWhiteSpace(w.Optionen.Host)));
    }

    /// <summary>
    /// Text der Zugangsdaten für Mail und Zwischenablage (WhatsApp): schlicht, ohne Formatierung. Die Oberfläche baut für die
    /// Zwischenablage denselben Text (<c>frontend/src/zugang.ts</c>).
    /// </summary>
    public static string ZugangsText(string name, string verein, string basisUrl, string email, string kennwort, bool zurueckgesetzt)
    {
        var basis = basisUrl.TrimEnd('/');
        var einleitung = zurueckgesetzt
            ? $"dein Kennwort für die Vereinsverwaltung von {verein} wurde zurückgesetzt."
            : $"für dich wurde ein Zugang zur Vereinsverwaltung von {verein} eingerichtet.";
        var anmeldung = zurueckgesetzt ? "Anmelden" : "Erste Anmeldung";
        return $"""
            Hallo {name},

            {einleitung}

            Zum Merken als Favorit/Lesezeichen:
            {basis}/

            {anmeldung}:
            {basis}/anmelden?email={Uri.EscapeDataString(email)}

            Benutzer: {email}
            {KennwortZeile}{kennwort}

            Bei der Anmeldung legst du gleich ein eigenes, neues Kennwort fest.

            Viele Grüße
            {verein}
            """;
    }

    /// <summary>Beginn der Kennwortzeile – daran erkennt <see cref="Postausgang.Maskieren"/> das Kennwort.</summary>
    public const string KennwortZeile = "Kennwort (nur für die nächste Anmeldung): ";

    /// <summary>Alle Sitzungen des Kontos widerrufen (Sperren, neues Kennwort, Kennwort vergessen).</summary>
    public static async Task SitzungenBeendenAsync(VereinDbContext db, Guid kontoId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        var jetzt = DateTimeOffset.UtcNow;
        foreach (var t in await db.AuthTokens.Where(t => t.KontoId == kontoId && t.RevokedAt == null).ToListAsync(ct))
        {
            t.RevokedAt = jetzt;
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>Gut lesbares Startkennwort (ohne verwechselbare Zeichen), 14 Zeichen in Gruppen.</summary>
    private static string NeuesKennwort()
    {
        const string zeichen = "abcdefghjkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        var teile = Enumerable.Range(0, 3).Select(_ => new string(Enumerable.Range(0, 4).Select(_ => zeichen[RandomNumberGenerator.GetInt32(zeichen.Length)]).ToArray()));
        return string.Join('-', teile);
    }
}
