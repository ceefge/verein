using System.Globalization;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Verein.Api.Auth;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Protokollierung;

/// <summary>Protokollanzeige, Objekt-Historie, eigene Historie, Sperren und Einstellungen (docs/PROTOKOLL.md 5).</summary>
public static class ProtokollEndpunkte
{
    public const int StandardLimit = 100;
    public const int MaxLimit = 500;

    public sealed record ProtokollDto(Guid Id, DateTimeOffset Zeit, Guid? KontoId, string KontoName, ProtokollArt Art, string ObjektTyp,
        Guid? ObjektId, string ObjektName, string Text, IReadOnlyList<FeldAenderung> Aenderungen, string? Ip, Guid VorgangId,
        string? BezugTyp, Guid? BezugId);

    public sealed record SeiteDto(IReadOnlyList<ProtokollDto> Eintraege, bool Weitere, DateTimeOffset Von, DateTimeOffset Bis);

    public sealed record TypDto(string Typ, string Name);

    public sealed record KontoKurz(Guid Id, string Name);

    public sealed record SperreDto(Guid Id, SperrArt Art, string Schluessel, string Bezeichnung, DateTimeOffset Erstellt, DateTimeOffset Bis, string Grund);

    public sealed record EinstellungDto(int FristAnmeldungenTage, int FristAenderungenTage, int FristFinanzenJahre, int SchwelleKennwort,
        int SchwelleBenutzer, int FensterMinuten, int SperreKontoMinuten, int SperreIpMinuten, IReadOnlyList<string> AusnahmeIps, bool HinweisChat,
        DateTimeOffset? GeaendertAm);

    /// <summary>Anzeigenamen der Objekttypen für den Filter.</summary>
    public static readonly IReadOnlyDictionary<string, string> TypNamen = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Mitglied"] = "Mitglied", ["GruppenZugehoerigkeit"] = "Gruppenzugehörigkeit", ["Gruppe"] = "Gruppe", ["Beitragsgruppe"] = "Beitragsgruppe",
        ["Boot"] = "Boot", ["Platz"] = "Platz", ["Bereich"] = "Hafenbereich", ["Belegung"] = "Belegung", ["Bootsmann"] = "Bootsmann/Crew",
        ["Wartelisteneintrag"] = "Warteliste", ["Schaden"] = "Schaden", ["Tarifstufe"] = "Tarifstufe",
        ["Tor"] = "Tor", ["TorFreischaltung"] = "Tor-Freischaltung (alt)", ["Schliessmittel"] = "Schlüssel/Chip",
        ["SchliessmittelTor"] = "Schlüssel/Chip öffnet Tor", ["SchluesselAusgabe"] = "Schlüsselausgabe",
        ["Termin"] = "Termin", ["Anmeldung"] = "Terminanmeldung",
        ["Stundenzettel"] = "Stundenzettel", ["Arbeitseinsatz"] = "Arbeitsstunden",
        ["Rechnung"] = "Rechnung", ["Sollbuchung"] = "Sollbuchung", ["Zahlung"] = "Zahlung", ["Mahnung"] = "Mahnung",
        ["MahnPosition"] = "Mahnposition", ["MahnEinstellung"] = "Mahnwesen-Einstellungen",
        ["Konto"] = "Benutzer/Anmeldung", ["KontoRolle"] = "Benutzerrolle", ["Rolle"] = "Berechtigungsgruppe", ["IP"] = "IP-Adresse",
        ["ModulEinstellung"] = "Modul", ["Kanal"] = "Chat-Kanal", ["Kommentar"] = "Kommentar", ["Export"] = "Export",
        ["ProtokollEinstellung"] = "Protokoll-Einstellungen", ["Rechtstext"] = "Impressum/Datenschutz", ["Protokoll"] = "Protokoll",
        ["Kassenbuchung"] = "Kassenbuchung", ["Kassenzaehlung"] = "Kassenzählung", ["KassenBeleg"] = "Kassenbeleg",
        ["KassenKategorie"] = "Kassenkategorie", ["KassenFestschreibung"] = "Kassenbuch-Festschreibung",
    };

    /// <summary>Wer die Historie eines Objekttyps sehen darf (außer <c>system.protokoll</c>, das alles darf).</summary>
    private static readonly Dictionary<string, string> LeseRecht = new(StringComparer.Ordinal)
    {
        ["Mitglied"] = Rechte.MitgliederLesen, ["Gruppe"] = Rechte.MitgliederLesen, ["Beitragsgruppe"] = Rechte.MitgliederLesen,
        ["Boot"] = Rechte.BooteLesen, ["Platz"] = Rechte.HafenLesen, ["Bereich"] = Rechte.HafenLesen,
        ["Termin"] = Rechte.EventsBearbeiten, ["Tor"] = Rechte.SchluesselLesen, ["Schliessmittel"] = Rechte.SchluesselLesen,
        ["Stundenzettel"] = Rechte.ArbeitsstundenStundenzettel,
        ["Rechnung"] = Rechte.BeitraegeLesen, ["Mahnung"] = Rechte.BeitraegeLesen, ["Sollbuchung"] = Rechte.BeitraegeLesen,
        ["Konto"] = Rechte.SystemBenutzer, ["Rolle"] = Rechte.SystemBenutzer,
        ["Kassenbuchung"] = Rechte.KassenbuchLesen, ["Kassenzaehlung"] = Rechte.KassenbuchLesen, ["KassenKategorie"] = Rechte.KassenbuchLesen,
    };

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static void MapProtokoll(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/protokoll").RequireAuthorization();
        g.MapGet("", ListeAsync).RequireRecht(Rechte.SystemProtokoll);
        g.MapGet("/export.csv", CsvAsync).RequireRecht(Rechte.SystemProtokoll);
        g.MapGet("/typen", TypenAsync).RequireRecht(Rechte.SystemProtokoll);
        g.MapGet("/konten", async (VereinDbContext db, CancellationToken ct) => Results.Ok(await db.Konten.AsNoTracking()
            .Where(k => k.Email != Konto.SystemEmail).OrderBy(k => k.Name).Select(k => new KontoKurz(k.Id, k.Name)).ToListAsync(ct)))
            .RequireRecht(Rechte.SystemProtokoll);
        g.MapGet("/objekt/{typ}/{id:guid}", ObjektAsync);
        g.MapGet("/eigene", EigeneAsync);
        g.MapGet("/sperren", SperrenAsync);
        g.MapDelete("/sperren/{id:guid}", AufhebenAsync).RequireRecht(Rechte.SystemBenutzer);
        g.MapGet("/einstellungen", async (VereinDbContext db, CancellationToken ct) => Results.Ok(Dto(await Protokoll.EinstellungAsync(db, ct))))
            .RequireRecht(Rechte.SystemProtokoll);
        g.MapPut("/einstellungen", EinstellungSpeichernAsync).RequireRecht(Rechte.SystemProtokoll);
    }

    private static IQueryable<ProtokollEintrag> Filtern(VereinDbContext db, DateTimeOffset von, DateTimeOffset bis, string[]? typ, Guid? objektId,
        Guid? kontoId, bool? system, string[]? art, string? q)
    {
        var abfrage = db.Protokoll.AsNoTracking().Where(p => p.Zeit >= von && p.Zeit <= bis);
        if (typ is { Length: > 0 })
        {
            abfrage = abfrage.Where(p => typ.Contains(p.ObjektTyp));
        }

        if (objektId is { } oid)
        {
            abfrage = abfrage.Where(p => p.ObjektId == oid || p.BezugId == oid || p.Bezug2Id == oid);
        }

        if (system == true)
        {
            abfrage = abfrage.Where(p => p.KontoId == null);
        }
        else if (kontoId is { } kid)
        {
            abfrage = abfrage.Where(p => p.KontoId == kid);
        }

        var arten = (art ?? []).Select(a => Enum.TryParse<ProtokollArt>(a, true, out var x) ? (ProtokollArt?)x : null).OfType<ProtokollArt>().ToList();
        if (arten.Count > 0)
        {
            abfrage = abfrage.Where(p => arten.Contains(p.Art));
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var muster = $"%{q.Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal)}%";
            abfrage = abfrage.Where(p => EF.Functions.ILike(p.ObjektName, muster) || EF.Functions.ILike(p.Text, muster)
                || EF.Functions.ILike(p.KontoName, muster) || (p.Ip != null && EF.Functions.ILike(p.Ip, muster)));
        }

        return abfrage;
    }

    private static (DateTimeOffset Von, DateTimeOffset Bis) Zeitraum(DateTimeOffset? von, DateTimeOffset? bis, TimeProvider clock)
    {
        var jetzt = clock.GetUtcNow();
        var b = bis ?? jetzt;
        var v = von ?? (bis is null ? jetzt.AddHours(-24) : b.AddHours(-24));
        return (v, b);
    }

    private static async Task<IResult> ListeAsync(DateTimeOffset? von, DateTimeOffset? bis, string[]? typ, Guid? objektId, Guid? kontoId, bool? system,
        string[]? art, string? q, int? limit, int? ab, VereinDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var (v, b) = Zeitraum(von, bis, clock);
        var n = Math.Clamp(limit ?? StandardLimit, 1, MaxLimit);
        var abfrage = Filtern(db, v, b, typ, objektId, kontoId, system, art, q);
        var liste = await abfrage.OrderByDescending(p => p.Id).Skip(Math.Max(0, ab ?? 0)).Take(n + 1).ToListAsync(ct);
        return Results.Ok(new SeiteDto(liste.Take(n).Select(Dto).ToList(), liste.Count > n, v, b));
    }

    private static async Task<IResult> CsvAsync(DateTimeOffset? von, DateTimeOffset? bis, string[]? typ, Guid? objektId, Guid? kontoId, bool? system,
        string[]? art, string? q, VereinDbContext db, TimeProvider clock, IOptions<AppOptions> options, CancellationToken ct)
    {
        var (v, b) = Zeitraum(von, bis, clock);
        var liste = await Filtern(db, v, b, typ, objektId, kontoId, system, art, q).OrderByDescending(p => p.Id).Take(50_000).ToListAsync(ct);
        var zone = options.Value.Zone;
        var sb = new StringBuilder("Zeit;Benutzer;Aktion;Objekttyp;Objekt;Änderung;IP\r\n");
        foreach (var p in liste)
        {
            sb.AppendJoin(';', [
                TimeZoneInfo.ConvertTime(p.Zeit, zone).ToString("dd.MM.yyyy HH:mm:ss", CultureInfo.InvariantCulture),
                Csv(p.KontoName), p.Art.ToString(), Csv(TypNamen.GetValueOrDefault(p.ObjektTyp, p.ObjektTyp)), Csv(p.ObjektName), Csv(p.Text), p.Ip ?? "",
            ]).Append("\r\n");
        }

        await Protokoll.ExportAsync(db, "Protokoll (CSV)", $"{liste.Count} Einträge, Zeitraum {Tag(v, zone)} – {Tag(b, zone)}"
            + (string.IsNullOrWhiteSpace(q) ? "" : $", Suche „{q}“"), ct);
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return Results.File(bytes, "text/csv; charset=utf-8", $"Protokoll-{TimeZoneInfo.ConvertTime(b, zone):yyyy-MM-dd}.csv");
    }

    private static string Tag(DateTimeOffset z, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(z, zone).ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);

    private static string Csv(string s) =>
        s.IndexOfAny([';', '"', '\n', '\r']) >= 0 ? $"\"{s.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : s;

    private static async Task<IResult> TypenAsync(VereinDbContext db, CancellationToken ct)
    {
        var vorhanden = await db.Protokoll.AsNoTracking().Select(p => p.ObjektTyp).Distinct().ToListAsync(ct);
        return Results.Ok(vorhanden.Union(TypNamen.Keys).Distinct()
            .Select(t => new TypDto(t, TypNamen.GetValueOrDefault(t, t))).OrderBy(t => t.Name, StringComparer.CurrentCulture).ToList());
    }

    private static async Task<IResult> ObjektAsync(string typ, Guid id, ClaimsPrincipal user, VereinDbContext db, CancellationToken ct)
    {
        var darf = user.HatRecht(Rechte.SystemProtokoll) || (LeseRecht.TryGetValue(typ, out var recht) && user.HatRecht(recht));
        if (!darf)
        {
            return Results.Forbid();
        }

        var liste = await db.Protokoll.AsNoTracking()
            .Where(p => (p.ObjektTyp == typ && p.ObjektId == id) || (p.BezugTyp == typ && p.BezugId == id) || (p.Bezug2Typ == typ && p.Bezug2Id == id))
            .OrderByDescending(p => p.Id).Take(MaxLimit).ToListAsync(ct);
        return Results.Ok(liste.Select(Dto).ToList());
    }

    /// <summary>Eigene Historie: Mitgliedsdatensatz und Konto inkl. Anmeldungen, Bearbeiter ohne Namen.</summary>
    private static async Task<IResult> EigeneAsync(ClaimsPrincipal user, VereinDbContext db, CancellationToken ct)
    {
        var ich = user.KontoId();
        var mitglied = await db.Mitglieder.AsNoTracking().Where(m => m.KontoId == ich).Select(m => (Guid?)m.Id).FirstOrDefaultAsync(ct);
        var liste = await db.Protokoll.AsNoTracking()
            .Where(p => (p.ObjektTyp == "Konto" && p.ObjektId == ich) || (p.BezugTyp == "Konto" && p.BezugId == ich)
                || (p.Bezug2Typ == "Konto" && p.Bezug2Id == ich)
                || (mitglied != null && ((p.ObjektTyp == "Mitglied" && p.ObjektId == mitglied) || (p.BezugTyp == "Mitglied" && p.BezugId == mitglied)
                    || (p.Bezug2Typ == "Mitglied" && p.Bezug2Id == mitglied))))
            .OrderByDescending(p => p.Id).Take(MaxLimit).ToListAsync(ct);
        return Results.Ok(liste.Select(p => Dto(p) with
        {
            KontoId = null,
            KontoName = p.Art is ProtokollArt.AnmeldungFehlgeschlagen or ProtokollArt.AnmeldungAbgewiesen
                ? "Anmeldeversuch"
                : ProtokollRegeln.Anonymisieren(p.KontoId, p.KontoRolle, ich),
        }).ToList());
    }

    private static async Task<IResult> SperrenAsync(ClaimsPrincipal user, VereinDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (!user.HatRecht(Rechte.SystemBenutzer) && !user.HatRecht(Rechte.SystemProtokoll))
        {
            return Results.Forbid();
        }

        var jetzt = clock.GetUtcNow();
        var liste = await db.Anmeldesperren.AsNoTracking().Where(s => s.AufgehobenAm == null && s.Bis > jetzt).OrderByDescending(s => s.Erstellt)
            .Select(s => new SperreDto(s.Id, s.Art, s.Schluessel, s.Bezeichnung, s.Erstellt, s.Bis, s.Grund)).ToListAsync(ct);
        return Results.Ok(liste);
    }

    private static async Task<IResult> AufhebenAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var s = await db.Anmeldesperren.FirstOrDefaultAsync(x => x.Id == id, ct);
        var jetzt = clock.GetUtcNow();
        if (s is null || !s.Aktiv(jetzt))
        {
            return Results.NotFound();
        }

        s.AufgehobenAm = jetzt;
        s.AufgehobenVon = user.KontoId();
        var p = Protokoll.Ereignis(db, ProtokollArt.Sicherheit, s.Art == SperrArt.Konto ? "Konto" : "IP",
            s.Art == SperrArt.Konto && Guid.TryParse(s.Schluessel, out var kid) ? kid : null, s.Bezeichnung,
            s.Art == SperrArt.Konto ? "Kontosperre aufgehoben" : $"IP-Sperre für {s.Schluessel} aufgehoben");
        p.Ip = s.Art == SperrArt.Ip ? s.Schluessel : null;
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> EinstellungSpeichernAsync(EinstellungDto req, ClaimsPrincipal user, VereinDbContext db, TimeProvider clock,
        CancellationToken ct)
    {
        var fehler = new Dictionary<string, string[]>();
        void Pruefen(string feld, int wert, int min, int max, string text)
        {
            if (wert < min || wert > max)
            {
                fehler[feld] = [text];
            }
        }

        Pruefen("fristAnmeldungenTage", req.FristAnmeldungenTage, 7, 3650, "Zwischen 7 und 3650 Tagen.");
        Pruefen("fristAenderungenTage", req.FristAenderungenTage, 30, 3650 * 3, "Zwischen 30 Tagen und 30 Jahren.");
        Pruefen("fristFinanzenJahre", req.FristFinanzenJahre, ProtokollEinstellung.MinFinanzJahre, 30,
            $"Mindestens {ProtokollEinstellung.MinFinanzJahre} Jahre (steuerliche Aufbewahrung).");
        Pruefen("schwelleKennwort", req.SchwelleKennwort, 2, 50, "Zwischen 2 und 50.");
        Pruefen("schwelleBenutzer", req.SchwelleBenutzer, 2, 50, "Zwischen 2 und 50.");
        Pruefen("fensterMinuten", req.FensterMinuten, 5, 1440, "Zwischen 5 Minuten und 24 Stunden.");
        Pruefen("sperreKontoMinuten", req.SperreKontoMinuten, 1, 1440, "Zwischen 1 Minute und 24 Stunden.");
        Pruefen("sperreIpMinuten", req.SperreIpMinuten, 1, 1440, "Zwischen 1 Minute und 24 Stunden.");
        var ips = (req.AusnahmeIps ?? []).Select(i => i.Trim()).Where(i => i.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var falsch = ips.Where(i => !HttpProtokollKontext.IstGueltig(i)).ToList();
        if (falsch.Count > 0)
        {
            fehler["ausnahmeIps"] = [$"Keine gültige IP-Adresse: {string.Join(", ", falsch)}"];
        }

        if (fehler.Count > 0)
        {
            return Results.ValidationProblem(fehler);
        }

        var e = await db.ProtokollEinstellungen.FirstOrDefaultAsync(ct);
        if (e is null)
        {
            e = new ProtokollEinstellung();
            db.ProtokollEinstellungen.Add(e);
        }

        e.FristAnmeldungenTage = req.FristAnmeldungenTage;
        e.FristAenderungenTage = req.FristAenderungenTage;
        e.FristFinanzenJahre = req.FristFinanzenJahre;
        e.SchwelleKennwort = req.SchwelleKennwort;
        e.SchwelleBenutzer = req.SchwelleBenutzer;
        e.FensterMinuten = req.FensterMinuten;
        e.SperreKontoMinuten = req.SperreKontoMinuten;
        e.SperreIpMinuten = req.SperreIpMinuten;
        if (!e.AusnahmeIps.SequenceEqual(ips))
        {
            e.AusnahmeIps = ips;
        }

        e.HinweisChat = req.HinweisChat;
        e.GeaendertVon = user.KontoId();
        e.GeaendertAm = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return Results.Ok(Dto(e));
    }

    private static EinstellungDto Dto(ProtokollEinstellung e) => new(e.FristAnmeldungenTage, e.FristAenderungenTage, e.FristFinanzenJahre,
        e.SchwelleKennwort, e.SchwelleBenutzer, e.FensterMinuten, e.SperreKontoMinuten, e.SperreIpMinuten, e.AusnahmeIps, e.HinweisChat, e.GeaendertAm);

    private static ProtokollDto Dto(ProtokollEintrag p) => new(p.Id, p.Zeit, p.KontoId, p.KontoName, p.Art, p.ObjektTyp, p.ObjektId, p.ObjektName,
        p.Text, string.IsNullOrEmpty(p.Aenderungen) ? [] : JsonSerializer.Deserialize<List<FeldAenderung>>(p.Aenderungen, Json) ?? [], p.Ip,
        p.VorgangId, p.BezugTyp, p.BezugId);
}
