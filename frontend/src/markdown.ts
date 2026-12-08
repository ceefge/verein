/**
 * Kleines, sicheres Markdown für Impressum und Datenschutzerklärung: Überschriften (#, ##, ###), Listen (-, *, 1.),
 * Absätze mit Zeilenumbruch, **fett**, *kursiv* und Links [Text](https://…) bzw. mailto:. Alles andere wird als Text
 * ausgegeben – vorher wird jedes HTML maskiert, eingebettetes HTML oder Skript ist also nicht möglich.
 */
function maskieren(s: string): string {
  return s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;').replace(/'/g, '&#39;');
}

function inline(s: string): string {
  let t = maskieren(s);
  t = t.replace(/\[([^\]]+)\]\(((?:https?:\/\/|mailto:)[^)\s]+)\)/g, (_, text: string, href: string) =>
    `<a href="${href}" rel="noopener noreferrer" target="_blank">${text}</a>`);
  t = t.replace(/\*\*([^*]+)\*\*/g, '<strong>$1</strong>');
  t = t.replace(/(^|[^*])\*([^*\s][^*]*)\*/g, '$1<em>$2</em>');
  return t;
}

export function markdownZuHtml(quelle: string): string {
  const zeilen = quelle.replace(/\r\n?/g, '\n').split('\n');
  const html: string[] = [];
  let absatz: string[] = [];
  let liste: { typ: 'ul' | 'ol'; punkte: string[] } | null = null;

  const absatzEnde = () => {
    if (absatz.length) html.push(`<p>${absatz.map(inline).join('<br>')}</p>`);
    absatz = [];
  };
  const listeEnde = () => {
    if (liste) html.push(`<${liste.typ}>${liste.punkte.map((p) => `<li>${inline(p)}</li>`).join('')}</${liste.typ}>`);
    liste = null;
  };

  for (const roh of zeilen) {
    const z = roh.trimEnd();
    const h = /^(#{1,3})\s+(.*)$/.exec(z);
    const ul = /^\s*[-*]\s+(.*)$/.exec(z);
    const ol = /^\s*\d+\.\s+(.*)$/.exec(z);
    if (!z.trim()) {
      absatzEnde();
      listeEnde();
    } else if (h) {
      absatzEnde();
      listeEnde();
      const n = h[1]!.length + 1;
      html.push(`<h${n}>${inline(h[2]!)}</h${n}>`);
    } else if (ul || ol) {
      absatzEnde();
      const typ = ul ? 'ul' : 'ol';
      if (liste && liste.typ !== typ) listeEnde();
      liste ??= { typ, punkte: [] };
      liste.punkte.push((ul ?? ol)![1]!);
    } else if (liste && /^\s+/.test(roh)) {
      // Eingerückte Fortsetzung eines Listenpunkts.
      liste.punkte[liste.punkte.length - 1] += ' ' + z.trim();
    } else {
      listeEnde();
      absatz.push(z.trim());
    }
  }
  absatzEnde();
  listeEnde();
  return html.join('\n');
}
