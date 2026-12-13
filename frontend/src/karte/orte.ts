import type { OrtKategorie } from '@/api/types';

/** Markierte Orte der Karte: Kategorien und Farbe der Raute nach der Bewertung im Schnitt. */

export const KATEGORIEN: { wert: OrtKategorie; text: string }[] = [
  { wert: 'Hafen', text: 'Hafen' },
  { wert: 'Marina', text: 'Marina' },
  { wert: 'Ankerplatz', text: 'Ankerplatz' },
  { wert: 'StrandBucht', text: 'Strand & Bucht' },
  { wert: 'Gaststaette', text: 'Gaststätte' },
];

export function kategorieText(k: OrtKategorie): string {
  return KATEGORIEN.find((x) => x.wert === k)?.text ?? k;
}

/** Farbe je gerundetem Schnitt: 5 grün, 4 hellgrün, 3 gelb, 2 orange, 1 rot, 0 schwarz; ohne Bewertung grau. */
export const RAUTEN_FARBEN: { sterne: number; farbe: string; text: string }[] = [
  { sterne: 5, farbe: '#1e8e3e', text: '5 ★' },
  { sterne: 4, farbe: '#8bc34a', text: '4 ★' },
  { sterne: 3, farbe: '#fdd835', text: '3 ★' },
  { sterne: 2, farbe: '#fb8c00', text: '2 ★' },
  { sterne: 1, farbe: '#e53935', text: '1 ★' },
  { sterne: 0, farbe: '#000000', text: '0 ★' },
];
export const OHNE_BEWERTUNG = '#9e9e9e';

export function rautenFarbe(schnitt: number | null): string {
  if (schnitt === null) return OHNE_BEWERTUNG;
  const s = Math.max(0, Math.min(5, Math.round(schnitt)));
  return RAUTEN_FARBEN.find((f) => f.sterne === s)!.farbe;
}

/** „4,3 ★ (5)“ bzw. „noch keine Bewertung“. */
export function schnittText(schnitt: number | null, anzahl: number): string {
  if (schnitt === null) return 'noch keine Bewertung';
  return `${schnitt.toLocaleString('de-DE', { minimumFractionDigits: 1, maximumFractionDigits: 1 })} ★ aus ${anzahl} ${anzahl === 1 ? 'Bewertung' : 'Bewertungen'}`;
}

export function sterneText(n: number): string {
  return '★'.repeat(n) + '☆'.repeat(5 - n);
}
