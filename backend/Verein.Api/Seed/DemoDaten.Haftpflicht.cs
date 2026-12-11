using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Verein.Core.Hafen;
using Verein.Data;

namespace Verein.Api.Seed;

/// <summary>Beispiele: Kennung/Bau der Hafenboote und Haftpflicht-Nachweise in allen Ständen (gültig, bald fällig, abgelaufen, offen, abgelehnt, fehlt).</summary>
public static partial class DemoDaten
{
    private static readonly string[] Versicherer = ["Pantaenius", "Wehring & Wolfes", "Allianz", "HDI", "Nordstern Yacht"];
    private static readonly string[] Werften = ["Hanse Yachts", "Bavaria", "Dehler", "Hallberg-Rassy", "Jeanneau", "Vindö", "Lunstroo"];

    public static async Task SeedHaftpflichtAsync(IServiceProvider services, TimeZoneInfo zone, ILogger logger, CancellationToken ct)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VereinDbContext>();
        if (await db.BootVersicherungen.AnyAsync(ct) || await db.Boote.AnyAsync(b => b.Segelnummer != "", ct))
        {
            return;
        }

        var jetzt = DateTimeOffset.UtcNow;
        var heute = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(jetzt, zone).DateTime);
        var hafenIds = await (from bl in db.Belegungen
                              join p in db.Plaetze on bl.PlatzId equals p.Id
                              join be in db.Bereiche on p.BereichId equals be.Id
                              where be.Anlage == Anlage.Hafen && bl.Von <= heute && (bl.Bis == null || bl.Bis >= heute)
                              select bl.BootId).Distinct().ToListAsync(ct);
        var boote = await db.Boote.Where(b => hafenIds.Contains(b.Id) && !b.Vereinsboot).OrderBy(b => b.Name).ToListAsync(ct);
        if (boote.Count == 0)
        {
            return;
        }

        LogHaftpflicht(logger);
        var eignerKonten = await db.Mitglieder.Where(m => m.KontoId != null).ToDictionaryAsync(m => m.Id, m => m.KontoId, ct);
        var pruefer = await db.Konten.Where(k => k.Email == "hafenwart@verein.local").Select(k => (Guid?)k.Id).FirstOrDefaultAsync(ct);
        var jahresende = new DateOnly(heute.Year, 12, 31);
        for (var i = 0; i < boote.Count; i++)
        {
            var b = boote[i];
            b.Segelnummer = $"GER {1200 + (i * 37)}";
            b.Baujahr = 1978 + (i * 7 % 46);
            b.Werft = Werften[i % Werften.Length];
            b.Masthoehe = Math.Round(b.Laenge * 1.45m, 1);
            b.GaspruefungBis = i % 3 == 0 ? null : heute.AddMonths((i % 5 * 6) - 6);
            if (i % 4 == 0)
            {
                b.Mmsi = $"2111{(10000 + (i * 431)) % 100000:00000}";
                b.Rufzeichen = $"DA{(1000 + (i * 97)) % 10000:0000}";
                b.Atis = $"92{(10000000 + (i * 7919)) % 100000000:00000000}";
            }

            var art = i % 10;
            if (art == 9)
            {
                continue; // kein Nachweis
            }

            var vers = Versicherer[i % Versicherer.Length];
            var nr = $"YH-{20240000 + (i * 1373)}";
            var hochgeladen = jetzt.AddDays(-(art == 7 ? 3 : 120 + i));
            var v = new BootVersicherung
            {
                BootId = b.Id, Versicherer = vers, Policennummer = nr, HochgeladenAm = hochgeladen,
                HochgeladenVon = b.EignerId is { } e ? eignerKonten.GetValueOrDefault(e) : null,
                Datei = MusterPolice(b.Name, vers, nr), MimeTyp = "application/pdf", Dateiname = $"Police {b.Name}.pdf",
            };
            switch (art)
            {
                case 6:
                    Verifiziert(v, new DateOnly(heute.Year, 11, 30), hochgeladen.AddDays(2));
                    break;
                case 7:
                    v.Status = VersicherungStatus.Offen;
                    v.GueltigBis = jahresende.AddYears(1);
                    break;
                case 8:
                    v.Status = VersicherungStatus.Abgelehnt;
                    v.GeprueftVon = pruefer;
                    v.GeprueftAm = hochgeladen.AddDays(1);
                    v.Bemerkung = "Police unleserlich bzw. für ein anderes Boot – bitte neu hochladen.";
                    break;
                case 5:
                    Verifiziert(v, heute.AddDays(20), hochgeladen.AddDays(2));
                    break;
                default:
                    Verifiziert(v, art % 2 == 0 ? jahresende.AddYears(1) : new DateOnly(heute.Year + 1, 3, 31), hochgeladen.AddDays(2));
                    break;
            }

            db.BootVersicherungen.Add(v);
        }

        await db.SaveChangesAsync(ct);

        void Verifiziert(BootVersicherung v, DateOnly bis, DateTimeOffset am)
        {
            v.Status = VersicherungStatus.Verifiziert;
            v.GueltigBis = bis;
            v.GeprueftVon = pruefer;
            v.GeprueftAm = am;
        }
    }

    /// <summary>Kleines einseitiges PDF als Platzhalter für die Police.</summary>
    private static byte[] MusterPolice(string boot, string versicherer, string nummer)
    {
        static string Text(string s) => s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("(", @"\(", StringComparison.Ordinal)
            .Replace(")", @"\)", StringComparison.Ordinal);
        var inhalt = $"BT /F1 18 Tf 60 760 Td (MUSTER - Yacht-Haftpflicht) Tj /F1 12 Tf 0 -30 Td ({Text(versicherer)}) Tj 0 -18 Td "
            + $"(Police {Text(nummer)}) Tj 0 -18 Td (Boot: {Text(boot)}) Tj 0 -30 Td (Beispiel aus den Demodaten.) Tj ET";
        var objekte = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
            $"<< /Length {Encoding.Latin1.GetByteCount(inhalt)} >>\nstream\n{inhalt}\nendstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
        };
        var sb = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objekte.Length; i++)
        {
            offsets.Add(Encoding.Latin1.GetByteCount(sb.ToString()));
            sb.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objekte[i]}\nendobj\n");
        }

        var xref = Encoding.Latin1.GetByteCount(sb.ToString());
        sb.Append(CultureInfo.InvariantCulture, $"xref\n0 {objekte.Length + 1}\n0000000000 65535 f \n");
        foreach (var o in offsets)
        {
            sb.Append(CultureInfo.InvariantCulture, $"{o:0000000000} 00000 n \n");
        }

        sb.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objekte.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(sb.ToString());
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Demodaten: Bootskennungen und Haftpflicht-Nachweise.")]
    private static partial void LogHaftpflicht(ILogger logger);
}
