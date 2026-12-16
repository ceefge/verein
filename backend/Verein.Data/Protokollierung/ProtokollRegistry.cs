using System.Globalization;
using Verein.Core.Arbeitsdienst;
using Verein.Core.Chat;
using Verein.Core.Events;
using Verein.Core.Finanzen;
using Verein.Core.Hafen;
using Verein.Core.Kassenbuch;
using Verein.Core.Mitglieder;
using Verein.Core.Plattform;
using Verein.Core.Schluessel;
using Verein.Core.Tiden;

namespace Verein.Data.Protokollierung;

/// <summary>Nachschlagen des Anzeigenamens eines anderen Objekts (Typ, ID) – aus dem Tracker oder vorab geladen.</summary>
public delegate string? Nachschlagen(Type typ, Guid? id);

/// <summary>Wie ein Entitätstyp im Protokoll erscheint (docs/PROTOKOLL.md 2.1, 4.1).</summary>
public sealed class ProtokollTyp
{
    public required string Name { get; init; }

    /// <summary>Lesbare Bezeichnung des Objekts.</summary>
    public Func<object, Nachschlagen, TimeZoneInfo, string>? Bezeichnung { get; init; }

    /// <summary>Übergeordnete Objekte, deren Historie den Eintrag mitzeigt.</summary>
    public Func<object, (Type Typ, Guid? Id)>? Bezug { get; init; }

    public Func<object, (Type Typ, Guid? Id)>? Bezug2 { get; init; }

    /// <summary>Felder, die nicht protokolliert werden (technisch, ohne Aussagewert).</summary>
    public IReadOnlySet<string> Ignorieren { get; init; } = new HashSet<string>();
}

/// <summary>Welche Typen wie protokolliert werden. Nicht registrierte, nicht ausgenommene Typen erscheinen mit Klassennamen.</summary>
public static class ProtokollRegistry
{
    /// <summary>Nie protokolliert: eigener Verlauf, technische Daten oder zu viel Rauschen.</summary>
    public static readonly IReadOnlySet<Type> Ausgenommen = new HashSet<Type>
    {
        typeof(ProtokollEintrag), typeof(Anmeldesperre), typeof(AuthToken), typeof(KennwortReset), typeof(MailAusgang), typeof(MailAnhang),
        typeof(Nachricht), typeof(KanalMitglied), typeof(MitgliedEreignis), typeof(BootEreignis), typeof(TerminEinladung),
        typeof(Nummernkreis), typeof(TidePegel), typeof(TideAstroWert), typeof(KiNutzung),
    };

    /// <summary>Überall ignoriert.</summary>
    public static readonly IReadOnlySet<string> ImmerIgnorieren = new HashSet<string>(StringComparer.Ordinal)
    {
        "Id", "Version", "GeaendertAm", "GeaendertVon",
    };

    /// <summary>Nur „neu gesetzt“, nie der Wert.</summary>
    public static readonly IReadOnlySet<string> Geheim = new HashSet<string>(StringComparer.Ordinal)
    {
        "PasswordHash", "TokenHash", "KennwortGeschuetzt", "SchluesselGeschuetzt", "IbanGeschuetzt",
    };

    private static string T(DateTimeOffset z, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(z, zone).ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

    private static string T(DateOnly d) => d.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

    private static string Z(decimal d) => d.ToString("0.##", CultureInfo.GetCultureInfo("de-DE"));

    private static ProtokollTyp Typ<TEntity>(Func<TEntity, Nachschlagen, TimeZoneInfo, string> bezeichnung,
        Func<TEntity, (Type, Guid?)>? bezug = null, Func<TEntity, (Type, Guid?)>? bezug2 = null, params string[] ignorieren) =>
        new()
        {
            Name = typeof(TEntity).Name,
            Bezeichnung = (o, n, z) => bezeichnung((TEntity)o, n, z),
            Bezug = bezug is null ? null : o => bezug((TEntity)o),
            Bezug2 = bezug2 is null ? null : o => bezug2((TEntity)o),
            Ignorieren = new HashSet<string>(ignorieren, StringComparer.Ordinal),
        };

    public static readonly IReadOnlyDictionary<Type, ProtokollTyp> Typen = new Dictionary<Type, ProtokollTyp>
    {
        [typeof(Mitglied)] = Typ<Mitglied>((m, _, _) => $"{m.Mitgliedsnummer} {m.Vorname} {m.Nachname}"),
        [typeof(Gruppe)] = Typ<Gruppe>((g, _, _) => g.Name),
        [typeof(GruppenZugehoerigkeit)] = Typ<GruppenZugehoerigkeit>((g, n, _) => $"{n(typeof(Mitglied), g.MitgliedId)} in {n(typeof(Gruppe), g.GruppeId)}",
            g => (typeof(Mitglied), g.MitgliedId), g => (typeof(Gruppe), g.GruppeId)),
        [typeof(Beitragsgruppe)] = Typ<Beitragsgruppe>((g, _, _) => g.Name),

        [typeof(Boot)] = Typ<Boot>((b, _, _) => b.Name, b => (typeof(Mitglied), b.EignerId)),
        [typeof(Bereich)] = Typ<Bereich>((b, _, _) => b.Name),
        [typeof(Platz)] = Typ<Platz>((p, n, _) => $"{n(typeof(Bereich), p.BereichId)} {p.Nummer}".Trim()),
        [typeof(Belegung)] = Typ<Belegung>((b, n, _) => $"Platz {n(typeof(Platz), b.PlatzId)} – {n(typeof(Boot), b.BootId)}",
            b => (typeof(Platz), b.PlatzId), b => (typeof(Boot), b.BootId)),
        [typeof(Bootsmann)] = Typ<Bootsmann>((b, n, _) => $"{n(typeof(Boot), b.BootId)}: {n(typeof(Mitglied), b.MitgliedId)}",
            b => (typeof(Boot), b.BootId), b => (typeof(Mitglied), b.MitgliedId)),
        [typeof(Reservierung)] = Typ<Reservierung>((r, n, _) => $"Reservierung {n(typeof(Boot), r.BootId)}: {n(typeof(Mitglied), r.MitgliedId)}",
            r => (typeof(Boot), r.BootId), r => (typeof(Mitglied), r.MitgliedId)),
        [typeof(Wartelisteneintrag)] = Typ<Wartelisteneintrag>((w, n, _) => $"Warteliste {w.Anlage}: {n(typeof(Mitglied), w.MitgliedId)}",
            w => (typeof(Mitglied), w.MitgliedId)),
        [typeof(Schaden)] = Typ<Schaden>((s, n, _) => $"{n(typeof(Boot), s.BootId)}: {s.Titel}", s => (typeof(Boot), s.BootId)),
        [typeof(Tarifstufe)] = Typ<Tarifstufe>((t, _, _) => $"Tarif {t.Anlage} bis {(t.BisLaenge is { } l ? Z(l) + " m" : "∞")}"),

        [typeof(Tor)] = Typ<Tor>((t, _, _) => $"Tor {t.Name}"),
        [typeof(Schliessmittel)] = Typ<Schliessmittel>((s, _, _) =>
            $"{(s.Art == SchliessmittelArt.Chip ? "Chip" : "Schlüssel")} {(s.Nummer.Length > 0 ? s.Nummer : "ohne Nr.")}"),
        [typeof(SchliessmittelTor)] = Typ<SchliessmittelTor>((s, n, _) => $"{n(typeof(Schliessmittel), s.SchliessmittelId)} öffnet {n(typeof(Tor), s.TorId)}",
            s => (typeof(Schliessmittel), s.SchliessmittelId), s => (typeof(Tor), s.TorId)),
        [typeof(SchluesselAusgabe)] = Typ<SchluesselAusgabe>((a, n, _) => $"{n(typeof(Schliessmittel), a.SchliessmittelId)} an {n(typeof(Mitglied), a.MitgliedId)}",
            a => (typeof(Mitglied), a.MitgliedId), a => (typeof(Schliessmittel), a.SchliessmittelId)),

        [typeof(Kassenbuchung)] = Typ<Kassenbuchung>((k, _, _) => $"Kassenbuchung {k.Jahr}-{k.Nummer:0000} ({(k.Art == KassenArt.Einnahme ? "Einnahme" : "Ausgabe")} {Z(k.Betrag)} €)"),
        [typeof(Kassenzaehlung)] = Typ<Kassenzaehlung>((k, _, _) => $"Kassenzählung {T(k.Datum)}"),
        [typeof(KassenKategorie)] = Typ<KassenKategorie>((k, _, _) => $"Kassenkategorie {k.Name} ({(k.Art == KassenArt.Einnahme ? "Einnahme" : "Ausgabe")})"),
        [typeof(KassenFestschreibung)] = Typ<KassenFestschreibung>((f, _, _) => $"Kassenbuch festgeschrieben bis {T(f.Bis)}"),
        [typeof(KassenBeleg)] = Typ<KassenBeleg>((k, n, _) => $"Beleg „{k.Dateiname}“ zu {n(typeof(Kassenbuchung), k.BuchungId)}",
            k => (typeof(Kassenbuchung), k.BuchungId), null, nameof(KassenBeleg.Daten)),

        [typeof(Termin)] = Typ<Termin>((t, _, z) => $"{t.Titel} ({T(t.Beginn, z)})"),
        [typeof(Anmeldung)] = Typ<Anmeldung>((a, n, _) => $"{n(typeof(Termin), a.TerminId)}: {n(typeof(Konto), a.KontoId)}",
            a => (typeof(Termin), a.TerminId), a => (typeof(Konto), a.KontoId)),

        [typeof(Stundenzettel)] = Typ<Stundenzettel>((s, _, _) => $"{s.Bezeichnung} ({T(s.Datum)})"),
        [typeof(Arbeitseinsatz)] = Typ<Arbeitseinsatz>((a, n, _) => $"{n(typeof(Mitglied), a.MitgliedId)}: {Z(a.Stunden)} h am {T(a.Datum)}",
            a => (typeof(Mitglied), a.MitgliedId), a => (typeof(Stundenzettel), a.StundenzettelId)),

        [typeof(Rechnung)] = Typ<Rechnung>((r, n, _) => $"Rechnung {r.Nummer ?? "(Entwurf)"} {n(typeof(Mitglied), r.MitgliedId)}",
            r => (typeof(Mitglied), r.MitgliedId)),
        [typeof(Sollbuchung)] = Typ<Sollbuchung>((s, n, _) => $"{s.Zweck} {n(typeof(Mitglied), s.MitgliedId)}", s => (typeof(Mitglied), s.MitgliedId)),
        [typeof(Zahlung)] = Typ<Zahlung>((z, n, _) => $"Zahlung {Z(z.Betrag)} € zu {n(typeof(Sollbuchung), z.SollbuchungId)}",
            z => (typeof(Sollbuchung), z.SollbuchungId)),
        [typeof(Mahnung)] = Typ<Mahnung>((m, n, _) => $"Mahnung Stufe {m.Stufe} {n(typeof(Mitglied), m.MitgliedId)}", m => (typeof(Mitglied), m.MitgliedId)),
        [typeof(MahnPosition)] = Typ<MahnPosition>((p, n, _) => $"{n(typeof(Mahnung), p.MahnungId)}: {n(typeof(Sollbuchung), p.SollbuchungId)}",
            p => (typeof(Mahnung), p.MahnungId), p => (typeof(Sollbuchung), p.SollbuchungId)),
        [typeof(MahnEinstellung)] = Typ<MahnEinstellung>((_, _, _) => "Mahnwesen"),
        // IBAN nur maskiert (IbanMaskiert) bzw. „neu gesetzt“ (IbanGeschuetzt, siehe Geheim); der Scan selbst nicht.
        [typeof(Lastschriftmandat)] = Typ<Lastschriftmandat>((l, n, _) => $"Lastschriftmandat {l.Mandatsreferenz} {n(typeof(Mitglied), l.MitgliedId)}",
            l => (typeof(Mitglied), l.MitgliedId), null, nameof(Lastschriftmandat.ScanDaten), nameof(Lastschriftmandat.ScanMimeTyp), nameof(Lastschriftmandat.Erstellt),
            nameof(Lastschriftmandat.OnlineText), nameof(Lastschriftmandat.OnlineIp)),
        [typeof(BankEinstellung)] = Typ<BankEinstellung>((_, _, _) => "Bankverbindung & SEPA"),
        [typeof(Lastschrifteinzug)] = Typ<Lastschrifteinzug>((e, _, _) => $"Lastschriftlauf {e.MsgId} ({e.Anzahl} Lastschriften, {Z(e.Summe)} €)", null, null,
            nameof(Lastschrifteinzug.Erstellt)),
        [typeof(EinzugPosten)] = Typ<EinzugPosten>((p, n, _) => $"Lastschrift {p.EndToEndId} {n(typeof(Mitglied), p.MitgliedId)}",
            p => (typeof(Mitglied), p.MitgliedId), p => (typeof(Lastschrifteinzug), p.EinzugId)),

        [typeof(Konto)] = Typ<Konto>((k, _, _) => k.Name == k.Email ? k.Email : $"{k.Name} <{k.Email}>", null, null,
            nameof(Konto.ZuletztAktiv), nameof(Konto.ChatMailGemeldetBis), nameof(Konto.ChatMailLetzterTag), nameof(Konto.ErstelltAm),
            nameof(Konto.SignalCodeHash), nameof(Konto.SignalCodeAblauf), nameof(Konto.SignalCodeVersuche)),
        [typeof(KontoRolle)] = Typ<KontoRolle>((r, n, _) => $"{n(typeof(Konto), r.KontoId)}: {n(typeof(Rolle), r.RolleId)}",
            r => (typeof(Konto), r.KontoId), r => (typeof(Rolle), r.RolleId)),
        [typeof(Rolle)] = Typ<Rolle>((r, _, _) => r.Name),
        [typeof(ModulEinstellung)] = Typ<ModulEinstellung>((m, _, _) => $"Modul {m.Key}"),
        [typeof(Kanal)] = Typ<Kanal>((k, _, _) => k.Name),
        [typeof(Kommentar)] = Typ<Kommentar>((k, _, _) => $"Kommentar zu {k.Thema}"),
        [typeof(ProtokollEinstellung)] = Typ<ProtokollEinstellung>((_, _, _) => "Protokoll-Einstellungen"),
        [typeof(MailEinstellung)] = Typ<MailEinstellung>((_, _, _) => "Mail-Versand (SMTP)"),
        [typeof(SignalEinstellung)] = Typ<SignalEinstellung>((_, _, _) => "Signal-Versand"),
        [typeof(KiEinstellung)] = Typ<KiEinstellung>((_, _, _) => "KI-Assistent"),
        [typeof(Bild)] = Typ<Bild>((b, n, _) => $"Bild: {(b.ObjektTyp == Bild.Mitglied ? n(typeof(Mitglied), b.ObjektId) : n(typeof(Boot), b.ObjektId))}"
                + (b.Unterschrift.Length > 0 ? $" – {b.Unterschrift}" : ""),
            b => (b.ObjektTyp == Bild.Mitglied ? typeof(Mitglied) : typeof(Boot), b.ObjektId), null,
            nameof(Bild.Daten), nameof(Bild.Vorschau), nameof(Bild.ObjektTyp), nameof(Bild.ObjektId), nameof(Bild.HochgeladenVon), nameof(Bild.HochgeladenAm)),
        [typeof(Rechtstext)] = Typ<Rechtstext>((r, _, _) => r.Art == Rechtstext.Impressum ? "Impressum" : "Datenschutzerklärung"),
    };

    /// <summary>Fremdschlüssel nach Namenskonvention: <c>MitgliedId</c> → Mitglied, <c>ErstelltVon</c> → Konto.</summary>
    public static Type? Verweis(string feld)
    {
        ArgumentNullException.ThrowIfNull(feld);
        switch (feld)
        {
            case "EignerId":
                return typeof(Mitglied);
            case "GebuehrSollId":
                return typeof(Sollbuchung);
            case "ElternId":
                return typeof(Kommentar);
            case "BuchungId":
                return typeof(Kassenbuchung);
            case "KategorieId":
                return typeof(KassenKategorie);
            case "MandatId":
                return typeof(Lastschriftmandat);
            case "EinzugId":
                return typeof(Lastschrifteinzug);
        }

        if (feld.EndsWith("Von", StringComparison.Ordinal) && feld.Length > 3)
        {
            return typeof(Konto);
        }

        if (feld.EndsWith("Id", StringComparison.Ordinal) && feld.Length > 2)
        {
            var name = feld[..^2];
            return Typen.Keys.FirstOrDefault(t => t.Name == name);
        }

        return null;
    }

    private static readonly Dictionary<string, string> Feldnamen = new(StringComparer.Ordinal)
    {
        ["Email"] = "E-Mail", ["Plz"] = "PLZ", ["Strasse"] = "Straße", ["Laenge"] = "Länge", ["GewichtKg"] = "Gewicht (kg)",
        ["MaxLaenge"] = "Max. Länge", ["MaxBreite"] = "Max. Breite", ["FaelltTrocken"] = "Fällt trocken", ["Taetigkeit"] = "Tätigkeit",
        ["Faellig"] = "Fällig", ["Gebuehr"] = "Gebühr", ["GebuehrSollId"] = "Gebühren-Sollbuchung", ["Gebuehr1"] = "Gebühr Stufe 1",
        ["Gebuehr2"] = "Gebühr Stufe 2", ["Gebuehr3"] = "Gebühr Stufe 3", ["Text1"] = "Text Stufe 1", ["Text2"] = "Text Stufe 2",
        ["Text3"] = "Text Stufe 3", ["Begruendung"] = "Begründung", ["Uebergangen"] = "Übergangen", ["WunschLaenge"] = "Wunschlänge",
        ["WunschBreite"] = "Wunschbreite", ["WunschTiefgang"] = "Wunschtiefgang", ["BisLaenge"] = "Bis Länge", ["JeMeter"] = "Je Meter",
        ["PasswordHash"] = "Kennwort", ["TokenHash"] = "Token", ["ChatMail"] = "Chat-Mail", ["ChatMailUhrzeit"] = "Chat-Mail Uhrzeit",
        ["TermineMail"] = "Termine per Mail", ["TidenStart"] = "Tiden auf der Startseite", ["TidenHafen"] = "Hafen für die Startseite", ["TidenWarnungen"] = "Wetterwarnungen auf der Startseite", ["EignerId"] = "Eigner", ["GueltigBis"] = "Gültig bis", ["ErstelltVon"] = "Erstellt von",
        ["GeprueftVon"] = "Geprüft von", ["GeprueftAm"] = "Geprüft am", ["ErfasstVon"] = "Erfasst von", ["ErfasstAm"] = "Erfasst am",
        ["GemeldetVon"] = "Gemeldet von", ["GemeldetAm"] = "Gemeldet am", ["ErledigtAm"] = "Erledigt am", ["VersendetAm"] = "Versendet am",
        ["KarenzTage"] = "Karenz (Tage)", ["AbstandTage"] = "Abstand (Tage)", ["FristTage"] = "Frist (Tage)",
        ["AnmeldungMoeglich"] = "Anmeldung möglich", ["HerkunftId"] = "Herkunft (Bezug)", ["ZettelZeile"] = "Zettelzeile",
        ["ElternId"] = "Antwort auf", ["ErstelltAm"] = "Erstellt am", ["BeantwortetAm"] = "Beantwortet am", ["Geloescht"] = "Gelöscht",
        ["Aktiv"] = "Aktiv", ["Pdf"] = "PDF", ["Rechte"] = "Rechte", ["Key"] = "Modul", ["Sollstunden"] = "Sollstunden",
        ["Stundensatz"] = "Stundensatz", ["Jahresbeitrag"] = "Jahresbeitrag", ["SerieId"] = "Serie",
        ["FristAnmeldungenTage"] = "Frist Anmeldungen (Tage)", ["FristAenderungenTage"] = "Frist Änderungen (Tage)",
        ["FristFinanzenJahre"] = "Frist Finanzen (Jahre)", ["SchwelleKennwort"] = "Schwelle falsche Kennwörter",
        ["SchwelleBenutzer"] = "Schwelle unbekannte Benutzer", ["FensterMinuten"] = "Zeitfenster (Min.)",
        ["SperreKontoMinuten"] = "Kontosperre (Min.)", ["SperreIpMinuten"] = "IP-Sperre (Min.)", ["AusnahmeIps"] = "Ausnahme-IPs",
        ["HinweisChat"] = "Hinweis per Chat", ["Hauptbild"] = "Hauptbild", ["PortraitZeigen"] = "Portrait in Liste und Chat zeigen", ["Unterschrift"] = "Bildunterschrift",
        ["MimeTyp"] = "Format", ["Hoehe"] = "Höhe", ["Schluessel"] = "Schlüssel/Chip", ["TorId"] = "Tor", ["SchliessmittelId"] = "Schlüssel/Chip", ["Nummer"] = "Nummer",
        ["Bezeichnung"] = "Bezeichnung",
        ["BuchungId"] = "Buchung", ["Sha256"] = "SHA-256", ["Groesse"] = "Größe (Bytes)", ["HochgeladenVon"] = "Hochgeladen von",
        ["HochgeladenAm"] = "Hochgeladen am", ["KategorieId"] = "Kategorie",
        ["KennwortGeschuetzt"] = "Kennwort", ["Host"] = "SMTP-Server", ["StartTls"] = "STARTTLS", ["Von"] = "Absender",
        ["VonName"] = "Absendername", ["JeMinute"] = "Nachrichten je Minute",
        ["Url"] = "Adresse", ["Absender"] = "Absendernummer", ["SignalNummer"] = "Signal-Nummer", ["SignalBestaetigtAm"] = "Signal-Nummer bestätigt am",
        ["ChatWeg"] = "Chat-Benachrichtigung per",
        ["SchluesselGeschuetzt"] = "API-Schlüssel", ["Anbieter"] = "KI-Anbieter", ["Modell"] = "Modell", ["TagesLimit"] = "Tageslimit je Benutzer",
        ["Reihenfolge"] = "Reihenfolge",
        ["Mandatsreferenz"] = "Mandatsreferenz", ["Unterschrieben"] = "Unterschrieben am", ["Kontoinhaber"] = "Kontoinhaber",
        ["IbanMaskiert"] = "IBAN", ["IbanGeschuetzt"] = "IBAN (verschlüsselt)", ["Bic"] = "BIC", ["ErsteNutzung"] = "Erste Nutzung",
        ["LetzteNutzung"] = "Letzte Nutzung", ["WiderrufenAm"] = "Widerrufen am", ["WiderrufNotiz"] = "Notiz zum Widerruf",
        ["ScanDateiname"] = "Scan des Mandats", ["Zahlungsweise"] = "Zahlungsweise", ["Zahlweg"] = "Zahlweg", ["MandatId"] = "Mandat",
        ["Iban"] = "IBAN", ["Bank"] = "Bank", ["GlaeubigerId"] = "Gläubiger-ID", ["VorlaufTage"] = "Vorlauf Lastschrift (Tage)",
        ["RuecklastschriftGebuehr"] = "Rücklastschriftgebühr", ["Ablehnungsgrund"] = "Ablehnungsgrund", ["ErsterEinzug"] = "Erster Einzug",
        ["OnlineErteiltAm"] = "Online erteilt am", ["Quelle"] = "Quelle", ["EinzugId"] = "Lastschriftlauf", ["EinzugPostenId"] = "Lastschrift",
        ["EndToEndId"] = "End-to-End-ID", ["Einzugsdatum"] = "Einzugstag", ["Sequenz"] = "Sequenz", ["RueckgabeAm"] = "Rückgabe am",
        ["RueckgabeGrund"] = "Rückgabegrund", ["RueckgabeGebuehr"] = "Rückgabegebühr", ["GebuchtAm"] = "Gebucht am", ["UebergebenAm"] = "Übergeben am",
        ["StornoGrund"] = "Stornogrund", ["MandatUnterschrieben"] = "Mandat unterschrieben",
        ["BelegNr"] = "Beleg-Nr.", ["StornoVonId"] = "Storno von", ["StorniertDurchId"] = "Storniert durch", ["Gezaehlt"] = "Gezählt",
    };

    /// <summary>Anzeigename eines Felds: Wörterbuch, sonst ohne „Id“-Endung.</summary>
    public static string Feldname(string feld)
    {
        ArgumentNullException.ThrowIfNull(feld);
        if (Feldnamen.TryGetValue(feld, out var name))
        {
            return name;
        }

        return feld.EndsWith("Id", StringComparison.Ordinal) && feld.Length > 2 ? feld[..^2] : feld;
    }
}
