namespace Verein.Core.Plattform;

/// <summary>Rechte, die die Module der Vereinsverwaltung definieren (Auszug für den PoC).</summary>
public static class Rechte
{
    public const string MitgliederLesen = "mitglieder.lesen";
    public const string MitgliederBearbeiten = "mitglieder.bearbeiten";
    public const string EventsBearbeiten = "events.bearbeiten";
    public const string ChatModerieren = "chat.moderieren";
    public const string SystemModule = "system.module";

    public static readonly IReadOnlyList<string> Alle =
        [MitgliederLesen, MitgliederBearbeiten, EventsBearbeiten, ChatModerieren, SystemModule];
}
