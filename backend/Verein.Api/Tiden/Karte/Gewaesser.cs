using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Verein.Api.Tiden.Karte;

/// <summary>
/// Fluss oder Kanal als Linie: <c>P</c> sind Breite/Länge abwechselnd (vereinfacht, 5 Nachkommastellen), <c>Meter</c> die
/// gezeichnete Breite (aus <c>width</c> oder nach Art und CEMT-Klasse geschätzt). <c>Art</c>: <c>river</c> oder <c>canal</c>.
/// </summary>
/// <summary>Wasserlinie; <c>K</c>: kleiner Fluss bzw. Kanal ohne Angaben zur Schifffahrt (die Karte zeigt ihn erst näher heran).</summary>
public sealed record FlussDto(string Name, string Art, int Meter, double[] P, bool K = false);

/// <summary>Angaben des Vereins zu einer Schleuse (ergänzen bzw. überschreiben OpenStreetMap).</summary>
public sealed record SchleuseVereinDto(string? Ukw, string? Telefon, string? Zeiten, string? Hinweis, string? Quelle, DateOnly? Geprueft,
    DateTimeOffset Geaendert, string? Von);

/// <summary>
/// Schleuse (eine oder mehrere Kammern gleichen Namens nahe beieinander) aus OpenStreetMap: UKW-Kanal (<c>vhf</c>), Betriebszeiten
/// (<c>opening_hours</c>), Telefon und Website, soweit eingetragen; <c>Verein</c> sind die vom Verein gepflegten Angaben.
/// </summary>
public sealed record SchleuseDto(string Schluessel, string Name, string Gewaesser, double Breite, double Laenge, int Kammern,
    string? Ukw, string? Zeiten, string? Telefon, string? Web, SchleuseVereinDto? Verein = null);

/// <summary>Marina (Sportboothafen) aus OpenStreetMap: Liegeplätze (<c>capacity</c>), UKW, Telefon, Website, soweit eingetragen.</summary>
public sealed record MarinaDto(string Name, double Breite, double Laenge, string? Liegeplaetze, string? Ukw, string? Telefon, string? Web);

/// <summary>Binnenwasserfläche (Hafenbecken, Schleusenkammer, Flussufer …): Ringe mit Breite/Länge abwechselnd; Löcher als eigene Ringe (gerade-ungerade).</summary>
public sealed record FlaecheDto(IReadOnlyList<double[]> R);

/// <summary>
/// Stand der Flüsse, Kanäle, Schleusen und Marinas; die Linien liefert <c>/karte/fluesse</c>, die Binnenwasserflächen je Kachel
/// der Zoomstufe <see cref="Gewaesser.KachelZoom"/> <c>/karte/flaechen/{x}/{y}</c> (ab <c>FlaechenStand</c>), die befahrbaren
/// Binnenseen (IJsselmeer, Mälaren …) auf einmal <c>/karte/seen</c> (ab <c>SeenStand</c>).
/// </summary>
public sealed record GewaesserAntwort(bool Bereit, bool Laedt, string? Fehler, DateTimeOffset? Stand, int Fluesse, IReadOnlyList<SchleuseDto> Schleusen,
    IReadOnlyList<MarinaDto>? Marinas = null, DateTimeOffset? FlaechenStand = null, int KachelZoom = Gewaesser.KachelZoom,
    DateTimeOffset? SeenStand = null);

/// <summary>
/// Schiffbare Flüsse und Kanäle sowie Schleusen aus OpenStreetMap (Overpass). Die Wasserflächen der Seekarte enthalten nur das
/// Meer; Weser, Elbe, Ems, Hunte, Lesum, Nord-Ostsee-Kanal usw. kommen als Linien dazu – Bundeswasserstraßen (CEMT-Klasse) und
/// Gewässer mit Freigabe für Boote oder Schiffe. Eine Abfrage, erst wenn die Karte sie braucht; gespeichert als
/// <c>{DatenVerzeichnis}/karte/gewaesser-v4.json</c>, gültig 30 Tage.
/// </summary>
public sealed partial class Gewaesser(IOptions<AppOptions> options, IHttpClientFactory http, TimeProvider uhr, ILogger<Gewaesser> log) : IDisposable
{
    public const string HttpName = Seezeichen.HttpName;

    public static readonly TimeSpan Gueltig = TimeSpan.FromDays(30);

    /// <summary>Gebiet der Abfrage: das ganze Revier (IJsselmeer bis Stockholm), abgefragt in Teilgebieten.</summary>
    public static readonly KartenGebiet Gebiet = KartenGebiet.Revier;

    /// <summary>
    /// Kleine Flüsse und Kanäle ohne Angaben zur Schifffahrt nur hier: deutsche Küste mit Ems/Dollart bis Oder, Eider und
    /// Nord-Ostsee-Kanal (sonst liefe die Karte z. B. mit dem niederländischen Grabennetz voll).
    /// </summary>
    public static readonly KartenGebiet KleinGebiet = new(6.5, 52.9, 14.5, 55.2);

    /// <summary>Größe der Teilgebiete für Overpass (Grad Länge × Breite).</summary>
    public const double TeilLaenge = 6;

    public const double TeilBreite = 4;

    /// <summary>Vereinfachung der Linien (Douglas-Peucker) in Metern.</summary>
    public const double ToleranzMeter = 12;

    /// <summary>Vereinfachung kleiner Flüsse und Kanäle (ohne Angaben zur Schifffahrt) in Metern.</summary>
    public const double ToleranzKlein = 20;

    /// <summary>Vereinfachung der Flächen in Metern und kleinste Fläche (m²), die bleibt; unbenannte Becken erst ab 2 ha.</summary>
    public const double ToleranzFlaeche = 4;

    public const double MinFlaeche = 1500;

    public const double MinBecken = 20_000;

    /// <summary>Kachelraster der Binnenwasserflächen (wie bei den Seezeichen: bei Zoom 8 ist eine Kachel eine Welteinheit).</summary>
    public const int KachelZoom = 8;

    private readonly SemaphoreSlim sperre = new(1, 1);
    private Gespeichert? daten;
    private Flaechen? flaechen;
    private bool flaechenGelesen;
    private volatile bool laedt;
    private volatile string? fehler;
    private DateTimeOffset letzterVersuch = DateTimeOffset.MinValue;

    private string Datei => Path.Combine(options.Value.DatenPfad("karte"), "gewaesser-v4.json");

    private string FlaechenDatei => Path.Combine(options.Value.DatenPfad("karte"), "gewaesser-flaechen-v2.json");

    private string SeenDatei => Path.Combine(options.Value.DatenPfad("karte"), "gewaesser-seen-v1.json");

    private FlaechenGespeichert? seen;
    private bool seenGelesen;

    /// <summary>
    /// Befahrbare Binnenseen, die in den Meeresflächen fehlen (hinter Deichen und Schleusen): IJsselmeer mit Markermeer und
    /// Randmeren, friesische Seen, die großen Seen Norddeutschlands und Mecklenburgs, die schwedischen Seen am Göta-Kanal und
    /// Mälaren. Auf allen Zoomstufen als Wasser gezeichnet.
    /// </summary>
    public static readonly string[] Seen =
    [
        "IJsselmeer", "Markermeer", "IJmeer", "Gooimeer", "Eemmeer", "Nijkerkernauw", "Nuldernauw", "Wolderwijd", "Veluwemeer",
        "Drontermeer", "Vossemeer", "Ketelmeer", "Zwarte Meer", "Lauwersmeer", "Snitser Mar", "Hegemer Mar", "Fluezen",
        "Tsjûkemar", "Slotermar", "Grutte Brekken", "Sleatter Mar", "Grevelingenmeer", "Veerse Meer",
        "Steinhuder Meer", "Dümmer", "Zwischenahner Meer", "Großes Meer", "Großer Plöner See", "Selenter See", "Großer Ratzeburger See",
        "Schaalsee", "Wittensee", "Westensee", "Schweriner See", "Plauer See", "Müritz", "Fleesensee", "Kölpinsee", "Kummerower See",
        "Mälaren", "Vänern", "Vättern", "Hjälmaren", "Roxen",
    ];

    /// <summary>Linien der Seen vereinfacht (m) und kleinere Inseln weggelassen (m²).</summary>
    public const double ToleranzSee = 60;

    public const double MinInsel = 200_000;

    public static string AbfrageSeen(KartenGebiet g)
    {
        ArgumentNullException.ThrowIfNull(g);
        var b = string.Create(CultureInfo.InvariantCulture, $"{g.Sued},{g.West},{g.Nord},{g.Ost}");
        var namen = string.Join('|', Seen.Select(System.Text.RegularExpressions.Regex.Escape));
        return $"""
            [out:json][timeout:300];
            (
              way["natural"="water"]["name"~"^({namen})$"]({b});
              relation["natural"="water"]["name"~"^({namen})$"]({b});
            );
            out geom qt;
            """;
    }

    /// <summary>Alle Seen (leer, solange nicht geladen).</summary>
    public IReadOnlyList<FlaecheDto> SeenListe() => AktuelleSeen()?.Liste ?? [];

    private FlaechenGespeichert? AktuelleSeen()
    {
        if (!seenGelesen)
        {
            seenGelesen = true;
            try
            {
                seen = File.Exists(SeenDatei) ? JsonSerializer.Deserialize<FlaechenGespeichert>(File.ReadAllText(SeenDatei)) : null;
            }
            catch (Exception ex) when (ex is IOException or JsonException)
            {
                seen = null;
            }
        }

        return seen;
    }

    private sealed record Gespeichert(DateTimeOffset Stand, List<FlussDto> Fluesse, List<SchleuseDto> Schleusen, List<MarinaDto>? Marinas = null);

    private sealed record FlaechenGespeichert(DateTimeOffset Stand, List<FlaecheDto> Liste);

    private sealed class Flaechen(DateTimeOffset stand, List<FlaecheDto> liste)
    {
        public DateTimeOffset Stand { get; } = stand;

        public Dictionary<(int X, int Y), List<FlaecheDto>> JeKachel { get; } = Verteilen(liste);

        private static Dictionary<(int X, int Y), List<FlaecheDto>> Verteilen(List<FlaecheDto> liste)
        {
            var t = WebMercator.KachelGroesse(KachelZoom);
            var erg = new Dictionary<(int X, int Y), List<FlaecheDto>>();
            foreach (var f in liste)
            {
                double b0 = 90, b1 = -90, l0 = 180, l1 = -180;
                foreach (var ring in f.R)
                {
                    for (var i = 0; i + 1 < ring.Length; i += 2)
                    {
                        b0 = Math.Min(b0, ring[i]); b1 = Math.Max(b1, ring[i]);
                        l0 = Math.Min(l0, ring[i + 1]); l1 = Math.Max(l1, ring[i + 1]);
                    }
                }

                for (var x = (int)Math.Floor(WebMercator.X(l0) / t); x <= (int)Math.Floor(WebMercator.X(l1) / t); x++)
                {
                    for (var y = (int)Math.Floor(WebMercator.Y(b1) / t); y <= (int)Math.Floor(WebMercator.Y(b0) / t); y++)
                    {
                        if (!erg.TryGetValue((x, y), out var l))
                        {
                            erg[(x, y)] = l = [];
                        }

                        l.Add(f);
                    }
                }
            }

            return erg;
        }
    }

    public static string Abfrage(KartenGebiet g)
    {
        ArgumentNullException.ThrowIfNull(g);
        var b = string.Create(CultureInfo.InvariantCulture, $"{g.Sued},{g.West},{g.Nord},{g.Ost}");
        // Kleine Flüsse nur im deutschen Teil; sonst bleibt der Teil nach dem Zähler leer.
        var k = g.Schnitt(KleinGebiet) is { } kg ? string.Create(CultureInfo.InvariantCulture, $"{kg.Sued},{kg.West},{kg.Nord},{kg.Ost}") : null;
        var klein = k is null ? "way(1,1,1,1)[\"waterway\"=\"none\"];" : $"""
            way["waterway"="river"]({k});
              way["waterway"="canal"]["name"]({k});
            """;
        return $"""
            [out:json][timeout:340];
            relation["type"="waterway"]["waterway"~"^(river|canal)$"]["CEMT"]({b})->.r;
            way(r.r)["waterway"~"^(river|canal)$"]->.rw;
            (
              way["waterway"~"^(river|canal)$"]["CEMT"]({b});
              way["waterway"~"^(river|canal)$"]["boat"~"^(yes|permissive)$"]({b});
              way["waterway"~"^(river|canal)$"]["motorboat"~"^(yes|permissive)$"]({b});
              way["waterway"~"^(river|canal)$"]["ship"="yes"]({b});
            )->.w;
            (.rw; .w;)->.schiff;
            .schiff out tags geom qt;
            (
              {klein}
            );
            (._; - .schiff;)->.rest;
            .rest out count;
            .rest out tags geom qt;
            (
              way["lock"="yes"]({b});
              way["seamark:type"="lock_basin"]({b});
              node["seamark:type"="lock_basin"]({b});
              nwr["leisure"="marina"]({b});
            );
            out tags center qt;
            """;
    }

    /// <summary>Binnenwasserflächen: Hafenbecken, Becken, Schleusenkammern, Kanäle, Flussufer, Lagunen (Wege und Multipolygone mit Geometrie).</summary>
    public static string AbfrageFlaechen(KartenGebiet g)
    {
        ArgumentNullException.ThrowIfNull(g);
        var b = string.Create(CultureInfo.InvariantCulture, $"{g.Sued},{g.West},{g.Nord},{g.Ost}");
        return $"""
            [out:json][timeout:300];
            (
              way["natural"="water"]["water"~"^(harbour|basin|lock|canal|river|lagoon)$"]({b});
              relation["natural"="water"]["water"~"^(harbour|basin|lock|canal|river|lagoon)$"]({b});
            );
            out geom qt;
            """;
    }

    /// <summary>Stand und Schleusen (ohne Vereinsangaben); fehlen die Daten oder sind sie veraltet, beginnt im Hintergrund der Abruf.</summary>
    public GewaesserAntwort Status()
    {
        var d = Aktuell();
        return new GewaesserAntwort(d is not null, laedt, fehler, d?.Stand, d?.Fluesse.Count ?? 0, d?.Schleusen ?? [], d?.Marinas ?? [],
            AktuelleFlaechen()?.Stand, KachelZoom, AktuelleSeen()?.Stand);
    }

    /// <summary>Binnenwasserflächen einer Kachel (Zoom <see cref="KachelZoom"/>).</summary>
    public IReadOnlyList<FlaecheDto> FlaechenKachel(int x, int y) =>
        AktuelleFlaechen() is { } f && f.JeKachel.TryGetValue((x, y), out var l) ? l : [];

    private Flaechen? AktuelleFlaechen()
    {
        if (!flaechenGelesen)
        {
            flaechenGelesen = true;
            try
            {
                if (File.Exists(FlaechenDatei) && JsonSerializer.Deserialize<FlaechenGespeichert>(File.ReadAllText(FlaechenDatei)) is { } g)
                {
                    flaechen = new Flaechen(g.Stand, g.Liste);
                }
            }
            catch (Exception ex) when (ex is IOException or JsonException)
            {
                flaechen = null;
            }
        }

        return flaechen;
    }

    public IReadOnlyList<FlussDto> Fluesse() => Aktuell()?.Fluesse ?? [];

    public DateTimeOffset? Stand => Aktuell()?.Stand;

    private Gespeichert? Aktuell()
    {
        var d = daten ??= LeseDatei();
        if ((d is null || uhr.GetUtcNow() - d.Stand > Gueltig || ((AktuelleFlaechen() is null || AktuelleSeen() is null) && uhr.GetUtcNow() - letzterVersuch > TimeSpan.FromHours(1)))
            && options.Value.Karte.AutoLaden && !laedt)
        {
            _ = Task.Run(() => LadenAsync(CancellationToken.None));
        }

        return d;
    }

    internal async Task LadenAsync(CancellationToken ct)
    {
        if (!await sperre.WaitAsync(0, ct))
        {
            return;
        }

        laedt = true;
        fehler = null;
        letzterVersuch = uhr.GetUtcNow();
        try
        {
            using var client = http.CreateClient(HttpName);
            if (daten is null || uhr.GetUtcNow() - daten.Stand > Gueltig)
            {
                // In Teilgebieten; was über eine Grenze reicht, kommt doppelt und fällt wieder weg.
                var (fluesse, schleusen, marinas) = (new List<FlussDto>(), new List<SchleuseDto>(), new List<MarinaDto>());
                var (fSchl, sSchl, mSchl) = (new HashSet<string>(), new HashSet<string>(), new HashSet<string>());
                foreach (var teil in Gebiet.Teile(TeilLaenge, TeilBreite))
                {
                    var (f, s, m) = LesenAlles(await Overpass.AbfragenAsync(client, Abfrage(teil), ct));
                    fluesse.AddRange(f.Where(x => fSchl.Add(string.Create(CultureInfo.InvariantCulture, $"{x.P[0]},{x.P[1]},{x.P[^2]},{x.P[^1]}"))));
                    schleusen.AddRange(s.Where(x => sSchl.Add(x.Schluessel)));
                    marinas.AddRange(m.Where(x => mSchl.Add(string.Create(CultureInfo.InvariantCulture, $"{x.Breite:0.0000},{x.Laenge:0.0000}"))));
                }

                var neu = new Gespeichert(uhr.GetUtcNow(), fluesse, schleusen, marinas);
                await File.WriteAllTextAsync(Datei, JsonSerializer.Serialize(neu), ct);
                daten = neu;
            }

            // Seen: eine Abfrage nach Namen über das ganze Revier.
            if (AktuelleSeen() is not { } sda || uhr.GetUtcNow() - sda.Stand > Gueltig)
            {
                var sneu = new FlaechenGespeichert(uhr.GetUtcNow(),
                    LesenFlaechen(await Overpass.AbfragenAsync(client, AbfrageSeen(Gebiet), ct), ToleranzSee, MinInsel));
                await File.WriteAllTextAsync(SeenDatei, JsonSerializer.Serialize(sneu), ct);
                seen = sneu;
                seenGelesen = true;
            }

            // Flächen getrennt (groß): erst danach, damit Linien und Schleusen schon da sind; nur wenn sie fehlen oder veraltet sind.
            if (AktuelleFlaechen() is { } da && uhr.GetUtcNow() - da.Stand <= Gueltig)
            {
                return;
            }

            var liste = new List<FlaecheDto>();
            var flSchl = new HashSet<string>();
            foreach (var teil in Gebiet.Teile(TeilLaenge, TeilBreite))
            {
                liste.AddRange(LesenFlaechen(await Overpass.AbfragenAsync(client, AbfrageFlaechen(teil), ct))
                    .Where(x => x.R.Count > 0 && x.R[0].Length >= 2 && flSchl.Add(string.Create(CultureInfo.InvariantCulture,
                        $"{x.R[0][0]},{x.R[0][1]},{x.R[0].Length}"))));
            }
            var fneu = new FlaechenGespeichert(uhr.GetUtcNow(), liste);
            await File.WriteAllTextAsync(FlaechenDatei, JsonSerializer.Serialize(fneu), ct);
            flaechen = new Flaechen(fneu.Stand, fneu.Liste);
            flaechenGelesen = true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or IOException or InvalidDataException)
        {
            fehler = "Flüsse und Schleusen ließen sich nicht abrufen.";
            LogFehler(log, ex);
        }
        finally
        {
            laedt = false;
            sperre.Release();
        }
    }

    private Gespeichert? LeseDatei()
    {
        try
        {
            return File.Exists(Datei) ? JsonSerializer.Deserialize<Gespeichert>(File.ReadAllText(Datei)) : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Nur für Tests: Daten setzen, als wären sie gerade geladen.</summary>
    internal void Setzen(List<FlussDto> fluesse, List<SchleuseDto> schleusen, List<MarinaDto>? marinas = null, List<FlaecheDto>? flaechenListe = null)
    {
        daten = new Gespeichert(uhr.GetUtcNow(), fluesse, schleusen, marinas ?? []);
        if (flaechenListe is not null)
        {
            flaechen = new Flaechen(uhr.GetUtcNow(), flaechenListe);
            flaechenGelesen = true;
        }
    }

    // ---------- Auswerten ----------

    private sealed record Kammer(string Name, string Gewaesser, double Breite, double Laenge, Func<string, string?> Tag);

    /// <summary>Overpass-Antwort auswerten: Wege mit Geometrie werden Flüsse, Schleusenkammern (mit Mittelpunkt) werden zu Schleusen gebündelt.</summary>
    internal static (List<FlussDto> Fluesse, List<SchleuseDto> Schleusen) Lesen(string json)
    {
        var (f, s, _) = LesenAlles(json);
        return (f, s);
    }

    /// <summary>Wie <see cref="Lesen"/>, dazu Marinas (<c>leisure=marina</c> mit Mittelpunkt bzw. Lage).</summary>
    internal static (List<FlussDto> Fluesse, List<SchleuseDto> Schleusen, List<MarinaDto> Marinas) LesenAlles(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var fluesse = new List<FlussDto>();
        var kammern = new List<Kammer>();
        var marinas = new List<MarinaDto>();
        if (!doc.RootElement.TryGetProperty("elements", out var elemente) || elemente.ValueKind != JsonValueKind.Array)
        {
            return (fluesse, [], marinas);
        }

        // Nach dem Zähler ("out count") folgen die übrigen Flüsse und benannten Kanäle ohne Angaben zur Schifffahrt.
        var klein = false;
        foreach (var e in elemente.EnumerateArray())
        {
            if (e.TryGetProperty("type", out var typ) && typ.GetString() == "count")
            {
                klein = true;
                continue;
            }

            var tags = Tags(e);
            string? Tag(string k) => tags.TryGetValue(k, out var v) && v.Trim().Length > 0 ? v.Trim() : null;

            if (e.TryGetProperty("geometry", out var geo) && geo.ValueKind == JsonValueKind.Array)
            {
                if (Tag("waterway") is not ("river" or "canal") || Linie(geo) is not { Count: >= 2 } punkte || (klein && Graben(Tag("name"))))
                {
                    continue;
                }

                var p = Vereinfachen(punkte, klein ? ToleranzKlein : ToleranzMeter).SelectMany(q => new[] { Math.Round(q.B, 5), Math.Round(q.L, 5) }).ToArray();
                fluesse.Add(new FlussDto(Tag("name") ?? "", Tag("waterway")!, Meter(Tag, klein), p, klein));
                continue;
            }

            var (b, l) = e.TryGetProperty("center", out var c) ? (Zahl(c, "lat"), Zahl(c, "lon")) : (Zahl(e, "lat"), Zahl(e, "lon"));
            if (b is null || l is null)
            {
                continue;
            }

            if (Tag("leisure") == "marina")
            {
                marinas.Add(new MarinaDto(Tag("name") ?? Tag("seamark:name") ?? "Marina", Math.Round(b.Value, 5), Math.Round(l.Value, 5),
                    Tag("capacity") ?? Tag("capacity:boats"), Tag("vhf") ?? Tag("seamark:communication:channel"), Tag("phone") ?? Tag("contact:phone"),
                    Tag("website") ?? Tag("contact:website")));
                continue;
            }

            if (Tag("lock") != "yes" && Tag("seamark:type") != "lock_basin")
            {
                continue;
            }

            var name = Tag("lock_name") ?? Tag("seamark:name") ?? (Tag("name") is { } n && IstSchleusenName(n) ? n : null) ?? "Schleuse";
            var gewaesser = Tag("name") is { } g && g != name ? g : "";
            kammern.Add(new Kammer(name, gewaesser, b.Value, l.Value, Tag));
        }

        return (fluesse, Buendeln(kammern), marinas.OrderBy(m => m.Name, StringComparer.Ordinal).ToList());
    }

    /// <summary>
    /// Binnenwasserflächen: geschlossene Wege und Multipolygone (äußere und innere Wege zu Ringen zusammengesetzt), vereinfacht;
    /// zu kleine Flächen und unbenannte kleine Becken (meist Regenrückhaltebecken) fallen weg.
    /// </summary>
    internal static List<FlaecheDto> LesenFlaechen(string json, double toleranz = ToleranzFlaeche, double minRing = 0)
    {
        using var doc = JsonDocument.Parse(json);
        var erg = new List<FlaecheDto>();
        if (!doc.RootElement.TryGetProperty("elements", out var elemente) || elemente.ValueKind != JsonValueKind.Array)
        {
            return erg;
        }

        foreach (var e in elemente.EnumerateArray())
        {
            var tags = Tags(e);
            var ringe = new List<List<(double B, double L)>>();
            if (e.TryGetProperty("geometry", out var geo) && geo.ValueKind == JsonValueKind.Array)
            {
                if (Linie(geo) is { Count: >= 4 } p && p[0] == p[^1])
                {
                    ringe.Add(p);
                }
            }
            else if (e.TryGetProperty("members", out var mitglieder) && mitglieder.ValueKind == JsonValueKind.Array)
            {
                var stuecke = new List<List<(double B, double L)>>();
                foreach (var m in mitglieder.EnumerateArray())
                {
                    if (m.TryGetProperty("geometry", out var mg) && mg.ValueKind == JsonValueKind.Array && Linie(mg) is { Count: >= 2 } p)
                    {
                        stuecke.Add(p);
                    }
                }

                ringe.AddRange(Ringe(stuecke));
            }

            var flaeche = ringe.Sum(x => Math.Abs(RingFlaeche(x)));
            var grenze = tags.GetValueOrDefault("water") == "basin" && !tags.ContainsKey("name") ? MinBecken : MinFlaeche;
            if (ringe.Count == 0 || flaeche < grenze)
            {
                continue;
            }

            erg.Add(new FlaecheDto(ringe
                .Where(x => minRing <= 0 || Math.Abs(RingFlaeche(x)) >= minRing)
                .Select(x => Vereinfachen(x, toleranz))
                .Where(x => x.Count >= 4)
                .Select(x => x.SelectMany(q => new[] { Math.Round(q.B, 5), Math.Round(q.L, 5) }).ToArray())
                .ToList()));
        }

        return erg.Where(f => f.R.Count > 0).ToList();
    }

    /// <summary>Wegstücke an gleichen Endpunkten zu geschlossenen Ringen verbinden; was sich nicht schließt, fällt weg.</summary>
    internal static List<List<(double B, double L)>> Ringe(List<List<(double B, double L)>> stuecke)
    {
        var offen = new List<List<(double B, double L)>>(stuecke);
        var ringe = new List<List<(double B, double L)>>();
        while (offen.Count > 0)
        {
            var ring = new List<(double B, double L)>(offen[0]);
            offen.RemoveAt(0);
            while (ring[0] != ring[^1])
            {
                var ende = ring[^1];
                var i = offen.FindIndex(s => s[0] == ende || s[^1] == ende);
                if (i < 0)
                {
                    break;
                }

                var s = offen[i];
                offen.RemoveAt(i);
                if (s[0] == ende)
                {
                    ring.AddRange(s.Skip(1));
                }
                else
                {
                    ring.AddRange(Enumerable.Reverse(s).Skip(1));
                }
            }

            if (ring.Count >= 4 && ring[0] == ring[^1])
            {
                ringe.Add(ring);
            }
        }

        return ringe;
    }

    /// <summary>Fläche eines Rings in m² (Gaußsche Trapezformel, mit Vorzeichen).</summary>
    internal static double RingFlaeche(List<(double B, double L)> ring)
    {
        if (ring.Count < 3)
        {
            return 0;
        }

        var kb = Math.Cos(ring[0].B * Math.PI / 180) * 111_320;
        double summe = 0;
        for (var i = 0; i < ring.Count - 1; i++)
        {
            summe += (ring[i].L * kb * ring[i + 1].B * 110_540) - (ring[i + 1].L * kb * ring[i].B * 110_540);
        }

        return summe / 2;
    }

    private static Dictionary<string, string> Tags(JsonElement e)
    {
        var tags = new Dictionary<string, string>(StringComparer.Ordinal);
        if (e.TryGetProperty("tags", out var t) && t.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in t.EnumerateObject())
            {
                if (p.Value.ValueKind == JsonValueKind.String)
                {
                    tags[p.Name] = p.Value.GetString() ?? string.Empty;
                }
            }
        }

        return tags;
    }

    private static double? Zahl(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;

    private static List<(double B, double L)>? Linie(JsonElement geo)
    {
        var liste = new List<(double B, double L)>();
        foreach (var p in geo.EnumerateArray())
        {
            if (p.ValueKind == JsonValueKind.Object && Zahl(p, "lat") is { } b && Zahl(p, "lon") is { } l)
            {
                liste.Add((b, l));
            }
        }

        return liste;
    }

    private static bool IstSchleusenName(string n) =>
        n.Contains("schleuse", StringComparison.OrdinalIgnoreCase) || n.Contains("sluis", StringComparison.OrdinalIgnoreCase)
        || n.Contains("sluse", StringComparison.OrdinalIgnoreCase) || n.Contains("lock", StringComparison.OrdinalIgnoreCase);

    /// <summary>CEMT-Klasse als Rang 0–7 (I = 1 … Va/Vb = 5, VIa–VIc = 6, VII = 7); unbekannt −1.</summary>
    internal static int CemtRang(string? cemt) => cemt?.Trim().ToUpperInvariant() switch
    {
        "0" => 0,
        "I" => 1,
        "II" => 2,
        "III" => 3,
        "IV" => 4,
        "VA" or "VB" or "V" => 5,
        "VIA" or "VIB" or "VIC" or "VI" => 6,
        "VII" => 7,
        _ => -1,
    };

    /// <summary>Gezeichnete Breite in Metern: <c>width</c>, sonst nach Art und CEMT-Klasse.</summary>
    /// <summary>Entwässerungsgräben und Bäche, die in OSM als Fluss oder Kanal eingetragen sind (nur bei den kleinen ausgelassen).</summary>
    internal static bool Graben(string? name) => name is not null && GrabenMuster().IsMatch(name);

    [System.Text.RegularExpressions.GeneratedRegex(@"graben|bach\b|beek\b|bäke\b|becke\b|sielzug|wettern\b|^gr\.|^zug\b|^vorfluter|^entwässerung", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex GrabenMuster();

    internal static int Meter(Func<string, string?> tag, bool klein = false)
    {
        if (tag("width") is { } w && double.TryParse(w.Replace("m", "", StringComparison.OrdinalIgnoreCase).Replace(',', '.').Trim(),
                NumberStyles.Float, CultureInfo.InvariantCulture, out var m) && m is >= 3 and <= 3000)
        {
            return (int)Math.Round(m);
        }

        if (klein)
        {
            return tag("waterway") == "river" ? 12 : 10;
        }

        var rang = CemtRang(tag("CEMT"));
        return tag("waterway") == "river"
            ? rang >= 5 ? 150 : rang == 4 ? 70 : 40
            : rang >= 6 ? 100 : rang == 5 ? 55 : rang == 4 ? 40 : 20;
    }

    /// <summary>Abstand zweier Punkte in Metern (für kurze Strecken).</summary>
    internal static double Abstand(double b1, double l1, double b2, double l2)
    {
        var x = (l2 - l1) * Math.Cos((b1 + b2) / 2 * Math.PI / 180) * 111_320;
        var y = (b2 - b1) * 110_540;
        return Math.Sqrt((x * x) + (y * y));
    }

    /// <summary>Douglas-Peucker mit Toleranz in Metern; Anfangs- und Endpunkt bleiben.</summary>
    internal static List<(double B, double L)> Vereinfachen(List<(double B, double L)> punkte, double toleranz)
    {
        if (punkte.Count <= 2)
        {
            return punkte;
        }

        var behalten = new bool[punkte.Count];
        behalten[0] = behalten[^1] = true;
        var stapel = new Stack<(int A, int E)>();
        stapel.Push((0, punkte.Count - 1));
        var kb = Math.Cos(punkte[0].B * Math.PI / 180) * 111_320;
        while (stapel.Count > 0)
        {
            var (a, e) = stapel.Pop();
            double ax = punkte[a].L * kb, ay = punkte[a].B * 110_540, ex = punkte[e].L * kb, ey = punkte[e].B * 110_540;
            double dx = ex - ax, dy = ey - ay, len2 = (dx * dx) + (dy * dy);
            var max = -1.0;
            var idx = -1;
            for (var i = a + 1; i < e; i++)
            {
                double px = punkte[i].L * kb, py = punkte[i].B * 110_540;
                var t = len2 == 0 ? 0 : Math.Clamp((((px - ax) * dx) + ((py - ay) * dy)) / len2, 0, 1);
                double qx = ax + (t * dx) - px, qy = ay + (t * dy) - py;
                var d = Math.Sqrt((qx * qx) + (qy * qy));
                if (d > max)
                {
                    max = d;
                    idx = i;
                }
            }

            if (idx > 0 && max > toleranz)
            {
                behalten[idx] = true;
                stapel.Push((a, idx));
                stapel.Push((idx, e));
            }
        }

        return punkte.Where((_, i) => behalten[i]).ToList();
    }

    /// <summary>Kammern gleichen Namens im Umkreis von 1,5 km (ohne Namen 300 m) zu einer Schleuse bündeln.</summary>
    private static List<SchleuseDto> Buendeln(List<Kammer> kammern)
    {
        var gruppen = new List<List<Kammer>>();
        foreach (var k in kammern)
        {
            var grenze = k.Name == "Schleuse" ? 300 : 1500;
            var g = gruppen.FirstOrDefault(x => x[0].Name == k.Name && Abstand(x[0].Breite, x[0].Laenge, k.Breite, k.Laenge) < grenze);
            if (g is null)
            {
                gruppen.Add([k]);
            }
            else
            {
                g.Add(k);
            }
        }

        return gruppen.Select(g =>
        {
            var b = g.Average(k => k.Breite);
            var l = g.Average(k => k.Laenge);
            string? Erstes(params string[] schluessel) => g.SelectMany(k => schluessel.Select(s => k.Tag(s))).FirstOrDefault(v => v is not null);
            var schluessel = string.Create(CultureInfo.InvariantCulture, $"{g[0].Name.ToLowerInvariant()}@{b:F2},{l:F2}");
            return new SchleuseDto(schluessel, g[0].Name, g.Select(k => k.Gewaesser).FirstOrDefault(x => x.Length > 0) ?? "",
                Math.Round(b, 5), Math.Round(l, 5), g.Count, Erstes("vhf", "seamark:communication:channel", "communication:vhf"),
                Erstes("opening_hours"), Erstes("phone", "contact:phone"), Erstes("website", "contact:website"));
        }).OrderBy(s => s.Name, StringComparer.Ordinal).ToList();
    }

    public void Dispose() => sperre.Dispose();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Flüsse und Schleusen (Overpass) nicht abrufbar.")]
    private static partial void LogFehler(ILogger logger, Exception ex);
}
