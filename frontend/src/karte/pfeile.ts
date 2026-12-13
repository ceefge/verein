/**
 * Wind- und Strömungspfeile der Karte: Größe nach Stärke, Pfad eines nach Norden zeigenden Pfeils um (0,0) zum Drehen, Zeitschritte
 * (jetzt, +3 h … +48 h) und Auswahl des Werts eines Zeitschritts.
 */

/** Windpfeil nach Beaufort: länger und kräftiger mit der Stärke. */
export function windPfeil(bft: number): { laenge: number; breite: number } {
  const b = Math.max(0, Math.min(12, bft));
  return { laenge: 16 + b * 3.4, breite: 1.6 + b * 0.38 };
}

/** Strömungspfeil nach Knoten (ab 4 kn gleich lang). */
export function stromPfeil(kn: number): { laenge: number; breite: number } {
  const k = Math.max(0, Math.min(4, kn));
  return { laenge: 9 + k * 11, breite: 1.3 + k * 0.55 };
}

/** Pfeil nach Norden (oben), Mitte bei (0,0): Schaft und Spitze in einem Pfad. */
export function pfeilPfad(laenge: number, breite: number): string {
  const h = Math.max(5, breite * 2.6);
  const s = Math.max(3.5, breite * 1.9);
  const oben = -laenge / 2;
  const unten = laenge / 2;
  const b = breite / 2;
  const r = (v: number) => +v.toFixed(2);
  return `M${r(-b)} ${r(unten)}L${r(b)} ${r(unten)}L${r(b)} ${r(oben + h)}L${r(s)} ${r(oben + h)}L0 ${r(oben)}L${r(-s)} ${r(oben + h)}L${r(-b)} ${r(oben + h)}Z`;
}

/** Wind kommt aus gradVon – der Pfeil zeigt, wohin er weht. */
export function richtungNach(gradVon: number): number {
  return (((gradVon + 180) % 360) + 360) % 360;
}

/** Wert eines Zeitschritts (null außerhalb oder ohne Wert). */
export function wertZu<T>(werte: readonly (T | null)[] | undefined, i: number): T | null {
  return werte && i >= 0 && i < werte.length ? werte[i] ?? null : null;
}

const ZONE = 'Europe/Berlin';
const fmt = new Intl.DateTimeFormat('de-DE', { timeZone: ZONE, weekday: 'short', hour: '2-digit', minute: '2-digit' });

/** Beschriftung eines Zeitschritts: „jetzt“ bzw. „+6 h (Mo., 18:00)“. */
export function schrittText(start: string, stunde: number): string {
  if (stunde === 0) return 'jetzt';
  return `+${stunde} h (${fmt.format(new Date(Date.parse(start) + stunde * 3_600_000))})`;
}

/** Standard-Zeitschritte, solange der Server keine geliefert hat. */
export const STUNDEN = Array.from({ length: 17 }, (_, i) => i * 3);

/** Knoten mit einer Nachkommastelle, deutsch. */
export function knText(kn: number): string {
  return kn.toLocaleString('de-DE', { minimumFractionDigits: 1, maximumFractionDigits: 1 });
}
