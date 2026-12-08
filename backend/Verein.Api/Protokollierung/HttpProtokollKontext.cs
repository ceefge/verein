using System.Net;
using System.Security.Claims;
using Microsoft.Extensions.Options;
using Verein.Data.Protokollierung;

namespace Verein.Api.Protokollierung;

/// <summary>Handelnder aus der laufenden Anfrage; ohne Anfrage (Hintergrunddienste, Demodaten) „System“.</summary>
public sealed class HttpProtokollKontext(IHttpContextAccessor http, IOptions<AppOptions> options, TimeProvider clock) : IProtokollKontext
{
    private readonly TimeZoneInfo zone = options.Value.Zone;

    public Guid? KontoId
    {
        get
        {
            var id = http.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);
            return Guid.TryParse(id, out var g) ? g : null;
        }
    }

    public string SystemName { get; set; } = "System";

    public string? Ip => IpVon(http.HttpContext);

    public Guid VorgangId { get; } = Guid.CreateVersion7();

    public TimeZoneInfo Zone => zone;

    public DateTimeOffset Jetzt => clock.GetUtcNow();

    /// <summary>Client-IP (hinter Caddy aus X-Forwarded-For, siehe App:TrustForwardedHeaders), IPv4 ohne ::ffff:-Präfix.</summary>
    public static string? IpVon(HttpContext? ctx)
    {
        var ip = ctx?.Connection.RemoteIpAddress;
        if (ip is null)
        {
            return null;
        }

        return (ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip).ToString();
    }

    public static bool IstGueltig(string? ip) => IPAddress.TryParse(ip, out _);
}
