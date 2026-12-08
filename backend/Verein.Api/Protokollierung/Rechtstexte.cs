using System.Globalization;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Verein.Api.Auth;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Protokollierung;

/// <summary>Impressum und Datenschutzerklärung: öffentlich lesbar, unter Verwaltung → Rechtliches pflegbar (docs/PROTOKOLL.md 7.1).</summary>
public static class Rechtstexte
{
    public sealed record TextDto(string Art, string Titel, string Text, DateTimeOffset? Stand);

    public sealed record QuelleDto(string Art, string Titel, string Text, bool Muster, DateTimeOffset? Stand, IReadOnlyList<PlatzhalterDto> Platzhalter,
        IReadOnlyList<string> Hinweise);

    public sealed record PlatzhalterDto(string Name, string Wert);

    public sealed record SpeichernRequest(string? Text);

    public static string Titel(string art) => art == Rechtstext.Impressum ? "Impressum" : "Datenschutzerklärung";

    public static void MapRechtstexte(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/rechtliches");
        g.MapGet("/{art}", async (string art, VereinDbContext db, IOptions<AppOptions> options, CancellationToken ct) =>
        {
            if (!Rechtstext.Arten.Contains(art))
            {
                return Results.NotFound();
            }

            var gespeichert = await db.Rechtstexte.AsNoTracking().FirstOrDefaultAsync(r => r.Art == art, ct);
            var werte = await WerteAsync(db, options.Value, ct);
            var text = ProtokollRegeln.PlatzhalterErsetzen(gespeichert?.Text ?? Muster(art), werte.ToDictionary(w => w.Name, w => w.Wert));
            return Results.Ok(new TextDto(art, Titel(art), text, gespeichert?.GeaendertAm));
        }).AllowAnonymous();

        g.MapGet("/{art}/quelle", async (string art, VereinDbContext db, IOptions<AppOptions> options, CancellationToken ct) =>
        {
            if (!Rechtstext.Arten.Contains(art))
            {
                return Results.NotFound();
            }

            var gespeichert = await db.Rechtstexte.AsNoTracking().FirstOrDefaultAsync(r => r.Art == art, ct);
            var werte = await WerteAsync(db, options.Value, ct);
            return Results.Ok(new QuelleDto(art, Titel(art), gespeichert?.Text ?? Muster(art), gespeichert is null, gespeichert?.GeaendertAm, werte,
                Hinweise(options.Value.Verein)));
        }).RequireRecht(Rechte.SystemModule);

        g.MapPut("/{art}", async (string art, SpeichernRequest req, ClaimsPrincipal user, VereinDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            if (!Rechtstext.Arten.Contains(art))
            {
                return Results.NotFound();
            }

            var text = (req.Text ?? "").Trim();
            if (text.Length == 0 || text.Length > Rechtstext.MaxText)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["text"] = [$"Bitte einen Text mit höchstens {Rechtstext.MaxText} Zeichen eingeben."] });
            }

            var r = await db.Rechtstexte.FirstOrDefaultAsync(x => x.Art == art, ct);
            if (r is null)
            {
                r = new Rechtstext { Art = art };
                db.Rechtstexte.Add(r);
            }

            r.Text = text;
            r.GeaendertVon = user.KontoId();
            r.GeaendertAm = clock.GetUtcNow();
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        }).RequireRecht(Rechte.SystemModule);
    }

    private static string Dauer(int tage) => tage % 365 == 0
        ? (tage / 365 == 1 ? "1 Jahr" : $"{tage / 365} Jahre")
        : tage % 30 == 0 && tage >= 60 ? $"{tage / 30} Monate" : $"{tage} Tage";

    public static async Task<IReadOnlyList<PlatzhalterDto>> WerteAsync(VereinDbContext db, AppOptions o, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(o);
        var e = await Protokoll.EinstellungAsync(db, ct);
        var v = o.Verein;
        return
        [
            new("verein.name", v.Name), new("verein.strasse", v.Strasse), new("verein.plzort", v.PlzOrt), new("verein.email", v.Email),
            new("verein.vorstand", v.Vorstand), new("verein.register", v.Register),
            new("frist.anmeldungen", Dauer(e.FristAnmeldungenTage)), new("frist.aenderungen", Dauer(e.FristAenderungenTage)),
            new("frist.finanzen", e.FristFinanzenJahre == 1 ? "1 Jahr" : $"{e.FristFinanzenJahre} Jahre"),
            new("sperre.ip", $"{e.SperreIpMinuten} Minuten"),
            new("adresse", o.BasisUrl ?? ""),
        ];
    }

    private static List<string> Hinweise(VereinsDaten v)
    {
        var h = new List<string>();
        if (string.IsNullOrWhiteSpace(v.Strasse) || string.IsNullOrWhiteSpace(v.PlzOrt))
        {
            h.Add("Die Anschrift des Vereins fehlt (Impressum-Pflichtangabe).");
        }

        if (string.IsNullOrWhiteSpace(v.Vorstand))
        {
            h.Add("Der vertretungsberechtigte Vorstand fehlt (Impressum-Pflichtangabe).");
        }

        if (string.IsNullOrWhiteSpace(v.Register) || v.Register.Contains("Demo", StringComparison.OrdinalIgnoreCase))
        {
            h.Add("Registergericht und Vereinsregisternummer sind nicht oder nur als Demo hinterlegt.");
        }

        if (string.IsNullOrWhiteSpace(v.Email) || v.Email.EndsWith(".local", StringComparison.OrdinalIgnoreCase))
        {
            h.Add("Die Kontakt-E-Mail ist keine öffentliche Adresse.");
        }

        return h;
    }

    public static string Muster(string art) => art == Rechtstext.Impressum ? MusterImpressum : MusterDatenschutz;

    private const string MusterImpressum = """
        # Impressum

        ## Angaben gemäß § 5 DDG

        **{{verein.name}}**
        {{verein.strasse}}
        {{verein.plzort}}

        ## Vertreten durch

        {{verein.vorstand}}

        ## Registereintrag

        {{verein.register}}

        ## Kontakt

        E-Mail: {{verein.email}}

        ## Verantwortlich für den Inhalt nach § 18 Abs. 2 MStV

        {{verein.vorstand}}, Anschrift wie oben

        ## Hinweis

        Diese Seite ist die Mitgliederverwaltung des Vereins und nur für Mitglieder und Beauftragte des Vereins bestimmt.
        """;

    private const string MusterDatenschutz = """
        # Datenschutzerklärung

        ## 1. Verantwortlicher

        **{{verein.name}}**, {{verein.strasse}}, {{verein.plzort}}
        Vertreten durch: {{verein.vorstand}}
        E-Mail: {{verein.email}}

        ## 2. Welche Daten wir verarbeiten und wozu

        - **Mitgliederverwaltung:** Name, Anschrift, Geburtsdatum, Kontaktdaten, Eintritt und Austritt, Gruppen und Funktionen – zur Durchführung der Mitgliedschaft (Art. 6 Abs. 1 lit. b DSGVO).
        - **Beiträge und Rechnungen:** Beitragsgruppe, Rechnungen, Zahlungen, Mahnungen – zur Durchführung der Mitgliedschaft und zur Erfüllung steuer- und handelsrechtlicher Aufbewahrungspflichten (Art. 6 Abs. 1 lit. b und c DSGVO).
        - **Hafen und Liegeplätze:** Boote, Liegeplätze, Belegungen, Warteliste.
        - **Termine, Arbeitsstunden, Chat:** Zu- und Absagen, geleistete Arbeitsstunden, Nachrichten im Vereinschat.
        - **E-Mails:** Versand von Rechnungen, Terminen und Benachrichtigungen an die hinterlegte Adresse.
        - **Fotos (freiwillig):** Ein Portraitfoto lädt nur das Mitglied selbst hoch, Bootsfotos der Eigner bzw. bei Vereinsbooten die Bootsleute und der Vorstand. Sichtbar sind die Fotos nur für Berechtigte des Vereins (Mitgliederverwaltung bzw. Hafen), nicht öffentlich; das Portrait-Hauptbild zusätzlich für angemeldete Mitglieder in Mitgliederliste und Chat, sofern Sie das nicht in Ihrem Profil abschalten. Rechtsgrundlage ist Ihre Einwilligung (Art. 6 Abs. 1 lit. a DSGVO); Sie können Ihre Fotos jederzeit selbst löschen. Beim Hochladen werden Bildgröße reduziert und Metadaten (z. B. Aufnahmeort) entfernt.

        ## 3. Anmeldung, Änderungs- und Anmeldeprotokoll

        Zur Sicherheit der Daten und zur Nachvollziehbarkeit protokollieren wir (Art. 6 Abs. 1 lit. c und f DSGVO; berechtigtes Interesse: Schutz vor Missbrauch, Nachweis von Änderungen):

        - jede Änderung an Mitglieder-, Hafen-, Termin-, Finanz- und Benutzerdaten (wer, wann, welches Feld, alter und neuer Wert),
        - Anmeldungen, fehlgeschlagene Anmeldeversuche und Abmeldungen mit **IP-Adresse** und Zeitpunkt.

        Nach mehreren fehlgeschlagenen Anmeldeversuchen werden das Konto und die IP-Adresse vorübergehend gesperrt (IP-Adresse für {{sperre.ip}}); die Verantwortlichen werden darüber informiert.

        Einsehen dürfen das Protokoll nur Vorstand, Geschäftsstelle und Administratoren. Jedes Mitglied sieht die Änderungen an seinen eigenen Daten und seine eigenen Anmeldungen unter „Meine Daten“.

        ## 4. Speicherdauer

        - Anmelde- und Sicherheitsereignisse (einschließlich IP-Adressen): **{{frist.anmeldungen}}**
        - Änderungsprotokoll zu Mitglieder-, Hafen-, Termin- und Benutzerdaten: **{{frist.aenderungen}}**
        - Rechnungen, Zahlungen, Mahnungen und deren Änderungsprotokoll: **{{frist.finanzen}}** (gesetzliche Aufbewahrungspflicht)
        - Mitgliederdaten: für die Dauer der Mitgliedschaft; nach dem Austritt werden sie gelöscht bzw. anonymisiert, soweit keine Aufbewahrungspflicht besteht.

        ## 5. Empfänger und Auftragsverarbeiter

        - Hosting der Anwendung und Datenbank: Rechenzentrum in Deutschland (Auftragsverarbeitung nach Art. 28 DSGVO).
        - E-Mail-Versand über den Mailserver des Vereins bzw. eines beauftragten Anbieters.

        Eine Übermittlung in Drittländer findet nicht statt.

        ## 6. Cookies und lokaler Speicher

        Wir setzen keine Tracking- oder Werbe-Cookies. Im Browser wird nur das technisch notwendige Anmeldetoken gespeichert.

        ## 7. Ihre Rechte

        Sie haben das Recht auf Auskunft (Art. 15), Berichtigung (Art. 16), Löschung (Art. 17), Einschränkung der Verarbeitung (Art. 18), Datenübertragbarkeit (Art. 20) und Widerspruch (Art. 21 DSGVO). Wenden Sie sich dazu an {{verein.email}}.

        Sie können sich außerdem bei einer Datenschutz-Aufsichtsbehörde beschweren, insbesondere in dem Bundesland Ihres Wohnsitzes oder des Vereinssitzes.
        """;

    /// <summary>Für Tests: alle Platzhalter der Muster sind bekannt.</summary>
    public static IEnumerable<string> PlatzhalterInMustern() =>
        System.Text.RegularExpressions.Regex.Matches(MusterImpressum + MusterDatenschutz, @"\{\{\s*([a-z0-9_.]+)\s*\}\}")
            .Select(m => m.Groups[1].Value).Distinct().Order(StringComparer.Ordinal);

    public static string Stand(DateTimeOffset? z, TimeZoneInfo zone) =>
        z is { } d ? TimeZoneInfo.ConvertTime(d, zone).ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) : "";
}
