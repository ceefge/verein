using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Verein.Api.Auth;
using Verein.Api.Events;
using Verein.Api.Hafen;
using Verein.Api.Modulsystem;
using Verein.Core.Chat;
using Verein.Core.Hafen;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Chat;

/// <summary>Chat mit Vereins-, Gruppen-, Termin- und Direktkanälen. Hängt am Konto, nicht am Mitglied.</summary>
public sealed class ChatModul : IVereinModul
{
    public string Key => "chat";

    public string Name => "Chat";

    public IReadOnlyList<string> DependsOn => ["mitglieder"];

    public sealed record KanalDto(Guid Id, KanalArt Art, string Name, Guid? BezugId, int Ungelesen, string? LetzteNachricht,
        string? LetzterAutor, DateTimeOffset? LetzteZeit, bool Inaktiv = false, bool Moderator = false);

    /// <summary>
    /// <c>BootId</c> = [B] (zusätzlich privater Logbucheintrag), <c>Breite</c>/<c>Laenge</c> = [P] eigene Position oder die Position
    /// aus einem angehängten Foto, <c>AufnahmeZeit</c> = Aufnahmezeit aus dem Foto (beides nur, wenn der Absender es übernimmt).
    /// </summary>
    public sealed record SendenRequest(string? Text, Guid? BootId = null, double? Breite = null, double? Laenge = null,
        List<AnhangRequest>? Anhaenge = null, DateTimeOffset? AufnahmeZeit = null);

    /// <summary>Anhang zum Senden: Inhalt als Base64 (Fotos verkleinert der Browser vorher).</summary>
    public sealed record AnhangRequest(string? Daten, string? Dateiname);

    public sealed record AusgeblendetRequest(List<string>? Eintraege);

    public sealed record GelesenRequest(Guid NachrichtId);

    public sealed record DirektRequest(Guid KontoId);

    public sealed record PersonDto(Guid KontoId, string Name);

    public sealed record ReaktionRequest(string? Symbol);

    public void AddServices(IServiceCollection services) => services.AddScoped<ChatService>();

    private static readonly HashSet<Guid> Keine = [];

    public void MapEndpoints(RouteGroupBuilder group)
    {
        ArgumentNullException.ThrowIfNull(group);

        group.MapGet("/kanaele", KanaeleAsync);
        group.MapGet("/kanaele/{id:guid}/nachrichten", NachrichtenAsync);
        group.MapGet("/mischung", MischungAsync);
        // Nachrichten mit Ortsangabe für die Karte im Tidenkalender (nur lesbare, höchstens 21 Tage).
        group.MapGet("/orte", ChatOrte.OrteAsync);

        // Ein-/Ausblenden je Konto (gilt auf allen Geräten).
        group.MapGet("/ausgeblendet", async (ClaimsPrincipal user, VereinDbContext db, CancellationToken ct) =>
            Results.Ok(await db.Konten.Where(k => k.Id == user.KontoId()).Select(k => k.ChatAusgeblendet).FirstAsync(ct)));
        group.MapPut("/ausgeblendet", async (AusgeblendetRequest req, ClaimsPrincipal user, VereinDbContext db, CancellationToken ct) =>
        {
            var liste = (req.Eintraege ?? []).Where(e => e is "kommentare" or "logbuch" or "orte" || Guid.TryParse(e, out _))
                .Distinct().Take(500).ToList();
            var k = await db.Konten.FirstAsync(x => x.Id == user.KontoId(), ct);
            k.ChatAusgeblendet = liste;
            await db.SaveChangesAsync(ct);
            return Results.Ok(liste);
        });
        group.MapPost("/kanaele/{id:guid}/nachrichten", SendenAsync);
        group.MapPost("/kanaele/{id:guid}/gelesen", GelesenAsync);
        group.MapGet("/anhaenge/{id:guid}", AnhangAsync);
        group.MapGet("/kanaele/{id:guid}/mitglieder", async (Guid id, ClaimsPrincipal user, ChatService chat, VereinDbContext db, CancellationToken ct) =>
            await chat.IstMitgliedAsync(id, user.KontoId(), ct)
                ? Results.Ok(await db.Konten.Where(k => db.KanalMitglieder.Any(m => m.KanalId == id && m.KontoId == k.Id))
                    .OrderBy(k => k.Name).Select(k => new PersonDto(k.Id, k.Name)).ToListAsync(ct))
                : Results.NotFound());
        // Eigene Nachricht löschen; fremde nur die Administration (Chat verwalten) – Moderatoren blenden stattdessen aus.
        group.MapDelete("/nachrichten/{id:guid}", async (Guid id, ClaimsPrincipal user, ChatService chat, CancellationToken ct) =>
            await chat.LoeschenAsync(id, user.KontoId(), user.HatRecht(Rechte.ChatVerwalten), ct) ? Results.NoContent() : Results.NotFound());
        Moderation.Map(group);
        // Reaktion (👍 …) auf eine Nachricht setzen bzw. zurücknehmen.
        group.MapPost("/nachrichten/{id:guid}/reaktion", async (Guid id, ReaktionRequest req, ClaimsPrincipal user, ChatService chat, CancellationToken ct) =>
        {
            if (req.Symbol is not { } s || !NachrichtReaktion.Symbole.Contains(s))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["symbol"] = ["Unbekanntes Symbol."] });
            }

            return await chat.ReagierenAsync(id, user.KontoId(), s, ct) is { } liste ? Results.Ok(liste) : Results.NotFound();
        });
        group.MapPost("/direkt", async (DirektRequest req, ClaimsPrincipal user, ChatService chat, VereinDbContext db, CancellationToken ct) =>
        {
            var ich = user.KontoId();
            if (req.KontoId == ich || !await db.Konten.AnyAsync(k => k.Id == req.KontoId && k.Email != Konto.SystemEmail, ct))
            {
                return Results.NotFound();
            }

            return Results.Ok(new { Id = await chat.DirektKanalAsync(ich, req.KontoId, ct) });
        });
        group.MapPost("/termin/{terminId:guid}", async (Guid terminId, ClaimsPrincipal user, ChatService chat, VereinDbContext db,
            IOptions<AppOptions> options, CancellationToken ct) =>
        {
            var termin = await (await EventsModul.SichtbarAsync(db, user, ct)).FirstOrDefaultAsync(t => t.Id == terminId, ct);
            return termin is null ? Results.NotFound() : Results.Ok(new { Id = await chat.TerminKanalAsync(termin, user.KontoId(), options.Value.Zone, ct) });
        });
        group.MapGet("/personen", async (string? suche, ClaimsPrincipal user, VereinDbContext db, CancellationToken ct) =>
        {
            var ich = user.KontoId();
            var q = db.Konten.AsNoTracking().Where(k => k.Id != ich && k.Email != Konto.SystemEmail);
            if (!string.IsNullOrWhiteSpace(suche))
            {
                q = q.Where(k => EF.Functions.ILike(k.Name, $"%{suche.Trim()}%"));
            }

            return Results.Ok(await q.OrderBy(k => k.Name).Take(20).Select(k => new PersonDto(k.Id, k.Name)).ToListAsync(ct));
        });
    }

    private static async Task<IResult> KanaeleAsync(ClaimsPrincipal user, ChatService chat, VereinDbContext db, CancellationToken ct)
    {
        var ich = user.KontoId();
        await chat.SyncAsync(ich, ct);

        var liste = await db.KanalMitglieder.AsNoTracking().Where(m => m.KontoId == ich)
            .Join(db.Kanaele, m => m.KanalId, k => k.Id, (m, k) => new { m, k })
            .Where(x => !x.k.Archiviert)
            .Select(x => new
            {
                x.k.Id, x.k.Art, x.k.Name, x.k.BezugId, x.k.Inaktiv, x.m.Moderator,
                // Ungelesen = Nachrichten anderer mit ID > zuletzt gelesen (UUIDv7 ist zeitlich sortiert).
                Ungelesen = db.Nachrichten.Count(n => n.KanalId == x.k.Id && n.KontoId != ich && n.Geloescht == null
                    && (x.m.ZuletztGelesen == null || n.Id.CompareTo(x.m.ZuletztGelesen.Value) > 0)),
                Letzte = db.Nachrichten.Where(n => n.KanalId == x.k.Id && n.Geloescht == null && n.Ausgeblendet == null).OrderByDescending(n => n.Id)
                    .Select(n => new { n.Text, n.Erstellt, Autor = db.Konten.Where(k => k.Id == n.KontoId).Select(k => k.Name).FirstOrDefault() })
                    .FirstOrDefault(),
                // Direktkanal: Name der anderen Person.
                Partner = x.k.Art == KanalArt.Direkt
                    ? db.KanalMitglieder.Where(o => o.KanalId == x.k.Id && o.KontoId != ich)
                        .Join(db.Konten, o => o.KontoId, k => k.Id, (o, k) => k.Name).FirstOrDefault()
                    : null,
            })
            .ToListAsync(ct);

        var global = user.HatRecht(Rechte.ChatModerieren);
        return Results.Ok(liste
            .Select(x => new KanalDto(x.Id, x.Art, x.Partner ?? x.Name, x.BezugId, x.Ungelesen, x.Letzte?.Text, x.Letzte?.Autor, x.Letzte?.Erstellt,
                x.Inaktiv, x.Moderator || x.Art == KanalArt.Direkt || (global && x.Art != KanalArt.Eigener)))
            .OrderBy(k => k.Inaktiv ? 1 : 0)
            .ThenBy(k => k.Art == KanalArt.Verein ? 0 : 1)
            .ThenByDescending(k => k.LetzteZeit ?? DateTimeOffset.MinValue)
            .ThenBy(k => k.Name));
    }

    private static async Task<IResult> NachrichtenAsync(Guid id, Guid? vor, int? anzahl, ClaimsPrincipal user, ChatService chat,
        VereinDbContext db, CancellationToken ct)
    {
        if (!await chat.IstMitgliedAsync(id, user.KontoId(), ct))
        {
            return Results.NotFound();
        }

        var n = Math.Clamp(anzahl ?? 50, 1, 200);
        var q = db.Nachrichten.AsNoTracking().Where(x => x.KanalId == id);
        if (vor is { } v)
        {
            q = q.Where(x => x.Id.CompareTo(v) < 0);
        }

        var seite = await q.OrderByDescending(x => x.Id).Take(n)
            .Join(db.Konten, x => x.KontoId, k => k.Id, (x, k) => new NachrichtDto(x.Id, x.KanalId, x.KontoId, k.Name, x.Text, x.Erstellt, x.Geloescht != null,
                x.BootId, x.BootName, x.Breite, x.Laenge, null, x.AufnahmeZeit, x.Ausgeblendet != null, x.Grund, x.AdminEntfernt))
            .ToListAsync(ct);
        seite.Reverse();
        var moderiert = await chat.ModeriertAsync([id], user, ct);
        return Results.Ok(ChatService.Filtern(await chat.MitAnhaengenAsync(seite, ct), user.KontoId(), moderiert, user.HatRecht(Rechte.ChatVerwalten)));
    }

    /// <summary>Mischsicht: neueste Nachrichten mehrerer Kanäle (nur solche, in denen das Konto Mitglied ist), zeitlich geordnet.</summary>
    private static async Task<IResult> MischungAsync(Guid[]? kanaele, Guid? vor, int? anzahl, ClaimsPrincipal user, VereinDbContext db, ChatService chat,
        CancellationToken ct)
    {
        var ich = user.KontoId();
        var ids = (kanaele ?? []).Distinct().Take(500).ToList();
        var n = Math.Clamp(anzahl ?? 100, 1, 300);
        var q = db.Nachrichten.AsNoTracking()
            .Where(x => ids.Contains(x.KanalId) && db.KanalMitglieder.Any(m => m.KanalId == x.KanalId && m.KontoId == ich));
        if (vor is { } v)
        {
            q = q.Where(x => x.Id.CompareTo(v) < 0);
        }

        var seite = await q.OrderByDescending(x => x.Id).Take(n)
            .Join(db.Konten, x => x.KontoId, k => k.Id, (x, k) => new NachrichtDto(x.Id, x.KanalId, x.KontoId, k.Name, x.Text, x.Erstellt, x.Geloescht != null,
                x.BootId, x.BootName, x.Breite, x.Laenge, null, x.AufnahmeZeit, x.Ausgeblendet != null, x.Grund, x.AdminEntfernt))
            .ToListAsync(ct);
        seite.Reverse();
        var moderiert = await chat.ModeriertAsync(seite.Select(s => s.KanalId), user, ct);
        return Results.Ok(ChatService.Filtern(await chat.MitAnhaengenAsync(seite, ct), ich, moderiert, user.HatRecht(Rechte.ChatVerwalten)));
    }

    private static async Task<IResult> SendenAsync(Guid id, SendenRequest req, ClaimsPrincipal user, ChatService chat, VereinDbContext db,
        Vereinszeit zeit, CancellationToken ct)
    {
        var ich = user.KontoId();
        var text = (req.Text ?? "").Trim();
        if (req.Breite is < -90 or > 90 || req.Laenge is < -180 or > 180 || (req.Breite is null) != (req.Laenge is null))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["breite"] = ["Ungültige Position."] });
        }

        if (req.AufnahmeZeit is { } az && (az > zeit.Jetzt.AddDays(1) || az.Year < 1990))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["aufnahmeZeit"] = ["Ungültige Aufnahmezeit."] });
        }

        var anhaenge = new List<NeuerAnhang>();
        foreach (var a in req.Anhaenge ?? [])
        {
            var name = Path.GetFileName((a.Dateiname ?? "").Trim().Replace('\\', '/'));
            name = name.Length > NachrichtAnhang.MaxDateiname ? name[^NachrichtAnhang.MaxDateiname..] : name;
            byte[] daten;
            try
            {
                daten = Convert.FromBase64String(a.Daten ?? "");
            }
            catch (FormatException)
            {
                daten = [];
            }

            if (daten.Length == 0 || daten.Length > NachrichtAnhang.MaxBytes || NachrichtAnhang.Format(daten, name) is not { } mime)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["anhaenge"] = [$"„{name}“: erlaubt sind Fotos, PDF, Office- und Textdateien bis {NachrichtAnhang.MaxBytes / 1_000_000} MB."],
                });
            }

            // Bilder neu kodieren, PDF/Office/ZIP auf aktive Inhalte prüfen.
            var geprueft = Plattform.Upload.Pruefen(daten, mime, name);
            if (geprueft.Daten is null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["anhaenge"] = [geprueft.Fehler!] });
            }

            daten = geprueft.Daten;

            anhaenge.Add(new NeuerAnhang(daten, mime, name.Length > 0 ? name : "Anhang"));
        }

        if (anhaenge.Count > NachrichtAnhang.MaxAnzahl || anhaenge.Sum(a => (long)a.Daten.Length) > NachrichtAnhang.MaxGesamt)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["anhaenge"] = [$"Höchstens {NachrichtAnhang.MaxAnzahl} Anhänge mit zusammen {NachrichtAnhang.MaxGesamt / 1_000_000} MB je Nachricht."],
            });
        }

        if (text.Length == 0 && req.Breite is null && anhaenge.Count == 0)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["text"] = ["Die Nachricht ist leer."] });
        }

        if (text.Length > Nachricht.MaxLaenge)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["text"] = [$"Höchstens {Nachricht.MaxLaenge} Zeichen."] });
        }

        if (await chat.RolleAsync(id, user, ct) is not { Mitglied: true } rolle)
        {
            return Results.NotFound();
        }

        if (rolle.Kanal.Inaktiv)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["text"] = ["Der Kanal ist inaktiv – Nachrichten sind nicht mehr möglich."] });
        }

        if (await Moderation.BedingungenOffenAsync(db, ich, ct) is { } offen)
        {
            return offen;
        }

        if (await Plattform.Speicher.PruefenAsync(db, ich, anhaenge.Sum(a => (long)a.Daten.Length), "anhaenge", ct) is { } voll)
        {
            return voll;
        }

        var position = req.Breite is { } br && req.Laenge is { } la ? (Math.Round(br, 6), Math.Round(la, 6)) : ((double, double)?)null;
        string? bootName = null;
        if (req.BootId is { } bootId)
        {
            // [B]: nur von eigenen Booten (Eigner, Verwalter, Bootsleute, Crew); die Nachricht steht zusätzlich privat im Logbuch.
            if (await BootAkte.ZugriffAsync(db, user, bootId, zeit.Heute, ct) is not { } z || !(z.Bearbeiten || z.AnBord))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["bootId"] = ["Für dieses Boot kannst du kein Logbuch schreiben."] });
            }

            bootName = z.Boot.Name.Length > Nachricht.MaxBootName ? z.Boot.Name[..Nachricht.MaxBootName] : z.Boot.Name;
            // Das Logbuch nimmt einen Anhang je Eintrag: das erste Foto bzw. PDF.
            var fuersLogbuch = anhaenge.FirstOrDefault(a => NachrichtAnhang.Anzeigbar(a.MimeTyp) && a.MimeTyp != "image/gif");
            var eintrag = text.Length > 0 ? text : position is null ? "" : "📍 Position";
            var e = new BootEreignis
            {
                BootId = bootId, Art = BootEreignisArt.Logbuch, KontoId = ich, Zeit = zeit.Jetzt, Oeffentlich = false,
                Text = eintrag.Length > BootEreignis.MaxText ? eintrag[..BootEreignis.MaxText] : eintrag,
                Breite = position?.Item1, Laenge = position?.Item2, AufnahmeZeit = req.AufnahmeZeit,
            };
            if (fuersLogbuch is not null && fuersLogbuch.Daten.Length <= BootAnhang.MaxBytes)
            {
                db.BootEreignisse.Add(e);
                db.BootAnhaenge.Add(new BootAnhang { EreignisId = e.Id, Daten = fuersLogbuch.Daten, MimeTyp = fuersLogbuch.MimeTyp, Dateiname = fuersLogbuch.Dateiname });
            }
            else if (eintrag.Length > 0)
            {
                db.BootEreignisse.Add(e);
            }
        }

        // Speichert auch den Logbucheintrag (gleicher DbContext).
        return Results.Ok(await chat.SendenAsync(id, ich, text, ct, req.BootId, bootName, position, anhaenge, req.AufnahmeZeit));
    }

    /// <summary>
    /// Inhalt eines Anhangs für Mitglieder des Kanals. Fotos und PDF zeigt der Browser an, alles andere wird nur
    /// heruntergeladen (nie als Seite gedeutet).
    /// </summary>
    private static async Task<IResult> AnhangAsync(Guid id, HttpContext http, ClaimsPrincipal user, VereinDbContext db, ChatService chat,
        CancellationToken ct)
    {
        var ich = user.KontoId();
        var admin = user.HatRecht(Rechte.ChatVerwalten);
        var t = await (from x in db.NachrichtAnhaenge.AsNoTracking()
                       join n in db.Nachrichten on x.NachrichtId equals n.Id
                       where x.Id == id && n.Geloescht == null && (admin || db.KanalMitglieder.Any(m => m.KanalId == n.KanalId && m.KontoId == ich))
                       select new { x, n.KanalId, n.KontoId, NAus = n.Ausgeblendet != null }).FirstOrDefaultAsync(ct);
        if (t is null)
        {
            return Results.NotFound();
        }

        // Ausgeblendetes nur für Absender, Moderatoren und Admin.
        if ((t.NAus || t.x.Ausgeblendet != null) && !admin && t.KontoId != ich && !(await chat.ModeriertAsync([t.KanalId], user, ct)).Contains(t.KanalId))
        {
            return Results.NotFound();
        }

        var a = t.x;

        http.Response.Headers.XContentTypeOptions = "nosniff";
        return NachrichtAnhang.Anzeigbar(a.MimeTyp)
            ? Results.File(a.Daten, a.MimeTyp)
            : Results.File(a.Daten, a.MimeTyp, a.Dateiname);
    }

    private static async Task<IResult> GelesenAsync(Guid id, GelesenRequest req, ClaimsPrincipal user, VereinDbContext db, CancellationToken ct)
    {
        var ich = user.KontoId();
        // Nur vorwärts: ein älteres „gelesen“ (z. B. aus einem zweiten Tab) setzt nicht zurück.
        var n = await db.KanalMitglieder
            .Where(m => m.KanalId == id && m.KontoId == ich && (m.ZuletztGelesen == null || m.ZuletztGelesen.Value.CompareTo(req.NachrichtId) < 0))
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.ZuletztGelesen, req.NachrichtId), ct);
        return n >= 0 ? Results.NoContent() : Results.NotFound();
    }
}
