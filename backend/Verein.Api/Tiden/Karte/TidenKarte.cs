using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Verein.Core.Tiden;
using Verein.Data;

namespace Verein.Api.Tiden.Karte;

/// <summary>
/// Kartenansicht des Tidenkalenders: Seekarte (Kacheln aus <see cref="RevierKarte"/>), alle Häfen mit Lage, Wasserstand der
/// nächsten 24 Stunden und nächsten HW/NW (<c>GET /api/tiden/karte</c>, 10 Minuten zwischengespeichert) sowie das aktuelle
/// Wetter je Hafen (<c>GET /api/tiden/karte/wetter</c>, getrennt, weil der DWD-Abruf dauern kann).
/// </summary>
public static class TidenKarte
{
    /// <summary>Wasserstand im Abstand von <see cref="SchrittMinuten"/> ab <see cref="Start"/> (cm über SKN bzw. Pegelnull).</summary>
    public sealed record StationDto(
        string Id, string Name, string Revier, double Breite, double Laenge, string Bezug, int? MthwCm, int? MtnwCm,
        DateTimeOffset Start, int SchrittMinuten, IReadOnlyList<int?> Cm, IReadOnlyList<TidenModul.EreignisDto> Ereignisse);

    public sealed record KarteDto(DateTimeOffset Stand, KartenStatus Karte, IReadOnlyList<StationDto> Stationen);

    /// <summary>Wetter jetzt (Drei-Stunden-Abschnitt) und Tageswerte für einen Hafen.</summary>
    public sealed record WetterJetztDto(
        string Id, string Station, string? StationName, DateTimeOffset Zeit, string Symbol, string Beschreibung, int? Temp, int? TempMax, int? TempMin,
        int? WindBft, int? WindKn, int? BoeKn, string? Richtung, int? RichtungGrad);

    public const int SchrittMinuten = 30;

    /// <summary>Länge der Kurve: 48 Stunden Zeitschritte plus ein 24-Stunden-Fenster dahinter.</summary>
    public const int Stunden = 72;

    /// <summary>Zwischenspeicher der Karte (je App-Instanz).</summary>
    public sealed class Speicher : IDisposable
    {
        public SemaphoreSlim Sperre { get; } = new(1, 1);

        public (DateTimeOffset Zeit, IReadOnlyList<StationDto> Liste)? Tiden { get; set; }

        public (DateTimeOffset Zeit, IReadOnlyList<WetterJetztDto> Liste)? Wetter { get; set; }

        public (DateTimeOffset Zeit, WindKarte.WindDto Wert)? Wind { get; set; }

        public void Dispose() => Sperre.Dispose();
    }

    public static void Map(RouteGroupBuilder group)
    {
        ArgumentNullException.ThrowIfNull(group);
        group.MapGet("/karte", KarteAsync);
        group.MapGet("/karte/status", (RevierKarte karte) =>
        {
            karte.Anstossen();
            return Results.Ok(karte.Status());
        });
        group.MapGet("/karte/kachel/{z:int}/{x:int}/{y:int}", (int z, int x, int y, HttpContext http, RevierKarte karte) =>
            KachelAntwort.Senden(http, karte, z, x, y));
        group.MapGet("/karte/wetter", WetterAsync);
        group.MapGet("/karte/seezeichen", (Seezeichen s) => Results.Ok(s.Liste()));
        group.MapGet("/karte/seezeichen/{x:int}/{y:int}", (int x, int y, HttpContext http, Seezeichen s) =>
        {
            // Die Adresse trägt den Stand (?v=…): solange er gilt, darf der Browser die Kachel behalten.
            if (http.Request.Query.ContainsKey("v") && s.Stand is not null)
            {
                http.Response.Headers.CacheControl = "private, max-age=86400";
            }

            return Results.Ok(s.Kachel(x, y));
        });
        group.MapGet("/karte/wind", WindKarte.WindAsync);
        group.MapGet("/karte/wind/quellen", (WindModelle w) => Results.Ok(w.Quellen()));
        group.MapGet("/karte/wind/modell/{quelle}", async (string quelle, WindModelle w, CancellationToken ct) =>
            await w.WindAsync(quelle, ct) is { } d ? Results.Ok(d) : Results.NotFound());
        Schleusen.Map(group);
        OpenSeaMapKacheln.Map(group);
        group.MapGet("/karte/stroemung", async (bool? pruefen, Stroemung s, CancellationToken ct) =>
            Results.Ok(pruefen == true ? s.Status() : await s.AbrufenAsync(ct)));
    }

    private static async Task<IResult> KarteAsync(VereinDbContext db, Vereinszeit zeit, RevierKarte karte, Speicher speicher, CancellationToken ct)
    {
        karte.Anstossen();
        var jetzt = zeit.Jetzt;
        if (speicher.Tiden is not { } t || jetzt - t.Zeit > TimeSpan.FromMinutes(10) || jetzt < t.Zeit)
        {
            await speicher.Sperre.WaitAsync(ct);
            try
            {
                if (speicher.Tiden is not { } t2 || jetzt - t2.Zeit > TimeSpan.FromMinutes(10) || jetzt < t2.Zeit)
                {
                    var pegel = await db.TidePegel.AsNoTracking().Where(p => p.Aktiv && p.Breite != null && p.Laenge != null)
                        .OrderBy(p => p.Reihenfolge).ToListAsync(ct);
                    speicher.Tiden = (jetzt, pegel.Select(p => Station(p, jetzt, zeit.Zone)).ToList());
                }
            }
            finally
            {
                speicher.Sperre.Release();
            }
        }

        return Results.Ok(new KarteDto(speicher.Tiden!.Value.Zeit, karte.Status(), speicher.Tiden!.Value.Liste));
    }

    /// <summary>Wasserstand der nächsten 72 Stunden im 30-Minuten-Raster: BSH-Kurve, sonst zwischen den HW/NW interpoliert.</summary>
    internal static StationDto Station(TidePegel p, DateTimeOffset jetzt, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(p);
        var heute = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(jetzt, zone).DateTime);
        var k = TidenModul.Kalender(p, heute.AddDays(-1), heute.AddDays(4), zone);
        var skn = p.SknUeberPnpCm;
        int H(double cm) => (int)Math.Round(skn is { } s ? cm - s : cm);
        var kurve = TidenDienst.LeseKurve(p.Kurve).ToDictionary(x => x.Zeit.UtcTicks);
        var schritt = TimeSpan.FromMinutes(SchrittMinuten);
        var start = new DateTimeOffset(jetzt.UtcTicks - (jetzt.UtcTicks % schritt.Ticks), TimeSpan.Zero);
        var werte = new List<int?>();
        for (var i = 0; i <= Stunden * 60 / SchrittMinuten; i++)
        {
            var z = start + (i * schritt);
            werte.Add(kurve.TryGetValue(z.UtcTicks, out var b) && b.Astro is { } astro ? H(astro) : TidenModul.Interpolieren(k.Ereignisse, z, e => e.Cm));
        }

        var ereignisse = k.Ereignisse.Where(e => e.Zeit >= start && e.Zeit <= start.AddHours(Stunden + 2)).ToList();
        return new StationDto(p.Id, p.Name, p.Revier, p.Breite ?? 0, p.Laenge ?? 0, k.Bezug, k.MthwCm, k.MtnwCm, start, SchrittMinuten, werte, ereignisse);
    }

    private static async Task<IResult> WetterAsync(VereinDbContext db, Vereinszeit zeit, DwdWetter dwd, IOptions<WetterOptionen> o, Speicher speicher,
        CancellationToken ct)
    {
        if (o.Value.Aus)
        {
            return Results.NoContent();
        }

        var jetzt = zeit.Jetzt;
        if (speicher.Wetter is { } w && jetzt - w.Zeit < TimeSpan.FromMinutes(15) && jetzt >= w.Zeit)
        {
            return Results.Ok(w.Liste);
        }

        var pegel = await db.TidePegel.AsNoTracking().Where(p => p.Aktiv && p.Breite != null && p.Laenge != null)
            .Select(p => new { p.Id, p.Breite, p.Laenge }).ToListAsync(ct);
        var jeStation = pegel.GroupBy(p => Wetterstationen.Fuer(p.Id, p.Breite, p.Laenge, o.Value)).ToList();
        // Die Stationen parallel (je Station ein Abruf, DwdWetter hält sie eine Stunde vor).
        var vorhersagen = await Task.WhenAll(jeStation.Select(async g => (g.Key, V: await dwd.FuerAsync(g.Key, ct))));
        var liste = new List<WetterJetztDto>();
        foreach (var (station, v) in vorhersagen)
        {
            if (v is null || Jetzt(v, station, zeit.Zone, zeit.Heute, jetzt) is not { } j)
            {
                continue;
            }

            liste.AddRange(jeStation.First(g => g.Key == station).Select(p => j with { Id = p.Id }));
        }

        if (liste.Count > 0)
        {
            speicher.Wetter = (jetzt, liste);
        }

        return Results.Ok(liste);
    }

    /// <summary>Wetter im laufenden Drei-Stunden-Abschnitt (sonst im nächsten) mit den Tageswerten; <c>null</c> ohne Werte.</summary>
    internal static WetterJetztDto? Jetzt(MosmixVorhersage v, string station, TimeZoneInfo zone, DateOnly heute, DateTimeOffset jetzt)
    {
        var tage = DwdWetter.Tage(v, zone, heute, 2);
        foreach (var tag in tage)
        {
            var a = tag.Abschnitte.FirstOrDefault(x => x.Zeit <= jetzt && jetzt < x.Zeit.AddHours(3)) ?? tag.Abschnitte.FirstOrDefault(x => x.Zeit > jetzt);
            if (a is null)
            {
                continue;
            }

            return new WetterJetztDto(string.Empty, station, Wetterstationen.Name(station) ?? v.Name, a.Zeit,
                a.Symbol.Length > 0 ? a.Symbol : tag.Symbol, tag.Beschreibung, a.Temp, tag.TempMax, tag.TempMin, a.WindBft, a.WindKn, a.BoeKn,
                a.Richtung, a.RichtungGrad);
        }

        return null;
    }
}
