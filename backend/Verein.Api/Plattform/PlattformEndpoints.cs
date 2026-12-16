using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Verein.Api.Auth;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Plattform;

/// <summary>Kontoeinstellungen (Benachrichtigungen) und Postausgang in der Verwaltung.</summary>
public static class PlattformEndpoints
{
    public sealed record EinstellungenDto(
        ChatMail ChatMail, string ChatMailUhrzeit, string Email, bool TermineMail, bool TidenStart, string TidenHafen, bool TidenWarnungen, bool LogbuchPrivat,
        DateTimeOffset? DatenschutzGelesenAm = null, DateTimeOffset? NutzungsbedingungenAm = null,
        Benachrichtigungsweg ChatWeg = Benachrichtigungsweg.Mail, bool SignalVerfuegbar = false, string SignalNummer = "", bool SignalBestaetigt = false);

    public sealed record EinstellungenRequest(
        ChatMail ChatMail, string? ChatMailUhrzeit, bool? TermineMail, bool? TidenStart, string? TidenHafen, bool? TidenWarnungen, bool? LogbuchPrivat,
        Benachrichtigungsweg? ChatWeg = null);

    public sealed record MailZeile(Guid Id, string An, string AnName, string Betreff, string Anlass, MailStatus Status, int Versuche,
        string Fehler, DateTimeOffset Erstellt, DateTimeOffset? Gesendet, int Anhaenge, AusgangKanal Kanal = AusgangKanal.Mail);

    public sealed record MailDetail(Guid Id, string An, string AnName, string Betreff, string Text, string Anlass, MailStatus Status,
        string Fehler, DateTimeOffset Erstellt, DateTimeOffset? Gesendet, IReadOnlyList<AnhangDto> Anhaenge, AusgangKanal Kanal = AusgangKanal.Mail);

    public sealed record AnhangDto(Guid Id, string Dateiname, int Groesse);

    public static void MapPlattform(this IEndpointRouteBuilder app)
    {
        // Änderungshistorie aus git (tools/changelog.sh, beim Ausliefern erzeugt) – für alle Angemeldeten, aus der Hilfe verlinkt.
        var historie = new Lazy<Aenderungshistorie>(() => Aenderungshistorie.Laden(Path.Combine(AppContext.BaseDirectory, Aenderungshistorie.Dateiname)));
        app.MapGet("/api/aenderungen", () => Results.Ok(historie.Value)).RequireAuthorization();

        var konto = app.MapGroup("/api/konto").RequireAuthorization();
        konto.MapGet("/einstellungen", async (ClaimsPrincipal user, VereinDbContext db, IOptions<AppOptions> options, CancellationToken ct) =>
        {
            var k = await db.Konten.AsNoTracking().FirstAsync(x => x.Id == user.KontoId(), ct);
            var signalAktiv = (await SignalEinstellungen.WirksamAsync(db, options.Value.Signal, ct)).Optionen.Aktiv;
            return Results.Ok(new EinstellungenDto(k.ChatMail, k.ChatMailUhrzeit.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture), k.Email,
                k.TermineMail, k.TidenStart, k.TidenHafen, k.TidenWarnungen, k.LogbuchPrivat, k.DatenschutzGelesenAm, k.NutzungsbedingungenAm,
                k.ChatWeg, signalAktiv, k.SignalNummer, k.SignalBestaetigtAm is not null));
        });
        konto.MapPut("/einstellungen", async (EinstellungenRequest req, ClaimsPrincipal user, VereinDbContext db, CancellationToken ct) =>
        {
            var uhrzeit = new TimeOnly(16, 0);
            if (req.ChatMail == ChatMail.Taeglich && !TimeOnly.TryParse(req.ChatMailUhrzeit, System.Globalization.CultureInfo.InvariantCulture, out uhrzeit))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["chatMailUhrzeit"] = ["Bitte eine Uhrzeit wie 16:00 angeben."] });
            }

            if (req.TidenHafen is { } hafenWunsch && Tiden.TidenKatalog.Finde(hafenWunsch) is null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["tidenHafen"] = ["Diesen Hafen gibt es im Tidenkalender nicht."] });
            }

            var k = await db.Konten.FirstAsync(x => x.Id == user.KontoId(), ct);
            if (k.ChatMail != req.ChatMail)
            {
                // Nur Nachrichten ab jetzt melden, nicht den ganzen Altbestand.
                k.ChatMailGemeldetBis = await db.Nachrichten.OrderByDescending(n => n.Id).Select(n => (Guid?)n.Id).FirstOrDefaultAsync(ct);
                k.ChatMailLetzterTag = null;
            }

            k.ChatMail = req.ChatMail;
            if (req.ChatWeg is { } weg)
            {
                if (weg != Benachrichtigungsweg.Mail && k.SignalBestaetigtAm is null)
                {
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["chatWeg"] = ["Bitte zuerst eine Signal-Nummer bestätigen."] });
                }

                k.ChatWeg = weg;
            }

            if (req.TermineMail is { } termine)
            {
                k.TermineMail = termine;
            }

            k.TidenStart = req.TidenStart ?? k.TidenStart;
            k.TidenHafen = req.TidenHafen ?? k.TidenHafen;
            k.TidenWarnungen = req.TidenWarnungen ?? k.TidenWarnungen;
            k.LogbuchPrivat = req.LogbuchPrivat ?? k.LogbuchPrivat;

            if (req.ChatMail == ChatMail.Taeglich)
            {
                k.ChatMailUhrzeit = new TimeOnly(uhrzeit.Hour, uhrzeit.Minute);
            }

            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // Kenntnisnahme der Datenschutzerklärung (keine Einwilligung): Zeitpunkt am Konto, im Änderungsprotokoll nachvollziehbar.
        konto.MapPost("/datenschutz", async (ClaimsPrincipal user, VereinDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var k = await db.Konten.FirstAsync(x => x.Id == user.KontoId(), ct);
            k.DatenschutzGelesenAm = clock.GetUtcNow();
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // Nutzungsbedingungen annehmen (Voraussetzung zum Schreiben im Chat).
        konto.MapPost("/nutzungsbedingungen", async (ClaimsPrincipal user, VereinDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var k = await db.Konten.FirstAsync(x => x.Id == user.KontoId(), ct);
            k.NutzungsbedingungenAm = clock.GetUtcNow();
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        SignalEndpoints.Map(konto.MapGroup("/signal"));
        Speicher.Map(app);
        Benutzer.Map(app.MapGroup("/api/verwaltung/benutzer").RequireRecht(Rechte.SystemBenutzer));
        Berechtigungsgruppen.Map(app.MapGroup("/api/verwaltung/benutzer/rollen").RequireRecht(Rechte.SystemBenutzer));
        Kommentare.Map(app.MapGroup("/api/kommentare").RequireAuthorization());
        Bilder.Map(app.MapGroup("/api/bilder").RequireAuthorization());

        MailEinstellungen.Map(app.MapGroup("/api/verwaltung/mail-einstellungen").RequireRecht(Rechte.SystemMail));
        SignalEinstellungen.Map(app.MapGroup("/api/verwaltung/signal-einstellungen").RequireRecht(Rechte.SystemMail));
        Ki.KiVerwaltung.Map(app.MapGroup("/api/verwaltung/ki").RequireRecht(Rechte.SystemKi));
        Trainingsplattform.Map(app);
        Ki.AssistentEndpunkte.Map(app.MapGroup("/api/assistent").RequireRecht(Rechte.KiNutzen));

        var mails = app.MapGroup("/api/verwaltung/mails").RequireRecht(Rechte.SystemMail);
        mails.MapGet("/", async (string? status, string? anlass, string? kanal, string? suche, int? seite, VereinDbContext db, CancellationToken ct) =>
        {
            var q = db.MailAusgang.AsNoTracking();
            if (Enum.TryParse<AusgangKanal>(kanal, true, out var weg))
            {
                q = q.Where(m => m.Kanal == weg);
            }

            if (Enum.TryParse<MailStatus>(status, true, out var s))
            {
                q = q.Where(m => m.Status == s);
            }

            if (!string.IsNullOrWhiteSpace(anlass))
            {
                q = q.Where(m => m.Anlass == anlass);
            }

            if (!string.IsNullOrWhiteSpace(suche))
            {
                var muster = $"%{suche.Trim()}%";
                q = q.Where(m => EF.Functions.ILike(m.An, muster) || EF.Functions.ILike(m.AnName, muster) || EF.Functions.ILike(m.Betreff, muster));
            }

            var zahlen = await db.MailAusgang.GroupBy(m => m.Status).Select(g => new { g.Key, Anzahl = g.Count() }).ToListAsync(ct);
            var gesamt = await q.CountAsync(ct);
            var p = Math.Max(1, seite ?? 1);
            var liste = await q.OrderByDescending(m => m.Id).Skip((p - 1) * 50).Take(50)
                .Select(m => new MailZeile(m.Id, m.An, m.AnName, m.Betreff, m.Anlass, m.Status, m.Versuche, m.Fehler, m.Erstellt, m.Gesendet, m.Anhaenge.Count, m.Kanal))
                .ToListAsync(ct);
            return Results.Ok(new
            {
                Gesamt = gesamt, Seite = p, Seiten = Math.Max(1, (gesamt + 49) / 50), Eintraege = liste,
                Zahlen = zahlen.ToDictionary(z => z.Key.ToString(), z => z.Anzahl),
            });
        });
        mails.MapGet("/{id:guid}", async (Guid id, VereinDbContext db, CancellationToken ct) =>
        {
            var m = await db.MailAusgang.AsNoTracking().Where(x => x.Id == id)
                .Select(x => new MailDetail(x.Id, x.An, x.AnName, x.Betreff, x.Text, x.Anlass, x.Status, x.Fehler, x.Erstellt, x.Gesendet,
                    x.Anhaenge.Select(a => new AnhangDto(a.Id, a.Dateiname, a.Inhalt.Length)).ToList(), x.Kanal))
                .FirstOrDefaultAsync(ct);
            // Startkennwort bzw. Reset-Link nie im Postausgang anzeigen.
            return m is null ? Results.NotFound() : Results.Ok(m with { Text = Postausgang.Maskieren(m.Text) });
        });
        mails.MapGet("/{id:guid}/anhaenge/{anhangId:guid}", async (Guid id, Guid anhangId, VereinDbContext db, CancellationToken ct) =>
        {
            var a = await db.MailAnhaenge.AsNoTracking().FirstOrDefaultAsync(x => x.Id == anhangId && x.MailId == id, ct);
            return a is null ? Results.NotFound() : Results.File(a.Inhalt, a.MimeTyp, a.Dateiname);
        });
        mails.MapPost("/{id:guid}/wiederholen", async (Guid id, VereinDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var n = await db.MailAusgang.Where(m => m.Id == id && m.Status == MailStatus.Fehler)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, MailStatus.Wartend).SetProperty(m => m.Versuche, 0)
                    .SetProperty(m => m.NaechsterVersuch, clock.GetUtcNow()), ct);
            return n == 0 ? Results.NotFound() : Results.NoContent();
        });
    }
}
