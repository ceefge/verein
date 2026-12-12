using System.Security.Claims;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using Ganss.Xss;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Auth;
using Verein.Api.Hafen;
using Verein.Core.Chat;
using Verein.Core.Hafen;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Boote;

/// <summary>
/// „Beschreibung des Boots“ (Rich Text mit eingefügten Bildern) und Anhänge wie Bedienungsanleitungen. Wer das Boot bearbeiten
/// darf, pflegt beides. Sichtbar für alle, die das Boot sehen; mit „öffentlich“ für alle Mitglieder (Beschreibung bzw. je Anhang).
/// Das HTML wird serverseitig auf wenige Auszeichnungen bereinigt; Bilder stehen nur als <c>&lt;img data-datei="…"&gt;</c> darin.
/// </summary>
public static partial class Beschreibung
{
    public const int MaxHtml = 200_000;

    public sealed record DateiDto(Guid Id, string Dateiname, string MimeTyp, int Groesse, bool Oeffentlich, DateTimeOffset Hochgeladen, string? Von);

    public sealed record BeschreibungDto(string Html, bool Oeffentlich, bool DarfBearbeiten, IReadOnlyList<DateiDto> Anhaenge);

    public sealed record SpeichernRequest(string? Html, bool Oeffentlich);

    public sealed record DateiRequest(string? Daten, string? Dateiname, BootDateiArt Art, bool Oeffentlich);

    public sealed record SichtbarRequest(bool Oeffentlich);

    private static Dictionary<string, string[]> Fehler(string feld, string text) => new() { [feld] = [text] };

    private static readonly HtmlSanitizer Saeuberer = SaeubererErzeugen();

    [GeneratedRegex("""<img\b[^>]*\bdata-datei="([0-9a-fA-F-]{36})"[^>]*>""")]
    private static partial Regex BildRegex();

    private static HtmlSanitizer SaeubererErzeugen()
    {
        var s = new HtmlSanitizer();
        s.AllowedTags.Clear();
        foreach (var t in new[] { "p", "br", "b", "strong", "i", "em", "u", "s", "h2", "h3", "h4", "ul", "ol", "li", "a", "img", "blockquote", "hr", "div" })
        {
            s.AllowedTags.Add(t);
        }

        s.AllowedAttributes.Clear();
        foreach (var a in new[] { "href", "alt", "data-datei" })
        {
            s.AllowedAttributes.Add(a);
        }

        s.AllowedSchemes.Clear();
        foreach (var sch in new[] { "http", "https", "mailto" })
        {
            s.AllowedSchemes.Add(sch);
        }

        s.AllowedCssProperties.Clear();
        s.AllowedAtRules.Clear();
        s.AllowedClasses.Clear();
        s.AllowDataAttributes = false;
        s.PostProcessNode += (sender, e) =>
        {
            if (e.Node is not IElement el)
            {
                return;
            }

            if (el.LocalName == "a")
            {
                el.SetAttribute("target", "_blank");
                el.SetAttribute("rel", "noopener noreferrer");
            }
            else if (el.LocalName == "img" && !Guid.TryParse(el.GetAttribute("data-datei") ?? "", out _))
            {
                e.ReplacementNodes.Clear();
                el.Remove();
            }
        };
        return s;
    }

    /// <summary>Bereinigt das HTML; Bilder, die nicht zu <paramref name="bilder"/> gehören, fallen weg.</summary>
    internal static string Saeubern(string html, IReadOnlySet<Guid> bilder)
    {
        var sauber = Saeuberer.Sanitize(html).Trim();
        sauber = BildRegex().Replace(sauber, m => Guid.TryParse(m.Groups[1].Value, out var g) && bilder.Contains(g) ? m.Value : "");
        // Leerer Editor („<p><br></p>“) gilt als keine Beschreibung.
        return Regex.Replace(sauber, @"<(p|div)>\s*(<br>)?\s*</\1>", "").Trim().Length == 0 ? "" : sauber;
    }

    internal static IEnumerable<Guid> BilderIn(string html) =>
        BildRegex().Matches(html).Select(m => Guid.TryParse(m.Groups[1].Value, out var g) ? g : Guid.Empty).Where(g => g != Guid.Empty);

    public static void Map(RouteGroupBuilder g)
    {
        g.MapGet("/{id:guid}/beschreibung", LadenAsync);
        g.MapPut("/{id:guid}/beschreibung", SpeichernAsync);
        g.MapPost("/{id:guid}/dateien", HochladenAsync);
        g.MapGet("/dateien/{id:guid}", DateiAsync);
        g.MapPut("/dateien/{id:guid}", SichtbarAsync);
        g.MapDelete("/dateien/{id:guid}", LoeschenAsync);
    }

    private static async Task<IResult> LadenAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var z = await BootAkte.ZugriffAsync(db, user, id, zeit.Heute, ct);
        var boot = z?.Boot ?? await db.Boote.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, ct);
        if (boot is null)
        {
            return Results.NotFound();
        }

        var alle = z is not null;
        var anhaenge = await (from d in db.BootDateien.AsNoTracking()
                              where d.BootId == id && d.Art == BootDateiArt.Anhang && (alle || d.Oeffentlich)
                              join k in db.Konten on d.KontoId equals (Guid?)k.Id into kk
                              from k in kk.DefaultIfEmpty()
                              orderby d.Dateiname
                              select new DateiDto(d.Id, d.Dateiname, d.MimeTyp, d.Groesse, d.Oeffentlich, d.Hochgeladen, k != null ? k.Name : null))
            .ToListAsync(ct);
        var html = alle || boot.BeschreibungOeffentlich ? boot.Beschreibung : "";
        return Results.Ok(new BeschreibungDto(html, boot.BeschreibungOeffentlich, z?.Bearbeiten ?? false, anhaenge));
    }

    private static async Task<IResult> SpeichernAsync(Guid id, SpeichernRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        CancellationToken ct)
    {
        if (await BootAkte.ZugriffAsync(db, user, id, zeit.Heute, ct) is not { } z)
        {
            return Results.NotFound();
        }

        if (!z.Bearbeiten)
        {
            return Results.Forbid();
        }

        var roh = req.Html ?? "";
        if (roh.Length > MaxHtml * 3)
        {
            return Results.ValidationProblem(Fehler("html", "Die Beschreibung ist zu lang."));
        }

        var bilder = await db.BootDateien.Where(d => d.BootId == id && d.Art == BootDateiArt.Bild).Select(d => d.Id).ToListAsync(ct);
        var html = Saeubern(roh, bilder.ToHashSet());
        if (html.Length > MaxHtml)
        {
            return Results.ValidationProblem(Fehler("html", "Die Beschreibung ist zu lang."));
        }

        var b = z.Boot;
        var texte = new List<string>();
        if (b.Beschreibung != html)
        {
            texte.Add(html.Length == 0 ? "Beschreibung entfernt." : b.Beschreibung.Length == 0 ? "Beschreibung angelegt." : "Beschreibung geändert.");
        }

        if (b.BeschreibungOeffentlich != req.Oeffentlich)
        {
            texte.Add(req.Oeffentlich ? "Beschreibung für alle Mitglieder sichtbar." : "Beschreibung nur noch für die, die das Boot sehen.");
        }

        b.Beschreibung = html;
        b.BeschreibungOeffentlich = req.Oeffentlich;
        // Nicht mehr verwendete Bilder der Beschreibung löschen.
        var verwendet = BilderIn(html).ToHashSet();
        var weg = bilder.Where(x => !verwendet.Contains(x)).ToList();
        if (weg.Count > 0)
        {
            await db.BootDateien.Where(d => weg.Contains(d.Id)).ExecuteDeleteAsync(ct);
        }

        if (texte.Count > 0)
        {
            BootAkte.Eintragen(db, id, BootEreignisArt.Aenderung, string.Join(" ", texte), user.KontoId(), zeit.Jetzt);
        }

        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> HochladenAsync(Guid id, DateiRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        CancellationToken ct)
    {
        if (await BootAkte.ZugriffAsync(db, user, id, zeit.Heute, ct) is not { } z)
        {
            return Results.NotFound();
        }

        if (!z.Bearbeiten)
        {
            return Results.Forbid();
        }

        byte[] daten;
        try
        {
            daten = Convert.FromBase64String(req.Daten ?? "");
        }
        catch (FormatException)
        {
            daten = [];
        }

        var name = Path.GetFileName((req.Dateiname ?? "").Trim());
        name = name.Length > 200 ? name[^200..] : name;
        if (name.Length == 0)
        {
            name = req.Art == BootDateiArt.Bild ? "Bild" : "Anhang";
        }

        if (daten.Length == 0 || daten.Length > BootDatei.MaxBytes || NachrichtAnhang.Format(daten, name) is not { } mime)
        {
            return Results.ValidationProblem(Fehler("daten", $"„{name}“: Format nicht erlaubt oder größer als {BootDatei.MaxBytes / 1_000_000} MB."));
        }

        if (req.Art == BootDateiArt.Bild && mime is not ("image/jpeg" or "image/png" or "image/webp" or "image/gif"))
        {
            return Results.ValidationProblem(Fehler("daten", "In die Beschreibung lassen sich nur Bilder (JPEG, PNG, WebP, GIF) einfügen."));
        }

        var geprueft = Plattform.Upload.Pruefen(daten, mime, name);
        if (geprueft.Daten is null)
        {
            return Results.ValidationProblem(Fehler("daten", geprueft.Fehler!));
        }

        daten = geprueft.Daten;
        var ich = user.KontoId();
        if (await Plattform.Speicher.PruefenAsync(db, ich, daten.Length, "daten", ct) is { } voll)
        {
            return voll;
        }

        var d = new BootDatei
        {
            BootId = id, Art = req.Art, Daten = daten, MimeTyp = mime, Dateiname = name, Groesse = daten.Length,
            Oeffentlich = req.Art == BootDateiArt.Anhang && req.Oeffentlich, KontoId = ich, Hochgeladen = zeit.Jetzt,
        };
        db.BootDateien.Add(d);
        if (d.Art == BootDateiArt.Anhang)
        {
            BootAkte.Eintragen(db, id, BootEreignisArt.Aenderung, $"Anhang „{name}“ hinzugefügt{(d.Oeffentlich ? " (für alle Mitglieder sichtbar)" : "")}.", ich, zeit.Jetzt);
        }

        await db.SaveChangesAsync(ct);
        return Results.Ok(new DateiDto(d.Id, d.Dateiname, d.MimeTyp, d.Groesse, d.Oeffentlich, d.Hochgeladen, null));
    }

    private static async Task<IResult> DateiAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var info = await db.BootDateien.AsNoTracking().Where(d => d.Id == id)
            .Select(d => new { d.BootId, d.Art, d.Oeffentlich, BeschreibungOeffentlich = db.Boote.Where(b => b.Id == d.BootId).Select(b => b.BeschreibungOeffentlich).First() })
            .FirstOrDefaultAsync(ct);
        if (info is null)
        {
            return Results.NotFound();
        }

        var frei = info.Art == BootDateiArt.Bild ? info.BeschreibungOeffentlich : info.Oeffentlich;
        if (!frei && await BootAkte.ZugriffAsync(db, user, info.BootId, zeit.Heute, ct) is null)
        {
            return Results.NotFound();
        }

        var d = await db.BootDateien.AsNoTracking().FirstAsync(x => x.Id == id, ct);
        return NachrichtAnhang.Anzeigbar(d.MimeTyp) ? Results.File(d.Daten, d.MimeTyp) : Results.File(d.Daten, d.MimeTyp, d.Dateiname);
    }

    private static async Task<IResult> SichtbarAsync(Guid id, SichtbarRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        CancellationToken ct)
    {
        var d = await db.BootDateien.FirstOrDefaultAsync(x => x.Id == id && x.Art == BootDateiArt.Anhang, ct);
        if (d is null || await BootAkte.ZugriffAsync(db, user, d.BootId, zeit.Heute, ct) is not { } z)
        {
            return Results.NotFound();
        }

        if (!z.Bearbeiten)
        {
            return Results.Forbid();
        }

        if (d.Oeffentlich != req.Oeffentlich)
        {
            d.Oeffentlich = req.Oeffentlich;
            BootAkte.Eintragen(db, d.BootId, BootEreignisArt.Aenderung,
                $"Anhang „{d.Dateiname}“ {(req.Oeffentlich ? "für alle Mitglieder sichtbar" : "nur noch für die, die das Boot sehen")}.", user.KontoId(), zeit.Jetzt);
            await db.SaveChangesAsync(ct);
        }

        return Results.NoContent();
    }

    /// <summary>Anhang löschen: wer das Boot bearbeitet, oder wer ihn hochgeladen hat (Speicherplatz).</summary>
    private static async Task<IResult> LoeschenAsync(Guid id, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var d = await db.BootDateien.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (d is null)
        {
            return Results.NotFound();
        }

        var ich = user.KontoId();
        var z = await BootAkte.ZugriffAsync(db, user, d.BootId, zeit.Heute, ct);
        if (z is not { Bearbeiten: true } && d.KontoId != ich)
        {
            return Results.NotFound();
        }

        db.BootDateien.Remove(d);
        if (d.Art == BootDateiArt.Anhang)
        {
            BootAkte.Eintragen(db, d.BootId, BootEreignisArt.Aenderung, $"Anhang „{d.Dateiname}“ entfernt.", ich, zeit.Jetzt);
        }
        else if (await db.Boote.FirstOrDefaultAsync(b => b.Id == d.BootId, ct) is { } boot)
        {
            // Bild aus der Beschreibung nehmen.
            boot.Beschreibung = Saeubern(boot.Beschreibung, BilderIn(boot.Beschreibung).Where(x => x != d.Id).ToHashSet());
        }

        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }
}
