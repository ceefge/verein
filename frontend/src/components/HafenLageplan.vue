<script setup lang="ts">
import { computed, nextTick, onMounted, ref, watch } from 'vue';
import type { Anlage, Bereich, Platz } from '@/api/types';
import { fmtZahl } from '@/format';

/**
 * Grafischer Lageplan, automatisch aus den Platzmaßen gezeichnet (maßstäblich, 1 m = M px):
 * Hafen – Anordnung nach Luftbild (siehe unten), Boote als Rumpf in Originallänge (rot umrandet, wenn das Boot
 * länger als der Platz ist). Winterlager – Hallen/Flächen mit Stellplätzen in Reihen.
 */
const props = defineProps<{ bereiche: Bereich[]; anlage: Anlage; markiert?: string | null }>();
const emit = defineEmits<{ waehlen: [platzId: string] }>();

const M = 14; // Pixel je Meter
const STEG = 2.2 * M;
const ABSTAND = 0.35 * M;
const RAND = 24;

interface Kasten { p: Platz; x: number; y: number; w: number; h: number; links: boolean; richtung?: 'l' | 'r' | 'u' | 'o'; laengs?: boolean }
interface Steg { b: Bereich; x: number; y: number; w: number; h: number; kaesten: Kasten[]; waag?: boolean }

/**
 * Hafen nach Luftbild: drei Stege bilden ein U zum Ufer (Nord oben am Ufer, Ost rechts am Ufer mit Brücke zum Land,
 * West links zur Weser), Mittelsteg(e) mit Auslegern hängen am Nordsteg ins Becken; Öffnung zur Weser nach unten links.
 * Die Bereiche werden über den Namen zugeordnet (West/Nord/Ost/Mittel bzw. Jollen), sonst in Sortierreihenfolge.
 * Alles wird ungedreht berechnet und als Ganzes um DREHUNG Grad gedreht (wie im Luftbild).
 */
const DREHUNG = 22;
const GASSE = 3.5 * M; // Fahrgasse zwischen den Platzreihen
const LAND = 6 * M;
const gedreht = ref(localStorage.getItem('verein.lageplan.gedreht') !== '0');
watch(gedreht, (g) => localStorage.setItem('verein.lageplan.gedreht', g ? '1' : '0'));

const quer = (p: Platz) => (p.platzart === 'Laengsseits' ? p.maxBreite : p.maxLaenge) * M;
const entlang = (p: Platz) => Math.max((p.platzart === 'Laengsseits' ? p.maxLaenge : p.maxBreite) * M, 16);
const tiefe = (l: Platz[]) => Math.max(0, ...l.map(quer));

function zuordnen(bereiche: Bereich[]) {
  const frei = [...bereiche];
  const nimm = (re: RegExp) => { const i = frei.findIndex((b) => re.test(b.name)); return i >= 0 ? frei.splice(i, 1)[0]! : null; };
  const west = nimm(/west|links/i);
  const nord = nimm(/nord|quer|ufer/i);
  const ost = nimm(/ost|rechts/i);
  const mitte: Bereich[] = [];
  for (let b = nimm(/mittel|mitte|jollen|innen|ausleger/i); b; b = nimm(/mittel|mitte|jollen|innen|ausleger/i)) mitte.push(b);
  const rest = () => frei.shift() ?? null;
  return { west: west ?? rest(), nord: nord ?? rest(), ost: ost ?? rest(), mitte: [...mitte, ...frei.splice(0)] };
}

const hafen = computed(() => {
  const z = zuordnen(props.bereiche);
  const stege: Steg[] = [];
  const halb = (l: Platz[], r: number) => l.filter((_, i) => i % 2 === r);
  const wAussen = halb(z.west?.plaetze ?? [], 0);
  const wInnen = halb(z.west?.plaetze ?? [], 1);
  const mitten = z.mitte.map((b) => ({ b, l: halb(b.plaetze, 0), r: halb(b.plaetze, 1) }));
  const laenge = (l: Platz[]) => l.reduce((a, p) => a + entlang(p) + ABSTAND, 0);

  // Oststeg: Plätze innen; nur wenn er sonst viel länger als die anderen würde, auch zur Landseite.
  let oInnen = z.ost?.plaetze ?? [];
  let oAussen: Platz[] = [];
  const vergleich = Math.max(laenge(wAussen), laenge(wInnen), ...mitten.map((m) => Math.max(laenge(m.l), laenge(m.r))), 20 * M);
  if (laenge(oInnen) > vergleich * 1.4) { oAussen = halb(oInnen, 1); oInnen = halb(oInnen, 0); }

  const xW = RAND + Math.max(tiefe(wAussen), 3 * M);
  let x = xW + STEG + tiefe(wInnen) + GASSE;
  const xMitten = mitten.map((m) => { const xm = x + tiefe(m.l); x = xm + STEG + tiefe(m.r) + GASSE; return xm; });
  let xO = x + tiefe(oInnen);

  // Nordsteg: Plätze nach innen (Durchgänge der Mittelstege freilassen); passen sie nicht in die Breite des U,
  // liegt jeder zweite auf der Uferseite.
  const alleNord = z.nord?.plaetze ?? [];
  const packen = (liste: Platz[], skip: boolean) => {
    let nx = xW + STEG + ABSTAND;
    const pos = liste.map((p) => {
      const w = entlang(p);
      if (skip) for (const xm of xMitten) if (nx + w > xm - ABSTAND && nx < xm + STEG + ABSTAND) nx = xm + STEG + ABSTAND;
      const x0 = nx;
      nx += w + ABSTAND;
      return x0;
    });
    return { pos, ende: nx };
  };
  let nordInnen = alleNord;
  let nordAussen: Platz[] = [];
  if (packen(alleNord, true).ende > xO) { nordInnen = halb(alleNord, 0); nordAussen = halb(alleNord, 1); }
  const yT = LAND + 1.5 * M + tiefe(nordAussen) + (nordAussen.length ? ABSTAND : 0); // Nordsteg (Oberkante)
  const yP = yT + STEG + (nordInnen.length ? tiefe(nordInnen) + 2 * ABSTAND + GASSE * 0.4 : ABSTAND * 2);
  const nordK: Kasten[] = [];
  const pi = packen(nordInnen, true);
  const pa = packen(nordAussen, false);
  nordInnen.forEach((p, i) => nordK.push({ p, x: pi.pos[i]!, y: yT + STEG, w: entlang(p), h: quer(p), links: false, richtung: 'u', laengs: p.platzart === 'Laengsseits' }));
  nordAussen.forEach((p, i) => nordK.push({ p, x: pa.pos[i]!, y: yT - quer(p), w: entlang(p), h: quer(p), links: false, richtung: 'o', laengs: p.platzart === 'Laengsseits' }));
  xO = Math.max(xO, pi.ende + ABSTAND, pa.ende + ABSTAND);

  const reihe = (liste: Platz[], kante: number, y0: number, richtung: 'l' | 'r') => {
    let y = y0;
    const k = liste.map((p) => {
      const h = entlang(p); const w = quer(p);
      const kasten: Kasten = { p, x: richtung === 'l' ? kante - w : kante, y, w, h, links: richtung === 'l', richtung, laengs: p.platzart === 'Laengsseits' };
      y += h + ABSTAND;
      return kasten;
    });
    return { k, ende: y };
  };

  let unten = yP + 8 * M;
  const senkrecht = (b: Bereich | null, xs: number, y0: number, ...seiten: { k: Kasten[]; ende: number }[]) => {
    if (!b) return;
    const ende = Math.max(y0 + 8 * M, ...seiten.map((s) => s.ende)) + 1.2 * M;
    stege.push({ b, x: xs, y: y0, w: STEG, h: ende - y0, kaesten: seiten.flatMap((s) => s.k) });
    unten = Math.max(unten, ende);
  };
  senkrecht(z.west, xW, yT, reihe(wAussen, xW, yT + STEG + ABSTAND, 'l'), reihe(wInnen, xW + STEG, yP, 'r'));
  mitten.forEach((m, i) => senkrecht(m.b, xMitten[i]!, yT + STEG, reihe(m.l, xMitten[i]!, yP, 'l'), reihe(m.r, xMitten[i]! + STEG, yP, 'r')));
  senkrecht(z.ost, xO, yT, reihe(oInnen, xO, yP, 'l'), reihe(oAussen, xO + STEG, yP, 'r'));
  if (z.nord) stege.push({ b: z.nord, x: xW, y: yT, w: xO + STEG - xW, h: STEG, kaesten: nordK, waag: true });

  const ostSteg = stege.find((s) => s.b === z.ost);
  const xLand = xO + STEG + Math.max(tiefe(oAussen), 0) + 1.6 * M;
  const breite = xLand + LAND;
  const hoehe = unten + 6 * M;
  return {
    stege, breite, hoehe, yT, xW, xLand,
    bruecken: [
      ...(ostSteg ? [{ x1: xO + STEG, y1: ostSteg.y + ostSteg.h - STEG, x2: xLand + 4, y2: ostSteg.y + ostSteg.h + 0.6 * M }] : []),
      ...(z.nord ? [{ x1: xW + STEG / 2, y1: yT, x2: xW - M, y2: LAND - 4 }, { x1: xO + STEG / 2, y1: yT, x2: xO + 2 * M, y2: LAND - 4 }] : []),
    ],
  };
});

/** Rahmen des gedrehten Plans (für viewBox). */
const rahmen = computed(() => {
  const { breite: w, hoehe: h } = hafen.value;
  const a = ((gedreht.value ? DREHUNG : 0) * Math.PI) / 180;
  const ecken = [[0, 0], [w, 0], [0, h], [w, h]].map(([x, y]) => [x! * Math.cos(a) - y! * Math.sin(a), x! * Math.sin(a) + y! * Math.cos(a)]);
  const xs = ecken.map((e) => e[0]!); const ys = ecken.map((e) => e[1]!);
  return { x: Math.min(...xs), y: Math.min(...ys), w: Math.max(...xs) - Math.min(...xs), h: Math.max(...ys) - Math.min(...ys) };
});

interface Halle { b: Bereich; x: number; y: number; w: number; h: number; kaesten: Kasten[] }

const winterlager = computed(() => {
  const hallen: Halle[] = [];
  const zeile = 70 * M;
  let y = RAND;
  let breite = 400;
  for (const b of props.bereiche) {
    const kaesten: Kasten[] = [];
    let cx = 1.5 * M;
    let cy = 2.4 * M;
    let reihe = 0;
    let maxW = 0;
    for (const p of b.plaetze) {
      const w = Math.max(p.maxBreite * M, 22);
      const h = p.maxLaenge * M;
      if (cx + w > zeile && cx > 1.5 * M) {
        cx = 1.5 * M;
        cy += reihe + 1.6 * M;
        reihe = 0;
      }
      kaesten.push({ p, x: RAND + cx, y: y + cy, w, h, links: false });
      cx += w + 0.6 * M;
      reihe = Math.max(reihe, h);
      maxW = Math.max(maxW, cx);
    }
    const w = Math.max(maxW + 0.9 * M, 14 * M);
    const h = cy + reihe + 1.5 * M;
    hallen.push({ b, x: RAND, y, w, h, kaesten });
    breite = Math.max(breite, RAND * 2 + w);
    y += h + 2 * M;
  }
  return { hallen, breite, hoehe: y };
});

const masse = computed(() => (props.anlage === 'Hafen'
  ? { breite: rahmen.value.w, hoehe: rahmen.value.h }
  : { breite: winterlager.value.breite, hoehe: winterlager.value.hoehe }));

// ---------- Zoom ----------
const huelle = ref<HTMLElement | null>(null);
const zoom = ref(1);
function einpassen() {
  const w = huelle.value?.clientWidth ?? 800;
  zoom.value = Math.min(1, Math.max(0.35, (w - 2) / masse.value.breite));
}
onMounted(() => nextTick(einpassen));
watch(() => [props.anlage, props.bereiche.length, gedreht.value], () => nextTick(einpassen));

// ---------- Zeichnen ----------
function zustand(p: Platz) {
  return p.gesperrt ? 'gesperrt' : p.belegung ? 'belegt' : 'frei';
}

function zuLang(p: Platz) {
  return !!p.belegung && p.belegung.laenge > p.maxLaenge;
}

/** Rumpf in Draufsicht als Pfad mit Heck im Ursprung und Bug in +x-Richtung. */
function rumpfPfad(L: number, B: number): string {
  const s = L * 0.62;
  return `M 0 ${-B * 0.42} Q 0 ${-B / 2} 4 ${-B / 2} L ${s} ${-B / 2} Q ${L * 0.92} ${-B * 0.42} ${L} 0 `
    + `Q ${L * 0.92} ${B * 0.42} ${s} ${B / 2} L 4 ${B / 2} Q 0 ${B / 2} 0 ${B * 0.42} Z`;
}

/** Heck am Steg, Bug ins Wasser; längsseits liegt das Boot parallel zum Steg. Liefert Pfad + Transform. */
function rumpf(k: Kasten, queren: boolean): { d: string; t: string } {
  const b = k.p.belegung!;
  const L = b.laenge * M;
  const r = k.richtung ?? (queren ? (k.links ? 'l' : 'r') : 'o');
  const senk = r === 'u' || r === 'o';
  const platzQuer = k.laengs ? (senk ? k.h : k.w) : senk ? k.w : k.h;
  const B = Math.min(Math.max((b.breite || b.laenge / 3.2) * M, 10), platzQuer - 3);
  if (k.laengs) {
    // parallel zum Steg: entlang der langen Kastenseite
    return senk ? { d: rumpfPfad(L, B), t: `translate(${k.x + 2} ${k.y + k.h / 2})` } : { d: rumpfPfad(L, B), t: `translate(${k.x + k.w / 2} ${k.y + 2}) rotate(90)` };
  }
  const t = r === 'l' ? `translate(${k.x + k.w - 2} ${k.y + k.h / 2}) rotate(180)`
    : r === 'r' ? `translate(${k.x + 2} ${k.y + k.h / 2})`
      : r === 'u' ? `translate(${k.x + k.w / 2} ${k.y + 2}) rotate(90)`
        : `translate(${k.x + k.w / 2} ${k.y + k.h - 2}) rotate(-90)`;
  return { d: rumpfPfad(L, B), t };
}

function tipp(p: Platz) {
  const teile = [`Platz ${p.nummer} · max. ${fmtZahl(p.maxLaenge)} × ${fmtZahl(p.maxBreite)} m`];
  if (p.belegung) teile.push(`${p.belegung.boot} (${fmtZahl(p.belegung.laenge)} m) – ${p.belegung.eigner}`);
  else teile.push(p.gesperrt ? 'gesperrt' : 'frei');
  if (zuLang(p)) teile.push('⚠ Boot länger als der Platz');
  if (p.strom) teile.push('Strom');
  if (p.wasser) teile.push('Wasser');
  return teile.join('\n');
}

// ---------- Export als eigenständiges SVG (für die Belegungsliste als PDF) ----------
const svgEl = ref<SVGSVGElement | null>(null);
const STIL = ['fill', 'stroke', 'stroke-width', 'stroke-dasharray', 'stroke-linecap', 'opacity', 'font-size', 'font-weight', 'font-style'];

/** rgba(...) → rgb(...) plus Deckkraft, weil nicht jeder SVG-Renderer rgba kennt. */
function farbe(el: Element, k: string, v: string) {
  const m = /^rgba\((\d+),\s*(\d+),\s*(\d+),\s*([\d.]+)\)$/.exec(v);
  if (!m) return el.setAttribute(k, v.replace(/url\("?(#[^")]+)"?\)/, 'url($1)'));
  el.setAttribute(k, `rgb(${m[1]}, ${m[2]}, ${m[3]})`);
  el.setAttribute(`${k}-opacity`, m[4]!);
}

/** Lageplan mit eingebetteten Stilen (ohne CSS-Klassen, Tooltips, Interaktion) in Originalgröße. */
function svgExport(): string {
  const live = svgEl.value;
  if (!live) return '';
  const kopie = live.cloneNode(true) as SVGSVGElement;
  const quelle = live.querySelectorAll('*');
  const ziel = kopie.querySelectorAll('*');
  quelle.forEach((el, i) => {
    const z = ziel[i]!;
    if (el.tagName.toLowerCase() === 'title') return void z.remove();
    if (['rect', 'path', 'line', 'text', 'g', 'circle', 'polygon'].includes(el.tagName.toLowerCase())) {
      const cs = getComputedStyle(el);
      for (const k of STIL) {
        const v = cs.getPropertyValue(k);
        if (!v) continue;
        if (k === 'fill' || k === 'stroke') farbe(z, k, v);
        else z.setAttribute(k, v);
      }
      if (el.tagName.toLowerCase() === 'text') z.setAttribute('font-family', 'Helvetica, Arial, sans-serif');
    }
    for (const a of ['class', 'tabindex', 'role', 'aria-label']) z.removeAttribute(a);
  });
  for (const a of ['class', 'role', 'aria-label']) kopie.removeAttribute(a);
  // Auf die Zeichenfläche beschneiden: PDF-Renderer clippen nicht immer am viewBox (Hintergrund reicht weit darüber hinaus).
  const ns = 'http://www.w3.org/2000/svg';
  const clip = document.createElementNS(ns, 'clipPath');
  clip.setAttribute('id', 'lp-ausschnitt');
  const r = document.createElementNS(ns, 'rect');
  for (const [k, v] of [['x', 0], ['y', 0], ['width', masse.value.breite], ['height', masse.value.hoehe]] as const) r.setAttribute(k, String(v));
  clip.appendChild(r);
  const defs = kopie.querySelector('defs') ?? kopie.insertBefore(document.createElementNS(ns, 'defs'), kopie.firstChild);
  defs.appendChild(clip);
  const ausschnitt = document.createElementNS(ns, 'g');
  ausschnitt.setAttribute('clip-path', 'url(#lp-ausschnitt)');
  for (const kind of [...kopie.childNodes]) if (kind !== defs) ausschnitt.appendChild(kind);
  kopie.appendChild(ausschnitt);
  kopie.setAttribute('xmlns', 'http://www.w3.org/2000/svg');
  kopie.setAttribute('width', String(Math.round(masse.value.breite)));
  kopie.setAttribute('height', String(Math.round(masse.value.hoehe)));
  return new XMLSerializer().serializeToString(kopie).replace(/<!--.*?-->/gs, '');
}

defineExpose({ svgExport });

function kurz(text: string, px: number) {
  const max = Math.max(0, Math.floor(px / 6.2));
  return text.length <= max ? text : max > 2 ? `${text.slice(0, max - 1)}…` : '';
}
</script>

<template>
  <div>
    <div class="row" style="margin-bottom: .5rem">
      <span class="legende">
        <span style="--c: #2e8b57">frei</span><span style="--c: var(--navy)">belegt</span><span style="--c: var(--bad)">gesperrt</span>
        <span style="--c: #fff; outline: 2px solid var(--bad)">Boot länger als Platz</span>
      </span>
      <span class="spacer"></span>
      <label v-if="anlage === 'Hafen'" class="check small"><input v-model="gedreht" type="checkbox" /> wie Luftbild gedreht</label>
      <button type="button" class="btn secondary small" aria-label="Verkleinern" @click="zoom = Math.max(0.3, zoom / 1.25)">−</button>
      <button type="button" class="btn secondary small" @click="einpassen">Einpassen</button>
      <button type="button" class="btn secondary small" aria-label="Vergrößern" @click="zoom = Math.min(3, zoom * 1.25)">+</button>
    </div>
    <div ref="huelle" class="lageplan">
      <svg ref="svgEl" :width="masse.breite * zoom" :height="masse.hoehe * zoom" :viewBox="`0 0 ${masse.breite} ${masse.hoehe}`" role="img"
        :aria-label="anlage === 'Hafen' ? 'Lageplan Hafen' : 'Lageplan Winterlager'">
        <defs>
          <pattern id="schraffur" width="8" height="8" patternUnits="userSpaceOnUse" patternTransform="rotate(45)">
            <rect width="8" height="8" fill="#fbe9e9" /><line x1="0" y1="0" x2="0" y2="8" stroke="#c0392b" stroke-width="2" />
          </pattern>
          <linearGradient id="wasser" x1="0" y1="0" x2="0" y2="1">
            <stop offset="0" stop-color="#cfe6f3" /><stop offset="1" stop-color="#9fcbe4" />
          </linearGradient>
        </defs>

        <!-- Hafen (nach Luftbild) -->
        <template v-if="anlage === 'Hafen'">
          <rect :x="rahmen.x - 2" :y="rahmen.y - 2" :width="rahmen.w + 4" :height="rahmen.h + 4" fill="url(#wasser)" />
          <g :transform="gedreht ? `translate(${-rahmen.x} ${-rahmen.y}) rotate(${DREHUNG})` : undefined">
            <rect x="-3000" y="-3000" :width="hafen.breite + 6000" :height="hafen.hoehe + 6000" fill="#bcdcee" />
            <!-- Ufer oben und rechts, Böschung -->
            <path :d="`M -3000 -3000 H ${hafen.breite + 3000} V ${hafen.hoehe + 3000} H ${hafen.xLand} V ${LAND} H -3000 Z`" fill="#dfe6cf" />
            <path :d="`M -3000 ${LAND} H ${hafen.xLand} V ${hafen.hoehe + 3000}`" fill="none" stroke="#b9a98a" stroke-width="10" />
            <text :x="hafen.xW" :y="LAND - 18" class="lp-ufer">Ufer · Vereinsgelände</text>
            <text :x="RAND" :y="hafen.hoehe - 14" class="lp-wasser">Weser ↙ Fahrwasser · Hafeneinfahrt</text>
            <line v-for="(b, i) in hafen.bruecken" :key="i" :x1="b.x1" :y1="b.y1" :x2="b.x2" :y2="b.y2" class="lp-bruecke" />
            <g v-for="s in hafen.stege" :key="s.b.id">
              <rect :x="s.x" :y="s.y" :width="s.w" :height="s.h" fill="#a47c52" stroke="#7a5a39" rx="2" />
              <text v-if="s.waag" :x="s.x + s.w / 2" :y="s.y + s.h / 2 + 4" text-anchor="middle" class="lp-steg hell">{{ s.b.name }}</text>
              <text v-else :transform="`translate(${s.x + s.w / 2 + 4} ${s.y + s.h - 1.5 * M}) rotate(-90)`" class="lp-steg hell">{{ s.b.name }}</text>
              <g v-for="k in s.kaesten" :key="k.p.id" class="lp-platz" :class="[zustand(k.p), { markiert: markiert === k.p.id }]"
                tabindex="0" role="button" @click="emit('waehlen', k.p.id)" @keydown.enter="emit('waehlen', k.p.id)">
                <title>{{ tipp(k.p) }}</title>
                <rect :x="k.x" :y="k.y" :width="k.w" :height="k.h" class="lp-kasten" />
                <template v-if="!k.laengs && (k.p.platzart === 'Ausleger' || k.p.platzart === 'Fingersteg')">
                  <line v-if="k.richtung === 'u' || k.richtung === 'o'" :x1="k.x + k.w + ABSTAND / 2" :x2="k.x + k.w + ABSTAND / 2" :y1="k.y" :y2="k.y + k.h * 0.85" class="lp-finger" />
                  <line v-else :x1="k.links ? k.x + k.w * 0.15 : k.x" :x2="k.links ? k.x + k.w : k.x + k.w * 0.85" :y1="k.y + k.h + ABSTAND / 2" :y2="k.y + k.h + ABSTAND / 2" class="lp-finger" />
                </template>
                <path v-if="k.p.belegung" :d="rumpf(k, true).d" :transform="rumpf(k, true).t" class="lp-rumpf" :class="{ zulang: zuLang(k.p) }" />
                <text v-if="k.richtung === 'u' || k.richtung === 'o'" :x="k.x + 3" :y="k.richtung === 'u' ? k.y + k.h - 4 : k.y + 10" class="lp-nr">{{ k.p.nummer }}</text>
                <text v-else :x="k.links ? k.x + 4 : k.x + k.w - 4" :y="k.y + 11" :text-anchor="k.links ? 'start' : 'end'" class="lp-nr">{{ k.p.nummer }}</text>
                <template v-if="k.p.belegung">
                  <text v-if="k.laengs && (k.richtung === 'u' || k.richtung === 'o')" :x="k.x + 10" :y="k.y + k.h / 2 + 3.5" class="lp-boot">
                    {{ kurz(k.p.belegung.boot, Math.min(k.w, k.p.belegung.laenge * M) * 0.62 - 12) }}</text>
                  <text v-else-if="(k.richtung === 'u' || k.richtung === 'o') && k.w >= 22" :transform="`translate(${k.x + k.w / 2 + 3.5} ${k.y + 8}) rotate(90)`" class="lp-boot">
                    {{ kurz(k.p.belegung.boot, Math.min(k.h, k.p.belegung.laenge * M) * 0.6 - 6) }}</text>
                  <text v-else-if="k.richtung !== 'u' && k.richtung !== 'o' && k.h >= 22" :x="k.links ? k.x + k.w - 8 : k.x + 8" :y="k.y + k.h / 2 + 3.5"
                    :text-anchor="k.links ? 'end' : 'start'" class="lp-boot">{{ kurz(k.p.belegung.boot, Math.min(k.w, k.p.belegung.laenge * M) * 0.62 - 6) }}</text>
                </template>
              </g>
            </g>
          </g>
        </template>

        <!-- Winterlager -->
        <template v-else>
          <rect x="0" y="0" :width="masse.breite" :height="masse.hoehe" fill="#efece6" />
          <g v-for="h in winterlager.hallen" :key="h.b.id">
            <rect :x="h.x" :y="h.y" :width="h.w" :height="h.h" :fill="/halle/i.test(h.b.name) ? '#dfe3e8' : '#e6dfcf'" stroke="#8a95a3" stroke-width="2" rx="4" />
            <text :x="h.x + 10" :y="h.y + 20" class="lp-steg" text-anchor="start">{{ h.b.name }}</text>
            <g v-for="k in h.kaesten" :key="k.p.id" class="lp-platz" :class="[zustand(k.p), { markiert: markiert === k.p.id }]"
              tabindex="0" role="button" @click="emit('waehlen', k.p.id)" @keydown.enter="emit('waehlen', k.p.id)">
              <title>{{ tipp(k.p) }}</title>
              <rect :x="k.x" :y="k.y" :width="k.w" :height="k.h" class="lp-kasten" />
              <path v-if="k.p.belegung" :d="rumpf(k, false).d" :transform="rumpf(k, false).t" class="lp-rumpf" :class="{ zulang: zuLang(k.p) }" />
              <text :x="k.x + k.w / 2" :y="k.y + k.h + 11" text-anchor="middle" class="lp-nr">{{ k.p.nummer }}</text>
              <text v-if="k.p.belegung && k.w >= 24" :transform="`translate(${k.x + k.w / 2 + 3.5} ${k.y + k.h - 8}) rotate(-90)`" class="lp-boot">
                {{ kurz(k.p.belegung.boot, Math.min(k.h, k.p.belegung.laenge * M) * 0.6 - 6) }}
              </text>
            </g>
          </g>
        </template>
      </svg>
    </div>
  </div>
</template>

<style scoped>
.lageplan { overflow: auto; border: 1px solid var(--line); border-radius: var(--radius); background: #fff; max-height: 78vh; }
svg { display: block; }
.lp-ufer { font-size: 15px; fill: #6b6150; font-weight: 600; }
.lp-wasser { font-size: 12px; fill: #2c5d7c; font-style: italic; }
.lp-steg { font-size: 12px; fill: var(--navy); font-weight: 700; }
.lp-platz { cursor: pointer; outline: none; }
.lp-kasten { fill: rgba(46, 139, 87, .1); stroke: #2e8b57; stroke-width: 1.2; stroke-dasharray: 4 3; }
.lp-platz.belegt .lp-kasten { fill: rgba(255, 255, 255, .55); stroke: #6d8ba0; stroke-dasharray: none; }
.lp-platz.gesperrt .lp-kasten { fill: url(#schraffur); stroke: var(--bad); stroke-dasharray: none; }
.lp-platz:hover .lp-kasten, .lp-platz:focus .lp-kasten, .lp-platz.markiert .lp-kasten { stroke: var(--red); stroke-width: 2.5; stroke-dasharray: none; }
.lp-finger { stroke: #a47c52; stroke-width: 3; }
.lp-bruecke { stroke: #7a5a39; stroke-width: 9; stroke-linecap: square; }
.lp-steg.hell { fill: #fff8ec; font-size: 11px; }
.lp-rumpf { fill: var(--navy); stroke: #fff; stroke-width: 1; }
.lp-rumpf.zulang { stroke: var(--bad); stroke-width: 2.5; }
.lp-nr { font-size: 10px; fill: #24323f; font-weight: 700; pointer-events: none; }
.lp-platz.belegt .lp-nr { fill: #24323f; }
.lp-boot { font-size: 10px; fill: #fff; pointer-events: none; }
</style>
