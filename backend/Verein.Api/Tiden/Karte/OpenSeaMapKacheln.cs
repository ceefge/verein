using System.Net;
using Microsoft.Extensions.Options;

namespace Verein.Api.Tiden.Karte;

/// <summary>
/// Seezeichen-Ebene von OpenSeaMap als Rasterkacheln (transparente PNG), über den eigenen Server geholt und auf der Platte
/// zwischengespeichert: Der Browser der Mitglieder spricht OpenSeaMap nicht selbst an, und jede Kachel wird höchstens alle
/// <see cref="Gueltig"/> einmal abgerufen. Nur im Kartengebiet und in den Zoomstufen der Karte.
/// </summary>
public sealed partial class OpenSeaMapKacheln(IOptions<AppOptions> options, IHttpClientFactory http, TimeProvider uhr, ILogger<OpenSeaMapKacheln> log) : IDisposable
{
    public const string HttpName = "openseamap";
    public const string Quelle = "https://tiles.openseamap.org/seamark";
    public const int MinZoom = 6;
    public const int MaxZoom = 16;
    public static readonly TimeSpan Gueltig = TimeSpan.FromDays(30);

    /// <summary>Höchstens so viele Abrufe bei OpenSeaMap gleichzeitig.</summary>
    private readonly SemaphoreSlim abrufe = new(4, 4);

    public void Dispose() => abrufe.Dispose();

    /// <summary>Liegt die Kachel im Kartengebiet (mit einer Kachel Rand) und in den erlaubten Zoomstufen?</summary>
    public static bool Erlaubt(int z, int x, int y)
    {
        if (z is < MinZoom or > MaxZoom)
        {
            return false;
        }

        var g = KartenGebiet.Revier;
        var n = 1 << z;
        static double KachelX(double laenge, int n) => (laenge + 180) / 360 * n;
        static double KachelY(double breite, int n)
        {
            var s = Math.Sin(breite * Math.PI / 180);
            return (0.5 - Math.Log((1 + s) / (1 - s)) / (4 * Math.PI)) * n;
        }

        return x >= Math.Floor(KachelX(g.West, n)) - 1 && x <= Math.Floor(KachelX(g.Ost, n)) + 1
            && y >= Math.Floor(KachelY(g.Nord, n)) - 1 && y <= Math.Floor(KachelY(g.Sued, n)) + 1;
    }

    /// <summary>PNG der Kachel (aus dem Zwischenspeicher oder frisch geholt); null, wenn OpenSeaMap sie gerade nicht liefert.</summary>
    public async Task<byte[]?> KachelAsync(int z, int x, int y, CancellationToken ct)
    {
        var datei = Path.Combine(options.Value.DatenPfad(Path.Combine("karte", "openseamap", z.ToString(System.Globalization.CultureInfo.InvariantCulture))), $"{x}_{y}.png");
        var info = new FileInfo(datei);
        if (info.Exists && uhr.GetUtcNow() - info.LastWriteTimeUtc < Gueltig)
        {
            return await File.ReadAllBytesAsync(datei, ct);
        }

        await abrufe.WaitAsync(ct);
        try
        {
            using var client = http.CreateClient(HttpName);
            using var res = await client.GetAsync(new Uri($"{Quelle}/{z}/{x}/{y}.png"), ct);
            if (res.StatusCode == HttpStatusCode.NotFound)
            {
                // Leere Kachel: als leere Datei merken, damit sie nicht immer wieder angefragt wird.
                await File.WriteAllBytesAsync(datei, [], ct);
                return [];
            }

            res.EnsureSuccessStatusCode();
            var bytes = await res.Content.ReadAsByteArrayAsync(ct);
            var tmp = datei + ".tmp";
            await File.WriteAllBytesAsync(tmp, bytes, ct);
            File.Move(tmp, datei, true);
            return bytes;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException && !ct.IsCancellationRequested)
        {
            LogFehler(log, z, x, y, ex);
            // Lieber eine veraltete Kachel als keine.
            return info.Exists ? await File.ReadAllBytesAsync(datei, ct) : null;
        }
        finally
        {
            abrufe.Release();
        }
    }

    public static void Map(RouteGroupBuilder group)
    {
        ArgumentNullException.ThrowIfNull(group);
        // Ohne Anmeldung: Die Kacheln stehen als <image> in der Karte (ohne Token) und enthalten nur öffentliche OpenSeaMap-Daten.
        group.MapGet("/karte/openseamap/{z:int}/{x:int}/{y:int}", async (int z, int x, int y, HttpContext ctx, OpenSeaMapKacheln k, CancellationToken ct) =>
        {
            if (!Erlaubt(z, x, y))
            {
                return Results.NotFound();
            }

            var png = await k.KachelAsync(z, x, y, ct);
            if (png is null)
            {
                return Results.StatusCode(StatusCodes.Status502BadGateway);
            }

            ctx.Response.Headers.CacheControl = "public, max-age=604800";
            return png.Length == 0 ? Results.NoContent() : Results.File(png, "image/png");
        }).AllowAnonymous();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "OpenSeaMap-Kachel {Z}/{X}/{Y} ließ sich nicht abrufen.")]
    private static partial void LogFehler(ILogger logger, int z, int x, int y, Exception ex);
}
