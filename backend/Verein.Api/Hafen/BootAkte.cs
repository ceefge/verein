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

    /// <summary>Anzeige als Eigner bei Fremdbooten ohne angegebenen Eigner/Vercharterer.</summary>
    public const string Vereinsfremd = "vereinsfremd";

    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    private static string Yardstick(Boot b) =>
        b.Yardstick is not { } y ? "" : b.YardstickQuelle.Length > 0 ? $"{y} ({b.YardstickQuelle})" : y.ToString(De);

    internal static string TrackingText(AisTracking t) => t switch
    {
        AisTracking.Privat => "privat",
        AisTracking.Oeffentlich => "öffentlich",
        _ => "aus",
    };

    public sealed record BootsmannDto(Guid Id, Guid MitgliedId, string Name, string Telefon, string Email, BootsmannRolle Rolle, DateOnly Von, DateOnly? Bis,
        string Einweiser);

    public sealed record SchadenDto(Guid Id, string Titel, string Beschreibung, SchadenStatus Status, string GemeldetVon, DateTimeOffset GemeldetAm,
        DateTimeOffset? ErledigtAm, uint Version);

    public sealed record BootDetail(HafenModul.BootDto Boot, IReadOnlyList<BootsmannDto> Bootsleute, IReadOnlyList<SchadenDto> Schaeden,
        bool DarfBearbeiten, bool DarfVerwalten, bool DarfBootsleute = false, bool IchAnBord = false, bool DarfEinweisen = false);

    public sealed record HistorieZeile(Guid Id, DateTimeOffset Zeit, BootEreignisArt Art, string Text, string Autor, bool Eigener, bool DarfLoeschen,
        Guid? SchadenId, bool Oeffentlich = false, string? Anhang = null, DateTimeOffset? AufnahmeZeit = null, double? Breite = null,
        double? Laenge = null, DateTimeOffset? Eingetragen = null, DateTimeOffset? Bearbeitet = null);

    /// <summary>Zeit: Zeitpunkt des Eintrags (leer = jetzt). Schaden: zugleich als Schaden melden (Titel optional, sonst erste Zeile).</summary>
    public sealed record LogbuchRequest(string? Text, bool? Oeffentlich, string? Daten, string? Dateiname, DateTimeOffset? AufnahmeZeit = null,
        double? Breite = null, double? Laenge = null, DateTimeOffset? Zeit = null, bool Schaden = false, string? SchadenTitel = null, Guid? Id = null);

    public sealed record LogbuchAendernRequest(string? Text, DateTimeOffset? Zeit);

    public sealed record SichtbarkeitRequest(bool Oeffentlich);

    public sealed record TextRequest(string? Text);

    /// <summary>Mitglied direkt (Boote-Bearbeiter) oder über sein Konto (Eigner wählt aus der Personensuche).</summary>
    public sealed record BootsmannRequest(Guid? MitgliedId, BootsmannRolle Rolle, DateOnly? Von, Guid? KontoId = null, Guid? EinweiserKontoId = null);

    internal static string RolleText(BootsmannRolle r) => r switch
    {
        BootsmannRolle.Bootsmann => "Bootsmann",
        BootsmannRolle.Stellvertreter => "Stellvertretung",
        BootsmannRolle.Miteigentuemer => "Miteigentümer",
        BootsmannRolle.Eingewiesen => "Eingewiesen",
        _ => "Bootsverwalter",
    };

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

    /// <summary>Bearbeiten: Bootsdaten, Schäden, Bilder; Verwalten: Boote-Bearbeiter; Bootsleute: Bootsleute bzw. Bootsverwalter pflegen.</summary>
    internal sealed record Zugriff(Boot Boot, bool Bearbeiten, bool Verwalten, bool Bootsleute, bool AnBord = false, bool Einweisen = false);

    /// <summary>Ist der Benutzer (als Mitglied) gerade an Bord dieses Bootes?</summary>
    internal static Task<bool> AnBordAsync(VereinDbContext db, ClaimsPrincipal user, Guid bootId, CancellationToken ct)
    {
        var kontoId = user.KontoId();
        return db.Mitfahrten.AnyAsync(f => f.BootId == bootId && f.Aus == null && db.Mitglieder.Any(m => m.Id == f.MitgliedId && m.KontoId == kontoId), ct);
    }

    /// <summary><c>null</c>, wenn es das Boot nicht gibt oder der Benutzer es nicht sehen darf.</summary>
    internal static async Task<Zugriff?> ZugriffAsync(VereinDbContext db, ClaimsPrincipal user, Guid bootId, DateOnly heute, CancellationToken ct)
    {
        var boot = await db.Boote.FirstOrDefaultAsync(b => b.Id == bootId, ct);
        if (boot is null)
        {
            return null;
        }

        var verwalten = user.HatRecht(Rechte.BooteBearbeiten);
        var bootsmann = await IstBootsmannAsync(db, user, bootId, heute, ct);
        var kontoId = user.KontoId();
        // Eigner eines privaten Bootes: bearbeitet es und trägt Bootsverwalter ein (die dann dieselben Rechte am Boot haben).
        // Fremdboot: jeder aus der Crew (aktive Verwalter) darf alles, auch weitere Mitglieder eintragen.
        var eigner = !boot.Vereinsboot && boot.EignerId is { } e && await db.Mitglieder.AnyAsync(m => m.Id == e && m.KontoId == kontoId, ct);
        // Miteigentümer (privates Boot) tragen wie der Eigner weitere Verwalter ein.
        var miteigner = bootsmann && !boot.Vereinsboot && !boot.Fremdboot && await db.Bootsleute.AnyAsync(bm => bm.BootId == bootId
            && bm.Rolle == BootsmannRolle.Miteigentuemer && bm.Von <= heute && (bm.Bis == null || bm.Bis >= heute)
            && db.Mitglieder.Any(m => m.Id == bm.MitgliedId && m.KontoId == kontoId), ct);
        // Wer an Bord ist, sieht das Boot und schreibt Logbuch; bei Fremdbooten pflegt die Crew an Bord das Boot wie ein Verwalter.
        var anBord = await AnBordAsync(db, user, bootId, ct);
        var crew = boot.Fremdboot && (bootsmann || anBord);
        // Fremdboote sieht jedes angemeldete Mitglied; Kontaktdaten der Crew nur mit Bearbeiten-Recht (DetailAsync).
        var lesen = verwalten || bootsmann || eigner || anBord || boot.Fremdboot || user.HatRecht(Rechte.BooteLesen);
        var leute = verwalten || (eigner && !boot.Vereinsboot) || miteigner || crew;
        // Vereinsboot: Einweisungen tragen Boote-Bearbeiter sowie Bootsmann und Stellvertretung ein.
        var einweisen = boot.Vereinsboot && (verwalten || (bootsmann && await db.Bootsleute.AnyAsync(bm => bm.BootId == bootId
            && (bm.Rolle == BootsmannRolle.Bootsmann || bm.Rolle == BootsmannRolle.Stellvertreter) && bm.Von <= heute && (bm.Bis == null || bm.Bis >= heute)
            && db.Mitglieder.Any(m => m.Id == bm.MitgliedId && m.KontoId == kontoId), ct)));
        return lesen ? new Zugriff(boot, verwalten || bootsmann || eigner || crew, verwalten, leute, anBord, einweisen) : null;
    }

    /// <summary>Text für die Historie: was sich an den Stammdaten geändert hat (<c>null</c> = nichts).</summary>
    public static async Task<string?> AenderungsTextAsync(VereinDbContext db, Boot? vorher, Boot nachher, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(nachher);
        async Task<string> EignerAsync(Boot b) => b.Fremdboot
            ? (b.FremdEigner.Length > 0 ? b.FremdEigner : Vereinsfremd)
            : b.Vereinsboot || b.EignerId is null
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
        Feld("Bootstyp", BootsartText(vorher.Art), BootsartText(nachher.Art));
        Feld("Gewicht", vorher.GewichtKg?.ToString(De) ?? "", nachher.GewichtKg?.ToString(De) ?? "");
        Feld("Kennzeichen", vorher.Kennzeichen, nachher.Kennzeichen);
        Feld("Liegeort", vorher.Liegeort, nachher.Liegeort);
        Feld("AIS", vorher.Ais ? "ja" : "nein", nachher.Ais ? "ja" : "nein");
        Feld("Position im Verein", TrackingText(vorher.AisTracking), TrackingText(nachher.AisTracking));
        Feld("ENI", vorher.Eni, nachher.Eni);
        Feld("MMSI", vorher.Mmsi, nachher.Mmsi);
        Feld("Rufzeichen", vorher.Rufzeichen, nachher.Rufzeichen);
        Feld("ATIS", vorher.Atis, nachher.Atis);
        Feld("Segelnummer", vorher.Segelnummer, nachher.Segelnummer);
        Feld("Baujahr", vorher.Baujahr?.ToString(De) ?? "", nachher.Baujahr?.ToString(De) ?? "");
        Feld("Werft", vorher.Werft, nachher.Werft);
        Feld("Masthöhe", vorher.Masthoehe is { } m1 ? M(m1) : "", nachher.Masthoehe is { } m2 ? M(m2) : "");
        Feld("Yardstick", Yardstick(vorher), Yardstick(nachher));
        Feld("Ein-/Aussteigen", BordText(vorher.Bord), BordText(nachher.Bord));
        Feld("Reservierbar", vorher.Reservierbar ? "ja" : "nein", nachher.Reservierbar ? "ja" : "nein");
        Feld("Gasanlage", vorher.Gasanlage ? "ja" : "nein", nachher.Gasanlage ? "ja" : "nein");
        Feld("Gasprüfung bis", vorher.GaspruefungBis?.ToString("dd.MM.yyyy", De) ?? "", nachher.GaspruefungBis?.ToString("dd.MM.yyyy", De) ?? "");
        if (vorher.Vereinsboot != nachher.Vereinsboot || vorher.EignerId != nachher.EignerId || vorher.FremdEigner != nachher.FremdEigner)
        {
            Feld("Eigner", await EignerAsync(vorher), await EignerAsync(nachher));
        }

        return teile.Count == 0 ? null : string.Join("; ", teile) + ".";
    }

    public static void Map(RouteGroupBuilder g)
    {
        g.MapGet("/{id:guid}", DetailAsync);
        g.MapGet("/zugeordnet", ZugeordnetAsync);
        g.MapGet("/{id:guid}/akte.pdf", AktePdfAsync);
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

        g.MapPost("/{id:guid}/logbuch", LogbuchAsync);
        g.MapPut("/{id:guid}/historie/{eid:guid}", LogbuchAendernAsync);
        g.MapPut("/{id:guid}/historie/{eid:guid}/oeffentlich", async (Guid id, Guid eid, SichtbarkeitRequest req, ClaimsPrincipal user,
            VereinDbContext db, Vereinszeit zeit, CancellationToken ct) =>
        {
            if (await ZugriffAsync(db, user, id, zeit.Heute, ct) is not { } z)
            {
                return Results.NotFound();
            }

            var ich = user.KontoId();
            var e = await db.BootEreignisse.FirstOrDefaultAsync(x => x.Id == eid && x.BootId == id && x.Art == BootEreignisArt.Logbuch && x.KontoId == ich, ct);
            if (e is null)
            {
                return Results.NotFound();
            }

            // Schadensmeldungen: bei Vereins- und Fremdbooten immer öffentlich, bei Privatbooten immer privat.
            e.Oeffentlich = e.SchadenId != null ? SchadenOeffentlich(z.Boot) : req.Oeffentlich;
            await db.SaveChangesAsync(ct);
            return Results.Ok(await HistorieAsync(db, user, z, ct));
        });

        // Anhang eines Logbucheintrags: öffentliche für alle Angemeldeten (sie stehen auch im Chat), private nur für den Verfasser.
        g.MapGet("/logbuch/{eid:guid}/anhang", async (Guid eid, ClaimsPrincipal user, VereinDbContext db, CancellationToken ct) =>
        {
            var ich = user.KontoId();
            var a = await (from e in db.BootEreignisse.AsNoTracking()
                           join x in db.BootAnhaenge.AsNoTracking() on e.Id equals x.EreignisId
                           where e.Id == eid && e.Art == BootEreignisArt.Logbuch && (e.Oeffentlich || e.KontoId == ich)
                           select x).FirstOrDefaultAsync(ct);
            return a is null ? Results.NotFound() : Results.File(a.Daten, a.MimeTyp, a.Dateiname.Length > 0 ? a.Dateiname : null);
        });

        // Löschen: Kommentare (eigene, oder alle mit boote.bearbeiten) und Logbucheinträge (eigene, öffentliche auch mit boote.bearbeiten).
        g.MapDelete("/{id:guid}/historie/{eid:guid}", async (Guid id, Guid eid, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
            CancellationToken ct) =>
        {
            if (await ZugriffAsync(db, user, id, zeit.Heute, ct) is not { } z)
            {
                return Results.NotFound();
            }

            var ich = user.KontoId();
            var e = await db.BootEreignisse.FirstOrDefaultAsync(x => x.Id == eid && x.BootId == id
                && (x.Art == BootEreignisArt.Notiz || (x.Art == BootEreignisArt.Logbuch && (x.Oeffentlich || x.KontoId == ich))), ct);
            if (e is null)
            {
                return Results.NotFound();
            }

            if (e.KontoId != ich && !z.Verwalten)
            {
                return Results.Forbid();
            }

            db.BootEreignisse.Remove(e);
            await db.SaveChangesAsync(ct);
            return Results.Ok(await HistorieAsync(db, user, z, ct));
        });

        // Bootsleute (Vereinsboot) trägt der Boote-Bearbeiter ein, Bootsverwalter (Privatboot) auch der Eigner – Prüfung im Handler.
        g.MapPost("/{id:guid}/bootsleute", BootsmannAnlegenAsync);
        g.MapPost("/{id:guid}/bootsleute/{bid:guid}/beenden", BootsmannBeendenAsync);
        g.MapPut("/{id:guid}/bootsleute/{bid:guid}/rolle", BootsmannRolleAsync);
        g.MapPost("/{id:guid}/schaeden", SchadenMeldenAsync);
        g.MapPut("/{id:guid}/schaeden/{sid:guid}/status", SchadenStatusAsync);
    }

    public static string BootsartText(Bootsart a) => a switch
    {
        Bootsart.SegelSchwert => "Segelboot mit einklappbarem Schwert",
        Bootsart.SegelKiel => "Segelboot mit Kiel",
        Bootsart.Katamaran => "Katamaran",
        Bootsart.Trimaran => "Trimaran",
        Bootsart.MotorGleiter => "Motorboot Gleiter",
        Bootsart.MotorVerdraenger => "Motorboot Verdränger",
        Bootsart.Hausboot => "Hausboot",
        _ => "sonstiges",
    };

    public static string BordText(BordModus m) => m switch
    {
        BordModus.NurVerwalter => "nur durch Verwalter",
        BordModus.Aus => "nicht angeboten",
        _ => "frei für alle",
    };

    public sealed record ZugeordnetesBoot(Guid Id, string Name, bool Fremdboot, bool AnBord, bool BordAus = false);

    /// <summary>
    /// Boote, für die ich Logbuch schreibe (Chat [B]): eigene Privatboote und laufende Zuordnungen (Verwalter, Miteigentümer, Bootsleute, Crew) sowie Boote, auf denen ich an Bord bin.
    /// Das zuletzt benutzte (eigener letzter Logbucheintrag) steht oben.
    /// </summary>
    private static async Task<IResult> ZugeordnetAsync(ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var ich = user.KontoId();
        var heute = zeit.Heute;
        var meine = db.Mitglieder.Where(m => m.KontoId == ich).Select(m => m.Id);
        var liste = await db.Boote.AsNoTracking()
            .Where(b => (!b.Vereinsboot && !b.Fremdboot && b.EignerId != null && meine.Contains(b.EignerId.Value))
                || db.Bootsleute.Any(bm => bm.BootId == b.Id && meine.Contains(bm.MitgliedId) && bm.Von <= heute && (bm.Bis == null || bm.Bis >= heute))
                || db.Mitfahrten.Any(f => f.BootId == b.Id && f.Aus == null && f.MitgliedId != null && meine.Contains(f.MitgliedId.Value)))
            .Select(b => new
            {
                b.Id, b.Name, b.Fremdboot, b.Bord,
                AnBord = db.Mitfahrten.Any(f => f.BootId == b.Id && f.Aus == null && f.MitgliedId != null && meine.Contains(f.MitgliedId.Value)),
                Zuletzt = db.BootEreignisse.Where(e => e.BootId == b.Id && e.KontoId == ich && e.Art == BootEreignisArt.Logbuch)
                    .Max(e => (DateTimeOffset?)e.Zeit),
            }).ToListAsync(ct);
        // An Bord zuerst, dann das zuletzt benutzte.
        return Results.Ok(liste.OrderByDescending(x => x.AnBord).ThenByDescending(x => x.Zuletzt ?? DateTimeOffset.MinValue)
            .ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).Select(x => new ZugeordnetesBoot(x.Id, x.Name, x.Fremdboot, x.AnBord, x.Bord == BordModus.Aus && !x.AnBord)));
    }

    internal static async Task<IResult> DetailAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        if (await ZugriffAsync(db, user, id, zeit.Heute, ct) is not { } z)
        {
            return Results.NotFound();
        }

        var boot = (await HafenModul.BootDtosAsync(db, db.Boote.Where(b => b.Id == id), zeit.Heute, ct))[0];
        var leute = await (from bm in db.Bootsleute.AsNoTracking()
                           join m in db.Mitglieder on bm.MitgliedId equals m.Id
                           join w in db.Mitglieder on bm.EinweiserId equals (Guid?)w.Id into ww
                           from w in ww.DefaultIfEmpty()
                           where bm.BootId == id
                           orderby bm.Bis == null descending, bm.Rolle, bm.Von descending
                           select new BootsmannDto(bm.Id, m.Id, m.Vorname + " " + m.Nachname, m.Telefon, m.Email, bm.Rolle, bm.Von, bm.Bis,
                               w == null ? "" : w.Vorname + " " + w.Nachname))
            .ToListAsync(ct);
        var schaeden = await (from s in db.Schaeden.AsNoTracking()
                              join k in db.Konten on s.GemeldetVon equals k.Id into kk
                              from k in kk.DefaultIfEmpty()
                              where s.BootId == id
                              orderby s.Status == SchadenStatus.Erledigt, s.GemeldetAm descending
                              select new SchadenDto(s.Id, s.Titel, s.Beschreibung, s.Status, k == null ? "" : k.Name, s.GemeldetAm, s.ErledigtAm, s.Version))
            .ToListAsync(ct);
        if (!z.Bearbeiten && !user.HatRecht(Rechte.BooteLesen))
        {
            leute = [.. leute.Select(l => l with { Telefon = "", Email = "" })];
        }
        var heute = zeit.Heute;
        return Results.Ok(new BootDetail(boot, leute, schaeden, z.Bearbeiten, z.Verwalten, z.Bootsleute, z.AnBord, z.Einweisen));
    }

    private static readonly Dictionary<BootEreignisArt, string> ArtText = new()
    {
        [BootEreignisArt.Aenderung] = "Änderung", [BootEreignisArt.Liegeplatz] = "Liegeplatz", [BootEreignisArt.Bootsleute] = "Bootsleute",
        [BootEreignisArt.Schaden] = "Schaden", [BootEreignisArt.Notiz] = "Kommentar", [BootEreignisArt.Versicherung] = "Haftpflicht",
        [BootEreignisArt.Logbuch] = "Logbuch", [BootEreignisArt.Bord] = "An Bord",
    };

    /// <summary>Bootsakte als PDF; <c>teile</c> = Komma-Liste aus stammdaten, beschreibung, historie, bilder, haftpflicht (leer = alle).</summary>
    private static async Task<IResult> AktePdfAsync(Guid id, string? teile, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        Microsoft.Extensions.Options.IOptions<AppOptions> o, CancellationToken ct)
    {
        if (await ZugriffAsync(db, user, id, zeit.Heute, ct) is not { } z)
        {
            return Results.NotFound();
        }

        var gewaehlt = (teile ?? "stammdaten,beschreibung,historie,bilder,haftpflicht").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        DateTime Lokal(DateTimeOffset t) => TimeZoneInfo.ConvertTime(t, zeit.Zone).DateTime;
        string Tag(DateOnly d) => d.ToString("dd.MM.yyyy", De);
        string M(decimal d) => d.ToString("0.##", De) + " m";
        var b = (await HafenModul.BootDtosAsync(db, db.Boote.Where(x => x.Id == id), zeit.Heute, ct))[0];

        List<Dokumente.BootAktePdf.Feld>? stammdaten = null;
        if (gewaehlt.Contains("stammdaten"))
        {
            var k = b.Kennung;
            stammdaten = [new("Name", b.Name), new("Typ", b.Typ.Length > 0 ? b.Typ : "–"),
                new("Bootstyp", BootsartText(b.Art) + (b.Kiel ? " (sollte nicht trockenfallen)" : "")),
                new("Maße", $"{M(b.Laenge)} × {M(b.Breite)}, Tiefgang {M(b.Tiefgang)}"),
                new("Gewicht", b.GewichtKg is { } g ? $"{g.ToString("N0", De)} kg" : "–"), new("Kennzeichen", b.Kennzeichen.Length > 0 ? b.Kennzeichen : "–"),
                new(b.Fremdboot ? "Eigner / Vercharterer" : "Eigner", b.Vereinsboot ? Verein : b.Eigner)];
            if (b.Bootsleute is { Count: > 0 } leute)
            {
                stammdaten.Add(new(b.Fremdboot ? "Crew" : b.Vereinsboot ? "Bootsleute" : "Bootsverwalter", string.Join(", ", leute)));
            }

            stammdaten.Add(new("Platz", b.Plaetze.Count > 0 ? string.Join(", ", b.Plaetze) : b.Liegeort.Length > 0 ? b.Liegeort : "kein Vereinsplatz"));
            if (b.Plaetze.Count > 0 && b.Liegeort.Length > 0)
            {
                stammdaten.Add(new("Liegeort", b.Liegeort));
            }

            stammdaten.Add(new("AIS", b.Ais ? "vorhanden" : "nicht vorhanden"));
            stammdaten.Add(new("Position im Verein", TrackingText(b.AisTracking)));
            if (k is not null)
            {
                void Wenn(string name, string? wert)
                {
                    if (!string.IsNullOrEmpty(wert))
                    {
                        stammdaten.Add(new(name, wert));
                    }
                }

                Wenn("Segelnummer", k.Segelnummer);
                Wenn("ENI", k.Eni);
                Wenn("MMSI", k.Mmsi);
                Wenn("Rufzeichen", k.Rufzeichen);
                Wenn("ATIS", k.Atis);
                Wenn("Baujahr", k.Baujahr?.ToString(De));
                Wenn("Werft", k.Werft);
                Wenn("Masthöhe", k.Masthoehe is { } mh ? $"{M(mh)} über Wasser" : null);
                Wenn("Yardstick", k.Yardstick is { } ys ? (string.IsNullOrEmpty(k.YardstickQuelle) ? ys.ToString(De) : $"{ys} ({k.YardstickQuelle})") : null);
                stammdaten.Add(new("Gasanlage", k.Gasanlage ? "ja" : "nein"));
                if (k.Gasanlage)
                {
                    stammdaten.Add(new("Gasprüfung", k.GaspruefungBis is { } gb ? $"gültig bis {Tag(gb)}{(gb < zeit.Heute ? " – fällig" : "")}" : "–"));
                }
            }

            if (b.OffeneSchaeden > 0)
            {
                stammdaten.Add(new("Offene Schäden", b.OffeneSchaeden.ToString(De)));
            }
        }

        List<Dokumente.BootAktePdf.HistorieEintrag>? historie = null;
        if (gewaehlt.Contains("historie"))
        {
            historie = [.. (await HistorieAsync(db, user, z, ct)).Select(h => new Dokumente.BootAktePdf.HistorieEintrag(Lokal(h.Zeit),
                ArtText.GetValueOrDefault(h.Art, h.Art.ToString()) + (h.Art == BootEreignisArt.Logbuch && !h.Oeffentlich ? " (privat)" : ""),
                string.Join(" ", new[]
                {
                    h.Text, h.Anhang is null ? "" : "[Anhang]",
                    h.AufnahmeZeit is { } az ? $"· Aufnahme {Lokal(az).ToString("dd.MM.yyyy HH:mm", De)}" : "",
                    h.Breite is { } pb && h.Laenge is { } pl ? $"· Position {PositionText(pb, pl)}" : "",
                }.Where(t => t.Length > 0)), h.Eigener ? "" : h.Autor))];
        }

        List<Dokumente.BootAktePdf.BildEintrag>? bilder = null;
        if (gewaehlt.Contains("bilder"))
        {
            bilder = await db.Bilder.AsNoTracking().Where(x => x.ObjektTyp == Bild.Boot && x.ObjektId == id)
                .OrderByDescending(x => x.Hauptbild).ThenBy(x => x.HochgeladenAm)
                .Select(x => new Dokumente.BootAktePdf.BildEintrag(x.Daten, x.Unterschrift)).ToListAsync(ct);
        }

        Dokumente.BootAktePdf.Haftpflicht? haftpflicht = null;
        byte[]? anhang = null;
        if (gewaehlt.Contains("haftpflicht") && await Boote.Haftpflicht.ZugriffAsync(db, user, id, zeit.Heute, ct) is not null)
        {
            var v = await db.BootVersicherungen.AsNoTracking().Where(x => x.BootId == id).OrderByDescending(x => x.HochgeladenAm).FirstOrDefaultAsync(ct);
            var stand = Boote.Haftpflicht.StandVon(v, zeit.Heute) switch
            {
                Boote.Haftpflicht.Stand.Keine => "kein Nachweis",
                Boote.Haftpflicht.Stand.Offen => "wartet auf Prüfung",
                Boote.Haftpflicht.Stand.Abgelehnt => "abgelehnt",
                Boote.Haftpflicht.Stand.Abgelaufen => "abgelaufen",
                _ => "verifiziert",
            };
            var angaben = new List<Dokumente.BootAktePdf.Feld>();
            if (v is not null)
            {
                angaben.Add(new("Versicherer", v.Versicherer.Length > 0 ? v.Versicherer : "–"));
                angaben.Add(new("Policennummer", v.Policennummer.Length > 0 ? v.Policennummer : "–"));
                angaben.Add(new("Gültig bis", v.GueltigBis is { } gb ? Tag(gb) + (v.Status == VersicherungStatus.Verifiziert ? "" : " (laut Eigner)") : "–"));
                angaben.Add(new("Hochgeladen", Lokal(v.HochgeladenAm).ToString("dd.MM.yyyy", De)));
                if (v.GeprueftAm is { } am)
                {
                    var pruefer = v.GeprueftVon is { } pv ? await db.Konten.Where(x => x.Id == pv).Select(x => x.Name).FirstOrDefaultAsync(ct) : null;
                    angaben.Add(new("Geprüft", $"{Lokal(am).ToString("dd.MM.yyyy", De)}{(pruefer is null ? "" : $" von {pruefer}")}"
                        + (v.Bemerkung.Length > 0 ? $" – {v.Bemerkung}" : "")));
                }
            }

            var istPdf = v?.Datei is not null && v.MimeTyp == "application/pdf";
            anhang = istPdf ? v!.Datei : null;
            haftpflicht = new(stand, angaben, v?.Datei is not null && !istPdf ? v.Datei : null, istPdf);
        }

        // Beschreibung und Anhänge: wer die Akte erzeugen darf, sieht das Boot – also alles (auch Nicht-Öffentliches).
        Dokumente.BootAktePdf.Beschreibung? beschreibung = null;
        if (gewaehlt.Contains("beschreibung"))
        {
            var bildDaten = await db.BootDateien.AsNoTracking().Where(d => d.BootId == id && d.Art == BootDateiArt.Bild)
                .ToDictionaryAsync(d => d.Id, d => d.Daten, ct);
            var anhaenge = await db.BootDateien.AsNoTracking().Where(d => d.BootId == id && d.Art == BootDateiArt.Anhang).OrderBy(d => d.Dateiname)
                .Select(d => new Dokumente.BootAktePdf.AnhangEintrag(d.Dateiname, d.Groesse, d.Oeffentlich)).ToListAsync(ct);
            beschreibung = new(Dokumente.HtmlBloecke.Lesen(z.Boot.Beschreibung, i => bildDaten.GetValueOrDefault(i)), z.Boot.BeschreibungOeffentlich, anhaenge);
        }

        var pdf = Dokumente.BootAktePdf.Erzeugen(new(b.Name, stammdaten, historie, bilder, haftpflicht, beschreibung), Lokal(zeit.Jetzt), o.Value.Verein);
        if (anhang is not null)
        {
            try
            {
                pdf = Dokumente.BootAktePdf.Anhaengen(pdf, anhang);
            }
            catch (Exception e) when (e is IOException or InvalidOperationException or ArgumentException or DllNotFoundException)
            {
                // Akte ohne Anhang ausliefern; die Police lässt sich auf der Bootsseite einzeln öffnen.
            }
        }

        return Results.File(pdf, "application/pdf", $"Bootsakte {b.Name}.pdf");
    }

    /// <summary>Logbucheintrag mit optionalem Foto/PDF; ohne Angabe gilt die Kontoeinstellung „Logbuch privat“.</summary>
    private static async Task<IResult> LogbuchAsync(Guid id, LogbuchRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        CancellationToken ct)
    {
        if (await ZugriffAsync(db, user, id, zeit.Heute, ct) is not { } z)
        {
            return Results.NotFound();
        }

        // Id vom Gerät (Warteschlange ohne Netz): ein nachgesendeter Eintrag, der schon angekommen ist, wird nicht doppelt angelegt.
        if (req.Id is { } eid && eid != Guid.Empty && await db.BootEreignisse.AnyAsync(x => x.Id == eid, ct))
        {
            var meiner = await db.BootEreignisse.AnyAsync(x => x.Id == eid && x.BootId == id && x.KontoId == user.KontoId(), ct);
            return meiner ? Results.Ok(await HistorieAsync(db, user, z, ct)) : Results.Conflict();
        }

        var text = req.Text?.Trim() ?? "";
        byte[]? daten = null;
        if (!string.IsNullOrEmpty(req.Daten))
        {
            try
            {
                daten = Convert.FromBase64String(req.Daten);
            }
            catch (FormatException)
            {
                daten = [];
            }
        }

        var mime = daten is null ? null : BootVersicherung.Format(daten);
        if (daten is not null && (mime is null || daten.Length > BootAnhang.MaxBytes))
        {
            return Results.ValidationProblem(Fehler("daten", $"Anhang: Foto (JPEG, PNG, WebP) oder PDF mit höchstens {BootAnhang.MaxBytes / 1_000_000} MB."));
        }

        if (daten is not null)
        {
            var geprueft = Plattform.Upload.Pruefen(daten, mime!, (req.Dateiname ?? "Anhang").Trim());
            if (geprueft.Daten is null)
            {
                return Results.ValidationProblem(Fehler("daten", geprueft.Fehler!));
            }

            daten = geprueft.Daten;
        }

        if (text.Length > BootEreignis.MaxText || (text.Length == 0 && daten is null))
        {
            return Results.ValidationProblem(Fehler("text", $"Eintrag: Text (bis {BootEreignis.MaxText} Zeichen) oder ein Anhang."));
        }

        if (req.Breite is < -90 or > 90 || req.Laenge is < -180 or > 180 || (req.Breite is null) != (req.Laenge is null))
        {
            return Results.ValidationProblem(Fehler("breite", "Ungültige Position."));
        }

        if (ZeitFehler(req.Zeit, zeit.Jetzt) is { } zf)
        {
            return Results.ValidationProblem(Fehler("zeit", zf));
        }

        var ich = user.KontoId();
        if (daten is not null && await Plattform.Speicher.PruefenAsync(db, ich, daten.Length, "daten", ct) is { } voll)
        {
            return voll;
        }

        var oeffentlich = req.Oeffentlich ?? !await db.Konten.Where(k => k.Id == ich).Select(k => k.LogbuchPrivat).FirstOrDefaultAsync(ct);
        Guid? schadenId = null;
        if (req.Schaden)
        {
            // Schadensmeldung als Logbucheintrag: legt den Schaden an (Schadensmeldungen am Boot) und ist immer öffentlich.
            var titel = (req.SchadenTitel ?? "").Trim();
            if (titel.Length == 0)
            {
                titel = text.Split('\n', 2)[0].Trim();
            }

            if (titel.Length == 0)
            {
                return Results.ValidationProblem(Fehler("schadenTitel", "Bitte den Schaden kurz benennen."));
            }

            titel = titel.Length > Schaden.MaxTitel ? titel[..Schaden.MaxTitel] : titel;
            var s = new Schaden { BootId = id, Titel = titel, Beschreibung = text.Length > Schaden.MaxBeschreibung ? text[..Schaden.MaxBeschreibung] : text,
                Status = SchadenStatus.Offen, GemeldetVon = ich, GemeldetAm = zeit.Jetzt };
            db.Schaeden.Add(s);
            schadenId = s.Id;
            oeffentlich = SchadenOeffentlich(z.Boot);
        }

        var e = new BootEreignis { Id = req.Id is { } neu && neu != Guid.Empty ? neu : Guid.CreateVersion7(), BootId = id, Art = BootEreignisArt.Logbuch, KontoId = ich, Zeit = req.Zeit ?? zeit.Jetzt, Text = text, Oeffentlich = oeffentlich,
            AufnahmeZeit = req.AufnahmeZeit, Breite = req.Breite is { } br ? Math.Round(br, 6) : null, Laenge = req.Laenge is { } la ? Math.Round(la, 6) : null,
            SchadenId = schadenId, Eingetragen = req.Zeit is null ? null : zeit.Jetzt };
        db.BootEreignisse.Add(e);
        if (daten is not null)
        {
            var name = Path.GetFileName(req.Dateiname ?? "").Trim();
            db.BootAnhaenge.Add(new BootAnhang { EreignisId = e.Id, Daten = daten, MimeTyp = mime!, Dateiname = name.Length > 200 ? name[^200..] : name });
        }

        await db.SaveChangesAsync(ct);
        return Results.Ok(await HistorieAsync(db, user, z, ct));
    }

    /// <summary>Schadensmeldungen stehen bei Vereins- und Fremdbooten öffentlich im Logbuch (und Chat [L]), bei Privatbooten privat.</summary>
    private static bool SchadenOeffentlich(Boot boot) => boot.Vereinsboot || boot.Fremdboot;

    private static string Kuerzen(string s, int max) => s.Length > max ? s[..max] : s;

    /// <summary>Zeitpunkt eines Logbucheintrags: nicht in der Zukunft (5 Minuten Spiel für Uhren), nicht vor 1950.</summary>
    private static string? ZeitFehler(DateTimeOffset? t, DateTimeOffset jetzt) =>
        t is { } x && (x > jetzt.AddMinutes(5) || x.Year < 1950) ? "Der Zeitpunkt darf nicht in der Zukunft liegen." : null;

    /// <summary>Eigener Logbucheintrag nachträglich ändern: Text und Zeitpunkt. Die ursprüngliche Eintragszeit bleibt erhalten.</summary>
    private static async Task<IResult> LogbuchAendernAsync(Guid id, Guid eid, LogbuchAendernRequest req, ClaimsPrincipal user, VereinDbContext db,
        Vereinszeit zeit, CancellationToken ct)
    {
        if (await ZugriffAsync(db, user, id, zeit.Heute, ct) is not { } z)
        {
            return Results.NotFound();
        }

        var ich = user.KontoId();
        var e = await db.BootEreignisse.FirstOrDefaultAsync(x => x.Id == eid && x.BootId == id && x.Art == BootEreignisArt.Logbuch && x.KontoId == ich, ct);
        if (e is null)
        {
            return Results.NotFound();
        }

        var text = req.Text?.Trim() ?? "";
        var anhang = await db.BootAnhaenge.AnyAsync(a => a.EreignisId == eid, ct);
        if (text.Length > BootEreignis.MaxText || (text.Length == 0 && !anhang))
        {
            return Results.ValidationProblem(Fehler("text", $"Eintrag: Text (bis {BootEreignis.MaxText} Zeichen)."));
        }

        if (ZeitFehler(req.Zeit, zeit.Jetzt) is { } zf)
        {
            return Results.ValidationProblem(Fehler("zeit", zf));
        }

        var neueZeit = req.Zeit ?? e.Zeit;
        if (text == e.Text && neueZeit == e.Zeit)
        {
            return Results.Ok(await HistorieAsync(db, user, z, ct));
        }

        if (neueZeit != e.Zeit)
        {
            e.Eingetragen ??= e.Zeit;
            e.Zeit = neueZeit;
        }

        e.Text = text;
        e.Bearbeitet = zeit.Jetzt;
        await db.SaveChangesAsync(ct);
        return Results.Ok(await HistorieAsync(db, user, z, ct));
    }

    /// <summary>53,5402 / 8,5763 → „53°32,41′ N 8°34,58′ E“ (nautische Schreibweise).</summary>
    internal static string PositionText(double breite, double laenge)
    {
        static string Teil(double w, string plus, string minus)
        {
            var a = Math.Abs(w);
            var g = Math.Floor(a);
            return $"{g:0}°{((a - g) * 60).ToString("0.00", De)}′ {(w >= 0 ? plus : minus)}";
        }

        return $"{Teil(breite, "N", "S")} {Teil(laenge, "E", "W")}";
    }

    private static async Task<List<HistorieZeile>> HistorieAsync(VereinDbContext db, ClaimsPrincipal user, Zugriff z, CancellationToken ct)
    {
        var ich = user.KontoId();
        // Private Logbucheinträge sieht nur der Verfasser.
        var zeilen = await (from e in db.BootEreignisse.AsNoTracking()
                            join k in db.Konten on e.KontoId equals k.Id into kk
                            from k in kk.DefaultIfEmpty()
                            join a in db.BootAnhaenge on e.Id equals a.EreignisId into aa
                            from a in aa.DefaultIfEmpty()
                            where e.BootId == z.Boot.Id && (e.Art != BootEreignisArt.Logbuch || e.Oeffentlich || e.KontoId == ich)
                            orderby e.Zeit descending, e.Id descending
                            select new { e, Name = k == null ? "" : k.Name, Anhang = a == null ? null : a.MimeTyp }).ToListAsync(ct);
        return zeilen.Select(x =>
        {
            var eigener = x.e.KontoId == ich && x.e.KontoId != null;
            var loeschen = x.e.Art switch
            {
                BootEreignisArt.Notiz => eigener || z.Verwalten,
                BootEreignisArt.Logbuch => x.e.SchadenId == null && (eigener || (z.Verwalten && x.e.Oeffentlich)),
                _ => false,
            };
            return new HistorieZeile(x.e.Id, x.e.Zeit, x.e.Art, x.e.Text, eigener ? "Du" : x.Name, eigener, loeschen, x.e.SchadenId,
                x.e.Art == BootEreignisArt.Logbuch && x.e.Oeffentlich, x.Anhang, x.e.AufnahmeZeit, x.e.Breite, x.e.Laenge, x.e.Eingetragen, x.e.Bearbeitet);
        }).ToList();
    }

    private static async Task<IResult> BootsmannAnlegenAsync(Guid id, BootsmannRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        CancellationToken ct)
    {
        if (await ZugriffAsync(db, user, id, zeit.Heute, ct) is not { } z)
        {
            return Results.NotFound();
        }

        if (!z.Bootsleute && !(req.Rolle == BootsmannRolle.Eingewiesen && z.Einweisen))
        {
            return Results.Forbid();
        }

        var boot = z.Boot;
        // Vereinsboote haben Bootsmann/Stellvertretung, private Boote Bootsverwalter oder Miteigentümer, Fremdboote Crew (Verwalter).
        if (RolleFehler(boot, req.Rolle) is { } rf)
        {
            return Results.ValidationProblem(Fehler("rolle", rf));
        }

        var m = await db.Mitglieder.AsNoTracking()
            .FirstOrDefaultAsync(x => (req.MitgliedId != null && x.Id == req.MitgliedId) || (req.KontoId != null && x.KontoId == req.KontoId), ct);
        if (m is null)
        {
            return Results.ValidationProblem(Fehler("mitgliedId", "Bitte ein Mitglied wählen."));
        }

        if (m.Id == boot.EignerId)
        {
            return Results.ValidationProblem(Fehler("mitgliedId", "Der Eigner hat ohnehin alle Rechte am Boot."));
        }

        var von = req.Von ?? zeit.Heute;
        if (await db.Bootsleute.AnyAsync(bm => bm.BootId == id && bm.MitgliedId == m.Id && (bm.Bis == null || bm.Bis >= von), ct))
        {
            return Results.Problem($"{m.Vorname} {m.Nachname} ist für dieses Boot schon eingetragen.", statusCode: StatusCodes.Status409Conflict);
        }

        var name = $"{m.Vorname} {m.Nachname}";
        if (req.Rolle == BootsmannRolle.Eingewiesen)
        {
            // Einweisung: Einweiser (Standard: ich) und Tag der Einweisung festhalten.
            var einweiserKonto = req.EinweiserKontoId ?? user.KontoId();
            var w = await db.Mitglieder.AsNoTracking().FirstOrDefaultAsync(x => x.KontoId == einweiserKonto, ct);
            if (w is null)
            {
                return Results.ValidationProblem(Fehler("einweiserKontoId", "Bitte angeben, wer eingewiesen hat."));
            }

            if (von > zeit.Heute)
            {
                return Results.ValidationProblem(Fehler("von", "Die Einweisung kann nicht in der Zukunft liegen."));
            }

            db.Bootsleute.Add(new Bootsmann { BootId = id, MitgliedId = m.Id, Rolle = req.Rolle, Von = von, EinweiserId = w.Id });
            var text = $"Eingewiesen: {name} am {Historie.Tag(von)} durch {w.Vorname} {w.Nachname}.";
            Eintragen(db, id, BootEreignisArt.Bootsleute, text, user.KontoId(), zeit.Jetzt);
            Historie.Eintragen(db, m.Id, von, EreignisArt.Liegeplatz, $"In das Vereinsboot „{boot.Name}“ eingewiesen durch {w.Vorname} {w.Nachname}.",
                user.KontoId(), zeit.Jetzt);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        }

        db.Bootsleute.Add(new Bootsmann { BootId = id, MitgliedId = m.Id, Rolle = req.Rolle, Von = von });
        var rolle = RolleText(req.Rolle);
        var art = boot.Vereinsboot ? "das Vereinsboot" : "das Boot";
        Eintragen(db, id, BootEreignisArt.Bootsleute, $"{rolle}: {name} ab {Historie.Tag(von)}.", user.KontoId(), zeit.Jetzt);
        Historie.Eintragen(db, m.Id, von, EreignisArt.Liegeplatz, $"{rolle} für {art} „{boot.Name}“ ab {Historie.Tag(von)}.", user.KontoId(), zeit.Jetzt);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static string? RolleFehler(Boot boot, BootsmannRolle rolle) =>
        boot.Vereinsboot ? (rolle is BootsmannRolle.Bootsmann or BootsmannRolle.Stellvertreter or BootsmannRolle.Eingewiesen ? null
            : "Für Vereinsboote: Bootsmann, Stellvertretung oder Eingewiesen.")
        : boot.Fremdboot ? (rolle == BootsmannRolle.Verwalter ? null : "Vereinsfremde Boote haben eine Crew.")
        : rolle is BootsmannRolle.Verwalter or BootsmannRolle.Miteigentuemer ? null : "Für private Boote gibt es Bootsverwalter und Miteigentümer.";

    public sealed record RolleRequest(BootsmannRolle Rolle);

    /// <summary>Rolle einer laufenden Zuordnung ändern, z. B. Bootsverwalter zum Miteigentümer machen.</summary>
    private static async Task<IResult> BootsmannRolleAsync(Guid id, Guid bid, RolleRequest req, ClaimsPrincipal user, VereinDbContext db,
        Vereinszeit zeit, CancellationToken ct)
    {
        if (await ZugriffAsync(db, user, id, zeit.Heute, ct) is not { } z)
        {
            return Results.NotFound();
        }

        if (!z.Bootsleute)
        {
            return Results.Forbid();
        }

        if (RolleFehler(z.Boot, req.Rolle) is { } rf)
        {
            return Results.ValidationProblem(Fehler("rolle", rf));
        }

        var bm = await db.Bootsleute.FirstOrDefaultAsync(x => x.Id == bid && x.BootId == id && (x.Bis == null || x.Bis >= zeit.Heute), ct);
        if (bm is null)
        {
            return Results.NotFound();
        }

        if (bm.Rolle == req.Rolle)
        {
            return Results.NoContent();
        }

        var name = await db.Mitglieder.Where(m => m.Id == bm.MitgliedId).Select(m => m.Vorname + " " + m.Nachname).FirstAsync(ct);
        var text = $"{name}: {RolleText(bm.Rolle)} → {RolleText(req.Rolle)} ({Historie.Tag(zeit.Heute)}).";
        bm.Rolle = req.Rolle;
        Eintragen(db, id, BootEreignisArt.Bootsleute, text, user.KontoId(), zeit.Jetzt);
        Historie.Eintragen(db, bm.MitgliedId, zeit.Heute, EreignisArt.Liegeplatz, $"Boot „{z.Boot.Name}“: {RolleText(req.Rolle)} ab {Historie.Tag(zeit.Heute)}.",
            user.KontoId(), zeit.Jetzt);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> BootsmannBeendenAsync(Guid id, Guid bid, BeendenRequest req, ClaimsPrincipal user, VereinDbContext db,
        Vereinszeit zeit, CancellationToken ct)
    {
        if (await ZugriffAsync(db, user, id, zeit.Heute, ct) is not { } z)
        {
            return Results.NotFound();
        }

        var bm = await db.Bootsleute.FirstOrDefaultAsync(x => x.Id == bid && x.BootId == id, ct);
        if (bm is null)
        {
            return Results.NotFound();
        }

        if (!z.Bootsleute && !(bm.Rolle == BootsmannRolle.Eingewiesen && z.Einweisen))
        {
            return Results.Forbid();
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
        var rolle = RolleText(bm.Rolle);
        Eintragen(db, id, BootEreignisArt.Bootsleute, $"{rolle}: {info.Name} bis {Historie.Tag(bis)} beendet.", user.KontoId(), zeit.Jetzt);
        Historie.Eintragen(db, bm.MitgliedId, bis, EreignisArt.Liegeplatz,
            $"{rolle} für {(z.Boot.Vereinsboot ? "das Vereinsboot" : "das Boot")} „{info.Boot}“ zum {Historie.Tag(bis)} beendet.",
            user.KontoId(), zeit.Jetzt);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    // Melden darf jeder, der das Boot sieht, bei Vereinsbooten jedes Mitglied; den Status ändern Bootsleute und Hafen-Bearbeiter.
    private static async Task<IResult> SchadenMeldenAsync(Guid id, SchadenRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        CancellationToken ct)
    {
        var boot = (await ZugriffAsync(db, user, id, zeit.Heute, ct))?.Boot
            ?? await db.Boote.FirstOrDefaultAsync(b => b.Id == id && b.Vereinsboot, ct);
        if (boot is null)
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
        // Jede Schadensmeldung ist ein Logbucheintrag des Meldenden (bei Privatbooten privat).
        db.BootEreignisse.Add(new BootEreignis
        {
            BootId = id, Art = BootEreignisArt.Logbuch, KontoId = user.KontoId(), Zeit = zeit.Jetzt, Oeffentlich = SchadenOeffentlich(boot), SchadenId = s.Id,
            Text = Kuerzen(titel + (beschreibung.Length > 0 ? $"\n{beschreibung}" : ""), BootEreignis.MaxText),
        });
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
