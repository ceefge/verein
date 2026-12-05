using Verein.Core.Mitglieder;
using Verein.Data;

namespace Verein.Api.Mitglieder;

/// <summary>
/// Schreibt Einträge in die Mitgliederhistorie. Alle Module nutzen das (Mitglieder ist immer aktiv); gespeichert
/// wird mit dem nächsten <c>SaveChanges</c> des Aufrufers, also in derselben Transaktion wie die Änderung selbst.
/// </summary>
public static class Historie
{
    public static void Eintragen(VereinDbContext db, Guid mitgliedId, DateOnly datum, EreignisArt art, string text, Guid? von, DateTimeOffset jetzt)
    {
        ArgumentNullException.ThrowIfNull(db);
        db.Ereignisse.Add(new MitgliedEreignis
        {
            MitgliedId = mitgliedId, Datum = datum, Art = art, ErstelltVon = von, Erstellt = jetzt,
            Text = text.Length > MitgliedEreignis.MaxLaenge ? text[..MitgliedEreignis.MaxLaenge] : text,
        });
    }

    public static string Euro(decimal betrag) => betrag.ToString("#,##0.00 €", System.Globalization.CultureInfo.GetCultureInfo("de-DE"));

    public static string Tag(DateOnly d) => d.ToString("dd.MM.yyyy", System.Globalization.CultureInfo.InvariantCulture);
}
