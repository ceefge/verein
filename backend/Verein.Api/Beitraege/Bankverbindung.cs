using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Verein.Api.Auth;
using Verein.Core.Finanzen;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Beitraege;

/// <summary>
/// Verwaltung → Bankverbindung &amp; SEPA: Kontoinhaber, IBAN, BIC und Bank des Vereins, Gläubiger-ID, Vorlauf der Lastschrift und die
/// vorgeschlagene Rücklastschriftgebühr. Rechte wie beim Mahnwesen: sehen mit <c>beitraege.lesen</c>, ändern mit <c>beitraege.bearbeiten</c>.
/// Vorrang wie beim Mail-Versand: Ist eine Zeile gespeichert, gilt sie vollständig; sonst die Werte aus Umgebung bzw. appsettings
/// (<c>App:Verein</c>). Rechnungen, Mahnungen, Mails und die SEPA-Datei lesen die Werte über <see cref="VereinsDatenAsync"/>.
/// Änderungen stehen über die Entität <see cref="BankEinstellung"/> im Protokoll.
/// </summary>
public static class Bankverbindung
{
    public const string QuelleVerwaltung = "Verwaltung";
    public const string QuelleKonfiguration = "Konfiguration";

    /// <summary>Test-Gläubiger-ID der Bundesbank: gültig geprüft, aber für echte Einzüge unbrauchbar.</summary>
    public const string TestGlaeubigerId = "DE98ZZZ09999999999";

    public sealed record WerteDto(string Kontoinhaber, string Iban, string Bic, string Bank, string GlaeubigerId, int VorlaufTage, decimal RuecklastschriftGebuehr);

    public sealed record EinstellungDto(string Quelle, WerteDto Wirksam, WerteDto Konfiguration, string Vereinsname, string? GlaeubigerIdFehler,
        bool TestGlaeubigerIdAktiv, string? IbanFehler, int MindestVorlaufTage, bool DarfBearbeiten, string? GeaendertVon, DateTimeOffset? GeaendertAm);

    public sealed record EinstellungRequest(string? Kontoinhaber, string? Iban, string? Bic, string? Bank, string? GlaeubigerId, int VorlaufTage,
        decimal RuecklastschriftGebuehr);

    public static void Map(RouteGroupBuilder group)
    {
        var g = group.MapGroup("/bankverbindung");
        g.MapGet("/", LesenAsync).RequireRecht(Rechte.BeitraegeLesen);
        g.MapPut("/", SpeichernAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
        g.MapDelete("/", ZuruecksetzenAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
    }

    /// <summary>Vorrang als reine Funktion: gespeicherte Zeile vollständig (leere Texte fallen auf die Konfiguration zurück), sonst die Konfiguration.</summary>
    public static VereinsDaten Zusammenfuehren(BankEinstellung? e, VereinsDaten konfiguration)
    {
        ArgumentNullException.ThrowIfNull(konfiguration);
        var v = konfiguration.Kopie();
        if (e is null)
        {
            return v;
        }

        v.Kontoinhaber = e.Kontoinhaber;
        v.Iban = e.Iban.Length > 0 ? Sepa.IbanFormatieren(e.Iban) : konfiguration.Iban;
        v.Bic = e.Bic;
        v.Bank = e.Bank;
        v.GlaeubigerId = e.GlaeubigerId.Length > 0 ? e.GlaeubigerId : konfiguration.GlaeubigerId;
        v.LastschriftVorlaufTage = e.VorlaufTage;
        v.RuecklastschriftGebuehr = e.RuecklastschriftGebuehr;
        return v;
    }

    /// <summary>Vereinsdaten mit der gültigen Bankverbindung (Verwaltung vor Konfiguration).</summary>
    public static async Task<VereinsDaten> VereinsDatenAsync(VereinDbContext db, AppOptions o, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(o);
        var e = await db.BankEinstellungen.AsNoTracking().FirstOrDefaultAsync(x => x.Id == BankEinstellung.EinzigeId, ct);
        return Zusammenfuehren(e, o.Verein);
    }

    /// <summary>Gültige, normalisierte Gläubiger-ID.</summary>
    public static async Task<string> GlaeubigerIdAsync(VereinDbContext db, AppOptions o, CancellationToken ct) =>
        Sepa.Normalisieren((await VereinsDatenAsync(db, o, ct)).GlaeubigerId);

    private static WerteDto Werte(VereinsDaten v) => new(v.Kontoinhaber, v.Iban, v.Bic, v.Bank, Sepa.Normalisieren(v.GlaeubigerId),
        v.LastschriftVorlaufTage, v.RuecklastschriftGebuehr);

    private static async Task<IResult> LesenAsync(ClaimsPrincipal user, VereinDbContext db, IOptions<AppOptions> options, CancellationToken ct)
    {
        var konfig = options.Value.Verein;
        var e = await db.BankEinstellungen.AsNoTracking().FirstOrDefaultAsync(x => x.Id == BankEinstellung.EinzigeId, ct);
        var w = Zusammenfuehren(e, konfig);
        var von = e?.GeaendertVon is { } k ? await db.Konten.Where(x => x.Id == k).Select(x => x.Name).FirstOrDefaultAsync(ct) : null;
        var gid = Sepa.Normalisieren(w.GlaeubigerId);
        return Results.Ok(new EinstellungDto(e is null ? QuelleKonfiguration : QuelleVerwaltung, Werte(w), Werte(konfig), konfig.Name,
            Sepa.GlaeubigerIdFehler(gid), gid == TestGlaeubigerId, Sepa.IbanFehler(w.Iban), Lastschriftmandat.MindestVorlaufTage,
            user.HatRecht(Rechte.BeitraegeBearbeiten), von, e?.GeaendertAm));
    }

    /// <summary>Prüfung der Eingaben (auch für Tests).</summary>
    public static Dictionary<string, string[]> Pruefen(EinstellungRequest req)
    {
        ArgumentNullException.ThrowIfNull(req);
        var f = new Dictionary<string, string[]>();
        if ((req.Kontoinhaber?.Trim().Length ?? 0) > 70) f["kontoinhaber"] = ["Höchstens 70 Zeichen."];
        if (Sepa.IbanFehler(req.Iban) is { } ib) f["iban"] = [ib];
        if (Sepa.BicFehler(req.Bic) is { } bic) f["bic"] = [bic];
        if ((req.Bank?.Trim().Length ?? 0) > 100) f["bank"] = ["Höchstens 100 Zeichen."];
        if (Sepa.GlaeubigerIdFehler(req.GlaeubigerId) is { } g) f["glaeubigerId"] = [g];
        if (req.VorlaufTage < Lastschriftmandat.MindestVorlaufTage || req.VorlaufTage > 60)
        {
            f["vorlaufTage"] = [$"{Lastschriftmandat.MindestVorlaufTage} bis 60 Tage (die Vorabankündigung muss mindestens {Lastschriftmandat.MindestVorlaufTage} Tage vor dem Einzug ankommen)."];
        }

        if (req.RuecklastschriftGebuehr is < 0 or > 50) f["ruecklastschriftGebuehr"] = ["0 bis 50 €."];
        return f;
    }

    private static async Task<IResult> SpeichernAsync(EinstellungRequest req, ClaimsPrincipal user, VereinDbContext db, IOptions<AppOptions> options,
        Vereinszeit zeit, CancellationToken ct)
    {
        var fehler = Pruefen(req);
        if (fehler.Count > 0)
        {
            return Results.ValidationProblem(fehler);
        }

        var e = await db.BankEinstellungen.FirstOrDefaultAsync(x => x.Id == BankEinstellung.EinzigeId, ct);
        if (e is null)
        {
            e = new BankEinstellung();
            db.BankEinstellungen.Add(e);
        }

        e.Kontoinhaber = req.Kontoinhaber?.Trim() ?? "";
        e.Iban = Sepa.Normalisieren(req.Iban);
        e.Bic = Sepa.Normalisieren(req.Bic);
        e.Bank = req.Bank?.Trim() ?? "";
        e.GlaeubigerId = Sepa.Normalisieren(req.GlaeubigerId);
        e.VorlaufTage = req.VorlaufTage;
        e.RuecklastschriftGebuehr = Math.Round(req.RuecklastschriftGebuehr, 2);
        e.GeaendertVon = user.KontoId();
        e.GeaendertAm = zeit.Jetzt;
        await db.SaveChangesAsync(ct);
        return await LesenAsync(user, db, options, ct);
    }

    /// <summary>Gespeicherte Werte verwerfen: danach gelten wieder Umgebung bzw. appsettings.</summary>
    private static async Task<IResult> ZuruecksetzenAsync(ClaimsPrincipal user, VereinDbContext db, IOptions<AppOptions> options, CancellationToken ct)
    {
        var e = await db.BankEinstellungen.FirstOrDefaultAsync(x => x.Id == BankEinstellung.EinzigeId, ct);
        if (e is not null)
        {
            db.BankEinstellungen.Remove(e);
            await db.SaveChangesAsync(ct);
        }

        return await LesenAsync(user, db, options, ct);
    }
}
