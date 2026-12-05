using Microsoft.EntityFrameworkCore;
using Verein.Api.Mitglieder;
using Verein.Api.Modulsystem;
using Verein.Core.Finanzen;
using Verein.Core.Mitglieder;
using Verein.Data;

namespace Verein.Api.Beitraege;

/// <summary>
/// Beitragslauf für ein Jahr (vereinfacht gegenüber Architektur 5.2: ohne Entwurf/Festschreiben als eigene
/// Entität). Erzeugt je aktivem Mitglied den Jahresbeitrag der Beitragsgruppe und holt Zusatzbeträge aus den
/// Quellen aktiver Module. Was schon erzeugt (oder storniert) wurde, wird übersprungen – der Lauf ist wiederholbar.
/// </summary>
public sealed class BeitragsLauf(IEnumerable<IZusatzbetragQuelle> quellen, ModulStatus status)
{
    public sealed record Position(Guid MitgliedId, Herkunft Herkunft, Guid? HerkunftId, string Zweck, decimal Betrag);

    public sealed record Summe(Herkunft Herkunft, int Anzahl, decimal Betrag);

    public sealed record Ergebnis(int Jahr, int Anzahl, decimal Betrag, int Uebersprungen, IReadOnlyList<Summe> JeHerkunft);

    public async Task<Ergebnis> AusfuehrenAsync(VereinDbContext db, int jahr, bool speichern, Guid? von, DateTimeOffset jetzt, DateOnly heute, CancellationToken ct,
        Guid? nurMitglied = null)
    {
        ArgumentNullException.ThrowIfNull(db);
        var anfang = new DateOnly(jahr, 1, 1);
        var ende = new DateOnly(jahr, 12, 31);

        var beitraege = await db.Mitglieder.AsNoTracking()
            .Where(m => m.Eintritt <= ende && (m.Austritt == null || m.Austritt >= anfang) && m.BeitragsgruppeId != null)
            .Where(m => nurMitglied == null || m.Id == nurMitglied)
            .Join(db.Beitragsgruppen, m => m.BeitragsgruppeId, g => g.Id, (m, g) => new { m.Id, g.Name, g.Jahresbeitrag })
            .Where(x => x.Jahresbeitrag > 0)
            .ToListAsync(ct);
        var positionen = beitraege.Select(b => new Position(b.Id, Herkunft.Beitrag, null, $"Mitgliedsbeitrag {jahr} ({b.Name})", b.Jahresbeitrag)).ToList();

        foreach (var q in quellen.Where(q => status.IstAktiv(q.ModulKey)))
        {
            positionen.AddRange((await q.BetraegeAsync(db, jahr, ct))
                .Where(z => z.Betrag > 0)
                .Select(z => new Position(z.MitgliedId, z.Herkunft, z.HerkunftId, z.Zweck, z.Betrag)));
        }

        if (nurMitglied is { } nm)
        {
            positionen.RemoveAll(p => p.MitgliedId != nm);
        }

        // Schon erzeugt? Beitrag je Mitglied und Jahr, alles andere je Herkunft-Bezug und Jahr. Stornierte zählen mit:
        // ein Storno ist eine bewusste Entscheidung; soll doch wieder gefordert werden, wird von Hand angelegt.
        var vorhanden = (await db.Sollbuchungen.AsNoTracking().Where(s => s.Jahr == jahr && (nurMitglied == null || s.MitgliedId == nurMitglied))
                .Select(s => new { s.MitgliedId, s.Herkunft, s.HerkunftId }).ToListAsync(ct))
            .Select(s => (s.MitgliedId, s.Herkunft, s.HerkunftId)).ToHashSet();
        var neu = positionen.Where(p => !vorhanden.Contains((p.MitgliedId, p.Herkunft, p.HerkunftId))).ToList();

        if (speichern && neu.Count > 0)
        {
            var faellig = new DateOnly(jahr, 3, 31);
            foreach (var p in neu)
            {
                db.Sollbuchungen.Add(new Sollbuchung
                {
                    MitgliedId = p.MitgliedId, Jahr = jahr, Herkunft = p.Herkunft, HerkunftId = p.HerkunftId, Zweck = p.Zweck,
                    Betrag = p.Betrag, Faellig = faellig,
                });
                Historie.Eintragen(db, p.MitgliedId, faellig < heute ? faellig : heute,
                    EreignisArt.Beitrag, $"Forderung: {p.Zweck} – {Historie.Euro(p.Betrag)}.", von, jetzt);
            }
        }

        return new Ergebnis(jahr, neu.Count, neu.Sum(p => p.Betrag), positionen.Count - neu.Count,
            neu.GroupBy(p => p.Herkunft).Select(g => new Summe(g.Key, g.Count(), g.Sum(p => p.Betrag))).OrderBy(s => s.Herkunft).ToList());
    }
}
