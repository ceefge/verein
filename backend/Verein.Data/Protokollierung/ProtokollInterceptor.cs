using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Verein.Core.Plattform;

namespace Verein.Data.Protokollierung;

/// <summary>Wer gerade handelt – je Anfrage bzw. Hintergrundauftrag (docs/PROTOKOLL.md 4.1).</summary>
public interface IProtokollKontext
{
    /// <summary>Angemeldetes Konto; <c>null</c> = System.</summary>
    Guid? KontoId { get; }

    /// <summary>Name für Systemaktionen ohne Konto (z. B. „System“, „Mahnlauf“).</summary>
    string SystemName { get; }

    string? Ip { get; }

    Guid VorgangId { get; }

    TimeZoneInfo Zone { get; }

    DateTimeOffset Jetzt { get; }
}

/// <summary>Ohne Anfrage (Tests, Werkzeuge): System, UTC.</summary>
public sealed class SystemProtokollKontext : IProtokollKontext
{
    public Guid? KontoId => null;

    public string SystemName => "System";

    public string? Ip => null;

    public Guid VorgangId { get; } = Guid.CreateVersion7();

    public TimeZoneInfo Zone => TimeZoneInfo.Utc;

    public DateTimeOffset Jetzt => DateTimeOffset.UtcNow;
}

/// <summary>
/// Schreibt bei jedem <c>SaveChanges</c> Protokolleinträge für angelegte, geänderte und gelöschte Objekte in dieselbe
/// Transaktion und vervollständigt explizit angelegte Einträge (Zeit, Konto, Vorgang). Massenänderungen über
/// <c>ExecuteUpdate</c>/<c>ExecuteDelete</c> sieht er nicht – die protokolliert der Aufrufer selbst.
/// </summary>
public sealed class ProtokollInterceptor(IProtokollKontext kontext) : SaveChangesInterceptor
{
    private static readonly JsonSerializerOptions Json = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private (Guid Id, string Name, string Rolle)? handelnder;

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (eventData.Context is VereinDbContext db)
        {
            ProtokollierenAsync(db, synchron: true, CancellationToken.None).GetAwaiter().GetResult();
        }

        return result;
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (eventData.Context is VereinDbContext db)
        {
            await ProtokollierenAsync(db, synchron: false, cancellationToken);
        }

        return result;
    }

    private async Task ProtokollierenAsync(VereinDbContext db, bool synchron, CancellationToken ct)
    {
        db.ChangeTracker.DetectChanges();
        var eintraege = db.ChangeTracker.Entries().ToList();

        if (eintraege.Any(e => e.Entity is ProtokollEintrag && e.State is EntityState.Modified or EntityState.Deleted))
        {
            throw new InvalidOperationException("Protokolleinträge sind unveränderlich.");
        }

        var geaendert = eintraege
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted
                && !ProtokollRegistry.Ausgenommen.Contains(e.Metadata.ClrType) && !e.Metadata.IsOwned())
            .ToList();
        var expliziteNeu = eintraege.Where(e => e.State == EntityState.Added && e.Entity is ProtokollEintrag)
            .Select(e => (ProtokollEintrag)e.Entity).ToList();
        if (geaendert.Count == 0 && expliziteNeu.Count == 0)
        {
            return;
        }

        var wer = await HandelnderAsync(db, synchron, ct);
        var jetzt = kontext.Jetzt;

        foreach (var p in expliziteNeu)
        {
            Vervollstaendigen(p, wer, jetzt);
        }

        if (geaendert.Count == 0)
        {
            return;
        }

        var namen = await VerweiseLadenAsync(db, geaendert, synchron, ct);
        string? Nachschlagen(Type typ, Guid? id)
        {
            if (id is not { } g)
            {
                return null;
            }

            if (namen.TryGetValue((typ, g), out var n))
            {
                return n;
            }

            return g.ToString()[..8];
        }

        foreach (var e in geaendert)
        {
            var eintrag = Erfassen(e, Nachschlagen);
            if (eintrag is not null)
            {
                Vervollstaendigen(eintrag, wer, jetzt);
                db.Protokoll.Add(eintrag);
            }
        }
    }

    private void Vervollstaendigen(ProtokollEintrag p, (Guid Id, string Name, string Rolle)? wer, DateTimeOffset jetzt)
    {
        if (p.Zeit == default)
        {
            p.Zeit = jetzt;
        }

        if (p.VorgangId == Guid.Empty)
        {
            p.VorgangId = kontext.VorgangId;
        }

        if (p.KontoId is null && string.IsNullOrEmpty(p.KontoName))
        {
            if (wer is { } w)
            {
                p.KontoId = w.Id;
                p.KontoName = w.Name;
                p.KontoRolle = w.Rolle;
            }
            else
            {
                p.KontoName = kontext.SystemName;
            }
        }

        p.Ip ??= p.Art is ProtokollArt.Angelegt or ProtokollArt.Geaendert or ProtokollArt.Geloescht ? null : kontext.Ip;
        p.KontoName = Begrenzen(p.KontoName);
        p.KontoRolle = Begrenzen(p.KontoRolle);
        p.ObjektName = Begrenzen(p.ObjektName);
        if (p.Text.Length > ProtokollEintrag.MaxText)
        {
            p.Text = p.Text[..(ProtokollEintrag.MaxText - 2)] + " …";
        }
    }

    private static string Begrenzen(string s) => s.Length > ProtokollEintrag.MaxName ? s[..ProtokollEintrag.MaxName] : s;

    private async Task<(Guid Id, string Name, string Rolle)?> HandelnderAsync(VereinDbContext db, bool synchron, CancellationToken ct)
    {
        if (kontext.KontoId is not { } id)
        {
            return null;
        }

        if (handelnder is { } h && h.Id == id)
        {
            return h;
        }

        var kontoQ = db.Konten.AsNoTracking().Where(k => k.Id == id).Select(k => k.Name);
        var rollenQ = db.KontoRollen.AsNoTracking().Where(r => r.KontoId == id).Select(r => r.Rolle!.Name).OrderBy(n => n);
        var name = synchron ? kontoQ.FirstOrDefault() : await kontoQ.FirstOrDefaultAsync(ct);
        var rollen = synchron ? rollenQ.ToList() : await rollenQ.ToListAsync(ct);
        handelnder = (id, name ?? id.ToString(), string.Join(", ", rollen));
        return handelnder;
    }

    /// <summary>Anzeigenamen aller verwiesenen Objekte: zuerst aus dem Tracker, den Rest mit einer Abfrage je Typ.</summary>
    private async Task<Dictionary<(Type, Guid), string>> VerweiseLadenAsync(VereinDbContext db, List<EntityEntry> geaendert, bool synchron,
        CancellationToken ct)
    {
        var gesucht = new HashSet<(Type, Guid)>();
        foreach (var e in geaendert)
        {
            foreach (var p in e.Properties)
            {
                if (ProtokollRegistry.Verweis(p.Metadata.Name) is not { } ziel)
                {
                    continue;
                }

                if (p.CurrentValue is Guid neu)
                {
                    gesucht.Add((ziel, neu));
                }

                if (e.State != EntityState.Added && p.OriginalValue is Guid alt)
                {
                    gesucht.Add((ziel, alt));
                }
            }

            // Bezüge ohne Fremdschlüssel-Namenskonvention (z. B. Bild → Mitglied/Boot über ObjektId).
            if (ProtokollRegistry.Typen.TryGetValue(e.Metadata.ClrType, out var t))
            {
                foreach (var bezug in new[] { t.Bezug, t.Bezug2 })
                {
                    if (bezug?.Invoke(e.Entity) is { Id: { } bid } b)
                    {
                        gesucht.Add((b.Typ, bid));
                    }
                }
            }
        }

        var namen = new Dictionary<(Type, Guid), string>();
        string Leer(Type _, Guid? id) => id is { } g ? g.ToString()[..8] : "";

        // Aus dem Tracker (auch neu angelegte Objekte desselben Speichervorgangs).
        foreach (var e in db.ChangeTracker.Entries())
        {
            var typ = e.Metadata.ClrType;
            if (ProtokollRegistry.Typen.TryGetValue(typ, out var info) && info.Bezeichnung is not null
                && e.Properties.FirstOrDefault(p => p.Metadata.Name == "Id")?.CurrentValue is Guid id && gesucht.Contains((typ, id)))
            {
                namen[(typ, id)] = info.Bezeichnung(e.Entity, Leer, kontext.Zone);
            }
        }

        foreach (var gruppe in gesucht.Where(g => !namen.ContainsKey(g)).GroupBy(g => g.Item1))
        {
            var typ = gruppe.Key;
            if (!ProtokollRegistry.Typen.TryGetValue(typ, out var info) || info.Bezeichnung is null || db.Model.FindEntityType(typ) is null)
            {
                continue;
            }

            var ids = gruppe.Select(g => g.Item2).ToList();
            var laden = typeof(ProtokollInterceptor).GetMethod(nameof(LadenAsync), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
                .MakeGenericMethod(typ);
            var objekte = await (Task<List<object>>)laden.Invoke(null, [db, ids, synchron, ct])!;
            foreach (var o in objekte)
            {
                var id = (Guid)typ.GetProperty("Id")!.GetValue(o)!;
                namen[(typ, id)] = info.Bezeichnung(o, Leer, kontext.Zone);
            }
        }

        return namen;
    }

    private static async Task<List<object>> LadenAsync<TEntity>(VereinDbContext db, List<Guid> ids, bool synchron, CancellationToken ct)
        where TEntity : class
    {
        var q = db.Set<TEntity>().AsNoTracking().Where(e => ids.Contains(EF.Property<Guid>(e, "Id")));
        var liste = synchron ? q.ToList() : await q.ToListAsync(ct);
        return liste.Cast<object>().ToList();
    }

    private ProtokollEintrag? Erfassen(EntityEntry e, Nachschlagen nachschlagen)
    {
        var typ = e.Metadata.ClrType;
        ProtokollRegistry.Typen.TryGetValue(typ, out var info);
        var art = e.State switch
        {
            EntityState.Added => ProtokollArt.Angelegt,
            EntityState.Deleted => ProtokollArt.Geloescht,
            _ => ProtokollArt.Geaendert,
        };

        var aenderungen = new List<FeldAenderung>();
        foreach (var p in e.Properties)
        {
            var feld = p.Metadata.Name;
            if (ProtokollRegistry.ImmerIgnorieren.Contains(feld) || (info?.Ignorieren.Contains(feld) ?? false) || p.Metadata.IsShadowProperty())
            {
                continue;
            }

            var alt = art == ProtokollArt.Angelegt ? null : p.OriginalValue;
            var neu = art == ProtokollArt.Geloescht ? null : p.CurrentValue;
            if (art == ProtokollArt.Geaendert && (!p.IsModified || Gleich(alt, neu)))
            {
                continue;
            }

            if (art != ProtokollArt.Geaendert && Leer(art == ProtokollArt.Angelegt ? neu : alt))
            {
                continue;
            }

            aenderungen.Add(Aenderung(feld, alt, neu, art, nachschlagen));
        }

        if (art == ProtokollArt.Geaendert && aenderungen.Count == 0)
        {
            return null;
        }

        var objektId = e.Properties.FirstOrDefault(p => p.Metadata.Name == "Id")?.CurrentValue as Guid?;
        var name = info?.Bezeichnung?.Invoke(e.Entity, nachschlagen, kontext.Zone) ?? typ.Name;
        var bezug = info?.Bezug?.Invoke(e.Entity);
        var bezug2 = info?.Bezug2?.Invoke(e.Entity);
        return new ProtokollEintrag
        {
            Art = art,
            ObjektTyp = info?.Name ?? typ.Name,
            ObjektId = objektId,
            ObjektName = name,
            BezugTyp = bezug?.Id is null ? null : bezug.Value.Typ.Name,
            BezugId = bezug?.Id,
            Bezug2Typ = bezug2?.Id is null ? null : bezug2.Value.Typ.Name,
            Bezug2Id = bezug2?.Id,
            Aenderungen = JsonSerializer.Serialize(aenderungen, Json),
            Text = ProtokollRegeln.Zusammenfassen(art, aenderungen),
        };
    }

    private FeldAenderung Aenderung(string feld, object? alt, object? neu, ProtokollArt art, Nachschlagen nachschlagen)
    {
        var anzeige = ProtokollRegistry.Feldname(feld);
        if (ProtokollRegistry.Geheim.Contains(feld))
        {
            return new FeldAenderung(anzeige, null, art == ProtokollArt.Geloescht ? null : neu is string { Length: 0 } ? "(entfernt)" : "(neu gesetzt)");
        }

        if (feld.Contains("Iban", StringComparison.OrdinalIgnoreCase))
        {
            return new FeldAenderung(anzeige, ProtokollRegeln.IbanMaskieren(alt as string), ProtokollRegeln.IbanMaskieren(neu as string));
        }

        if (ProtokollRegistry.Verweis(feld) is { } ziel)
        {
            return new FeldAenderung(anzeige, alt is Guid a ? nachschlagen(ziel, a) : null, neu is Guid n ? nachschlagen(ziel, n) : null);
        }

        return new FeldAenderung(anzeige,
            ProtokollRegeln.Kuerzen(ProtokollRegeln.Formatieren(alt, kontext.Zone)),
            ProtokollRegeln.Kuerzen(ProtokollRegeln.Formatieren(neu, kontext.Zone)));
    }

    private static bool Leer(object? wert) => wert switch
    {
        null => true,
        string s => s.Length == 0,
        bool b => !b,
        System.Collections.ICollection c => c.Count == 0,
        _ => false,
    };

    private static bool Gleich(object? a, object? b)
    {
        if (Equals(a, b))
        {
            return true;
        }

        if (a is System.Collections.IEnumerable x && b is System.Collections.IEnumerable y && a is not string && b is not string)
        {
            return x.Cast<object?>().SequenceEqual(y.Cast<object?>());
        }

        if (a is byte[] p && b is byte[] q)
        {
            return p.AsSpan().SequenceEqual(q);
        }

        return false;
    }
}
