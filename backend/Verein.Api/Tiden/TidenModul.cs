using System.Globalization;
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

    public string Name => "Tidenkalender";

    /// <summary>So weit zurück bzw. voraus lässt sich der Kalender abrufen.</summary>
    public const int TageZurueck = 31;
    public const int TageVoraus = 120;

    public void AddServices(IServiceCollection services)
    {
        services.AddHttpClient<TidenQuellen>(c =>
        {
            c.Timeout = TimeSpan.FromSeconds(60);
            c.DefaultRequestHeaders.UserAgent.ParseAdd("Vereinsverwaltung-Tidenkalender/1.0");
        });
        services.AddHostedService<TidenDienst>();
    }

    public sealed record PegelKurz(string Id, string Name, bool Kalender, DateTimeOffset? BshStand, string? ModellQuelle);

    public sealed record Revier(string Name, IReadOnlyList<PegelKurz> Haefen);

    public sealed record EreignisDto(string Art, DateTimeOffset Zeit, int Cm, int? VorhersageCm, bool Amtlich);

    public sealed record MondDto(string Phase, DateTimeOffset Zeit);

    public sealed record KalenderDto(
        string Id, string Name, string Revier, string Bezug, int? MthwCm, int? MtnwCm, string? BshText, DateTimeOffset? BshStand,
        string? ModellQuelle, DateTimeOffset? ModellStand, DateTimeOffset? AmtlichBis, IReadOnlyList<EreignisDto> Ereignisse,
        IReadOnlyList<MondDto> Mond);

    public void MapEndpoints(RouteGroupBuilder group)
    {
        group.MapGet("", async (VereinDbContext db, CancellationToken ct) =>
        {
            var pegel = await db.TidePegel.AsNoTracking().Where(p => p.Aktiv).OrderBy(p => p.Reihenfolge).ToListAsync(ct);
            return Results.Ok(pegel.GroupBy(p => p.Revier).Select(g => new Revier(g.Key,
                g.Select(p => new PegelKurz(p.Id, p.Name, p.Modell is not null || p.BshEreignisse is not null, p.BshStand, p.ModellQuelle)).ToList())));
        });
        group.MapGet("/{id}", KalenderAsync);
        group.MapGet("/{id}/kalender.pdf", PdfAsync);
        group.MapPost("/aktualisieren", async (VereinDbContext db, TidenQuellen q, TimeProvider clock, CancellationToken ct) =>
            Results.Ok(new { aktualisiert = await TidenDienst.AlleAktualisierenAsync(db, q, clock.GetUtcNow(), true, ct) }))
            .RequireRecht(Rechte.SystemModule);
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
        if (b < v || b.DayNumber - v.DayNumber > 62 || v < heute.AddDays(-TageZurueck) || b > heute.AddDays(TageVoraus))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["zeitraum"] = [$"Höchstens 62 Tage, von {TageZurueck} Tagen zurück bis {TageVoraus} Tage voraus."],
            });
        }

        return Results.Ok(Kalender(p, v, b, zeit.Zone));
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

        var mond = Mond.Phasen(start, ende).Select(m => new MondDto(m.Phase.ToString(), m.Zeit)).ToList();
        return new KalenderDto(p.Id, p.Name, p.Revier, skn is null ? "PNP" : "SKN",
            p.MthwCm is { } mhw ? H(mhw) : null, p.MtnwCm is { } mnw ? H(mnw) : null, p.BshText, p.BshStand, p.ModellQuelle, p.ModellStand,
            amtlichBis, liste.OrderBy(e => e.Zeit).ToList(), mond);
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

        var letzter = erster.AddMonths(1).AddDays(-1);
        var v = erster < heute.AddDays(-TageZurueck) ? heute.AddDays(-TageZurueck) : erster;
        var b = letzter > heute.AddDays(TageVoraus) ? heute.AddDays(TageVoraus) : letzter;
        if (b < v)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["monat"] = [$"Der Kalender reicht von {TageZurueck} Tagen zurück bis {TageVoraus} Tage voraus."],
            });
        }

        var k = Kalender(p, v, b, zeit.Zone);
        var pdf = Dokumente.TidenkalenderPdf.Erzeugen(k, erster, v, b, zeit.Zone, o.Value.Verein);
        return Results.File(pdf, "application/pdf", $"Tidenkalender-{p.Id}-{erster:yyyy-MM}.pdf");
    }
}
