using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Auth;
using Verein.Api.Hafen;
using Verein.Core.Hafen;
using Verein.Data;

namespace Verein.Api.Boote;

/// <summary>
/// Polardiagramm eines Bootes: sehen kann es jedes Mitglied, das das Boot sieht; pflegen, wer die Bootsdaten bearbeiten darf.
/// Eingabe als Tabelle (eingefügt oder aus einer Datei der Navigationsprogramme); gespeichert wird eine einheitliche Textform.
/// </summary>
public static class Polare
{
    /// <summary><c>Diagramm</c> ist <c>null</c>, wenn das Boot keins hat.</summary>
    public sealed record PolareDto(Polardiagramm? Diagramm, string Text, bool DarfAendern);

    public sealed record PolareRequest(string? Text);

    public static void Map(RouteGroupBuilder g)
    {
        g.MapGet("/{id:guid}/polare", LesenAsync);
        g.MapPut("/{id:guid}/polare", SpeichernAsync);
    }

    private static PolareDto Dto(Boot b, bool darf)
    {
        Polardiagramm? d = null;
        if (b.Polare.Length > 0)
        {
            try
            {
                d = Polardiagramm.Lesen(b.Polare);
            }
            catch (FormatException)
            {
                // Gespeichert wird nur Gelesenes; sollte es dennoch nicht passen, bleibt der Text zum Korrigieren.
            }
        }

        return new PolareDto(d, b.Polare, darf);
    }

    private static async Task<IResult> LesenAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var z = await BootAkte.ZugriffAsync(db, user, id, zeit.Heute, ct);
        var boot = z?.Boot ?? await db.Boote.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, ct);
        return boot is null ? Results.NotFound() : Results.Ok(Dto(boot, z?.Bearbeiten == true));
    }

    private static async Task<IResult> SpeichernAsync(Guid id, PolareRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        CancellationToken ct)
    {
        if (await BootAkte.ZugriffAsync(db, user, id, zeit.Heute, ct) is not { } z)
        {
            return Results.NotFound();
        }

        if (!z.Bearbeiten)
        {
            return Results.Forbid();
        }

        var text = (req.Text ?? "").Trim();
        var neu = "";
        if (text.Length > 0)
        {
            try
            {
                neu = Polardiagramm.Lesen(text).Text();
            }
            catch (FormatException ex)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["text"] = [ex.Message] });
            }
        }

        var boot = await db.Boote.FirstAsync(b => b.Id == id, ct);
        if (boot.Polare != neu)
        {
            boot.Polare = neu;
            BootAkte.Eintragen(db, id, BootEreignisArt.Aenderung, neu.Length == 0 ? "Polardiagramm entfernt." : "Polardiagramm gespeichert.",
                user.KontoId(), zeit.Jetzt);
            await db.SaveChangesAsync(ct);
        }

        return Results.Ok(Dto(boot, true));
    }
}
