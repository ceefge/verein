namespace Verein.Api;

public sealed class AppOptions
{
    public const string Section = "App";

    /// <summary>Beim ersten Start Demodaten einspielen (Mitglieder, Termine, Chat), wenn die DB leer ist.</summary>
    public bool DemoDaten { get; set; }

    /// <summary>Vereinszeit für Serientermine und Anzeige.</summary>
    public string Zeitzone { get; set; } = "Europe/Berlin";

    /// <summary>Liegeplatzgebühr je Saison und Meter Bootslänge (PoC; später Gebührenordnung im Hafen-Modul).</summary>
    public decimal HafenGebuehrJeMeter { get; set; } = 48m;

    /// <summary>Winterlager je Winter und Meter Bootslänge.</summary>
    public decimal WinterlagerGebuehrJeMeter { get; set; } = 30m;

    public TimeZoneInfo Zone => TimeZoneInfo.FindSystemTimeZoneById(Zeitzone);
}
