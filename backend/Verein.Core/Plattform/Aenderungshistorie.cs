using System.Globalization;

namespace Verein.Core.Plattform;

/// <summary>Ein Commit mit Betreff und Beschreibungspunkten.</summary>
public sealed record Aenderung(string Betreff, IReadOnlyList<string> Punkte);

/// <summary>
/// Ein Eintrag der Änderungshistorie: ein zusammengeführter Pull Request bzw. ein direkter Commit. <see cref="Punkte"/> sind
/// die Beschreibungspunkte, wenn der Eintrag nur aus einem Commit mit gleichem Titel besteht.
/// </summary>
public sealed record AenderungsEintrag(string Hash, DateTimeOffset Datum, int? PullRequest, string Titel, IReadOnlyList<string> Punkte,
    IReadOnlyList<Aenderung> Aenderungen);

public sealed record Aenderungshistorie(string? Erzeugt, IReadOnlyList<AenderungsEintrag> Eintraege)
{
    public const string Dateiname = "changelog.txt";

    /// <summary>Datei aus <c>tools/changelog.sh</c> lesen; fehlt sie, ist die Historie leer.</summary>
    public static Aenderungshistorie Laden(string pfad) =>
        File.Exists(pfad) ? Lesen(File.ReadAllLines(pfad)) : new Aenderungshistorie(null, []);

    private sealed class Bau(string hash, DateTimeOffset datum, int? pr)
    {
        public string Titel = string.Empty;
        public readonly List<string> Punkte = [];
        public readonly List<(string Betreff, List<string> Punkte)> Commits = [];
        public bool LetzterIstPunkt;

        public List<string> AktuellePunkte => Commits.Count > 0 ? Commits[^1].Punkte : Punkte;

        public AenderungsEintrag Fertig()
        {
            var punkte = Punkte.ToList();
            var commits = Commits.Select(c => new Aenderung(c.Betreff, c.Punkte)).ToList();
            // Ein einzelner Commit mit dem Titel des Eintrags: seine Beschreibung gehört direkt zum Eintrag.
            if (commits.Count == 1 && commits[0].Betreff == Titel)
            {
                punkte.AddRange(commits[0].Punkte);
                commits.Clear();
            }

            return new AenderungsEintrag(hash, datum, pr, Titel, punkte, commits);
        }
    }

    /// <summary>
    /// Format: <c>@@ &lt;hash&gt; &lt;ISO-Datum&gt; [&lt;PR&gt;]</c>, <c>T &lt;Titel&gt;</c>, <c>- &lt;Commit-Betreff&gt;</c>,
    /// <c>&gt; &lt;Beschreibungszeile&gt;</c>; erste Zeile <c># Erzeugt …</c>.
    /// </summary>
    public static Aenderungshistorie Lesen(IEnumerable<string> zeilen)
    {
        string? erzeugt = null;
        var eintraege = new List<AenderungsEintrag>();
        Bau? aktuell = null;

        foreach (var roh in zeilen)
        {
            var zeile = roh.TrimEnd();
            if (zeile.StartsWith("# Erzeugt ", StringComparison.Ordinal))
            {
                erzeugt = zeile["# Erzeugt ".Length..];
            }
            else if (zeile.StartsWith("@@ ", StringComparison.Ordinal))
            {
                if (aktuell is not null)
                {
                    eintraege.Add(aktuell.Fertig());
                }

                aktuell = null;
                var teile = zeile[3..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (teile.Length >= 2 && DateTimeOffset.TryParse(teile[1], CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                {
                    aktuell = new Bau(teile[0], d, teile.Length >= 3 && int.TryParse(teile[2], CultureInfo.InvariantCulture, out var n) ? n : null);
                }
            }
            else if (aktuell is null)
            {
                continue;
            }
            else if (zeile.StartsWith("T ", StringComparison.Ordinal))
            {
                aktuell.Titel = zeile[2..].Trim();
            }
            else if (zeile.StartsWith("- ", StringComparison.Ordinal))
            {
                aktuell.Commits.Add((zeile[2..].Trim(), []));
                aktuell.LetzterIstPunkt = false;
            }
            else if (zeile.StartsWith('>'))
            {
                Punkt(aktuell, zeile.Length > 2 ? zeile[2..] : string.Empty);
            }
        }

        if (aktuell is not null)
        {
            eintraege.Add(aktuell.Fertig());
        }

        return new Aenderungshistorie(erzeugt, eintraege);
    }

    /// <summary>
    /// Beschreibungszeile übernehmen: „- “ bzw. „* “ beginnt einen neuen Punkt, eingerückte Zeilen setzen den vorigen fort,
    /// Absätze ohne Aufzählung werden zu einem Punkt zusammengefasst.
    /// </summary>
    private static void Punkt(Bau b, string text)
    {
        var liste = b.AktuellePunkte;
        var t = text.Trim();
        if (t.Length == 0)
        {
            return;
        }

        if (t.StartsWith("- ", StringComparison.Ordinal) || t.StartsWith("* ", StringComparison.Ordinal))
        {
            liste.Add(t[2..].Trim());
            b.LetzterIstPunkt = true;
        }
        else if (liste.Count > 0 && (char.IsWhiteSpace(text[0]) || !b.LetzterIstPunkt))
        {
            liste[^1] = liste[^1] + " " + t;
        }
        else
        {
            liste.Add(t);
            b.LetzterIstPunkt = false;
        }
    }
}
