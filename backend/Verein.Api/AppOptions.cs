namespace Verein.Api;

public sealed class AppOptions
{
    public const string Section = "App";

    /// <summary>Beim ersten Start Demodaten einspielen (Mitglieder, Termine, Chat), wenn die DB leer ist.</summary>
    public bool DemoDaten { get; set; }

    /// <summary>Vereinszeit für Serientermine und Anzeige.</summary>
    public string Zeitzone { get; set; } = "Europe/Berlin";

    public TimeZoneInfo Zone => TimeZoneInfo.FindSystemTimeZoneById(Zeitzone);
}
