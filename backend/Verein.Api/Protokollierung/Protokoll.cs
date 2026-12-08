using Microsoft.EntityFrameworkCore;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Protokollierung;

/// <summary>
/// Explizite Protokolleinträge (Anmeldung, Sicherheit, Export). Gespeichert wird mit dem nächsten <c>SaveChanges</c>
/// des Aufrufers; Zeit, Handelnder und Vorgang ergänzt der <see cref="Data.Protokollierung.ProtokollInterceptor"/>.
/// </summary>
public static class Protokoll
{
    public static ProtokollEintrag Ereignis(VereinDbContext db, ProtokollArt art, string objektTyp, Guid? objektId, string objektName, string text)
    {
        ArgumentNullException.ThrowIfNull(db);
        var p = new ProtokollEintrag { Art = art, ObjektTyp = objektTyp, ObjektId = objektId, ObjektName = objektName, Text = text };
        db.Protokoll.Add(p);
        return p;
    }

    /// <summary>Export einer Liste bzw. eines PDFs protokollieren und sofort speichern.</summary>
    public static async Task ExportAsync(VereinDbContext db, string liste, string details, CancellationToken ct)
    {
        Ereignis(db, ProtokollArt.Export, "Export", null, liste, details);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Einstellungen laden; fehlt die Zeile, gelten die Standardwerte.</summary>
    public static async Task<ProtokollEinstellung> EinstellungAsync(VereinDbContext db, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        return await db.ProtokollEinstellungen.AsNoTracking().FirstOrDefaultAsync(ct) ?? new ProtokollEinstellung();
    }
}
