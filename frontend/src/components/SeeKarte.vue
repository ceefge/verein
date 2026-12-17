<script setup lang="ts">
import { computed, onMounted, onUnmounted, reactive, ref, shallowReactive, watch } from 'vue';
import { api } from '@/api/client';
import type { KartenStatus } from '@/api/types';
import { AUSDEHNUNG, breiteVon, kachelGroesse, laengeVon, mx, my, pfad } from '@/karte/karte';
import { balken } from '@/karte/distanz';

/**
 * Seekarte als SVG: Kacheln mit Wasser und Küste vom eigenen Server (Web-Mercator), Land ist der Hintergrund. Verschieben mit
 * Maus oder Finger, Zoomen mit Mausrad, zwei Fingern oder den Knöpfen. Je Zoomstufe lädt die Karte die passende Detailstufe;
 * fehlt eine Kachel noch, steht so lange die gröbere darunter. Darüber liegt der Slot für Punkte, Beschriftungen und Fenster:
 * er bekommt eine Projektion (Grad → Bildpunkte im Kartenfeld) und den Zoom. Rechtsklick bzw. langes Halten (Finger) auf eine
 * freie Stelle meldet deren Lage (Ereignis markieren), z. B. um dort einen Ort anzulegen. Doppelklick bzw. zweimal kurz Antippen
 * zoomt um die Stelle eine Stufe hinein. Wahlweise unten rechts ein Maßstab in
 * Kilometern und Seemeilen (für die Breite der Kartenmitte). Quellenangaben stehen unter der Karte.
 */
const props = defineProps<{ status: KartenStatus; quellen?: string[]; massstab?: boolean }>();
/** ansicht: Zoom, Größe und Ausschnitt in Welteinheiten (x0/y0 links oben, x1/y1 rechts unten; bei Zoom 8 ist eine Kachel eine Einheit). */
const emit = defineEmits<{
  ansicht: [{ zoom: number; breite: number; hoehe: number; x0: number; y0: number; x1: number; y1: number }];
  /** Klick bzw. Tipp auf die freie Karte (Bildpunkte im Feld; finger: Berührung statt Maus). */
  leerklick: [{ x: number; y: number; finger: boolean }];
  /** Mauszeiger über der Karte ohne gedrückte Taste (null: Zeiger hat die Karte verlassen). */
  zeiger: [{ x: number; y: number } | null];
  markieren: [{ breite: number; laenge: number; x: number; y: number }];
}>();

const SPEICHER = 'verein.tiden.karte.ansicht';
const feld = ref<HTMLElement | null>(null);
const groesse = reactive({ w: 0, h: 0 });
/** Mitte in Welteinheiten und Zoom (Bruchteile erlaubt). */
const ansicht = reactive({ x: 0, y: 0, z: 6 });
const bereit = ref(false);

const gebietWelt = computed(() => {
  const [w, s, o, n] = props.status.gebiet;
  return { x0: mx(w), x1: mx(o), y0: my(n), y1: my(s) };
});
const minZoomAnsicht = computed(() => props.status.minZoom - 0.5);
const maxZoomAnsicht = computed(() => props.status.maxZoom + 3);

function begrenzen() {
  const g = gebietWelt.value;
  ansicht.z = Math.min(maxZoomAnsicht.value, Math.max(minZoomAnsicht.value, ansicht.z));
  ansicht.x = Math.min(g.x1, Math.max(g.x0, ansicht.x));
  ansicht.y = Math.min(g.y1, Math.max(g.y0, ansicht.y));
}

/** Ganzes Gebiet zeigen. */
function einpassen() {
  const g = gebietWelt.value;
  if (!groesse.w || !groesse.h) return;
  ansicht.x = (g.x0 + g.x1) / 2;
  ansicht.y = (g.y0 + g.y1) / 2;
  ansicht.z = Math.log2(Math.min(groesse.w / (g.x1 - g.x0), groesse.h / (g.y1 - g.y0)));
  begrenzen();
}

/** Auf einen Punkt (Grad) zentrieren, mindestens auf Zoom zmin. */
function zentrieren(breite: number, laenge: number, zmin = 0) {
  ansicht.x = mx(laenge);
  ansicht.y = my(breite);
  ansicht.z = Math.max(ansicht.z, zmin);
  begrenzen();
}

/** Einen Bereich (Grad) ganz zeigen, mit etwas Rand; höchstens Zoom zmax. */
function bereichZeigen(sued: number, west: number, nord: number, ost: number, zmax = 15): boolean {
  if (!groesse.w || !groesse.h) return false;
  const x0 = mx(west), x1 = mx(ost), y0 = my(nord), y1 = my(sued);
  ansicht.x = (x0 + x1) / 2;
  ansicht.y = (y0 + y1) / 2;
  ansicht.z = Math.min(zmax, Math.log2(Math.min(groesse.w * 0.85 / Math.max(x1 - x0, 1e-9), groesse.h * 0.85 / Math.max(y1 - y0, 1e-9))));
  begrenzen();
  return true;
}

const skala = computed(() => 2 ** ansicht.z);

/** Maßstabsbalken für die Breite der Kartenmitte. */
const massstabBalken = computed(() => {
  const b = breiteVon(ansicht.y);
  return [balken(b, ansicht.z, 'km'), balken(b, ansicht.z, 'sm')];
});

/** Grad → Bildpunkte im Kartenfeld. */
function projizieren(breite: number, laenge: number) {
  return { x: (mx(laenge) - ansicht.x) * skala.value + groesse.w / 2, y: (my(breite) - ansicht.y) * skala.value + groesse.h / 2 };
}

// ---------- Kacheln ----------
interface Kachel { wasser: string; kueste: string; voll: boolean }
/** Über alle Aufrufe der Karte hinweg (gleicher Stand der Karte); null = kein Inhalt bzw. nicht vorhanden. */
const zwischenspeicher = shallowReactive(new Map<string, Kachel | null>());
const laufend = new Set<string>();

const ebene = computed(() => Math.min(props.status.maxZoom, Math.max(props.status.minZoom, Math.round(ansicht.z))));

function schluessel(z: number, x: number, y: number) {
  return `${props.status.version}/${z}/${x}/${y}`;
}

/** Sichtbare Kacheln der aktuellen Ebene (im Gebiet). */
const sichtbar = computed(() => {
  const z = ebene.value;
  const t = kachelGroesse(z);
  const s = skala.value;
  const x0 = ansicht.x - groesse.w / 2 / s;
  const x1 = ansicht.x + groesse.w / 2 / s;
  const y0 = ansicht.y - groesse.h / 2 / s;
  const y1 = ansicht.y + groesse.h / 2 / s;
  const g = gebietWelt.value;
  const ax = Math.floor(Math.max(x0, g.x0) / t);
  const bx = Math.floor(Math.min(x1, g.x1) / t);
  const ay = Math.floor(Math.max(y0, g.y0) / t);
  const by = Math.floor(Math.min(y1, g.y1) / t);
  const liste: { z: number; x: number; y: number }[] = [];
  for (let x = ax; x <= bx; x++) for (let y = ay; y <= by; y++) liste.push({ z, x, y });
  return liste;
});

let ladeTimer: ReturnType<typeof setTimeout> | undefined;
function nachladen() {
  clearTimeout(ladeTimer);
  ladeTimer = setTimeout(() => {
    const version = props.status.version;
    if (!version) return;
    for (const k of sichtbar.value) {
      const s = schluessel(k.z, k.x, k.y);
      if (zwischenspeicher.has(s) || laufend.has(s)) continue;
      laufend.add(s);
      api.tidenKarteKachel(k.z, k.x, k.y, version)
        .then((j) => zwischenspeicher.set(s, j.v ? { wasser: '', kueste: '', voll: true }
          : j.w ? { wasser: pfad(j.w, true), kueste: pfad(j.k, false), voll: false } : null))
        .catch(() => zwischenspeicher.set(s, null))
        .finally(() => laufend.delete(s));
    }
  }, 60);
}
watch(sichtbar, nachladen);

/** Zu zeichnende Kacheln: geladene der Ebene, für fehlende die nächste geladene gröbere (zuerst gezeichnet). */
const zeichnen = computed(() => {
  const erg = new Map<string, { z: number; x: number; y: number; k: Kachel }>();
  const ersatz = new Map<string, { z: number; x: number; y: number; k: Kachel }>();
  for (const k of sichtbar.value) {
    const s = schluessel(k.z, k.x, k.y);
    const d = zwischenspeicher.get(s);
    if (d) {
      erg.set(s, { ...k, k: d });
      continue;
    }
    if (d === null) continue;
    for (let z = k.z - 1, x = k.x >> 1, y = k.y >> 1; z >= props.status.minZoom; z--, x >>= 1, y >>= 1) {
      const e = zwischenspeicher.get(schluessel(z, x, y));
      if (e !== undefined) {
        if (e) ersatz.set(schluessel(z, x, y), { z, x, y, k: e });
        break;
      }
    }
  }
  return [...[...ersatz.values()].sort((a, b) => a.z - b.z), ...erg.values()];
});

function transform(z: number, x: number, y: number) {
  const t = kachelGroesse(z);
  const s = skala.value;
  const px = (x * t - ansicht.x) * s + groesse.w / 2;
  const py = (y * t - ansicht.y) * s + groesse.h / 2;
  return `translate(${px.toFixed(2)} ${py.toFixed(2)}) scale(${((t * s) / AUSDEHNUNG).toFixed(6)})`;
}

// ---------- Bedienung ----------
const zeiger = new Map<number, { x: number; y: number }>();
let gezogen = false;
let start: { x: number; y: number } | null = null;

function zoomUm(faktorZ: number, px: number, py: number) {
  // Punkt unter dem Zeiger bleibt stehen.
  const vorher = skala.value;
  const wx = ansicht.x + (px - groesse.w / 2) / vorher;
  const wy = ansicht.y + (py - groesse.h / 2) / vorher;
  ansicht.z += faktorZ;
  begrenzen();
  const s = skala.value;
  ansicht.x = wx - (px - groesse.w / 2) / s;
  ansicht.y = wy - (py - groesse.h / 2) / s;
  begrenzen();
}

function lokal(e: PointerEvent | WheelEvent | MouseEvent) {
  const r = feld.value!.getBoundingClientRect();
  return { x: e.clientX - r.left, y: e.clientY - r.top };
}

function beimRad(e: WheelEvent) {
  // In Fenstern über der Karte (z. B. einer Liste) scrollt das Rad wie gewohnt.
  if ((e.target as HTMLElement).closest('[data-karte-scroll]')) return;
  e.preventDefault();
  const p = lokal(e);
  const schritt = e.deltaMode === 1 ? e.deltaY * 16 : e.deltaY;
  zoomUm(-schritt / 300, p.x, p.y);
}

function abstand() {
  const [a, b] = [...zeiger.values()];
  return a && b ? Math.hypot(a.x - b.x, a.y - b.y) : 0;
}

// ---------- Markieren: Rechtsklick oder langes Halten ----------
const HALTEN_MS = 600;
let haltenTimer: ReturnType<typeof setTimeout> | undefined;
/** Zeitpunkt der letzten Markierung: Android meldet langes Halten zusätzlich als Kontextmenü – nur einmal auslösen. */
let markiertAm = 0;
let gehalten = false;

/** Bildpunkte im Kartenfeld → Grad. */
function gradVon(px: number, py: number) {
  const s = skala.value;
  return { breite: breiteVon(ansicht.y + (py - groesse.h / 2) / s), laenge: laengeVon(ansicht.x + (px - groesse.w / 2) / s) };
}

function markieren(px: number, py: number) {
  if (Date.now() - markiertAm < 1000) return;
  markiertAm = Date.now();
  emit('markieren', { ...gradVon(px, py), x: px, y: py });
}

function haltenAbbrechen() {
  clearTimeout(haltenTimer);
  haltenTimer = undefined;
}

function beimKontextmenue(e: MouseEvent) {
  if ((e.target as HTMLElement).closest('[data-karte-bedienung], [data-karte-marke]')) return;
  e.preventDefault();
  haltenAbbrechen();
  const r = feld.value!.getBoundingClientRect();
  markieren(e.clientX - r.left, e.clientY - r.top);
}

function beimDruecken(e: PointerEvent) {
  // Marken und Knöpfe bekommen ihre Klicks selbst (keine Zeigererfassung, sonst ginge der Klick an die Karte).
  if ((e.target as HTMLElement).closest('[data-karte-bedienung], [data-karte-marke]')) return;
  zeiger.set(e.pointerId, lokal(e));
  feld.value?.setPointerCapture(e.pointerId);
  gezogen = false;
  gehalten = false;
  start = lokal(e);
  haltenAbbrechen();
  // Mit dem Finger (oder Stift): langes Halten ohne Verschieben markiert; die Maus nimmt den Rechtsklick.
  if (e.pointerType !== 'mouse' && zeiger.size === 1) {
    const p = start;
    haltenTimer = setTimeout(() => {
      haltenTimer = undefined;
      if (gezogen || zeiger.size !== 1) return;
      gehalten = true;
      markieren(p.x, p.y);
    }, HALTEN_MS);
  }
}

function beimBewegen(e: PointerEvent) {
  const alt = zeiger.get(e.pointerId);
  if (!alt) {
    if (e.pointerType === 'mouse' && e.buttons === 0) emit('zeiger', lokal(e));
    return;
  }
  const neu = lokal(e);
  if (zeiger.size >= 2) {
    haltenAbbrechen();
    const vorher = abstand();
    const [a, b] = [...zeiger.values()];
    zeiger.set(e.pointerId, neu);
    const nachher = abstand();
    if (vorher > 0 && nachher > 0 && a && b) zoomUm(Math.log2(nachher / vorher), (a.x + b.x) / 2, (a.y + b.y) / 2);
    gezogen = true;
    return;
  }
  zeiger.set(e.pointerId, neu);
  ansicht.x -= (neu.x - alt.x) / skala.value;
  ansicht.y -= (neu.y - alt.y) / skala.value;
  begrenzen();
  if (start && Math.hypot(neu.x - start.x, neu.y - start.y) > 4) {
    gezogen = true;
    haltenAbbrechen();
  }
}

/** Doppelklick (Maus) bzw. zweimal kurz Antippen (Finger) auf die freie Karte: eine Stufe hinein, um die Stelle. */
function beimDoppelklick(e: MouseEvent) {
  if ((e.target as HTMLElement).closest('[data-karte-bedienung], [data-karte-marke]')) return;
  const p = lokal(e);
  zoomUm(1, p.x, p.y);
  speichern();
}
let letzterTipp: { t: number; x: number; y: number } | null = null;
function doppeltAngetippt(e: PointerEvent) {
  if (e.pointerType === 'mouse' || gezogen || gehalten) return;
  const p = lokal(e);
  const jetzt = Date.now();
  if (letzterTipp && jetzt - letzterTipp.t < 350 && Math.hypot(p.x - letzterTipp.x, p.y - letzterTipp.y) < 30) {
    letzterTipp = null;
    zoomUm(1, p.x, p.y);
  } else {
    letzterTipp = { t: jetzt, x: p.x, y: p.y };
  }
}

function beimLoslassen(e: PointerEvent) {
  if (!zeiger.has(e.pointerId)) return;
  zeiger.delete(e.pointerId);
  haltenAbbrechen();
  if (zeiger.size === 0 && e.type === 'pointerup') doppeltAngetippt(e);
  if (zeiger.size === 0) {
    if (!gezogen && !gehalten && e.type === 'pointerup' && (e.target as HTMLElement).closest('svg.karte-svg')) {
      emit('leerklick', { ...lokal(e), finger: e.pointerType !== 'mouse' });
    }
    speichern();
    // Der Klick nach dem Ziehen geht (Zeigererfassung) an die Karte, nicht an eine Marke; danach zählen Klicks auf Marken wieder.
    setTimeout(() => { if (zeiger.size === 0) gezogen = false; }, 0);
  }
}

/** Ein Klick auf eine Marke im Slot zählt nicht, wenn die Karte gerade gezogen wurde. */
function warGezogen() {
  return gezogen;
}
defineExpose({ einpassen, zentrieren, bereichZeigen, warGezogen });

function zoomKnopf(d: number) {
  zoomUm(d, groesse.w / 2, groesse.h / 2);
  speichern();
}

let speicherTimer: ReturnType<typeof setTimeout> | undefined;
function speichern() {
  clearTimeout(speicherTimer);
  speicherTimer = setTimeout(() => localStorage.setItem(SPEICHER, JSON.stringify({ x: ansicht.x, y: ansicht.y, z: ansicht.z })), 300);
}

watch(() => [ansicht.x, ansicht.y, ansicht.z, groesse.w, groesse.h], () => {
  const s = skala.value;
  emit('ansicht', {
    zoom: ansicht.z, breite: groesse.w, hoehe: groesse.h,
    x0: ansicht.x - groesse.w / 2 / s, y0: ansicht.y - groesse.h / 2 / s, x1: ansicht.x + groesse.w / 2 / s, y1: ansicht.y + groesse.h / 2 / s,
  });
});

let beobachter: ResizeObserver | undefined;
onMounted(() => {
  const el = feld.value!;
  el.addEventListener('wheel', beimRad, { passive: false });
  beobachter = new ResizeObserver(() => {
    groesse.w = el.clientWidth;
    groesse.h = el.clientHeight;
    if (!bereit.value && groesse.w > 0) {
      bereit.value = true;
      try {
        const v = JSON.parse(localStorage.getItem(SPEICHER) ?? 'null') as { x: number; y: number; z: number } | null;
        if (v && Number.isFinite(v.x) && Number.isFinite(v.y) && Number.isFinite(v.z)) Object.assign(ansicht, v);
        else einpassen();
      } catch {
        einpassen();
      }
      begrenzen();
    }
    nachladen();
  });
  beobachter.observe(el);
});
onUnmounted(() => {
  feld.value?.removeEventListener('wheel', beimRad);
  beobachter?.disconnect();
  clearTimeout(ladeTimer);
  clearTimeout(speicherTimer);
  haltenAbbrechen();
});
</script>

<template>
  <div class="see-karte-rahmen">
  <div ref="feld" class="see-karte" @pointerdown="beimDruecken" @pointermove="beimBewegen" @pointerup="beimLoslassen"
    @pointercancel="beimLoslassen" @contextmenu="beimKontextmenue" @dblclick="beimDoppelklick"
    @pointerleave="emit('zeiger', null)">
    <svg class="karte-svg" :width="groesse.w" :height="groesse.h" aria-hidden="true">
      <rect :width="groesse.w" :height="groesse.h" class="land" />
      <g v-for="k in zeichnen" :key="`${k.z}/${k.x}/${k.y}`" :transform="transform(k.z, k.x, k.y)">
        <rect v-if="k.k.voll" :x="-64" :y="-64" :width="AUSDEHNUNG + 128" :height="AUSDEHNUNG + 128" class="wasser" />
        <template v-else>
          <path :d="k.k.wasser" class="wasser" fill-rule="nonzero" />
          <path :d="k.k.kueste" class="kueste" vector-effect="non-scaling-stroke" />
        </template>
      </g>
    </svg>
    <div v-if="bereit" class="ueberlagerung">
      <slot :projizieren="projizieren" :zoom="ansicht.z" :breite="groesse.w" :hoehe="groesse.h" />
    </div>
    <div class="knoepfe" data-karte-bedienung>
      <button type="button" title="Vergrößern" aria-label="Vergrößern" @click="zoomKnopf(1)">+</button>
      <button type="button" title="Verkleinern" aria-label="Verkleinern" @click="zoomKnopf(-1)">−</button>
      <button type="button" title="Ganzes Revier" aria-label="Ganzes Revier zeigen" @click="einpassen(); speichern()">⤢</button>
    </div>
    <div v-if="massstab && bereit" class="massstab" aria-label="Maßstab">
      <div v-for="m in massstabBalken" :key="m.text" class="balken" :style="{ width: `${m.px.toFixed(0)}px` }">{{ m.text }}</div>
    </div>
  </div>
  <p class="quelle small muted">
    Kartendaten © <a href="https://www.openstreetmap.org/copyright" target="_blank" rel="noopener">OpenStreetMap-Mitwirkende</a> (ODbL)<template
      v-for="q in quellen ?? []" :key="q"> · {{ q }}</template>
  </p>
  </div>
</template>

<style scoped>
.see-karte {
  --karte-wasser: #c9dfee;
  --karte-land: #f2efe6;
  --karte-kueste: #6f93ab;
  position: relative;
  width: 100%;
  height: 70vh;
  min-height: 320px;
  overflow: hidden;
  border: 1px solid var(--line);
  border-radius: var(--radius);
  background: var(--karte-land);
  touch-action: none;
  user-select: none;
  -webkit-user-select: none;
  /* Langes Halten markiert einen Ort – kein Lupen- oder Teilen-Menü des Browsers. */
  -webkit-touch-callout: none;
  cursor: grab;
}
.see-karte:active { cursor: grabbing; }
.karte-svg { display: block; }
.land { fill: var(--karte-land); }
.wasser { fill: var(--karte-wasser); stroke: none; }
.kueste { fill: none; stroke: var(--karte-kueste); stroke-width: 1; stroke-linejoin: round; }
.ueberlagerung { position: absolute; inset: 0; pointer-events: none; }
.knoepfe { position: absolute; right: .5rem; top: .5rem; display: flex; flex-direction: column; gap: .25rem; }
.knoepfe button {
  width: 2.1rem; height: 2.1rem; border: 1px solid var(--line); border-radius: 6px; background: #fff; color: var(--navy);
  font-size: 1.15rem; line-height: 1; cursor: pointer; box-shadow: 0 1px 3px rgba(0, 0, 0, .12);
}
.quelle { margin: .2rem 0 0; font-size: .7rem; text-align: right; }
.quelle a { color: inherit; }
.massstab {
  position: absolute; right: .5rem; bottom: .5rem; display: flex; flex-direction: column; align-items: flex-end; gap: .2rem;
  pointer-events: none; font-size: .68rem; font-weight: 600; color: #263238;
}
.balken {
  border: 2px solid #263238; border-top: 0; height: .85rem; line-height: .7rem; text-align: center; background: rgba(255, 255, 255, .7);
  font-variant-numeric: tabular-nums; white-space: nowrap; min-width: 2.2rem; box-sizing: border-box;
}
</style>
