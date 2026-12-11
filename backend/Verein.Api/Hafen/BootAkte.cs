using System.Globalization;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Auth;
using Verein.Api.Mitglieder;
using Verein.Core.Hafen;
using Verein.Core.Mitglieder;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Hafen;

/// <summary>
/// Akte eines Bootes: Detailansicht, Bootsleute (Vereinsboote), Historie mit freien Einträgen ([K]) und Schadensmeldungen.
/// Sehen dürfen Hafen-Leser, der Eigner und die Bootsleute; bearbeiten Hafen-Bearbeiter und die Bootsleute.
/// </summary>
public static class BootAkte
{
    /// <summary>Anzeige als Eigner bei Vereinsbooten.</summary>
    public const string Verein = "Verein";

    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    internal static string TrackingText(AisTracking t) => t switch
    {
        AisTracking.Privat => "privat",
        AisTracking.Oeffentlich => "öffentlich",
        _ => "aus",
    };

    public sealed record BootsmannDto(Guid Id, Guid MitgliedId, string Name, string Telefon, string Email, BootsmannRolle Rolle, DateOnly Von, DateOnly? Bis);

    public sealed record SchadenDto(Guid Id, string Titel, string Beschreibung, SchadenStatus Status, string GemeldetVon, DateTimeOffset GemeldetAm,
        DateTimeOffset? ErledigtAm, uint Version);

    public sealed record BootDetail(HafenModul.BootDto Boot, IReadOnlyList<BootsmannDto> Bootsleute, IReadOnlyList<SchadenDto> Schaeden,
        bool DarfBearbeiten, bool DarfVerwalten);

    public sealed record HistorieZeile(Guid Id, DateTimeOffset Zeit, BootEreignisArt Art, string Text, string Autor, bool Eigener, bool DarfLoeschen,
        Guid? SchadenId);

    public sealed record TextRequest(string? Text);

    public sealed record BootsmannRequest(Guid MitgliedId, BootsmannRolle Rolle, DateOnly? Von);

    public sealed record BeendenRequest(DateOnly? Bis);

    public sealed record SchadenRequest(string? Titel, string? Beschreibung);

    public sealed record SchadenStatusRequest(SchadenStatus Status, string? Bemerkung, uint Version);

    private static readonly Dictionary<SchadenStatus, string> StatusText = new()
    {
        [SchadenStatus.Offen] = "offen", [SchadenStatus.InArbeit] = "in Arbeit", [SchadenStatus.Erledigt] = "erledigt",
    };

    private static Dictionary<string, string[]> Fehler(string feld, string text) => new() { [feld] = [text] };

    public static void Eintragen(VereinDbContext db, Guid bootId, BootEreignisArt art, string text, Guid? kontoId, DateTimeOffset jetzt, Guid? schadenId = null)
    {
        ArgumentNullException.ThrowIfNull(db);
        db.BootEreignisse.Add(new BootEreignis
        {
            BootId = bootId, Art = art, KontoId = kontoId, Zeit = jetzt, SchadenId = schadenId,
            Text = text.Length > BootEreignis.MaxText ? text[..BootEreignis.MaxText] : text,
        });
    }

    public static Task<bool> IstBootsmannAsync(VereinDbContext db, ClaimsPrincipal user, Guid bootId, DateOnly heute, CancellationToken ct)
    {
        var kontoId = user.KontoId();
        return db.Bootsleute.AnyAsync(bm => bm.BootId == bootId && bm.Von <= heute && (bm.Bis == null || bm.Bis >= heute)
            && db.Mitglieder.Any(m => m.Id == bm.MitgliedId && m.KontoId == kontoId), ct);
    }

    private sealed record Zugriff(Boot Boot, bool Bearbeiten, bool Verwalten);

    /// <summary><c>null</c>, wenn es das Boot nicht gibt oder der Benutzer es nicht sehen darf.</summary>
    private static async Task<Zugriff?> ZugriffAsync(VereinDbContext db, ClaimsPrincipal user, Guid bootId, DateOnly heute, CancellationToken ct)
    {
        var boot = await db.Boote.FirstOrDefaultAsync(b => b.Id == bootId, ct);
        if (boot is null)
        {
            return null;
        }

        var verwalten = user.HatRecht(Rechte.BooteBearbeiten);
        var bootsmann = await IstBootsmannAsync(db, user, bootId, heute, ct);
        var kontoId = user.KontoId();
        var lesen = verwalten || bootsmann || user.HatRecht(Rechte.BooteLesen)
            || (boot.EignerId is { } e && await db.Mitglieder.AnyAsync(m => m.Id == e && m.KontoId == kontoId, ct));
        return lesen ? new Zugriff(boot, verwalten || bootsmann, verwalten) : null;
    }

    /// <summary>Text für die Historie: was sich an den Stammdaten geändert hat (<c>null</c> = nichts).</summary>
    public static async Task<string?> AenderungsTextAsync(VereinDbContext db, Boot? vorher, Boot nachher, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(nachher);
        async Task<string> EignerAsync(Boot b) => b.Vereinsboot || b.EignerId is null
            ? Verein
            : await db.Mitglieder.Where(m => m.Id == b.EignerId).Select(m => m.Vorname + " " + m.Nachname).FirstOrDefaultAsync(ct) ?? "?";
        string M(decimal d) => d.ToString("0.00", De) + " m";
        if (vorher is null)
        {
            return $"Boot angelegt: „{nachher.Name}“{(nachher.Typ.Length > 0 ? $", {nachher.Typ}" : "")}, {M(nachher.Laenge)} × {M(nachher.Breite)}, "
                + $"Tiefgang {M(nachher.Tiefgang)}, Eigner {await EignerAsync(nachher)}.";
        }

        var teile = new List<string>();
        void Feld(string name, string alt, string neu)
        {
            if (alt != neu)
            {
                teile.Add($"{name} {(alt.Length > 0 ? alt : "–")} → {(neu.Length > 0 ? neu : "–")}");
            }
        }

        Feld("Name", vorher.Name, nachher.Name);
        Feld("Typ", vorher.Typ, nachher.Typ);
        Feld("Länge", M(vorher.Laenge), M(nachher.Laenge));
        Feld("Breite", M(vorher.Breite), M(nachher.Breite));
        Feld("Tiefgang", M(vorher.Tiefgang), M(nachher.Tiefgang));
        Feld("Kiel", vorher.Kiel ? "ja" : "nein", nachher.Kiel ? "ja" : "nein");
        Feld("Gewicht", vorher.GewichtKg?.ToString(De) ?? "", nachher.GewichtKg?.ToString(De) ?? "");
        Feld("Kennzeichen", vorher.Kennzeichen, nachher.Kennzeichen);
        Feld("Liegeort", vorher.Liegeort, nachher.Liegeort);
        Feld("AIS", vorher.Ais ? "ja" : "nein", nachher.Ais ? "ja" : "nein");
        Feld("AIS-Tracking", TrackingText(vorher.AisTracking), TrackingText(nachher.AisTracking));
        Feld("ENI", vorher.Eni, nachher.Eni);
        Feld("MMSI", vorher.Mmsi, nachher.Mmsi);
        Feld("Rufzeichen", vorher.Rufzeichen, nachher.Rufzeichen);
        Feld("ATIS", vorher.Atis, nachher.Atis);
        Feld("Segelnummer", vorher.Segelnummer, nachher.Segelnummer);
        Feld("Baujahr", vorher.Baujahr?.ToString(De) ?? "", nachher.Baujahr?.ToString(De) ?? "");
        Feld("Werft", vorher.Werft, nachher.Werft);
        Feld("Masthöhe", vorher.Masthoehe is { } m1 ? M(m1) : "", nachher.Masthoehe is { } m2 ? M(m2) : "");
        Feld("Gasprüfung bis", vorher.GaspruefungBis?.ToString("dd.MM.yyyy", De) ?? "", nachher.GaspruefungBis?.ToString("dd.MM.yyyy", De) ?? "");
        if (vorher.Vereinsboot != nachher.Vereinsboot || vorher.EignerId != nachher.EignerId)
        {
            Feld("Eigner", await EignerAsync(vorher), await EignerAsync(nachher));
        }

        return teile.Count == 0 ? null : string.Join("; ", teile) + ".";
    }

    public static void Map(RouteGroupBuilder g)
    {
        g.MapGet("/{id:guid}", DetailAsync);
        g.MapGet("/{id:guid}/historie", async (Guid id, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct) =>
            await ZugriffAsync(db, user, id, zeit.Heute, ct) is { } z ? Results.Ok(await HistorieAsync(db, user, z, ct)) : Results.NotFound());

        // Freier Eintrag (= [K]-Kommentar des Bootes): jeder, der das Boot sehen darf.
        g.MapPost("/{id:guid}/historie", async (Guid id, TextRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
            CancellationToken ct) =>
        {
            if (await ZugriffAsync(db, user, id, zeit.Heute, ct) is not { } z)
            {
                return Results.NotFound();
            }

            var text = req.Text?.Trim() ?? "";
            if (text.Length is 0 or > BootEreignis.MaxText)
            {
                return Results.ValidationProblem(Fehler("text", $"Eintrag: 1 bis {BootEreignis.MaxText} Zeichen."));
            }

            Eintragen(db, id, BootEreignisArt.Notiz, text, user.KontoId(), zeit.Jetzt);
            await db.SaveChangesAsync(ct);
            return Results.Ok(await HistorieAsync(db, user, z, ct));
        });

        // Nur freie Einträge lassen sich löschen: eigene, oder alle mit hafen.bearbeiten.
        g.MapDelete("/{id:guid}/historie/{eid:guid}", async (Guid id, Guid eid, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
            CancellationToken ct) =>
        {
            if (await ZugriffAsync(db, user, id, zeit.Heute, ct) is not { } z)
            {
                return Results.NotFound();
            }

            var e = await db.BootEreignisse.FirstOrDefaultAsync(x => x.Id == eid && x.BootId == id && x.Art == BootEreignisArt.Notiz, ct);
            if (e is null)
            {
                return Results.NotFound();
            }

            if (e.KontoId != user.KontoId() && !z.Verwalten)
            {
                return Results.Forbid();
            }

            db.BootEreignisse.Remove(e);
            await db.SaveChangesAsync(ct);
            return Results.Ok(await HistorieAsync(db, user, z, ct));
        });

        g.MapPost("/{id:guid}/bootsleute", BootsmannAnlegenAsync).RequireRecht(Rechte.BooteBearbeiten);
        g.MapPost("/{id:guid}/bootsleute/{bid:guid}/beenden", BootsmannBeendenAsync).RequireRecht(Rechte.BooteBearbeiten);
        g.MapPost("/{id:guid}/schaeden", SchadenMeldenAsync);
        g.MapPut("/{id:guid}/schaeden/{sid:guid}/status", SchadenStatusAsync);
    }

    private static async Task<IResult> DetailAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        if (await ZugriffAsync(db, user, id, zeit.Heute, ct) is not { } z)
        {
            return Results.NotFound();
        }

        var boot = (await HafenModul.BootDtosAsync(db, db.Boote.Where(b => b.Id == id), zeit.Heute, ct))[0];
        var leute = await (from bm in db.Bootsleute.AsNoTracking()
                           join m in db.Mitglieder on bm.MitgliedId equals m.Id
                           where bm.BootId == id
                           orderby bm.Bis == null descending, bm.Rolle, bm.Von descending
                           select new BootsmannDto(bm.Id, m.Id, m.Vorname + " " + m.Nachname, m.Telefon, m.Email, bm.Rolle, bm.Von, bm.Bis))
            .ToListAsync(ct);
        var schaeden = await (from s in db.Schaeden.AsNoTracking()
                              join k in db.Konten on s.GemeldetVon equals k.Id into kk
                              from k in kk.DefaultIfEmpty()
                              where s.BootId == id
                              orderby s.Status == SchadenStatus.Erledigt, s.GemeldetAm descending
                              select new SchadenDto(s.Id, s.Titel, s.Beschreibung, s.Status, k == null ? "" : k.Name, s.GemeldetAm, s.ErledigtAm, s.Version))
            .ToListAsync(ct);
        return Results.Ok(new BootDetail(boot, leute, schaeden, z.Bearbeiten, z.Verwalten));
    }

    private static async Task<List<HistorieZeile>> HistorieAsync(VereinDbContext db, ClaimsPrincipal user, Zugriff z, CancellationToken ct)
    {
        var ich = user.KontoId();
        var zeilen = await (from e in db.BootEreignisse.AsNoTracking()
                            join k in db.Konten on e.KontoId equals k.Id into kk
                            from k in kk.DefaultIfEmpty()
                            where e.BootId == z.Boot.Id
                            orderby e.Zeit descending, e.Id descending
                            select new { e, Name = k == null ? "" : k.Name }).ToListAsync(ct);
        return zeilen.Select(x =>
        {
            var eigener = x.e.KontoId == ich && x.e.KontoId != null;
            return new HistorieZeile(x.e.Id, x.e.Zeit, x.e.Art, x.e.Text, eigener ? "Du" : x.Name, eigener,
                x.e.Art == BootEreignisArt.Notiz && (eigener || z.Verwalten), x.e.SchadenId);
        }).ToList();
    }

    private static async Task<IResult> BootsmannAnlegenAsync(Guid id, BootsmannRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        CancellationToken ct)
    {
        var boot = await db.Boote.FirstOrDefaultAsync(b => b.Id == id, ct);
        if (boot is null)
        {
            return Results.NotFound();
        }

        if (!boot.Vereinsboot)
        {
            return Results.ValidationProblem(Fehler("bootId", "Bootsleute gibt es nur für Vereinsboote."));
        }

        var m = await db.Mitglieder.AsNoTracking().FirstOrDefaultAsync(x => x.Id == req.MitgliedId, ct);
        if (m is null)
        {
            return Results.ValidationProblem(Fehler("mitgliedId", "Bitte ein Mitglied wählen."));
        }

        var von = req.Von ?? zeit.Heute;
        if (await db.Bootsleute.AnyAsync(bm => bm.BootId == id && bm.MitgliedId == m.Id && (bm.Bis == null || bm.Bis >= von), ct))
        {
            return Results.Problem($"{m.Vorname} {m.Nachname} ist für dieses Boot schon eingetragen.", statusCode: StatusCodes.Status409Conflict);
        }

        db.Bootsleute.Add(new Bootsmann { BootId = id, MitgliedId = m.Id, Rolle = req.Rolle, Von = von });
        var rolle = req.Rolle == BootsmannRolle.Bootsmann ? "Bootsmann" : "Stellvertretung";
        var name = $"{m.Vorname} {m.Nachname}";
        Eintragen(db, id, BootEreignisArt.Bootsleute, $"{rolle}: {name} ab {Historie.Tag(von)}.", user.KontoId(), zeit.Jetzt);
        Historie.Eintragen(db, m.Id, von, EreignisArt.Liegeplatz, $"{rolle} für das Vereinsboot „{boot.Name}“ ab {Historie.Tag(von)}.", user.KontoId(), zeit.Jetzt);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> BootsmannBeendenAsync(Guid id, Guid bid, BeendenRequest req, ClaimsPrincipal user, VereinDbContext db,
        Vereinszeit zeit, CancellationToken ct)
    {
        var bm = await db.Bootsleute.FirstOrDefaultAsync(x => x.Id == bid && x.BootId == id, ct);
        if (bm is null)
        {
            return Results.NotFound();
        }

        var bis = req.Bis ?? zeit.Heute;
        if (bis < bm.Von.AddDays(-1) || (bm.Bis is { } alt && bis > alt))
        {
            return Results.ValidationProblem(Fehler("bis", "Das Ende muss im Zeitraum der Zuordnung liegen."));
        }

        bm.Bis = bis;
        var info = await (from b in db.Boote
                          from m in db.Mitglieder
                          where b.Id == id && m.Id == bm.MitgliedId
                          select new { Boot = b.Name, Name = m.Vorname + " " + m.Nachname }).FirstAsync(ct);
        var rolle = bm.Rolle == BootsmannRolle.Bootsmann ? "Bootsmann" : "Stellvertretung";
        Eintragen(db, id, BootEreignisArt.Bootsleute, $"{rolle}: {info.Name} bis {Historie.Tag(bis)} beendet.", user.KontoId(), zeit.Jetzt);
        Historie.Eintragen(db, bm.MitgliedId, bis, EreignisArt.Liegeplatz, $"{rolle} für das Vereinsboot „{info.Boot}“ zum {Historie.Tag(bis)} beendet.",
            user.KontoId(), zeit.Jetzt);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    // Melden darf jeder, der das Boot sieht; den Status ändern Bootsleute und Hafen-Bearbeiter.
    private static async Task<IResult> SchadenMeldenAsync(Guid id, SchadenRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        CancellationToken ct)
    {
        if (await ZugriffAsync(db, user, id, zeit.Heute, ct) is null)
        {
            return Results.NotFound();
        }

        var titel = req.Titel?.Trim() ?? "";
        var beschreibung = req.Beschreibung?.Trim() ?? "";
        if (titel.Length is 0 or > Schaden.MaxTitel || beschreibung.Length > Schaden.MaxBeschreibung)
        {
            return Results.ValidationProblem(Fehler("titel", $"Bitte den Schaden kurz benennen (bis {Schaden.MaxTitel} Zeichen)."));
        }

        var s = new Schaden { BootId = id, Titel = titel, Beschreibung = beschreibung, Status = SchadenStatus.Offen, GemeldetVon = user.KontoId(), GemeldetAm = zeit.Jetzt };
        db.Schaeden.Add(s);
        Eintragen(db, id, BootEreignisArt.Schaden, $"Schaden gemeldet: {titel}" + (beschreibung.Length > 0 ? $" – {beschreibung}" : ""), user.KontoId(),
            zeit.Jetzt, s.Id);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/boote/{id}/schaeden/{s.Id}", new { s.Id });
    }

    private static async Task<IResult> SchadenStatusAsync(Guid id, Guid sid, SchadenStatusRequest req, ClaimsPrincipal user, VereinDbContext db,
        Vereinszeit zeit, CancellationToken ct)
    {
        if (await ZugriffAsync(db, user, id, zeit.Heute, ct) is not { Bearbeiten: true })
        {
            return Results.NotFound();
        }

        var s = await db.Schaeden.FirstOrDefaultAsync(x => x.Id == sid && x.BootId == id, ct);
        if (s is null)
        {
            return Results.NotFound();
        }

        var bemerkung = req.Bemerkung?.Trim() ?? "";
        if (bemerkung.Length > 1000)
        {
            return Results.ValidationProblem(Fehler("bemerkung", "Bemerkung: höchstens 1000 Zeichen."));
        }

        if (s.Status == req.Status && bemerkung.Length == 0)
        {
            return Results.NoContent();
        }

        db.Entry(s).Property(x => x.Version).OriginalValue = req.Version;
        var text = s.Status == req.Status
            ? $"Schaden „{s.Titel}“: {bemerkung}"
            : $"Schaden „{s.Titel}“: {StatusText[s.Status]} → {StatusText[req.Status]}" + (bemerkung.Length > 0 ? $" – {bemerkung}" : "");
        s.Status = req.Status;
        s.ErledigtAm = req.Status == SchadenStatus.Erledigt ? zeit.Jetzt : null;
        Eintragen(db, id, BootEreignisArt.Schaden, text, user.KontoId(), zeit.Jetzt, s.Id);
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
