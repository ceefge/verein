/** Schleusen: Betriebszeiten aus OpenStreetMap (opening_hours) lesbar auf Deutsch. */

const TAGE: Record<string, string> = { Mo: 'Mo', Tu: 'Di', We: 'Mi', Th: 'Do', Fr: 'Fr', Sa: 'Sa', Su: 'So', PH: 'Feiertag' };
const MONATE: Record<string, string> = {
  Jan: 'Jan', Feb: 'Feb', Mar: 'Mär', Apr: 'Apr', May: 'Mai', Jun: 'Jun', Jul: 'Jul', Aug: 'Aug', Sep: 'Sep', Oct: 'Okt', Nov: 'Nov', Dec: 'Dez',
};

/** „Mo-Sa 06:00-22:00; Su 06:00-14:00“ → Zeilen „Mo–Sa 06:00–22:00“, „So 06:00–14:00“; „24/7“ → „rund um die Uhr“. */
export function zeitenZeilen(oh: string | null | undefined): string[] {
  if (!oh?.trim()) return [];
  if (oh.trim() === '24/7') return ['rund um die Uhr'];
  return oh.split(/;\s*/).filter(Boolean).map((teil) => teil
    .replace(/\b(Mo|Tu|We|Th|Fr|Sa|Su|PH)\b/g, (t) => TAGE[t] ?? t)
    .replace(/\b(Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec)\b/g, (m) => MONATE[m] ?? m)
    .replace(/\boff\b/g, 'geschlossen')
    .replace(/24\/7/g, 'rund um die Uhr')
    .replace(/(\d|[A-Za-zä])-(\d|[A-Za-zä])/g, '$1–$2')
    .trim());
}

/** Telefonnummer für tel:-Links (nur Ziffern und führendes +). */
export function telLink(nr: string) {
  return `tel:${nr.replace(/[^\d+]/g, '')}`;
}
