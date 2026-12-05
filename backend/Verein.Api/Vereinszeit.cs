using Microsoft.Extensions.Options;

namespace Verein.Api;

/// <summary>Jetzt und Heute in Vereinszeit (Europe/Berlin) – unabhängig von der Zeitzone des Servers.</summary>
public sealed class Vereinszeit(TimeProvider zeit, IOptions<AppOptions> options)
{
    private readonly TimeZoneInfo zone = options.Value.Zone;

    public DateTimeOffset Jetzt => zeit.GetUtcNow();

    public DateOnly Heute => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(Jetzt, zone).DateTime);

    public TimeZoneInfo Zone => zone;
}
