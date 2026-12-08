using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Verein.Api.Auth;
using Verein.Api.Dokumente;
using Verein.Api.Mitglieder;
using Verein.Core.Arbeitsdienst;
using Verein.Core.Mitglieder;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Arbeitsstunden;

/// <summary>
/// Zentrale Eingabe von Papier-Stundenzetteln durch Geschäftsstelle, Vorstand oder Admin (Recht
/// <see cref="Rechte.ArbeitsstundenStundenzettel"/>). Jede Zeile wird ein bestätigter Arbeitseinsatz mit Verweis auf den
/// Zettel; Korrekturen und das Löschen eines Zettels werden in der Historie der Mitglieder vermerkt.
/// </summary>
public static class StundenzettelEndpunkte
{
    public sealed record ZeileRequest(Guid? Id, Guid MitgliedId, decimal Stunden, string? Taetigkeit, DateOnly? Datum);

    public sealed record ZettelRequest(DateOnly Datum, string? Bezeichnung, Guid? TerminId, string? Bemerkung, IReadOnlyList<ZeileRequest>? Zeilen);

    public sealed record ZettelKurz(Guid Id, DateOnly Datum, string Bezeichnung, Guid? TerminId, string? Termin, int Zeilen, decimal Stunden,
        string? ErfasstVon, DateTimeOffset ErfasstAm);

    public sealed record ZettelZeile(Guid Id, Guid MitgliedId, int Mitgliedsnummer, string Name, DateOnly Datum, decimal Stunden, string Taetigkeit,
        EinsatzStatus Status);

    public sealed record ZettelDto(Guid Id, DateOnly Datum, string Bezeichnung, Guid? TerminId, string? Termin, string Bemerkung, string? ErfasstVon,
        DateTimeOffset ErfasstAm, DateTimeOffset? GeaendertAm, IReadOnlyList<ZettelZeile> Zeilen);

    public static void Map(RouteGroupBuilder group)
    {
        var z = group.MapGroup("/zettel").RequireRecht(Rechte.ArbeitsstundenStundenzettel);
        z.MapGet("/", ListeAsync);
        z.MapGet("/liste.pdf", ListePdfAsync);
        z.MapGet("/{id:guid}", DetailAsync);
        z.MapGet("/{id:guid}/pdf", ZettelPdfAsync);
        z.MapPost("/", AnlegenAsync);
        z.MapPut("/{id:guid}", AendernAsync);
        z.MapDelete("/{id:guid}", LoeschenAsync);
    }

    private static async Task<IResult> ListeAsync(int? jahr, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var j = jahr ?? zeit.Heute.Year;
        var anfang = new DateOnly(j, 1, 1);
        var ende = new DateOnly(j, 12, 31);
        var liste = await db.Stundenzettel.AsNoTracking().Where(s => s.Datum >= anfang && s.Datum <= ende)
            .OrderByDescending(s => s.Datum).ThenByDescending(s => s.ErfasstAm)
            .Select(s => new ZettelKurz(s.Id, s.Datum, s.Bezeichnung, s.TerminId,
                db.Termine.Where(t => t.Id == s.TerminId).Select(t => t.Titel).FirstOrDefault(),
                db.Arbeitseinsaetze.Count(e => e.StundenzettelId == s.Id),
                db.Arbeitseinsaetze.Where(e => e.StundenzettelId == s.Id).Sum(e => (decimal?)e.Stunden) ?? 0,
                db.Konten.Where(k => k.Id == s.ErfasstVon).Select(k => k.Name).FirstOrDefault(), s.ErfasstAm))
            .ToListAsync(ct);
        return Results.Ok(liste);
    }

    /// <summary>Alle Stundenzettel eines Jahres mit ihren Zeilen als PDF, am Ende die Stunden je Mitglied.</summary>
    private static async Task<IResult> ListePdfAsync(int? jahr, VereinDbContext db, Vereinszeit zeit, IOptions<AppOptions> o, CancellationToken ct)
    {
        var j = jahr ?? zeit.Heute.Year;
        var anfang = new DateOnly(j, 1, 1);
        var ende = new DateOnly(j, 12, 31);
        var kopf = await db.Stundenzettel.AsNoTracking().Where(s => s.Datum >= anfang && s.Datum <= ende)
            .OrderBy(s => s.Datum).ThenBy(s => s.ErfasstAm).ToListAsync(ct);
        var zettel = await PdfZettelAsync(db, kopf, ct);
        var pdf = StundenzettelPdf.Erzeugen($"Stundenzettel {j}", zettel, jahresliste: true, zeit.Heute, o.Value.Verein);
        await Protokollierung.Protokoll.ExportAsync(db, $"Stundenzettel {j} (PDF)", $"{zettel.Count} Stundenzettel", ct);
        return Results.File(pdf, "application/pdf", $"Stundenzettel-{j}.pdf");
    }

    private static async Task<IResult> ZettelPdfAsync(Guid id, VereinDbContext db, Vereinszeit zeit, IOptions<AppOptions> o, CancellationToken ct)
    {
        var s = await db.Stundenzettel.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (s is null)
        {
            return Results.NotFound();
        }

        var zettel = await PdfZettelAsync(db, [s], ct);
        var pdf = StundenzettelPdf.Erzeugen($"Stundenzettel „{s.Bezeichnung}“", zettel, jahresliste: false, zeit.Heute, o.Value.Verein);
        await Protokollierung.Protokoll.ExportAsync(db, "Stundenzettel (PDF)", $"„{s.Bezeichnung}“ vom {s.Datum:dd.MM.yyyy}", ct);
        return Results.File(pdf, "application/pdf", $"Stundenzettel-{s.Datum:yyyy-MM-dd}.pdf");
    }

    private static async Task<List<StundenzettelPdf.Zettel>> PdfZettelAsync(VereinDbContext db, IReadOnlyList<Stundenzettel> kopf, CancellationToken ct)
    {
        var ids = kopf.Select(s => s.Id).ToList();
        var zeilen = (await db.Arbeitseinsaetze.AsNoTracking().Where(e => e.StundenzettelId != null && ids.Contains(e.StundenzettelId.Value))
                .Join(db.Mitglieder, e => e.MitgliedId, m => m.Id, (e, m) => new
                {
                    ZettelId = e.StundenzettelId!.Value, e.ZettelZeile, e.Id,
                    Zeile = new StundenzettelPdf.Zeile(m.Mitgliedsnummer, m.Nachname + ", " + m.Vorname, e.Datum, e.Stunden, e.Taetigkeit,
                        e.Status == EinsatzStatus.Bestaetigt),
                })
                .ToListAsync(ct))
            .OrderBy(x => x.ZettelZeile).ThenBy(x => x.Id).ToLookup(x => x.ZettelId, x => x.Zeile);
        var terminIds = kopf.Where(s => s.TerminId != null).Select(s => s.TerminId!.Value).Distinct().ToList();
        var termine = await db.Termine.Where(t => terminIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Titel, ct);
        var kontoIds = kopf.Where(s => s.ErfasstVon != null).Select(s => s.ErfasstVon!.Value).Distinct().ToList();
        var konten = await db.Konten.Where(k => kontoIds.Contains(k.Id)).ToDictionaryAsync(k => k.Id, k => k.Name, ct);
        return kopf.Select(s => new StundenzettelPdf.Zettel(s.Datum, s.Bezeichnung, s.TerminId is { } t ? termine.GetValueOrDefault(t) : null,
            s.Bemerkung, s.ErfasstVon is { } k ? konten.GetValueOrDefault(k) : null, zeilen[s.Id].ToList())).ToList();
    }

    private static async Task<IResult> DetailAsync(Guid id, VereinDbContext db, CancellationToken ct)
    {
        var s = await db.Stundenzettel.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return s is null ? Results.NotFound() : Results.Ok(await DtoAsync(db, s, ct));
    }

    private static async Task<ZettelDto> DtoAsync(VereinDbContext db, Stundenzettel s, CancellationToken ct)
    {
        // Reihenfolge wie auf dem Zettel.
        var zeilen = await db.Arbeitseinsaetze.AsNoTracking().Where(e => e.StundenzettelId == s.Id).OrderBy(e => e.ZettelZeile).ThenBy(e => e.Id)
            .Join(db.Mitglieder, e => e.MitgliedId, m => m.Id, (e, m) => new ZettelZeile(e.Id, m.Id, m.Mitgliedsnummer,
                m.Nachname + ", " + m.Vorname, e.Datum, e.Stunden, e.Taetigkeit, e.Status))
            .ToListAsync(ct);
        var termin = s.TerminId is { } tid ? await db.Termine.Where(t => t.Id == tid).Select(t => t.Titel).FirstOrDefaultAsync(ct) : null;
        var von = s.ErfasstVon is { } k ? await db.Konten.Where(x => x.Id == k).Select(x => x.Name).FirstOrDefaultAsync(ct) : null;
        return new ZettelDto(s.Id, s.Datum, s.Bezeichnung, s.TerminId, termin, s.Bemerkung, von, s.ErfasstAm, s.GeaendertAm, zeilen);
    }

    private sealed record Geprueft(string Bezeichnung, string Bemerkung, List<(ZeileRequest Req, DateOnly Datum, decimal Stunden, string Taetigkeit)> Zeilen);

    /// <summary>Kopf und Zeilen prüfen; <paramref name="zettelId"/> = vorhandener Zettel (eigene Zeilen zählen nicht als Konflikt).</summary>
    private static async Task<(Geprueft? Ok, IResult? Fehler)> PruefenAsync(ZettelRequest req, Guid? zettelId, VereinDbContext db, Vereinszeit zeit,
        CancellationToken ct)
    {
        var fehler = new Dictionary<string, string[]>();
        var fruehestens = new DateOnly(zeit.Heute.Year - 1, 1, 1);
        bool DatumOk(DateOnly d) => d <= zeit.Heute && d >= fruehestens;
        var bezeichnung = (req.Bezeichnung ?? "").Trim();
        var bemerkung = (req.Bemerkung ?? "").Trim();
        if (bezeichnung.Length is 0 or > 300)
        {
            fehler["bezeichnung"] = ["Bitte angeben, wofür der Zettel ist (z. B. „Arbeitsdienst Kranen“)."];
        }

        if (!DatumOk(req.Datum))
        {
            fehler["datum"] = ["Datum nicht in der Zukunft und höchstens im Vorjahr."];
        }

        if (bemerkung.Length > 1000)
        {
            fehler["bemerkung"] = ["Bemerkung höchstens 1000 Zeichen."];
        }

        var zeilen = req.Zeilen ?? [];
        if (zeilen.Count == 0)
        {
            fehler["zeilen"] = ["Bitte mindestens eine Zeile eintragen."];
        }
        else if (zeilen.Count > Stundenzettel.MaxZeilen)
        {
            fehler["zeilen"] = [$"Höchstens {Stundenzettel.MaxZeilen} Zeilen je Zettel."];
        }

        if (fehler.Count > 0)
        {
            return (null, Results.ValidationProblem(fehler));
        }

        if (req.TerminId is { } tid && !await db.Termine.AnyAsync(t => t.Id == tid && t.Kategorie == Arbeitsdienste.Kategorie, ct))
        {
            return (null, Results.ValidationProblem(new Dictionary<string, string[]> { ["terminId"] = ["Arbeitsdienst nicht gefunden."] }));
        }

        var ids = zeilen.Select(x => x.MitgliedId).Distinct().ToList();
        var namen = await db.Mitglieder.Where(m => ids.Contains(m.Id))
            .ToDictionaryAsync(m => m.Id, m => $"{m.Vorname} {m.Nachname}", ct);
        var ergebnis = new List<(ZeileRequest, DateOnly, decimal, string)>();
        for (var i = 0; i < zeilen.Count; i++)
        {
            var zeile = zeilen[i];
            var nr = $"Zeile {i + 1}";
            var datum = zeile.Datum ?? req.Datum;
            var taetigkeit = (zeile.Taetigkeit ?? "").Trim();
            taetigkeit = taetigkeit.Length == 0 ? bezeichnung : taetigkeit;
            if (!namen.TryGetValue(zeile.MitgliedId, out var name))
            {
                fehler[$"zeilen.{i}.mitglied"] = [$"{nr}: Bitte ein Mitglied auswählen."];
            }
            else if (zeile.Stunden < 0.25m || zeile.Stunden > Arbeitseinsatz.MaxStundenJeEinsatz)
            {
                fehler[$"zeilen.{i}.stunden"] = [$"{nr} ({name}): zwischen 0,25 und {ArbeitsstundenModul.Std(Arbeitseinsatz.MaxStundenJeEinsatz)} Stunden."];
            }
            else if (!DatumOk(datum))
            {
                fehler[$"zeilen.{i}.datum"] = [$"{nr} ({name}): Datum nicht in der Zukunft und höchstens im Vorjahr."];
            }
            else if (taetigkeit.Length > 300)
            {
                fehler[$"zeilen.{i}.taetigkeit"] = [$"{nr} ({name}): Tätigkeit höchstens 300 Zeichen."];
            }
            else if (ergebnis.Any(x => x.Item1.MitgliedId == zeile.MitgliedId && x.Item2 == datum))
            {
                fehler[$"zeilen.{i}.mitglied"] = [$"{nr}: {name} steht für den {Historie.Tag(datum)} schon auf dem Zettel."];
            }

            ergebnis.Add((zeile, datum, Math.Round(zeile.Stunden * 4, MidpointRounding.AwayFromZero) / 4, taetigkeit));
        }

        if (fehler.Count > 0)
        {
            return (null, Results.ValidationProblem(fehler));
        }

        // Zum Arbeitsdienst darf es je Mitglied nur einen gültigen Eintrag geben (wie bei Einreichen/Erfassen am Dienst).
        if (req.TerminId is { } termin)
        {
            var doppelt = await db.Arbeitseinsaetze.Where(e => e.TerminId == termin && ids.Contains(e.MitgliedId)
                    && e.Status != EinsatzStatus.Abgelehnt && (zettelId == null || e.StundenzettelId != zettelId))
                .Select(e => e.MitgliedId).Distinct().ToListAsync(ct);
            if (doppelt.Count > 0)
            {
                return (null, Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["zeilen"] = [$"Bereits Stunden zu diesem Arbeitsdienst eingereicht oder erfasst: {string.Join(", ", doppelt.Select(d => namen[d]))}. "
                        + "Bitte diese Zeilen entfernen und die Einreichungen unter „Zu prüfen“ bzw. am Arbeitsdienst bearbeiten."],
                }));
            }
        }

        return (new Geprueft(bezeichnung, bemerkung, ergebnis), null);
    }

    private static string Zettel(string bezeichnung) => $"Stundenzettel „{bezeichnung}“";

    private static Arbeitseinsatz Neu(Stundenzettel s, (ZeileRequest Req, DateOnly Datum, decimal Stunden, string Taetigkeit) z, Guid kontoId,
        DateTimeOffset jetzt) => new()
        {
            MitgliedId = z.Req.MitgliedId, Datum = z.Datum, Stunden = z.Stunden, Taetigkeit = z.Taetigkeit, TerminId = s.TerminId,
            StundenzettelId = s.Id, Status = EinsatzStatus.Bestaetigt, ErfasstVon = kontoId, GeprueftVon = kontoId, GeprueftAm = jetzt,
        };

    private static async Task<IResult> AnlegenAsync(ZettelRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var (ok, fehler) = await PruefenAsync(req, null, db, zeit, ct);
        if (ok is null)
        {
            return fehler!;
        }

        var kontoId = user.KontoId();
        var s = new Stundenzettel
        {
            Datum = req.Datum, Bezeichnung = ok.Bezeichnung, TerminId = req.TerminId, Bemerkung = ok.Bemerkung, ErfasstVon = kontoId, ErfasstAm = zeit.Jetzt,
        };
        db.Stundenzettel.Add(s);
        foreach (var (z, i) in ok.Zeilen.Select((z, i) => (z, i)))
        {
            var e = Neu(s, z, kontoId, zeit.Jetzt);
            e.ZettelZeile = i + 1;
            db.Arbeitseinsaetze.Add(e);
            Historie.Eintragen(db, e.MitgliedId, e.Datum, EreignisArt.Arbeitsstunden,
                $"{ArbeitsstundenModul.Std(e.Stunden)} Arbeitsstunden bestätigt ({Zettel(s.Bezeichnung)}): {e.Taetigkeit}.", kontoId, zeit.Jetzt);
        }

        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/arbeitsstunden/zettel/{s.Id}", new { s.Id, Zeilen = ok.Zeilen.Count, Stunden = ok.Zeilen.Sum(z => z.Stunden) });
    }

    private static async Task<IResult> AendernAsync(Guid id, ZettelRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        CancellationToken ct)
    {
        var s = await db.Stundenzettel.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (s is null)
        {
            return Results.NotFound();
        }

        var (ok, fehler) = await PruefenAsync(req, id, db, zeit, ct);
        if (ok is null)
        {
            return fehler!;
        }

        var kontoId = user.KontoId();
        var jetzt = zeit.Jetzt;
        var vorhanden = await db.Arbeitseinsaetze.Where(e => e.StundenzettelId == id).ToListAsync(ct);
        var bleibt = ok.Zeilen.Where(z => z.Req.Id is not null).Select(z => z.Req.Id!.Value).ToHashSet();
        if (bleibt.Except(vorhanden.Select(e => e.Id)).Any())
        {
            return Results.Problem("Der Zettel wurde inzwischen geändert. Bitte neu laden.", statusCode: StatusCodes.Status409Conflict);
        }

        var zettel = Zettel(ok.Bezeichnung);
        foreach (var e in vorhanden.Where(e => !bleibt.Contains(e.Id)))
        {
            if (e.Status == EinsatzStatus.Bestaetigt)
            {
                Historie.Eintragen(db, e.MitgliedId, zeit.Heute, EreignisArt.Arbeitsstunden,
                    $"{ArbeitsstundenModul.Std(e.Stunden)} Arbeitsstunden vom {Historie.Tag(e.Datum)} aus dem {zettel} entfernt ({e.Taetigkeit}).", kontoId, jetzt);
            }

            db.Arbeitseinsaetze.Remove(e);
        }

        s.Datum = req.Datum;
        s.Bezeichnung = ok.Bezeichnung;
        s.Bemerkung = ok.Bemerkung;
        s.TerminId = req.TerminId;
        s.GeaendertAm = jetzt;
        foreach (var (z, i) in ok.Zeilen.Select((z, i) => (z, i)))
        {
            var e = z.Req.Id is { } eid ? vorhanden.First(x => x.Id == eid) : null;
            if (e is null)
            {
                e = Neu(s, z, kontoId, jetzt);
                e.ZettelZeile = i + 1;
                db.Arbeitseinsaetze.Add(e);
                Historie.Eintragen(db, e.MitgliedId, e.Datum, EreignisArt.Arbeitsstunden,
                    $"{ArbeitsstundenModul.Std(e.Stunden)} Arbeitsstunden bestätigt ({zettel}): {e.Taetigkeit}.", kontoId, jetzt);
                continue;
            }

            var aenderung = new List<string>();
            var vorherMitglied = e.MitgliedId;
            if (e.MitgliedId != z.Req.MitgliedId)
            {
                // Falsches Mitglied korrigiert: beim alten zurücknehmen, beim neuen eintragen.
                Historie.Eintragen(db, e.MitgliedId, zeit.Heute, EreignisArt.Arbeitsstunden,
                    $"{ArbeitsstundenModul.Std(e.Stunden)} Arbeitsstunden vom {Historie.Tag(e.Datum)} aus dem {zettel} entfernt (anderes Mitglied).", kontoId, jetzt);
                Historie.Eintragen(db, z.Req.MitgliedId, z.Datum, EreignisArt.Arbeitsstunden,
                    $"{ArbeitsstundenModul.Std(z.Stunden)} Arbeitsstunden bestätigt ({zettel}): {z.Taetigkeit}.", kontoId, jetzt);
                e.MitgliedId = z.Req.MitgliedId;
            }
            else
            {
                if (e.Stunden != z.Stunden)
                {
                    aenderung.Add($"Stunden {ArbeitsstundenModul.Std(e.Stunden)} → {ArbeitsstundenModul.Std(z.Stunden)}");
                }

                if (e.Datum != z.Datum)
                {
                    aenderung.Add($"Datum {Historie.Tag(e.Datum)} → {Historie.Tag(z.Datum)}");
                }

                if (e.Taetigkeit != z.Taetigkeit)
                {
                    aenderung.Add($"Tätigkeit „{e.Taetigkeit}“ → „{z.Taetigkeit}“");
                }

                if (e.Status != EinsatzStatus.Bestaetigt)
                {
                    aenderung.Add("wieder bestätigt");
                }

                if (aenderung.Count > 0)
                {
                    Historie.Eintragen(db, e.MitgliedId, z.Datum, EreignisArt.Arbeitsstunden, $"{zettel} korrigiert: {string.Join("; ", aenderung)}.", kontoId, jetzt);
                }
            }

            if (aenderung.Count > 0 || e.MitgliedId != vorherMitglied)
            {
                e.GeprueftVon = kontoId;
                e.GeprueftAm = jetzt;
            }

            e.ZettelZeile = i + 1;
            e.Datum = z.Datum;
            e.Stunden = z.Stunden;
            e.Taetigkeit = z.Taetigkeit;
            e.TerminId = s.TerminId;
            e.Status = EinsatzStatus.Bestaetigt;
            e.Begruendung = string.Empty;
        }

        await db.SaveChangesAsync(ct);
        return Results.Ok(await DtoAsync(db, s, ct));
    }

    private static async Task<IResult> LoeschenAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var s = await db.Stundenzettel.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (s is null)
        {
            return Results.NotFound();
        }

        var kontoId = user.KontoId();
        foreach (var e in await db.Arbeitseinsaetze.Where(e => e.StundenzettelId == id).ToListAsync(ct))
        {
            if (e.Status == EinsatzStatus.Bestaetigt)
            {
                Historie.Eintragen(db, e.MitgliedId, zeit.Heute, EreignisArt.Arbeitsstunden,
                    $"{Zettel(s.Bezeichnung)} gelöscht: Bestätigung über {ArbeitsstundenModul.Std(e.Stunden)} Std. vom {Historie.Tag(e.Datum)} zurückgenommen.",
                    kontoId, zeit.Jetzt);
            }

            db.Arbeitseinsaetze.Remove(e);
        }

        db.Stundenzettel.Remove(s);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }
}
