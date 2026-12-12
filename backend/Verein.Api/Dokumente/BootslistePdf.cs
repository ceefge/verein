using static Verein.Api.Dokumente.Pdf;

namespace Verein.Api.Dokumente;

/// <summary>Bootsliste mit Eignern und aktuellem Platz (A4 quer), sortiert nach Eigner oder Bootsname.</summary>
public static class BootslistePdf
{
    private static readonly string[] Spalten = ["Boot", "Typ / Kennzeichen", "L × B × T (m)", "Eigner", "Telefon", "E-Mail", "Platz"];

    public sealed record Eintrag(Guid Id, string Boot, string Typ, string Kennzeichen, decimal Laenge, decimal Breite, decimal Tiefgang,
        int? Mitgliedsnummer, string Eigner, string Telefon, string Email, string Plaetze, string Liegeort = "");

    public static byte[] Erzeugen(IReadOnlyList<Eintrag> boote, DateOnly stand, bool nachBoot, VereinsDaten verein)
    {
        var doc = Dokument(9);
        var s = Abschnitt(doc, quer: true, 14, kopfHoehe: 46);
        Kopf(s, $"Bootsliste – {verein.Name}", $"Stand {stand.ToString("dd.MM.yyyy", De)} · {boote.Count} Boote · sortiert nach {(nachBoot ? "Bootsname" : "Eigner")}");
        FussSeiten(s, "Nur für den internen Gebrauch · ");

        var t = Tabelle(s, Breite(s), -2.2, -1.8, 78, -2.6, -1.5, -2.8, -1.8);
        double Spalte(int i) => t.Columns[i].Width.Point - 4;
        KopfZeile(t, Spalten, Navy);
        foreach (var b in boote)
        {
            var z = Zeile(t);
            Absatz(z.Cells[0], b.Boot, halbfett: true);
            Absatz(z.Cells[1], string.Join(" · ", new[] { b.Typ, b.Kennzeichen }.Where(x => x.Length > 0)));
            Absatz(z.Cells[2], $"{b.Laenge.ToString("0.00", De)} × {b.Breite.ToString("0.00", De)} × {b.Tiefgang.ToString("0.00", De)}");
            Absatz(z.Cells[3], Umbruch(b.Mitgliedsnummer is { } nr ? $"{b.Eigner} ({nr})" : b.Eigner, 9, Spalte(3)));
            Absatz(z.Cells[4], b.Telefon);
            Absatz(z.Cells[5], Umbruch(b.Email, 9, Spalte(5)));
            Absatz(z.Cells[6], b.Plaetze.Length > 0 ? b.Plaetze : b.Liegeort.Length > 0 ? b.Liegeort : "ohne Vereinsplatz",
                farbe: b.Plaetze.Length > 0 ? Text : GrauDunkel);
        }

        return Rendern(doc);
    }
}
