using System.Diagnostics;
using System.Globalization;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Protokollierung;

/// <summary>
/// Schreibt jeden Abruf bei einem externen Dienst ins Protokoll (Art <see cref="ProtokollArt.Datenabruf"/>): Quelle, Adresse
/// (Abfrage gekürzt), Status, Größe und Dauer bzw. Fehler. Hängt an allen benannten und getypten HttpClients
/// (<c>ConfigureHttpClientDefaults</c>), außer den ausgenommenen (KI). Ein Fehler beim Protokollieren stört den Abruf nicht.
/// </summary>
public sealed partial class DatenabrufProtokoll(IServiceScopeFactory scopes, ILogger<DatenabrufProtokoll> log) : DelegatingHandler
{
    public const string ObjektTyp = "Datenabruf";

    private const int MaxAdresse = 400;

    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Lesbarer Name der Quelle zur Adresse.</summary>
    public static string Quelle(Uri? url)
    {
        var host = url?.Host ?? "";
        return host switch
        {
            _ when host.EndsWith("dwd.de", StringComparison.OrdinalIgnoreCase) => "DWD",
            _ when host.EndsWith("bsh.de", StringComparison.OrdinalIgnoreCase) => "BSH",
            _ when host.EndsWith("pegelonline.wsv.de", StringComparison.OrdinalIgnoreCase) => "WSV (Pegelonline)",
            _ when host.EndsWith("open-meteo.com", StringComparison.OrdinalIgnoreCase) => "Open-Meteo",
            _ when host.EndsWith("openseamap.org", StringComparison.OrdinalIgnoreCase) => "OpenSeaMap",
            _ when host.Contains("overpass", StringComparison.OrdinalIgnoreCase)
                   || (url?.AbsolutePath.Contains("overpass", StringComparison.OrdinalIgnoreCase) ?? false) => "OpenStreetMap (Overpass)",
            _ when host.EndsWith("openstreetmap.de", StringComparison.OrdinalIgnoreCase)
                   || host.EndsWith("openstreetmap.org", StringComparison.OrdinalIgnoreCase) => "OpenStreetMap",
            _ when host.EndsWith("copernicus.eu", StringComparison.OrdinalIgnoreCase) => "Copernicus",
            _ => host,
        };
    }

    /// <summary>Adresse ohne Schema, Abfrage auf <see cref="MaxAdresse"/> Zeichen gekürzt.</summary>
    public static string Adresse(Uri? url)
    {
        if (url is null)
        {
            return "";
        }

        var s = url.Host + url.PathAndQuery;
        return s.Length > MaxAdresse ? string.Concat(s.AsSpan(0, MaxAdresse), " …") : s;
    }

    public static string Groesse(long? bytes) => bytes switch
    {
        null => "Größe unbekannt",
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => string.Create(De, $"{bytes / 1024.0:0.#} KB"),
        _ => string.Create(De, $"{bytes / 1024.0 / 1024.0:0.#} MB"),
    };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var sw = Stopwatch.StartNew();
        try
        {
            var antwort = await base.SendAsync(request, ct);
            var ms = sw.ElapsedMilliseconds;
            var text = string.Create(De, $"{request.Method} {Adresse(request.RequestUri)} → {(int)antwort.StatusCode} {antwort.StatusCode}, "
                + $"{Groesse(antwort.Content.Headers.ContentLength)}, {ms} ms");
            await SchreibenAsync(Quelle(request.RequestUri), text);
            return antwort;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException)
        {
            var text = string.Create(De, $"{request.Method} {Adresse(request.RequestUri)} → Fehler nach {sw.ElapsedMilliseconds} ms: {ex.Message}");
            await SchreibenAsync(Quelle(request.RequestUri), text);
            throw;
        }
    }

    private async Task SchreibenAsync(string quelle, string text)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<VereinDbContext>();
            db.Protokoll.Add(new ProtokollEintrag
            {
                Art = ProtokollArt.Datenabruf, ObjektTyp = ObjektTyp, ObjektName = quelle, Text = text, KontoName = "System",
            });
            await db.SaveChangesAsync(CancellationToken.None);
        }
#pragma warning disable CA1031 // Protokollieren darf den Abruf nie scheitern lassen.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogFehler(log, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Datenabruf ließ sich nicht protokollieren.")]
    private static partial void LogFehler(ILogger logger, Exception ex);
}

/// <summary>Hängt <see cref="DatenabrufProtokoll"/> an jeden HttpClient außer den ausgenommenen (KI-Assistent: keine Datenbeschaffung).</summary>
public sealed class DatenabrufProtokollFilter(IServiceScopeFactory scopes, ILoggerFactory logs) : Microsoft.Extensions.Http.IHttpMessageHandlerBuilderFilter
{
    public static readonly HashSet<string> Ausgenommen = [Ki.KiClientFabrik.HttpName];

    public Action<Microsoft.Extensions.Http.HttpMessageHandlerBuilder> Configure(Action<Microsoft.Extensions.Http.HttpMessageHandlerBuilder> next)
    {
        ArgumentNullException.ThrowIfNull(next);
        return b =>
        {
            next(b);
            if (b.Name is not { } n || !Ausgenommen.Contains(n))
            {
                b.AdditionalHandlers.Insert(0, new DatenabrufProtokoll(scopes, logs.CreateLogger<DatenabrufProtokoll>()));
            }
        };
    }
}
