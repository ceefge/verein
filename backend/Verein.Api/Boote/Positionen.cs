using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Auth;
using Verein.Api.Hafen;
using Verein.Api.Plattform;
using Verein.Core.Hafen;
using Verein.Data;

namespace Verein.Api.Boote;

/// <summary>
/// Position und Strecke der Boote. Wer an Bord ist, zeichnet in der Android-App per Handy-GPS auf (auch mit ausgeschaltetem
/// Bildschirm, ohne Netz zwischengespeichert); AIS folgt als zweite <see cref="PositionsQuelle"/>.
/// Freigabe je Boot (<see cref="Boot.AisTracking"/>, „Position im Verein“): Aus = keine Aufzeichnung; Privat = sehen Eigner,
/// Bootsverwalter, Bootsleute und wer an Bord ist; Öffentlich = alle Mitglieder.
/// Das Handy sendet mit einem Aufzeichnungs-Schlüssel, der an die Mitfahrt gebunden ist: endet sie (Aussteigen, Fahrt Ende),
/// nimmt der Server nur noch Punkte bis zum Aussteigen an und antwortet 410 – die App beendet dann die Aufzeichnung.
/// </summary>
public static class Positionen
{
    public const string SchluesselKopf = "X-Bord-Schluessel";
    private const string Zweck = "Verein.Bord.Aufzeichnung.v1";

    /// <summary>Punkte ungenauer als das werden verworfen (Meter).</summary>
    public const double MaxGenauigkeit = 50;

    /// <summary>
    /// Ein neuer Punkt entsteht erst ab dieser Entfernung zum vorigen (bzw. dessen GPS-Genauigkeit, wenn größer); näher dran
    /// verlängert er die Liegezeit des vorigen (<see cref="BootPosition.Bis"/>) – so bleibt „zuletzt gesehen“ aktuell, ohne
    /// dass GPS-Zittern im Liegen Punkte, Strecke und Fahrzeit erzeugt.
    /// </summary>
    public const double MinAbstand = 15;

    /// <summary>Längere Lücken zählen nicht zur Strecke und trennen die Linie (Handy aus, neue Fahrt).</summary>
    public static readonly TimeSpan Luecke = TimeSpan.FromMinutes(30);

    public const int MaxPunkte = 2000;

    public sealed record StartDto(string Schluessel, string Pfad);

    public sealed record PunktRequest(DateTimeOffset Zeit, double Breite, double Laenge, float? Genauigkeit = null, float? Fahrt = null, float? Kurs = null);

    public sealed record PunkteRequest(IReadOnlyList<PunktRequest> Punkte);

    public sealed record PunkteDto(int Angenommen, bool Weiter);

    public sealed record LetzteDto(DateTimeOffset Zeit, double Breite, double Laenge, float? Kurs, float? Fahrt, float? Genauigkeit, PositionsQuelle Quelle);

    /// <summary><c>Linie</c>: Abschnitte aus [Breite, Länge, Zeit in Unix-Sekunden] (getrennt bei Lücken), vereinfacht.</summary>
    public sealed record BootPositionDto(Guid BootId, string Name, bool Eigen, AisTracking Freigabe, LetzteDto? Letzte, double HeuteMeter,
        double GesamtMeter, IReadOnlyList<IReadOnlyList<double[]>> Linie, IReadOnlyList<string> AnBord, double StreckeMeter = 0);

    public static void Map(RouteGroupBuilder g)
    {
        g.MapGet("/positionen", PositionenAsync);
        g.MapPost("/{id:guid}/position/start", StartAsync);
        // Ohne Anmeldung: Die App sendet aus dem Hintergrund mit dem Aufzeichnungs-Schlüssel (Kopfzeile), nicht mit der Sitzung.
        g.MapPost("/position/punkte", PunkteAsync).AllowAnonymous();
    }

    private static Dictionary<string, string[]> Fehler(string feld, string text) => new() { [feld] = [text] };

    /// <summary>Aufzeichnung beginnen: nur wer selbst an Bord ist und nur bei Booten mit Freigabe.</summary>
    private static async Task<IResult> StartAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, GeheimnisSchutz schutz, CancellationToken ct)
    {
        var boot = await db.Boote.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, ct);
        if (boot is null)
        {
            return Results.NotFound();
        }

        var kontoId = user.KontoId();
        var fahrt = await db.Mitfahrten.AsNoTracking()
            .Where(f => f.BootId == id && f.Aus == null && db.Mitglieder.Any(m => m.Id == f.MitgliedId && m.KontoId == kontoId))
            .Select(f => (Guid?)f.Id).FirstOrDefaultAsync(ct);
        if (fahrt is not { } fid)
        {
            return Results.ValidationProblem(Fehler("bootId", "Aufzeichnen kann nur, wer an Bord ist."));
        }

        if (boot.AisTracking == AisTracking.Aus)
        {
            return Results.ValidationProblem(Fehler("bootId",
                "Für dieses Boot ist die Position nicht freigegeben (Bootsdaten → „Position im Verein“)."));
        }

        return Results.Ok(new StartDto(schutz.Schuetzen(Zweck, fid.ToString()), "api/boote/position/punkte"));
    }

    private static async Task<IResult> PunkteAsync(HttpRequest request, PunkteRequest req, VereinDbContext db, GeheimnisSchutz schutz,
        Vereinszeit zeit, CancellationToken ct)
    {
        if (!Guid.TryParse(schutz.Lesen(Zweck, request.Headers[SchluesselKopf].ToString()), out var fid))
        {
            return Results.Unauthorized();
        }

        var fahrt = await db.Mitfahrten.AsNoTracking().FirstOrDefaultAsync(f => f.Id == fid, ct);
        var boot = fahrt is null ? null : await db.Boote.AsNoTracking().FirstOrDefaultAsync(b => b.Id == fahrt.BootId, ct);
        if (fahrt is null || boot is null || boot.AisTracking == AisTracking.Aus)
        {
            return Results.StatusCode(StatusCodes.Status410Gone);
        }

        if (req.Punkte is not { Count: > 0 and <= MaxPunkte } punkte)
        {
            return Results.ValidationProblem(Fehler("punkte", $"1 bis {MaxPunkte} Punkte."));
        }

        var jetzt = zeit.Jetzt;
        var bis = fahrt.Aus ?? jetzt.AddMinutes(5);
        // Letzter Punkt des Bootes (verfolgt: seine Liegezeit wird ggf. verlängert).
        var vorige = await db.BootPositionen.Where(p => p.BootId == boot.Id).OrderByDescending(p => p.Zeit).FirstOrDefaultAsync(ct);
        var lZeit = vorige is null ? DateTimeOffset.MinValue : vorige.Bis ?? vorige.Zeit;
        var angenommen = 0;
        var verlaengert = false;
        foreach (var p in punkte.OrderBy(p => p.Zeit))
        {
            // Ungültig, ungenau, vor dem Einsteigen, nach dem Aussteigen oder älter als der letzte Punkt des Bootes
            // (z. B. ein zweites Handy an Bord, das gerade nachsendet): verwerfen.
            if (p.Breite is < -90 or > 90 || p.Laenge is < -180 or > 180 || double.IsNaN(p.Breite) || double.IsNaN(p.Laenge)
                || p.Genauigkeit is > (float)MaxGenauigkeit || p.Zeit < fahrt.Ein.AddMinutes(-5) || p.Zeit > bis || p.Zeit <= lZeit)
            {
                continue;
            }

            var abstand = vorige is null ? 0 : Geo.Meter(vorige.Breite, vorige.Laenge, p.Breite, p.Laenge);
            var pause = p.Zeit - lZeit;
            var liegt = vorige is not null && abstand < Math.Max(MinAbstand, p.Genauigkeit ?? 0);
            if (liegt && vorige!.MitfahrtId == fahrt.Id)
            {
                // Liegt noch da: Liegezeit des vorigen Punktes verlängern.
                vorige.Bis = p.Zeit;
                lZeit = p.Zeit;
                verlaengert = true;
                continue;
            }

            var neu = new BootPosition
            {
                BootId = boot.Id, MitfahrtId = fahrt.Id, Zeit = p.Zeit, Breite = Math.Round(p.Breite, 6), Laenge = Math.Round(p.Laenge, 6),
                Genauigkeit = p.Genauigkeit, Fahrt = p.Fahrt is >= 0 and < 100 ? p.Fahrt : null, Kurs = p.Kurs is >= 0 and <= 360 ? p.Kurs : null,
                // Erster Punkt einer neuen Fahrt an derselben Stelle: keine Strecke (nur GPS-Zittern).
                Strecke = vorige is not null && !liegt && pause < Luecke ? (float)abstand : 0, Quelle = PositionsQuelle.Handy,
            };
            db.BootPositionen.Add(neu);
            vorige = neu;
            lZeit = p.Zeit;
            angenommen++;
        }

        await db.SaveChangesAsync(ct);
        if (fahrt.Aus is not null && (angenommen > 0 || verlaengert))
        {
            // Nach dem Aussteigen nachgesendet: Logbucheintrag „Fahrt“ nachziehen.
            await Fahrten.LogbuchAsync(db, fahrt, zeit, ct);
            await db.SaveChangesAsync(ct);
        }

        return fahrt.Aus is null
            ? Results.Ok(new PunkteDto(angenommen, true))
            : Results.Json(new PunkteDto(angenommen, false), statusCode: StatusCodes.Status410Gone);
    }

    /// <summary>
    /// Boote mit Position, die der Benutzer sehen darf: eigene (Eigner, Verwalter, Bootsleute, an Bord) und öffentlich freigegebene.
    /// <paramref name="strecke"/>: <c>heute</c>, <c>gesamt</c> oder <c>zeitraum</c> (<paramref name="von"/>–<paramref name="bis"/>, Tage
    /// in Vereinszeit) liefert die Linie dazu, <c>StreckeMeter</c> ist deren Länge; <paramref name="boot"/> nur dieses Boot.
    /// <paramref name="fahrt"/>: nur die Linie dieser Fahrt (Mitfahrt) – auch für Mitfahrer eines privat freigegebenen Bootes.
    /// </summary>
    private static async Task<IResult> PositionenAsync(string? strecke, Guid? boot, DateOnly? von, DateOnly? bis, Guid? fahrt, ClaimsPrincipal user,
        VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        Mitfahrt? nurFahrt = null;
        if (fahrt is { } fid)
        {
            nurFahrt = await db.Mitfahrten.AsNoTracking().FirstOrDefaultAsync(f => f.Id == fid, ct);
            if (nurFahrt is null || !await Fahrten.DarfSehenAsync(db, user, nurFahrt, zeit, ct))
            {
                return Results.NotFound();
            }

            boot = nurFahrt.BootId;
        }

        var q = db.Boote.AsNoTracking().Where(b => db.BootPositionen.Any(p => p.BootId == b.Id));
        q = nurFahrt is null ? q.Where(b => b.AisTracking != AisTracking.Aus) : q;
        if (boot is { } bid)
        {
            q = q.Where(b => b.Id == bid);
        }

        var boote = await q.OrderBy(b => b.Name).Select(b => new { b.Id, b.Name, b.AisTracking }).ToListAsync(ct);
        var heuteAb = Fahrten.Tagesbeginn(zeit, zeit.Heute);
        var liste = new List<BootPositionDto>();
        foreach (var b in boote)
        {
            var z = await BootAkte.ZugriffAsync(db, user, b.Id, zeit.Heute, ct);
            var eigen = z is { } x && (x.Bearbeiten || x.AnBord);
            if (!eigen && b.AisTracking != AisTracking.Oeffentlich && nurFahrt is null)
            {
                continue;
            }

            var punkte = db.BootPositionen.AsNoTracking().Where(p => p.BootId == b.Id);
            var letzte = await punkte.OrderByDescending(p => p.Zeit)
                .Select(p => new LetzteDto(p.Bis ?? p.Zeit, p.Breite, p.Laenge, p.Kurs, p.Fahrt, p.Genauigkeit, p.Quelle)).FirstAsync(ct);
            var heute = await punkte.Where(p => p.Zeit >= heuteAb).SumAsync(p => (double?)p.Strecke, ct) ?? 0;
            var gesamt = await punkte.SumAsync(p => (double?)p.Strecke, ct) ?? 0;
            IReadOnlyList<IReadOnlyList<double[]>> linie = [];
            double streckeMeter = 0;
            IQueryable<BootPosition>? auswahl = nurFahrt is { } nf ? punkte.Where(p => p.MitfahrtId == nf.Id) : strecke switch
            {
                "heute" => punkte.Where(p => p.Zeit >= heuteAb || p.Bis >= heuteAb),
                "gesamt" => punkte,
                "zeitraum" => punkte.Where(p => (p.Bis ?? p.Zeit) >= Fahrten.Tagesbeginn(zeit, von ?? zeit.Heute)
                    && p.Zeit < Fahrten.Tagesbeginn(zeit, (bis ?? zeit.Heute).AddDays(1))),
                _ => null,
            };
            if (auswahl is not null)
            {
                var roh = await auswahl.OrderBy(p => p.Zeit).Select(p => new { p.Zeit, p.Bis, p.Breite, p.Laenge, p.Strecke }).ToListAsync(ct);
                // Erster Punkt eines Ausschnitts: seine Strecke führt von außerhalb heran und zählt nicht.
                streckeMeter = Math.Round(roh.Skip(1).Sum(p => (double)p.Strecke));
                var lang = roh.Count > 1 && (roh[^1].Bis ?? roh[^1].Zeit) - roh[0].Zeit > TimeSpan.FromDays(1);
                linie = Abschnitte(roh.Select(p => (p.Zeit, p.Bis, p.Breite, p.Laenge)).ToList(), lang ? 15 : 3);
            }

            var anBord = await (from f in db.Mitfahrten
                                join m in db.Mitglieder on f.MitgliedId equals m.Id into mm
                                from m in mm.DefaultIfEmpty()
                                where f.BootId == b.Id && f.Aus == null
                                orderby f.Ein
                                select m != null ? m.Vorname + " " + m.Nachname : f.Gast).ToListAsync(ct);
            liste.Add(new BootPositionDto(b.Id, b.Name, eigen, b.AisTracking, letzte, Math.Round(heute), Math.Round(gesamt), linie,
                eigen ? anBord : [], streckeMeter));
        }

        return Results.Ok(liste);
    }

    /// <summary>
    /// Teilt bei Lücken und vereinfacht jeden Abschnitt (Douglas-Peucker, Toleranz in Metern). Punkte als
    /// [Breite, Länge, Zeit] bzw. mit Liegezeit [Breite, Länge, Zeit, Bis] (Unix-Sekunden); Liegepunkte bleiben immer erhalten.
    /// </summary>
    internal static IReadOnlyList<IReadOnlyList<double[]>> Abschnitte(
        IReadOnlyList<(DateTimeOffset Zeit, DateTimeOffset? Bis, double Breite, double Laenge)> punkte, double toleranz)
    {
        var ergebnis = new List<IReadOnlyList<double[]>>();
        var start = 0;
        for (var i = 1; i <= punkte.Count; i++)
        {
            if (i == punkte.Count || punkte[i].Zeit - (punkte[i - 1].Bis ?? punkte[i - 1].Zeit) >= Luecke)
            {
                var teil = punkte.Skip(start).Take(i - start).Select(p => p.Bis is { } b
                    ? new[] { p.Breite, p.Laenge, p.Zeit.ToUnixTimeSeconds(), b.ToUnixTimeSeconds() }
                    : new[] { p.Breite, p.Laenge, p.Zeit.ToUnixTimeSeconds() }).ToList();
                if (teil.Count > 1 || teil is [{ Length: 4 }])
                {
                    ergebnis.Add(Geo.Vereinfachen(teil, toleranz));
                }

                start = i;
            }
        }

        return ergebnis;
    }
}

/// <summary>Entfernungen auf der Kugel und Linienvereinfachung für Bootsstrecken.</summary>
public static class Geo
{
    private const double Erdradius = 6_371_000;

    public static double Meter(double b1, double l1, double b2, double l2)
    {
        double R(double g) => g * Math.PI / 180;
        var db = R(b2 - b1);
        var dl = R(l2 - l1);
        var a = (Math.Sin(db / 2) * Math.Sin(db / 2)) + (Math.Cos(R(b1)) * Math.Cos(R(b2)) * Math.Sin(dl / 2) * Math.Sin(dl / 2));
        return 2 * Erdradius * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }

    /// <summary>Douglas-Peucker in lokaler ebener Näherung; Punkte als [Breite, Länge, …]; Punkte mit mehr als drei Werten (Liegezeit) bleiben.</summary>
    public static IReadOnlyList<double[]> Vereinfachen(IReadOnlyList<double[]> p, double toleranz)
    {
        if (p.Count < 3)
        {
            return p;
        }

        var kosB = Math.Cos(p[0][0] * Math.PI / 180);
        (double X, double Y) Xy(double[] q) => (q[1] * kosB * 111_320, q[0] * 110_540);
        var behalten = new bool[p.Count];
        behalten[0] = behalten[^1] = true;
        var stapel = new Stack<(int A, int B)>();
        var von = 0;
        for (var i = 1; i < p.Count; i++)
        {
            if (i == p.Count - 1 || p[i].Length > 3)
            {
                behalten[i] = true;
                stapel.Push((von, i));
                von = i;
            }
        }

        while (stapel.Count > 0)
        {
            var (a, b) = stapel.Pop();
            var (ax, ay) = Xy(p[a]);
            var (bx, by) = Xy(p[b]);
            var dx = bx - ax;
            var dy = by - ay;
            var len2 = (dx * dx) + (dy * dy);
            var max = 0d;
            var idx = -1;
            for (var i = a + 1; i < b; i++)
            {
                var (x, y) = Xy(p[i]);
                var t = len2 == 0 ? 0 : Math.Clamp((((x - ax) * dx) + ((y - ay) * dy)) / len2, 0, 1);
                var ex = ax + (t * dx) - x;
                var ey = ay + (t * dy) - y;
                var d = Math.Sqrt((ex * ex) + (ey * ey));
                if (d > max)
                {
                    max = d;
                    idx = i;
                }
            }

            if (idx >= 0 && max > toleranz)
            {
                behalten[idx] = true;
                stapel.Push((a, idx));
                stapel.Push((idx, b));
            }
        }

        return p.Where((_, i) => behalten[i]).ToList();
    }
}
