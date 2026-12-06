using Microsoft.EntityFrameworkCore;
using Verein.Api.Auth;
using Verein.Api.Mitglieder;
using Verein.Core.Arbeitsdienst;
using Verein.Core.Mitglieder;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Seed;

/// <summary>
/// Demo: Konto <c>geschaeftsstelle@verein.local</c> mit der Berechtigungsgruppe „Geschäftsstelle“ und ein zentral
/// eingegebener Stundenzettel (einmal, solange es das Konto nicht gibt).
/// </summary>
public static partial class DemoDaten
{
    private static readonly decimal[] ZettelStunden = [3m, 3m, 2.5m, 3m, 2m, 3m];

    public static async Task SeedStundenzettelAsync(IServiceProvider services, TimeZoneInfo zone, ILogger logger, CancellationToken ct)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VereinDbContext>();
        const string email = "geschaeftsstelle@verein.local";
        var rolle = await db.Rollen.FirstOrDefaultAsync(r => r.Name == Rechte.RolleGeschaeftsstelle, ct);
        if (rolle is null || !await db.Mitglieder.AnyAsync(ct) || await db.Konten.AnyAsync(k => k.Email == email, ct))
        {
            return;
        }

        LogStundenzettel(logger);
        var jetzt = DateTimeOffset.UtcNow;
        var heute = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(jetzt, zone).DateTime);

        // Die Geschäftsstelle ist eine Angestellte ohne Mitgliedschaft: Konto ohne Mitglied.
        var konto = new Konto { Email = email, Name = "Geschäftsstelle", PasswordHash = AuthService.HashPassword(Kennwort) };
        konto.Rollen.Add(new KontoRolle { KontoId = konto.Id, RolleId = rolle.Id });
        db.Konten.Add(konto);

        var helfer = await db.Mitglieder.Where(m => m.Austritt == null && m.BeitragsgruppeId != null)
            .Join(db.Beitragsgruppen.Where(g => g.Sollstunden > 0), m => m.BeitragsgruppeId, g => g.Id, (m, g) => m)
            .OrderBy(m => m.Mitgliedsnummer).Skip(60).Take(ZettelStunden.Length).ToListAsync(ct);
        if (helfer.Count == ZettelStunden.Length)
        {
            var datum = heute.AddDays(-12);
            var zettel = new Stundenzettel
            {
                Datum = datum, Bezeichnung = "Vereinsheim: Herbstputz", Bemerkung = "Liste vom Aushang im Vereinsheim, unterschrieben vom Hauswart.",
                ErfasstVon = konto.Id, ErfasstAm = jetzt.AddDays(-10),
            };
            db.Stundenzettel.Add(zettel);
            for (var i = 0; i < helfer.Count; i++)
            {
                var m = helfer[i];
                var e = new Arbeitseinsatz
                {
                    MitgliedId = m.Id, Datum = datum, Stunden = ZettelStunden[i], Taetigkeit = i == 4 ? "Küche gereinigt" : zettel.Bezeichnung,
                    StundenzettelId = zettel.Id, ZettelZeile = i + 1, Status = EinsatzStatus.Bestaetigt, ErfasstVon = konto.Id, GeprueftVon = konto.Id, GeprueftAm = zettel.ErfasstAm,
                };
                db.Arbeitseinsaetze.Add(e);
                Historie.Eintragen(db, m.Id, datum, EreignisArt.Arbeitsstunden,
                    $"{Arbeitsstunden.ArbeitsstundenModul.Std(e.Stunden)} Arbeitsstunden bestätigt (Stundenzettel „{zettel.Bezeichnung}“): {e.Taetigkeit}.",
                    konto.Id, zettel.ErfasstAm);
            }
        }

        await db.SaveChangesAsync(ct);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Demodaten: Konto Geschäftsstelle und ein Stundenzettel.")]
    private static partial void LogStundenzettel(ILogger logger);
}
