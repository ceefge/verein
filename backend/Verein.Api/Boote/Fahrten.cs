using System.Globalization;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Auth;
using Verein.Api.Hafen;
using Verein.Core.Hafen;
using Verein.Data;

namespace Verein.Api.Boote;

/// <summary>
/// Fahrten eines Bootes: jede aufgezeichnete Mitfahrt (Einsteigen bis Aussteigen, Handy-GPS in der App) mit Strecke, Fahrzeit,
/// Durchschnitts- und Höchstfahrt und wer an Bord war; für einen Zeitraum mit Summe. Beim Aussteigen entsteht dazu automatisch
/// ein Logbucheintrag des Aufzeichnenden (privat oder öffentlich nach seiner Einstellung), der bei nachgesendeten Punkten
/// aktualisiert wird, solange er ihn nicht selbst geändert hat.
/// Sichtbarkeit wie die Position (<see cref="Boot.AisTracking"/>): eigene Boote (Bearbeiten, an Bord) und öffentlich freigegebene
/// ganz; sonst nur Fahrten, bei denen man selbst an Bord war.
/// </summary>
public static class Fahrten
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    public sealed record FahrtDto(Guid Id, DateTimeOffset Ein, DateTimeOffset? Aus, DateTimeOffset Start, DateTimeOffset Ende, double Meter,
        int Sekunden, double? SchnittKn, double? MaxKn, IReadOnlyList<string> AnBord, string Aufgezeichnet);

    public sealed record FahrtenDto(DateOnly Von, DateOnly Bis, IReadOnlyList<FahrtDto> Fahrten, double Meter, int Sekunden, bool Alle);

    public static void Map(RouteGroupBuilder g) => g.MapGet("/{id:guid}/fahrten", ListeAsync);

    /// <summary>Beginn eines Tages in Vereinszeit.</summary>
    internal static DateTimeOffset Tagesbeginn(Vereinszeit zeit, DateOnly tag)
    {
        var d = tag.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(d, zeit.Zone.GetUtcOffset(d));
    }

    /// <summary>
    /// Was der Benutzer von den Fahrten des Bootes sieht: <c>Alle</c> = alle Fahrten; sonst nur die Mitfahrten (Ids) seines Mitglieds,
    /// mit denen sich eine Fahrt überschneiden muss. <c>null</c> = Boot unbekannt.
    /// </summary>
    internal static async Task<(bool Alle, Guid? MitgliedId)?> SichtAsync(VereinDbContext db, ClaimsPrincipal user, Guid bootId, Vereinszeit zeit,
        CancellationToken ct)
    {
        var boot = await db.Boote.AsNoTracking().Where(b => b.Id == bootId).Select(b => new { b.AisTracking }).FirstOrDefaultAsync(ct);
        if (boot is null)
        {
            return null;
        }

        var z = await BootAkte.ZugriffAsync(db, user, bootId, zeit.Heute, ct);
        var eigen = z is { } x && (x.Bearbeiten || x.AnBord);
        var kontoId = user.KontoId();
        var mitglied = await db.Mitglieder.AsNoTracking().Where(m => m.KontoId == kontoId).Select(m => (Guid?)m.Id).FirstOrDefaultAsync(ct);
        return (eigen || boot.AisTracking == AisTracking.Oeffentlich, mitglied);
    }

    /// <summary>Darf der Benutzer diese Fahrt sehen (für die Linie auf der Karte)?</summary>
    internal static async Task<bool> DarfSehenAsync(VereinDbContext db, ClaimsPrincipal user, Mitfahrt f, Vereinszeit zeit, CancellationToken ct)
    {
        if (await SichtAsync(db, user, f.BootId, zeit, ct) is not { } s)
        {
            return false;
        }

        if (s.Alle)
        {
            return true;
        }

        var ende = f.Aus ?? zeit.Jetzt;
        return s.MitgliedId is { } mid && await db.Mitfahrten.AnyAsync(m => m.BootId == f.BootId && m.MitgliedId == mid && m.Ein <= ende
            && (m.Aus == null || m.Aus >= f.Ein), ct);
    }

    private sealed record Punkt(Guid MitfahrtId, DateTimeOffset Zeit, DateTimeOffset? Bis, float Strecke, float? Fahrt, float? Genauigkeit);

    private sealed record Werte(DateTimeOffset Start, DateTimeOffset Ende, double Meter, int Sekunden, double? SchnittKn, double? MaxKn);

    private const double Kn = 1.943844;

    /// <summary>Strecke, Fahrzeit (ohne Lücken und Liegezeiten), Schnitt und Höchstfahrt aus den Punkten einer Fahrt (zeitlich sortiert).</summary>
    private static Werte Rechnen(IReadOnlyList<Punkt> p)
    {
        double meter = 0, sek = 0;
        for (var i = 1; i < p.Count; i++)
        {
            var d = (p[i].Zeit - (p[i - 1].Bis ?? p[i - 1].Zeit)).TotalSeconds;
            if (d < Positionen.Luecke.TotalSeconds)
            {
                sek += d;
            }

            meter += p[i].Strecke;
        }

        // Höchstfahrt aus der GPS-Geschwindigkeit genauer Punkte (Ausreißer ungenauer Punkte nicht mitnehmen).
        var max = p.Where(x => x.Fahrt is not null && (x.Genauigkeit ?? 0) <= 25).Select(x => (double)x.Fahrt!.Value).DefaultIfEmpty().Max();
        return new Werte(p[0].Zeit, p[^1].Bis ?? p[^1].Zeit, Math.Round(meter), (int)sek, sek >= 60 ? Math.Round(meter / sek * Kn, 1) : null,
            max > 0 ? Math.Round(max * Kn, 1) : null);
    }

    private static async Task<IResult> ListeAsync(Guid id, DateOnly? von, DateOnly? bis, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        CancellationToken ct)
    {
        if (await SichtAsync(db, user, id, zeit, ct) is not { } sicht)
        {
            return Results.NotFound();
        }

        var b = bis ?? zeit.Heute;
        var v = von ?? new DateOnly(b.Year, 1, 1);
        if (v > b)
        {
            (v, b) = (b, v);
        }

        var ab = Tagesbeginn(zeit, v);
        var vor = Tagesbeginn(zeit, b.AddDays(1));
        var jetzt = zeit.Jetzt;
        var fahrten = await db.Mitfahrten.AsNoTracking()
            .Where(f => f.BootId == id && f.Ein < vor && (f.Aus == null || f.Aus >= ab) && db.BootPositionen.Any(p => p.MitfahrtId == f.Id))
            .OrderByDescending(f => f.Ein).ToListAsync(ct);
        // Alle Mitfahrten des Bootes im Zeitraum: für „an Bord“ und, ohne volle Sicht, welche Fahrten man selbst mitgemacht hat.
        var leute = await (from f in db.Mitfahrten.AsNoTracking()
                           join m in db.Mitglieder on f.MitgliedId equals m.Id into mm
                           from m in mm.DefaultIfEmpty()
                           where f.BootId == id && f.Ein < vor && (f.Aus == null || f.Aus >= ab)
                           orderby f.Ein
                           select new { f.Id, f.MitgliedId, f.Ein, f.Aus, Name = m != null ? m.Vorname + " " + m.Nachname : f.Gast + " (Gast)" })
            .ToListAsync(ct);
        var ids = fahrten.Select(f => f.Id).ToList();
        var punkte = (await db.BootPositionen.AsNoTracking().Where(p => p.MitfahrtId != null && ids.Contains(p.MitfahrtId.Value)).OrderBy(p => p.Zeit)
                .Select(p => new Punkt(p.MitfahrtId!.Value, p.Zeit, p.Bis, p.Strecke, p.Fahrt, p.Genauigkeit)).ToListAsync(ct))
            .GroupBy(p => p.MitfahrtId).ToDictionary(g => g.Key, g => (IReadOnlyList<Punkt>)g.ToList());

        var liste = new List<FahrtDto>();
        foreach (var f in fahrten)
        {
            var ende = f.Aus ?? jetzt;
            var dabei = leute.Where(x => x.Ein <= ende && (x.Aus ?? jetzt) >= f.Ein).ToList();
            if (!sicht.Alle && (sicht.MitgliedId is not { } mid || !dabei.Any(x => x.MitgliedId == mid)))
            {
                continue;
            }

            if (!punkte.TryGetValue(f.Id, out var p))
            {
                continue;
            }

            var w = Rechnen(p);
            liste.Add(new FahrtDto(f.Id, f.Ein, f.Aus, w.Start, w.Ende, w.Meter, w.Sekunden, w.SchnittKn, w.MaxKn,
                dabei.Select(x => x.Name).Distinct().ToList(), dabei.FirstOrDefault(x => x.Id == f.Id)?.Name ?? ""));
        }

        return Results.Ok(new FahrtenDto(v, b, liste, liste.Sum(x => x.Meter), liste.Sum(x => x.Sekunden), sicht.Alle));
    }

    internal static string Dauer(int sekunden) => $"{sekunden / 3600}:{sekunden / 60 % 60:00} h";

    /// <summary>
    /// Logbucheintrag „Fahrt“ zur beendeten Mitfahrt anlegen oder (nachgesendete Punkte) aktualisieren; ohne Punkte keiner.
    /// Speichert nicht – das tut der Aufrufer.
    /// </summary>
    internal static async Task LogbuchAsync(VereinDbContext db, Mitfahrt f, Vereinszeit zeit, CancellationToken ct)
    {
        if (f.Aus is not { } aus)
        {
            return;
        }

        var p = await db.BootPositionen.AsNoTracking().Where(x => x.MitfahrtId == f.Id).OrderBy(x => x.Zeit)
            .Select(x => new Punkt(f.Id, x.Zeit, x.Bis, x.Strecke, x.Fahrt, x.Genauigkeit)).ToListAsync(ct);
        if (p.Count < 2)
        {
            return;
        }

        var w = Rechnen(p);
        var andere = await (from m in db.Mitfahrten
                            join mg in db.Mitglieder on m.MitgliedId equals mg.Id into mm
                            from mg in mm.DefaultIfEmpty()
                            where m.BootId == f.BootId && m.Id != f.Id && m.Ein <= aus && (m.Aus == null || m.Aus >= f.Ein)
                            orderby m.Ein
                            select mg != null ? mg.Vorname + " " + mg.Nachname : m.Gast + " (Gast)").Distinct().ToListAsync(ct);
        DateTimeOffset Lokal(DateTimeOffset t) => TimeZoneInfo.ConvertTime(t, zeit.Zone);
        var (s, e) = (Lokal(f.Ein), Lokal(aus));
        var wann = s.Date == e.Date
            ? $"{s.ToString("ddd dd.MM.yyyy", De)} {s:HH:mm}–{e:HH:mm}"
            : $"{s.ToString("dd.MM. HH:mm", De)} – {e.ToString("dd.MM.yyyy HH:mm", De)}";
        var werte = new List<string> { $"{(w.Meter / 1852).ToString("0.0", De)} sm", $"Fahrzeit {Dauer(w.Sekunden)}" };
        if (w.SchnittKn is { } sn)
        {
            werte.Add($"Ø {sn.ToString("0.0", De)} kn");
        }

        if (w.MaxKn is { } mx)
        {
            werte.Add($"max {mx.ToString("0.0", De)} kn");
        }

        var text = $"📡 Fahrt {wann}: {string.Join(", ", werte)}" + (andere.Count > 0 ? $" · mit {string.Join(", ", andere)}" : "");

        var eintrag = await db.BootEreignisse.FirstOrDefaultAsync(x => x.MitfahrtId == f.Id && x.Art == BootEreignisArt.Logbuch, ct)
            ?? db.BootEreignisse.Local.FirstOrDefault(x => x.MitfahrtId == f.Id && x.Art == BootEreignisArt.Logbuch);
        if (eintrag is not null)
        {
            // Selbst geändert: nicht überschreiben.
            if (eintrag.Bearbeitet is null)
            {
                eintrag.Text = text;
                eintrag.Zeit = aus;
            }

            return;
        }

        var konto = await db.Mitglieder.Where(m => m.Id == f.MitgliedId).Select(m => m.KontoId).FirstOrDefaultAsync(ct);
        if (konto is not { } kid)
        {
            return;
        }

        var privat = await db.Konten.Where(k => k.Id == kid).Select(k => k.LogbuchPrivat).FirstOrDefaultAsync(ct);
        db.BootEreignisse.Add(new BootEreignis
        {
            BootId = f.BootId, Art = BootEreignisArt.Logbuch, KontoId = kid, Zeit = aus, Text = text, Oeffentlich = !privat, MitfahrtId = f.Id,
        });
    }
}
