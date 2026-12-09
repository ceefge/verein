using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Modulsystem;
using Verein.Core.Tiden;
using Verein.Data;

namespace Verein.Api.Tiden;

/// <summary>
/// Hält den Tidenkalender aktuell: alle 2 Stunden die amtliche BSH-Vorhersage je Hafen (HW/NW der nächsten Tage),
/// einmal täglich das eigene harmonische Modell für die Zeit danach. Grundlage des Modells ist die gesammelte
/// astronomische Vorausberechnung des BSH, sobald 4 Wochen beisammen sind, sonst die Messwerte von PEGELONLINE; in beiden
/// Fällen wird es am BSH abgeglichen.
/// </summary>
public sealed partial class TidenDienst(IServiceScopeFactory scopes, ModulStatus module, TimeProvider clock, ILogger<TidenDienst> logger)
    : BackgroundService
{
    public const string ModulKey = "tiden";

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(30), clock, stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                if (module.IstAktiv(ModulKey))
                {
                    try
                    {
                        using var scope = scopes.CreateScope();
                        var db = scope.ServiceProvider.GetRequiredService<VereinDbContext>();
                        var quellen = scope.ServiceProvider.GetRequiredService<TidenQuellen>();
                        await AlleAktualisierenAsync(db, quellen, clock.GetUtcNow(), false, stoppingToken);
                    }
                    catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException or Npgsql.NpgsqlException)
                    {
                        LogFehler(logger, ex);
                    }
                }

                await Task.Delay(TimeSpan.FromHours(2), clock, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    public static async Task<int> AlleAktualisierenAsync(VereinDbContext db, TidenQuellen quellen, DateTimeOffset jetzt, bool modellErzwingen,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        await TidenKatalog.AbgleichenAsync(db, ct);
        var pegel = await db.TidePegel.Where(p => p.Aktiv).OrderBy(p => p.Reihenfolge).ToListAsync(ct);
        var ok = 0;
        // Pegel ohne BSH zuletzt: sie übernehmen Seekartennull von einem BSH-Nachbarn.
        foreach (var p in pegel.OrderBy(p => TidenKatalog.Finde(p.Id) is { Bsh: false }))
        {
            if (await AktualisierenAsync(db, quellen, p, jetzt, modellErzwingen, ct))
            {
                ok++;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(300), ct);
        }

        // Gesammelte Vorausberechnung nach gut einem Jahr verwerfen.
        var grenze = jetzt.AddDays(-400);
        await db.TideAstro.Where(a => a.Zeit < grenze).ExecuteDeleteAsync(ct);
        return ok;
    }

    /// <summary>Einen Hafen aktualisieren; Fehler einer Quelle stehen am Pegel und brechen nicht ab.</summary>
    public static async Task<bool> AktualisierenAsync(VereinDbContext db, TidenQuellen quellen, TidePegel p, DateTimeOffset jetzt, bool modellErzwingen,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(quellen);
        ArgumentNullException.ThrowIfNull(p);
        var fehler = new List<string>();
        IReadOnlyList<BshEreignis> bshEreignisse = LeseBsh(p.BshEreignisse);
        IReadOnlyList<KurvenPunkt> bshKurve = [];
        var eintrag = TidenKatalog.Finde(p.Id);
        if (eintrag is { Bsh: false })
        {
            await OhneBshAsync(db, quellen, p, eintrag, fehler, ct);
        }
        else
        {
            try
            {
                var s = await quellen.BshAsync(p.Id, ct);
                p.PegelNummer = s.PegelNummer;
                p.SknUeberPnpCm = s.SknUeberPnpCm;
                p.MthwCm = s.MthwCm;
                p.MtnwCm = s.MtnwCm;
                p.BshText = s.Text;
                p.Breite = s.Breite ?? p.Breite;
                p.Laenge = s.Laenge ?? p.Laenge;
                bshKurve = s.Kurve;
                if (s.Ereignisse.Count > 0)
                {
                    bshEreignisse = s.Ereignisse;
                    p.BshEreignisse = JsonSerializer.Serialize(s.Ereignisse, Json);
                    p.BshStand = jetzt;
                }

                await AstroSammelnAsync(db, p.Id, s.AstroKurve, ct);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
            {
                fehler.Add("BSH: " + ex.Message);
            }
        }

        IReadOnlyList<(DateTimeOffset Zeit, double Cm)> messung = [];
        if (p.PegelNummer is { } nummer)
        {
            try
            {
                messung = await quellen.MesswerteAsync(nummer, jetzt, 2, ct);
            }
            catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                // Pegel ohne PEGELONLINE-Daten: Messwerte nur, soweit das BSH sie mitliefert.
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
            {
                fehler.Add("PEGELONLINE: " + ex.Message);
            }
        }

        p.Kurve = JsonSerializer.Serialize(KurveFortschreiben(LeseKurve(p.Kurve), bshKurve, messung, jetzt), Json);

        // HW/NW des BSH sammeln und daran die Näherung aus dem Mondlauf abgleichen (für Häfen ohne harmonisches Modell).
        var archiv = ArchivFortschreiben(LeseArchiv(p.Ereignisarchiv), bshEreignisse, jetzt);
        p.Ereignisarchiv = archiv.Count > 0 ? JsonSerializer.Serialize(archiv, Json) : null;
        if (p.Laenge is { } laenge && MondModell.Anpassen(archiv, laenge) is { } mond)
        {
            p.Mondmodell = JsonSerializer.Serialize(mond, Json);
        }

        if (modellErzwingen || p.Modell is null || p.ModellStand is null || jetzt - p.ModellStand > TimeSpan.FromHours(20))
        {
            try
            {
                var (modell, quelle) = await ModellRechnenAsync(db, quellen, p, jetzt, ct);
                if (modell is not null)
                {
                    var referenz = bshEreignisse.Select(e => new TideEreignis(e.Art, e.Zeit, e.AstroCm)).ToList();
                    var kalibrierung = eintrag is { Bsh: false, SknVon: { } nachbarId }
                        ? await NachbarKalibrierungAsync(db, quellen, nachbarId, jetzt, ct)
                        : Harmonik.Kalibrieren(modell, referenz);
                    modell = modell with { Kalibrierung = kalibrierung };
                    p.Modell = JsonSerializer.Serialize(modell, Json);
                    p.ModellQuelle = quelle;
                    p.ModellStand = jetzt;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or ArgumentException)
            {
                fehler.Add("Modell: " + ex.Message);
            }
        }

        p.Fehler = fehler.Count > 0 ? string.Join("; ", fehler)[..Math.Min(500, string.Join("; ", fehler).Length)] : null;
        await db.SaveChangesAsync(ct);
        return fehler.Count == 0;
    }

    /// <summary>
    /// Pegel, die das BSH nicht führt: mittleres HW/NW und Lage von PEGELONLINE, Seekartennull vom Nachbarpegel über die
    /// Pegelnullpunkte (NHN) umgerechnet.
    /// </summary>
    private static async Task OhneBshAsync(VereinDbContext db, TidenQuellen quellen, TidePegel p, TidenKatalog.Eintrag eintrag, List<string> fehler,
        CancellationToken ct)
    {
        try
        {
            var stamm = await quellen.PegelStammAsync(eintrag.Pegel!, ct);
            p.MthwCm = stamm.MthwCm;
            p.MtnwCm = stamm.MtnwCm;
            p.Breite = stamm.Breite ?? p.Breite;
            p.Laenge = stamm.Laenge ?? p.Laenge;
            if (eintrag.SknVon is { } nachbarId && stamm.PegelnullNhnM is { } eigenNull
                && await db.TidePegel.FirstOrDefaultAsync(x => x.Id == nachbarId, ct) is { SknUeberPnpCm: { } skn, PegelNummer: { } nachbarNummer })
            {
                var nachbar = await quellen.PegelStammAsync(nachbarNummer, ct);
                if (nachbar.PegelnullNhnM is { } nachbarNull)
                {
                    p.SknUeberPnpCm = SknUebertragen(skn, nachbarNull, eigenNull);
                }
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            fehler.Add("PEGELONLINE: " + ex.Message);
        }
    }

    /// <summary>
    /// Abgleich für einen Pegel ohne BSH: Ein Messwertmodell des Nachbarpegels (gleicher Zeitraum) wird an dessen BSH-Vorausberechnung
    /// abgeglichen; dieser Versatz zwischen Messung und Vorausberechnung gilt für beide Pegel. Der echte Unterschied zwischen den
    /// Pegeln bleibt erhalten, weil beide Modelle aus Messwerten derselben Tage stammen.
    /// </summary>
    private static async Task<Kalibrierung> NachbarKalibrierungAsync(VereinDbContext db, TidenQuellen quellen, string nachbarId, DateTimeOffset jetzt,
        CancellationToken ct)
    {
        var nachbar = await db.TidePegel.FirstOrDefaultAsync(x => x.Id == nachbarId, ct);
        var referenz = LeseBsh(nachbar?.BshEreignisse).Select(e => new TideEreignis(e.Art, e.Zeit, e.AstroCm)).ToList();
        if (nachbar?.PegelNummer is not { } nummer || referenz.Count == 0)
        {
            return Kalibrierung.Keine;
        }

        var werte = await quellen.PegelonlineAsync(nummer, jetzt, ct);
        if (werte.Count < 2 || (werte[^1].Zeit - werte[0].Zeit).TotalHours < Harmonik.MindestStunden)
        {
            return Kalibrierung.Keine;
        }

        return Harmonik.Kalibrieren(Harmonik.Analysieren(werte), referenz);
    }

    /// <summary>SKN über dem eigenen Pegelnull (cm) aus dem des Nachbarn; Pegelnullpunkte in m über NHN.</summary>
    internal static double SknUebertragen(double nachbarSknUeberPnpCm, double nachbarPegelnullNhnM, double eigenPegelnullNhnM) =>
        Math.Round(nachbarSknUeberPnpCm + (nachbarPegelnullNhnM - eigenPegelnullNhnM) * 100, 1);

    /// <summary>
    /// Tagesverlauf fortschreiben (10-Minuten-Raster): bisherige Punkte, darüber die neue BSH-Kurve, darüber die Messwerte von
    /// PEGELONLINE; Punkte älter als zwei Tage fallen weg.
    /// </summary>
    internal static List<KurvenPunkt> KurveFortschreiben(IReadOnlyList<KurvenPunkt> alt, IReadOnlyList<KurvenPunkt> bsh,
        IReadOnlyList<(DateTimeOffset Zeit, double Cm)> messung, DateTimeOffset jetzt)
    {
        var grenze = jetzt.AddDays(-2);
        var punkte = new SortedDictionary<long, KurvenPunkt>();
        static bool Raster(DateTimeOffset z) => z.Minute % 10 == 0 && z.Second == 0 && z.Millisecond == 0;
        foreach (var k in alt.Concat(bsh).Where(k => k.Zeit >= grenze && Raster(k.Zeit)))
        {
            var neu = k with { Zeit = k.Zeit.ToUniversalTime() };
            punkte[neu.Zeit.UtcTicks] = punkte.TryGetValue(neu.Zeit.UtcTicks, out var v)
                ? new KurvenPunkt(neu.Zeit, neu.Astro ?? v.Astro, neu.Vorhersage ?? v.Vorhersage, neu.Messung ?? v.Messung)
                : neu;
        }

        foreach (var (zeit, cm) in messung.Where(m => m.Zeit >= grenze && Raster(m.Zeit)))
        {
            var z = zeit.ToUniversalTime();
            punkte[z.UtcTicks] = punkte.TryGetValue(z.UtcTicks, out var v) ? v with { Messung = cm } : new KurvenPunkt(z, null, null, cm);
        }

        return [.. punkte.Values];
    }

    /// <summary>Neue Werte der astronomischen Vorausberechnung (30-Minuten-Raster) dazulegen.</summary>
    private static async Task AstroSammelnAsync(VereinDbContext db, string pegelId, IReadOnlyList<(DateTimeOffset Zeit, double Cm)> kurve,
        CancellationToken ct)
    {
        if (kurve.Count == 0)
        {
            return;
        }

        var von = kurve[0].Zeit;
        var bis = kurve[^1].Zeit;
        var vorhanden = (await db.TideAstro.Where(a => a.PegelId == pegelId && a.Zeit >= von && a.Zeit <= bis).Select(a => a.Zeit).ToListAsync(ct))
            .Select(z => z.UtcTicks).ToHashSet();
        foreach (var (zeit, cm) in kurve)
        {
            if (vorhanden.Add(zeit.UtcTicks))
            {
                db.TideAstro.Add(new TideAstroWert { PegelId = pegelId, Zeit = zeit.ToUniversalTime(), Cm = (short)Math.Round(cm) });
            }
        }
    }

    private static async Task<(HarmonikModell? Modell, string? Quelle)> ModellRechnenAsync(VereinDbContext db, TidenQuellen quellen, TidePegel p,
        DateTimeOffset jetzt, CancellationToken ct)
    {
        var ab = jetzt.AddDays(-60);
        var astro = await db.TideAstro.AsNoTracking().Where(a => a.PegelId == p.Id && a.Zeit >= ab).OrderBy(a => a.Zeit)
            .Select(a => new { a.Zeit, a.Cm }).ToListAsync(ct);
        if (astro.Count > 0)
        {
            var stunden = (astro[^1].Zeit - astro[0].Zeit).TotalHours;
            if (stunden >= Harmonik.MindestStunden && astro.Count >= stunden * 2 * 0.9)
            {
                return (Harmonik.Analysieren(astro.Select(a => (a.Zeit, (double)a.Cm)).ToList()), "BSH");
            }
        }

        if (p.PegelNummer is null)
        {
            return (null, null);
        }

        IReadOnlyList<(DateTimeOffset Zeit, double Cm)> werte;
        try
        {
            werte = await quellen.PegelonlineAsync(p.PegelNummer, jetzt, ct);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            throw new ArgumentException("Kein Pegel bei PEGELONLINE – nach den Tagen der BSH-Vorhersage Näherung aus dem Mondlauf.", ex);
        }

        if (werte.Count < 2 || (werte[^1].Zeit - werte[0].Zeit).TotalHours < Harmonik.MindestStunden)
        {
            throw new ArgumentException("PEGELONLINE liefert zu wenige Messwerte.");
        }

        return (Harmonik.Analysieren(werte), "PEGELONLINE");
    }

    /// <summary>Gesammelte HW/NW der BSH-Vorausberechnung: neue ersetzen alte zum selben Ereignis (±1 h), älter als 62 Tage fällt weg.</summary>
    internal static List<TideEreignis> ArchivFortschreiben(IReadOnlyList<TideEreignis> alt, IReadOnlyList<BshEreignis> neu, DateTimeOffset jetzt)
    {
        var grenze = jetzt.AddDays(-62);
        var neue = neu.Select(e => new TideEreignis(e.Art, e.Zeit.ToUniversalTime(), Math.Round(e.AstroCm, 1))).ToList();
        return [.. alt.Where(a => a.Zeit >= grenze && !neue.Any(n => n.Art == a.Art && Math.Abs((n.Zeit - a.Zeit).TotalHours) < 1))
            .Concat(neue).OrderBy(e => e.Zeit)];
    }

    internal static IReadOnlyList<TideEreignis> LeseArchiv(string? json) =>
        string.IsNullOrEmpty(json) ? [] : JsonSerializer.Deserialize<List<TideEreignis>>(json, Json) ?? [];

    internal static MondModell? LeseMond(string? json) =>
        string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<MondModell>(json, Json);

    internal static IReadOnlyList<BshEreignis> LeseBsh(string? json) =>
        string.IsNullOrEmpty(json) ? [] : JsonSerializer.Deserialize<List<BshEreignis>>(json, Json) ?? [];

    internal static IReadOnlyList<KurvenPunkt> LeseKurve(string? json) =>
        string.IsNullOrEmpty(json) ? [] : JsonSerializer.Deserialize<List<KurvenPunkt>>(json, Json) ?? [];

    internal static HarmonikModell? LeseModell(string? json) =>
        string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<HarmonikModell>(json, Json);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Tidenkalender: Aktualisierung fehlgeschlagen")]
    private static partial void LogFehler(ILogger logger, Exception ex);
}
