using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Plattform;
using Verein.Core.Events;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Events;

/// <summary>
/// Termine per Mail (Kontoeinstellung <see cref="Konto.TermineMail"/>): neue Termine mit Kalenderdatei (.ics) und – wenn
/// Anmeldung möglich ist – persönlichen Links „Zusagen“/„Absagen“, die ohne Anmeldung in der App wirken und die
/// Anmeldung eintragen bzw. zurückziehen. Absagen und Verlegungen gehen an alle, die den Termin per Mail bekommen haben.
/// </summary>
public static class TerminMails
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Höchstens so viele Termine einer Serie stehen einzeln in der Mail.</summary>
    private const int MaxSerie = 12;

    public sealed record AntwortInfo(string Titel, DateTimeOffset Beginn, DateTimeOffset Ende, bool Ganztags, string Ort, string Name,
        bool AnmeldungMoeglich, bool Abgesagt, bool Vorbei, AnmeldeStatus? Status, Guid TerminId);

    public sealed record AntwortRequest(string? Token, bool Zusage, string? Kommentar);

    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/antwort", InfoAsync).AllowAnonymous();
        group.MapPost("/antwort", AntwortenAsync).AllowAnonymous();
    }

    private static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static string Wann(Termin t, TimeZoneInfo zone)
    {
        var b = TimeZoneInfo.ConvertTime(t.Beginn, zone);
        var e = TimeZoneInfo.ConvertTime(t.Ende, zone);
        if (t.Ganztags)
        {
            return b.Date == e.Date ? b.ToString("dddd, dd.MM.yyyy", De) : $"{b.ToString("ddd, dd.MM.", De)} – {e.ToString("ddd, dd.MM.yyyy", De)}";
        }

        return b.Date == e.Date
            ? $"{b.ToString("dddd, dd.MM.yyyy", De)}, {b:HH\\:mm}–{e:HH\\:mm} Uhr"
            : $"{b.ToString("ddd, dd.MM.yyyy HH:mm", De)} – {e.ToString("ddd, dd.MM.yyyy HH:mm", De)} Uhr";
    }

    /// <summary>Konten mit Termin-Mail, die den Termin sehen dürfen (alle bzw. Mitglieder der Gruppe), außer dem Auslöser.</summary>
    private static Task<List<Konto>> EmpfaengerAsync(VereinDbContext db, Termin t, Guid? ausser, CancellationToken ct)
    {
        var q = db.Konten.AsNoTracking().Where(k => k.TermineMail && !k.Gesperrt && k.Id != ausser && k.Email != "");
        if (t.Sichtbarkeit == Sichtbarkeit.Gruppe && t.GruppeId is { } g)
        {
            q = q.Where(k => db.Mitglieder.Any(m => m.KontoId == k.Id && m.Gruppen.Any(z => z.GruppeId == g)));
        }

        return q.ToListAsync(ct);
    }

    /// <summary>Neue Termine (eine Serie = eine Mail) an alle Empfänger; speichert die Einladungen.</summary>
    public static async Task EinladenAsync(VereinDbContext db, IReadOnlyList<Termin> termine, Guid? ausloeser, AppOptions o, DateTimeOffset jetzt,
        CancellationToken ct)
    {
        if (termine.Count == 0)
        {
            return;
        }

        var erster = termine[0];
        var liste = termine.Take(MaxSerie).ToList();
        var empfaenger = await EmpfaengerAsync(db, erster, ausloeser, ct);
        var basis = o.BasisUrl.TrimEnd('/');
        foreach (var k in empfaenger)
        {
            var sb = new StringBuilder();
            sb.Append(CultureInfo.InvariantCulture, $"Hallo {k.Name},\n\n");
            sb.Append(termine.Count > 1 ? $"neue Terminserie im Verein: „{erster.Titel}“ ({termine.Count} Termine)\n" : $"neuer Termin im Verein: „{erster.Titel}“\n");
            if (erster.Ort.Length > 0)
            {
                sb.Append(CultureInfo.InvariantCulture, $"Ort: {erster.Ort}\n");
            }

            if (erster.Beschreibung.Length > 0)
            {
                sb.Append(CultureInfo.InvariantCulture, $"\n{erster.Beschreibung}\n");
            }

            foreach (var t in liste)
            {
                var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
                db.TerminEinladungen.Add(new TerminEinladung { TerminId = t.Id, KontoId = k.Id, TokenHash = Hash(token), Gesendet = jetzt });
                sb.Append(CultureInfo.InvariantCulture, $"\n» {Wann(t, o.Zone)}\n");
                if (t.AnmeldungMoeglich)
                {
                    sb.Append(CultureInfo.InvariantCulture, $"  Zusagen:  {basis}/termin-antwort?t={token}&a=ja\n");
                    sb.Append(CultureInfo.InvariantCulture, $"  Absagen:  {basis}/termin-antwort?t={token}&a=nein\n");
                }
                else
                {
                    sb.Append(CultureInfo.InvariantCulture, $"  {basis}/termine/{t.Id}\n");
                }
            }

            if (termine.Count > liste.Count)
            {
                sb.Append(CultureInfo.InvariantCulture, $"\n… und {termine.Count - liste.Count} weitere Termine im Kalender: {basis}/termine\n");
            }

            sb.Append(erster.AnmeldungMoeglich
                ? "\nEin Klick auf „Zusagen“ trägt dich ein (bei vollem Termin auf die Warteliste), „Absagen“ nimmt die Zusage zurück. Die Links sind persönlich – bitte nicht weiterleiten.\n"
                : "\n");
            sb.Append("Den Termin für deinen Kalender findest du im Anhang (.ics).\n");
            sb.Append(CultureInfo.InvariantCulture, $"\nTermin-Mails abbestellen: {basis}/profil?tab=einstellungen\n");
            var betreff = termine.Count > 1 ? $"Neue Termine: {erster.Titel}" : $"Neuer Termin: {erster.Titel} – {Wann(erster, o.Zone)}";
            Postausgang.Einreihen(db, k.Email, k.Name, betreff, sb.ToString(), "termin", jetzt, erster.Id,
                new MailAnhang { Dateiname = "termin.ics", MimeTyp = "text/calendar; charset=utf-8; method=PUBLISH", Inhalt = Ics(liste, false, o) });
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>Absage oder Verlegung an alle, die den Termin per Mail bekommen haben (und Termin-Mails noch wollen).</summary>
    /// <summary>
    /// Änderung bzw. Absage mehrerer Termine einer Serie: je Empfänger eine Mail mit den Terminen, die er per Mail bekommen hat.
    /// </summary>
    public static async Task AenderungAsync(VereinDbContext db, IReadOnlyList<Termin> termine, bool abgesagt, AppOptions o, DateTimeOffset jetzt,
        CancellationToken ct)
    {
        if (termine.Count <= 1)
        {
            if (termine.Count == 1)
            {
                await AenderungAsync(db, termine[0], abgesagt, o, jetzt, ct);
            }

            return;
        }

        var ids = termine.Select(t => t.Id).ToList();
        var paare = await db.TerminEinladungen.AsNoTracking().Where(e => ids.Contains(e.TerminId))
            .Join(db.Konten.Where(k => k.TermineMail && !k.Gesperrt), e => e.KontoId, k => k.Id, (e, k) => new { e.TerminId, Konto = k })
            .ToListAsync(ct);
        var basis = o.BasisUrl.TrimEnd('/');
        var erster = termine.OrderBy(t => t.Beginn).First();
        foreach (var g in paare.GroupBy(p => p.Konto.Id))
        {
            var k = g.First().Konto;
            var seine = termine.Where(t => g.Any(p => p.TerminId == t.Id)).OrderBy(t => t.Beginn).ToList();
            var liste = seine.Take(MaxSerie).ToList();
            var sb = new StringBuilder();
            sb.Append(CultureInfo.InvariantCulture, $"Hallo {k.Name},\n\n");
            var anzahl = seine.Count == 1 ? "" : $" ({seine.Count} Termine)";
            sb.Append((abgesagt, seine.Count == 1) switch
            {
                (true, true) => $"der Termin „{erster.Titel}“ ist abgesagt:\n",
                (true, false) => $"diese Termine der Serie „{erster.Titel}“ sind abgesagt:\n",
                (false, true) => $"der Termin „{erster.Titel}“ hat sich geändert:\n",
                _ => $"die Terminserie „{erster.Titel}“ hat sich geändert{anzahl}:\n",
            });
            foreach (var t in liste)
            {
                sb.Append(CultureInfo.InvariantCulture, $"\n» {Wann(t, o.Zone)}{(!abgesagt && t.Ort.Length > 0 ? $" · {t.Ort}" : "")}");
            }

            if (seine.Count > liste.Count)
            {
                sb.Append(CultureInfo.InvariantCulture, $"\n… und {seine.Count - liste.Count} weitere");
            }

            sb.Append(abgesagt ? "\n\nDer Anhang entfernt sie aus deinem Kalender.\n"
                : $"\n\nDetails und Zusage: {basis}/termine/{erster.Id}\nDer Anhang aktualisiert die Termine in deinem Kalender.\n");
            sb.Append(CultureInfo.InvariantCulture, $"\nTermin-Mails abbestellen: {basis}/profil?tab=einstellungen\n");
            Postausgang.Einreihen(db, k.Email, k.Name, abgesagt ? $"Abgesagt: {erster.Titel}{anzahl}" : $"Geändert: {erster.Titel}{anzahl}",
                sb.ToString(), "termin", jetzt, erster.Id,
                new MailAnhang
                {
                    Dateiname = "termine.ics", MimeTyp = $"text/calendar; charset=utf-8; method={(abgesagt ? "CANCEL" : "PUBLISH")}",
                    Inhalt = Ics(liste, abgesagt, o, jetzt),
                });
        }

        await db.SaveChangesAsync(ct);
    }

    public static async Task AenderungAsync(VereinDbContext db, Termin t, bool abgesagt, AppOptions o, DateTimeOffset jetzt, CancellationToken ct)
    {
        var empfaenger = await db.TerminEinladungen.AsNoTracking().Where(e => e.TerminId == t.Id)
            .Join(db.Konten.Where(k => k.TermineMail && !k.Gesperrt), e => e.KontoId, k => k.Id, (e, k) => k).ToListAsync(ct);
        var basis = o.BasisUrl.TrimEnd('/');
        foreach (var k in empfaenger)
        {
            var text = abgesagt
                ? $"Hallo {k.Name},\n\nder Termin „{t.Titel}“ am {Wann(t, o.Zone)} ist abgesagt.\n\nDer Anhang entfernt ihn aus deinem Kalender.\n"
                : $"Hallo {k.Name},\n\nder Termin „{t.Titel}“ hat sich geändert:\n\n» {Wann(t, o.Zone)}{(t.Ort.Length > 0 ? $"\n  Ort: {t.Ort}" : "")}\n\n"
                    + $"Details und Zusage: {basis}/termine/{t.Id}\nDer Anhang aktualisiert den Termin in deinem Kalender.\n";
            text += $"\nTermin-Mails abbestellen: {basis}/profil?tab=einstellungen\n";
            Postausgang.Einreihen(db, k.Email, k.Name, abgesagt ? $"Abgesagt: {t.Titel}" : $"Geändert: {t.Titel} – {Wann(t, o.Zone)}", text, "termin", jetzt, t.Id,
                new MailAnhang
                {
                    Dateiname = "termin.ics", MimeTyp = $"text/calendar; charset=utf-8; method={(abgesagt ? "CANCEL" : "PUBLISH")}",
                    Inhalt = Ics([t], abgesagt, o, jetzt),
                });
        }

        await db.SaveChangesAsync(ct);
    }

    private static string IcsText(string s) =>
        s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace(";", "\\;", StringComparison.Ordinal).Replace(",", "\\,", StringComparison.Ordinal)
            .ReplaceLineEndings("\\n");

    /// <summary>Zeilen nach RFC 5545 auf 75 Oktette falten.</summary>
    private static void Zeile(StringBuilder sb, string zeile)
    {
        var bytes = Encoding.UTF8.GetBytes(zeile);
        if (bytes.Length <= 75)
        {
            sb.Append(zeile).Append("\r\n");
            return;
        }

        var teil = new StringBuilder();
        var laenge = 0;
        var erste = true;
        foreach (var r in zeile.EnumerateRunes())
        {
            var n = r.Utf8SequenceLength;
            if (laenge + n > (erste ? 75 : 74))
            {
                sb.Append(teil).Append("\r\n ");
                teil.Clear();
                laenge = 0;
                erste = false;
            }

            teil.Append(r.ToString());
            laenge += n;
        }

        sb.Append(teil).Append("\r\n");
    }

    public static byte[] Ics(IReadOnlyList<Termin> termine, bool abgesagt, AppOptions o, DateTimeOffset? aenderung = null)
    {
        static string Utc(DateTimeOffset d) => d.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        var sb = new StringBuilder();
        Zeile(sb, "BEGIN:VCALENDAR");
        Zeile(sb, "VERSION:2.0");
        Zeile(sb, $"PRODID:-//{IcsText(o.Verein.Name)}//Vereinsverwaltung//DE");
        Zeile(sb, abgesagt ? "METHOD:CANCEL" : "METHOD:PUBLISH");
        var stempel = Utc(aenderung ?? DateTimeOffset.UtcNow);
        foreach (var t in termine)
        {
            Zeile(sb, "BEGIN:VEVENT");
            Zeile(sb, $"UID:{t.Id}@verein");
            Zeile(sb, $"DTSTAMP:{stempel}");
            // Spätere Änderungen müssen eine höhere Sequenz tragen, damit Kalender sie übernehmen.
            Zeile(sb, $"SEQUENCE:{(aenderung is { } a ? (long)(a - new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero)).TotalMinutes : 0)}");
            if (t.Ganztags)
            {
                var b = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(t.Beginn, o.Zone).DateTime);
                var e = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(t.Ende, o.Zone).DateTime).AddDays(1);
                Zeile(sb, $"DTSTART;VALUE=DATE:{b:yyyyMMdd}");
                Zeile(sb, $"DTEND;VALUE=DATE:{e:yyyyMMdd}");
            }
            else
            {
                Zeile(sb, $"DTSTART:{Utc(t.Beginn)}");
                Zeile(sb, $"DTEND:{Utc(t.Ende)}");
            }

            Zeile(sb, $"SUMMARY:{IcsText(t.Titel)}");
            if (t.Ort.Length > 0)
            {
                Zeile(sb, $"LOCATION:{IcsText(t.Ort)}");
            }

            var url = $"{o.BasisUrl.TrimEnd('/')}/termine/{t.Id}";
            Zeile(sb, $"DESCRIPTION:{IcsText((t.Beschreibung.Length > 0 ? t.Beschreibung + "\n\n" : "") + url)}");
            Zeile(sb, $"URL:{url}");
            Zeile(sb, $"STATUS:{(abgesagt || t.Abgesagt ? "CANCELLED" : "CONFIRMED")}");
            Zeile(sb, "END:VEVENT");
        }

        Zeile(sb, "END:VCALENDAR");
        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    private static async Task<(TerminEinladung E, Termin T, string Name)?> LadenAsync(VereinDbContext db, string? token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 100)
        {
            return null;
        }

        var hash = Hash(token.Trim());
        var x = await db.TerminEinladungen.Where(e => e.TokenHash == hash)
            .Join(db.Termine, e => e.TerminId, t => t.Id, (e, t) => new { e, t })
            .Join(db.Konten.Where(k => !k.Gesperrt), y => y.e.KontoId, k => k.Id, (y, k) => new { y.e, y.t, k.Name })
            .FirstOrDefaultAsync(ct);
        return x is null ? null : (x.e, x.t, x.Name);
    }

    private static async Task<IResult> InfoAsync(string? t, VereinDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (await LadenAsync(db, t, ct) is not { } x)
        {
            return Results.NotFound();
        }

        var status = await db.Anmeldungen.Where(a => a.TerminId == x.T.Id && a.KontoId == x.E.KontoId).Select(a => (AnmeldeStatus?)a.Status).FirstOrDefaultAsync(ct);
        return Results.Ok(new AntwortInfo(x.T.Titel, x.T.Beginn, x.T.Ende, x.T.Ganztags, x.T.Ort, x.Name, x.T.AnmeldungMoeglich, x.T.Abgesagt,
            x.T.Ende < clock.GetUtcNow(), status, x.T.Id));
    }

    private static async Task<IResult> AntwortenAsync(AntwortRequest req, VereinDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (await LadenAsync(db, req.Token, ct) is not { } x)
        {
            return Results.NotFound();
        }

        var jetzt = clock.GetUtcNow();
        if (x.T.Ende < jetzt)
        {
            return Results.Problem("Der Termin ist vorbei.", statusCode: StatusCodes.Status409Conflict);
        }

        if (x.T.Abgesagt || !x.T.AnmeldungMoeglich)
        {
            return Results.Problem(x.T.Abgesagt ? "Der Termin ist abgesagt." : "Für diesen Termin gibt es keine Anmeldung.", statusCode: StatusCodes.Status409Conflict);
        }

        var angemeldet = await db.Anmeldungen.AnyAsync(a => a.TerminId == x.T.Id && a.KontoId == x.E.KontoId, ct);
        IResult ergebnis = Results.Ok(new { Status = angemeldet ? "Angemeldet" : "Abgemeldet" });
        if (req.Zusage && !angemeldet)
        {
            ergebnis = await EventsModul.AnmeldenKernAsync(db, x.T.Id, x.E.KontoId, req.Kommentar, clock, ct);
        }
        else if (!req.Zusage && angemeldet)
        {
            ergebnis = await EventsModul.AbmeldenKernAsync(db, x.T.Id, x.E.KontoId, ct);
            if (ergebnis is IStatusCodeHttpResult { StatusCode: StatusCodes.Status204NoContent })
            {
                ergebnis = Results.Ok(new { Status = "Abgemeldet" });
            }
        }

        if (ergebnis is IStatusCodeHttpResult { StatusCode: 200 })
        {
            await db.TerminEinladungen.Where(e => e.Id == x.E.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.Antwort, req.Zusage).SetProperty(e => e.BeantwortetAm, jetzt), ct);
        }

        return ergebnis;
    }
}
