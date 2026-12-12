using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Auth;
using Verein.Api.Plattform;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Ki;

/// <summary>
/// Verwaltung → KI-Assistent (Recht <c>system.ki</c>): Anbieter (Mistral, OpenAI, Anthropic), API-Schlüssel, Modell,
/// an/aus und Tageslimit je Benutzer. Der Schlüssel wird wie das SMTP-Kennwort mit Data Protection verschlüsselt und nie
/// zurückgegeben. „Verbindung testen“ schickt ausdrücklich eine kurze Testfrage an den Anbieter.
/// </summary>
public static class KiVerwaltung
{
    public sealed record AnbieterDto(string Key, string Name, string StandardModell);

    public sealed record EinstellungDto(bool Aktiv, string Anbieter, string Modell, string WirksamesModell, bool SchluesselGesetzt,
        bool SchluesselUnlesbar, int TagesLimit, int AnfragenHeute, IReadOnlyList<AnbieterDto> Anbieterliste, string? GeaendertVon,
        DateTimeOffset? GeaendertAm);

    public sealed record EinstellungRequest(bool Aktiv, string? Anbieter, string? Modell, string? Schluessel, bool SchluesselLoeschen, int TagesLimit);

    public sealed record TestErgebnis(bool Ok, string Meldung);

    /// <summary>Gültiger Zugang oder der Grund, warum es keinen gibt.</summary>
    public sealed record Stand(KiZugang? Zugang, string? Grund, int TagesLimit);

    public static async Task<Stand> ZugangAsync(VereinDbContext db, GeheimnisSchutz schutz, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(schutz);
        var e = await db.KiEinstellungen.AsNoTracking().FirstOrDefaultAsync(x => x.Id == KiEinstellung.EinzigeId, ct);
        if (e is null || !e.Aktiv)
        {
            return new Stand(null, "Der KI-Assistent ist ausgeschaltet.", e?.TagesLimit ?? 0);
        }

        var schluessel = schutz.Lesen(GeheimnisSchutz.KiSchluessel, e.SchluesselGeschuetzt);
        return schluessel is null
            ? new Stand(null, "Für den KI-Assistenten ist kein (lesbarer) API-Schlüssel hinterlegt.", e.TagesLimit)
            : new Stand(new KiZugang(e.Anbieter, KiAnbieter.Modell(e.Anbieter, e.Modell), schluessel), null, e.TagesLimit);
    }

    private static async Task<IResult> LesenAsync(VereinDbContext db, GeheimnisSchutz schutz, Vereinszeit zeit, CancellationToken ct)
    {
        var e = await db.KiEinstellungen.AsNoTracking().FirstOrDefaultAsync(x => x.Id == KiEinstellung.EinzigeId, ct) ?? new KiEinstellung();
        var von = e.GeaendertVon is { } k ? await db.Konten.Where(x => x.Id == k).Select(x => x.Name).FirstOrDefaultAsync(ct) : null;
        var heute = zeit.Heute;
        var anfragen = await db.KiNutzung.Where(n => n.Tag == heute).SumAsync(n => n.Anfragen, ct);
        var gesetzt = e.SchluesselGeschuetzt.Length > 0;
        return Results.Ok(new EinstellungDto(e.Aktiv, e.Anbieter, e.Modell, KiAnbieter.Modell(e.Anbieter, e.Modell), gesetzt,
            gesetzt && schutz.Lesen(GeheimnisSchutz.KiSchluessel, e.SchluesselGeschuetzt) is null, e.TagesLimit, anfragen,
            [.. KiAnbieter.Alle.Select(a => new AnbieterDto(a, KiAnbieter.Name(a), KiAnbieter.StandardModell(a)))], von, e.GeaendertAm));
    }

    private static Dictionary<string, string[]> Pruefen(EinstellungRequest req)
    {
        var f = new Dictionary<string, string[]>();
        if (req.Anbieter is null || !KiAnbieter.Alle.Contains(req.Anbieter)) f["anbieter"] = ["Bitte Mistral, OpenAI oder Anthropic wählen."];
        var modell = req.Modell?.Trim() ?? "";
        if (modell.Length > 100 || modell.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))) f["modell"] = ["Modellname ohne Leerzeichen, höchstens 100 Zeichen."];
        if ((req.Schluessel?.Length ?? 0) > 1000 || (req.Schluessel?.Any(char.IsWhiteSpace) ?? false)) f["schluessel"] = ["Ungültiger API-Schlüssel."];
        if (req.TagesLimit is < 0 or > 10_000) f["tagesLimit"] = ["0 (unbegrenzt) bis 10.000 Fragen je Benutzer und Tag."];
        return f;
    }

    private static async Task<IResult> SpeichernAsync(EinstellungRequest req, ClaimsPrincipal user, VereinDbContext db, GeheimnisSchutz schutz,
        Vereinszeit zeit, CancellationToken ct)
    {
        var fehler = Pruefen(req);
        if (fehler.Count > 0)
        {
            return Results.ValidationProblem(fehler);
        }

        var e = await db.KiEinstellungen.FirstOrDefaultAsync(x => x.Id == KiEinstellung.EinzigeId, ct);
        if (e is null)
        {
            e = new KiEinstellung();
            db.KiEinstellungen.Add(e);
        }

        e.Aktiv = req.Aktiv;
        e.Anbieter = req.Anbieter!;
        e.Modell = req.Modell?.Trim() ?? "";
        e.TagesLimit = req.TagesLimit;
        if (req.SchluesselLoeschen)
        {
            e.SchluesselGeschuetzt = "";
        }
        else if (!string.IsNullOrEmpty(req.Schluessel))
        {
            e.SchluesselGeschuetzt = schutz.Schuetzen(GeheimnisSchutz.KiSchluessel, req.Schluessel);
        }

        e.GeaendertVon = user.KontoId();
        e.GeaendertAm = zeit.Jetzt;
        await db.SaveChangesAsync(ct);
        return await LesenAsync(db, schutz, zeit, ct);
    }

    /// <summary>Kurze Testfrage mit den Werten im Formular (leerer Schlüssel = gespeicherter). Ausdrückliche Admin-Aktion.</summary>
    private static async Task<IResult> TestenAsync(EinstellungRequest req, VereinDbContext db, GeheimnisSchutz schutz, IKiClientFabrik fabrik,
        CancellationToken ct)
    {
        var fehler = Pruefen(req);
        if (fehler.Count > 0)
        {
            return Results.ValidationProblem(fehler);
        }

        var schluessel = req.SchluesselLoeschen ? null : !string.IsNullOrEmpty(req.Schluessel) ? req.Schluessel
            : schutz.Lesen(GeheimnisSchutz.KiSchluessel,
                await db.KiEinstellungen.Where(x => x.Id == KiEinstellung.EinzigeId).Select(x => x.SchluesselGeschuetzt).FirstOrDefaultAsync(ct));
        if (string.IsNullOrEmpty(schluessel))
        {
            return Results.Ok(new TestErgebnis(false, "Kein API-Schlüssel eingetragen."));
        }

        var zugang = new KiZugang(req.Anbieter!, KiAnbieter.Modell(req.Anbieter!, req.Modell), schluessel);
        try
        {
            var antwort = await fabrik.Erzeugen(zugang).AntwortAsync("Antworte nur mit dem Wort OK.", "Verbindungstest", ct);
            return Results.Ok(new TestErgebnis(true,
                $"{KiAnbieter.Name(zugang.Anbieter)} antwortet (Modell {zugang.Modell}): „{(antwort.Length > 80 ? antwort[..80] + "…" : antwort)}“"));
        }
        catch (Exception ex) when (ex is KiAnbieterException or HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return Results.Ok(new TestErgebnis(false, $"Fehler: {ex.Message}"));
        }
    }

    public static void Map(RouteGroupBuilder g)
    {
        g.MapGet("/", LesenAsync);
        g.MapPut("/", SpeichernAsync);
        g.MapPost("/test", TestenAsync);
    }
}
