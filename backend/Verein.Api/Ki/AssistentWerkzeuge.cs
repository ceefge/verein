using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Arbeitsstunden;
using Verein.Api.Auth;
using Verein.Api.Beitraege;
using Verein.Api.Boote;
using Verein.Api.Events;
using Verein.Api.Hafen;
using Verein.Api.Kassenbuch;
using Verein.Api.Mitglieder;
using Verein.Api.Modulsystem;
using Verein.Api.Tiden;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Ki;

/// <summary>
/// Lesende Werkzeuge des KI-Assistenten (wie <c>AssistantTools</c> in Däsk, aber nur lesend). Jedes Werkzeug ruft den
/// Handler des normalen Endpunkts mit dem angemeldeten Benutzer auf – dieselben Rechteprüfungen, nie mehr – und prüft
/// vorher Modul und Endpunkt-Recht (<see cref="Werkzeug.Recht"/>), die sonst Routing und Policy prüfen. Vor der Weitergabe
/// an den Anbieter werden Kontaktdaten entfernt (Datensparsamkeit) und das Ergebnis gekürzt.
/// </summary>
public static class AssistentWerkzeuge
{
    public const int MaxErgebnis = 6000;

    public sealed record Kontext(ClaimsPrincipal User, IServiceProvider Dienste, CancellationToken Ct)
    {
        public VereinDbContext Db => Dienste.GetRequiredService<VereinDbContext>();

        public Vereinszeit Zeit => Dienste.GetRequiredService<Vereinszeit>();
    }

    /// <param name="Recht">Recht des entsprechenden Endpunkts (RequireRecht) – fehlt es, wird das Werkzeug nicht ausgeführt.</param>
    /// <param name="Modul">Modul, das aktiv sein muss (sonst gibt es den Endpunkt nicht).</param>
    public sealed record Werkzeug(string Name, string Beschreibung, string Argumente, string? Recht, string? Modul,
        Func<Kontext, JsonElement, Task<object?>> Ausfuehren);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Felder, die nie an den Anbieter gehen (Kontakt- und Bankdaten, Technisches).</summary>
    private static readonly HashSet<string> Entfernen = new(StringComparer.OrdinalIgnoreCase)
    {
        "email", "telefon", "strasse", "plz", "geburtsdatum", "iban", "bic", "kontoinhaber", "version", "darfBearbeiten", "mmsi",
        "position", "lat", "lon", "breitengrad", "laengengrad",
        // Lastschrift: Mandate, maskierte IBAN, Mandatsreferenz und Gläubiger-ID gehen nie an den Anbieter.
        "ibanMaskiert", "ibanGeschuetzt", "mandat", "mandate", "mandatsreferenz", "glaeubigerId", "lastschrift",
        // Lastschriftläufe und Rücklastschriften: Referenzen, Gläubigerkonto und Nachweise der Online-Erteilung ebenso nicht.
        "endToEndId", "einzug", "einzuege", "rueckgaben", "glaeubigerIban", "onlineIp", "onlineText", "verwendungszweck",
    };

    public static readonly IReadOnlyList<Werkzeug> Katalog =
    [
        new("hilfe_suchen", "Sucht in der Onlinehilfe der Vereinsverwaltung.", "{\"text\": \"Suchbegriffe\"}", null, null,
            (k, a) => Task.FromResult<object?>(HilfeSuchen(k, Text(a, "text")))),
        new("hilfe_artikel", "Liest einen Hilfeartikel oder Abschnitt vollständig.", "{\"id\": \"Artikel- oder Abschnitts-ID\"}", null, null,
            (k, a) => Task.FromResult<object?>(HilfeArtikel(k, Text(a, "id")))),
        new("mein_profil", "Eigene Mitgliedsdaten des Benutzers mit seinen Booten.", "{}", null, null,
            async (k, _) => await EigenesMitgliedAsync(k) is { } id ? await MitgliedMitBootenAsync(k, id) : KeinMitglied),
        new("mitglied", "Ein Mitglied nach ID mit seinen Booten (nur wenn der Benutzer es sehen darf).", "{\"id\": \"Mitglied-ID\"}", null, null,
            async (k, a) => Id(a) is { } id ? await MitgliedMitBootenAsync(k, id) : OhneId),
        new("mitglieder_suchen", "Sucht aktive Mitglieder nach Name (Vor- oder Nachname) oder Mitgliedsnummer (höchstens 20); liefert die IDs für „mitglied“.", "{\"suche\": \"Name oder Nummer\"}",
            Rechte.MitgliederLesen, null,
            async (k, a) => await MitgliederModul.ListeAsync(k.Db, k.Zeit, Text(a, "suche"), null, null, null, 1, 20, k.Ct)),
        new("boote_suchen", "Sucht Boote nach Bootsname oder Name des Eigners (z. B. „Welches Boot hat Max Muster?“ → suche „Muster“); leere Suche = alle Boote.", "{\"suche\": \"Bootsname oder Eigner\"}", null, "boote",
            async (k, a) => await BooteModul.UebersichtAsync(Text(a, "suche"), k.Db, k.Ct)),
        new("boot", "Ein Boot nach ID (Umfang je nach Rechten des Benutzers).", "{\"id\": \"Boot-ID\"}", null, "boote",
            async (k, a) => Id(a) is { } id ? await BootAkte.DetailAsync(id, k.User, k.Db, k.Zeit, k.Ct) : OhneId),
        new("termine", "Termine, die der Benutzer sehen darf, in einem Zeitraum (Standard: heute bis 60 Tage).",
            "{\"von\": \"JJJJ-MM-TT\", \"bis\": \"JJJJ-MM-TT\"}", null, "events", TermineAsync),
        new("termin", "Ein Termin nach ID mit Teilnehmern.", "{\"id\": \"Termin-ID\"}", null, "events",
            async (k, a) => Id(a) is { } id
                ? await EventsModul.DetailAsync(id, k.User, k.Db, k.Dienste.GetRequiredService<TimeProvider>(), k.Ct) : OhneId),
        new("liegeplaetze", "Alle Liegeplätze und Winterlagerplätze mit Belegung an einem Stichtag (Standard heute).",
            "{\"stichtag\": \"JJJJ-MM-TT\"}", Rechte.HafenLesen, "hafen",
            async (k, a) => await HafenModul.PlaetzeAsync(k.Db, k.Zeit, null, Datum(a, "stichtag"), k.Ct)),
        new("liegeplatz", "Ein Liegeplatz nach ID mit Belegungen.", "{\"id\": \"Platz-ID\"}", Rechte.HafenLesen, "hafen",
            async (k, a) => Id(a) is { } id ? await HafenModul.PlatzAsync(id, k.Db, k.Zeit, k.Ct) : OhneId),
        new("mein_hafen", "Eigener Liegeplatz, Winterlager und Platz auf der Warteliste.", "{}", null, "hafen",
            async (k, _) => await EigenesMitgliedAsync(k) is { } id ? await HafenModul.FuerMitgliedAsync(k.Db, id, k.Zeit.Heute, k.Ct) : KeinMitglied),
        new("meine_arbeitsstunden", "Eigenes Arbeitsstundenkonto (Soll, bestätigt, offen) eines Jahres.", "{\"jahr\": 2026}", null, "arbeitsstunden",
            async (k, a) => await EigenesMitgliedAsync(k) is { } id
                ? await ArbeitsstundenModul.KontoAsync(k.Db, id, Zahl(a, "jahr") ?? k.Zeit.Heute.Year, k.User, k.Ct) : KeinMitglied),
        new("meine_beitraege", "Eigene Forderungen (Beiträge, offen/bezahlt) und versendete Rechnungen.", "{}", null, "beitraege",
            async (k, _) => await EigenesMitgliedAsync(k) is { } id ? await BeitraegeAsync(k, id) : KeinMitglied),
        new("beitraege_mitglied", "Forderungen und Rechnungen eines Mitglieds (nur mit Recht „Beiträge lesen“ oder das eigene).",
            "{\"id\": \"Mitglied-ID\"}", null, "beitraege",
            async (k, a) => Id(a) is not { } id ? OhneId
                : k.User.HatRecht(Rechte.BeitraegeLesen) || await k.Db.Mitglieder.AnyAsync(m => m.Id == id && m.KontoId == k.User.KontoId(), k.Ct)
                    ? await BeitraegeAsync(k, id) : KeineBerechtigung),
        new("kassenbuch", "Kassenbuch der Barkasse: Vortrag, Buchungen mit laufendem Saldo, Einnahmen/Ausgaben, Kassenzählungen und aktueller "
            + "Kassenbestand für ein Jahr (Standard: laufendes) oder einen Monat. Je Buchung die angehängten Beleg-Dateien (Name, Größe, "
            + "wer/wann – ohne Inhalt; Anzahl = Länge der Liste „belege“), Kategorie als Name, „festgeschriebenBis“ (abgeschlossener Zeitraum).", "{\"jahr\": 2026, \"monat\": 12}", Rechte.KassenbuchLesen, "kassenbuch",
            async (k, a) => await KassenbuchModul.ListeAsync(Zahl(a, "jahr"), Zahl(a, "monat"), k.Db, k.Zeit, k.Ct)),
        new("wetter", "Wettervorhersage des Deutschen Wetterdienstes (MOSMIX) für die nächsten Tage an einem Hafen des Tidenkalenders: je Tag "
            + "Wetter, Höchst-/Tiefsttemperatur °C, Niederschlag mm und Wahrscheinlichkeit %, mittlerer Wind tagsüber und stärkste Böe in "
            + "Beaufort und Knoten mit Richtung (woher). Ohne Hafen der Hafen der eigenen Startseite.", "{\"hafen\": \"Hafen-ID oder Name, z. B. Cuxhaven\"}",
            null, "tiden", WetterAsync),
    ];

    private static readonly object OhneId = new { fehler = "Bitte eine gültige ID angeben." };
    private static readonly object KeinMitglied = new { fehler = "Diesem Benutzerkonto ist kein Mitglied zugeordnet." };
    private static readonly object KeineBerechtigung = new { fehler = "Nicht gefunden oder keine Berechtigung." };
    private static readonly object KeineHilfe = new { fehler = "Die Onlinehilfe ist auf dem Server nicht verfügbar." };

    public static Werkzeug? Finden(string name) => Katalog.FirstOrDefault(w => w.Name == name);

    /// <summary>Darf der Benutzer das Werkzeug benutzen (Modul aktiv, Recht des Endpunkts)? Nur solche bekommt das Modell angeboten.</summary>
    public static bool Erlaubt(Werkzeug w, ClaimsPrincipal user, ModulStatus module)
    {
        ArgumentNullException.ThrowIfNull(w);
        ArgumentNullException.ThrowIfNull(module);
        return (w.Recht is null || user.HatRecht(w.Recht)) && (w.Modul is null || module.IstAktiv(w.Modul));
    }

    /// <summary>Führt ein Werkzeug aus und liefert das (bereinigte, gekürzte) Ergebnis als JSON-Text.</summary>
    public static async Task<string> AusfuehrenAsync(string name, JsonElement args, Kontext k)
    {
        ArgumentNullException.ThrowIfNull(k);
        var w = Finden(name);
        if (w is null)
        {
            return Serialisieren(new { fehler = $"Unbekanntes Werkzeug „{name}“." });
        }

        if (!Erlaubt(w, k.User, k.Dienste.GetRequiredService<ModulStatus>()))
        {
            return Serialisieren(KeineBerechtigung);
        }

        var ergebnis = await w.Ausfuehren(k, args);
        return Serialisieren(ergebnis switch
        {
            IValueHttpResult { Value: var v } and IStatusCodeHttpResult { StatusCode: null or 200 } => v,
            ProblemHttpResult p => new { fehler = p.ProblemDetails.Detail ?? p.ProblemDetails.Title },
            IResult => KeineBerechtigung,
            _ => ergebnis,
        });
    }

    internal static string Serialisieren(object? wert)
    {
        var node = JsonSerializer.SerializeToNode(wert, Json);
        Bereinigen(node);
        var text = node?.ToJsonString(Json) ?? "null";
        return text.Length <= MaxErgebnis ? text : text[..MaxErgebnis] + "… (gekürzt)";
    }

    private static void Bereinigen(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject o:
                foreach (var key in o.Select(p => p.Key).Where(Entfernen.Contains).ToList())
                {
                    o.Remove(key);
                }

                foreach (var p in o)
                {
                    Bereinigen(p.Value);
                }

                break;
            case JsonArray a:
                foreach (var e in a)
                {
                    Bereinigen(e);
                }

                break;
        }
    }

    private static async Task<Guid?> EigenesMitgliedAsync(Kontext k)
    {
        var kontoId = k.User.KontoId();
        return await k.Db.Mitglieder.Where(m => m.KontoId == kontoId).Select(m => (Guid?)m.Id).FirstOrDefaultAsync(k.Ct);
    }

    /// <summary>Mitglied (Handler des Endpunkts, gleiche Rechteprüfung) und – wenn sichtbar und das Bootsmodul aktiv ist – seine Boote als Eigner.</summary>
    private static async Task<object?> MitgliedMitBootenAsync(Kontext k, Guid id)
    {
        var detail = await MitgliederModul.DetailAsync(id, k.User, k.Db, k.Ct);
        if (detail is not (IValueHttpResult { Value: var mitglied } and IStatusCodeHttpResult { StatusCode: null or 200 }))
        {
            return detail;
        }

        if (!k.Dienste.GetRequiredService<ModulStatus>().IstAktiv("boote"))
        {
            return mitglied;
        }

        var boote = await k.Db.Boote.AsNoTracking().Where(b => b.EignerId == id).OrderBy(b => b.Name)
            .Select(b => new { b.Id, b.Name, b.Typ, b.Laenge, b.Vereinsboot }).ToListAsync(k.Ct);
        return new { mitglied, booteAlsEigner = boote };
    }

    private static async Task<object> BeitraegeAsync(Kontext k, Guid mitgliedId)
    {
        var forderungen = await BeitraegeModul.FuerMitgliedAsync(k.Db, mitgliedId, k.Ct);
        var rechnungen = await Rechnungen.MitgliedAsync(mitgliedId, k.User, k.Db, k.Ct) is IValueHttpResult { Value: var r } ? r : null;
        return new { forderungen = forderungen.Take(30), rechnungen };
    }

    /// <summary>Wetter am genannten Hafen (ID oder Teil des Namens), sonst am Startseiten-Hafen des Benutzers.</summary>
    private static async Task<object?> WetterAsync(Kontext k, JsonElement a)
    {
        var o = k.Dienste.GetRequiredService<Microsoft.Extensions.Options.IOptions<WetterOptionen>>().Value;
        if (o.Aus)
        {
            return new { fehler = "Die Wettervorhersage ist abgeschaltet." };
        }

        var pegel = await k.Db.TidePegel.AsNoTracking().Where(p => p.Aktiv).OrderBy(p => p.Reihenfolge).ToListAsync(k.Ct);
        var wunsch = Text(a, "hafen")?.Trim();
        var p = string.IsNullOrEmpty(wunsch) ? null
            : pegel.FirstOrDefault(x => x.Id == wunsch)
              ?? pegel.FirstOrDefault(x => x.Name.Contains(wunsch, StringComparison.OrdinalIgnoreCase));
        if (p is null && !string.IsNullOrEmpty(wunsch))
        {
            return new { fehler = $"Hafen „{wunsch}“ nicht gefunden.", haefen = pegel.Select(x => x.Name) };
        }

        if (p is null)
        {
            var eigener = await k.Db.Konten.AsNoTracking().Where(x => x.Id == k.User.KontoId()).Select(x => x.TidenHafen).FirstOrDefaultAsync(k.Ct);
            p = pegel.FirstOrDefault(x => x.Id == eigener) ?? pegel.FirstOrDefault(x => x.Id == Konto.StandardTidenHafen) ?? pegel.FirstOrDefault();
        }

        if (p is null)
        {
            return new { fehler = "Kein Hafen im Tidenkalender aktiv." };
        }

        var w = await TidenModul.WetterFuerAsync(p, k.Dienste.GetRequiredService<DwdWetter>(), k.Zeit, o, k.Ct);
        return new
        {
            hafen = p.Name, station = w.StationName ?? w.Station, ausgegeben = w.Ausgabe, w.Verfuegbar, quelle = "Deutscher Wetterdienst (MOSMIX)",
            tage = w.Tage.Select(t => new
            {
                t.Datum, wetter = t.Beschreibung, t.TempMax, t.TempMin, t.RegenMm, regenWahrscheinlichkeit = t.RegenRisiko,
                t.WindBft, t.WindKn, t.BoeBft, t.BoeKn, t.Richtung,
            }),
        };
    }

    private static async Task<object?> TermineAsync(Kontext k, JsonElement a)
    {
        var zone = k.Zeit.Zone;
        var von = Datum(a, "von") ?? k.Zeit.Heute;
        var bis = Datum(a, "bis") ?? von.AddDays(60);
        DateTimeOffset Zeitpunkt(DateOnly d) =>
            new(d.ToDateTime(TimeOnly.MinValue), zone.GetUtcOffset(d.ToDateTime(TimeOnly.MinValue)));
        return await EventsModul.ListeAsync(Zeitpunkt(von), Zeitpunkt(bis.AddDays(1)), k.User, k.Db, k.Ct);
    }

    private static object HilfeSuchen(Kontext k, string? text)
    {
        var hilfe = k.Dienste.GetRequiredService<HilfeInhalt>();
        if (hilfe.Abschnitte.Count == 0)
        {
            return KeineHilfe;
        }

        return hilfe.Suchen(text ?? "", 5).Select(t => new
        {
            id = t.Artikel.Id, abschnitt = t.Abschnitt.Titel, titel = t.Artikel.Titel, link = $"/hilfe#{t.Artikel.Id}",
            text = Kuerzen(string.Join(' ', t.Artikel.Text), 1200),
        }).ToList();
    }

    private static object HilfeArtikel(Kontext k, string? id)
    {
        var hilfe = k.Dienste.GetRequiredService<HilfeInhalt>();
        if (hilfe.Abschnitt(id) is { } abschnitt)
        {
            return new { id = abschnitt.Id, titel = abschnitt.Titel, link = $"/hilfe#{abschnitt.Id}", artikel = abschnitt.Artikel };
        }

        return hilfe.Artikel(id) is { } t
            ? new { id = t.Artikel.Id, abschnitt = t.Abschnitt.Titel, titel = t.Artikel.Titel, link = $"/hilfe#{t.Artikel.Id}", text = t.Artikel.Text }
            : new { fehler = "Diesen Hilfeartikel gibt es nicht." };
    }

    internal static string Kuerzen(string s, int max) => s.Length <= max ? s : s[..max] + " …";

    private static string? Text(JsonElement a, string name) =>
        a.ValueKind == JsonValueKind.Object && a.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? Kuerzen(v.GetString()!, 200) : null;

    private static Guid? Id(JsonElement a) => Guid.TryParse(Text(a, "id"), out var g) ? g : null;

    private static int? Zahl(JsonElement a, string name) =>
        a.ValueKind == JsonValueKind.Object && a.TryGetProperty(name, out var v)
            ? v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i
            : v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), CultureInfo.InvariantCulture, out var j) ? j : null
            : null;

    private static DateOnly? Datum(JsonElement a, string name) =>
        DateOnly.TryParseExact(Text(a, name), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
}
