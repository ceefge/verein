using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Protokollierung;

/// <summary>
/// Konto- und IP-Sperre nach Fehlversuchen bei der Anmeldung (docs/PROTOKOLL.md 2.3). Die Zähler kommen aus dem
/// Protokoll: falsche Kennwörter je Konto, unbekannte Benutzer je IP – jeweils seit Fensteranfang, letzter erfolgreicher
/// Anmeldung bzw. letzter Sperre.
/// </summary>
public sealed partial class Anmeldeschutz(VereinDbContext db, TimeProvider clock, SicherheitsHinweis hinweis, IOptions<AppOptions> options,
    ILogger<Anmeldeschutz> logger)
{
    private ProtokollEinstellung? einstellung;

    private async Task<ProtokollEinstellung> EinstellungAsync(CancellationToken ct) =>
        einstellung ??= await Protokoll.EinstellungAsync(db, ct);

    private async Task<bool> AusnahmeAsync(string? ip, CancellationToken ct) =>
        ip is null || (await EinstellungAsync(ct)).AusnahmeIps.Contains(ip, StringComparer.OrdinalIgnoreCase);

    public async Task<bool> IpGesperrtAsync(string? ip, CancellationToken ct)
    {
        if (await AusnahmeAsync(ip, ct))
        {
            return false;
        }

        var jetzt = clock.GetUtcNow();
        return await db.Anmeldesperren.AnyAsync(s => s.Art == SperrArt.Ip && s.Schluessel == ip && s.AufgehobenAm == null && s.Bis > jetzt, ct);
    }

    public async Task<DateTimeOffset?> KontoGesperrtBisAsync(Guid kontoId, CancellationToken ct)
    {
        var jetzt = clock.GetUtcNow();
        var schluessel = kontoId.ToString();
        return await db.Anmeldesperren
            .Where(s => s.Art == SperrArt.Konto && s.Schluessel == schluessel && s.AufgehobenAm == null && s.Bis > jetzt)
            .OrderByDescending(s => s.Bis).Select(s => (DateTimeOffset?)s.Bis).FirstOrDefaultAsync(ct);
    }

    public void Erfolg(Konto konto, string? ip)
    {
        ArgumentNullException.ThrowIfNull(konto);
        var p = Protokoll.Ereignis(db, ProtokollArt.Anmeldung, "Konto", konto.Id, konto.Email, "Anmeldung");
        p.KontoId = konto.Id;
        p.KontoName = konto.Name;
        p.Ip = ip;
    }

    public async Task AbgewiesenAsync(Konto? konto, string email, string? ip, string grund, CancellationToken ct)
    {
        var p = Protokoll.Ereignis(db, ProtokollArt.AnmeldungAbgewiesen, "Konto", konto?.Id, konto?.Email ?? email, $"Anmeldung abgewiesen: {grund}");
        p.KontoName = Name(email);
        p.Ip = ip;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Falsches Kennwort (<paramref name="konto"/> gesetzt) oder unbekannter Benutzer; sperrt bei Erreichen der Schwelle.</summary>
    public async Task FehlversuchAsync(Konto? konto, string email, string? ip, CancellationToken ct)
    {
        var p = Protokoll.Ereignis(db, ProtokollArt.AnmeldungFehlgeschlagen, "Konto", konto?.Id, konto?.Email ?? Name(email),
            konto is null ? "Anmeldung fehlgeschlagen: unbekannter Benutzer" : "Anmeldung fehlgeschlagen: falsches Kennwort");
        p.KontoName = Name(email);
        p.Ip = ip;
        await db.SaveChangesAsync(ct);

        var e = await EinstellungAsync(ct);
        var jetzt = clock.GetUtcNow();
        if (konto is not null)
        {
            var schluessel = konto.Id.ToString();
            var letzteAnmeldung = await db.Protokoll.Where(x => x.Art == ProtokollArt.Anmeldung && x.ObjektId == konto.Id)
                .MaxAsync(x => (DateTimeOffset?)x.Zeit, ct);
            var letzteSperre = await db.Anmeldesperren.Where(s => s.Art == SperrArt.Konto && s.Schluessel == schluessel)
                .MaxAsync(s => (DateTimeOffset?)s.Erstellt, ct);
            var ab = ProtokollRegeln.ZaehlenAb(jetzt, e.FensterMinuten, letzteAnmeldung, letzteSperre);
            var anzahl = await db.Protokoll.CountAsync(x => x.Art == ProtokollArt.AnmeldungFehlgeschlagen && x.ObjektTyp == "Konto"
                && x.ObjektId == konto.Id && x.Zeit > ab, ct);
            if (anzahl < e.SchwelleKennwort)
            {
                return;
            }

            var bis = jetzt.AddMinutes(e.SperreKontoMinuten);
            var grund = $"{anzahl} falsche Kennwörter";
            Sperren(SperrArt.Konto, schluessel, konto.Email, bis, grund);
            var ipGesperrt = ip is not null && !await AusnahmeAsync(ip, ct) && !await IpGesperrtAsync(ip, ct);
            if (ipGesperrt)
            {
                Sperren(SperrArt.Ip, ip!, ip!, jetzt.AddMinutes(e.SperreIpMinuten), $"{anzahl} falsche Kennwörter für {konto.Email}");
            }

            await db.SaveChangesAsync(ct);
            await HinweisAsync(
                $"🔒 Konto {konto.Email} nach {anzahl} falschen Kennwörtern bis {Uhrzeit(bis)} gesperrt"
                + (ipGesperrt ? $", IP {ip} ebenfalls bis {Uhrzeit(jetzt.AddMinutes(e.SperreIpMinuten))}." : ".")
                + " Aufheben: Verwaltung → Protokoll → Sperren.", ct);
        }
        else if (ip is not null && !await AusnahmeAsync(ip, ct))
        {
            var letzteSperre = await db.Anmeldesperren.Where(s => s.Art == SperrArt.Ip && s.Schluessel == ip)
                .MaxAsync(s => (DateTimeOffset?)s.Erstellt, ct);
            var ab = ProtokollRegeln.ZaehlenAb(jetzt, e.FensterMinuten, letzteSperre);
            var anzahl = await db.Protokoll.CountAsync(x => x.Art == ProtokollArt.AnmeldungFehlgeschlagen && x.ObjektId == null
                && x.Ip == ip && x.Zeit > ab, ct);
            if (anzahl < e.SchwelleBenutzer)
            {
                return;
            }

            var bis = jetzt.AddMinutes(e.SperreIpMinuten);
            Sperren(SperrArt.Ip, ip, ip, bis, $"{anzahl} unbekannte Benutzernamen");
            await db.SaveChangesAsync(ct);
            await HinweisAsync($"🔒 IP {ip} nach {anzahl} Anmeldeversuchen mit unbekannten Benutzernamen bis {Uhrzeit(bis)} gesperrt. "
                + "Aufheben: Verwaltung → Protokoll → Sperren.", ct);
        }
    }

    private void Sperren(SperrArt art, string schluessel, string bezeichnung, DateTimeOffset bis, string grund)
    {
        var jetzt = clock.GetUtcNow();
        var sperre = new Anmeldesperre { Art = art, Schluessel = schluessel, Bezeichnung = bezeichnung, Erstellt = jetzt, Bis = bis, Grund = grund };
        db.Anmeldesperren.Add(sperre);
        var text = art == SperrArt.Konto
            ? $"Konto vorübergehend gesperrt bis {Uhrzeit(bis)}: {grund}"
            : $"IP {schluessel} gesperrt bis {Uhrzeit(bis)}: {grund}";
        var p = Protokoll.Ereignis(db, ProtokollArt.Sicherheit, art == SperrArt.Konto ? "Konto" : "IP",
            art == SperrArt.Konto ? Guid.Parse(schluessel) : null, bezeichnung, text);
        p.KontoName = "System";
        p.Ip = art == SperrArt.Ip ? schluessel : null;
    }

    private async Task HinweisAsync(string text, CancellationToken ct)
    {
        try
        {
            await hinweis.SendenAsync(text, ct);
        }
        catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException)
        {
            // Die Sperre selbst ist gespeichert; ein fehlender Chat-Hinweis darf die Anmeldung nicht scheitern lassen.
            LogHinweisFehler(logger, ex);
        }
    }

    private string Uhrzeit(DateTimeOffset z) =>
        TimeZoneInfo.ConvertTime(z, options.Value.Zone).ToString("dd.MM. HH:mm", CultureInfo.InvariantCulture);

    private static string Name(string email) => email.Length > 200 ? email[..200] : email;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Sicherheitshinweis im Chat konnte nicht gesendet werden.")]
    private static partial void LogHinweisFehler(ILogger logger, Exception ex);
}
