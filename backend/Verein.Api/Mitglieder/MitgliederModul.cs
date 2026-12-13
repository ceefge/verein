using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Auth;
using Verein.Api.Modulsystem;
using Verein.Core.Chat;
using Verein.Core.Finanzen;
using Verein.Core.Mitglieder;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Mitglieder;

/// <summary>Mitglieder, Gruppen und Historie. Immer aktiv – alle anderen Module bauen darauf auf.</summary>
public sealed class MitgliederModul : IVereinModul
{
    public string Key => "mitglieder";

    public string Name => "Mitglieder";

    public bool AlwaysOn => true;

    public sealed record GruppeDto(Guid Id, string Name, string Beschreibung, int Anzahl);

    public sealed record GruppeMitglied(Guid Id, int Mitgliedsnummer, string Vorname, string Nachname, string Ort, bool Aktiv);

    public sealed record GruppeDetail(Guid Id, string Name, string Beschreibung, int Termine, IReadOnlyList<GruppeMitglied> Mitglieder);

    public sealed record GruppeRequest(string? Name, string? Beschreibung);

    public sealed record ZuordnenRequest(IReadOnlyList<Guid> MitgliedIds);


    public sealed record ListeEintrag(Guid Id, int Mitgliedsnummer, string Vorname, string Nachname, string Ort, string Email,
        DateOnly Eintritt, DateOnly? Austritt, bool HatKonto, IReadOnlyList<string> Gruppen, bool Lastschrift = false);

    public sealed record Seite<T>(IReadOnlyList<T> Eintraege, int Gesamt, int SeiteNr, int Groesse);

    public sealed record MitgliedDto(Guid Id, int Mitgliedsnummer, string Vorname, string Nachname, DateOnly? Geburtsdatum,
        string Strasse, string Plz, string Ort, string Email, string Telefon, DateOnly Eintritt, DateOnly? Austritt,
        Guid? BeitragsgruppeId, bool HatKonto, IReadOnlyList<Guid> GruppenIds, uint Version, bool DarfBearbeiten);

    public sealed record MitgliedRequest(string? Vorname, string? Nachname, DateOnly? Geburtsdatum, string? Strasse, string? Plz,
        string? Ort, string? Email, string? Telefon, DateOnly? Eintritt, DateOnly? Austritt, Guid? BeitragsgruppeId,
        IReadOnlyList<Guid>? GruppenIds, uint Version);

    public sealed record EreignisDto(Guid Id, DateOnly Datum, EreignisArt Art, string Text, string? Von, DateTimeOffset Erstellt);

    public sealed record EreignisRequest(EreignisArt Art, DateOnly? Datum, string? Text);

    public void MapEndpoints(RouteGroupBuilder group)
    {
        ArgumentNullException.ThrowIfNull(group);

        group.MapGet("/", ListeAsync).RequireRecht(Rechte.MitgliederLesen);
        Beitragsgruppen.Map(group);
        group.MapGet("/ich", async (ClaimsPrincipal user, VereinDbContext db, CancellationToken ct) =>
        {
            var id = user.KontoId();
            var m = await db.Mitglieder.AsNoTracking().Include(x => x.Gruppen).FirstOrDefaultAsync(x => x.KontoId == id, ct);
            return m is null ? Results.NotFound() : Results.Ok(Dto(m, darfBearbeiten: true));
        });
        group.MapGet("/{id:guid}", DetailAsync);
        group.MapPost("/", AnlegenAsync).RequireRecht(Rechte.MitgliederBearbeiten);
        group.MapPut("/{id:guid}", AendernAsync);

        // Historie (CRM): nur für den Vorstand, auch nicht für das Mitglied selbst (enthält interne Notizen).
        group.MapGet("/{id:guid}/historie", HistorieAsync).RequireRecht(Rechte.MitgliederLesen);
        group.MapPost("/{id:guid}/historie", NotizAsync).RequireRecht(Rechte.MitgliederBearbeiten);

        // Gruppenverwaltung
        group.MapGet("/gruppen", GruppenAsync);
        group.MapGet("/gruppen/{id:guid}", GruppeAsync).RequireRecht(Rechte.MitgliederLesen);
        group.MapPost("/gruppen", GruppeAnlegenAsync).RequireRecht(Rechte.GruppenBearbeiten);
        group.MapPut("/gruppen/{id:guid}", GruppeAendernAsync).RequireRecht(Rechte.GruppenBearbeiten);
        group.MapDelete("/gruppen/{id:guid}", GruppeLoeschenAsync).RequireRecht(Rechte.GruppenBearbeiten);
        group.MapPost("/gruppen/{id:guid}/mitglieder", ZuordnenAsync).RequireRecht(Rechte.GruppenBearbeiten);
        group.MapDelete("/gruppen/{id:guid}/mitglieder/{mitgliedId:guid}", EntfernenAsync).RequireRecht(Rechte.GruppenBearbeiten);
    }

    /// <summary>Ein Mitglied: mit „Mitglieder lesen“ jedes, sonst nur das eigene (auch für den KI-Assistenten).</summary>
    internal static async Task<IResult> DetailAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, CancellationToken ct)
    {
        var m = await db.Mitglieder.AsNoTracking().Include(x => x.Gruppen).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (m is null || !(user.HatRecht(Rechte.MitgliederLesen) || m.KontoId == user.KontoId()))
        {
            return Results.NotFound();
        }

        return Results.Ok(Dto(m, user.HatRecht(Rechte.MitgliederBearbeiten) || m.KontoId == user.KontoId()));
    }

    internal static async Task<IResult> ListeAsync(VereinDbContext db, Vereinszeit zeit, string? suche, Guid? gruppe, string? status, Zahlweg? zahlweg,
        int seite = 1, int groesse = 50, CancellationToken ct = default)
    {
        groesse = Math.Clamp(groesse, 10, 200);
        seite = Math.Max(1, seite);
        var heute = zeit.Heute;

        var q = db.Mitglieder.AsNoTracking();
        q = status switch
        {
            "ausgetreten" => q.Where(m => m.Austritt != null && m.Austritt < heute),
            "alle" => q,
            _ => q.Where(m => m.Austritt == null || m.Austritt >= heute),
        };

        if (gruppe is { } g)
        {
            q = q.Where(m => m.Gruppen.Any(z => z.GruppeId == g));
        }

        if (zahlweg is { } zw)
        {
            q = q.Where(m => m.Zahlungsweise == zw);
        }

        q = Suchen(q, suche);

        var gesamt = await q.CountAsync(ct);
        var eintraege = await q.OrderBy(m => m.Nachname).ThenBy(m => m.Vorname).ThenBy(m => m.Mitgliedsnummer)
            .Skip((seite - 1) * groesse).Take(groesse)
            .Select(m => new ListeEintrag(m.Id, m.Mitgliedsnummer, m.Vorname, m.Nachname, m.Ort, m.Email, m.Eintritt, m.Austritt,
                m.KontoId != null, m.Gruppen.Select(z => z.Gruppe!.Name).Order().ToList(), m.Zahlungsweise == Zahlweg.Lastschrift))
            .ToListAsync(ct);
        return Results.Ok(new Seite<ListeEintrag>(eintraege, gesamt, seite, groesse));
    }

    /// <summary>Suche nach Nummer oder Name/Ort/E-Mail (auch von anderen Modulen genutzt).</summary>
    public static IQueryable<Mitglied> Suchen(IQueryable<Mitglied> q, string? suche)
    {
        if (string.IsNullOrWhiteSpace(suche))
        {
            return q;
        }

        var s = suche.Trim();
        if (int.TryParse(s, out var nr))
        {
            return q.Where(m => m.Mitgliedsnummer == nr);
        }

        var muster = $"%{s.Replace("%", "", StringComparison.Ordinal)}%";
        return q.Where(m => EF.Functions.ILike(m.Nachname, muster) || EF.Functions.ILike(m.Vorname, muster)
            || EF.Functions.ILike(m.Vorname + " " + m.Nachname, muster) || EF.Functions.ILike(m.Email, muster)
            || EF.Functions.ILike(m.Ort, muster));
    }

    private static async Task<IResult> AnlegenAsync(MitgliedRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        if ((Pruefen(req) ?? await Beitragsgruppen.PruefeZuordnungAsync(db, req.BeitragsgruppeId, null, ct)) is { } fehler)
        {
            return Results.ValidationProblem(fehler);
        }

        var nummer = (await db.Mitglieder.MaxAsync(m => (int?)m.Mitgliedsnummer, ct) ?? 1000) + 1;
        var m = new Mitglied { Vorname = "", Nachname = "", Mitgliedsnummer = nummer };
        var gruppenNamen = await db.Gruppen.ToDictionaryAsync(g => g.Id, g => g.Name, ct);
        var beitragsgruppen = await db.Beitragsgruppen.ToDictionaryAsync(g => g.Id, g => g.Name, ct);
        var jetzt = zeit.Jetzt;
        Uebernehmen(db, m, req, alles: true, user.KontoId(), jetzt, zeit.Heute, gruppenNamen, beitragsgruppen, neu: true);
        db.Mitglieder.Add(m);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/mitglieder/{m.Id}", new { m.Id });
    }

    private static async Task<IResult> AendernAsync(Guid id, MitgliedRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var m = await db.Mitglieder.Include(x => x.Gruppen).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (m is null)
        {
            return Results.NotFound();
        }

        var alles = user.HatRecht(Rechte.MitgliederBearbeiten);
        if (!alles && m.KontoId != user.KontoId())
        {
            return Results.Forbid();
        }

        if ((Pruefen(req) ?? await Beitragsgruppen.PruefeZuordnungAsync(db, req.BeitragsgruppeId, m.BeitragsgruppeId, ct)) is { } fehler)
        {
            return Results.ValidationProblem(fehler);
        }

        // Optimistische Nebenläufigkeit: Version aus dem Formular gegen xmin prüfen.
        db.Entry(m).Property(x => x.Version).OriginalValue = req.Version;
        var gruppenNamen = await db.Gruppen.ToDictionaryAsync(g => g.Id, g => g.Name, ct);
        var beitragsgruppen = await db.Beitragsgruppen.ToDictionaryAsync(g => g.Id, g => g.Name, ct);
        Uebernehmen(db, m, req, alles, user.KontoId(), zeit.Jetzt, zeit.Heute, gruppenNamen, beitragsgruppen, neu: false);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Konflikt();
        }

        return Results.NoContent();
    }

    public static IResult Konflikt() => Results.Problem("Der Datensatz wurde inzwischen von jemand anderem geändert. Bitte neu laden.",
        statusCode: StatusCodes.Status409Conflict);

    private static Dictionary<string, string[]>? Pruefen(MitgliedRequest req)
    {
        var fehler = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(req.Vorname))
        {
            fehler["vorname"] = ["Bitte den Vornamen angeben."];
        }

        if (string.IsNullOrWhiteSpace(req.Nachname))
        {
            fehler["nachname"] = ["Bitte den Nachnamen angeben."];
        }

        if (req.Austritt is { } a && req.Eintritt is { } e && a < e)
        {
            fehler["austritt"] = ["Der Austritt liegt vor dem Eintritt."];
        }

        return fehler.Count > 0 ? fehler : null;
    }

    /// <summary>
    /// Werte übernehmen und jede fachlich relevante Änderung in der Historie festhalten. Ohne Recht „bearbeiten“
    /// (eigener Datensatz) nur Kontaktdaten.
    /// </summary>
    private static void Uebernehmen(VereinDbContext db, Mitglied m, MitgliedRequest req, bool alles, Guid von, DateTimeOffset jetzt,
        DateOnly heute, Dictionary<Guid, string> gruppenNamen, Dictionary<Guid, string> beitragsgruppen, bool neu)
    {
        void Ereignis(EreignisArt art, string text, DateOnly? datum = null) => Historie.Eintragen(db, m.Id, datum ?? heute, art, text, von, jetzt);

        var kontakt = new List<string>();
        void Kontakt(string name, string alt, string? wert, Action<string> setzen)
        {
            var w = (wert ?? "").Trim();
            if (!string.Equals(alt, w, StringComparison.Ordinal))
            {
                kontakt.Add(name);
                setzen(w);
            }
        }

        Kontakt("Straße", m.Strasse, req.Strasse, v => m.Strasse = v);
        Kontakt("PLZ", m.Plz, req.Plz, v => m.Plz = v);
        Kontakt("Ort", m.Ort, req.Ort, v => m.Ort = v);
        Kontakt("E-Mail", m.Email, req.Email, v => m.Email = v);
        Kontakt("Telefon", m.Telefon, req.Telefon, v => m.Telefon = v);
        if (!neu && kontakt.Count > 0)
        {
            Ereignis(EreignisArt.Aenderung, $"Kontaktdaten geändert: {string.Join(", ", kontakt)}.");
        }

        if (!alles)
        {
            return;
        }

        var name = $"{req.Vorname!.Trim()} {req.Nachname!.Trim()}";
        if (!neu && name != m.AnzeigeName)
        {
            Ereignis(EreignisArt.Aenderung, $"Name geändert: {m.AnzeigeName} → {name}.");
        }

        m.Vorname = req.Vorname!.Trim();
        m.Nachname = req.Nachname!.Trim();
        m.Geburtsdatum = req.Geburtsdatum;

        var eintritt = req.Eintritt ?? heute;
        if (neu)
        {
            Ereignis(EreignisArt.Eintritt, "Eintritt in den Verein.", eintritt);
        }
        else if (eintritt != m.Eintritt)
        {
            Ereignis(EreignisArt.Aenderung, $"Eintrittsdatum korrigiert: {Historie.Tag(m.Eintritt)} → {Historie.Tag(eintritt)}.");
        }

        m.Eintritt = eintritt;

        if (req.Austritt != m.Austritt)
        {
            if (req.Austritt is { } aus)
            {
                Ereignis(EreignisArt.Austritt, m.Austritt is null ? "Austritt aus dem Verein." : $"Austrittsdatum geändert (vorher {Historie.Tag(m.Austritt.Value)}).", aus);
            }
            else
            {
                Ereignis(EreignisArt.Aenderung, $"Austritt zum {Historie.Tag(m.Austritt!.Value)} zurückgenommen.");
            }

            m.Austritt = req.Austritt;
        }

        if (req.BeitragsgruppeId != m.BeitragsgruppeId)
        {
            string N(Guid? g) => g is { } x && beitragsgruppen.TryGetValue(x, out var n) ? n : "keine";
            Ereignis(EreignisArt.Aenderung, $"Beitragsgruppe: {N(m.BeitragsgruppeId)} → {N(req.BeitragsgruppeId)}.");
            m.BeitragsgruppeId = req.BeitragsgruppeId;
        }

        if (req.GruppenIds is { } ids)
        {
            foreach (var z in m.Gruppen.Where(z => !ids.Contains(z.GruppeId)).ToList())
            {
                m.Gruppen.Remove(z);
                Ereignis(EreignisArt.GruppeVerlassen, $"Gruppe „{gruppenNamen.GetValueOrDefault(z.GruppeId, "?")}“ verlassen.");
            }

            foreach (var gid in ids.Distinct().Where(gid => gruppenNamen.ContainsKey(gid) && m.Gruppen.All(z => z.GruppeId != gid)))
            {
                m.Gruppen.Add(new GruppenZugehoerigkeit { MitgliedId = m.Id, GruppeId = gid });
                Ereignis(EreignisArt.GruppeBeigetreten, $"Gruppe „{gruppenNamen[gid]}“ beigetreten.");
            }
        }
    }

    private static MitgliedDto Dto(Mitglied m, bool darfBearbeiten) =>
        new(m.Id, m.Mitgliedsnummer, m.Vorname, m.Nachname, m.Geburtsdatum, m.Strasse, m.Plz, m.Ort, m.Email, m.Telefon,
            m.Eintritt, m.Austritt, m.BeitragsgruppeId, m.KontoId != null, m.Gruppen.Select(z => z.GruppeId).ToList(), m.Version, darfBearbeiten);

    // ---------- Historie ----------

    private static async Task<IResult> HistorieAsync(Guid id, VereinDbContext db, string? art, CancellationToken ct)
    {
        if (!await db.Mitglieder.AnyAsync(m => m.Id == id, ct))
        {
            return Results.NotFound();
        }

        var q = db.Ereignisse.AsNoTracking().Where(e => e.MitgliedId == id);
        if (Enum.TryParse<EreignisArt>(art, ignoreCase: true, out var a))
        {
            q = q.Where(e => e.Art == a);
        }

        var liste = await q.OrderByDescending(e => e.Datum).ThenByDescending(e => e.Erstellt)
            .Select(e => new EreignisDto(e.Id, e.Datum, e.Art, e.Text,
                db.Konten.Where(k => k.Id == e.ErstelltVon).Select(k => k.Name).FirstOrDefault(), e.Erstellt))
            .ToListAsync(ct);
        return Results.Ok(liste);
    }

    private static async Task<IResult> NotizAsync(Guid id, EreignisRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        if (req.Art is not (EreignisArt.Notiz or EreignisArt.Kontakt))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["art"] = ["Von Hand nur Notiz oder Kontakt."] });
        }

        var text = (req.Text ?? "").Trim();
        if (text.Length is 0 or > MitgliedEreignis.MaxLaenge)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["text"] = [$"Bitte einen Text angeben (höchstens {MitgliedEreignis.MaxLaenge} Zeichen)."] });
        }

        if (!await db.Mitglieder.AnyAsync(m => m.Id == id, ct))
        {
            return Results.NotFound();
        }

        var jetzt = zeit.Jetzt;
        Historie.Eintragen(db, id, req.Datum ?? zeit.Heute, req.Art, text, user.KontoId(), jetzt);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    // ---------- Gruppen ----------

    private static async Task<IResult> GruppenAsync(VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var heute = zeit.Heute;
        return Results.Ok(await db.Gruppen.AsNoTracking().OrderBy(g => g.Name)
            .Select(g => new GruppeDto(g.Id, g.Name, g.Beschreibung, db.GruppenZugehoerigkeiten.Count(z => z.GruppeId == g.Id
                && db.Mitglieder.Any(m => m.Id == z.MitgliedId && (m.Austritt == null || m.Austritt >= heute)))))
            .ToListAsync(ct));
    }

    private static async Task<IResult> GruppeAsync(Guid id, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var g = await db.Gruppen.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (g is null)
        {
            return Results.NotFound();
        }

        var heute = zeit.Heute;
        var mitglieder = await db.Mitglieder.AsNoTracking().Where(m => m.Gruppen.Any(z => z.GruppeId == id))
            .OrderBy(m => m.Nachname).ThenBy(m => m.Vorname)
            .Select(m => new GruppeMitglied(m.Id, m.Mitgliedsnummer, m.Vorname, m.Nachname, m.Ort, m.Austritt == null || m.Austritt >= heute))
            .ToListAsync(ct);
        var termine = await db.Termine.CountAsync(t => t.GruppeId == id, ct);
        return Results.Ok(new GruppeDetail(g.Id, g.Name, g.Beschreibung, termine, mitglieder));
    }

    private static Dictionary<string, string[]>? GruppePruefen(GruppeRequest req) =>
        string.IsNullOrWhiteSpace(req.Name) || req.Name.Trim().Length > 100
            ? new() { ["name"] = ["Bitte einen Namen angeben (höchstens 100 Zeichen)."] }
            : null;

    private static async Task<IResult> GruppeAnlegenAsync(GruppeRequest req, VereinDbContext db, CancellationToken ct)
    {
        if (GruppePruefen(req) is { } fehler)
        {
            return Results.ValidationProblem(fehler);
        }

        var name = req.Name!.Trim();
        if (await db.Gruppen.AnyAsync(g => g.Name == name, ct))
        {
            return Results.Problem($"Die Gruppe „{name}“ gibt es schon.", statusCode: StatusCodes.Status409Conflict);
        }

        var g = new Gruppe { Name = name, Beschreibung = (req.Beschreibung ?? "").Trim() };
        db.Gruppen.Add(g);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/mitglieder/gruppen/{g.Id}", new { g.Id });
    }

    private static async Task<IResult> GruppeAendernAsync(Guid id, GruppeRequest req, VereinDbContext db, CancellationToken ct)
    {
        if (GruppePruefen(req) is { } fehler)
        {
            return Results.ValidationProblem(fehler);
        }

        var g = await db.Gruppen.FindAsync([id], ct);
        if (g is null)
        {
            return Results.NotFound();
        }

        var name = req.Name!.Trim();
        if (await db.Gruppen.AnyAsync(x => x.Name == name && x.Id != id, ct))
        {
            return Results.Problem($"Die Gruppe „{name}“ gibt es schon.", statusCode: StatusCodes.Status409Conflict);
        }

        g.Name = name;
        g.Beschreibung = (req.Beschreibung ?? "").Trim();
        // Gruppenkanal im Chat heißt wie die Gruppe.
        await db.Kanaele.Where(k => k.Art == KanalArt.Gruppe && k.BezugId == id).ExecuteUpdateAsync(s => s.SetProperty(k => k.Name, name), ct);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> GruppeLoeschenAsync(Guid id, VereinDbContext db, CancellationToken ct)
    {
        var g = await db.Gruppen.FindAsync([id], ct);
        if (g is null)
        {
            return Results.NotFound();
        }

        // Termine mit Sichtbarkeit „Gruppe“ würden sonst für niemanden mehr sichtbar.
        var termine = await db.Termine.CountAsync(t => t.GruppeId == id, ct);
        if (termine > 0)
        {
            return Results.Problem($"Die Gruppe ist noch {termine} Termin(en) zugeordnet. Bitte diese zuerst ändern.",
                statusCode: StatusCodes.Status409Conflict);
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Kanaele.Where(k => k.Art == KanalArt.Gruppe && k.BezugId == id).ExecuteDeleteAsync(ct);
        db.Gruppen.Remove(g);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> ZuordnenAsync(Guid id, ZuordnenRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var g = await db.Gruppen.FindAsync([id], ct);
        if (g is null)
        {
            return Results.NotFound();
        }

        var vorhanden = await db.GruppenZugehoerigkeiten.Where(z => z.GruppeId == id).Select(z => z.MitgliedId).ToListAsync(ct);
        var neu = await db.Mitglieder.Where(m => req.MitgliedIds.Contains(m.Id) && !vorhanden.Contains(m.Id)).Select(m => m.Id).ToListAsync(ct);
        var jetzt = zeit.Jetzt;
        foreach (var mid in neu)
        {
            db.GruppenZugehoerigkeiten.Add(new GruppenZugehoerigkeit { MitgliedId = mid, GruppeId = id });
            Historie.Eintragen(db, mid, zeit.Heute, EreignisArt.GruppeBeigetreten,
                $"Gruppe „{g.Name}“ beigetreten.", user.KontoId(), jetzt);
        }

        await db.SaveChangesAsync(ct);
        return Results.Ok(new { anzahl = neu.Count });
    }

    private static async Task<IResult> EntfernenAsync(Guid id, Guid mitgliedId, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var z = await db.GruppenZugehoerigkeiten.Include(x => x.Gruppe).FirstOrDefaultAsync(x => x.GruppeId == id && x.MitgliedId == mitgliedId, ct);
        if (z is null)
        {
            return Results.NotFound();
        }

        db.GruppenZugehoerigkeiten.Remove(z);
        var jetzt = zeit.Jetzt;
        Historie.Eintragen(db, mitgliedId, zeit.Heute, EreignisArt.GruppeVerlassen,
            $"Gruppe „{z.Gruppe!.Name}“ verlassen.", user.KontoId(), jetzt);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }
}
