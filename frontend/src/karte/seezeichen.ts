/**
 * Seezeichen der Karte als statische SVG-Symbole nach dem Vorbild der Seekarte (INT 1 / OpenSeaMap) und des Simulators im
 * Trainingsportal, aber ohne Blinken: Tonnen und Baken in Form und Farben (waagerecht bzw. senkrecht gestreift), Toppzeichen,
 * Lichtschein in der Farbe des Feuers, Leuchttürme als Stern, Feuerschiffe als Rumpf. Koordinaten in Bildpunkten um die Lage des
 * Seezeichens (0,0), y nach unten; das Symbol steht über der Lage. Dazu Rang und Sichtbarkeit je Zoom, Entflechtung und Texte.
 */
import type { Seezeichen } from '@/api/types';

export type P = [number, number];

/** Ein Teil des Symbols: Pfad mit Füllung, optional Kontur und Drehung (Grad um 0,0). */
export interface Teil {
  d: string;
  fill: string;
  stroke?: string;
  sw?: number;
  opacity?: number;
  drehen?: number;
}

export interface Symbol {
  teile: Teil[];
  /** Oberkante (negativ), für die Lage der Beschriftung. */
  oben: number;
}

export const TINTE = '#012a3f';

const FARBE: Record<string, string> = {
  black: '#1d1d1d', yellow: '#f2c200', red: '#d62828', white: '#ffffff', green: '#2a9d3c', orange: '#f07f13', amber: '#f0a020',
  blue: '#1f5fbf', violet: '#7b3fa0', grey: '#8a8f94', gray: '#8a8f94', brown: '#7a5230', magenta: '#c2185b',
};

export function farbe(name: string | undefined, ersatz = '#8a8f94'): string {
  return (name && FARBE[name.trim()]) || ersatz;
}

function farbListe(z: Seezeichen): string[] {
  return (z.farben ?? '').split(';').map((f) => f.trim()).filter(Boolean);
}

// ---------- Geometrie ----------

function pfad(poly: P[]): string {
  if (!poly.length) return '';
  return `M${poly.map(([x, y]) => `${+x.toFixed(2)} ${+y.toFixed(2)}`).join('L')}Z`;
}

function kreis(cx: number, cy: number, r: number, n = 16): P[] {
  const erg: P[] = [];
  for (let i = 0; i < n; i++) erg.push([cx + r * Math.cos((2 * Math.PI * i) / n), cy + r * Math.sin((2 * Math.PI * i) / n)]);
  return erg;
}

/** Polygon auf den Streifen a ≤ Koordinate ≤ b beschneiden (Sutherland–Hodgman an zwei Halbebenen). */
export function streifen(poly: P[], achse: 0 | 1, a: number, b: number): P[] {
  const schneiden = (pts: P[], innen: (p: P) => boolean, grenze: number): P[] => {
    const aus: P[] = [];
    for (let i = 0; i < pts.length; i++) {
      const p = pts[i]!;
      const q = pts[(i + 1) % pts.length]!;
      const pi = innen(p);
      const qi = innen(q);
      if (pi) aus.push(p);
      if (pi !== qi) {
        const t = (grenze - p[achse]) / (q[achse] - p[achse]);
        aus.push([p[0] + (q[0] - p[0]) * t, p[1] + (q[1] - p[1]) * t]);
      }
    }
    return aus;
  };
  return schneiden(schneiden(poly, (p) => p[achse] >= a, a), (p) => p[achse] <= b, b);
}

/** Körper in Farbbändern (waagerecht von oben, senkrecht von links) und mit Kontur. */
export function baender(poly: P[], farben: string[], muster: string | undefined): Teil[] {
  const teile: Teil[] = [];
  const liste = farben.length ? farben : ['grey'];
  if (liste.length === 1 || !muster || muster === 'none') {
    teile.push({ d: pfad(poly), fill: farbe(liste[0]) });
  } else {
    const achse: 0 | 1 = muster === 'horizontal' ? 1 : 0;
    const werte = poly.map((p) => p[achse]);
    const min = Math.min(...werte);
    const max = Math.max(...werte);
    const n = liste.length;
    for (let i = 0; i < n; i++) {
      const teil = streifen(poly, achse, min + ((max - min) * i) / n, min + ((max - min) * (i + 1)) / n);
      if (teil.length >= 3) teile.push({ d: pfad(teil), fill: farbe(liste[i]) });
    }
  }
  teile.push({ d: pfad(poly), fill: 'none', stroke: TINTE, sw: 0.8 });
  return teile;
}

/** Form des Körpers: Tonnen nach seamark:buoy_*:shape, Baken nach beacon_*:shape; ohne Angabe nach Art und Kategorie. */
export function koerper(z: Seezeichen): { poly: P[]; oben: number } {
  const basis = z.typ.replace(/^(buoy|beacon)_/, '');
  let form = z.form;
  if (z.art === 'bake') {
    form ??= basis === 'cardinal' || basis === 'isolated_danger' || basis === 'safe_water' ? 'tower' : 'stake';
    switch (form) {
      case 'tower':
      case 'lattice':
        return { poly: [[-4, 0], [4, 0], [2.2, -14], [-2.2, -14]], oben: -14 };
      case 'cairn':
        return { poly: [[-5, 0], [5, 0], [0, -8]], oben: -8 };
      case 'buoyant':
        return { poly: [[-4.5, 0], [4.5, 0], [1.8, -13], [-1.8, -13]], oben: -13 };
      default: // stake, pole, perch, post, pile, withy
        return { poly: [[-1.3, 0], [1.3, 0], [1.3, -14], [-1.3, -14]], oben: -14 };
    }
  }
  form ??= basis === 'lateral' ? (z.kategorie === 'starboard' || z.kategorie === 'preferred_channel_starboard' ? 'conical' : z.kategorie ? 'can' : 'pillar')
    : basis === 'special_purpose' ? 'spherical' : 'pillar';
  switch (form) {
    case 'conical':
      return { poly: [[-4.5, 0], [4.5, 0], [0, -11]], oben: -11 };
    case 'can':
      return { poly: [[-4, 0], [4, 0], [4, -8], [-4, -8]], oben: -8 };
    case 'spherical':
      return { poly: kreis(0, -4.5, 4.5), oben: -9 };
    case 'spar':
      return { poly: [[-1.4, 0], [1.4, 0], [1.4, -13], [-1.4, -13]], oben: -13 };
    case 'barrel':
      return { poly: [[-5, -1], [-3.5, 0], [3.5, 0], [5, -1], [5, -6], [3.5, -7], [-3.5, -7], [-5, -6]], oben: -7 };
    case 'super-buoy':
      return { poly: [[-6.5, 0], [6.5, 0], [6.5, -5], [-6.5, -5]], oben: -5 };
    default: // pillar
      return { poly: [[-4.5, 0], [4.5, 0], [1.8, -13], [-1.8, -13]], oben: -13 };
  }
}

/** Farbe des Toppzeichens: eingetragen, sonst nach Art des Zeichens. */
function toppFarbe(z: Seezeichen): string {
  const eigen = (z.toppFarben ?? '').split(';')[0]?.trim();
  if (eigen) return farbe(eigen);
  const basis = z.typ.replace(/^(buoy|beacon)_/, '');
  if (basis === 'cardinal' || basis === 'isolated_danger') return FARBE.black!;
  if (basis === 'safe_water') return FARBE.red!;
  if (basis === 'special_purpose') return FARBE.yellow!;
  return farbe(farbListe(z)[0]);
}

/** Toppzeichen über y (Unterkante), nach seamark:topmark:shape. Liefert die Teile und die neue Oberkante. */
export function toppzeichen(form: string, y: number, f: string): { teile: Teil[]; oben: number } {
  const k = (poly: P[]): Teil => ({ d: pfad(poly), fill: f, stroke: TINTE, sw: 0.6 });
  const auf = (u: number, h = 4.2): P[] => [[-3.6, u], [3.6, u], [0, u - h]];
  const ab = (u: number, h = 4.2): P[] => [[0, u], [3.6, u - h], [-3.6, u - h]];
  const linie = (d: string): Teil => ({ d, fill: 'none', stroke: f === FARBE.white ? TINTE : f, sw: 1.8 });
  switch (form) {
    case 'cone, point up':
      return { teile: [k(auf(y))], oben: y - 4.2 };
    case 'cone, point down':
      return { teile: [k(ab(y))], oben: y - 4.2 };
    case '2 cones up':
      return { teile: [k(auf(y)), k(auf(y - 5))], oben: y - 9.2 };
    case '2 cones down':
      return { teile: [k(ab(y)), k(ab(y - 5))], oben: y - 9.2 };
    case '2 cones base together':
      return { teile: [k(ab(y)), k(auf(y - 4.8))], oben: y - 9 };
    case '2 cones point together':
      return { teile: [k(auf(y)), k(ab(y - 4.8))], oben: y - 9 };
    case 'sphere':
      return { teile: [k(kreis(0, y - 3, 3, 12))], oben: y - 6 };
    case '2 spheres':
      return { teile: [k(kreis(0, y - 2.6, 2.6, 12)), k(kreis(0, y - 8.2, 2.6, 12))], oben: y - 10.8 };
    case 'cylinder':
    case 'square':
    case 'board':
      return { teile: [k([[-3, y], [3, y], [3, y - 6], [-3, y - 6]])], oben: y - 6 };
    case 'rhombus':
      return { teile: [k([[0, y], [3.4, y - 3.6], [0, y - 7.2], [-3.4, y - 3.6]])], oben: y - 7.2 };
    case 'x-shape':
      return { teile: [linie(`M-3 ${y}L3 ${y - 6}M3 ${y}L-3 ${y - 6}`)], oben: y - 6 };
    case 'cross':
      return { teile: [linie(`M0 ${y}L0 ${y - 6.5}M-3.2 ${y - 3.6}L3.2 ${y - 3.6}`)], oben: y - 6.5 };
    default:
      return { teile: [], oben: y };
  }
}

/** Farbe des Lichtscheins: rot, grün, sonst Magenta wie in der Seekarte (gelb bei gelbem Feuer). */
export function lichtFarbe(licht: string | undefined): string {
  const erste = (licht ?? '').match(/^(Bu|Or|Vi|[WRGY])/)?.[1];
  if (erste === 'R') return FARBE.red!;
  if (erste === 'G') return FARBE.green!;
  if (erste === 'Y' || erste === 'Or') return FARBE.yellow!;
  return FARBE.magenta!;
}

/** Lichtschein (Tropfen) von der Lage schräg nach rechts oben. */
function lichtschein(licht: string | undefined, laenge: number): Teil {
  const l = laenge;
  return {
    d: `M0 0C${l * 0.24} ${-l * 0.3} ${l * 0.25} ${-l * 0.78} 0 ${-l}C${-l * 0.25} ${-l * 0.78} ${-l * 0.24} ${-l * 0.3} 0 0Z`,
    fill: lichtFarbe(licht), stroke: '#fff', sw: 0.5, opacity: 0.85, drehen: 135 - 90,
  };
}

function stern(r: number, innen: number): string {
  const pts: P[] = [];
  for (let i = 0; i < 10; i++) {
    const a = (i * Math.PI) / 5 - Math.PI / 2;
    const q = i % 2 ? innen : r;
    pts.push([Math.cos(a) * q, Math.sin(a) * q]);
  }
  return pfad(pts);
}

export function befeuert(z: Seezeichen): boolean {
  return !!(z.kennung || z.licht);
}

/** Lagepunkt (kleiner Kreis wie in der Seekarte). */
const LAGE: Teil = { d: pfad(kreis(0, 0, 1.6, 10)), fill: '#fff', stroke: TINTE, sw: 0.8 };

/** Das ganze Symbol eines Seezeichens. */
export function symbol(z: Seezeichen): Symbol {
  const licht = befeuert(z);
  if (z.art === 'leuchtturm') {
    return { teile: [...(licht ? [lichtschein(z.licht, 20)] : []), { d: stern(6.5, 2.6), fill: TINTE, stroke: '#fff', sw: 0.9 }], oben: -7 };
  }
  if (z.art === 'feuer') {
    return { teile: [...(licht ? [lichtschein(z.licht, 13)] : []), { d: stern(4.2, 1.7), fill: TINTE, stroke: '#fff', sw: 0.7 }], oben: -5 };
  }
  if (z.art === 'feuerschiff') {
    const rumpf = farbe(farbListe(z)[0], FARBE.red);
    return {
      teile: [
        ...(licht ? [lichtschein(z.licht, 18)] : []),
        { d: 'M0 -2L0 -11', fill: 'none', stroke: TINTE, sw: 1.2 },
        { d: 'M-7 -2L7 -2L5 2L-5 2Z', fill: rumpf, stroke: TINTE, sw: 0.8 },
        { d: pfad(kreis(0, -11, 1.8, 10)), fill: TINTE },
      ],
      oben: -13,
    };
  }
  // Tonne oder Bake
  const { poly, oben } = koerper(z);
  const teile: Teil[] = [];
  if (licht) teile.push(lichtschein(z.licht, 14));
  teile.push(...baender(poly, farbListe(z), z.muster));
  let o = oben;
  if (z.topp) {
    const t = toppzeichen(z.topp, oben - 1.6, toppFarbe(z));
    if (t.teile.length) {
      teile.push({ d: `M0 ${oben}L0 ${oben - 1.6}`, fill: 'none', stroke: TINTE, sw: 0.9 }, ...t.teile);
      o = t.oben;
    }
  }
  teile.push(LAGE);
  return { teile, oben: o };
}

// ---------- Rang, Sichtbarkeit, Entflechtung ----------

/** Wichtigkeit (0 = am wichtigsten): Leuchttürme/Feuerschiffe, befeuerte Kardinal-/Ansteuerungszeichen, Feuer, übrige befeuerte, unbefeuerte. */
export function rang(z: Seezeichen): number {
  if (z.art === 'leuchtturm' || z.art === 'feuerschiff') return 0;
  const basis = z.typ.replace(/^(buoy|beacon)_/, '');
  const wichtigeArt = basis === 'cardinal' || basis === 'safe_water' || basis === 'isolated_danger';
  const licht = befeuert(z);
  if (wichtigeArt && licht) return 1;
  if (z.art === 'feuer') return 2;
  if (licht || wichtigeArt) return 3;
  return z.art === 'tonne' ? 4 : 5;
}

/** Ab diesem Zoom der Kartenansicht erscheint ein Seezeichen des Rangs. */
export const SICHTBAR_AB = [6.5, 9, 9.5, 10, 10.5, 11.5] as const;

/** Ab diesem Zoom lädt die Karte die Seezeichen je Kachel (darunter nur Leuchttürme und Feuerschiffe). */
export const KACHELN_AB = 9;

export function sichtbar(z: Seezeichen, zoom: number): boolean {
  return zoom >= SICHTBAR_AB[Math.min(rang(z), SICHTBAR_AB.length - 1)]!;
}

/** Beschriftung: Name und Kennung je nach Zoom (Leuchttürme früher). */
export function beschriftung(z: Seezeichen, zoom: number): { name: boolean; kennung: boolean } {
  if (rang(z) === 0) return { name: zoom >= 8.5 && !!z.name, kennung: zoom >= 10 && !!z.kennung };
  return { name: zoom >= 12 && !!z.name, kennung: zoom >= 12.5 && !!z.kennung };
}

/** Größe der Symbole je Zoom (Leuchttürme immer voll). */
export function massstab(z: Seezeichen, zoom: number): number {
  if (rang(z) === 0) return 1;
  return zoom < 10 ? 0.8 : zoom < 12 ? 1 : 1.2;
}

/**
 * Entflechten: in der Reihenfolge des Rangs (bei gleichem Rang in der gegebenen Reihenfolge) kommt ein Punkt nur dazu, wenn kein
 * schon gewählter näher als abstand Bildpunkte liegt. Höchstens max Punkte.
 */
export function entflechten<T extends { x: number; y: number; rang: number }>(punkte: T[], abstand: number, max = 800): T[] {
  const sortiert = punkte.map((p, i) => ({ p, i })).sort((a, b) => a.p.rang - b.p.rang || a.i - b.i);
  const raster = new Map<string, T[]>();
  const erg: T[] = [];
  const q = abstand * abstand;
  for (const { p } of sortiert) {
    if (erg.length >= max) break;
    const cx = Math.floor(p.x / abstand);
    const cy = Math.floor(p.y / abstand);
    let frei = true;
    for (let dx = -1; dx <= 1 && frei; dx++) {
      for (let dy = -1; dy <= 1 && frei; dy++) {
        for (const o of raster.get(`${cx + dx},${cy + dy}`) ?? []) {
          if ((o.x - p.x) ** 2 + (o.y - p.y) ** 2 < q) {
            frei = false;
            break;
          }
        }
      }
    }
    if (!frei) continue;
    erg.push(p);
    const k = `${cx},${cy}`;
    raster.set(k, [...(raster.get(k) ?? []), p]);
  }
  return erg;
}

/** Kacheln (Zoom 8 = eine Welteinheit) im Ausschnitt, begrenzt auf das Kartengebiet. */
export function kachelnImAusschnitt(x0: number, y0: number, x1: number, y1: number, max = 40): { x: number; y: number }[] {
  const erg: { x: number; y: number }[] = [];
  for (let x = Math.floor(x0); x <= Math.floor(x1); x++) for (let y = Math.floor(y0); y <= Math.floor(y1); y++) erg.push({ x, y });
  return erg.length > max ? [] : erg;
}

// ---------- Texte ----------

const KARDINAL: Record<string, string> = { north: 'Nord', east: 'Ost', south: 'Süd', west: 'West' };
const WORT: Record<string, [string, string]> = {
  red: ['rot', 'rotes'], green: ['grün', 'grünes'], white: ['weiß', 'weißes'], yellow: ['gelb', 'gelbes'], black: ['schwarz', 'schwarzes'],
  orange: ['orange', 'oranges'], blue: ['blau', 'blaues'], amber: ['bernsteinfarben', 'bernsteinfarbenes'], violet: ['violett', 'violettes'],
  grey: ['grau', 'graues'], brown: ['braun', 'braunes'],
};
const MUSTER: Record<string, string> = { vertical: 'senkrecht gestreift', horizontal: 'waagerecht gestreift', diagonal: 'schräg gestreift', squared: 'kariert' };
const TOPP: Record<string, string> = {
  cylinder: 'Zylinder', 'cone, point up': 'Kegel, Spitze oben', 'cone, point down': 'Kegel, Spitze unten', sphere: 'Ball',
  '2 cones up': 'zwei Kegel, Spitzen oben', '2 cones down': 'zwei Kegel, Spitzen unten', '2 cones base together': 'zwei Kegel, Grundflächen zueinander',
  '2 cones point together': 'zwei Kegel, Spitzen zueinander', '2 spheres': 'zwei Bälle', 'x-shape': 'liegendes Kreuz', cross: 'Kreuz',
  square: 'Quadrat', board: 'Tafel', rhombus: 'Raute',
};
const KENNUNG: Record<string, string> = {
  F: 'Festfeuer', Fl: 'Blitzfeuer', LFl: 'Blinkfeuer', Oc: 'unterbrochenes Feuer', Iso: 'Gleichtaktfeuer', Q: 'Funkelfeuer',
  VQ: 'schnelles Funkelfeuer', IQ: 'unterbrochenes Funkelfeuer', IVQ: 'unterbrochenes schnelles Funkelfeuer', UQ: 'ultraschnelles Funkelfeuer',
  Mo: 'Morsefeuer', Al: 'Wechselfeuer', FFl: 'Fest- und Blitzfeuer', 'Fl+LFl': 'Blitz- und Blinkfeuer',
};
const KUERZEL: Record<string, string> = { W: 'white', R: 'red', G: 'green', Y: 'yellow', Or: 'orange', Bu: 'blue', Vi: 'violet' };

const wort = (c: string) => WORT[c]?.[0] ?? c;

/** Art auf Deutsch, z. B. „Steuerbord-Lateraltonne“, „West-Kardinalbake“, „Leuchtturm“. */
export function titel(z: Seezeichen): string {
  if (z.art === 'leuchtturm') return 'Leuchtturm';
  if (z.art === 'feuerschiff') return z.typ === 'light_float' ? 'Leuchtfeuerboje' : 'Feuerschiff';
  if (z.art === 'feuer') return 'Leuchtfeuer';
  const grund = z.art === 'tonne' ? 'tonne' : 'bake';
  const Grund = z.art === 'tonne' ? 'Tonne' : 'Bake';
  switch (z.typ.replace(/^(buoy|beacon)_/, '')) {
    case 'lateral':
      if (z.kategorie === 'port') return `Backbord-Lateral${grund}`;
      if (z.kategorie === 'starboard') return `Steuerbord-Lateral${grund}`;
      if (z.kategorie?.startsWith('preferred_channel')) return `Abzweigungs${grund}`;
      return `Lateral${grund}`;
    case 'cardinal':
      return `${KARDINAL[z.kategorie ?? ''] ?? ''}${KARDINAL[z.kategorie ?? ''] ? '-' : ''}Kardinal${grund}`.replace(/^-/, '');
    case 'safe_water':
      return `Ansteuerungs${grund}`;
    case 'isolated_danger':
      return `Einzelgefahren${grund}`;
    case 'special_purpose':
      return `Sonder${grund}`;
    default:
      return Grund;
  }
}

/** Farben in Worten, z. B. „rot/weiß senkrecht gestreift“, „oben schwarz, unten gelb“. */
export function farbText(z: Seezeichen): string {
  const f = farbListe(z);
  if (!f.length) return '';
  if (f.length > 1 && z.muster === 'horizontal') {
    return f.length === 2 ? `oben ${wort(f[0]!)}, unten ${wort(f[1]!)}` : `${f.map(wort).join('-')} waagerecht gestreift`;
  }
  return f.map(wort).join('/') + (f.length > 1 && z.muster ? ` ${MUSTER[z.muster] ?? ''}`.trimEnd() : '');
}

export function toppText(z: Seezeichen): string {
  if (!z.topp) return '';
  const name = TOPP[z.topp] ?? z.topp;
  const f = (z.toppFarben ?? '').split(';').filter(Boolean).map(wort);
  return f.length ? `${name} (${f.join('/')})` : name;
}

/** Kennung in Worten, z. B. „Fl(2) G 9s“ → „grünes Blitzfeuer in 2er-Gruppen, Wiederkehr 9 s“. */
export function kennungWorte(kennung: string): string {
  const m = kennung.match(/^([A-Za-z+]+)(?:\(([^)]+)\))?(?:\s+((?:Bu|Or|Vi|[WRGY])+))?(?:\s+([\d.,]+)\s*s)?$/);
  if (!m) return '';
  const [, art, gruppe, farben, periode] = m;
  const fs = (farben ?? '').match(/Bu|Or|Vi|[WRGY]/g) ?? [];
  let text = KENNUNG[art!] ?? art!;
  if (fs.length === 1) text = `${WORT[KUERZEL[fs[0]!]!]?.[1] ?? ''} ${text}`.trim();
  if (gruppe && /^\d+$/.test(gruppe) && gruppe !== '1') text += ` in ${gruppe}er-Gruppen`;
  else if (gruppe && art === 'Mo') text += ` (Morsezeichen ${gruppe})`;
  else if (gruppe && gruppe !== '1') text += ` in Gruppen (${gruppe})`;
  if (fs.length > 1) text += `, ${fs.map((f) => wort(KUERZEL[f] ?? f)).join('/')} (Sektoren)`;
  if (periode) text += `, Wiederkehr ${periode.replace('.', ',')} s`;
  return text;
}

/** Tooltip: Art, Name, Kennung. */
export function tooltip(z: Seezeichen): string {
  return `${titel(z)}${z.name ? ` „${z.name}“` : ''}${z.kennung ? ` – ${z.kennung}` : befeuert(z) ? '' : ' (unbefeuert)'}`;
}

/**
 * Farbe für die Anzeige als kleiner Farbpunkt: Leuchttürme, Feuer und Feuerschiffe in der Farbe ihres Lichts, Tonnen und Baken in
 * ihrer (obersten) Farbe, Kardinal- und Einzelgefahrenzeichen schwarz, Ansteuerungstonnen rot, Sonderzeichen gelb.
 */
export function punktFarbe(z: Seezeichen): string {
  if (z.art === 'leuchtturm' || z.art === 'feuer') return lichtFarbe(z.licht);
  return farbe(farbListe(z)[0], toppFarbe(z));
}
