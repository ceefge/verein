using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Verein.Data;

namespace Verein.Api.Modulsystem;

/// <summary>Welche Module aktiv sind – beim Start aus der DB geladen, im Speicher gehalten.</summary>
public sealed class ModulStatus(IEnumerable<IVereinModul> module)
{
    private readonly ConcurrentDictionary<string, bool> aktiv = new(StringComparer.Ordinal);

    public IReadOnlyList<IVereinModul> Module { get; } = module.ToList();

    public bool IstAktiv(string key) =>
        Module.FirstOrDefault(m => m.Key == key) is { } m && (m.AlwaysOn || (aktiv.TryGetValue(key, out var an) ? an : m.StandardAktiv));

    public async Task LadenAsync(VereinDbContext db, CancellationToken ct)
    {
        foreach (var e in await db.ModulEinstellungen.AsNoTracking().ToListAsync(ct))
        {
            aktiv[e.Key] = e.Aktiv;
        }
    }

    /// <summary>Schalten mit Prüfung der Abhängigkeiten. Liefert eine Fehlermeldung oder <c>null</c>.</summary>
    public async Task<string?> SetzenAsync(VereinDbContext db, string key, bool an, CancellationToken ct)
    {
        var modul = Module.FirstOrDefault(m => m.Key == key);
        if (modul is null)
        {
            return "Unbekanntes Modul.";
        }

        if (modul.AlwaysOn && !an)
        {
            return $"„{modul.Name}“ kann nicht abgeschaltet werden.";
        }

        if (an)
        {
            var fehlend = modul.DependsOn.Where(d => !IstAktiv(d)).ToList();
            if (fehlend.Count > 0)
            {
                return $"Benötigt zuerst: {string.Join(", ", fehlend)}.";
            }
        }
        else
        {
            var abhaengig = Module.Where(m => IstAktiv(m.Key) && m.DependsOn.Contains(key)).Select(m => m.Name).ToList();
            if (abhaengig.Count > 0)
            {
                return $"Wird noch benötigt von: {string.Join(", ", abhaengig)}.";
            }
        }

        var eintrag = await db.ModulEinstellungen.FindAsync([key], ct);
        if (eintrag is null)
        {
            db.ModulEinstellungen.Add(new Core.Plattform.ModulEinstellung { Key = key, Aktiv = an });
        }
        else
        {
            eintrag.Aktiv = an;
        }

        await db.SaveChangesAsync(ct);
        aktiv[key] = an;
        return null;
    }
}

/// <summary>Antwortet mit 404, solange das Modul abgeschaltet ist.</summary>
public sealed class ModulAktivFilter(string key) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        var status = context.HttpContext.RequestServices.GetRequiredService<ModulStatus>();
        return status.IstAktiv(key) ? await next(context) : Results.NotFound();
    }
}
