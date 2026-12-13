/**
 * Hilfen für die Seekarte im Tidenkalender: Web-Mercator wie bei Kartenkacheln (die Welt ist bei Zoom 0 genau 256 Einheiten
 * breit, x nach Osten, y nach Süden; bei Zoom z ist eine Einheit 2^z Bildpunkte), Deckkraft der Chat-Punkte nach Alter und
 * einfache Bündelung nach Abstand auf dem Bildschirm.
 */

export const WELT = 256;
/** Ganzzahlige Koordinaten je Kachelkante (wie im Backend, RevierKarteBau.Ausdehnung). */
export const AUSDEHNUNG = 4096;

export function mx(laenge: number): number {
  return ((laenge + 180) / 360) * WELT;
}

export function my(breite: number): number {
  const phi = (Math.max(-85.0511, Math.min(85.0511, breite)) * Math.PI) / 180;
  return ((1 - Math.log(Math.tan(Math.PI / 4 + phi / 2)) / Math.PI) / 2) * WELT;
}

export function laengeVon(x: number): number {
  return (x / WELT) * 360 - 180;
}

export function breiteVon(y: number): number {
  return (Math.atan(Math.sinh(Math.PI * (1 - (2 * y) / WELT))) * 180) / Math.PI;
}

export function kachelGroesse(z: number): number {
  return WELT / 2 ** z;
}

/** Kalendertag in deutscher Zeit (JJJJ-MM-TT), unabhängig von der Zeitzone des Geräts. */
const tagFormat = new Intl.DateTimeFormat('sv-SE', { timeZone: 'Europe/Berlin', year: 'numeric', month: '2-digit', day: '2-digit' });

/** Ganze Kalendertage zwischen dem Tag von zeit und heute (0 = heute, 1 = gestern …). */
export function alterTage(zeit: string | Date, jetzt: Date = new Date()): number {
  const a = Date.parse(`${tagFormat.format(typeof zeit === 'string' ? new Date(zeit) : zeit)}T00:00:00Z`);
  const b = Date.parse(`${tagFormat.format(jetzt)}T00:00:00Z`);
  return Math.max(0, Math.round((b - a) / 864e5));
}

/** Nach so vielen Tagen ist ein Chat-Punkt ganz verblasst (der Server liefert auch nur so weit zurück). */
export const VERBLASST_NACH_TAGEN = 21;

/**
 * Deckkraft eines Chat-Punkts nach dem Alter seiner neuesten Nachricht: heute 100 %, gestern 80 %, danach gleichmäßig weniger bis
 * 0 % nach 21 Tagen. Beispiele: 2 Tage 76 %, 11 Tage 40 %, 20 Tage 4 %, ab 21 Tagen 0 %.
 */
export function deckkraft(tage: number): number {
  if (tage <= 0) return 1;
  if (tage >= VERBLASST_NACH_TAGEN) return 0;
  return (0.8 * (VERBLASST_NACH_TAGEN - tage)) / (VERBLASST_NACH_TAGEN - 1);
}

export interface Punkt {
  x: number;
  y: number;
}

/**
 * Punkte nach Abstand auf dem Bildschirm bündeln (gierig, in der gegebenen Reihenfolge): ein Punkt kommt zur ersten Gruppe,
 * deren erster Punkt näher als abstand Bildpunkte liegt, sonst beginnt er eine neue Gruppe.
 */
export function buendeln<T extends Punkt>(punkte: T[], abstand: number): T[][] {
  const gruppen: T[][] = [];
  const q = abstand * abstand;
  for (const p of punkte) {
    const g = gruppen.find((x) => (x[0]!.x - p.x) ** 2 + (x[0]!.y - p.y) ** 2 < q);
    if (g) g.push(p);
    else gruppen.push([p]);
  }
  return gruppen;
}

export interface Kasten {
  x0: number;
  y0: number;
  x1: number;
  y1: number;
}

export function ueberlappt(a: Kasten, b: Kasten): boolean {
  return a.x0 < b.x1 && b.x0 < a.x1 && a.y0 < b.y1 && b.y0 < a.y1;
}

/** SVG-Pfad aus Ringen bzw. Linienzügen in Kachelkoordinaten (x, y, x, y, …). */
export function pfad(liste: number[][] | undefined, geschlossen: boolean): string {
  if (!liste) return '';
  const teile: string[] = [];
  for (const r of liste) {
    if (r.length < 4) continue;
    let s = `M${r[0]} ${r[1]}`;
    for (let i = 2; i + 1 < r.length; i += 2) s += `L${r[i]} ${r[i + 1]}`;
    teile.push(geschlossen ? `${s}Z` : s);
  }
  return teile.join('');
}
