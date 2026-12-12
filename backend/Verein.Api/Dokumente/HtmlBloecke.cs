using System.Text;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace Verein.Api.Dokumente;

/// <summary>
/// Zerlegt das (serverseitig bereinigte) HTML einer Bootsbeschreibung in einfache Blöcke für das PDF (MigraDoc): Überschriften, Absätze,
/// Listenpunkte, Zitate, Bilder, Linien – mit fett/kursiv/unterstrichen/durchgestrichen und Links.
/// </summary>
public static class HtmlBloecke
{
    public enum Art { Ueberschrift2, Ueberschrift3, Ueberschrift4, Absatz, Listenpunkt, Zitat, Bild, Linie }

    public sealed record Lauf(string Text, bool Fett, bool Kursiv, bool Unterstrichen, bool Durchgestrichen, string? Link);

    public sealed record Block(Art Art, IReadOnlyList<Lauf> Laeufe, int Ebene = 0, string? Marke = null, byte[]? Bild = null);

    private readonly record struct Stil(bool Fett, bool Kursiv, bool Unterstrichen, bool Durchgestrichen, string? Link);

    private sealed class Kontext(Art art, int ebene, string? marke)
    {
        public Art Art { get; } = art;

        public int Ebene { get; } = ebene;

        /// <summary>Listenzeichen; nur der erste Block eines Listenpunkts trägt es.</summary>
        public string? Marke { get; set; } = marke;
    }

    public static IReadOnlyList<Block> Lesen(string html, Func<Guid, byte[]?> bild)
    {
        ArgumentNullException.ThrowIfNull(bild);
        var doc = new HtmlParser().ParseDocument($"<!DOCTYPE html><html><body>{html}</body></html>");
        var leser = new Leser(bild);
        var k = new Kontext(Art.Absatz, 0, null);
        leser.Kinder(doc.Body!, k, default);
        leser.Abschliessen(k);
        return leser.Aus;
    }

    private sealed class Leser(Func<Guid, byte[]?> bild)
    {
        public List<Block> Aus { get; } = [];

        private List<Lauf> aktuell = [];

        public void Abschliessen(Kontext k)
        {
            // Leerraum zusammenfassen, Ränder kürzen.
            var laeufe = new List<Lauf>();
            foreach (var l in aktuell)
            {
                var t = Zusammenfassen(l.Text);
                if (laeufe.Count == 0 || laeufe[^1].Text.EndsWith(' ') || laeufe[^1].Text.EndsWith('\n'))
                {
                    t = t.TrimStart(' ');
                }

                if (t.Length > 0)
                {
                    laeufe.Add(l with { Text = t });
                }
            }

            aktuell = [];
            if (laeufe.Count > 0)
            {
                laeufe[^1] = laeufe[^1] with { Text = laeufe[^1].Text.TrimEnd(' ', '\n') };
            }

            if (laeufe.Exists(l => l.Text.Length > 0))
            {
                Aus.Add(new Block(k.Art, laeufe, k.Ebene, k.Marke));
                k.Marke = null;
            }
        }

        private static string Zusammenfassen(string s)
        {
            var sb = new StringBuilder(s.Length);
            foreach (var c in s)
            {
                var leer = char.IsWhiteSpace(c);
                if (leer && sb.Length > 0 && sb[^1] == ' ')
                {
                    continue;
                }

                sb.Append(leer ? ' ' : c);
            }

            return sb.ToString().Replace('\u0002', '\n');
        }

        public void Kinder(INode eltern, Kontext k, Stil s)
        {
            foreach (var n in eltern.ChildNodes)
            {
                if (n is IText text)
                {
                    aktuell.Add(new Lauf(text.Data, s.Fett, s.Kursiv, s.Unterstrichen, s.Durchgestrichen, s.Link));
                    continue;
                }

                if (n is not IElement el)
                {
                    continue;
                }

                switch (el.LocalName)
                {
                    case "b" or "strong":
                        Kinder(el, k, s with { Fett = true });
                        break;
                    case "i" or "em":
                        Kinder(el, k, s with { Kursiv = true });
                        break;
                    case "u":
                        Kinder(el, k, s with { Unterstrichen = true });
                        break;
                    case "s":
                        Kinder(el, k, s with { Durchgestrichen = true });
                        break;
                    case "a":
                        Kinder(el, k, s with { Link = el.GetAttribute("href") });
                        break;
                    case "br":
                        // Zeilenumbruch: Platzhalter, damit das Zusammenfassen ihn nicht schluckt.
                        aktuell.Add(new Lauf("\u0002", false, false, false, false, null));
                        break;
                    case "h2" or "h3" or "h4":
                        Abschliessen(k);
                        var h = new Kontext(el.LocalName switch { "h2" => Art.Ueberschrift2, "h3" => Art.Ueberschrift3, _ => Art.Ueberschrift4 }, k.Ebene, null);
                        Kinder(el, h, s);
                        Abschliessen(h);
                        break;
                    case "blockquote":
                        Abschliessen(k);
                        var z = new Kontext(Art.Zitat, k.Ebene, null);
                        Kinder(el, z, s);
                        Abschliessen(z);
                        break;
                    case "ul" or "ol":
                        Abschliessen(k);
                        var nr = 0;
                        foreach (var li in el.Children.Where(c => c.LocalName == "li"))
                        {
                            nr++;
                            var lk = new Kontext(Art.Listenpunkt, k.Ebene + 1, el.LocalName == "ol" ? $"{nr}." : "•");
                            Kinder(li, lk, s);
                            Abschliessen(lk);
                        }

                        break;
                    case "img":
                        Abschliessen(k);
                        if (Guid.TryParse(el.GetAttribute("data-datei") ?? "", out var id) && bild(id) is { } daten)
                        {
                            Aus.Add(new Block(Art.Bild, [], k.Ebene, null, daten));
                        }

                        break;
                    case "hr":
                        Abschliessen(k);
                        Aus.Add(new Block(Art.Linie, []));
                        break;
                    case "p" or "div" or "li":
                        Abschliessen(k);
                        Kinder(el, k, s);
                        Abschliessen(k);
                        break;
                    default:
                        Kinder(el, k, s);
                        break;
                }
            }
        }
    }
}
