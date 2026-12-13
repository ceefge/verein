using System.Globalization;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Verein.Api.Auth;
using Verein.Api.Mitglieder;
using Verein.Api.Plattform;
using Verein.Core.Finanzen;
using Verein.Core.Mitglieder;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Beitraege;

/// <summary>
/// Mitglieder pflegen ihre Bankverbindung selbst (Profil → Beiträge): neues SEPA-Lastschriftmandat online erteilen (Mandatstext, Zustimmung,
/// Zeitpunkt und IP als Nachweis, Status „zu prüfen“) oder die Lastschrift widerrufen. Das bisherige aktive Mandat bleibt gültig, bis der
/// Kassenwart das neue bestätigt (dann wird es automatisch widerrufen) oder ablehnt. Jede Änderung geht als Bestätigung per Mail in den
/// Postausgang; Mandate stehen über die Entität im Protokoll. Schutz vor Missbrauch: Rate-Limit je Konto und höchstens
/// <see cref="MaxJeTag"/> Online-Mandate je Mitglied und Tag.
/// </summary>
public static class MandatOnline
{
    public const string RateLimitPolicy = "mitglied-bank";

    /// <summary>Höchstens so viele online erteilte Mandate je Mitglied in 24 Stunden.</summary>
    public const int MaxJeTag = 3;

    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    public sealed record MandatTextDto(Guid MitgliedId, string Glaeubiger, string GlaeubigerId, string? Hindernis, string Mandatsreferenz, string Text,
        string Kontoinhaber);

    public sealed record ErteilenRequest(string? Kontoinhaber, string? Iban, string? Bic, bool Zustimmung);

    public sealed record AblehnenRequest(string? Grund);

    public sealed record PruefZeile(Guid MandatId, Guid MitgliedId, int Mitgliedsnummer, string Name, string Mandatsreferenz, string IbanMaskiert,
        string Kontoinhaber, DateTimeOffset? OnlineErteiltAm, string? AktivesMandat);

    public static void Map(RouteGroupBuilder l)
    {
        l.MapGet("/ich", MandatTextAsync);
        l.MapPost("/ich/mandat", ErteilenAsync).RequireRateLimiting(RateLimitPolicy);
        l.MapPost("/ich/widerruf", WiderrufenAsync).RequireRateLimiting(RateLimitPolicy);
        l.MapGet("/zu-pruefen", ZuPruefenAsync).RequireRecht(Rechte.BeitraegeLesen);
        l.MapPost("/mandate/{id:guid}/bestaetigen", BestaetigenAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
        l.MapPost("/mandate/{id:guid}/ablehnen", AblehnenAsync).RequireRecht(Rechte.BeitraegeBearbeiten);
    }

    private static Task<Mitglied?> EigenesAsync(VereinDbContext db, ClaimsPrincipal user, CancellationToken ct)
    {
        var konto = user.KontoId();
        return db.Mitglieder.FirstOrDefaultAsync(m => m.KontoId == konto, ct);
    }

    private static IResult ZuViele() => Results.Problem("Zu viele Änderungen in kurzer Zeit – bitte später erneut versuchen oder an den Kassenwart wenden.",
        statusCode: StatusCodes.Status429TooManyRequests);

    /// <summary>Mandatstext zur Vorschau (Mandatsreferenz vorläufig; vergeben wird sie beim Erteilen).</summary>
    private static async Task<IResult> MandatTextAsync(ClaimsPrincipal user, VereinDbContext db, IOptions<AppOptions> options, CancellationToken ct)
    {
        if (await EigenesAsync(db, user, ct) is not { } m)
        {
            return Results.NotFound();
        }

        var v = await Bankverbindung.VereinsDatenAsync(db, options.Value, ct);
        var gid = Sepa.Normalisieren(v.GlaeubigerId);
        var referenz = await Lastschriftmandate.VorschlagAsync(db, m, ct);
        return Results.Ok(new MandatTextDto(m.Id, v.Glaeubiger, gid, Sepa.GlaeubigerIdFehler(gid) is null ? null : "Lastschrift ist derzeit nicht möglich – bitte an den Kassenwart wenden.",
            referenz, Sepa.MandatText(v.Glaeubiger, gid, referenz), m.AnzeigeName));
    }

    private static async Task<IResult> ErteilenAsync(ErteilenRequest req, HttpContext http, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        GeheimnisSchutz schutz, IOptions<AppOptions> options, CancellationToken ct)
    {
        if (await EigenesAsync(db, user, ct) is not { } m)
        {
            return Results.NotFound();
        }

        if (!req.Zustimmung)
        {
            return Lastschriftmandate.Ungueltig("zustimmung", "Bitte bestätige, dass du das SEPA-Lastschriftmandat erteilst.");
        }

        var inhaber = string.IsNullOrWhiteSpace(req.Kontoinhaber) ? m.AnzeigeName : req.Kontoinhaber.Trim();
        if (inhaber.Length > Lastschriftmandat.MaxKontoinhaber)
        {
            return Lastschriftmandate.Ungueltig("kontoinhaber", $"Der Kontoinhaber hat höchstens {Lastschriftmandat.MaxKontoinhaber} Zeichen.");
        }

        if (Sepa.IbanFehler(req.Iban) is { } ib)
        {
            return Lastschriftmandate.Ungueltig("iban", ib);
        }

        if (Sepa.BicFehler(req.Bic) is { } bf)
        {
            return Lastschriftmandate.Ungueltig("bic", bf);
        }

        var v = await Bankverbindung.VereinsDatenAsync(db, options.Value, ct);
        var gid = Sepa.Normalisieren(v.GlaeubigerId);
        if (Sepa.GlaeubigerIdFehler(gid) is not null)
        {
            return Lastschriftmandate.Konflikt("Lastschrift ist derzeit nicht möglich (keine gültige Gläubiger-ID des Vereins) – bitte an den Kassenwart wenden.");
        }

        var jetzt = zeit.Jetzt;
        var seit = jetzt.AddDays(-1);
        if (await db.Lastschriftmandate.CountAsync(x => x.MitgliedId == m.Id && x.Quelle == MandatQuelle.Online && x.OnlineErteiltAm > seit, ct) >= MaxJeTag)
        {
            return ZuViele();
        }

        await using var tx = await Lastschriftmandate.TransaktionAsync(db, ct);
        // Eine noch offene Online-Erteilung ersetzt das Mitglied (z. B. Tippfehler korrigiert).
        foreach (var alt in await db.Lastschriftmandate.Where(x => x.MitgliedId == m.Id && x.Status == MandatStatus.ZuPruefen).ToListAsync(ct))
        {
            alt.Status = MandatStatus.Abgelehnt;
            alt.Ablehnungsgrund = "Vom Mitglied durch eine neue Angabe ersetzt.";
        }

        var iban = Sepa.Normalisieren(req.Iban);
        var referenz = await Lastschriftmandate.VorschlagAsync(db, m, ct);
        var maske = Sepa.IbanMaskieren(iban);
        var ip = http.Connection.RemoteIpAddress?.ToString();
        var text = Sepa.MandatText(v.Glaeubiger, gid, referenz)
            + $"\nKontoinhaber: {inhaber}\nIBAN: {maske}\nOnline erteilt am {TimeZoneInfo.ConvertTime(jetzt, zeit.Zone).ToString("dd.MM.yyyy HH:mm", De)} Uhr"
            + $" von {m.AnzeigeName} (Mitglied {m.Mitgliedsnummer}).";
        var neu = new Lastschriftmandat
        {
            MitgliedId = m.Id, Mandatsreferenz = referenz, Unterschrieben = zeit.Heute, Kontoinhaber = inhaber,
            IbanGeschuetzt = schutz.Schuetzen(GeheimnisSchutz.Iban, iban), IbanMaskiert = maske, Bic = Sepa.Normalisieren(req.Bic),
            Art = MandatArt.Wiederkehrend, Status = MandatStatus.ZuPruefen, Quelle = MandatQuelle.Online, OnlineErteiltAm = jetzt,
            OnlineIp = ip is { Length: > 64 } ? ip[..64] : ip, OnlineText = text.Length > Lastschriftmandat.MaxOnlineText ? text[..Lastschriftmandat.MaxOnlineText] : text,
            Erstellt = jetzt, ErstelltVon = user.KontoId(),
        };
        db.Lastschriftmandate.Add(neu);
        Historie.Eintragen(db, m.Id, zeit.Heute, EreignisArt.Beitrag,
            $"SEPA-Lastschriftmandat {referenz} online erteilt (IBAN {maske}) – wartet auf Bestätigung durch den Kassenwart.", user.KontoId(), jetzt);
        if (await Empfaenger.VonAsync(db, m, ct) is { } an)
        {
            Postausgang.Einreihen(db, an.Email, an.Name, $"Dein SEPA-Lastschriftmandat {referenz} ist eingegangen",
                Mail(m.Vorname, $"""
                    vielen Dank – dein SEPA-Lastschriftmandat ist bei uns eingegangen:

                    Mandatsreferenz: {referenz}
                    Gläubiger-ID: {gid}
                    Kontoinhaber: {inhaber}
                    IBAN: {maske}

                    Der Kassenwart prüft die Angaben und schaltet das Mandat frei; bis dahin gilt deine bisherige Zahlungsweise. Du bekommst eine Nachricht, sobald es bestätigt ist.
                    Du hast diese Änderung nicht selbst vorgenommen? Dann melde dich bitte umgehend beim Kassenwart.
                    """, v, options.Value.BasisUrl), "lastschrift-mandat", jetzt, neu.Id);
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return Lastschriftmandate.Konflikt("Das Mandat ließ sich nicht speichern (gleichzeitig geändert). Bitte neu laden.");
        }

        if (tx is not null)
        {
            await tx.CommitAsync(ct);
        }

        return Results.Ok(await Lastschriftmandate.UebersichtVonAsync(db, m, user, zeit.Heute, options.Value, ct));
    }

    private static async Task<IResult> WiderrufenAsync(ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, IOptions<AppOptions> options,
        CancellationToken ct)
    {
        if (await EigenesAsync(db, user, ct) is not { } m)
        {
            return Results.NotFound();
        }

        var mandate = await db.Lastschriftmandate.Where(x => x.MitgliedId == m.Id && (x.Status == MandatStatus.Aktiv || x.Status == MandatStatus.ZuPruefen))
            .ToListAsync(ct);
        if (mandate.Count == 0)
        {
            return Lastschriftmandate.Konflikt("Es gibt kein Lastschriftmandat, das du widerrufen könntest.");
        }

        var heute = zeit.Heute;
        foreach (var x in mandate)
        {
            if (x.Status == MandatStatus.Aktiv)
            {
                x.Status = MandatStatus.Widerrufen;
                x.WiderrufenAm = heute < x.Unterschrieben ? x.Unterschrieben : heute;
                x.WiderrufNotiz = "Vom Mitglied online widerrufen.";
            }
            else
            {
                x.Status = MandatStatus.Abgelehnt;
                x.Ablehnungsgrund = "Vom Mitglied zurückgezogen.";
            }
        }

        var text = $"Lastschrift vom Mitglied online widerrufen ({string.Join(", ", mandate.Select(x => x.Mandatsreferenz))}).";
        if (m.Zahlungsweise == Zahlweg.Lastschrift)
        {
            m.Zahlungsweise = Zahlweg.Ueberweisung;
            await Lastschriftmandate.EntwuerfeAngleichenAsync(db, m.Id, Zahlweg.Ueberweisung, ct);
            text += " Zahlungsweise: Überweisung.";
        }

        Historie.Eintragen(db, m.Id, heute, EreignisArt.Beitrag, text, user.KontoId(), zeit.Jetzt);
        if (await Empfaenger.VonAsync(db, m, ct) is { } an)
        {
            var v = await Bankverbindung.VereinsDatenAsync(db, options.Value, ct);
            Postausgang.Einreihen(db, an.Email, an.Name, "Deine Lastschrift ist widerrufen",
                Mail(m.Vorname, $"""
                    du hast dein SEPA-Lastschriftmandat widerrufen ({string.Join(", ", mandate.Select(x => x.Mandatsreferenz))}). Künftige Rechnungen bezahlst du per Überweisung an:
                    IBAN {v.Iban}, BIC {v.Bic} ({v.Bank})

                    Lastschriften, die bereits an die Bank übergeben wurden, werden noch eingezogen. Offene Rechnungen ohne Einzug überweise bitte.
                    Du hast diese Änderung nicht selbst vorgenommen? Dann melde dich bitte umgehend beim Kassenwart.
                    """, v, options.Value.BasisUrl), "lastschrift-mandat", zeit.Jetzt, m.Id);
        }

        await db.SaveChangesAsync(ct);
        return Results.Ok(await Lastschriftmandate.UebersichtVonAsync(db, m, user, heute, options.Value, ct));
    }

    /// <summary>Online erteilte Mandate, die auf den Kassenwart warten (Beiträge-Seite, Zähler).</summary>
    private static async Task<IResult> ZuPruefenAsync(VereinDbContext db, CancellationToken ct)
    {
        var liste = await (from x in db.Lastschriftmandate.AsNoTracking()
                           join m in db.Mitglieder.AsNoTracking() on x.MitgliedId equals m.Id
                           where x.Status == MandatStatus.ZuPruefen
                           orderby x.OnlineErteiltAm
                           select new PruefZeile(x.Id, m.Id, m.Mitgliedsnummer, m.Nachname + ", " + m.Vorname, x.Mandatsreferenz, x.IbanMaskiert, x.Kontoinhaber,
                               x.OnlineErteiltAm,
                               db.Lastschriftmandate.Where(a => a.MitgliedId == m.Id && a.Status == MandatStatus.Aktiv).Select(a => a.Mandatsreferenz).FirstOrDefault()))
            .ToListAsync(ct);
        return Results.Ok(liste);
    }

    private static async Task<IResult> BestaetigenAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, IOptions<AppOptions> options,
        CancellationToken ct)
    {
        var neu = await db.Lastschriftmandate.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (neu is null)
        {
            return Results.NotFound();
        }

        if (neu.Status != MandatStatus.ZuPruefen)
        {
            return Lastschriftmandate.Konflikt("Das Mandat wartet nicht (mehr) auf eine Bestätigung.");
        }

        var m = await db.Mitglieder.FirstAsync(x => x.Id == neu.MitgliedId, ct);
        var heute = zeit.Heute;
        var v = await Bankverbindung.VereinsDatenAsync(db, options.Value, ct);
        await using var tx = await Lastschriftmandate.TransaktionAsync(db, ct);
        var alt = await Lastschriftmandate.AktivesMandatAsync(db, m.Id, ct);
        if (alt is not null)
        {
            // Erst das alte Mandat widerrufen (eindeutiger Index „ein aktives je Mitglied“), dann das neue aktivieren.
            alt.Status = MandatStatus.Widerrufen;
            alt.WiderrufenAm = heute < alt.Unterschrieben ? alt.Unterschrieben : heute;
            alt.WiderrufNotiz = $"Ersetzt durch das online erteilte Mandat {neu.Mandatsreferenz}.";
            await db.SaveChangesAsync(ct);
        }

        neu.Status = MandatStatus.Aktiv;
        neu.GeprueftVon = user.KontoId();
        neu.GeprueftAm = zeit.Jetzt;
        var text = $"Online erteiltes SEPA-Lastschriftmandat {neu.Mandatsreferenz} bestätigt" + (alt is null ? "." : $"; ersetzt {alt.Mandatsreferenz}.");
        var lastschrift = Lastschriftmandate.LastschriftHindernis(neu, heute, v.GlaeubigerId) is null;
        if (lastschrift && m.Zahlungsweise != Zahlweg.Lastschrift)
        {
            m.Zahlungsweise = Zahlweg.Lastschrift;
            await Lastschriftmandate.EntwuerfeAngleichenAsync(db, m.Id, Zahlweg.Lastschrift, ct);
            text += " Zahlungsweise: Lastschrift.";
        }

        Historie.Eintragen(db, m.Id, heute, EreignisArt.Beitrag, text, user.KontoId(), zeit.Jetzt);
        if (await Empfaenger.VonAsync(db, m, ct) is { } an)
        {
            Postausgang.Einreihen(db, an.Email, an.Name, $"Dein SEPA-Lastschriftmandat {neu.Mandatsreferenz} ist bestätigt",
                Mail(m.Vorname, $"""
                    dein SEPA-Lastschriftmandat {neu.Mandatsreferenz} (IBAN {neu.IbanMaskiert}) ist bestätigt.{(alt is null ? "" : $" Es ersetzt das bisherige Mandat {alt.Mandatsreferenz}.")}
                    Künftige Rechnungen ziehen wir per SEPA-Lastschrift ein; Betrag und Einzugstag kündigen wir dir jeweils mit der Rechnung an.
                    Gläubiger-ID: {Sepa.Normalisieren(v.GlaeubigerId)}
                    """, v, options.Value.BasisUrl), "lastschrift-mandat", zeit.Jetzt, neu.Id);
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return Lastschriftmandate.Konflikt("Das Mandat ließ sich nicht bestätigen (gleichzeitig geändert). Bitte neu laden.");
        }

        if (tx is not null)
        {
            await tx.CommitAsync(ct);
        }

        return Results.Ok(await Lastschriftmandate.UebersichtVonAsync(db, m, user, heute, options.Value, ct));
    }

    private static async Task<IResult> AblehnenAsync(Guid id, AblehnenRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        IOptions<AppOptions> options, CancellationToken ct)
    {
        var grund = (req.Grund ?? "").Trim();
        if (grund.Length is 0 or > Lastschriftmandat.MaxNotiz)
        {
            return Lastschriftmandate.Ungueltig("grund", "Bitte einen Grund angeben (höchstens 500 Zeichen) – er geht dem Mitglied per Mail zu.");
        }

        var x = await db.Lastschriftmandate.FirstOrDefaultAsync(y => y.Id == id, ct);
        if (x is null)
        {
            return Results.NotFound();
        }

        if (x.Status != MandatStatus.ZuPruefen)
        {
            return Lastschriftmandate.Konflikt("Das Mandat wartet nicht (mehr) auf eine Bestätigung.");
        }

        x.Status = MandatStatus.Abgelehnt;
        x.Ablehnungsgrund = grund;
        x.GeprueftVon = user.KontoId();
        x.GeprueftAm = zeit.Jetzt;
        var m = await db.Mitglieder.FirstAsync(y => y.Id == x.MitgliedId, ct);
        Historie.Eintragen(db, m.Id, zeit.Heute, EreignisArt.Beitrag, $"Online erteiltes SEPA-Lastschriftmandat {x.Mandatsreferenz} abgelehnt: {grund}",
            user.KontoId(), zeit.Jetzt);
        if (await Empfaenger.VonAsync(db, m, ct) is { } an)
        {
            var v = await Bankverbindung.VereinsDatenAsync(db, options.Value, ct);
            Postausgang.Einreihen(db, an.Email, an.Name, $"Dein SEPA-Lastschriftmandat {x.Mandatsreferenz} konnte nicht übernommen werden",
                Mail(m.Vorname, $"""
                    leider konnten wir dein online erteiltes SEPA-Lastschriftmandat {x.Mandatsreferenz} (IBAN {x.IbanMaskiert}) nicht übernehmen:
                    {grund}

                    Deine bisherige Zahlungsweise gilt weiter. Du kannst die Bankverbindung unter Profil → Beiträge erneut angeben.
                    """, v, options.Value.BasisUrl), "lastschrift-mandat", zeit.Jetzt, x.Id);
        }

        await db.SaveChangesAsync(ct);
        return Results.Ok(await Lastschriftmandate.UebersichtVonAsync(db, m, user, zeit.Heute, options.Value, ct));
    }

    private static string Mail(string vorname, string rumpf, VereinsDaten v, string basisUrl) =>
        $"""
        Hallo {vorname},

        {rumpf}

        Deine Zahlungsweise und Bankverbindung findest du in der Vereinsverwaltung:
        {basisUrl.TrimEnd('/')}/profil?tab=beitraege

        Mit seglerischen Grüßen
        Kassenwart, {v.Name}
        """;
}
