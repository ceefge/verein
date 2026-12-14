using System.Globalization;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Verein.Api.Auth;
using Verein.Api.Modulsystem;
using Verein.Core.Plattform;
using Verein.Core.Tiden;
using Verein.Data;

namespace Verein.Api.Tiden;

/// <summary>
/// Tidenkalender für wichtige Häfen je Revier: Hoch- und Niedrigwasser mit Zeit und Höhe über Seekartennull. Die nächsten
/// Tage kommen aus der amtlichen BSH-Vorhersage (mit Windeinfluss), danach aus dem eigenen Modell. Lesen dürfen alle
/// angemeldeten Mitglieder.
/// </summary>
public sealed class TidenModul : IVereinModul
{
    public string Key => TidenDienst.ModulKey;

    public string Name => "Tidenkalender & Wetter";

    /// <summary>So weit zurück lässt sich der Kalender abrufen; voraus bis Ende des nächsten Jahres (<see cref="LetzterTag"/>).</summary>
    public const int TageZurueck = 31;

    /// <summary>Bis so viele Tage voraus gilt die eigene Berechnung als kurzfristig; danach <see cref="LangfristHinweis"/>.</summary>
    public const int TageKurzfristig = 62;

    public static DateOnly LetzterTag(DateOnly heute) => new(heute.Year + 1, 12, 31);

    public static DateOnly LangfristAb(DateOnly heute) => heute.AddDays(TageKurzfristig + 1);

    /// <summary>
    /// Das eigene Modell stammt aus rund 30 Tagen Daten: jahreszeitliche Schwankungen des mittleren Wasserstands, der Wechsel
    /// der Springtiden über das Jahr (S2/K2, K1/P1) und der 18,6-jährige Mondknoten fehlen.
    /// </summary>
    public const string LangfristHinweis =
        "Mehr als zwei Monate voraus rechnet der Kalender mit dem Modell aus den Daten der letzten rund 30 Tage weiter. Jahreszeitliche "
        + "Schwankungen des mittleren Wasserstands (an der Nordsee etwa ±15 cm) und die Veränderung der Springtiden im Jahresverlauf "
        + "sind darin nicht enthalten – Abweichungen bis etwa 45 Minuten und 3 Dezimeter sind möglich, Wind und Oberwasser kommen hinzu. "
        + "Zur Planung geeignet, nicht zur Navigation: kurz vorher die aktuelle Vorhersage prüfen.";

    public void AddServices(IServiceCollection services)
    {
        services.AddHttpClient<TidenQuellen>(c =>
        {
            c.Timeout = TimeSpan.FromSeconds(60);
            c.DefaultRequestHeaders.UserAgent.ParseAdd("Vereinsverwaltung-Tidenkalender/1.0");
        });
        services.AddTransient<DwdHttp.TlsWiederholung>();
        services.AddHttpClient<DwdWarnungen>(c =>
            {
                c.Timeout = TimeSpan.FromSeconds(40);
                c.DefaultRequestHeaders.UserAgent.ParseAdd("Vereinsverwaltung-Tidenkalender/1.0");
            })
            .ConfigurePrimaryHttpMessageHandler(DwdHttp.Handler)
            .AddHttpMessageHandler<DwdHttp.TlsWiederholung>();
        services.AddHttpClient<DwdWetter>(c =>
            {
                c.Timeout = TimeSpan.FromSeconds(40);
                c.DefaultRequestHeaders.UserAgent.ParseAdd("Vereinsverwaltung-Tidenkalender/1.0");
            })
            .ConfigurePrimaryHttpMessageHandler(DwdHttp.Handler)
            .AddHttpMessageHandler<DwdHttp.TlsWiederholung>();
        services.AddOptions<WetterOptionen>().BindConfiguration(WetterOptionen.Section);
        services.AddHostedService<TidenDienst>();
        // Seekarte: Wasserflächen (einmalig, groß) und Seezeichen aus OpenStreetMap, gebaut und gespeichert vom Server.
        services.AddHttpClient(Karte.RevierKarte.HttpName, c =>
        {
            c.Timeout = TimeSpan.FromMinutes(30);
            c.DefaultRequestHeaders.UserAgent.ParseAdd("Vereinsverwaltung-Seekarte/1.0");
        });
        services.AddHttpClient(Karte.Seezeichen.HttpName, c =>
        {
            c.Timeout = TimeSpan.FromMinutes(6);
            c.DefaultRequestHeaders.UserAgent.ParseAdd("Vereinsverwaltung-Seekarte/1.0");
        });
        services.AddHttpClient(Karte.WindModelle.HttpName, c =>
        {
            c.Timeout = TimeSpan.FromSeconds(60);
            c.DefaultRequestHeaders.UserAgent.ParseAdd("Vereinsverwaltung-Seekarte/1.0");
        });
        services.AddHttpClient(Karte.OpenSeaMapKacheln.HttpName, c =>
        {
            c.Timeout = TimeSpan.FromSeconds(20);
            c.DefaultRequestHeaders.UserAgent.ParseAdd("Vereinsverwaltung-Seekarte/1.0");
        });
        services.AddHttpClient(Karte.Stroemung.HttpName, c =>
        {
            c.Timeout = TimeSpan.FromSeconds(60);
            c.DefaultRequestHeaders.UserAgent.ParseAdd("Vereinsverwaltung-Seekarte/1.0");
        });
        services.AddSingleton<Karte.RevierKarte>();
        services.AddSingleton<Karte.Seezeichen>();
        services.AddSingleton<Karte.Gewaesser>();
        services.AddSingleton<Karte.OpenSeaMapKacheln>();
        services.AddSingleton<Karte.WindModelle>();
        services.AddSingleton<Karte.Stroemung>();
        services.AddSingleton<Karte.TidenKarte.Speicher>();
        services.AddHostedService<Karte.RevierKarteDienst>();
        services.AddHostedService<Karte.KartenVorlader>();
        services.AddHostedService<DwdWarnungenDienst>();
    }

    public sealed record PegelKurz(string Id, string Name, bool Kalender, DateTimeOffset? BshStand, string? ModellQuelle);

    public sealed record Revier(string Name, IReadOnlyList<PegelKurz> Haefen);

    /// <summary>Ein HW/NW. Amtlich: BSH; sonst eigene Berechnung – <c>Mond</c>: nur Näherung aus dem Mondlauf.</summary>
    public sealed record EreignisDto(string Art, DateTimeOffset Zeit, int Cm, int? VorhersageCm, bool Amtlich, bool Mond = false);

    public sealed record MondDto(string Phase, DateTimeOffset Zeit);

    public sealed record KalenderDto(
        string Id, string Name, string Revier, string Bezug, int? MthwCm, int? MtnwCm, string? BshText, DateTimeOffset? BshStand,
        string? ModellQuelle, DateTimeOffset? ModellStand, DateTimeOffset? AmtlichBis, IReadOnlyList<EreignisDto> Ereignisse,
        IReadOnlyList<MondDto> Mond, string? AbgleichAn, double? MondTage, DateOnly? LangfristAb = null);

    /// <summary>Ein Punkt des Tagesverlaufs (cm über SKN). Amtlich: Vorausberechnung des BSH, sonst aus HW/NW interpoliert.</summary>
    public sealed record PunktDto(DateTimeOffset Zeit, int? Cm, bool Amtlich, int? VorhersageCm, int? MessungCm);

    public sealed record TagDto(
        string Id, string Name, string Revier, string Bezug, DateOnly Datum, int? MthwCm, int? MtnwCm, DateTimeOffset? SonnenAufgang,
        DateTimeOffset? SonnenUntergang, IReadOnlyList<PunktDto> Punkte, IReadOnlyList<EreignisDto> Ereignisse, IReadOnlyList<MondDto> Mond,
        string? BshText, DateTimeOffset? BshStand, string? ModellQuelle, DateTimeOffset? ModellStand, DateTimeOffset? AmtlichBis, string? AbgleichAn,
        double? MondTage, DateOnly? LangfristAb = null);

    /// <summary>
    /// Startseite: die nächsten Hoch- und Niedrigwasser des gewählten Hafens, auf Wunsch mit Wetterwarnungen des DWD
    /// (<c>Warnungen</c> ist <c>null</c>, wenn sie abgeschaltet oder gerade nicht abrufbar sind – dann <c>WarnungenFehler</c>).
    /// </summary>
    public sealed record StartDto(
        string Id, string Name, string Bezug, IReadOnlyList<EreignisDto> Ereignisse, string? BshText, string? BshTextPegel,
        bool WarnungenAn, IReadOnlyList<Wetterwarnung>? Warnungen, bool WarnungenFehler, string Kueste);

    public void MapEndpoints(RouteGroupBuilder group)
    {
        group.MapGet("/start", StartAsync);
        Karte.TidenKarte.Map(group);
        Orte.Map(group);
        group.MapGet("", async (VereinDbContext db, CancellationToken ct) =>
        {
            var pegel = await db.TidePegel.AsNoTracking().Where(p => p.Aktiv).OrderBy(p => p.Reihenfolge).ToListAsync(ct);
            return Results.Ok(pegel.GroupBy(p => p.Revier).Select(g => new Revier(g.Key,
                g.Select(p => new PegelKurz(p.Id, p.Name, p.Modell is not null || p.BshEreignisse is not null, p.BshStand, p.ModellQuelle)).ToList())));
        });
        group.MapGet("/{id}", KalenderAsync);
        group.MapGet("/{id}/kalender.pdf", PdfAsync);
        group.MapGet("/{id}/jahr.pdf", JahrPdfAsync);
        group.MapGet("/{id}/tag", TagAsync);
        group.MapGet("/{id}/wetter", WetterAsync);
        group.MapPost("/aktualisieren", async (VereinDbContext db, TidenQuellen q, TimeProvider clock, CancellationToken ct) =>
            Results.Ok(new { aktualisiert = await TidenDienst.AlleAktualisierenAsync(db, q, clock.GetUtcNow(), true, ct) }))
            .RequireRecht(Rechte.SystemModule);
    }

    private static async Task<IResult> StartAsync(ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, DwdWarnungen dwd,
        CancellationToken ct)
    {
        var k = await db.Konten.AsNoTracking().FirstAsync(x => x.Id == user.KontoId(), ct);
        if (!k.TidenStart)
        {
            return Results.NoContent();
        }

        var p = await db.TidePegel.AsNoTracking().FirstOrDefaultAsync(x => x.Id == k.TidenHafen && x.Aktiv, ct)
                ?? await db.TidePegel.AsNoTracking().FirstOrDefaultAsync(x => x.Id == Konto.StandardTidenHafen && x.Aktiv, ct);
        var eintrag = p is null ? null : TidenKatalog.Finde(p.Id);
        if (p is null || eintrag is null)
        {
            return Results.NoContent();
        }

        var jetzt = zeit.Jetzt;
        var kal = Kalender(p, zeit.Heute, zeit.Heute.AddDays(2), zeit.Zone);
        var naechste = kal.Ereignisse.Where(e => e.Zeit >= jetzt).Take(4).ToList();

        // Pegel ohne eigene BSH-Vorhersage: Text des Nachbarpegels, von dem auch das Seekartennull stammt.
        string? text = p.BshText, textPegel = null;
        if (text is null && eintrag.SknVon is { } nachbarId
            && await db.TidePegel.AsNoTracking().Where(x => x.Id == nachbarId).Select(x => new { x.Name, x.BshText }).FirstOrDefaultAsync(ct) is
            { BshText: { } t } nachbar)
        {
            text = t;
            textPegel = nachbar.Name;
        }

        var kueste = TidenKatalog.Kueste(eintrag);
        IReadOnlyList<Wetterwarnung>? warnungen = null;
        if (k.TidenWarnungen)
        {
            // Normalerweise aus dem Zwischenspeicher (Hintergrunddienst); nur nach einem Hafenwechsel wird hier gewartet.
            warnungen = DwdWarnungen.Gespeichert(p.Breite, p.Laenge, kueste.WarnzellenId, jetzt, DwdWarnungen.Anzeigbar)
                        ?? await dwd.FuerAsync(p.Breite, p.Laenge, kueste.WarnzellenId, ct);
        }

        return Results.Ok(new StartDto(p.Id, p.Name, kal.Bezug, naechste, text, textPegel, k.TidenWarnungen, warnungen,
            k.TidenWarnungen && warnungen is null, kueste.Name));
    }

    private static async Task<IResult> KalenderAsync(string id, DateOnly? von, DateOnly? bis, VereinDbContext db, Vereinszeit zeit,
        CancellationToken ct)
    {
        var p = await db.TidePegel.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.Aktiv, ct);
        if (p is null)
        {
            return Results.NotFound();
        }

        var heute = zeit.Heute;
        var v = von ?? heute;
        var b = bis ?? v.AddDays(14);
        if (b < v || b.DayNumber - v.DayNumber > 62 || v < heute.AddDays(-TageZurueck) || b > LetzterTag(heute))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["zeitraum"] = [$"Höchstens 62 Tage, von {TageZurueck} Tagen zurück bis Ende {LetzterTag(heute).Year}."],
            });
        }

        return Results.Ok(Kalender(p, v, b, zeit.Zone) with { LangfristAb = LangfristAb(heute) });
    }

    internal static KalenderDto Kalender(TidePegel p, DateOnly von, DateOnly bis, TimeZoneInfo zone)
    {
        var start = Lokal(von, zone);
        var ende = Lokal(bis.AddDays(1), zone);
        var skn = p.SknUeberPnpCm;
        int H(double cm) => (int)Math.Round(skn is { } s ? cm - s : cm);

        var bsh = TidenDienst.LeseBsh(p.BshEreignisse);
        var amtlichVon = bsh.Count > 0 ? bsh[0].Zeit.AddHours(-1) : (DateTimeOffset?)null;
        var amtlichBis = bsh.Count > 0 ? bsh[^1].Zeit.AddHours(1) : (DateTimeOffset?)null;
        var liste = bsh.Where(e => e.Zeit >= start && e.Zeit < ende)
            .Select(e => new EreignisDto(e.Art.ToString(), e.Zeit, H(e.AstroCm), e.VorhersageCm is { } f ? H(f) : null, true)).ToList();

        double? mondTage = null;
        if (TidenDienst.LeseModell(p.Modell) is { } modell)
        {
            foreach (var e in modell.Ereignisse(start, ende))
            {
                if (amtlichVon is { } a && amtlichBis is { } z && e.Zeit >= a && e.Zeit <= z)
                {
                    continue;
                }

                liste.Add(new EreignisDto(e.Art.ToString(), e.Zeit, H(e.Cm), null, false));
            }
        }
        else if (TidenDienst.LeseMond(p.Mondmodell) is { } naeherung)
        {
            // Ohne harmonisches Modell: Näherung aus dem Mondlauf, wo das BSH nichts liefert.
            mondTage = naeherung.SpanneTage;
            foreach (var e in naeherung.Ereignisse(start, ende))
            {
                if (amtlichVon is { } a && amtlichBis is { } z && e.Zeit >= a && e.Zeit <= z)
                {
                    continue;
                }

                liste.Add(new EreignisDto(e.Art.ToString(), e.Zeit, H(e.Cm), null, false, true));
            }
        }

        var mond = Mond.Phasen(start, ende).Select(m => new MondDto(m.Phase.ToString(), m.Zeit)).ToList();
        return new KalenderDto(p.Id, p.Name, p.Revier, skn is null ? "PNP" : "SKN",
            p.MthwCm is { } mhw ? H(mhw) : null, p.MtnwCm is { } mnw ? H(mnw) : null, p.BshText, p.BshStand, p.ModellQuelle, p.ModellStand,
            amtlichBis, liste.OrderBy(e => e.Zeit).ToList(), mond, AbgleichAn(p.Id), mondTage);
    }

    private static async Task<IResult> TagAsync(string id, DateOnly? datum, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var p = await db.TidePegel.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.Aktiv, ct);
        if (p is null)
        {
            return Results.NotFound();
        }

        var heute = zeit.Heute;
        var d = datum ?? heute;
        if (d < heute.AddDays(-TageZurueck) || d > LetzterTag(heute))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["datum"] = [$"Der Tagesverlauf reicht von {TageZurueck} Tagen zurück bis Ende {LetzterTag(heute).Year}."],
            });
        }

        return Results.Ok(Tag(p, d, zeit.Zone) with { LangfristAb = LangfristAb(heute) });
    }

    /// <summary>
    /// Tagesverlauf im 10-Minuten-Raster: wo vorhanden die BSH-Kurve (Vorausberechnung, Vorhersage, Messung), sonst zwischen
    /// den Hoch- und Niedrigwassern des Kalenders mit einer Kosinuskurve interpoliert.
    /// </summary>
    internal static TagDto Tag(TidePegel p, DateOnly datum, TimeZoneInfo zone)
    {
        var start = Lokal(datum, zone);
        var ende = Lokal(datum.AddDays(1), zone);
        var skn = p.SknUeberPnpCm;
        int H(double cm) => (int)Math.Round(skn is { } s ? cm - s : cm);

        var k = Kalender(p, datum.AddDays(-1), datum.AddDays(1), zone);
        var ereignisse = k.Ereignisse;
        var kurve = TidenDienst.LeseKurve(p.Kurve).ToDictionary(x => x.Zeit.UtcTicks);
        var punkte = new List<PunktDto>();
        for (var t = start; t <= ende; t = t.AddMinutes(10))
        {
            kurve.TryGetValue(t.UtcTicks, out var bsh);
            int? cm;
            var amtlich = false;
            if (bsh?.Astro is { } astro)
            {
                cm = H(astro);
                amtlich = true;
            }
            else
            {
                cm = Interpolieren(ereignisse, t, e => e.Cm);
            }

            int? vorhersage = bsh?.Vorhersage is { } v ? H(v) : null;
            if (vorhersage is null && cm is { } c && Interpolieren(ereignisse, t, e => e.VorhersageCm - e.Cm, linear: true) is { } delta)
            {
                // Windeinfluss: Abweichung der amtlichen HW/NW-Vorhersage zwischen den Scheiteln linear verteilt.
                vorhersage = c + delta;
            }

            punkte.Add(new PunktDto(t, cm, amtlich, vorhersage, bsh?.Messung is { } m ? H(m) : null));
        }

        (DateTimeOffset, DateTimeOffset)? sonne = p is { Breite: { } b, Laenge: { } l } ? Sonne.Zeiten(datum, b, l) : null;
        return new TagDto(p.Id, p.Name, p.Revier, k.Bezug, datum, k.MthwCm, k.MtnwCm, sonne?.Item1, sonne?.Item2, punkte,
            ereignisse.Where(e => e.Zeit >= start && e.Zeit < ende).ToList(), k.Mond.Where(m => m.Zeit >= start && m.Zeit < ende).ToList(),
            p.BshText, p.BshStand, p.ModellQuelle, p.ModellStand, k.AmtlichBis, k.AbgleichAn, k.MondTage);
    }

    /// <summary>
    /// Wettervorhersage (DWD MOSMIX) der nächsten Tage für den Hafen: Station nach Lage des Pegels. Antwortet auch ohne DWD
    /// (<see cref="WetterDto.Verfuegbar"/> = false); abgeschaltet (<see cref="WetterOptionen.Aus"/>) ohne Inhalt.
    /// </summary>
    private static async Task<IResult> WetterAsync(string id, VereinDbContext db, Vereinszeit zeit, DwdWetter dwd, IOptions<WetterOptionen> o,
        CancellationToken ct)
    {
        var p = await db.TidePegel.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.Aktiv, ct);
        if (p is null)
        {
            return Results.NotFound();
        }

        return o.Value.Aus ? Results.NoContent() : Results.Ok(await WetterFuerAsync(p, dwd, zeit, o.Value, ct));
    }

    internal static async Task<WetterDto> WetterFuerAsync(TidePegel p, DwdWetter dwd, Vereinszeit zeit, WetterOptionen o, CancellationToken ct)
    {
        var station = Wetterstationen.Fuer(p.Id, p.Breite, p.Laenge, o);
        var v = await dwd.FuerAsync(station, ct);
        var name = Wetterstationen.Name(station) ?? (v?.Name is { } n ? DwdWarnungen.Ereignis(n) : null);
        return new WetterDto(p.Id, station, name, v?.Ausgabe, v is not null, v is null ? [] : DwdWetter.Tage(v, zeit.Zone, zeit.Heute));
    }

    /// <summary>Woran die eigene Berechnung abgeglichen ist: „BSH“ oder der BSH-Nachbarpegel eines Pegels, den das BSH nicht führt.</summary>
    private static string AbgleichAn(string id) =>
        TidenKatalog.Finde(id) is { Bsh: false, SknVon: { } n } ? $"BSH-Pegel {TidenKatalog.Finde(n)?.Name ?? n}" : "BSH";

    /// <summary>Wert zwischen zwei aufeinanderfolgenden Scheiteln (Kosinus wie in Gezeitentafeln, auf Wunsch linear); null außerhalb.</summary>
    internal static int? Interpolieren(IReadOnlyList<EreignisDto> ereignisse, DateTimeOffset t, Func<EreignisDto, int?> wert, bool linear = false)
    {
        for (var i = 0; i + 1 < ereignisse.Count; i++)
        {
            var a = ereignisse[i];
            var b = ereignisse[i + 1];
            if (t < a.Zeit || t > b.Zeit)
            {
                continue;
            }

            if (wert(a) is not { } wa || wert(b) is not { } wb)
            {
                return null;
            }

            var f = (t - a.Zeit) / (b.Zeit - a.Zeit);
            var g = linear ? f : (1 - Math.Cos(Math.PI * f)) / 2;
            return (int)Math.Round(wa + (wb - wa) * g);
        }

        return null;
    }

    private static DateTimeOffset Lokal(DateOnly tag, TimeZoneInfo zone)
    {
        var dt = tag.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(dt, zone.GetUtcOffset(dt));
    }

    private static async Task<IResult> PdfAsync(string id, string? monat, VereinDbContext db, Vereinszeit zeit, IOptions<AppOptions> o,
        CancellationToken ct)
    {
        var p = await db.TidePegel.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.Aktiv, ct);
        if (p is null)
        {
            return Results.NotFound();
        }

        var heute = zeit.Heute;
        var erster = new DateOnly(heute.Year, heute.Month, 1);
        if (monat is not null && !DateOnly.TryParseExact(monat + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out erster))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["monat"] = ["Format JJJJ-MM."] });
        }

        if (Ausschnitt(erster, heute) is not { } m)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["monat"] = [$"Der Kalender reicht von {TageZurueck} Tagen zurück bis Ende {LetzterTag(heute).Year}."],
            });
        }

        var k = Kalender(p, m.Von, m.Bis, zeit.Zone) with { LangfristAb = LangfristAb(heute) };
        var pdf = Dokumente.TidenkalenderPdf.Erzeugen(k, erster, m.Von, m.Bis, zeit.Zone, o.Value.Verein);
        return Results.File(pdf, "application/pdf", $"Tidenkalender-{p.Id}-{erster:yyyy-MM}.pdf");
    }

    /// <summary>Lieferbarer Teil eines Monats; <c>null</c>, wenn er ganz außerhalb liegt.</summary>
    private static (DateOnly Von, DateOnly Bis)? Ausschnitt(DateOnly erster, DateOnly heute)
    {
        var letzter = erster.AddMonths(1).AddDays(-1);
        var v = erster < heute.AddDays(-TageZurueck) ? heute.AddDays(-TageZurueck) : erster;
        var b = letzter > LetzterTag(heute) ? LetzterTag(heute) : letzter;
        return b < v ? null : (v, b);
    }

    /// <summary>Jahreskalender (dieses oder nächstes Jahr) als PDF, eine Seite je Monat; Vergangenes nur bis 31 Tage zurück.</summary>
    private static async Task<IResult> JahrPdfAsync(string id, int? jahr, VereinDbContext db, Vereinszeit zeit, IOptions<AppOptions> o,
        CancellationToken ct)
    {
        var p = await db.TidePegel.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.Aktiv, ct);
        if (p is null)
        {
            return Results.NotFound();
        }

        var heute = zeit.Heute;
        var j = jahr ?? heute.Year;
        if (j < heute.Year || j > LetzterTag(heute).Year)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["jahr"] = [$"Nur {heute.Year} oder {heute.Year + 1}."] });
        }

        var monate = new List<Dokumente.TidenkalenderPdf.Monat>();
        for (var mo = 1; mo <= 12; mo++)
        {
            var erster = new DateOnly(j, mo, 1);
            if (Ausschnitt(erster, heute) is { } m)
            {
                monate.Add(new(Kalender(p, m.Von, m.Bis, zeit.Zone) with { LangfristAb = LangfristAb(heute) }, erster, m.Von, m.Bis));
            }
        }

        var pdf = Dokumente.TidenkalenderPdf.Erzeugen(monate, zeit.Zone, o.Value.Verein);
        return Results.File(pdf, "application/pdf", $"Tidenkalender-{p.Id}-{j}.pdf");
    }
}
