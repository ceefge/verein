using System.Globalization;
using System.Security.Claims;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Auth;
using Verein.Api.Modulsystem;
using Verein.Api.Protokollierung;
using Verein.Core.Kassenbuch;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Kassenbuch;

/// <summary>
/// Kassenbuch der Barkasse (GoBD-orientiert): fortlaufend nummerierte Einnahmen und Ausgaben mit laufendem Saldo. Gebuchtes
/// bleibt unverändert – Korrekturen nur als Storno (Gegenbuchung mit Verweis auf das Original); Löschen gibt es nicht. Der
/// Kassenbestand darf nie negativ werden. Dazu Kassenzählungen (Kassensturz) mit Differenz zum Buchbestand und ein
/// CSV-Export für den Steuerberater. Sehen: <c>kassenbuch.lesen</c>, buchen: <c>kassenbuch.bearbeiten</c>. Das Modul
/// ist zunächst abgeschaltet (Verwaltung → Module).
/// </summary>
public sealed class KassenbuchModul : IVereinModul
{
    public string Key => "kassenbuch";

    public string Name => "Kassenbuch";

    public bool StandardAktiv => false;

    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    public sealed record BuchungDto(
        Guid Id, int Jahr, int Nummer, DateOnly Datum, KassenArt Art, decimal Betrag, KassenKategorie Kategorie, string Text, string BelegNr,
        decimal Saldo, Guid? StornoVonId, string? StornoVon, Guid? StorniertDurchId, string? StorniertDurch, string ErfasstVon, DateTimeOffset ErfasstAm);

    public sealed record ZaehlungDto(Guid Id, DateOnly Datum, decimal Gezaehlt, decimal Buchbestand, decimal Differenz, string Bemerkung,
        string ErfasstVon, DateTimeOffset ErfasstAm);

    /// <summary>Kassenbuch eines Zeitraums: Vortrag (Bestand davor), Buchungen mit laufendem Saldo, Summen, aktueller Bestand.</summary>
    public sealed record KassenbuchDto(
        int Jahr, int? Monat, DateOnly Von, DateOnly Bis, decimal Vortrag, decimal Einnahmen, decimal Ausgaben, decimal Endbestand, decimal Bestand,
        bool AnfangsbestandFehlt, IReadOnlyList<int> Jahre, IReadOnlyList<BuchungDto> Buchungen, IReadOnlyList<ZaehlungDto> Zaehlungen);

    public sealed record BuchungRequest(DateOnly? Datum, KassenArt Art, decimal Betrag, KassenKategorie Kategorie, string? Text, string? BelegNr);

    public sealed record StornoRequest(string? Grund);

    public sealed record ZaehlungRequest(DateOnly? Datum, decimal Gezaehlt, string? Bemerkung);

    public void MapEndpoints(RouteGroupBuilder group)
    {
        ArgumentNullException.ThrowIfNull(group);
        group.MapGet("/", (int? jahr, int? monat, VereinDbContext db, Vereinszeit zeit, CancellationToken ct) => ListeAsync(jahr, monat, db, zeit, ct))
            .RequireRecht(Rechte.KassenbuchLesen);
        group.MapGet("/export.csv", CsvAsync).RequireRecht(Rechte.KassenbuchLesen);
        group.MapPost("/buchungen", BuchenAsync).RequireRecht(Rechte.KassenbuchBearbeiten);
        group.MapPost("/buchungen/{id:guid}/storno", StornierenAsync).RequireRecht(Rechte.KassenbuchBearbeiten);
        group.MapPost("/zaehlungen", ZaehlenAsync).RequireRecht(Rechte.KassenbuchBearbeiten);
    }

    private static IResult Ungueltig(string feld, string text) => Results.ValidationProblem(new Dictionary<string, string[]> { [feld] = [text] });

    internal static string Nr(int jahr, int nummer) => $"{jahr}-{nummer:0000}";

    private static string Euro(decimal d) => d.ToString("#,##0.00 €", De);

    // ---------- Lesen ----------

    /// <summary>Zeitraum aus Jahr/Monat (Standard: laufendes Jahr) oder explizit von/bis.</summary>
    private static (DateOnly Von, DateOnly Bis) Zeitraum(int jahr, int? monat) =>
        monat is >= 1 and <= 12 ? (new DateOnly(jahr, monat.Value, 1), new DateOnly(jahr, monat.Value, 1).AddMonths(1).AddDays(-1))
            : (new DateOnly(jahr, 1, 1), new DateOnly(jahr, 12, 31));

    private static Task<decimal> BestandVorAsync(VereinDbContext db, DateOnly tag, CancellationToken ct) =>
        db.Kassenbuchungen.Where(b => b.Datum < tag).SumAsync(b => b.Art == KassenArt.Einnahme ? b.Betrag : -b.Betrag, ct);

    /// <summary>Buchungen eines Zeitraums in Saldo-Reihenfolge (Datum, dann laufende Nummer) mit laufendem Saldo ab <paramref name="vortrag"/>.</summary>
    private static async Task<List<BuchungDto>> BuchungenAsync(VereinDbContext db, DateOnly von, DateOnly bis, decimal vortrag, CancellationToken ct)
    {
        var liste = await (from b in db.Kassenbuchungen.AsNoTracking()
                           where b.Datum >= von && b.Datum <= bis
                           join k in db.Konten on b.ErfasstVon equals (Guid?)k.Id into kj
                           from k in kj.DefaultIfEmpty()
                           orderby b.Datum, b.Jahr, b.Nummer
                           select new { b, Name = k == null ? "" : k.Name }).ToListAsync(ct);
        var bezuege = liste.SelectMany(x => new[] { x.b.StornoVonId, x.b.StorniertDurchId }).OfType<Guid>().Distinct().ToList();
        var nummern = await db.Kassenbuchungen.AsNoTracking().Where(b => bezuege.Contains(b.Id))
            .Select(b => new { b.Id, b.Jahr, b.Nummer }).ToDictionaryAsync(b => b.Id, b => Nr(b.Jahr, b.Nummer), ct);
        var saldo = vortrag;
        var ergebnis = new List<BuchungDto>(liste.Count);
        foreach (var x in liste)
        {
            var b = x.b;
            saldo += b.Wirkung;
            ergebnis.Add(new BuchungDto(b.Id, b.Jahr, b.Nummer, b.Datum, b.Art, b.Betrag, b.Kategorie, b.Text, b.BelegNr, saldo,
                b.StornoVonId, b.StornoVonId is { } sv ? nummern.GetValueOrDefault(sv) : null,
                b.StorniertDurchId, b.StorniertDurchId is { } sd ? nummern.GetValueOrDefault(sd) : null, x.Name, b.ErfasstAm));
        }

        return ergebnis;
    }

    internal static async Task<IResult> ListeAsync(int? jahr, int? monat, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var j = jahr is >= 2000 and <= 2100 ? jahr.Value : zeit.Heute.Year;
        var m = monat is >= 1 and <= 12 ? monat : null;
        var (von, bis) = Zeitraum(j, m);
        var vortrag = await BestandVorAsync(db, von, ct);
        var buchungen = await BuchungenAsync(db, von, bis, vortrag, ct);
        var zaehlungen = await (from z in db.Kassenzaehlungen.AsNoTracking()
                                where z.Datum >= von && z.Datum <= bis
                                join k in db.Konten on z.ErfasstVon equals (Guid?)k.Id into kj
                                from k in kj.DefaultIfEmpty()
                                orderby z.Datum, z.ErfasstAm
                                select new ZaehlungDto(z.Id, z.Datum, z.Gezaehlt, z.Buchbestand, z.Gezaehlt - z.Buchbestand, z.Bemerkung,
                                    k == null ? "" : k.Name, z.ErfasstAm)).ToListAsync(ct);
        var bestand = await db.Kassenbuchungen.SumAsync(b => b.Art == KassenArt.Einnahme ? b.Betrag : -b.Betrag, ct);
        var jahre = await db.Kassenbuchungen.Select(b => b.Jahr).Distinct().ToListAsync(ct);
        jahre = [.. jahre.Append(zeit.Heute.Year).Append(j).Distinct().OrderDescending()];
        var anfangsbestandFehlt = !await db.Kassenbuchungen.AnyAsync(ct);
        var einnahmen = buchungen.Where(b => b.Art == KassenArt.Einnahme).Sum(b => b.Betrag);
        var ausgaben = buchungen.Where(b => b.Art == KassenArt.Ausgabe).Sum(b => b.Betrag);
        return Results.Ok(new KassenbuchDto(j, m, von, bis, vortrag, einnahmen, ausgaben, vortrag + einnahmen - ausgaben, bestand, anfangsbestandFehlt,
            jahre, buchungen, zaehlungen));
    }

    // ---------- Buchen ----------

    /// <summary>
    /// Würde der Kassenbestand mit einer neuen Buchung (am Ende des Tages <paramref name="datum"/> eingereiht) an irgendeiner
    /// Stelle negativ? Liefert den ersten betroffenen Tag oder <c>null</c>.
    /// </summary>
    private static async Task<DateOnly?> WirdNegativAsync(VereinDbContext db, DateOnly datum, decimal wirkung, CancellationToken ct)
    {
        if (wirkung >= 0)
        {
            return null;
        }

        var saldo = await BestandVorAsync(db, datum, ct);
        var danach = await db.Kassenbuchungen.AsNoTracking().Where(b => b.Datum >= datum).OrderBy(b => b.Datum).ThenBy(b => b.Jahr).ThenBy(b => b.Nummer)
            .Select(b => new { b.Datum, b.Art, b.Betrag }).ToListAsync(ct);
        saldo += danach.Where(b => b.Datum == datum).Sum(b => b.Art == KassenArt.Einnahme ? b.Betrag : -b.Betrag) + wirkung;
        if (saldo < 0)
        {
            return datum;
        }

        foreach (var b in danach.Where(b => b.Datum > datum))
        {
            saldo += b.Art == KassenArt.Einnahme ? b.Betrag : -b.Betrag;
            if (saldo < 0)
            {
                return b.Datum;
            }
        }

        return null;
    }

    /// <summary>Nächste laufende Nummer im Jahr vergeben und speichern; ist sie inzwischen vergeben (eindeutiger Index), neu ziehen.</summary>
    private static async Task NummerierenUndSpeichernAsync(VereinDbContext db, Kassenbuchung b, CancellationToken ct)
    {
        for (var versuch = 1; ; versuch++)
        {
            b.Nummer = (await db.Kassenbuchungen.Where(x => x.Jahr == b.Jahr && x.Id != b.Id).MaxAsync(x => (int?)x.Nummer, ct) ?? 0) + 1;
            try
            {
                await db.SaveChangesAsync(ct);
                return;
            }
            catch (DbUpdateException e) when (e is not DbUpdateConcurrencyException && versuch < 3)
            {
                // Vom Protokoll schon angehängte Einträge verwerfen, sie entstehen beim nächsten Versuch neu.
                foreach (var p in db.ChangeTracker.Entries<ProtokollEintrag>().Where(p => p.State == EntityState.Added).ToList())
                {
                    p.State = EntityState.Detached;
                }
            }
        }
    }

    private static async Task<IResult> BuchenAsync(BuchungRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var heute = zeit.Heute;
        var datum = req.Datum ?? heute;
        if (datum > heute)
        {
            return Ungueltig("datum", "Buchungen in der Zukunft sind nicht möglich – bitte am Tag des Geldflusses buchen.");
        }

        if (datum.Year < 2000)
        {
            return Ungueltig("datum", "Bitte ein gültiges Datum angeben.");
        }

        if (!Enum.IsDefined(req.Art) || !Enum.IsDefined(req.Kategorie))
        {
            return Ungueltig("art", "Bitte Einnahme oder Ausgabe und eine Kategorie wählen.");
        }

        if (req.Betrag <= 0 || req.Betrag > Kassenbuchung.MaxBetrag || decimal.Round(req.Betrag, 2) != req.Betrag)
        {
            return Ungueltig("betrag", "Bitte einen positiven Betrag mit höchstens zwei Nachkommastellen angeben.");
        }

        var text = req.Text?.Trim() ?? "";
        if (text.Length == 0 || text.Length > Kassenbuchung.MaxText)
        {
            return Ungueltig("text", $"Bitte den Verwendungszweck angeben (höchstens {Kassenbuchung.MaxText} Zeichen).");
        }

        var belegNr = req.BelegNr?.Trim() ?? "";
        if (belegNr.Length > Kassenbuchung.MaxBelegNr)
        {
            return Ungueltig("belegNr", $"Die Beleg-Nr. darf höchstens {Kassenbuchung.MaxBelegNr} Zeichen haben.");
        }

        if (req.Kategorie == KassenKategorie.Anfangsbestand)
        {
            if (req.Art != KassenArt.Einnahme)
            {
                return Ungueltig("kategorie", "Der Anfangsbestand ist eine Einnahme.");
            }

            if (await db.Kassenbuchungen.AnyAsync(b => b.Kategorie == KassenKategorie.Anfangsbestand && b.StorniertDurchId == null && b.StornoVonId == null, ct))
            {
                return Ungueltig("kategorie", "Es gibt schon einen Anfangsbestand. Spätere Jahre beginnen automatisch mit dem Vortrag aus dem Vorjahr.");
            }
        }

        var wirkung = req.Art == KassenArt.Einnahme ? req.Betrag : -req.Betrag;
        if (await WirdNegativAsync(db, datum, wirkung, ct) is { } tag)
        {
            return Ungueltig("betrag", $"Der Kassenbestand würde am {tag.ToString("dd.MM.yyyy", De)} negativ – eine Barkasse kann nicht ins Minus gehen. "
                + "Fehlt eine Einnahme oder der Anfangsbestand?");
        }

        var b = new Kassenbuchung
        {
            Jahr = datum.Year, Datum = datum, Art = req.Art, Betrag = req.Betrag, Kategorie = req.Kategorie, Text = text, BelegNr = belegNr,
            ErfasstVon = user.KontoId(), ErfasstAm = zeit.Jetzt,
        };
        db.Kassenbuchungen.Add(b);
        await NummerierenUndSpeichernAsync(db, b, ct);
        return Results.Ok(await EineAsync(db, b.Id, ct));
    }

    /// <summary>Eine Buchung mit ihrem Saldo (für die Antwort nach dem Buchen).</summary>
    private static async Task<BuchungDto> EineAsync(VereinDbContext db, Guid id, CancellationToken ct)
    {
        var b = await db.Kassenbuchungen.AsNoTracking().FirstAsync(x => x.Id == id, ct);
        var tag = await BuchungenAsync(db, b.Datum, b.Datum, await BestandVorAsync(db, b.Datum, ct), ct);
        return tag.First(x => x.Id == id);
    }

    private static async Task<IResult> StornierenAsync(Guid id, StornoRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit,
        CancellationToken ct)
    {
        var original = await db.Kassenbuchungen.FirstOrDefaultAsync(b => b.Id == id, ct);
        if (original is null)
        {
            return Results.NotFound();
        }

        if (original.StornoVonId is not null)
        {
            return Results.Problem("Eine Stornobuchung lässt sich nicht stornieren – bitte die Buchung neu erfassen.", statusCode: StatusCodes.Status409Conflict);
        }

        if (original.StorniertDurchId is not null)
        {
            return Results.Problem($"Buchung {Nr(original.Jahr, original.Nummer)} ist bereits storniert.", statusCode: StatusCodes.Status409Conflict);
        }

        var grund = req.Grund?.Trim() ?? "";
        if (grund.Length == 0)
        {
            return Ungueltig("grund", "Bitte den Grund für das Storno angeben.");
        }

        var heute = zeit.Heute;
        var datum = original.Datum > heute ? original.Datum : heute;
        var art = original.Art == KassenArt.Einnahme ? KassenArt.Ausgabe : KassenArt.Einnahme;
        var wirkung = art == KassenArt.Einnahme ? original.Betrag : -original.Betrag;
        if (await WirdNegativAsync(db, datum, wirkung, ct) is { } tag)
        {
            return Ungueltig("grund", $"Durch das Storno würde der Kassenbestand am {tag.ToString("dd.MM.yyyy", De)} negativ.");
        }

        var text = $"Storno Nr. {Nr(original.Jahr, original.Nummer)}: {grund}";
        var storno = new Kassenbuchung
        {
            Jahr = datum.Year, Datum = datum, Art = art, Betrag = original.Betrag, Kategorie = original.Kategorie,
            Text = text.Length > Kassenbuchung.MaxText ? text[..Kassenbuchung.MaxText] : text, BelegNr = original.BelegNr, StornoVonId = original.Id,
            ErfasstVon = user.KontoId(), ErfasstAm = zeit.Jetzt,
        };
        db.Kassenbuchungen.Add(storno);
        original.StorniertDurchId = storno.Id;
        try
        {
            await NummerierenUndSpeichernAsync(db, storno, ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Results.Problem("Die Buchung wurde gerade von jemand anderem storniert. Bitte neu laden.", statusCode: StatusCodes.Status409Conflict);
        }

        return Results.Ok(await EineAsync(db, storno.Id, ct));
    }

    // ---------- Kassenzählung ----------

    private static async Task<IResult> ZaehlenAsync(ZaehlungRequest req, ClaimsPrincipal user, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var datum = req.Datum ?? zeit.Heute;
        if (datum > zeit.Heute || datum.Year < 2000)
        {
            return Ungueltig("datum", "Bitte ein Datum bis heute angeben.");
        }

        if (req.Gezaehlt < 0 || req.Gezaehlt > Kassenbuchung.MaxBetrag || decimal.Round(req.Gezaehlt, 2) != req.Gezaehlt)
        {
            return Ungueltig("gezaehlt", "Bitte den gezählten Betrag angeben (nicht negativ, höchstens zwei Nachkommastellen).");
        }

        var bemerkung = req.Bemerkung?.Trim() ?? "";
        if (bemerkung.Length > Kassenzaehlung.MaxBemerkung)
        {
            return Ungueltig("bemerkung", $"Die Bemerkung darf höchstens {Kassenzaehlung.MaxBemerkung} Zeichen haben.");
        }

        var z = new Kassenzaehlung
        {
            Datum = datum, Gezaehlt = req.Gezaehlt, Buchbestand = await BestandVorAsync(db, datum.AddDays(1), ct), Bemerkung = bemerkung,
            ErfasstVon = user.KontoId(), ErfasstAm = zeit.Jetzt,
        };
        db.Kassenzaehlungen.Add(z);
        await db.SaveChangesAsync(ct);
        var name = await db.Konten.Where(k => k.Id == z.ErfasstVon).Select(k => k.Name).FirstOrDefaultAsync(ct) ?? "";
        return Results.Ok(new ZaehlungDto(z.Id, z.Datum, z.Gezaehlt, z.Buchbestand, z.Differenz, z.Bemerkung, name, z.ErfasstAm));
    }

    // ---------- Export ----------

    private static string Csv(string s) =>
        s.IndexOfAny([';', '"', '\n', '\r']) >= 0 ? $"\"{s.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : s;

    private static string Betrag(decimal d) => d.ToString("0.00", De);

    private static string Tag(DateOnly d) => d.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

    /// <summary>CSV (Semikolon, deutsches Zahlenformat, UTF-8 mit BOM) für Excel und den Steuerberater: Vortrag, alle Buchungen, Endbestand.</summary>
    private static async Task<IResult> CsvAsync(int? jahr, int? monat, DateOnly? von, DateOnly? bis, VereinDbContext db, Vereinszeit zeit, CancellationToken ct)
    {
        var (v, b) = Zeitraum(jahr is >= 2000 and <= 2100 ? jahr.Value : zeit.Heute.Year, monat);
        v = von ?? v;
        b = bis ?? b;
        if (b < v)
        {
            return Ungueltig("bis", "„Bis“ darf nicht vor „Von“ liegen.");
        }

        var vortrag = await BestandVorAsync(db, v, ct);
        var liste = await BuchungenAsync(db, v, b, vortrag, ct);
        var sb = new StringBuilder("Jahr;Nr.;Datum;Art;Kategorie;Verwendungszweck;Beleg-Nr.;Einnahme;Ausgabe;Saldo;Storno von;Storniert durch;Erfasst von;Erfasst am\r\n");
        sb.Append(CultureInfo.InvariantCulture, $";;{Tag(v)};;;Vortrag;;;;{Betrag(vortrag)};;;;\r\n");
        foreach (var x in liste)
        {
            sb.AppendJoin(';', [
                x.Jahr.ToString(CultureInfo.InvariantCulture), x.Nummer.ToString(CultureInfo.InvariantCulture), Tag(x.Datum),
                x.Art == KassenArt.Einnahme ? "Einnahme" : "Ausgabe", KategorieText(x.Kategorie), Csv(x.Text), Csv(x.BelegNr),
                x.Art == KassenArt.Einnahme ? Betrag(x.Betrag) : "", x.Art == KassenArt.Ausgabe ? Betrag(x.Betrag) : "", Betrag(x.Saldo),
                x.StornoVon ?? "", x.StorniertDurch ?? "", Csv(x.ErfasstVon),
                TimeZoneInfo.ConvertTime(x.ErfasstAm, zeit.Zone).ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture),
            ]).Append("\r\n");
        }

        var ende = liste.Count > 0 ? liste[^1].Saldo : vortrag;
        sb.Append(CultureInfo.InvariantCulture, $";;{Tag(b)};;;Endbestand;;;;{Betrag(ende)};;;;\r\n");
        await Protokoll.ExportAsync(db, "Kassenbuch (CSV)", $"{liste.Count} Buchungen, Zeitraum {Tag(v)} – {Tag(b)}, Endbestand {Euro(ende)}", ct);
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return Results.File(bytes, "text/csv; charset=utf-8", $"Kassenbuch-{v:yyyy-MM-dd}-bis-{b:yyyy-MM-dd}.csv");
    }

    internal static string KategorieText(KassenKategorie k) => k switch
    {
        KassenKategorie.Anfangsbestand => "Anfangsbestand",
        KassenKategorie.Getraenke => "Getränke",
        KassenKategorie.Gebuehren => "Gebühren",
        KassenKategorie.Material => "Material",
        KassenKategorie.Spenden => "Spenden",
        KassenKategorie.Bank => "Bank (Einzahlung/Abhebung)",
        _ => "Sonstiges",
    };
}
