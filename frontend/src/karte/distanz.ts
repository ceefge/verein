/** Maßstab und Distanzkreise: Meter je Bildpunkt, „runde“ Schrittweiten und Kreise auf der Erdkugel (Web-Mercator). */

export const SEEMEILE = 1852;
const ERDUMFANG = 40075016.686;
const ERDRADIUS = 6371008.8;

export type Einheit = 'km' | 'sm';

export function meterJe(einheit: Einheit) {
  return einheit === 'km' ? 1000 : SEEMEILE;
}

/** Meter je Bildpunkt auf der Breite (Welt bei Zoom z: 256 · 2^z Bildpunkte). */
export function meterProPixel(breite: number, zoom: number) {
  return (ERDUMFANG * Math.cos((breite * Math.PI) / 180)) / (256 * 2 ** zoom);
}

/** Größter Wert aus 1, 2, 5 · 10^n (auch Bruchteile), der höchstens max ist. */
export function rund(max: number) {
  const p = 10 ** Math.floor(Math.log10(max));
  const m = max / p;
  return (m >= 5 ? 5 : m >= 2 ? 2 : 1) * p;
}

/** Kleinster Wert aus 1, 2, 5 · 10^n, der mindestens min ist. */
export function rundAuf(min: number) {
  const p = 10 ** Math.floor(Math.log10(min));
  const m = min / p;
  return (m <= 1 ? 1 : m <= 2 ? 2 : m <= 5 ? 5 : 10) * p;
}

/** Zahl ohne überflüssige Nachkommastellen, deutsch. */
export function zahl(x: number) {
  return x.toLocaleString('de-DE', { maximumFractionDigits: 3 });
}

/** Maßstabsbalken: Länge in Bildpunkten (höchstens maxPx) und Beschriftung. */
export function balken(breite: number, zoom: number, einheit: Einheit, maxPx = 110) {
  const mpp = meterProPixel(breite, zoom);
  const wert = rund((maxPx * mpp) / meterJe(einheit));
  return { px: (wert * meterJe(einheit)) / mpp, text: `${zahl(wert)} ${einheit}` };
}

/** Punkt in Abstand meter und Richtung grad (rechtweisend) vom Ausgangspunkt (Großkreis). */
export function ziel(breite: number, laenge: number, meter: number, grad: number) {
  const r = Math.PI / 180;
  const d = meter / ERDRADIUS;
  const p1 = breite * r;
  const l1 = laenge * r;
  const t = grad * r;
  const p2 = Math.asin(Math.sin(p1) * Math.cos(d) + Math.cos(p1) * Math.sin(d) * Math.cos(t));
  const l2 = l1 + Math.atan2(Math.sin(t) * Math.sin(d) * Math.cos(p1), Math.cos(d) - Math.sin(p1) * Math.sin(p2));
  return { breite: p2 / r, laenge: l2 / r };
}

/** Kreis mit Radius meter als Folge von Punkten (Grad), in Mercator leicht oval. */
export function kreis(breite: number, laenge: number, meter: number, punkte = 72) {
  return Array.from({ length: punkte }, (_, i) => ziel(breite, laenge, meter, (360 * i) / punkte));
}

/**
 * Ringe für Distanzkreise: Schrittweite so, dass zwei Ringe mindestens minPx auseinander liegen, so viele Ringe, dass sie den
 * Kartenausschnitt (reichweitePx) abdecken, höchstens max.
 */
export function ringe(breite: number, zoom: number, einheit: Einheit, reichweitePx: number, minPx = 70, max = 12) {
  const mpp = meterProPixel(breite, zoom);
  const schritt = rundAuf((minPx * mpp) / meterJe(einheit));
  const anzahl = Math.max(1, Math.min(max, Math.ceil((reichweitePx * mpp) / (schritt * meterJe(einheit)))));
  return Array.from({ length: anzahl }, (_, i) => ({ wert: schritt * (i + 1), meter: schritt * (i + 1) * meterJe(einheit) }));
}
