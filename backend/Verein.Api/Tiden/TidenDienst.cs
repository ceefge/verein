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
        foreach (var p in pegel)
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
        try
        {
            var s = await quellen.BshAsync(p.Id, ct);
            p.PegelNummer = s.PegelNummer;
            p.SknUeberPnpCm = s.SknUeberPnpCm;
            p.MthwCm = s.MthwCm;
            p.MtnwCm = s.MtnwCm;
            p.BshText = s.Text;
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

        if (modellErzwingen || p.Modell is null || p.ModellStand is null || jetzt - p.ModellStand > TimeSpan.FromHours(20))
        {
            try
            {
                var (modell, quelle) = await ModellRechnenAsync(db, quellen, p, jetzt, ct);
                if (modell is not null)
                {
                    var referenz = bshEreignisse.Select(e => new TideEreignis(e.Art, e.Zeit, e.AstroCm)).ToList();
                    modell = modell with { Kalibrierung = Harmonik.Kalibrieren(modell, referenz) };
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
            throw new ArgumentException("Kein Pegel bei PEGELONLINE – Kalender zunächst nur für die Tage der BSH-Vorhersage.", ex);
        }

        if (werte.Count < 2 || (werte[^1].Zeit - werte[0].Zeit).TotalHours < Harmonik.MindestStunden)
        {
            throw new ArgumentException("PEGELONLINE liefert zu wenige Messwerte.");
        }

        return (Harmonik.Analysieren(werte), "PEGELONLINE");
    }

    internal static IReadOnlyList<BshEreignis> LeseBsh(string? json) =>
        string.IsNullOrEmpty(json) ? [] : JsonSerializer.Deserialize<List<BshEreignis>>(json, Json) ?? [];

    internal static HarmonikModell? LeseModell(string? json) =>
        string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<HarmonikModell>(json, Json);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Tidenkalender: Aktualisierung fehlgeschlagen")]
    private static partial void LogFehler(ILogger logger, Exception ex);
}
