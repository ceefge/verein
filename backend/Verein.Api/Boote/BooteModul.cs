using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Auth;
using Verein.Api.Hafen;
using Verein.Api.Modulsystem;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Boote;

/// <summary>
/// Boote der Mitglieder und des Vereins – unabhängig davon, ob sie auf einem Vereinsplatz liegen. Eigenes Modul, damit ein
/// Verein Boote auch ohne Hafenverwaltung führen kann; „Hafen &amp; Halle“ baut darauf auf.
/// Jedes Mitglied sieht Name, Länge, Eigner und Bilder (<see cref="HafenModul.BootKurzDto"/>); alle weiteren Daten
/// brauchen <c>boote.lesen</c> (bzw. Eigner oder Bootsmann), Ändern <c>boote.bearbeiten</c> (bzw. Bootsmann).
/// </summary>
public sealed class BooteModul : IVereinModul
{
    public string Key => "boote";

    public string Name => "Boote";

    public void MapEndpoints(RouteGroupBuilder group)
    {
        ArgumentNullException.ThrowIfNull(group);
        group.MapGet("", HafenModul.BooteAsync).RequireRecht(Rechte.BooteLesen);
        group.MapGet("/uebersicht", UebersichtAsync);
        group.MapGet("/{id:guid}/kurz", KurzAsync);
        group.MapGet("/liste.pdf", Liegeplatzabrechnung.BootslisteAsync).RequireRecht(Rechte.BooteLesen);
        group.MapPost("", (HafenModul.BootRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct) =>
            HafenModul.BootSpeichernAsync(null, req, user, db, zeit, ct)).RequireRecht(Rechte.BooteBearbeiten);
        // Bearbeiten dürfen Boote-Bearbeiter und die Bootsleute des Bootes (Prüfung in BootSpeichernAsync).
        group.MapPut("/{id:guid}", (Guid id, HafenModul.BootRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct) =>
            HafenModul.BootSpeichernAsync(id, req, user, db, zeit, ct));
        BootAkte.Map(group);
        Haftpflicht.Map(group);
        Fremdboote.Map(group);
        Beschreibung.Map(group);
        Bord.Map(group);
        Positionen.Map(group);
        Fahrten.Map(group);
        Polare.Map(group);
        Reservierungen.Map(group);
    }

    private static IQueryable<HafenModul.BootKurzDto> Kurz(VereinDbContext db, IQueryable<Core.Hafen.Boot> q) =>
        from b in q.AsNoTracking()
        join m in db.Mitglieder on b.EignerId equals (Guid?)m.Id into mm
        orderby b.Name
        from m in mm.DefaultIfEmpty()
        select new HafenModul.BootKurzDto(b.Id, b.Name, b.Laenge,
            m != null ? m.Vorname + " " + m.Nachname : b.Fremdboot ? (b.FremdEigner != "" ? b.FremdEigner : BootAkte.Vereinsfremd) : BootAkte.Verein,
            b.Vereinsboot,
            db.Bilder.Where(x => x.ObjektTyp == Bild.Boot && x.ObjektId == b.Id && x.Hauptbild).Select(x => (Guid?)x.Id).FirstOrDefault(), b.Fremdboot,
            b.Reservierbar);

    internal static async Task<IResult> UebersichtAsync(string? suche, VereinDbContext db, CancellationToken ct)
    {
        var q = db.Boote.AsQueryable();
        if (!string.IsNullOrWhiteSpace(suche))
        {
            var muster = $"%{suche.Trim().Replace("%", "", StringComparison.Ordinal)}%";
            q = q.Where(b => EF.Functions.ILike(b.Name, muster)
                || db.Mitglieder.Any(m => m.Id == b.EignerId && EF.Functions.ILike(m.Vorname + " " + m.Nachname, muster)));
        }

        return Results.Ok(await Kurz(db, q).ToListAsync(ct));
    }

    private static async Task<IResult> KurzAsync(Guid id, VereinDbContext db, CancellationToken ct) =>
        await Kurz(db, db.Boote.Where(b => b.Id == id)).FirstOrDefaultAsync(ct) is { } b ? Results.Ok(b) : Results.NotFound();
}
