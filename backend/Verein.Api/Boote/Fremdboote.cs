using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Auth;
using Verein.Api.Hafen;
using Verein.Api.Mitglieder;
using Verein.Core.Hafen;
using Verein.Core.Mitglieder;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Boote;

/// <summary>
/// Vereinsfremde Boote (Charter, Mitfahrt): jedes Mitglied legt eines an und ist dann dessen Verwalter. Ein- und Aussteigen
/// wie bei allen Booten (<see cref="Bord"/>). Die Boote bleiben zum Wiederverwenden im Bestand (Bootsliste).
/// </summary>
public static class Fremdboote
{
    public sealed record AnlegenRequest(string? Name, string? Typ, string? FremdEigner, string? Liegeort, decimal? Laenge, bool IchSelbst = false);

    private static Dictionary<string, string[]> Fehler(string feld, string text) => new() { [feld] = [text] };

    public static void Map(RouteGroupBuilder g)
    {
        g.MapPost("/fremd", AnlegenAsync);
    }

    private static Task<Mitglied?> IchAsync(VereinDbContext db, ClaimsPrincipal user, CancellationToken ct)
    {
        var konto = user.KontoId();
        return db.Mitglieder.AsNoTracking().FirstOrDefaultAsync(m => m.KontoId == konto, ct);
    }

    private static async Task<IResult> AnlegenAsync(AnlegenRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        if (await IchAsync(db, user, ct) is not { } m)
        {
            return Results.ValidationProblem(Fehler("name", "Fremdboote können nur Mitglieder anlegen."));
        }

        static string Kurz(string? s, int max) => (s ?? "").Trim() is var t && t.Length > max ? t[..max] : (s ?? "").Trim();
        var name = Kurz(req.Name, 100);
        var eigner = req.IchSelbst ? "" : Kurz(req.FremdEigner, 100);
        if (name.Length == 0)
        {
            return Results.ValidationProblem(Fehler("name", "Bitte den Namen des Bootes angeben."));
        }

        if (req.Laenge is < 0 or > 1000)
        {
            return Results.ValidationProblem(Fehler("laenge", "Länge in Metern (0–1000)."));
        }

        // Wiederverwenden statt doppelt anlegen.
        var doppelt = await db.Boote.AsNoTracking().Where(b => req.IchSelbst
                ? !b.Fremdboot && b.EignerId == m.Id && b.Name.ToLower() == name.ToLower()
                : b.Fremdboot && b.Name.ToLower() == name.ToLower() && b.FremdEigner.ToLower() == eigner.ToLower())
            .Select(b => (Guid?)b.Id).FirstOrDefaultAsync(ct);
        if (doppelt is { } vorhanden)
        {
            return Results.Problem(req.IchSelbst ? $"Du hast schon ein Boot „{name}“." : $"„{name}“ gibt es schon – in der Bootsliste suchen und dort einsteigen.", statusCode: StatusCodes.Status409Conflict,
                extensions: new Dictionary<string, object?> { ["bootId"] = vorhanden });
        }

        var boot = new Boot
        {
            Name = name, Typ = Kurz(req.Typ, 100), Fremdboot = !req.IchSelbst, FremdEigner = eigner, EignerId = req.IchSelbst ? m.Id : null, Liegeort = Kurz(req.Liegeort, 200),
            Laenge = req.Laenge ?? 0, Art = Bootsart.SegelKiel,
        };
        db.Boote.Add(boot);
        var heute = zeit.Heute;
        var konto = user.KontoId();
        if (req.IchSelbst)
        {
            // Eigenes Boot eines Mitglieds (z. B. nie im Vereinshafen): Eigner ist, wer anlegt – kein Vereinsplatz.
            BootAkte.Eintragen(db, boot.Id, BootEreignisArt.Aenderung,
                $"Boot angelegt: „{name}“{(boot.Typ.Length > 0 ? $", {boot.Typ}" : "")}, Eigner {m.Vorname} {m.Nachname}.", konto, zeit.Jetzt);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/boote/{boot.Id}", new { boot.Id });
        }

        BootAkte.Eintragen(db, boot.Id, BootEreignisArt.Aenderung,
            $"Vereinsfremdes Boot angelegt: „{name}“{(boot.Typ.Length > 0 ? $", {boot.Typ}" : "")}{(eigner.Length > 0 ? $", Eigner/Vercharterer {eigner}" : "")}.",
            konto, zeit.Jetzt);
        // Wer anlegt, ist Verwalter des Bootes; an Bord geht es über „Einsteigen“ (mit Zeitpunkt und Position).
        db.Bootsleute.Add(new Bootsmann { BootId = boot.Id, MitgliedId = m.Id, Rolle = BootsmannRolle.Verwalter, Von = heute });
        BootAkte.Eintragen(db, boot.Id, BootEreignisArt.Bootsleute, $"Bootsverwalter: {m.Vorname} {m.Nachname} ab {Historie.Tag(heute)}.", konto, zeit.Jetzt);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/boote/{boot.Id}", new { boot.Id });
    }
}
