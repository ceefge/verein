namespace Verein.Core.Plattform;

/// <summary>Rechte, die die Module der Vereinsverwaltung definieren (Auszug für den PoC).</summary>
public static class Rechte
{
    public const string MitgliederLesen = "mitglieder.lesen";
    public const string MitgliederBearbeiten = "mitglieder.bearbeiten";
    public const string EventsBearbeiten = "events.bearbeiten";
    public const string ChatModerieren = "chat.moderieren";

    /// <summary>Chat verwalten (Admin): Kanäle inaktiv setzen und löschen, Beiträge und Anhänge endgültig entfernen, Speicherplatz.</summary>
    public const string ChatVerwalten = "chat.verwalten";
    public const string GruppenBearbeiten = "gruppen.bearbeiten";
    public const string BeitraegeLesen = "beitraege.lesen";
    public const string BeitraegeBearbeiten = "beitraege.bearbeiten";
    public const string ArbeitsstundenBestaetigen = "arbeitsstunden.bestaetigen";
    public const string ArbeitsstundenStundenzettel = "arbeitsstunden.stundenzettel";
    public const string HafenLesen = "hafen.lesen";
    public const string HafenBearbeiten = "hafen.bearbeiten";

    /// <summary>Alle Bootsdaten (Maße, Typ, Liegeort, Bootsleute, Schäden, Historie). Ohne dieses Recht sieht jedes
    /// Mitglied nur Name, Länge, Eigner und Bilder.</summary>
    public const string BooteLesen = "boote.lesen";

    public const string BooteBearbeiten = "boote.bearbeiten";
    /// <summary>Tore, Schlüssel/Chips und wer welchen Schlüssel hat sehen.</summary>
    public const string SchluesselLesen = "schluessel.lesen";

    /// <summary>Tore anlegen und Mitglieder für Tore freischalten (Schlüssel ausgeben und zurücknehmen).</summary>
    public const string SchluesselBearbeiten = "schluessel.bearbeiten";

    /// <summary>Haftpflicht-Nachweise der Boote prüfen (verifizieren, Gültigkeit), auswerten und an fehlende erinnern.</summary>
    public const string VersicherungPruefen = "versicherung.pruefen";

    /// <summary>Kassenbuch der Barkasse sehen (Buchungen, Saldo, Kassenzählungen) und als CSV exportieren.</summary>
    public const string KassenbuchLesen = "kassenbuch.lesen";

    /// <summary>Im Kassenbuch buchen, stornieren, Belege anhängen und Kassenzählungen erfassen (Löschen und Ändern gibt es nicht).</summary>
    public const string KassenbuchBearbeiten = "kassenbuch.bearbeiten";

    public const string ArbeitsdienstEinladen = "arbeitsdienst.einladen";
    public const string SystemModule = "system.module";
    public const string SystemMail = "system.mail";
    public const string SystemBenutzer = "system.benutzer";
    public const string SystemProtokoll = "system.protokoll";

    /// <summary>KI-Zugang einrichten (Anbieter, API-Schlüssel, Modell, Tageslimit) und testen.</summary>
    public const string SystemKi = "system.ki";

    /// <summary>Den KI-Assistenten benutzen (sieht dabei nur, was der Benutzer ohnehin sehen darf).</summary>
    public const string KiNutzen = "ki.nutzen";

    /// <summary>Bilder von Vereinsbooten pflegen und unpassende Bilder (auch von Mitgliedern) entfernen.</summary>
    public const string BilderVerwalten = "bilder.verwalten";

    public static readonly IReadOnlyList<string> Alle =
    [
        MitgliederLesen, MitgliederBearbeiten, GruppenBearbeiten, EventsBearbeiten, ChatModerieren, ChatVerwalten, BeitraegeLesen,
        BeitraegeBearbeiten, ArbeitsstundenBestaetigen, ArbeitsstundenStundenzettel, ArbeitsdienstEinladen, HafenLesen, HafenBearbeiten, BooteLesen, BooteBearbeiten, VersicherungPruefen, SchluesselLesen, SchluesselBearbeiten, KassenbuchLesen, KassenbuchBearbeiten, SystemModule, SystemMail, SystemBenutzer, SystemProtokoll, SystemKi, KiNutzen, BilderVerwalten,
    ];

    /// <summary>
    /// Berechtigungsgruppe „Admin“: hat immer alle Rechte (auch künftige), wird beim Start abgeglichen und ist in der
    /// Verwaltung geschützt (Rechte nicht änderbar, nicht umbenennbar, nicht löschbar).
    /// </summary>
    public const string RolleAdmin = "Admin";

    /// <summary>Ist das der Name der geschützten Admin-Gruppe (ohne Rücksicht auf Groß-/Kleinschreibung)?</summary>
    public static bool IstAdmin(string? rollenName) => string.Equals(rollenName?.Trim(), RolleAdmin, StringComparison.OrdinalIgnoreCase);

    /// <summary>Berechtigungsgruppe der Geschäftsstelle (per Migration angelegt, in der Benutzerverwaltung anpassbar).</summary>
    public const string RolleGeschaeftsstelle = "Geschäftsstelle";

    /// <summary>Berechtigungsgruppe des Kassenwarts (per Migration angelegt, in der Benutzerverwaltung anpassbar).</summary>
    public const string RolleKassenwart = "Kassenwart";
}
