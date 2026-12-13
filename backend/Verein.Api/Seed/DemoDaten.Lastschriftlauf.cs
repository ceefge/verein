using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Verein.Api.Beitraege;
using Verein.Core.Finanzen;
using Verein.Core.Mitglieder;
using Verein.Data;

namespace Verein.Api.Seed;

/// <summary>
/// Beispiel für einen Lastschriftlauf: drei Beitragsrechnungen des Vorjahres an Mitglieder mit aktivem Mandat (aus den per Lastschrift
/// bezahlten Beiträgen), ein gebuchter Lauf mit diesen Lastschriften – und eine davon kam als Rücklastschrift (AM04, Deckung unzureichend)
/// mit 3,50 € Bankgebühr zurück, ist also wieder offen. Klein gehalten; läuft auch auf bestehenden Demo-Datenbanken (eigene Prüfung).
/// </summary>
public static partial class DemoDaten
{
    public static async Task SeedLastschriftlaufAsync(IServiceProvider services, TimeZoneInfo zone, ILogger logger, CancellationToken ct)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VereinDbContext>();
        if (await db.Lastschrifteinzuege.AnyAsync(ct))
        {
            return;
        }

        var jetzt = DateTimeOffset.UtcNow;
        var heute = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(jetzt, zone).DateTime);
        var vorjahr = heute.Year - 1;
        var kasse = await db.Konten.Where(k => k.Email == "kasse@verein.local" || k.Email == "vorstand@verein.local")
            .OrderBy(k => k.Email).Select(k => (Guid?)k.Id).FirstOrDefaultAsync(ct);

        // Vollständig per Lastschrift bezahlte Beiträge des Vorjahres ohne Rechnung, Mitglied mit aktivem Mandat.
        var kandidaten = await (from s in db.Sollbuchungen.Include(x => x.Zahlungen)
                                join md in db.Lastschriftmandate on s.MitgliedId equals md.MitgliedId
                                where s.Jahr == vorjahr && s.Herkunft == Herkunft.Beitrag && !s.Storniert && s.RechnungId == null
                                    && md.Status == MandatStatus.Aktiv && md.Art == MandatArt.Wiederkehrend
                                    && s.Zahlungen.Count == 1 && s.Zahlungen.All(z => z.Quelle == Zahlungsquelle.Lastschrift && z.Betrag == s.Betrag)
                                orderby s.MitgliedId
                                select new { Soll = s, Mandat = md })
            .Take(3).ToListAsync(ct);
        if (kandidaten.Count < 2)
        {
            return;
        }

        var verein = await Bankverbindung.VereinsDatenAsync(db, scope.ServiceProvider.GetRequiredService<IOptions<AppOptions>>().Value, ct);
        var gebucht = kandidaten.Max(k => k.Soll.Zahlungen[0].Datum);
        var datum = kandidaten.Min(k => k.Soll.Zahlungen[0].Datum).AddDays(-14);
        var nk = await db.Nummernkreise.FirstOrDefaultAsync(n => n.Jahr == datum.Year, ct);
        if (nk is null)
        {
            nk = new Nummernkreis { Jahr = datum.Year };
            db.Nummernkreise.Add(nk);
        }

        var lauf = new Lastschrifteinzug
        {
            MsgId = $"LS-{datum.AddDays(1):yyyyMMdd}-090000", Dateiname = $"SEPA-Lastschriften-LS-{datum.AddDays(1):yyyyMMdd}-090000.xml",
            Erstellt = new DateTimeOffset(datum.AddDays(1).ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero), ErstelltVon = kasse, Bis = gebucht,
            Status = EinzugStatus.Gebucht, GebuchtAm = gebucht, GebuchtVon = kasse, UebergebenVon = kasse,
            UebergebenAm = new DateTimeOffset(datum.AddDays(1).ToDateTime(new TimeOnly(9, 30)), TimeSpan.Zero),
            GlaeubigerName = Sepa.Transliterieren(verein.Glaeubiger, SepaXml.MaxName), GlaeubigerIban = Sepa.Normalisieren(verein.Iban),
            GlaeubigerBic = Sepa.Normalisieren(verein.Bic), GlaeubigerId = Sepa.Normalisieren(verein.GlaeubigerId),
        };

        foreach (var k in kandidaten)
        {
            var m = await db.Mitglieder.FirstAsync(x => x.Id == k.Soll.MitgliedId, ct);
            var zahlung = k.Soll.Zahlungen[0];
            var nummer = $"{datum.Year}-{++nk.Letzte:00000}";
            var inhalt = new RechnungInhalt(nummer, datum, zahlung.Datum, m.Mitgliedsnummer, m.AnzeigeName, m.Strasse, $"{m.Plz} {m.Ort}".Trim(), m.Email,
                [new RechnungPosition(k.Soll.Zweck, k.Soll.Herkunft, k.Soll.Betrag, 0)], RechnungArt.Beitrag, Zahlweg.Lastschrift,
                new LastschriftAngaben(k.Mandat.Mandatsreferenz, k.Mandat.Unterschrieben, k.Mandat.IbanMaskiert, lauf.GlaeubigerId, k.Mandat.Kontoinhaber));
            var r = new Rechnung
            {
                Nummer = nummer, Jahr = vorjahr, Art = RechnungArt.Beitrag, MitgliedId = m.Id, Status = RechnungStatus.Versendet, Erstellt = lauf.Erstellt,
                ErstelltVon = kasse, Datum = datum, Faellig = zahlung.Datum, Versandweg = Versandweg.Mail, VersendetAm = lauf.Erstellt.AddDays(-1),
                Betrag = k.Soll.Betrag, Inhalt = JsonSerializer.Serialize(inhalt), Zahlweg = Zahlweg.Lastschrift, MandatId = k.Mandat.Id,
            };
            db.Rechnungen.Add(r);
            k.Soll.RechnungId = r.Id;
            var p = new EinzugPosten
            {
                EinzugId = lauf.Id, RechnungId = r.Id, MitgliedId = m.Id, MandatId = k.Mandat.Id, Mandatsreferenz = k.Mandat.Mandatsreferenz,
                MandatUnterschrieben = k.Mandat.Unterschrieben, Kontoinhaber = k.Mandat.Kontoinhaber, Bic = k.Mandat.Bic, Betrag = k.Soll.Betrag,
                Sequenz = k.Mandat.ErsterEinzug is null ? SequenzTyp.FRST : SequenzTyp.RCUR, Einzugsdatum = zahlung.Datum, EndToEndId = nummer,
                Verwendungszweck = Lastschrifteinzuege.Verwendungszweck(nummer, m.Mitgliedsnummer, inhalt, vorjahr), Status = PostenStatus.Gebucht, GebuchtAm = zahlung.Datum,
            };
            lauf.Posten.Add(p);
            zahlung.EinzugPostenId = p.Id;
            zahlung.Bemerkung = $"SEPA-Lastschrift {lauf.MsgId} ({p.Sequenz})";
            k.Mandat.ErsterEinzug ??= zahlung.Datum;
        }

        lauf.Anzahl = lauf.Posten.Count;
        lauf.Summe = lauf.Posten.Sum(p => p.Betrag);
        lauf.Einzugsdatum = lauf.Posten.Min(p => p.Einzugsdatum);
        db.Lastschrifteinzuege.Add(lauf);

        // Die letzte Lastschrift kam zurück: Deckung unzureichend, Bankgebühr weiterberechnet – Rechnung wieder offen (Mahnwesen).
        var zurueck = lauf.Posten[^1];
        var rueckgabe = zurueck.Einzugsdatum.AddDays(3);
        var soll = kandidaten[^1].Soll;
        db.Zahlungen.Add(new Zahlung
        {
            SollbuchungId = soll.Id, Betrag = -zurueck.Betrag, Datum = rueckgabe, Quelle = Zahlungsquelle.Lastschrift, EinzugPostenId = zurueck.Id,
            ErfasstVon = kasse, Bemerkung = $"Rücklastschrift AM04 (Deckung unzureichend) – Lauf {lauf.MsgId}",
        });
        var gebuehr = new Sollbuchung
        {
            MitgliedId = zurueck.MitgliedId, Jahr = rueckgabe.Year, Herkunft = Herkunft.Ruecklastschrift, HerkunftId = zurueck.Id,
            Zweck = $"Rücklastschriftgebühr zu Rechnung {zurueck.EndToEndId}", Betrag = 3.50m, Faellig = rueckgabe.AddDays(14),
        };
        db.Sollbuchungen.Add(gebuehr);
        zurueck.Status = PostenStatus.Zurueckgegeben;
        zurueck.RueckgabeAm = rueckgabe;
        zurueck.RueckgabeGrund = "AM04";
        zurueck.RueckgabeGebuehr = 3.50m;
        zurueck.GebuehrSollId = gebuehr.Id;
        db.Ereignisse.Add(new MitgliedEreignis
        {
            MitgliedId = zurueck.MitgliedId, Datum = rueckgabe, Art = EreignisArt.Zahlung, ErstelltVon = kasse, Erstellt = jetzt,
            Text = $"Rücklastschrift zu Rechnung {zurueck.EndToEndId}: {Verein.Api.Mitglieder.Historie.Euro(zurueck.Betrag)} zurückgebucht, Grund AM04 (Deckung unzureichend). "
                + "Gebühr 3,50 € als Forderung angelegt.",
        });

        await db.SaveChangesAsync(ct);
        LogLastschriftlauf(logger, lauf.Anzahl);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Demodaten Lastschriftlauf: {Anzahl} Lastschriften, davon eine Rücklastschrift.")]
    private static partial void LogLastschriftlauf(ILogger logger, int anzahl);
}
