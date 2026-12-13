using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Auth;
using Verein.Api.Mitglieder;
using Verein.Api.Modulsystem;
using Verein.Core.Finanzen;
using Verein.Core.Mitglieder;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Beitraege;

/// <summary>
/// Beiträge (PoC): Forderungen (Sollbuchungen), Zahlungseingänge von Hand, Beitragslauf. Die Bank wird nur lesend
/// angebunden (Entscheidung Abschnitt 14) – der CAMT-Import folgt, bis dahin werden Zahlungen erfasst.
/// </summary>
public sealed class BeitraegeModul : IVereinModul
{
    public string Key => "beitraege";

    public string Name => "Beiträge";

    public void AddServices(IServiceCollection services) => services.AddScoped<BeitragsLauf>();

    public sealed record ListeEintrag(Guid Id, Guid MitgliedId, int Mitgliedsnummer, string Name, int Jahr, Herkunft Herkunft,
        string Zweck, decimal Betrag, decimal Bezahlt, SollStatus Status, DateOnly Faellig, Beleg? Beleg = null);

    /// <summary>Rechnung und Mahnstand einer Forderung.</summary>
    public sealed record Beleg(Guid? RechnungId, string? RechnungNummer, RechnungStatus? RechnungStatus, DateOnly? RechnungFaellig, int Mahnstufe,
        DateOnly? Mahnfrist, Guid? MahnungOffenId, MahnStatus? MahnungOffenStatus, Zahlweg? RechnungZahlweg = null);

    public sealed record Liste(IReadOnlyList<ListeEintrag> Eintraege, int Gesamt, decimal SummeSoll, decimal SummeBezahlt, int SeiteNr, int Groesse);

    public sealed record ZahlungDto(Guid Id, decimal Betrag, DateOnly Datum, Zahlungsquelle Quelle, string Bemerkung);

    public sealed record SollDto(Guid Id, int Jahr, Herkunft Herkunft, string Zweck, decimal Betrag, decimal Bezahlt, SollStatus Status,
        DateOnly Faellig, IReadOnlyList<ZahlungDto> Zahlungen, Beleg? Beleg = null);

    public sealed record LaufRequest(int Jahr, bool Speichern);

    /// <summary>Einzelabrechnung: Beitrag (und Zusatzbeträge) eines Mitglieds; mit Speichern auch gleich der Rechnungsentwurf.</summary>
    public sealed record EinzelRequest(int Jahr, Guid MitgliedId, bool Speichern);

    public sealed record EinzelErgebnis(BeitragsLauf.Ergebnis Lauf, Rechnungen.EntwurfErgebnis? Entwuerfe);

    public sealed record SollRequest(Guid MitgliedId, int Jahr, Herkunft Herkunft, string? Zweck, decimal Betrag, DateOnly? Faellig);

    public sealed record ZahlungRequest(decimal Betrag, DateOnly? Datum, Zahlungsquelle Quelle, string? Bemerkung);

    public sealed record StornoRequest(string? Grund);

    public void MapEndpoints(RouteGroupBuilder group)
    {
        ArgumentNullException.ThrowIfNull(group);
        group.MapGet("/", ListeAsync).RequireRecht(Rechte.BeitraegeLesen);
        group.MapGet("/ich", async (ClaimsPrincipal user, VereinDbContext db, CancellationToken ct) =>
        {
            var kontoId = user.KontoId();
            var id = await db.Mitglieder.Where(m => m.KontoId == kontoId).Select(m => (Guid?)m.Id).FirstOrDefaultAsync(ct);
            return id is null ? Results.NotFound() : Results.Ok(await FuerMitgliedAsync(db, id.Value, ct));
        });
        group.MapGet("/mitglied/{id:guid}", async (Guid id, ClaimsPrincipal user, VereinDbContext db, CancellationToken ct) =>
        {
            if (!user.HatRecht(Rechte.BeitraegeLesen) && !await db.Mitglieder.AnyAsync(m => m.Id == id && m.KontoId == user.KontoId(), ct))
            {
                return Results.NotFound();
            }

            return Results.Ok(await FuerMitgliedAsync(db, id, ct));
        });
        group.MapPost("/lauf", async (LaufRequest req, ClaimsPrincipal user, VereinDbContext db, BeitragsLauf lauf, Vereinszeit zeit, CancellationToken ct) =>
        {
            if (req.Jahr < zeit.Heute.Year - 5 || req.Jahr > zeit.Heute.Year + 1)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["jahr"] = ["Jahr außerhalb des zulässigen Bereichs."] });
            }

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            // Zwei gleichzeitige Läufe dürfen nicht doppelt erzeugen.
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7311)", ct);
            var ergebnis = await lauf.AusfuehrenAsync(db, req.Jahr, req.Speichern, user.KontoId(), zeit.Jetzt, zeit.Heute, ct);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(ergebnis);
        }).RequireRecht(Rechte.BeitraegeBearbeiten);
        group.MapPost("/einzel", async (EinzelRequest req, ClaimsPrincipal user, VereinDbContext db, BeitragsLauf lauf, Vereinszeit zeit, CancellationToken ct) =>
        {
            if (req.Jahr < zeit.Heute.Year - 5 || req.Jahr > zeit.Heute.Year + 1)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["jahr"] = ["Jahr außerhalb des zulässigen Bereichs."] });
            }

            if (!await db.Mitglieder.AnyAsync(m => m.Id == req.MitgliedId, ct))
            {
                return Results.NotFound();
            }

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7311)", ct);
            var ergebnis = await lauf.AusfuehrenAsync(db, req.Jahr, req.Speichern, user.KontoId(), zeit.Jetzt, zeit.Heute, ct, req.MitgliedId);
            await db.SaveChangesAsync(ct);
            Rechnungen.EntwurfErgebnis? entwuerfe = null;
            if (req.Speichern)
            {
                entwuerfe = await Rechnungen.EntwuerfeErzeugenAsync(db, req.Jahr, RechnungArt.Beitrag, user.KontoId(), zeit.Jetzt, ct, req.MitgliedId);
            }

            await tx.CommitAsync(ct);
            return Results.Ok(new EinzelErgebnis(ergebnis, entwuerfe));
        }).RequireRecht(Rechte.BeitraegeBearbeiten);
        group.MapPost("/", AnlegenAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
        group.MapPost("/{id:guid}/zahlungen", ZahlungAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
        group.MapPost("/{id:guid}/storno", StornoAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
        Rechnungen.Map(group);
        Mahnwesen.Map(group);
        Lastschriftmandate.Map(group);
        Bankverbindung.Map(group);
    }

    private static async Task<IResult> ListeAsync(VereinDbContext db, Vereinszeit zeit, int? jahr, string? status, Herkunft? herkunft, string? suche,
        int seite = 1, int groesse = 50, CancellationToken ct = default)
    {
        var heute = zeit.Heute;
        groesse = Math.Clamp(groesse, 10, 200);
        seite = Math.Max(1, seite);
        var q = from s in db.Sollbuchungen.AsNoTracking()
                join m in MitgliederModul.Suchen(db.Mitglieder, suche) on s.MitgliedId equals m.Id
                select new { s, m, Bezahlt = s.Zahlungen.Sum(z => (decimal?)z.Betrag) ?? 0 };
        if (jahr is { } j)
        {
            q = q.Where(x => x.s.Jahr == j);
        }

        if (herkunft is { } h)
        {
            q = q.Where(x => x.s.Herkunft == h);
        }

        q = status switch
        {
            "offen" => q.Where(x => !x.s.Storniert && x.Bezahlt < x.s.Betrag),
            "bezahlt" => q.Where(x => !x.s.Storniert && x.Bezahlt >= x.s.Betrag),
            "storniert" => q.Where(x => x.s.Storniert),
            "ueberfaellig" => q.Where(x => !x.s.Storniert && x.Bezahlt < x.s.Betrag
                && (db.Rechnungen.Where(r => r.Id == x.s.RechnungId && r.Status == RechnungStatus.Versendet).Select(r => r.Faellig).FirstOrDefault() ?? x.s.Faellig) < heute),
            _ => q.Where(x => !x.s.Storniert),
        };

        var gesamt = await q.CountAsync(ct);
        var summeSoll = await q.Where(x => !x.s.Storniert).SumAsync(x => (decimal?)x.s.Betrag, ct) ?? 0;
        var summeBezahlt = await q.SumAsync(x => (decimal?)x.Bezahlt, ct) ?? 0;
        var seiteRoh = await q.OrderBy(x => x.m.Nachname).ThenBy(x => x.m.Vorname).ThenBy(x => x.s.Herkunft)
            .Skip((seite - 1) * groesse).Take(groesse).ToListAsync(ct);
        var belege = await BelegeAsync(db, seiteRoh.Select(x => x.s.Id).ToList(), ct);
        var eintraege = seiteRoh
            .Select(x => new ListeEintrag(x.s.Id, x.m.Id, x.m.Mitgliedsnummer, $"{x.m.Nachname}, {x.m.Vorname}", x.s.Jahr, x.s.Herkunft,
                x.s.Zweck, x.s.Betrag, x.Bezahlt, StatusVon(x.s.Storniert, x.s.Betrag, x.Bezahlt), x.s.Faellig, belege.GetValueOrDefault(x.s.Id)))
            .ToList();
        return Results.Ok(new Liste(eintraege, gesamt, summeSoll, summeBezahlt, seite, groesse));
    }

    private static SollStatus StatusVon(bool storniert, decimal betrag, decimal bezahlt) =>
        new Sollbuchung { Zweck = "", Storniert = storniert, Betrag = betrag, Zahlungen = bezahlt > 0 ? [new Zahlung { Betrag = bezahlt }] : [] }.Status;

    public static async Task<IReadOnlyList<SollDto>> FuerMitgliedAsync(VereinDbContext db, Guid mitgliedId, CancellationToken ct)
    {
        var liste = await db.Sollbuchungen.AsNoTracking().Include(s => s.Zahlungen).Where(s => s.MitgliedId == mitgliedId)
            .OrderByDescending(s => s.Jahr).ThenBy(s => s.Herkunft).ToListAsync(ct);
        var belege = await BelegeAsync(db, liste.Select(s => s.Id).ToList(), ct);
        return liste.Select(s => new SollDto(s.Id, s.Jahr, s.Herkunft, s.Zweck, s.Betrag, s.Bezahlt, s.Status, s.Faellig,
                s.Zahlungen.OrderBy(z => z.Datum).Select(z => new ZahlungDto(z.Id, z.Betrag, z.Datum, z.Quelle, z.Bemerkung)).ToList(),
                belege.GetValueOrDefault(s.Id)))
            .ToList();
    }

    /// <summary>Rechnung (Nummer/Status) und Mahnstand je Forderung.</summary>
    private static async Task<Dictionary<Guid, Beleg>> BelegeAsync(VereinDbContext db, List<Guid> ids, CancellationToken ct)
    {
        var rechnungen = await db.Sollbuchungen.AsNoTracking().Where(s => ids.Contains(s.Id) && s.RechnungId != null)
            .Join(db.Rechnungen, s => s.RechnungId, r => r.Id, (s, r) => new { s.Id, RId = r.Id, r.Nummer, r.Status, r.Faellig, r.Zahlweg })
            .ToDictionaryAsync(x => x.Id, ct);
        var mahn = (await db.MahnPositionen.AsNoTracking().Where(p => ids.Contains(p.SollbuchungId))
                .Join(db.Mahnungen, p => p.MahnungId, m => m.Id, (p, m) => new { p.SollbuchungId, m.Id, m.Stufe, m.Status, m.Frist })
                .ToListAsync(ct))
            .ToLookup(x => x.SollbuchungId);
        var ergebnis = new Dictionary<Guid, Beleg>();
        foreach (var id in ids)
        {
            rechnungen.TryGetValue(id, out var r);
            var gesendet = mahn[id].Where(x => x.Status == MahnStatus.Versendet).OrderByDescending(x => x.Stufe).FirstOrDefault();
            var offen = mahn[id].FirstOrDefault(x => x.Status != MahnStatus.Versendet);
            if (r is null && gesendet is null && offen is null)
            {
                continue;
            }

            ergebnis[id] = new Beleg(r?.RId, r?.Nummer, r?.Status, r?.Faellig, gesendet?.Stufe ?? 0, gesendet?.Frist, offen?.Id, offen?.Status, r?.Zahlweg);
        }

        return ergebnis;
    }

    private static async Task<IResult> AnlegenAsync(SollRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var zweck = (req.Zweck ?? "").Trim();
        if (req.Betrag <= 0 || req.Betrag > 100_000 || zweck.Length is 0 or > 200)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["betrag"] = ["Bitte Zweck und einen Betrag größer 0 angeben."] });
        }

        if (!await db.Mitglieder.AnyAsync(m => m.Id == req.MitgliedId, ct))
        {
            return Results.NotFound();
        }

        var s = new Sollbuchung
        {
            MitgliedId = req.MitgliedId, Jahr = req.Jahr, Herkunft = req.Herkunft, Zweck = zweck,
            Betrag = Math.Round(req.Betrag, 2), Faellig = req.Faellig ?? zeit.Heute.AddDays(14),
        };
        db.Sollbuchungen.Add(s);
        Historie.Eintragen(db, req.MitgliedId, zeit.Heute, EreignisArt.Beitrag, $"Forderung: {zweck} – {Historie.Euro(s.Betrag)}.", user.KontoId(), zeit.Jetzt);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/beitraege/{s.Id}", new { s.Id });
    }

    private static readonly Dictionary<Zahlungsquelle, string> QuellenText = new()
    {
        [Zahlungsquelle.Ueberweisung] = "Überweisung", [Zahlungsquelle.Lastschrift] = "Lastschrift", [Zahlungsquelle.Bar] = "bar",
    };

    private static async Task<IResult> ZahlungAsync(Guid id, ZahlungRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var datum = req.Datum ?? zeit.Heute;
        if (req.Betrag <= 0 || datum > zeit.Heute)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["betrag"] = ["Betrag größer 0, Datum nicht in der Zukunft."] });
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Zeile sperren: zwei gleichzeitige Zahlungen dürfen den offenen Betrag nicht doppelt ausgleichen.
        var s = await db.Sollbuchungen.FromSql($"SELECT *, xmin FROM finanzen.sollbuchungen WHERE id = {id} FOR UPDATE")
            .Include(x => x.Zahlungen).FirstOrDefaultAsync(ct);
        if (s is null)
        {
            return Results.NotFound();
        }

        if (s.Storniert)
        {
            return Results.Problem("Die Forderung ist storniert.", statusCode: StatusCodes.Status409Conflict);
        }

        var offen = s.Betrag - s.Bezahlt;
        var betrag = Math.Round(req.Betrag, 2);
        if (betrag > offen)
        {
            return Results.Problem($"Der Betrag übersteigt den offenen Rest von {Historie.Euro(offen)}. Überzahlungen bitte gesondert klären.",
                statusCode: StatusCodes.Status409Conflict);
        }

        var bemerkung = (req.Bemerkung ?? "").Trim();
        db.Zahlungen.Add(new Zahlung
        {
            SollbuchungId = s.Id, Betrag = betrag, Datum = datum, Quelle = req.Quelle, ErfasstVon = user.KontoId(),
            Bemerkung = bemerkung.Length > 500 ? bemerkung[..500] : bemerkung,
        });
        Historie.Eintragen(db, s.MitgliedId, datum, EreignisArt.Zahlung,
            $"Zahlung {Historie.Euro(betrag)} ({QuellenText[req.Quelle]}) auf „{s.Zweck}“{(betrag < offen ? $", offen noch {Historie.Euro(offen - betrag)}" : "")}.",
            user.KontoId(), zeit.Jetzt);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> StornoAsync(Guid id, StornoRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var grund = (req.Grund ?? "").Trim();
        if (grund.Length is 0 or > 300)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["grund"] = ["Bitte einen Grund für die Stornierung angeben."] });
        }

        var s = await db.Sollbuchungen.Include(x => x.Zahlungen).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (s is null)
        {
            return Results.NotFound();
        }

        if (s.Storniert || s.Bezahlt != 0)
        {
            return Results.Problem(s.Storniert ? "Bereits storniert." : "Auf die Forderung wurde schon gezahlt – bitte zuerst die Zahlung klären.",
                statusCode: StatusCodes.Status409Conflict);
        }

        s.Storniert = true;
        Historie.Eintragen(db, s.MitgliedId, zeit.Heute, EreignisArt.Beitrag, $"Forderung storniert: {s.Zweck} – {Historie.Euro(s.Betrag)}. Grund: {grund}",
            user.KontoId(), zeit.Jetzt);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return MitgliederModul.Konflikt();
        }

        return Results.NoContent();
    }
}
