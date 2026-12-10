using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Auth;
using Verein.Api.Mitglieder;
using Verein.Api.Modulsystem;
using Verein.Core.Mitglieder;
using Verein.Core.Plattform;
using Verein.Core.Schluessel;
using Verein.Data;

namespace Verein.Api.Schluessel;

/// <summary>
/// Schlüsselverwaltung: Tore (Haupttor, Steganlage, Clubhaus …) und Schließmittel – Schlüssel und programmierbare Chips mit
/// Nummer. Ein Schließmittel öffnet ein oder mehrere Tore (Kombischlüssel; Chips lassen sich umprogrammieren) und wird an
/// Mitglieder ausgegeben; wer welches Tor öffnen darf, ergibt sich daraus. Sehen dürfen alles Inhaber von
/// <c>schluessel.lesen</c>, ändern <c>schluessel.bearbeiten</c>; jedes Mitglied sieht seine eigenen Schlüssel. Ausgabe,
/// Rückgabe und Umprogrammieren stehen in der Mitgliederhistorie.
/// </summary>
public sealed class SchluesselModul : IVereinModul
{
    public string Key => "schluessel";

    public string Name => "Schlüssel & Tore";

    public sealed record TorDto(Guid Id, string Name, string Beschreibung, bool Aktiv, int Reihenfolge, int Zugang, int Schliessmittel);

    public sealed record TorRequest(string? Name, string? Beschreibung, bool? Aktiv, int? Reihenfolge);

    public sealed record TorKurz(Guid Id, string Name);

    /// <summary>Eine Ausgabe. <c>Ausgetreten</c>: Mitglied hat den Verein verlassen (Schlüssel zurückholen).</summary>
    public sealed record AusgabeDto(
        Guid Id, Guid MitgliedId, string Name, int Mitgliedsnummer, DateOnly Von, DateOnly? Bis, string Bemerkung, bool Aktiv, bool Ausgetreten);

    /// <summary>Ein Schließmittel mit seinen Toren und – falls ausgegeben – der laufenden bzw. nächsten Ausgabe.</summary>
    public sealed record SchliessmittelDto(
        Guid Id, string Nummer, SchliessmittelArt Art, string Bezeichnung, string Bemerkung, SchliessmittelStatus Status,
        IReadOnlyList<TorKurz> Tore, AusgabeDto? Inhaber);

    public sealed record SchliessmittelDetail(SchliessmittelDto Schliessmittel, IReadOnlyList<AusgabeDto> Ausgaben);

    public sealed record SchliessmittelRequest(
        string? Nummer, SchliessmittelArt Art, string? Bezeichnung, string? Bemerkung, SchliessmittelStatus? Status, IReadOnlyList<Guid>? TorIds);

    /// <summary>Wer ein Tor öffnen kann: je ausgegebenem Schließmittel eine Zeile.</summary>
    public sealed record ZugangDto(Guid SchliessmittelId, string Nummer, SchliessmittelArt Art, string Bezeichnung, AusgabeDto Ausgabe);

    public sealed record TorDetail(TorDto Tor, IReadOnlyList<ZugangDto> Zugaenge, IReadOnlyList<SchliessmittelDto> ImBestand);

    /// <summary>Schließmittel eines Mitglieds (aktuell und künftig), frühere Ausgaben und die Tore, die es heute öffnen kann.</summary>
    public sealed record MitgliedSchluessel(
        IReadOnlyList<SchliessmittelDto> Schliessmittel, IReadOnlyList<FruehereAusgabe> Frueher, IReadOnlyList<TorKurz> Zugang);

    public sealed record FruehereAusgabe(Guid SchliessmittelId, string Nummer, SchliessmittelArt Art, DateOnly Von, DateOnly? Bis);

    public sealed record AusgebenRequest(Guid MitgliedId, DateOnly? Von, DateOnly? Bis, string? Bemerkung);

    public sealed record AusgabeRequest(DateOnly Von, DateOnly? Bis, string? Bemerkung);

    public sealed record RueckgabeRequest(DateOnly? Bis);

    public void MapEndpoints(RouteGroupBuilder group)
    {
        ArgumentNullException.ThrowIfNull(group);
        group.MapGet("/tore", ToreAsync).RequireRecht(Rechte.SchluesselLesen);
        group.MapGet("/tore/{id:guid}", TorAsync).RequireRecht(Rechte.SchluesselLesen);
        group.MapPost("/tore", (TorRequest req, VereinDbContext db, Vereinszeit zeit, CancellationToken ct) => TorSpeichernAsync(null, req, db, zeit, ct))
            .RequireRecht(Rechte.SchluesselBearbeiten);
        group.MapPut("/tore/{id:guid}", (Guid id, TorRequest req, VereinDbContext db, Vereinszeit zeit, CancellationToken ct) =>
            TorSpeichernAsync(id, req, db, zeit, ct)).RequireRecht(Rechte.SchluesselBearbeiten);
        group.MapDelete("/tore/{id:guid}", TorLoeschenAsync).RequireRecht(Rechte.SchluesselBearbeiten);

        group.MapGet("/bestand", BestandAsync).RequireRecht(Rechte.SchluesselLesen);
        group.MapGet("/bestand/{id:guid}", SchliessmittelAsync).RequireRecht(Rechte.SchluesselLesen);
        group.MapPost("/bestand", (SchliessmittelRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct) =>
            SchliessmittelSpeichernAsync(null, req, user, db, zeit, ct)).RequireRecht(Rechte.SchluesselBearbeiten);
        group.MapPut("/bestand/{id:guid}", (Guid id, SchliessmittelRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
            CancellationToken ct) => SchliessmittelSpeichernAsync(id, req, user, db, zeit, ct)).RequireRecht(Rechte.SchluesselBearbeiten);
        group.MapDelete("/bestand/{id:guid}", SchliessmittelLoeschenAsync).RequireRecht(Rechte.SchluesselBearbeiten);
        group.MapPost("/bestand/{id:guid}/ausgeben", AusgebenAsync).RequireRecht(Rechte.SchluesselBearbeiten);

        group.MapPut("/ausgaben/{id:guid}", AusgabeAendernAsync).RequireRecht(Rechte.SchluesselBearbeiten);
        group.MapPost("/ausgaben/{id:guid}/zurueck", ZuruecknehmenAsync).RequireRecht(Rechte.SchluesselBearbeiten);
        group.MapDelete("/ausgaben/{id:guid}", AusgabeLoeschenAsync).RequireRecht(Rechte.SchluesselBearbeiten);

        group.MapGet("/ich", async (ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct) =>
        {
            var kontoId = user.KontoId();
            var id = await db.Mitglieder.Where(m => m.KontoId == kontoId).Select(m => (Guid?)m.Id).FirstOrDefaultAsync(ct);
            return id is null ? Results.NotFound() : Results.Ok(await FuerMitgliedAsync(db, id.Value, zeit.Heute, ct));
        });
        group.MapGet("/mitglied/{id:guid}", async (Guid id, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct) =>
        {
            if (!user.HatRecht(Rechte.SchluesselLesen) && !await db.Mitglieder.AnyAsync(m => m.Id == id && m.KontoId == user.KontoId(), ct))
            {
                return Results.NotFound();
            }

            return Results.Ok(await FuerMitgliedAsync(db, id, zeit.Heute, ct));
        });
    }

    private static Dictionary<string, string[]> Fehler(string feld, string text) => new() { [feld] = [text] };

    private static IResult Ungueltig(string feld, string text) => Results.ValidationProblem(Fehler(feld, text));

    internal static string Bezeichnen(SchliessmittelArt art, string nummer) =>
        $"{(art == SchliessmittelArt.Chip ? "Chip" : "Schlüssel")} {(nummer.Length > 0 ? nummer : "ohne Nr.")}";

    private static string Liste(IEnumerable<string> namen) => string.Join(", ", namen) is { Length: > 0 } s ? s : "kein Tor";

    // ---------- Laden ----------

    private sealed record AusgabeMitSchliessmittel(Guid SchliessmittelId, AusgabeDto Ausgabe);

    private static IQueryable<AusgabeMitSchliessmittel> Ausgaben(VereinDbContext db, IQueryable<SchluesselAusgabe> q, DateOnly heute) =>
        from a in q.AsNoTracking()
        join m in db.Mitglieder on a.MitgliedId equals m.Id
        select new AusgabeMitSchliessmittel(a.SchliessmittelId, new AusgabeDto(a.Id, m.Id, m.Vorname + " " + m.Nachname, m.Mitgliedsnummer, a.Von, a.Bis,
            a.Bemerkung, a.Von <= heute && (a.Bis == null || a.Bis >= heute), m.Austritt != null && m.Austritt < heute));

    /// <summary>Laufende und künftige Ausgaben, je Schließmittel höchstens eine (die früheste).</summary>
    private static async Task<Dictionary<Guid, AusgabeDto>> InhaberAsync(VereinDbContext db, IReadOnlyCollection<Guid> ids, DateOnly heute,
        CancellationToken ct)
    {
        var liste = await Ausgaben(db, db.SchluesselAusgaben.Where(a => ids.Contains(a.SchliessmittelId) && (a.Bis == null || a.Bis >= heute)), heute)
            .ToListAsync(ct);
        return liste.GroupBy(x => x.SchliessmittelId).ToDictionary(g => g.Key, g => g.OrderBy(x => x.Ausgabe.Von).First().Ausgabe);
    }

    private static async Task<Dictionary<Guid, List<TorKurz>>> ToreJeAsync(VereinDbContext db, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var liste = await (from st in db.SchliessmittelTore.AsNoTracking()
                           join t in db.Tore on st.TorId equals t.Id
                           where ids.Contains(st.SchliessmittelId)
                           orderby t.Reihenfolge, t.Name
                           select new { st.SchliessmittelId, t.Id, t.Name }).ToListAsync(ct);
        return liste.GroupBy(x => x.SchliessmittelId).ToDictionary(g => g.Key, g => g.Select(x => new TorKurz(x.Id, x.Name)).ToList());
    }

    private static async Task<List<SchliessmittelDto>> DtosAsync(VereinDbContext db, IQueryable<Schliessmittel> q, DateOnly heute, CancellationToken ct)
    {
        var liste = await q.AsNoTracking().ToListAsync(ct);
        var ids = liste.Select(s => s.Id).ToList();
        var tore = await ToreJeAsync(db, ids, ct);
        var inhaber = await InhaberAsync(db, ids, heute, ct);
        return [.. liste.Select(s => new SchliessmittelDto(s.Id, s.Nummer, s.Art, s.Bezeichnung, s.Bemerkung, s.Status,
                tore.GetValueOrDefault(s.Id) ?? [], inhaber.GetValueOrDefault(s.Id)))
            .OrderBy(s => s.Nummer.Length == 0).ThenBy(s => Sortierschluessel(s.Nummer), StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>Natürliche Sortierung: „C-9“ vor „C-10“.</summary>
    private static string Sortierschluessel(string nummer) =>
        System.Text.RegularExpressions.Regex.Replace(nummer, @"\d+", m => m.Value.PadLeft(10, '0'), System.Text.RegularExpressions.RegexOptions.None,
            TimeSpan.FromMilliseconds(100));

    /// <summary>Je Tor: wie viele Mitglieder es heute öffnen können (über aktive, ausgegebene Schließmittel) und wie viele Schließmittel es öffnen.</summary>
    private static IQueryable<TorDto> Tore(VereinDbContext db, IQueryable<Tor> q, DateOnly heute) =>
        from t in q.AsNoTracking()
        orderby t.Aktiv descending, t.Reihenfolge, t.Name
        select new TorDto(t.Id, t.Name, t.Beschreibung, t.Aktiv, t.Reihenfolge,
            (from st in db.SchliessmittelTore
             join s in db.Schliessmittelbestand on st.SchliessmittelId equals s.Id
             join a in db.SchluesselAusgaben on s.Id equals a.SchliessmittelId
             where st.TorId == t.Id && s.Status == SchliessmittelStatus.Aktiv && a.Von <= heute && (a.Bis == null || a.Bis >= heute)
             select a.MitgliedId).Distinct().Count(),
            db.SchliessmittelTore.Count(st => st.TorId == t.Id));

    // ---------- Tore ----------

    private static async Task<IResult> ToreAsync(VereinDbContext db, Vereinszeit zeit, CancellationToken ct) =>
        Results.Ok(await Tore(db, db.Tore, zeit.Heute).ToListAsync(ct));

    private static async Task<IResult> TorAsync(Guid id, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        if (await Tore(db, db.Tore.Where(t => t.Id == id), zeit.Heute).FirstOrDefaultAsync(ct) is not { } tor)
        {
            return Results.NotFound();
        }

        var alle = await DtosAsync(db, db.Schliessmittelbestand.Where(s => s.Status == SchliessmittelStatus.Aktiv
            && db.SchliessmittelTore.Any(st => st.SchliessmittelId == s.Id && st.TorId == id)), zeit.Heute, ct);
        var zugaenge = alle.Where(s => s.Inhaber is not null)
            .Select(s => new ZugangDto(s.Id, s.Nummer, s.Art, s.Bezeichnung, s.Inhaber!))
            .OrderBy(z => z.Ausgabe.Aktiv ? 0 : 1).ThenBy(z => z.Ausgabe.Name, StringComparer.CurrentCulture).ToList();
        return Results.Ok(new TorDetail(tor, zugaenge, [.. alle.Where(s => s.Inhaber is null)]));
    }

    private static async Task<IResult> TorSpeichernAsync(Guid? id, TorRequest req, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var name = req.Name?.Trim() ?? "";
        if (name.Length == 0 || name.Length > Tor.MaxName)
        {
            return Ungueltig("name", $"Bitte einen Namen angeben (höchstens {Tor.MaxName} Zeichen).");
        }

        var beschreibung = req.Beschreibung?.Trim() ?? "";
        if (beschreibung.Length > Tor.MaxBeschreibung)
        {
            return Ungueltig("beschreibung", $"Die Beschreibung darf höchstens {Tor.MaxBeschreibung} Zeichen haben.");
        }

        var andere = await db.Tore.Where(t => t.Id != id).Select(t => t.Name).ToListAsync(ct);
        if (andere.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            return Ungueltig("name", $"Ein Tor „{name}“ gibt es schon.");
        }

        Tor? tor;
        if (id is null)
        {
            var naechste = await db.Tore.Select(t => (int?)t.Reihenfolge).MaxAsync(ct) ?? 0;
            tor = new Tor { Name = name, Reihenfolge = req.Reihenfolge ?? naechste + 10 };
            db.Tore.Add(tor);
        }
        else
        {
            tor = await db.Tore.FirstOrDefaultAsync(t => t.Id == id, ct);
            if (tor is null)
            {
                return Results.NotFound();
            }

            tor.Name = name;
            tor.Reihenfolge = req.Reihenfolge ?? tor.Reihenfolge;
        }

        tor.Beschreibung = beschreibung;
        tor.Aktiv = req.Aktiv ?? tor.Aktiv;
        await db.SaveChangesAsync(ct);
        return Results.Ok(await Tore(db, db.Tore.Where(t => t.Id == tor.Id), zeit.Heute).FirstAsync(ct));
    }

    private static async Task<IResult> TorLoeschenAsync(Guid id, VereinDbContext db, CancellationToken ct)
    {
        var tor = await db.Tore.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (tor is null)
        {
            return Results.NotFound();
        }

        if (await db.SchliessmittelTore.AnyAsync(st => st.TorId == id, ct))
        {
            return Results.Problem("Schlüssel oder Chips öffnen dieses Tor. Bitte das Tor stilllegen statt löschen – so bleibt nachvollziehbar, "
                + "wer Zugang hatte.", statusCode: StatusCodes.Status409Conflict);
        }

        db.Tore.Remove(tor);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    // ---------- Schließmittel ----------

    private static async Task<IResult> BestandAsync(string? suche, bool? frei, Guid? tor, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var heute = zeit.Heute;
        var q = db.Schliessmittelbestand.AsQueryable();
        if (tor is { } t)
        {
            q = q.Where(s => db.SchliessmittelTore.Any(st => st.SchliessmittelId == s.Id && st.TorId == t));
        }

        if (!string.IsNullOrWhiteSpace(suche))
        {
            var muster = $"%{suche.Trim().Replace("%", "", StringComparison.Ordinal)}%";
            q = q.Where(s => EF.Functions.ILike(s.Nummer, muster) || EF.Functions.ILike(s.Bezeichnung, muster)
                || db.SchluesselAusgaben.Any(a => a.SchliessmittelId == s.Id && (a.Bis == null || a.Bis >= heute)
                    && db.Mitglieder.Any(m => m.Id == a.MitgliedId && EF.Functions.ILike(m.Vorname + " " + m.Nachname, muster))));
        }

        var liste = await DtosAsync(db, q, heute, ct);
        if (frei == true)
        {
            liste = [.. liste.Where(s => s.Inhaber is null && s.Status == SchliessmittelStatus.Aktiv)];
        }

        return Results.Ok(liste);
    }

    private static async Task<IResult> SchliessmittelAsync(Guid id, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var dto = (await DtosAsync(db, db.Schliessmittelbestand.Where(s => s.Id == id), zeit.Heute, ct)).FirstOrDefault();
        if (dto is null)
        {
            return Results.NotFound();
        }

        var ausgaben = (await Ausgaben(db, db.SchluesselAusgaben.Where(a => a.SchliessmittelId == id), zeit.Heute).ToListAsync(ct))
            .Select(x => x.Ausgabe).OrderByDescending(a => a.Von).ToList();
        return Results.Ok(new SchliessmittelDetail(dto, ausgaben));
    }

    private static async Task<IResult> SchliessmittelSpeichernAsync(Guid? id, SchliessmittelRequest req, ClaimsPrincipal user, VereinDbContext db,
        Vereinszeit zeit, CancellationToken ct)
    {
        var nummer = req.Nummer?.Trim() ?? "";
        var bezeichnung = req.Bezeichnung?.Trim() ?? "";
        var bemerkung = req.Bemerkung?.Trim() ?? "";
        if (nummer.Length > Schliessmittel.MaxNummer)
        {
            return Ungueltig("nummer", $"Die Nummer darf höchstens {Schliessmittel.MaxNummer} Zeichen haben.");
        }

        if (bezeichnung.Length > Schliessmittel.MaxBezeichnung)
        {
            return Ungueltig("bezeichnung", $"Die Bezeichnung darf höchstens {Schliessmittel.MaxBezeichnung} Zeichen haben.");
        }

        if (bemerkung.Length > Schliessmittel.MaxBemerkung)
        {
            return Ungueltig("bemerkung", $"Die Bemerkung darf höchstens {Schliessmittel.MaxBemerkung} Zeichen haben.");
        }

        if (nummer.Length > 0 && await db.Schliessmittelbestand.AnyAsync(s => s.Id != id && s.Nummer == nummer, ct))
        {
            return Ungueltig("nummer", $"Die Nummer „{nummer}“ ist schon vergeben.");
        }

        var torIds = (req.TorIds ?? []).Distinct().ToList();
        var tore = await db.Tore.AsNoTracking().Where(t => torIds.Contains(t.Id)).OrderBy(t => t.Reihenfolge).ThenBy(t => t.Name).ToListAsync(ct);
        if (tore.Count != torIds.Count)
        {
            return Ungueltig("torIds", "Unbekanntes Tor.");
        }

        Schliessmittel? s;
        List<SchliessmittelTor> bisher = [];
        if (id is null)
        {
            s = new Schliessmittel();
            db.Schliessmittelbestand.Add(s);
        }
        else
        {
            s = await db.Schliessmittelbestand.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (s is null)
            {
                return Results.NotFound();
            }

            bisher = await db.SchliessmittelTore.Where(st => st.SchliessmittelId == s.Id).ToListAsync(ct);
        }

        // Neu zuordnen nur Tore in Betrieb; schon zugeordnete stillgelegte dürfen bleiben.
        if (tore.Any(t => !t.Aktiv && bisher.All(b => b.TorId != t.Id)))
        {
            return Ungueltig("torIds", "Stillgelegte Tore lassen sich nicht neu zuordnen.");
        }

        var heute = zeit.Heute;
        var statusAlt = s.Status;
        s.Nummer = nummer;
        s.Art = req.Art;
        s.Bezeichnung = bezeichnung;
        s.Bemerkung = bemerkung;
        s.Status = req.Status ?? s.Status;

        var neu = tore.Where(t => bisher.All(b => b.TorId != t.Id)).ToList();
        var weg = bisher.Where(b => !torIds.Contains(b.TorId)).ToList();
        db.SchliessmittelTore.RemoveRange(weg);
        db.SchliessmittelTore.AddRange(neu.Select(t => new SchliessmittelTor { SchliessmittelId = s.Id, TorId = t.Id }));

        // Folgen für das Mitglied, das ihn gerade hat: Umprogrammieren und Verlust stehen in seiner Historie.
        var ausgabe = id is null ? null : await db.SchluesselAusgaben
            .Where(a => a.SchliessmittelId == s.Id && a.Von <= heute && (a.Bis == null || a.Bis >= heute)).FirstOrDefaultAsync(ct);
        var name = Bezeichnen(s.Art, s.Nummer);
        if (ausgabe is not null && (neu.Count > 0 || weg.Count > 0))
        {
            var wegIds = weg.Select(w => w.TorId).ToList();
            var wegNamen = await db.Tore.Where(t => wegIds.Contains(t.Id)).Select(t => t.Name).ToListAsync(ct);
            var teile = new List<string>();
            if (neu.Count > 0)
            {
                teile.Add($"neu: {Liste(neu.Select(t => t.Name))}");
            }

            if (wegNamen.Count > 0)
            {
                teile.Add($"entfernt: {Liste(wegNamen)}");
            }

            Historie.Eintragen(db, ausgabe.MitgliedId, heute, EreignisArt.Schluessel,
                $"{name} {(s.Art == SchliessmittelArt.Chip ? "umprogrammiert" : "Schließung geändert")} ({string.Join("; ", teile)}); öffnet jetzt "
                + $"{Liste(tore.Select(t => t.Name))}.", user.KontoId(), zeit.Jetzt);
        }

        if (ausgabe is not null && s.Status != SchliessmittelStatus.Aktiv && statusAlt == SchliessmittelStatus.Aktiv)
        {
            ausgabe.Bis = heute < ausgabe.Von ? ausgabe.Von : heute;
            var text = s.Status == SchliessmittelStatus.Verloren ? "als verloren gemeldet" : "ausgemustert";
            Historie.Eintragen(db, ausgabe.MitgliedId, heute, EreignisArt.Schluessel,
                $"{name} {text}, Ausgabe zum {Historie.Tag(ausgabe.Bis.Value)} beendet.", user.KontoId(), zeit.Jetzt);
        }

        await db.SaveChangesAsync(ct);
        return Results.Ok((await DtosAsync(db, db.Schliessmittelbestand.Where(x => x.Id == s.Id), heute, ct))[0]);
    }

    private static async Task<IResult> SchliessmittelLoeschenAsync(Guid id, VereinDbContext db, CancellationToken ct)
    {
        var s = await db.Schliessmittelbestand.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (s is null)
        {
            return Results.NotFound();
        }

        if (await db.SchluesselAusgaben.AnyAsync(a => a.SchliessmittelId == id, ct))
        {
            return Results.Problem("Dieser Schlüssel war schon ausgegeben. Bitte als „ausgemustert“ oder „verloren“ kennzeichnen statt löschen.",
                statusCode: StatusCodes.Status409Conflict);
        }

        db.Schliessmittelbestand.Remove(s);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    // ---------- Ausgabe und Rückgabe ----------

    private static IResult? Pruefen(DateOnly von, DateOnly? bis, string bemerkung) =>
        bis is { } b && b < von ? Ungueltig("bis", "„Bis“ darf nicht vor „Von“ liegen.")
        : bemerkung.Length > SchluesselAusgabe.MaxBemerkung
            ? Ungueltig("bemerkung", $"Die Bemerkung darf höchstens {SchluesselAusgabe.MaxBemerkung} Zeichen haben.")
            : null;

    /// <summary>Ein Schließmittel kann zur selben Zeit nur bei einem Mitglied sein.</summary>
    private static Task<bool> BelegtAsync(VereinDbContext db, Guid schliessmittelId, Guid? ausser, DateOnly von, DateOnly? bis, CancellationToken ct) =>
        db.SchluesselAusgaben.AnyAsync(a => a.SchliessmittelId == schliessmittelId && a.Id != ausser
            && (a.Bis == null || a.Bis >= von) && (bis == null || a.Von <= bis), ct);

    private static async Task<string> ToreTextAsync(VereinDbContext db, Guid schliessmittelId, CancellationToken ct) =>
        Liste(await (from st in db.SchliessmittelTore
                     join t in db.Tore on st.TorId equals t.Id
                     where st.SchliessmittelId == schliessmittelId
                     orderby t.Reihenfolge, t.Name
                     select t.Name).ToListAsync(ct));

    private static async Task<IResult> AusgebenAsync(Guid id, AusgebenRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        CancellationToken ct)
    {
        var s = await db.Schliessmittelbestand.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (s is null)
        {
            return Results.NotFound();
        }

        if (s.Status != SchliessmittelStatus.Aktiv)
        {
            return Ungueltig("status", "Verlorene oder ausgemusterte Schlüssel lassen sich nicht ausgeben.");
        }

        var m = await db.Mitglieder.AsNoTracking().FirstOrDefaultAsync(x => x.Id == req.MitgliedId, ct);
        if (m is null)
        {
            return Ungueltig("mitgliedId", "Bitte ein Mitglied wählen.");
        }

        var von = req.Von ?? zeit.Heute;
        var bemerkung = req.Bemerkung?.Trim() ?? "";
        if (Pruefen(von, req.Bis, bemerkung) is { } fehler)
        {
            return fehler;
        }

        var name = Bezeichnen(s.Art, s.Nummer);
        if (await BelegtAsync(db, s.Id, null, von, req.Bis, ct))
        {
            return Results.Problem($"{name} ist in diesem Zeitraum schon ausgegeben.", statusCode: StatusCodes.Status409Conflict);
        }

        db.SchluesselAusgaben.Add(new SchluesselAusgabe { SchliessmittelId = s.Id, MitgliedId = m.Id, Von = von, Bis = req.Bis, Bemerkung = bemerkung });
        var bis = req.Bis is { } b ? $" bis {Historie.Tag(b)}" : "";
        Historie.Eintragen(db, m.Id, von, EreignisArt.Schluessel,
            $"{name} erhalten ab {Historie.Tag(von)}{bis}; öffnet {await ToreTextAsync(db, s.Id, ct)}.", user.KontoId(), zeit.Jetzt);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> AusgabeAendernAsync(Guid id, AusgabeRequest req, VereinDbContext db, CancellationToken ct)
    {
        var a = await db.SchluesselAusgaben.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null)
        {
            return Results.NotFound();
        }

        var bemerkung = req.Bemerkung?.Trim() ?? "";
        if (Pruefen(req.Von, req.Bis, bemerkung) is { } fehler)
        {
            return fehler;
        }

        if (await BelegtAsync(db, a.SchliessmittelId, a.Id, req.Von, req.Bis, ct))
        {
            return Results.Problem("Der Zeitraum überschneidet sich mit einer anderen Ausgabe dieses Schlüssels.",
                statusCode: StatusCodes.Status409Conflict);
        }

        // Korrekturen stehen im Änderungsprotokoll, nicht in der Mitgliederhistorie.
        a.Von = req.Von;
        a.Bis = req.Bis;
        a.Bemerkung = bemerkung;
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> ZuruecknehmenAsync(Guid id, RueckgabeRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        CancellationToken ct)
    {
        var a = await db.SchluesselAusgaben.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null)
        {
            return Results.NotFound();
        }

        var bis = req.Bis ?? zeit.Heute;
        if (bis < a.Von.AddDays(-1) || (a.Bis is { } alt && bis > alt))
        {
            return Ungueltig("bis", "Die Rückgabe muss im Zeitraum der Ausgabe liegen.");
        }

        a.Bis = bis;
        var s = await db.Schliessmittelbestand.AsNoTracking().FirstAsync(x => x.Id == a.SchliessmittelId, ct);
        Historie.Eintragen(db, a.MitgliedId, bis, EreignisArt.Schluessel, $"{Bezeichnen(s.Art, s.Nummer)} zurückgegeben zum {Historie.Tag(bis)}.",
            user.KontoId(), zeit.Jetzt);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>Nur für Fehleingaben: eine Ausgabe ganz entfernen (das Änderungsprotokoll behält sie).</summary>
    private static async Task<IResult> AusgabeLoeschenAsync(Guid id, VereinDbContext db, CancellationToken ct)
    {
        var a = await db.SchluesselAusgaben.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null)
        {
            return Results.NotFound();
        }

        db.SchluesselAusgaben.Remove(a);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    // ---------- Mitglied ----------

    internal static async Task<MitgliedSchluessel> FuerMitgliedAsync(VereinDbContext db, Guid mitgliedId, DateOnly heute, CancellationToken ct)
    {
        var aktuell = await DtosAsync(db, db.Schliessmittelbestand.Where(s => s.Status == SchliessmittelStatus.Aktiv
            && db.SchluesselAusgaben.Any(a => a.SchliessmittelId == s.Id && a.MitgliedId == mitgliedId && (a.Bis == null || a.Bis >= heute))), heute, ct);
        // Inhaber ist die früheste laufende/künftige Ausgabe – nur Schließmittel, die wirklich (als Nächstes) bei diesem Mitglied sind.
        aktuell = [.. aktuell.Where(s => s.Inhaber?.MitgliedId == mitgliedId)];
        var frueher = await (from a in db.SchluesselAusgaben.AsNoTracking()
                             join s in db.Schliessmittelbestand on a.SchliessmittelId equals s.Id
                             where a.MitgliedId == mitgliedId && a.Bis != null && (a.Bis < heute || s.Status != SchliessmittelStatus.Aktiv)
                             orderby a.Bis descending
                             select new FruehereAusgabe(s.Id, s.Nummer, s.Art, a.Von, a.Bis)).ToListAsync(ct);
        var reihenfolge = await db.Tore.AsNoTracking().OrderBy(t => t.Reihenfolge).ThenBy(t => t.Name).Select(t => t.Id).ToListAsync(ct);
        var zugang = aktuell.Where(s => s.Status == SchliessmittelStatus.Aktiv && s.Inhaber!.Aktiv).SelectMany(s => s.Tore)
            .DistinctBy(t => t.Id).OrderBy(t => reihenfolge.IndexOf(t.Id)).ToList();
        return new MitgliedSchluessel(aktuell, frueher, zugang);
    }
}
