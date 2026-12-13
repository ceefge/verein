using System.Globalization;
using System.Numerics;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Plattform;
using Verein.Core.Finanzen;
using Verein.Core.Mitglieder;
using Verein.Data;

namespace Verein.Api.Seed;

/// <summary>
/// Beispiele für SEPA-Lastschrift: Mitglieder, deren Beiträge in den Demodaten per Lastschrift eingegangen sind, bekommen ein aktives
/// Mandat und die Zahlungsweise Lastschrift (passend zu den Zahlungen mit Quelle Lastschrift). Dazu ein Kontowechsel (altes Mandat
/// widerrufen) und ein verfallenes Mandat. Die IBANs sind erkennbar unecht (Bankleitzahl 370 400 44 aus dem Lehrbuch-Beispiel
/// DE89 3704 0044 0532 0130 00), haben aber eine gültige Prüfsumme. Läuft auch auf bestehenden Demo-Datenbanken (eigene Prüfung).
/// </summary>
public static partial class DemoDaten
{
    /// <summary>IBAN mit gültiger Prüfsumme zu Bankleitzahl und Kontonummer (nur für Demodaten).</summary>
    internal static string DemoIban(string blz, long konto)
    {
        var bban = blz + konto.ToString("0000000000", CultureInfo.InvariantCulture);
        var rest = (int)(BigInteger.Parse(bban + "131400", CultureInfo.InvariantCulture) % 97); // „DE00“ → 13 14 00
        return $"DE{98 - rest:00}{bban}";
    }

    public static async Task SeedLastschriftAsync(IServiceProvider services, TimeZoneInfo zone, ILogger logger, CancellationToken ct)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VereinDbContext>();
        if (await db.Lastschriftmandate.AnyAsync(ct) || !await db.Zahlungen.AnyAsync(z => z.Quelle == Zahlungsquelle.Lastschrift, ct))
        {
            return;
        }

        var schutz = scope.ServiceProvider.GetRequiredService<GeheimnisSchutz>();
        var jetzt = DateTimeOffset.UtcNow;
        var heute = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(jetzt, zone).DateTime);
        var kasse = await db.Konten.Where(k => k.Email == "kasse@verein.local" || k.Email == "vorstand@verein.local")
            .OrderBy(k => k.Email).Select(k => (Guid?)k.Id).FirstOrDefaultAsync(ct);

        // Lastschrift-Zahlungen je Mitglied: erste und letzte.
        var lastschriften = await (from z in db.Zahlungen
                                   join s in db.Sollbuchungen on z.SollbuchungId equals s.Id
                                   where z.Quelle == Zahlungsquelle.Lastschrift
                                   group z by s.MitgliedId into g
                                   select new { MitgliedId = g.Key, Erste = g.Min(z => z.Datum), Letzte = g.Max(z => z.Datum) })
            .ToDictionaryAsync(x => x.MitgliedId, ct);
        var mitglieder = await db.Mitglieder.OrderBy(m => m.Mitgliedsnummer).ToListAsync(ct);
        int aktiv = 0, i = 0;
        Lastschriftmandat Mandat(Mitglied m, string referenz, DateOnly unterschrieben, long konto, string bic)
        {
            var iban = konto == 532013000 ? "DE89370400440532013000" : DemoIban("37040044", konto);
            return new Lastschriftmandat
            {
                MitgliedId = m.Id, Mandatsreferenz = referenz, Unterschrieben = unterschrieben, Kontoinhaber = m.AnzeigeName,
                IbanGeschuetzt = schutz.Schuetzen(GeheimnisSchutz.Iban, iban), IbanMaskiert = Sepa.IbanMaskieren(iban), Bic = bic,
                Art = MandatArt.Wiederkehrend, Status = MandatStatus.Aktiv, Erstellt = jetzt, ErstelltVon = kasse,
            };
        }

        foreach (var m in mitglieder)
        {
            i++;
            if (!lastschriften.TryGetValue(m.Id, out var ls))
            {
                // Ein Beispiel für ein verfallenes Mandat (36 Monate ohne Lastschrift): bleibt bei Überweisung.
                if (i % 17 == 3 && !await db.Lastschriftmandate.AnyAsync(x => x.MitgliedId == m.Id, ct))
                {
                    var alt = Mandat(m, Sepa.ReferenzVorschlag(m.Mitgliedsnummer, 1), heute.AddYears(-5), 1_000_000 + m.Mitgliedsnummer, "");
                    alt.ErsteNutzung = heute.AddYears(-5).AddMonths(2);
                    alt.LetzteNutzung = heute.AddMonths(-40);
                    db.Lastschriftmandate.Add(alt);
                }

                continue;
            }

            var unterschrieben = ls.Erste.AddDays(-21) < m.Eintritt ? m.Eintritt : ls.Erste.AddDays(-21);
            var laufend = 1;
            if (i % 9 == 0)
            {
                // Kontowechsel: altes Mandat widerrufen, neues seit einigen Monaten.
                var alt = Mandat(m, Sepa.ReferenzVorschlag(m.Mitgliedsnummer, laufend++), unterschrieben, 2_000_000 + m.Mitgliedsnummer, "COBADEFFXXX");
                alt.Status = MandatStatus.Widerrufen;
                alt.ErsteNutzung = ls.Erste;
                alt.LetzteNutzung = ls.Erste;
                alt.WiderrufenAm = ls.Erste.AddDays(30) < heute ? ls.Erste.AddDays(30) : heute;
                alt.WiderrufNotiz = "Kontowechsel – neues Mandat liegt vor.";
                db.Lastschriftmandate.Add(alt);
                unterschrieben = alt.WiderrufenAm.Value;
            }

            var neu = Mandat(m, Sepa.ReferenzVorschlag(m.Mitgliedsnummer, laufend), unterschrieben,
                aktiv == 0 ? 532013000 : 3_000_000 + m.Mitgliedsnummer, i % 3 == 0 ? "COBADEFFXXX" : "");
            neu.ErsteNutzung = ls.Erste < neu.Unterschrieben ? neu.Unterschrieben : ls.Erste;
            neu.LetzteNutzung = ls.Letzte < neu.Unterschrieben ? neu.Unterschrieben : ls.Letzte;
            db.Lastschriftmandate.Add(neu);
            await db.SaveChangesAsync(ct); // je Mitglied: alt widerrufen vor neu aktiv (eindeutiger Index)
            m.Zahlungsweise = Zahlweg.Lastschrift;
            db.Ereignisse.Add(new MitgliedEreignis
            {
                MitgliedId = m.Id, Datum = neu.Unterschrieben, Art = EreignisArt.Beitrag, ErstelltVon = kasse, Erstellt = jetzt,
                Text = $"SEPA-Lastschriftmandat {neu.Mandatsreferenz} erfasst (IBAN {neu.IbanMaskiert}). Zahlungsweise: Lastschrift.",
            });
            aktiv++;
        }

        // Unversendete Rechnungsentwürfe folgen der Zahlungsweise.
        var lastschriftMitglieder = mitglieder.Where(m => m.Zahlungsweise == Zahlweg.Lastschrift).Select(m => m.Id).ToHashSet();
        foreach (var r in await db.Rechnungen.Where(r => r.Status != RechnungStatus.Versendet).ToListAsync(ct))
        {
            if (lastschriftMitglieder.Contains(r.MitgliedId))
            {
                r.Zahlweg = Zahlweg.Lastschrift;
            }
        }

        await db.SaveChangesAsync(ct);
        LogLastschrift(logger, aktiv);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Demodaten Lastschrift: {Anzahl} aktive SEPA-Mandate.")]
    private static partial void LogLastschrift(ILogger logger, int anzahl);
}
