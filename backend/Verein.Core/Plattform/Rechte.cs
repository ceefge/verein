namespace Verein.Core.Plattform;

/// <summary>Rechte, die die Module der Vereinsverwaltung definieren (Auszug für den PoC).</summary>
public static class Rechte
{
    public const string MitgliederLesen = "mitglieder.lesen";
    public const string MitgliederBearbeiten = "mitglieder.bearbeiten";
    public const string EventsBearbeiten = "events.bearbeiten";
    public const string ChatModerieren = "chat.moderieren";
    public const string GruppenBearbeiten = "gruppen.bearbeiten";
    public const string BeitraegeLesen = "beitraege.lesen";
    public const string BeitraegeBearbeiten = "beitraege.bearbeiten";
    public const string ArbeitsstundenBestaetigen = "arbeitsstunden.bestaetigen";
    public const string ArbeitsstundenStundenzettel = "arbeitsstunden.stundenzettel";
    public const string HafenLesen = "hafen.lesen";
    public const string HafenBearbeiten = "hafen.bearbeiten";
    public const string ArbeitsdienstEinladen = "arbeitsdienst.einladen";
    public const string SystemModule = "system.module";
    public const string SystemMail = "system.mail";
    public const string SystemBenutzer = "system.benutzer";
    public const string SystemProtokoll = "system.protokoll";

    /// <summary>Bilder von Vereinsbooten pflegen und unpassende Bilder (auch von Mitgliedern) entfernen.</summary>
    public const string BilderVerwalten = "bilder.verwalten";

    public static readonly IReadOnlyList<string> Alle =
    [
        MitgliederLesen, MitgliederBearbeiten, GruppenBearbeiten, EventsBearbeiten, ChatModerieren, BeitraegeLesen,
        BeitraegeBearbeiten, ArbeitsstundenBestaetigen, ArbeitsstundenStundenzettel, ArbeitsdienstEinladen, HafenLesen, HafenBearbeiten, SystemModule, SystemMail, SystemBenutzer, SystemProtokoll, BilderVerwalten,
    ];

    /// <summary>Berechtigungsgruppe der Geschäftsstelle (per Migration angelegt, in der Benutzerverwaltung anpassbar).</summary>
    public const string RolleGeschaeftsstelle = "Geschäftsstelle";
}
