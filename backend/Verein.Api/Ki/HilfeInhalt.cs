using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Verein.Api.Ki;

public sealed record HilfeArtikel(string Id, string Titel, IReadOnlyList<string> Text, IReadOnlyList<string>? Stichworte);

public sealed record HilfeAbschnitt(string Id, string Titel, IReadOnlyList<HilfeArtikel> Artikel);

/// <summary>Ein Artikel samt Abschnitt (Abschnitt-ID = Seitenschlüssel <c>meta.seite</c>, Anker in /hilfe).</summary>
public sealed record HilfeTreffer(HilfeAbschnitt Abschnitt, HilfeArtikel Artikel);

/// <summary>
/// Die Onlinehilfe der Oberfläche (<c>frontend/src/hilfe/inhalt.ts</c>) für den Assistenten. Nicht von Hand dupliziert: der
/// Frontend-Build schreibt sie als <c>hilfe.json</c> nach <c>wwwroot</c> (Vite-Plugin in <c>vite.config.ts</c>), der Server
/// liest diese Datei und lädt sie neu, wenn ein neuer Build sie ersetzt. Fehlt sie (Backend ohne Frontend-Build), arbeitet
/// der Assistent ohne Hilfe und sagt das. Der Inhalt ist ohnehin Teil des öffentlichen Frontend-Bundles.
/// </summary>
public sealed class HilfeInhalt
{
    public const string Dateiname = "hilfe.json";

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private readonly string? pfad;
    private readonly Lock sperre = new();
    private IReadOnlyList<HilfeAbschnitt> abschnitte = [];
    private DateTime stand = DateTime.MinValue;

    public HilfeInhalt(IWebHostEnvironment env)
    {
        ArgumentNullException.ThrowIfNull(env);
        pfad = string.IsNullOrEmpty(env.WebRootPath) ? null : Path.Combine(env.WebRootPath, Dateiname);
    }

    /// <summary>Fester Inhalt (Tests).</summary>
    public HilfeInhalt(IReadOnlyList<HilfeAbschnitt> inhalt)
    {
        abschnitte = inhalt;
    }

    public IReadOnlyList<HilfeAbschnitt> Abschnitte
    {
        get
        {
            if (pfad is null)
            {
                return abschnitte;
            }

            var datei = new FileInfo(pfad);
            if (!datei.Exists)
            {
                return [];
            }

            lock (sperre)
            {
                if (datei.LastWriteTimeUtc != stand)
                {
                    using var s = datei.OpenRead();
                    abschnitte = JsonSerializer.Deserialize<List<HilfeAbschnitt>>(s, Json) ?? [];
                    stand = datei.LastWriteTimeUtc;
                }

                return abschnitte;
            }
        }
    }

    public HilfeAbschnitt? Abschnitt(string? id) => Abschnitte.FirstOrDefault(a => a.Id == id);

    public HilfeTreffer? Artikel(string? id)
    {
        foreach (var a in Abschnitte)
        {
            if (a.Id == id)
            {
                return a.Artikel.Count > 0 ? new HilfeTreffer(a, a.Artikel[0]) : null;
            }

            if (a.Artikel.FirstOrDefault(x => x.Id == id) is { } art)
            {
                return new HilfeTreffer(a, art);
            }
        }

        return null;
    }

    /// <summary>Wie die Suche der Hilfe-Seite (suche.ts): Umlaute ausgeschrieben, Titel vor Stichwort vor Text.</summary>
    public IReadOnlyList<HilfeTreffer> Suchen(string text, int anzahl)
    {
        var woerter = Begriffe(text);
        if (woerter.Count == 0)
        {
            return [];
        }

        var treffer = new List<(HilfeTreffer T, int Punkte)>();
        foreach (var a in Abschnitte)
        {
            foreach (var art in a.Artikel)
            {
                var titel = Normalisieren(a.Titel + " " + art.Titel);
                var stich = Normalisieren(string.Join(' ', art.Stichworte ?? []));
                var inhalt = Normalisieren(string.Join(' ', art.Text));
                var punkte = 0;
                foreach (var w in woerter)
                {
                    punkte += titel.Contains(w, StringComparison.Ordinal) ? 5 : 0;
                    punkte += stich.Contains(w, StringComparison.Ordinal) ? 3 : 0;
                    punkte += inhalt.Contains(w, StringComparison.Ordinal) ? 1 : 0;
                }

                if (punkte > 0)
                {
                    treffer.Add((new HilfeTreffer(a, art), punkte));
                }
            }
        }

        return [.. treffer.OrderByDescending(t => t.Punkte).Take(anzahl).Select(t => t.T)];
    }

    private static readonly HashSet<string> Fuellwoerter = new(StringComparer.Ordinal)
    {
        "ich", "du", "wie", "was", "wo", "wer", "der", "die", "das", "den", "dem", "ein", "eine", "einen", "und", "oder", "ist", "sind",
        "kann", "man", "mit", "fuer", "auf", "im", "in", "zu", "von", "es", "mir", "mich", "mein", "meine", "bitte", "gibt", "hat",
    };

    public static List<string> Begriffe(string text) =>
        [.. Normalisieren(text).Split(Trenner, StringSplitOptions.RemoveEmptyEntries).Where(t => t.Length >= 3 && !Fuellwoerter.Contains(t)).Distinct()];

    private static readonly char[] Trenner = [.. " \t\r\n.,;:!?()[]{}\"'„“‚‘/\\-–+*&%$§=<>|#".ToCharArray()];

    public static string Normalisieren(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var s = text.ToLower(CultureInfo.GetCultureInfo("de-DE")).Replace("ä", "ae", StringComparison.Ordinal).Replace("ö", "oe", StringComparison.Ordinal)
            .Replace("ü", "ue", StringComparison.Ordinal).Replace("ß", "ss", StringComparison.Ordinal).Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(s.Length);
        foreach (var c in s)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(c);
            }
        }

        return sb.ToString();
    }
}
