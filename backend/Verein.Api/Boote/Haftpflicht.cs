using System.Globalization;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Verein.Api.Auth;
using Verein.Api.Hafen;
using Verein.Api.Modulsystem;
using Verein.Api.Plattform;
using Verein.Core.Hafen;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Boote;

/// <summary>
/// Haftpflicht-Nachweise der Boote: Eigner (bzw. Bootsleute eines Vereinsbootes) laden die Police als Foto/Scan hoch,
/// <c>versicherung.pruefen</c> verifiziert sie mit Gültigkeit oder lehnt ab. Auswertung der Lieger mit/ohne gültigen Nachweis
/// und Erinnerung per Chat-Direktnachricht oder Mail.
/// </summary>
public static class Haftpflicht
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Zusammengefasster Stand eines Bootes.</summary>
    public enum Stand
    {
        Keine,
        Offen,
        Abgelehnt,
        Abgelaufen,
        Gueltig,
    }

    public sealed record NachweisDto(Guid Id, string Versicherer, string Policennummer, DateOnly? GueltigBis, string MimeTyp, string Dateiname,
        bool HatDatei, string HochgeladenVon, DateTimeOffset HochgeladenAm, VersicherungStatus Status, string? GeprueftVon,
        DateTimeOffset? GeprueftAm, string Bemerkung);

    public sealed record BootHaftpflicht(Stand Stand, NachweisDto? Aktuell, IReadOnlyList<NachweisDto> Frueher, bool DarfHochladen, bool DarfPruefen);

    public sealed record HochladenRequest(string? Versicherer, string? Policennummer, DateOnly? GueltigBis, string? Daten, string? Dateiname);

    public sealed record PruefenRequest(bool Verifiziert, DateOnly? GueltigBis, string? Bemerkung);

    public sealed record AuswertungZeile(Guid BootId, string Boot, Guid? EignerId, string Eigner, bool HatKonto, bool HatMail,
        IReadOnlyList<string> Plaetze, Stand Stand, DateOnly? GueltigBis, string Versicherer, DateTimeOffset? LetzteErinnerung);

    public sealed record ErinnernRequest(IReadOnlyList<Guid>? BootIds, string? Weg, string? Text);

    public sealed record ErinnernErgebnis(int Gesendet, IReadOnlyList<string> Uebersprungen);

    public static void Map(RouteGroupBuilder g)
    {
        g.MapGet("/haftpflicht", AuswertungAsync).RequireRecht(Rechte.VersicherungPruefen);
        g.MapPost("/haftpflicht/erinnern", ErinnernAsync).RequireRecht(Rechte.VersicherungPruefen);
        g.MapGet("/{id:guid}/haftpflicht", BootAsync);
        g.MapPost("/{id:guid}/haftpflicht", HochladenAsync);
        g.MapGet("/haftpflicht/{nid:guid}/datei", DateiAsync);
        g.MapPut("/haftpflicht/{nid:guid}/pruefung", PruefenAsync).RequireRecht(Rechte.VersicherungPruefen);
        g.MapDelete("/haftpflicht/{nid:guid}", LoeschenAsync);
    }

    internal static Stand StandVon(BootVersicherung? v, DateOnly heute) => v switch
    {
        null => Stand.Keine,
        { Status: VersicherungStatus.Offen } => Stand.Offen,
        { Status: VersicherungStatus.Abgelehnt } => Stand.Abgelehnt,
        { GueltigBis: { } bis } when bis < heute => Stand.Abgelaufen,
        _ => Stand.Gueltig,
    };

    internal sealed record Zugriff(Core.Hafen.Boot Boot, bool Hochladen, bool Pruefen);

    /// <summary>Sehen und hochladen dürfen der Eigner, Bootsverwalter bzw. Bootsleute, Boote-Bearbeiter und Prüfer.</summary>
    internal static async Task<Zugriff?> ZugriffAsync(VereinDbContext db, ClaimsPrincipal user, Guid bootId, DateOnly heute, CancellationToken ct)
    {
        var boot = await db.Boote.AsNoTracking().FirstOrDefaultAsync(b => b.Id == bootId, ct);
        if (boot is null)
        {
            return null;
        }

        var pruefen = user.HatRecht(Rechte.VersicherungPruefen);
        var kontoId = user.KontoId();
        var eigner = boot.EignerId is { } e && await db.Mitglieder.AnyAsync(m => m.Id == e && m.KontoId == kontoId, ct);
        var darf = pruefen || eigner || user.HatRecht(Rechte.BooteBearbeiten)
            || await BootAkte.IstBootsmannAsync(db, user, bootId, heute, ct);
        return darf ? new Zugriff(boot, true, pruefen) : null;
    }

    private static async Task<Dictionary<Guid, string>> NamenAsync(VereinDbContext db, IEnumerable<Guid?> konten, CancellationToken ct)
    {
        var ids = konten.OfType<Guid>().Distinct().ToList();
        return await db.Konten.AsNoTracking().Where(k => ids.Contains(k.Id)).ToDictionaryAsync(k => k.Id, k => k.Name, ct);
    }

    private static NachweisDto Dto(BootVersicherung v, Dictionary<Guid, string> namen) => new(v.Id, v.Versicherer, v.Policennummer, v.GueltigBis,
        v.MimeTyp, v.Dateiname, v.Datei is { Length: > 0 }, v.HochgeladenVon is { } h ? namen.GetValueOrDefault(h, "") : "", v.HochgeladenAm,
        v.Status, v.GeprueftVon is { } p ? namen.GetValueOrDefault(p, "?") : null, v.GeprueftAm, v.Bemerkung);

    private static async Task<IResult> BootAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        if (await ZugriffAsync(db, user, id, zeit.Heute, ct) is not { } z)
        {
            return Results.NotFound();
        }

        var liste = await db.BootVersicherungen.AsNoTracking().Where(v => v.BootId == id).OrderByDescending(v => v.HochgeladenAm)
            .Select(v => new BootVersicherung
            {
                Id = v.Id, BootId = v.BootId, Versicherer = v.Versicherer, Policennummer = v.Policennummer, GueltigBis = v.GueltigBis,
                MimeTyp = v.MimeTyp, Dateiname = v.Dateiname, HochgeladenVon = v.HochgeladenVon, HochgeladenAm = v.HochgeladenAm,
                Status = v.Status, GeprueftVon = v.GeprueftVon, GeprueftAm = v.GeprueftAm, Bemerkung = v.Bemerkung,
                Datei = v.Datei == null ? null : new byte[] { 1 },
            }).ToListAsync(ct);
        var namen = await NamenAsync(db, liste.SelectMany(v => new[] { v.HochgeladenVon, v.GeprueftVon }), ct);
        return Results.Ok(new BootHaftpflicht(StandVon(liste.FirstOrDefault(), zeit.Heute), liste.Count > 0 ? Dto(liste[0], namen) : null,
            [.. liste.Skip(1).Select(v => Dto(v, namen))], z.Hochladen, z.Pruefen));
    }

    private static async Task<IResult> HochladenAsync(Guid id, HochladenRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        CancellationToken ct)
    {
        if (await ZugriffAsync(db, user, id, zeit.Heute, ct) is not { Hochladen: true })
        {
            return Results.NotFound();
        }

        byte[]? daten = null;
        try
        {
            daten = string.IsNullOrEmpty(req.Daten) ? null : Convert.FromBase64String(req.Daten);
        }
        catch (FormatException)
        {
        }

        var mime = daten is null ? null : BootVersicherung.Format(daten);
        if (daten is null || daten.Length > BootVersicherung.MaxBytes || mime is null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["daten"] = [$"Bitte die Police als Foto (JPEG, PNG) oder PDF mit höchstens {BootVersicherung.MaxBytes / 1_000_000} MB hochladen."],
            });
        }

        var geprueft = Plattform.Upload.Pruefen(daten, mime, (req.Dateiname ?? "Nachweis").Trim());
        if (geprueft.Daten is null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["daten"] = [geprueft.Fehler!] });
        }

        daten = geprueft.Daten;
        static string Kurz(string? s, int max) => (s ?? "").Trim() is var t && t.Length > max ? t[..max] : t;
        var v = new BootVersicherung
        {
            BootId = id, Versicherer = Kurz(req.Versicherer, 100), Policennummer = Kurz(req.Policennummer, 50), GueltigBis = req.GueltigBis,
            Datei = daten, MimeTyp = mime, Dateiname = Kurz(req.Dateiname, 200), HochgeladenVon = user.KontoId(), HochgeladenAm = zeit.Jetzt,
            Status = VersicherungStatus.Offen,
        };
        db.BootVersicherungen.Add(v);
        BootAkte.Eintragen(db, id, BootEreignisArt.Versicherung,
            $"Haftpflicht-Nachweis hochgeladen{(v.Versicherer.Length > 0 ? $" ({v.Versicherer})" : "")}; wartet auf Prüfung.", user.KontoId(), zeit.Jetzt);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { v.Id });
    }

    private static async Task<IResult> DateiAsync(Guid nid, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var v = await db.BootVersicherungen.AsNoTracking().FirstOrDefaultAsync(x => x.Id == nid, ct);
        if (v?.Datei is null || await ZugriffAsync(db, user, v.BootId, zeit.Heute, ct) is null)
        {
            return Results.NotFound();
        }

        return Results.File(v.Datei, v.MimeTyp);
    }

    private static async Task<IResult> PruefenAsync(Guid nid, PruefenRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        CancellationToken ct)
    {
        var v = await db.BootVersicherungen.FirstOrDefaultAsync(x => x.Id == nid, ct);
        if (v is null)
        {
            return Results.NotFound();
        }

        var bemerkung = (req.Bemerkung ?? "").Trim();
        if (req.Verifiziert && req.GueltigBis is null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["gueltigBis"] = ["Bitte angeben, bis wann die Versicherung gilt."] });
        }

        if (!req.Verifiziert && bemerkung.Length == 0)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["bemerkung"] = ["Bitte kurz begründen, warum der Nachweis nicht reicht."] });
        }

        v.Status = req.Verifiziert ? VersicherungStatus.Verifiziert : VersicherungStatus.Abgelehnt;
        v.GueltigBis = req.Verifiziert ? req.GueltigBis : v.GueltigBis;
        v.Bemerkung = bemerkung.Length > 300 ? bemerkung[..300] : bemerkung;
        v.GeprueftVon = user.KontoId();
        v.GeprueftAm = zeit.Jetzt;
        BootAkte.Eintragen(db, v.BootId, BootEreignisArt.Versicherung, req.Verifiziert
            ? $"Haftpflicht verifiziert, gültig bis {v.GueltigBis!.Value.ToString("dd.MM.yyyy", De)}."
            : $"Haftpflicht-Nachweis abgelehnt: {v.Bemerkung}", user.KontoId(), zeit.Jetzt);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>Löschen: der Hochladende, solange ungeprüft, sonst nur Prüfer (z. B. falsche Datei).</summary>
    private static async Task<IResult> LoeschenAsync(Guid nid, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var v = await db.BootVersicherungen.FirstOrDefaultAsync(x => x.Id == nid, ct);
        if (v is null || await ZugriffAsync(db, user, v.BootId, zeit.Heute, ct) is not { } z)
        {
            return Results.NotFound();
        }

        if (!z.Pruefen && (v.HochgeladenVon != user.KontoId() || v.Status != VersicherungStatus.Offen))
        {
            return Results.Problem("Geprüfte Nachweise kann nur die Prüfung entfernen.", statusCode: StatusCodes.Status403Forbidden);
        }

        db.BootVersicherungen.Remove(v);
        BootAkte.Eintragen(db, v.BootId, BootEreignisArt.Versicherung, "Haftpflicht-Nachweis entfernt.", user.KontoId(), zeit.Jetzt);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>Boote mit aktuellem Vereinsplatz (anlage: hafen, winterlager, alle) und ihr Haftpflicht-Stand.</summary>
    internal static async Task<List<AuswertungZeile>> ZeilenAsync(VereinDbContext db, DateOnly heute, string? anlage, CancellationToken ct)
    {
        Anlage? nur = anlage switch { "winterlager" => Anlage.Winterlager, "alle" => null, _ => Anlage.Hafen };
        var belegt = await (from bl in db.Belegungen.AsNoTracking()
                            join p in db.Plaetze on bl.PlatzId equals p.Id
                            join be in db.Bereiche on p.BereichId equals be.Id
                            where bl.Von <= heute && (bl.Bis == null || bl.Bis >= heute) && (nur == null || be.Anlage == nur)
                            select new { bl.BootId, Text = be.Name + " " + p.Nummer }).ToListAsync(ct);
        var ids = belegt.Select(x => x.BootId).Distinct().ToList();
        var plaetze = belegt.ToLookup(x => x.BootId, x => x.Text);
        var boote = await (from b in db.Boote.AsNoTracking()
                           where ids.Contains(b.Id) && !b.Fremdboot
                           join m in db.Mitglieder on b.EignerId equals (Guid?)m.Id into mm
                           from m in mm.DefaultIfEmpty()
                           select new
                           {
                               b.Id, b.Name, b.EignerId, b.Vereinsboot, Eigner = m == null ? BootAkte.Verein : m.Vorname + " " + m.Nachname,
                               HatKonto = m != null && m.KontoId != null, HatMail = m != null && m.Email != "",
                           }).ToListAsync(ct);
        var nachweise = (await db.BootVersicherungen.AsNoTracking().Where(v => ids.Contains(v.BootId))
                .Select(v => new BootVersicherung
                {
                    Id = v.Id, BootId = v.BootId, Status = v.Status, GueltigBis = v.GueltigBis, Versicherer = v.Versicherer, HochgeladenAm = v.HochgeladenAm,
                }).ToListAsync(ct))
            .GroupBy(v => v.BootId).ToDictionary(g => g.Key, g => g.OrderByDescending(v => v.HochgeladenAm).First());
        var erinnert = await db.BootEreignisse.AsNoTracking()
            .Where(e => ids.Contains(e.BootId) && e.Art == BootEreignisArt.Versicherung && e.Text.StartsWith("Erinnerung"))
            .GroupBy(e => e.BootId).Select(g => new { g.Key, Zeit = g.Max(e => e.Zeit) }).ToDictionaryAsync(x => x.Key, x => x.Zeit, ct);
        return [.. boote.Select(b =>
        {
            var v = nachweise.GetValueOrDefault(b.Id);
            return new AuswertungZeile(b.Id, b.Name, b.EignerId, b.Eigner, b.HatKonto, b.HatMail, [.. plaetze[b.Id].Order()], StandVon(v, heute),
                v?.Status == VersicherungStatus.Verifiziert ? v.GueltigBis : null, v?.Versicherer ?? "",
                erinnert.TryGetValue(b.Id, out var z) ? z : null);
        }).OrderBy(z => z.Stand == Stand.Gueltig).ThenBy(z => z.Boot, StringComparer.CurrentCultureIgnoreCase)];
    }

    private static async Task<IResult> AuswertungAsync(string? anlage, VereinDbContext db, Vereinszeit zeit, CancellationToken ct) =>
        Results.Ok(await ZeilenAsync(db, zeit.Heute, anlage, ct));

    internal static string StandText(Stand s, DateOnly? bis) => s switch
    {
        Stand.Keine => "liegt uns noch kein Nachweis der Haftpflichtversicherung vor",
        Stand.Offen => "wird dein Haftpflicht-Nachweis gerade geprüft",
        Stand.Abgelehnt => "reicht der hochgeladene Haftpflicht-Nachweis leider nicht aus",
        Stand.Abgelaufen => $"ist die Haftpflichtversicherung nur bis {bis?.ToString("dd.MM.yyyy", De)} nachgewiesen",
        _ => $"läuft die nachgewiesene Haftpflichtversicherung am {bis?.ToString("dd.MM.yyyy", De)} ab",
    };

    /// <summary>Erinnerung je Boot an den Eigner: per Chat-Direktnachricht (vom Absender) oder als Mail über den Postausgang.</summary>
    private static async Task<IResult> ErinnernAsync(ErinnernRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        ModulStatus module, IServiceProvider services, IOptions<AppOptions> optionen, CancellationToken ct)
    {
        var weg = req.Weg == "mail" ? "mail" : "chat";
        if (weg == "chat" && !module.IstAktiv("chat"))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["weg"] = ["Der Chat ist nicht eingeschaltet – bitte per Mail erinnern."] });
        }

        var gewaehlt = (req.BootIds ?? []).Distinct().ToHashSet();
        var zeilen = (await ZeilenAsync(db, zeit.Heute, "alle", ct)).Where(z => gewaehlt.Contains(z.BootId)).ToList();
        var eigner = await db.Mitglieder.AsNoTracking().Where(m => zeilen.Select(z => z.EignerId).Contains(m.Id))
            .ToDictionaryAsync(m => m.Id, ct);
        var vorlage = (req.Text ?? "").Trim();
        var basis = optionen.Value.BasisUrl.TrimEnd('/');
        var chat = weg == "chat" ? services.GetRequiredService<Chat.ChatService>() : null;
        var uebersprungen = new List<string>();
        var gesendet = 0;
        foreach (var z in zeilen)
        {
            if (z.EignerId is not { } eid || !eigner.TryGetValue(eid, out var m))
            {
                uebersprungen.Add($"{z.Boot}: Vereinsboot");
                continue;
            }

            var pfad = $"/boote/{z.BootId}";
            var text = vorlage.Length > 0
                ? vorlage.Replace("{vorname}", m.Vorname, StringComparison.OrdinalIgnoreCase).Replace("{boot}", z.Boot, StringComparison.OrdinalIgnoreCase)
                : $"Hallo {m.Vorname}, für dein Boot „{z.Boot}“ {StandText(z.Stand, z.GueltigBis)}. Bitte lade ein Foto oder einen Scan "
                  + "der aktuellen Police beim Boot hoch.";
            if (chat is not null)
            {
                if (m.KontoId is not { } konto || konto == user.KontoId())
                {
                    uebersprungen.Add($"{z.Boot}: {m.Vorname} {m.Nachname} hat kein Konto");
                    continue;
                }

                var kanal = await chat.DirektKanalAsync(user.KontoId(), konto, ct);
                await chat.SendenAsync(kanal, user.KontoId(), $"{text}\n{pfad}", ct);
            }
            else
            {
                if (m.Email.Length == 0)
                {
                    uebersprungen.Add($"{z.Boot}: {m.Vorname} {m.Nachname} hat keine Mailadresse");
                    continue;
                }

                Postausgang.Einreihen(db, m.Email, $"{m.Vorname} {m.Nachname}", $"Haftpflichtversicherung für „{z.Boot}“",
                    $"{text}\n\n{basis}{pfad}\n", "Haftpflicht-Erinnerung", zeit.Jetzt, z.BootId);
            }

            BootAkte.Eintragen(db, z.BootId, BootEreignisArt.Versicherung, $"Erinnerung an die Haftpflicht per {(chat is null ? "Mail" : "Chat")} gesendet.",
                user.KontoId(), zeit.Jetzt);
            gesendet++;
        }

        await db.SaveChangesAsync(ct);
        return Results.Ok(new ErinnernErgebnis(gesendet, uebersprungen));
    }
}
