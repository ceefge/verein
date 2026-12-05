/** Ein Hilfe-Artikel: Titel, Absätze und zusätzliche Suchbegriffe (Synonyme). */
export interface HilfeArtikel {
  id: string;
  titel: string;
  text: string[];
  stichworte?: string[];
}

/** Hilfe zu einem Menüpunkt; `id` ist der Seitenschlüssel aus der Route (meta.seite). */
export interface HilfeAbschnitt {
  id: string;
  titel: string;
  artikel: HilfeArtikel[];
}

/** Kleinbuchstaben, Umlaute und ß ausschreiben, Akzente entfernen. */
export function normalisieren(text: string): string {
  return text.toLowerCase().replace(/ä/g, 'ae').replace(/ö/g, 'oe').replace(/ü/g, 'ue').replace(/ß/g, 'ss')
    .normalize('NFD').replace(/[̀-ͯ]/g, '');
}

export function begriffe(suche: string): string[] {
  return normalisieren(suche).split(/[^a-z0-9]+/).filter((t) => t.length >= 2);
}

/** Artikel, die alle Suchwörter enthalten, nach Treffergüte (Titel > Stichwort > Text). Leere Suche = alles. */
export function hilfeSuchen(abschnitte: HilfeAbschnitt[], suche: string): HilfeAbschnitt[] {
  const ts = begriffe(suche);
  if (ts.length === 0) return abschnitte;
  return abschnitte.map((s) => ({
    ...s,
    artikel: s.artikel
      .map((a) => {
        const titel = normalisieren(`${s.titel} ${a.titel}`);
        const stich = normalisieren((a.stichworte ?? []).join(' '));
        const text = normalisieren(a.text.join(' '));
        let punkte = 0;
        for (const t of ts) {
          const p = (titel.includes(t) ? 5 : 0) + (stich.includes(t) ? 3 : 0) + (text.includes(t) ? 1 : 0);
          if (p === 0) return null;
          punkte += p;
        }
        return { a, punkte };
      })
      .filter((x): x is { a: HilfeArtikel; punkte: number } => x !== null)
      .sort((x, y) => y.punkte - x.punkte)
      .map((x) => x.a),
  })).filter((s) => s.artikel.length > 0);
}

/** Text in Stücke zerlegen, damit Treffer ohne v-html markiert werden können. */
export function markieren(text: string, suche: string): { text: string; treffer: boolean }[] {
  const ts = begriffe(suche);
  if (ts.length === 0) return [{ text, treffer: false }];
  let norm = '';
  const pos: number[] = [];
  for (let i = 0; i < text.length; i++) {
    const n = normalisieren(text.charAt(i));
    norm += n;
    for (let k = 0; k < n.length; k++) pos.push(i);
  }
  const mark = new Array<boolean>(text.length).fill(false);
  for (const t of ts) {
    for (let von = 0; ;) {
      const i = norm.indexOf(t, von);
      if (i < 0) break;
      for (let k = i; k < i + t.length; k++) mark[pos[k] ?? 0] = true;
      von = i + t.length;
    }
  }
  const teile: { text: string; treffer: boolean }[] = [];
  for (let i = 0; i < text.length; i++) {
    const letzter = teile[teile.length - 1];
    const m = mark[i] ?? false;
    if (letzter && letzter.treffer === m) letzter.text += text.charAt(i);
    else teile.push({ text: text.charAt(i), treffer: m });
  }
  return teile;
}
