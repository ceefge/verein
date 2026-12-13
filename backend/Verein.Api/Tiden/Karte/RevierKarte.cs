using System.Collections.Concurrent;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Verein.Api.Modulsystem;

namespace Verein.Api.Tiden.Karte;

/// <summary>Stand der Seekarte für Seite und Verwaltung.</summary>
public sealed record KartenStatus(
    bool Bereit, string? Version, int MinZoom, int MaxZoom, double[] Gebiet, bool Laeuft, string Phase, string? Fehler,
    DateTimeOffset? Erstellt, DateTimeOffset? QuelleStand, string? Quelle);

/// <summary>
/// Seekarte „Revier Nordsee/Ostsee“: lädt die Wasserflächen von osmdata.openstreetmap.de (© OpenStreetMap-Mitwirkende, ODbL)
/// einmal selbst herunter, behält nur das Gebiet und baut daraus die Kacheln je Zoomstufe (<see cref="RevierKarteBau"/>).
/// Alles liegt unter <c>{DatenVerzeichnis}/karte</c> und lässt sich jederzeit neu erzeugen: <c>wasser/</c> (aufbereitete
/// Wasserflächen), <c>revier-v{Format}/</c> (<c>meta.json</c> und je Zoomstufe <c>z{z}.json.gz</c>). Der Browser lädt nie
/// etwas von fremden Servern.
/// </summary>
public sealed partial class RevierKarte(IOptions<AppOptions> options, IHttpClientFactory http, TimeProvider uhr, ILogger<RevierKarte> log)
    : IDisposable
{
    /// <summary>Formatstand der Kacheln; ändert er sich, wird aus den vorhandenen Wasserflächen neu gebaut.</summary>
    public const int Format = 2;

    public const int MinZoom = 5;

    public const string HttpName = "osm-karte";

    public const string QuelleVereinfacht = "https://osmdata.openstreetmap.de/download/simplified-water-polygons-split-3857.zip";

    public const string QuelleVoll = "https://osmdata.openstreetmap.de/download/water-polygons-split-4326.zip";

    public static readonly KartenGebiet Gebiet = KartenGebiet.Revier;

    private readonly SemaphoreSlim sperre = new(1, 1);
    private readonly SemaphoreSlim wecker = new(0, 1);
    private readonly ConcurrentDictionary<int, IReadOnlyDictionary<string, string>> ebenen = new();
    private Meta? meta;
    private bool metaGelesen;
    private volatile bool laeuft;
    private volatile string phase = string.Empty;
    private volatile string? fehler;

    private sealed record Meta(string Version, int Format, int MinZoom, int MaxZoom, DateTimeOffset Erstellt, DateTimeOffset? QuelleStand, string Quelle);

    /// <summary>Gespeicherte Wasserflächen; <c>Gebiet</c> ist das Gebiet, auf das sie beim Laden zugeschnitten wurden (älter: <c>null</c>).</summary>
    private sealed record WasserMeta(DateTimeOffset Geladen, DateTimeOffset? QuelleStand, string Quelle, int Polygone, bool Voll, KartenGebiet? Gebiet = null);

    private KarteOptionen Opt => options.Value.Karte;

    public int MaxZoom => Opt.Voll ? 12 : 10;

    private string KarteDir => options.Value.DatenPfad("karte");

    private string RevierDir => Path.Combine(KarteDir, $"revier-v{Format}");

    private string WasserDir => Path.Combine(KarteDir, "wasser");

    public string QuelleUrl => !string.IsNullOrWhiteSpace(Opt.Quelle) ? Opt.Quelle.Trim() : Opt.Voll ? QuelleVoll : QuelleVereinfacht;

    public KartenStatus Status()
    {
        var m = LeseMeta();
        return new KartenStatus(m is not null, m?.Version, m?.MinZoom ?? MinZoom, m?.MaxZoom ?? MaxZoom,
            [Gebiet.West, Gebiet.Sued, Gebiet.Ost, Gebiet.Nord], laeuft, phase, fehler, m?.Erstellt, m?.QuelleStand, m?.Quelle);
    }

    /// <summary>Muss neu gebaut werden: fehlt, anderes Format, andere Detailstufe oder älter als <see cref="KarteOptionen.ErneuernTage"/>.</summary>
    public bool Veraltet() => LeseMeta() is not { } m || m.MaxZoom != MaxZoom || uhr.GetUtcNow() - m.Erstellt > TimeSpan.FromDays(Math.Max(1, Opt.ErneuernTage));

    /// <summary>
    /// Eine Kachel als JSON; <c>null</c>, wenn es sie nicht gibt (außerhalb des Gebiets oder der Zoomstufen, Karte nicht gebaut).
    /// Kacheln ohne Wasser im Gebiet sind <c>{}</c>.
    /// </summary>
    public string? Kachel(int z, int x, int y)
    {
        if (LeseMeta() is not { } m || z < m.MinZoom || z > m.MaxZoom || !Gebiet.HatKachel(z, x, y))
        {
            return null;
        }

        var ebene = ebenen.GetOrAdd(z, LeseEbene);
        return ebene.TryGetValue(RevierKarteBau.Schluessel(x, y), out var json) ? json : "{}";
    }

    /// <summary>Den Hintergrunddienst wecken (Karte fehlt und soll jetzt gebaut werden).</summary>
    public void Anstossen()
    {
        if (!laeuft && Opt.AutoLaden && LeseMeta() is null && wecker.CurrentCount == 0)
        {
            try
            {
                wecker.Release();
            }
            catch (SemaphoreFullException)
            {
                // schon geweckt
            }
        }
    }

    internal Task<bool> WartenAufWeckenAsync(TimeSpan dauer, CancellationToken ct) => wecker.WaitAsync(dauer, ct);

    /// <summary>
    /// Wasserflächen laden (wenn nicht schon vorhanden und aktuell) und die Kacheln bauen. Höchstens ein Lauf gleichzeitig;
    /// Fehler stehen im <see cref="Status"/>.
    /// </summary>
    public async Task AktualisierenAsync(CancellationToken ct)
    {
        if (!await sperre.WaitAsync(0, ct))
        {
            return;
        }

        laeuft = true;
        fehler = null;
        try
        {
            var vorhanden = WasserVorhanden() is { } wm && wm.Voll == Opt.Voll && wm.Gebiet == Gebiet
                && uhr.GetUtcNow() - wm.Geladen < TimeSpan.FromDays(Math.Max(1, Opt.ErneuernTage));
            var (polygone, info) = vorhanden ? LeseWasser() : await HerunterladenAsync(ct);
            await BauenAsync(polygone, info.Quelle, info.QuelleStand, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            fehler = "Die Karte ließ sich nicht vorbereiten: " + ex.Message;
            LogFehler(log, ex);
        }
        finally
        {
            phase = string.Empty;
            laeuft = false;
            sperre.Release();
        }
    }

    /// <summary>Kacheln aus fertigen Wasserflächen bauen und austauschen (auch für Tests mit eigenen Polygonen).</summary>
    internal async Task BauenAsync(IReadOnlyList<WasserPolygon> wasser, string quelle, DateTimeOffset? quelleStand, CancellationToken ct)
    {
        var relevant = wasser.Where(p => RevierKarteBau.Relevant(p, Gebiet, MinZoom)).ToList();
        var neu = RevierDir + ".neu";
        if (Directory.Exists(neu))
        {
            Directory.Delete(neu, true);
        }

        Directory.CreateDirectory(neu);
        var max = MaxZoom;
        for (var z = MinZoom; z <= max; z++)
        {
            phase = $"Baue Karte, Zoomstufe {z} von {max} …";
            var ebene = await Task.Run(() => RevierKarteBau.Ebene(relevant, Gebiet, z, ct), ct);
            await using var fs = File.Create(Path.Combine(neu, $"z{z}.json.gz"));
            await using var gz = new GZipStream(fs, CompressionLevel.Optimal);
            await JsonSerializer.SerializeAsync(gz, ebene, cancellationToken: ct);
        }

        var jetzt = uhr.GetUtcNow();
        var m = new Meta(jetzt.ToUnixTimeSeconds().ToString("x", System.Globalization.CultureInfo.InvariantCulture), Format, MinZoom, max, jetzt, quelleStand, quelle);
        await File.WriteAllTextAsync(Path.Combine(neu, "meta.json"), JsonSerializer.Serialize(m), ct);
        Austauschen(neu, RevierDir);
        lock (ebenen)
        {
            meta = m;
            metaGelesen = true;
            ebenen.Clear();
        }

        LogGebaut(log, relevant.Count, max);
    }

    private async Task<(List<WasserPolygon>, WasserMeta)> HerunterladenAsync(CancellationToken ct)
    {
        var dir = KarteDir;
        var zip = Path.Combine(dir, "wasser.zip.part");
        DateTimeOffset? stand;
        var url = QuelleUrl;
        phase = "Lade Wasserflächen von osmdata.openstreetmap.de …";
        using (var client = http.CreateClient(HttpName))
        using (var res = await client.GetAsync(new Uri(url), HttpCompletionOption.ResponseHeadersRead, ct))
        {
            res.EnsureSuccessStatusCode();
            stand = res.Content.Headers.LastModified;
            var gesamt = res.Content.Headers.ContentLength ?? 0;
            await using var src = await res.Content.ReadAsStreamAsync(ct);
            await using var dst = File.Create(zip);
            var puffer = new byte[1 << 20];
            long fertig = 0;
            int n;
            while ((n = await src.ReadAsync(puffer, ct)) > 0)
            {
                await dst.WriteAsync(puffer.AsMemory(0, n), ct);
                fertig += n;
                if (gesamt > 0)
                {
                    phase = $"Lade Wasserflächen … {fertig * 100 / gesamt} %";
                }
            }
        }

        try
        {
            phase = "Bereite Wasserflächen auf …";
            List<WasserPolygon> polygone;
            await using (var zfs = File.OpenRead(zip))
            using (var archiv = new ZipArchive(zfs, ZipArchiveMode.Read))
            {
                var eintrag = archiv.Entries.FirstOrDefault(e => e.FullName.EndsWith(".shp", StringComparison.OrdinalIgnoreCase))
                              ?? throw new InvalidDataException("Im Archiv fehlt die .shp-Datei.");
                await using var shp = eintrag.Open();
                polygone = await Task.Run(() => RevierKarteBau.ShapefileLesen(shp, p => RevierKarteBau.Relevant(p, Gebiet, MinZoom)).ToList(), ct);
            }

            var info = new WasserMeta(uhr.GetUtcNow(), stand, url, polygone.Count, Opt.Voll, Gebiet);
            SchreibeWasser(polygone, info);
            return (polygone, info);
        }
        finally
        {
            File.Delete(zip);
        }
    }

    private void SchreibeWasser(List<WasserPolygon> polygone, WasserMeta info)
    {
        var neu = WasserDir + ".neu";
        if (Directory.Exists(neu))
        {
            Directory.Delete(neu, true);
        }

        Directory.CreateDirectory(neu);
        using (var fs = File.Create(Path.Combine(neu, "polygone.bin.gz")))
        using (var gz = new GZipStream(fs, CompressionLevel.Optimal))
        using (var w = new BinaryWriter(gz))
        {
            RevierKarteBau.Speichern(w, polygone);
        }

        File.WriteAllText(Path.Combine(neu, "meta.json"), JsonSerializer.Serialize(info));
        Austauschen(neu, WasserDir);
    }

    private WasserMeta? WasserVorhanden()
    {
        try
        {
            var f = Path.Combine(WasserDir, "meta.json");
            return File.Exists(f) && File.Exists(Path.Combine(WasserDir, "polygone.bin.gz")) ? JsonSerializer.Deserialize<WasserMeta>(File.ReadAllText(f)) : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return null;
        }
    }

    private (List<WasserPolygon>, WasserMeta) LeseWasser()
    {
        var info = WasserVorhanden() ?? throw new InvalidDataException("Keine Wasserflächen vorhanden.");
        using var fs = File.OpenRead(Path.Combine(WasserDir, "polygone.bin.gz"));
        using var gz = new GZipStream(fs, CompressionMode.Decompress);
        using var r = new BinaryReader(gz);
        return (RevierKarteBau.Laden(r), info);
    }

    private static void Austauschen(string neu, string ziel)
    {
        var alt = ziel + ".alt";
        if (Directory.Exists(alt))
        {
            Directory.Delete(alt, true);
        }

        if (Directory.Exists(ziel))
        {
            Directory.Move(ziel, alt);
        }

        Directory.Move(neu, ziel);
        if (Directory.Exists(alt))
        {
            Directory.Delete(alt, true);
        }
    }

    private Meta? LeseMeta()
    {
        lock (ebenen)
        {
            if (metaGelesen)
            {
                return meta;
            }

            try
            {
                var f = Path.Combine(RevierDir, "meta.json");
                meta = File.Exists(f) ? JsonSerializer.Deserialize<Meta>(File.ReadAllText(f)) : null;
                if (meta is { } m && m.Format != Format)
                {
                    meta = null;
                }
            }
            catch (Exception ex) when (ex is IOException or JsonException)
            {
                meta = null;
            }

            // Fehlt die Karte, beim nächsten Aufruf erneut nachsehen (der Bau kann inzwischen fertig sein).
            metaGelesen = meta is not null;
            return meta;
        }
    }

    private IReadOnlyDictionary<string, string> LeseEbene(int z)
    {
        var f = Path.Combine(RevierDir, $"z{z}.json.gz");
        if (!File.Exists(f))
        {
            return new Dictionary<string, string>();
        }

        using var fs = File.OpenRead(f);
        using var gz = new GZipStream(fs, CompressionMode.Decompress);
        return JsonSerializer.Deserialize<Dictionary<string, string>>(gz) ?? [];
    }

    public void Dispose()
    {
        sperre.Dispose();
        wecker.Dispose();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Seekarte gebaut: {Polygone} Wasserflächen, Zoom bis {MaxZoom}.")]
    private static partial void LogGebaut(ILogger logger, int polygone, int maxZoom);

    [LoggerMessage(Level = LogLevel.Error, Message = "Seekarte ließ sich nicht vorbereiten.")]
    private static partial void LogFehler(ILogger logger, Exception ex);
}

/// <summary>
/// Baut die Seekarte kurz nach dem Start, wenn sie fehlt oder veraltet ist (<see cref="KarteOptionen.ErneuernTage"/>), und
/// sieht danach täglich nach. Nur bei aktivem Tidenmodul und <see cref="KarteOptionen.AutoLaden"/>; ruft jemand die Karte auf,
/// bevor sie fertig ist, beginnt der Bau sofort.
/// </summary>
public sealed class RevierKarteDienst(RevierKarte karte, ModulStatus module, IOptions<AppOptions> options) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await karte.WartenAufWeckenAsync(TimeSpan.FromSeconds(30), stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            if (options.Value.Karte.AutoLaden && module.IstAktiv(TidenDienst.ModulKey) && karte.Veraltet())
            {
                await karte.AktualisierenAsync(stoppingToken);
            }

            await karte.WartenAufWeckenAsync(TimeSpan.FromDays(1), stoppingToken);
        }
    }
}

/// <summary>Kacheln als HTTP-Antwort mit ETag (Stand der Karte) und langem Zwischenspeichern im Browser.</summary>
public static class KachelAntwort
{
    public static IResult Senden(HttpContext http, RevierKarte karte, int z, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(karte);
        var version = karte.Status().Version;
        if (version is null || karte.Kachel(z, x, y) is not { } json)
        {
            return Results.NotFound();
        }

        var etag = $"\"{version}-{z}-{x}-{y}\"";
        var h = http.Response.Headers;
        h.ETag = etag;
        // Die Adresse enthält den Stand (?v=…): ändert sich die Karte, fragt der Browser neu.
        h.CacheControl = "private, max-age=2592000";
        if (http.Request.Headers.IfNoneMatch.Any(v => v is not null && v.Split(',').Any(e => e.Trim() == etag)))
        {
            return Results.StatusCode(StatusCodes.Status304NotModified);
        }

        return Results.Text(json, "application/json", Encoding.UTF8);
    }
}
