using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Auth;
using Verein.Api.Hafen;
using Verein.Core.Chat;
using Verein.Core.Hafen;
using Verein.Core.Plattform;
using Verein.Core.Tiden;
using Verein.Data;

namespace Verein.Api.Tiden;

/// <summary>
/// Markierte Orte der Karte (<c>/api/tiden/orte</c>): an Land oder auf See per Rechtsklick bzw. langem Halten angelegt, mit
/// Kategorie, Position, Sternen (0–5), Langtext und Fotos. Private Orte sieht nur, wer sie angelegt hat; öffentliche alle
/// Angemeldeten, und alle dürfen dort Einträge schreiben. Ein Eintrag mit Boot steht zusätzlich (privat, wie [B] im Chat) im
/// Logbuch des Bootes. Die Einträge erscheinen im Chat unter [O] (<c>/api/kommentare/alle?quelle=orte</c>).
/// </summary>
public static class Orte
{
    public sealed record FotoRequest(string? Daten, string? Dateiname);

    /// <summary>Neuer Ort; Text, Sterne, Boot und Fotos werden zum ersten Eintrag (wenn angegeben).</summary>
    public sealed record OrtRequest(string? Name, OrtKategorie? Kategorie, double? Breite, double? Laenge, bool Oeffentlich = false,
        string? Text = null, int? Sterne = null, Guid? BootId = null, List<FotoRequest>? Fotos = null);

    public sealed record OrtAendernRequest(string? Name, OrtKategorie? Kategorie, double? Breite, double? Laenge, bool Oeffentlich);

    public sealed record EintragRequest(string? Text, int? Sterne = null, Guid? BootId = null, List<FotoRequest>? Fotos = null);

    /// <summary>Text und Sterne eines eigenen Eintrags; <c>Sterne</c> = <c>null</c> nimmt die Bewertung zurück.</summary>
    public sealed record EintragAendernRequest(string? Text, int? Sterne);

    /// <param name="Schnitt">Mittel der neuesten Bewertung je Konto; <c>null</c> = noch keine.</param>
    public sealed record OrtDto(Guid Id, string Name, OrtKategorie Kategorie, double Breite, double Laenge, bool Oeffentlich, bool Eigener,
        string Autor, double? Schnitt, int Bewertungen, int Eintraege, DateTimeOffset Erstellt, DateTimeOffset Zuletzt);

    public sealed record EintragDto(Guid Id, string Autor, bool Eigener, bool DarfLoeschen, string Text, int? Sterne, string? Boot,
        DateTimeOffset Zeit, DateTimeOffset? Bearbeitet, IReadOnlyList<Guid> Fotos);

    public sealed record OrtDetailDto(OrtDto Ort, IReadOnlyList<EintragDto> Eintraege, bool DarfAendern, bool DarfLoeschen);

    public static readonly IReadOnlyDictionary<OrtKategorie, string> KategorieText = new Dictionary<OrtKategorie, string>
    {
        [OrtKategorie.Hafen] = "Hafen", [OrtKategorie.Marina] = "Marina", [OrtKategorie.Ankerplatz] = "Ankerplatz",
        [OrtKategorie.StrandBucht] = "Strand & Bucht", [OrtKategorie.Gaststaette] = "Gaststätte",
    };

    private static Dictionary<string, string[]> Fehler(string feld, string text) => new() { [feld] = [text] };

    public static void Map(RouteGroupBuilder g)
    {
        g.MapGet("/orte", ListeAsync);
        g.MapGet("/orte/{id:guid}", DetailAsync);
        g.MapPost("/orte", AnlegenAsync);
        g.MapPut("/orte/{id:guid}", AendernAsync);
        g.MapDelete("/orte/{id:guid}", LoeschenAsync);
        g.MapPost("/orte/{id:guid}/eintraege", EintragAsync);
        g.MapPut("/orte/eintraege/{eid:guid}", EintragAendernAsync);
        g.MapDelete("/orte/eintraege/{eid:guid}", EintragLoeschenAsync);
        g.MapGet("/orte/fotos/{fid:guid}", FotoAsync);
    }

    /// <summary>Orte, die das Konto sehen darf: öffentliche und eigene private.</summary>
    internal static IQueryable<Ort> Sichtbar(VereinDbContext db, Guid ich) => db.Orte.AsNoTracking().Where(o => o.Oeffentlich || o.KontoId == ich);

    /// <summary>Mittel der neuesten Bewertung je Konto (gerundet auf eine Stelle).</summary>
    public static (double? Schnitt, int Anzahl) Bewertung(IEnumerable<(Guid KontoId, int? Sterne, DateTimeOffset Zeit)> eintraege)
    {
        var je = eintraege.Where(e => e.Sterne is not null).GroupBy(e => e.KontoId)
            .Select(x => x.OrderByDescending(e => e.Zeit).First().Sterne!.Value).ToList();
        return je.Count == 0 ? (null, 0) : (Math.Round(je.Average(), 1), je.Count);
    }

    private static async Task<List<OrtDto>> DtosAsync(VereinDbContext db, IQueryable<Ort> q, Guid ich, CancellationToken ct)
    {
        var orte = await q.Join(db.Konten, o => o.KontoId, k => k.Id, (o, k) => new { o, k.Name }).ToListAsync(ct);
        var ids = orte.Select(x => x.o.Id).ToList();
        var eintraege = (await db.OrtEintraege.AsNoTracking().Where(e => ids.Contains(e.OrtId))
                .Select(e => new { e.OrtId, e.KontoId, e.Sterne, e.Zeit }).ToListAsync(ct))
            .ToLookup(e => e.OrtId);
        return orte.Select(x =>
        {
            var es = eintraege[x.o.Id].ToList();
            var (schnitt, anzahl) = Bewertung(es.Select(e => (e.KontoId, e.Sterne, e.Zeit)));
            var zuletzt = es.Count == 0 ? x.o.Erstellt : es.Max(e => e.Zeit);
            return new OrtDto(x.o.Id, x.o.Name, x.o.Kategorie, x.o.Breite, x.o.Laenge, x.o.Oeffentlich, x.o.KontoId == ich,
                x.o.KontoId == ich ? "Du" : x.Name, schnitt, anzahl, es.Count, x.o.Erstellt, zuletzt);
        }).OrderByDescending(o => o.Zuletzt).ToList();
    }

    /// <summary>Einträge zu sichtbaren Orten für den Chat ([O]), neueste zuerst.</summary>
    internal static async Task<List<Plattform.Kommentare.FeedZeile>> FeedAsync(VereinDbContext db, Guid ich, int n, CancellationToken ct)
    {
        var zeilen = await (from e in db.OrtEintraege.AsNoTracking()
                            join o in Sichtbar(db, ich) on e.OrtId equals o.Id
                            join k in db.Konten on e.KontoId equals k.Id
                            orderby e.Zeit descending
                            select new { e, o.Name, o.Kategorie, o.Breite, o.Laenge, Autor = k.Name }).Take(n).ToListAsync(ct);
        var ids = zeilen.Select(z => z.e.Id).ToList();
        var fotos = (await db.OrtFotos.AsNoTracking().Where(f => ids.Contains(f.EintragId)).Select(f => new { f.Id, f.EintragId, f.Nr }).ToListAsync(ct))
            .GroupBy(f => f.EintragId).ToDictionary(g => g.Key, g => (Erstes: g.OrderBy(f => f.Nr).First().Id, Anzahl: g.Count()));
        return zeilen.Select(z =>
        {
            var f = fotos.GetValueOrDefault(z.e.Id);
            return new Plattform.Kommentare.FeedZeile(z.e.Id, "ort:" + z.e.OrtId, z.Autor, z.e.KontoId == ich, false, z.e.Text, z.e.Zeit, z.e.Bearbeitet,
                z.e.KontoId, z.e.BootName.Length > 0 ? z.e.BootName : null, null, null, z.Breite, z.Laenge, z.Name, KategorieText[z.Kategorie], z.e.Sterne,
                f.Anzahl > 0 ? f.Erstes : null, f.Anzahl);
        }).ToList();
    }

    private static async Task<IResult> ListeAsync(ClaimsPrincipal user, VereinDbContext db, CancellationToken ct) =>
        Results.Ok(await DtosAsync(db, Sichtbar(db, user.KontoId()), user.KontoId(), ct));

    private static async Task<IResult> DetailAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, CancellationToken ct) =>
        await DetailDtoAsync(db, user, id, ct) is { } d ? Results.Ok(d) : Results.NotFound();

    private static async Task<OrtDetailDto?> DetailDtoAsync(VereinDbContext db, ClaimsPrincipal user, Guid id, CancellationToken ct)
    {
        var ich = user.KontoId();
        var ort = (await DtosAsync(db, Sichtbar(db, ich).Where(o => o.Id == id), ich, ct)).FirstOrDefault();
        if (ort is null)
        {
            return null;
        }

        var moderator = user.HatRecht(Rechte.ChatModerieren);
        var eintraege = await db.OrtEintraege.AsNoTracking().Where(e => e.OrtId == id).OrderByDescending(e => e.Zeit)
            .Join(db.Konten, e => e.KontoId, k => k.Id, (e, k) => new { e, k.Name }).ToListAsync(ct);
        var eids = eintraege.Select(x => x.e.Id).ToList();
        var fotos = (await db.OrtFotos.AsNoTracking().Where(f => eids.Contains(f.EintragId)).OrderBy(f => f.Nr)
            .Select(f => new { f.Id, f.EintragId }).ToListAsync(ct)).ToLookup(f => f.EintragId, f => f.Id);
        var liste = eintraege.Select(x => new EintragDto(x.e.Id, x.e.KontoId == ich ? "Du" : x.Name, x.e.KontoId == ich,
            x.e.KontoId == ich || moderator, x.e.Text, x.e.Sterne, x.e.BootName.Length > 0 ? x.e.BootName : null, x.e.Zeit, x.e.Bearbeitet,
            fotos[x.e.Id].ToList())).ToList();
        return new OrtDetailDto(ort, liste, ort.Eigener, ort.Eigener || (ort.Oeffentlich && moderator));
    }

    private static string? OrtFehler(string name, OrtKategorie? kategorie, double? breite, double? laenge) =>
        name.Length is 0 or > Ort.MaxName ? $"Name: 1 bis {Ort.MaxName} Zeichen."
        : kategorie is null || !Enum.IsDefined(kategorie.Value) ? "Bitte eine Kategorie wählen."
        : breite is not (>= -90 and <= 90) || laenge is not (>= -180 and <= 180) ? "Ungültige Position."
        : null;

    private static async Task<IResult> AnlegenAsync(OrtRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var name = (req.Name ?? "").Trim();
        if (OrtFehler(name, req.Kategorie, req.Breite, req.Laenge) is { } f)
        {
            return Results.ValidationProblem(Fehler(f.StartsWith("Name", StringComparison.Ordinal) ? "name" : f.StartsWith("Ungültige", StringComparison.Ordinal) ? "breite" : "kategorie", f));
        }

        var ort = new Ort
        {
            KontoId = user.KontoId(), Name = name, Kategorie = req.Kategorie!.Value, Breite = Math.Round(req.Breite!.Value, 6),
            Laenge = Math.Round(req.Laenge!.Value, 6), Oeffentlich = req.Oeffentlich, Erstellt = zeit.Jetzt,
        };
        db.Orte.Add(ort);
        var hatEintrag = !string.IsNullOrWhiteSpace(req.Text) || req.Sterne is not null || req.Fotos is { Count: > 0 } || req.BootId is not null;
        if (hatEintrag && await EintragAnlegenAsync(db, user, ort, new EintragRequest(req.Text, req.Sterne, req.BootId, req.Fotos), zeit, ct) is { } fehler)
        {
            return fehler;
        }

        await db.SaveChangesAsync(ct);
        return Results.Ok(await DetailDtoAsync(db, user, ort.Id, ct));
    }

    private static async Task<IResult> AendernAsync(Guid id, OrtAendernRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        CancellationToken ct)
    {
        var ich = user.KontoId();
        var ort = await db.Orte.FirstOrDefaultAsync(o => o.Id == id && o.KontoId == ich, ct);
        if (ort is null)
        {
            return Results.NotFound();
        }

        var name = (req.Name ?? "").Trim();
        if (OrtFehler(name, req.Kategorie, req.Breite, req.Laenge) is { } f)
        {
            return Results.ValidationProblem(Fehler("name", f));
        }

        // Privat stellen nur, solange niemand sonst dort geschrieben hat – sonst verschwänden fremde Einträge für ihre Verfasser.
        if (ort.Oeffentlich && !req.Oeffentlich && await db.OrtEintraege.AnyAsync(e => e.OrtId == id && e.KontoId != ich, ct))
        {
            return Results.ValidationProblem(Fehler("oeffentlich", "Andere haben hier schon geschrieben – der Ort bleibt öffentlich."));
        }

        ort.Name = name;
        ort.Kategorie = req.Kategorie!.Value;
        ort.Breite = Math.Round(req.Breite!.Value, 6);
        ort.Laenge = Math.Round(req.Laenge!.Value, 6);
        ort.Oeffentlich = req.Oeffentlich;
        ort.Geaendert = zeit.Jetzt;
        await db.SaveChangesAsync(ct);
        return Results.Ok(await DetailDtoAsync(db, user, id, ct));
    }

    /// <summary>Eigene Orte; öffentliche fremde auch mit chat.moderieren. Einträge und Fotos gehen mit (Logbucheinträge bleiben).</summary>
    private static async Task<IResult> LoeschenAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, CancellationToken ct)
    {
        var ich = user.KontoId();
        var ort = await db.Orte.FirstOrDefaultAsync(o => o.Id == id && (o.Oeffentlich || o.KontoId == ich), ct);
        if (ort is null)
        {
            return Results.NotFound();
        }

        if (ort.KontoId != ich && !user.HatRecht(Rechte.ChatModerieren))
        {
            return Results.Forbid();
        }

        db.Orte.Remove(ort);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> EintragAsync(Guid id, EintragRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        CancellationToken ct)
    {
        var ort = await Sichtbar(db, user.KontoId()).FirstOrDefaultAsync(o => o.Id == id, ct);
        if (ort is null)
        {
            return Results.NotFound();
        }

        if (string.IsNullOrWhiteSpace(req.Text) && req.Sterne is null && req.Fotos is not { Count: > 0 })
        {
            return Results.ValidationProblem(Fehler("text", "Bitte Text, Sterne oder ein Foto angeben."));
        }

        if (await EintragAnlegenAsync(db, user, ort, req, zeit, ct) is { } fehler)
        {
            return fehler;
        }

        await db.SaveChangesAsync(ct);
        return Results.Ok(await DetailDtoAsync(db, user, id, ct));
    }

    /// <summary>Prüft und legt den Eintrag (mit Fotos und ggf. Logbucheintrag) im Kontext an; gespeichert wird vom Aufrufer.</summary>
    private static async Task<IResult?> EintragAnlegenAsync(VereinDbContext db, ClaimsPrincipal user, Ort ort, EintragRequest req, Vereinszeit zeit,
        CancellationToken ct)
    {
        var ich = user.KontoId();
        var text = (req.Text ?? "").Trim();
        if (text.Length > OrtEintrag.MaxText)
        {
            return Results.ValidationProblem(Fehler("text", $"Höchstens {OrtEintrag.MaxText} Zeichen."));
        }

        if (req.Sterne is < 0 or > OrtEintrag.MaxSterne)
        {
            return Results.ValidationProblem(Fehler("sterne", $"Bewertung: 0 bis {OrtEintrag.MaxSterne} Sterne."));
        }

        var fotos = new List<(byte[] Daten, string Mime, string Name)>();
        foreach (var f in req.Fotos ?? [])
        {
            if (FotoPruefen(f) is not { } geprueft)
            {
                return Results.ValidationProblem(Fehler("fotos", $"Fotos: JPEG, PNG oder WebP mit höchstens {OrtFoto.MaxBytes / 1_000_000} MB."));
            }

            if (geprueft.Fehler is not null)
            {
                return Results.ValidationProblem(Fehler("fotos", geprueft.Fehler));
            }

            fotos.Add((geprueft.Daten!, geprueft.Mime, geprueft.Name));
        }

        if (fotos.Count > OrtFoto.MaxAnzahl)
        {
            return Results.ValidationProblem(Fehler("fotos", $"Höchstens {OrtFoto.MaxAnzahl} Fotos je Eintrag."));
        }

        if (await Plattform.Speicher.PruefenAsync(db, ich, fotos.Sum(f => (long)f.Daten.Length), "fotos", ct) is { } voll)
        {
            return voll;
        }

        string bootName = "";
        if (req.BootId is { } bootId)
        {
            // Wie [B] im Chat: nur eigene Boote (Eigner, Verwalter, Bootsleute, Crew an Bord).
            if (await BootAkte.ZugriffAsync(db, user, bootId, zeit.Heute, ct) is not { } z || !(z.Bearbeiten || z.AnBord))
            {
                return Results.ValidationProblem(Fehler("bootId", "Für dieses Boot kannst du kein Logbuch schreiben."));
            }

            bootName = z.Boot.Name.Length > Nachricht.MaxBootName ? z.Boot.Name[..Nachricht.MaxBootName] : z.Boot.Name;
        }

        var e = new OrtEintrag { OrtId = ort.Id, KontoId = ich, Text = text, Sterne = req.Sterne, BootId = req.BootId, BootName = bootName, Zeit = zeit.Jetzt };
        db.OrtEintraege.Add(e);
        for (var i = 0; i < fotos.Count; i++)
        {
            db.OrtFotos.Add(new OrtFoto { EintragId = e.Id, Nr = i, Daten = fotos[i].Daten, MimeTyp = fotos[i].Mime, Dateiname = fotos[i].Name });
        }

        if (req.BootId is { } bid)
        {
            // Logbuch des Bootes: privat (der Eintrag steht schon unter [O] im Chat), mit Position des Ortes und dem ersten Foto.
            var log = LogbuchText(ort, req.Sterne, text);
            var ereignis = new BootEreignis
            {
                BootId = bid, Art = BootEreignisArt.Logbuch, KontoId = ich, Zeit = zeit.Jetzt, Oeffentlich = false, Text = log,
                Breite = ort.Breite, Laenge = ort.Laenge,
            };
            db.BootEreignisse.Add(ereignis);
            if (fotos.Count > 0 && fotos[0].Daten.Length <= BootAnhang.MaxBytes)
            {
                db.BootAnhaenge.Add(new BootAnhang { EreignisId = ereignis.Id, Daten = fotos[0].Daten, MimeTyp = fotos[0].Mime, Dateiname = fotos[0].Name });
            }
        }

        return null;
    }

    /// <summary>Logbuchtext: „📍 Name (Kategorie) ★★★★☆“ und darunter der Text.</summary>
    public static string LogbuchText(Ort ort, int? sterne, string text)
    {
        ArgumentNullException.ThrowIfNull(ort);
        var kopf = $"📍 {ort.Name} ({KategorieText[ort.Kategorie]})"
                   + (sterne is { } s ? " " + new string('★', s) + new string('☆', OrtEintrag.MaxSterne - s) : "");
        var t = text.Length > 0 ? kopf + "\n" + text : kopf;
        return t.Length > BootEreignis.MaxText ? t[..BootEreignis.MaxText] : t;
    }

    private sealed record GeprueftesFoto(byte[]? Daten, string Mime, string Name, string? Fehler);

    /// <summary>Base64 lesen, Format an den ersten Bytes erkennen (nur Fotos), neu kodieren; <c>null</c> = kein erlaubtes Foto.</summary>
    private static GeprueftesFoto? FotoPruefen(FotoRequest f)
    {
        byte[] daten;
        try
        {
            daten = Convert.FromBase64String(f.Daten ?? "");
        }
        catch (FormatException)
        {
            return null;
        }

        var mime = BootVersicherung.Format(daten);
        if (daten.Length == 0 || daten.Length > OrtFoto.MaxBytes || mime is not ("image/jpeg" or "image/png" or "image/webp"))
        {
            return null;
        }

        var name = Path.GetFileName(f.Dateiname ?? "").Trim();
        name = name.Length > 200 ? name[^200..] : name;
        var p = Plattform.Upload.Pruefen(daten, mime, name.Length > 0 ? name : "Foto");
        return new GeprueftesFoto(p.Daten, mime, name, p.Fehler);
    }

    private static async Task<IResult> EintragAendernAsync(Guid eid, EintragAendernRequest req, ClaimsPrincipal user, VereinDbContext db,
        Vereinszeit zeit, CancellationToken ct)
    {
        var e = await db.OrtEintraege.FirstOrDefaultAsync(x => x.Id == eid && x.KontoId == user.KontoId(), ct);
        if (e is null)
        {
            return Results.NotFound();
        }

        var text = (req.Text ?? "").Trim();
        if (text.Length > OrtEintrag.MaxText)
        {
            return Results.ValidationProblem(Fehler("text", $"Höchstens {OrtEintrag.MaxText} Zeichen."));
        }

        if (req.Sterne is < 0 or > OrtEintrag.MaxSterne)
        {
            return Results.ValidationProblem(Fehler("sterne", $"Bewertung: 0 bis {OrtEintrag.MaxSterne} Sterne."));
        }

        if (text.Length == 0 && req.Sterne is null && !await db.OrtFotos.AnyAsync(f => f.EintragId == eid, ct))
        {
            return Results.ValidationProblem(Fehler("text", "Bitte Text, Sterne oder ein Foto angeben."));
        }

        if (text != e.Text || req.Sterne != e.Sterne)
        {
            e.Text = text;
            e.Sterne = req.Sterne;
            e.Bearbeitet = zeit.Jetzt;
            await db.SaveChangesAsync(ct);
        }

        return Results.Ok(await DetailDtoAsync(db, user, e.OrtId, ct));
    }

    /// <summary>Eigene Einträge; fremde in öffentlichen Orten auch mit chat.moderieren.</summary>
    private static async Task<IResult> EintragLoeschenAsync(Guid eid, ClaimsPrincipal user, VereinDbContext db, CancellationToken ct)
    {
        var ich = user.KontoId();
        var e = await (from x in db.OrtEintraege
                       join o in db.Orte on x.OrtId equals o.Id
                       where x.Id == eid && (o.Oeffentlich || o.KontoId == ich)
                       select x).FirstOrDefaultAsync(ct);
        if (e is null)
        {
            return Results.NotFound();
        }

        if (e.KontoId != ich && !user.HatRecht(Rechte.ChatModerieren))
        {
            return Results.Forbid();
        }

        db.OrtEintraege.Remove(e);
        await db.SaveChangesAsync(ct);
        return Results.Ok(await DetailDtoAsync(db, user, e.OrtId, ct));
    }

    private static async Task<IResult> FotoAsync(Guid fid, HttpContext http, ClaimsPrincipal user, VereinDbContext db, CancellationToken ct)
    {
        var ich = user.KontoId();
        var f = await (from x in db.OrtFotos.AsNoTracking()
                       join e in db.OrtEintraege on x.EintragId equals e.Id
                       join o in db.Orte on e.OrtId equals o.Id
                       where x.Id == fid && (o.Oeffentlich || o.KontoId == ich)
                       select new { x.Daten, x.MimeTyp }).FirstOrDefaultAsync(ct);
        if (f is null)
        {
            return Results.NotFound();
        }

        http.Response.Headers.XContentTypeOptions = "nosniff";
        return Results.File(f.Daten, f.MimeTyp);
    }
}
