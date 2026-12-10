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
/// Schlüsselverwaltung: Tore (Haupttor, Steganlage, Clubhaus …) und welches Mitglied welches Tor öffnen darf – je Tor einzeln,
/// mit Schlüssel- bzw. Chipnummer und von/bis. Sehen dürfen alles Inhaber von <c>schluessel.lesen</c>, freischalten
/// <c>schluessel.bearbeiten</c>; jedes Mitglied sieht seine eigenen Freischaltungen. Ausgabe und Rückgabe stehen auch in der
/// Mitgliederhistorie.
/// </summary>
public sealed class SchluesselModul : IVereinModul
{
    public string Key => "schluessel";

    public string Name => "Schlüssel & Tore";

    public sealed record TorDto(Guid Id, string Name, string Beschreibung, bool Aktiv, int Reihenfolge, int Freigeschaltet);

    public sealed record TorRequest(string? Name, string? Beschreibung, bool? Aktiv, int? Reihenfolge);

    /// <summary>Eine Freischaltung, je nach Sicht mit Tor oder Mitglied. <c>Ausgetreten</c>: Mitglied hat den Verein verlassen.</summary>
    public sealed record FreischaltungDto(
        Guid Id, Guid TorId, string Tor, Guid MitgliedId, string Name, int Mitgliedsnummer, DateOnly Von, DateOnly? Bis, string Schluessel,
        string Bemerkung, bool Aktiv, bool Ausgetreten);

    public sealed record TorDetail(TorDto Tor, IReadOnlyList<FreischaltungDto> Freischaltungen);

    public sealed record MitgliedSchluessel(IReadOnlyList<TorDto> Tore, IReadOnlyList<FreischaltungDto> Freischaltungen);

    public sealed record FreischaltenRequest(Guid TorId, Guid MitgliedId, DateOnly? Von, DateOnly? Bis, string? Schluessel, string? Bemerkung);

    public sealed record AendernRequest(DateOnly Von, DateOnly? Bis, string? Schluessel, string? Bemerkung);

    public sealed record BeendenRequest(DateOnly? Bis);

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

        group.MapPost("/freischaltungen", FreischaltenAsync).RequireRecht(Rechte.SchluesselBearbeiten);
        group.MapPut("/freischaltungen/{id:guid}", AendernAsync).RequireRecht(Rechte.SchluesselBearbeiten);
        group.MapPost("/freischaltungen/{id:guid}/beenden", BeendenAsync).RequireRecht(Rechte.SchluesselBearbeiten);
        group.MapDelete("/freischaltungen/{id:guid}", LoeschenAsync).RequireRecht(Rechte.SchluesselBearbeiten);
    }

    private static Dictionary<string, string[]> Fehler(string feld, string text) => new() { [feld] = [text] };

    private static IQueryable<TorDto> Tore(VereinDbContext db, IQueryable<Tor> q, DateOnly heute) =>
        from t in q.AsNoTracking()
        orderby t.Aktiv descending, t.Reihenfolge, t.Name
        select new TorDto(t.Id, t.Name, t.Beschreibung, t.Aktiv, t.Reihenfolge,
            db.TorFreischaltungen.Count(f => f.TorId == t.Id && f.Von <= heute && (f.Bis == null || f.Bis >= heute)));

    private static IQueryable<FreischaltungDto> Freischaltungen(VereinDbContext db, IQueryable<TorFreischaltung> q, DateOnly heute) =>
        from f in q.AsNoTracking()
        join t in db.Tore on f.TorId equals t.Id
        join m in db.Mitglieder on f.MitgliedId equals m.Id
        select new FreischaltungDto(f.Id, t.Id, t.Name, m.Id, m.Vorname + " " + m.Nachname, m.Mitgliedsnummer, f.Von, f.Bis, f.Schluessel,
            f.Bemerkung, f.Von <= heute && (f.Bis == null || f.Bis >= heute), m.Austritt != null && m.Austritt < heute);

    private static async Task<IResult> ToreAsync(VereinDbContext db, Vereinszeit zeit, CancellationToken ct) =>
        Results.Ok(await Tore(db, db.Tore, zeit.Heute).ToListAsync(ct));

    private static async Task<IResult> TorAsync(Guid id, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        if (await Tore(db, db.Tore.Where(t => t.Id == id), zeit.Heute).FirstOrDefaultAsync(ct) is not { } tor)
        {
            return Results.NotFound();
        }

        // Aktuelle zuerst (nach Name), dann künftige, dann beendete (neueste zuerst).
        var liste = await Freischaltungen(db, db.TorFreischaltungen.Where(f => f.TorId == id), zeit.Heute).ToListAsync(ct);
        return Results.Ok(new TorDetail(tor, Sortiert(liste, zeit.Heute)));
    }

    private static List<FreischaltungDto> Sortiert(IEnumerable<FreischaltungDto> liste, DateOnly heute) =>
        [.. liste.OrderBy(f => f.Aktiv ? 0 : f.Von > heute ? 1 : 2)
            .ThenBy(f => f.Aktiv || f.Von > heute ? f.Name : "")
            .ThenByDescending(f => f.Bis)
            .ThenBy(f => f.Tor)];

    internal static async Task<MitgliedSchluessel> FuerMitgliedAsync(VereinDbContext db, Guid mitgliedId, DateOnly heute, CancellationToken ct)
    {
        var tore = await Tore(db, db.Tore.Where(t => t.Aktiv), heute).ToListAsync(ct);
        var liste = await Freischaltungen(db, db.TorFreischaltungen.Where(f => f.MitgliedId == mitgliedId), heute).ToListAsync(ct);
        return new MitgliedSchluessel(tore, Sortiert(liste, heute));
    }

    private static async Task<IResult> TorSpeichernAsync(Guid? id, TorRequest req, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var name = req.Name?.Trim() ?? "";
        if (name.Length == 0 || name.Length > Tor.MaxName)
        {
            return Results.ValidationProblem(Fehler("name", $"Bitte einen Namen angeben (höchstens {Tor.MaxName} Zeichen)."));
        }

        var beschreibung = req.Beschreibung?.Trim() ?? "";
        if (beschreibung.Length > Tor.MaxBeschreibung)
        {
            return Results.ValidationProblem(Fehler("beschreibung", $"Die Beschreibung darf höchstens {Tor.MaxBeschreibung} Zeichen haben."));
        }

        var andere = await db.Tore.Where(t => t.Id != id).Select(t => t.Name).ToListAsync(ct);
        if (andere.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            return Results.ValidationProblem(Fehler("name", $"Ein Tor „{name}“ gibt es schon."));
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

        if (await db.TorFreischaltungen.AnyAsync(f => f.TorId == id, ct))
        {
            return Results.Problem("Für dieses Tor gibt es Freischaltungen. Bitte das Tor stilllegen statt löschen – so bleibt nachvollziehbar, "
                + "wer Schlüssel hatte.", statusCode: StatusCodes.Status409Conflict);
        }

        db.Tore.Remove(tor);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static string Nr(string schluessel) => schluessel.Length > 0 ? $" (Schlüssel/Chip {schluessel})" : "";

    private static IResult? Pruefen(DateOnly von, DateOnly? bis, string schluessel, string bemerkung)
    {
        if (bis is { } b && b < von)
        {
            return Results.ValidationProblem(Fehler("bis", "„Bis“ darf nicht vor „Von“ liegen."));
        }

        if (schluessel.Length > TorFreischaltung.MaxSchluessel)
        {
            return Results.ValidationProblem(Fehler("schluessel", $"Die Nummer darf höchstens {TorFreischaltung.MaxSchluessel} Zeichen haben."));
        }

        return bemerkung.Length > TorFreischaltung.MaxBemerkung
            ? Results.ValidationProblem(Fehler("bemerkung", $"Die Bemerkung darf höchstens {TorFreischaltung.MaxBemerkung} Zeichen haben."))
            : null;
    }

    /// <summary>Überschneidet sich der Zeitraum mit einer anderen Freischaltung desselben Mitglieds für dasselbe Tor?</summary>
    private static Task<bool> UeberschneidetAsync(VereinDbContext db, Guid torId, Guid mitgliedId, Guid? ausser, DateOnly von, DateOnly? bis,
        CancellationToken ct) =>
        db.TorFreischaltungen.AnyAsync(f => f.TorId == torId && f.MitgliedId == mitgliedId && f.Id != ausser
            && (f.Bis == null || f.Bis >= von) && (bis == null || f.Von <= bis), ct);

    private static async Task<IResult> FreischaltenAsync(FreischaltenRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        CancellationToken ct)
    {
        var tor = await db.Tore.AsNoTracking().FirstOrDefaultAsync(t => t.Id == req.TorId, ct);
        if (tor is null || !tor.Aktiv)
        {
            return Results.ValidationProblem(Fehler("torId", "Bitte ein (nicht stillgelegtes) Tor wählen."));
        }

        var m = await db.Mitglieder.AsNoTracking().FirstOrDefaultAsync(x => x.Id == req.MitgliedId, ct);
        if (m is null)
        {
            return Results.ValidationProblem(Fehler("mitgliedId", "Bitte ein Mitglied wählen."));
        }

        var von = req.Von ?? zeit.Heute;
        var schluessel = req.Schluessel?.Trim() ?? "";
        var bemerkung = req.Bemerkung?.Trim() ?? "";
        if (Pruefen(von, req.Bis, schluessel, bemerkung) is { } fehler)
        {
            return fehler;
        }

        var name = $"{m.Vorname} {m.Nachname}";
        if (await UeberschneidetAsync(db, tor.Id, m.Id, null, von, req.Bis, ct))
        {
            return Results.Problem($"{name} ist für „{tor.Name}“ in diesem Zeitraum schon freigeschaltet.", statusCode: StatusCodes.Status409Conflict);
        }

        db.TorFreischaltungen.Add(new TorFreischaltung
        {
            TorId = tor.Id, MitgliedId = m.Id, Von = von, Bis = req.Bis, Schluessel = schluessel, Bemerkung = bemerkung,
        });
        var bis = req.Bis is { } b ? $" bis {Historie.Tag(b)}" : "";
        Historie.Eintragen(db, m.Id, von, EreignisArt.Schluessel, $"Für „{tor.Name}“ freigeschaltet ab {Historie.Tag(von)}{bis}{Nr(schluessel)}.",
            user.KontoId(), zeit.Jetzt);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> AendernAsync(Guid id, AendernRequest req, VereinDbContext db, CancellationToken ct)
    {
        var f = await db.TorFreischaltungen.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (f is null)
        {
            return Results.NotFound();
        }

        var schluessel = req.Schluessel?.Trim() ?? "";
        var bemerkung = req.Bemerkung?.Trim() ?? "";
        if (Pruefen(req.Von, req.Bis, schluessel, bemerkung) is { } fehler)
        {
            return fehler;
        }

        if (await UeberschneidetAsync(db, f.TorId, f.MitgliedId, f.Id, req.Von, req.Bis, ct))
        {
            return Results.Problem("Der Zeitraum überschneidet sich mit einer anderen Freischaltung für dieses Tor.",
                statusCode: StatusCodes.Status409Conflict);
        }

        // Korrekturen (Tippfehler in der Nummer, Datum) stehen im Änderungsprotokoll, nicht in der Mitgliederhistorie.
        f.Von = req.Von;
        f.Bis = req.Bis;
        f.Schluessel = schluessel;
        f.Bemerkung = bemerkung;
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> BeendenAsync(Guid id, BeendenRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        CancellationToken ct)
    {
        var f = await db.TorFreischaltungen.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (f is null)
        {
            return Results.NotFound();
        }

        var bis = req.Bis ?? zeit.Heute;
        if (bis < f.Von.AddDays(-1) || (f.Bis is { } alt && bis > alt))
        {
            return Results.ValidationProblem(Fehler("bis", "Das Ende muss im Zeitraum der Freischaltung liegen."));
        }

        f.Bis = bis;
        var tor = await db.Tore.Where(t => t.Id == f.TorId).Select(t => t.Name).FirstAsync(ct);
        var rueckgabe = f.Schluessel.Length > 0 ? $", Schlüssel/Chip {f.Schluessel} zurück" : "";
        Historie.Eintragen(db, f.MitgliedId, bis, EreignisArt.Schluessel, $"Freischaltung für „{tor}“ zum {Historie.Tag(bis)} beendet{rueckgabe}.",
            user.KontoId(), zeit.Jetzt);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>Nur für Fehleingaben: eine Freischaltung ganz entfernen (das Änderungsprotokoll behält sie).</summary>
    private static async Task<IResult> LoeschenAsync(Guid id, VereinDbContext db, CancellationToken ct)
    {
        var f = await db.TorFreischaltungen.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (f is null)
        {
            return Results.NotFound();
        }

        db.TorFreischaltungen.Remove(f);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }
}
