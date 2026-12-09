<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue';
import type { TidenPunkt, TidenTag } from '@/api/types';

/**
 * Tagesverlauf des Wasserstands als Liniengrafik: Vorausberechnung (amtlich durchgezogen, eigene Berechnung gestrichelt),
 * Vorhersage mit Windeinfluss und Messung; Nacht grau hinterlegt, HW/NW beschriftet, Fadenkreuz mit Werten.
 */
const props = defineProps<{ tag: TidenTag }>();

const ZONE = 'Europe/Berlin';
const huelle = ref<HTMLDivElement | null>(null);
const breite = ref(720);
let beobachter: ResizeObserver | null = null;
onMounted(() => {
  if (!huelle.value) return;
  breite.value = huelle.value.clientWidth || 720;
  beobachter = new ResizeObserver((e) => { breite.value = Math.max(280, Math.round(e[0]!.contentRect.width)); });
  beobachter.observe(huelle.value);
});
onBeforeUnmount(() => beobachter?.disconnect());

const schmal = computed(() => breite.value < 560);
const hoehe = computed(() => (schmal.value ? 300 : 340));
const RAND = { links: 44, rechts: 14, oben: 8, unten: 26 };
/** Platz innerhalb der Zeichenfläche für die HW-/NW-Beschriftung. */
const LUFT = 38;

const punkte = computed(() => props.tag.punkte);
const t0 = computed(() => Date.parse(punkte.value[0]?.zeit ?? props.tag.datum));
const t1 = computed(() => Date.parse(punkte.value[punkte.value.length - 1]?.zeit ?? props.tag.datum));

const bereich = computed(() => {
  const w: number[] = [];
  for (const p of punkte.value) for (const v of [p.cm, p.vorhersageCm, p.messungCm]) if (v != null) w.push(v);
  for (const v of [props.tag.mthwCm, props.tag.mtnwCm]) if (v != null) w.push(v);
  if (!w.length) return { min: 0, max: 100 };
  return { min: Math.min(...w), max: Math.max(...w) };
});

const innen = computed(() => ({
  x0: RAND.links, x1: breite.value - RAND.rechts,
  y0: RAND.oben, y1: hoehe.value - RAND.unten,
}));

function x(zeit: string | number) {
  const t = typeof zeit === 'number' ? zeit : Date.parse(zeit);
  const { x0, x1 } = innen.value;
  return x0 + ((t - t0.value) / (t1.value - t0.value || 1)) * (x1 - x0);
}
function y(cm: number) {
  const { min, max } = bereich.value;
  const { y0, y1 } = innen.value;
  return y1 - LUFT - ((cm - min) / (max - min || 1)) * (y1 - y0 - 2 * LUFT);
}
function cmBei(py: number) {
  const { min, max } = bereich.value;
  const { y0, y1 } = innen.value;
  return min + ((y1 - LUFT - py) / (y1 - y0 - 2 * LUFT)) * (max - min);
}

/** Gitter in vollen Metern (bei kleinem Tidenhub halbe Meter) über die ganze Zeichenfläche. */
const yTicks = computed(() => {
  const lo = cmBei(innen.value.y1);
  const hi = cmBei(innen.value.y0);
  const schritt = hi - lo > 300 ? 100 : 50;
  const erg: number[] = [];
  for (let v = Math.ceil(lo / schritt) * schritt; v <= hi; v += schritt) erg.push(v === 0 ? 0 : v); // kein „-0“
  return erg;
});

const xTicks = computed(() => {
  const erg: { x: number; text: string }[] = [];
  const schritt = schmal.value ? 6 : 3;
  for (const p of punkte.value) {
    const s = stunde(p.zeit);
    if (s.endsWith(':00') && Number(s.slice(0, 2)) % schritt === 0) erg.push({ x: x(p.zeit), text: s.slice(0, 2) });
  }
  const letzter = punkte.value[punkte.value.length - 1];
  if (letzter && stunde(letzter.zeit) === '00:00') erg[erg.length - 1] = { x: x(letzter.zeit), text: '24' };
  return erg;
});

function pfad(werte: { zeit: string; v: number | null }[]) {
  let d = '';
  let offen = false;
  for (const w of werte) {
    if (w.v == null) { offen = false; continue; }
    d += `${offen ? 'L' : 'M'}${x(w.zeit).toFixed(1)},${y(w.v).toFixed(1)}`;
    offen = true;
  }
  return d;
}

/** Vorausberechnung getrennt nach amtlich (BSH-Kurve) und interpoliert; die Übergänge teilen sich einen Punkt. */
const linien = computed(() => {
  const p = punkte.value;
  return {
    amtlich: pfad(p.map((q, i) => ({ zeit: q.zeit, v: q.amtlich || p[i + 1]?.amtlich ? q.cm : null }))),
    berechnet: pfad(p.map((q, i) => ({ zeit: q.zeit, v: !q.amtlich || (i > 0 && !p[i - 1]!.amtlich) ? q.cm : null }))),
    vorhersage: pfad(p.map((q) => ({ zeit: q.zeit, v: q.vorhersageCm }))),
    messung: pfad(p.map((q) => ({ zeit: q.zeit, v: q.messungCm }))),
  };
});

const hat = computed(() => ({
  amtlich: punkte.value.some((p) => p.amtlich && p.cm != null),
  berechnet: punkte.value.some((p) => !p.amtlich && p.cm != null),
  vorhersage: punkte.value.some((p) => p.vorhersageCm != null && p.vorhersageCm !== p.cm),
  messung: punkte.value.some((p) => p.messungCm != null),
}));

const nacht = computed(() => {
  const { x0, x1 } = innen.value;
  const erg: { x: number; w: number }[] = [];
  const auf = props.tag.sonnenAufgang;
  const unter = props.tag.sonnenUntergang;
  if (auf) erg.push({ x: x0, w: Math.max(0, x(auf) - x0) });
  if (unter) erg.push({ x: x(unter), w: Math.max(0, x1 - x(unter)) });
  return erg;
});

const jetzt = ref(Date.now());
const timer = window.setInterval(() => { jetzt.value = Date.now(); }, 60_000);
onBeforeUnmount(() => window.clearInterval(timer));
const jetztX = computed(() => (jetzt.value >= t0.value && jetzt.value <= t1.value ? x(jetzt.value) : null));

/** Tage ohne harmonisches Modell: Kurve nur aus der Näherung nach dem Mondlauf. */
const berechnetText = computed(() => (props.tag.ereignisse.some((e) => e.mond) ? 'Näherung (Mondlauf)≈' : 'eigene Berechnung*'));

/** Beschriftung der Scheitel: HW oberhalb, NW unterhalb; am Rand bündig statt mittig. */
const scheitel = computed(() => props.tag.ereignisse.map((e) => {
  const px = x(e.zeit);
  const anker = px < innen.value.x0 + 34 ? 'start' : px > innen.value.x1 - 34 ? 'end' : 'middle';
  return { ...e, px, py: y(e.cm), anker, hw: e.art === 'HW' };
}));

function stunde(z: string | number) {
  return new Date(z).toLocaleTimeString('de-DE', { timeZone: ZONE, hour: '2-digit', minute: '2-digit' });
}
function meter(cm: number | null | undefined) {
  return cm == null ? '–' : (cm / 100).toLocaleString('de-DE', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
}

// Fadenkreuz: rastet auf den nächsten 10-Minuten-Punkt ein; Pfeiltasten verschieben es.
const zeiger = ref<number | null>(null);
const aktuell = computed<TidenPunkt | null>(() => (zeiger.value == null ? null : punkte.value[zeiger.value] ?? null));
function bewegen(ev: PointerEvent) {
  const svg = ev.currentTarget as SVGElement;
  const r = svg.getBoundingClientRect();
  const px = ev.clientX - r.left;
  const { x0, x1 } = innen.value;
  const f = Math.min(1, Math.max(0, (px - x0) / (x1 - x0)));
  zeiger.value = Math.round(f * (punkte.value.length - 1));
}
function taste(ev: KeyboardEvent) {
  const n = punkte.value.length;
  if (!n) return;
  const start = zeiger.value ?? Math.max(0, punkte.value.findIndex((p) => Date.parse(p.zeit) >= jetzt.value));
  const schritt = ev.shiftKey ? 6 : 1;
  if (ev.key === 'ArrowRight') zeiger.value = Math.min(n - 1, start + schritt);
  else if (ev.key === 'ArrowLeft') zeiger.value = Math.max(0, start - schritt);
  else if (ev.key === 'Escape') zeiger.value = null;
  else return;
  ev.preventDefault();
}
const tipLinks = computed(() => {
  if (!aktuell.value) return 0;
  const px = x(aktuell.value.zeit);
  return px > breite.value - 200 ? px - 192 : px + 12;
});

const beschreibung = computed(() => {
  const s = props.tag.ereignisse.map((e) => `${e.art} ${stunde(e.zeit)} Uhr ${meter(e.cm)} m`).join(', ');
  return `Wasserstand im Tagesverlauf, ${props.tag.name}. ${s || 'Keine Hoch- und Niedrigwasser an diesem Tag.'}`;
});
</script>

<template>
  <div class="tiden-kurve">
    <ul class="legende">
      <li v-if="hat.amtlich"><svg width="22" height="8"><line x1="1" y1="4" x2="21" y2="4" class="l-astro" /></svg>Vorausberechnung BSH</li>
      <li v-if="hat.berechnet"><svg width="22" height="8"><line x1="1" y1="4" x2="21" y2="4" class="l-astro gestrichelt" /></svg>{{ berechnetText }}</li>
      <li v-if="hat.vorhersage"><svg width="22" height="8"><line x1="1" y1="4" x2="21" y2="4" class="l-vorhersage" /></svg>Vorhersage mit Wind (BSH)</li>
      <li v-if="hat.messung"><svg width="22" height="8"><line x1="1" y1="4" x2="21" y2="4" class="l-messung" /></svg>gemessen</li>
      <li v-if="tag.mthwCm != null"><svg width="22" height="8"><line x1="1" y1="4" x2="21" y2="4" class="l-mittel" /></svg>mittleres HW/NW</li>
      <li v-if="nacht.length"><span class="nacht-feld"></span>Nacht</li>
    </ul>

    <div ref="huelle" class="huelle">
      <svg :width="breite" :height="hoehe" role="img" :aria-label="beschreibung" tabindex="0"
        @pointermove="bewegen" @pointerleave="zeiger = null" @keydown="taste" @blur="zeiger = null">
        <rect v-for="(n, i) in nacht" :key="'n' + i" :x="n.x" :y="innen.y0" :width="n.w" :height="innen.y1 - innen.y0" class="nacht" />

        <g class="gitter">
          <template v-for="v in yTicks" :key="'y' + v">
            <line :x1="innen.x0" :x2="innen.x1" :y1="y(v)" :y2="y(v)" />
            <text :x="innen.x0 - 6" :y="y(v) + 4" text-anchor="end">{{ meter(v).replace(/,00$/, '') }}</text>
          </template>
          <text :x="4" :y="innen.y0 + 10" class="einheit">m</text>
          <template v-for="t in xTicks" :key="'x' + t.x">
            <line :x1="t.x" :x2="t.x" :y1="innen.y1" :y2="innen.y1 + 4" class="strich" />
            <text :x="t.x" :y="innen.y1 + 17" text-anchor="middle">{{ t.text }}</text>
          </template>
          <line :x1="innen.x0" :x2="innen.x1" :y1="innen.y1" :y2="innen.y1" class="achse" />
        </g>

        <g v-if="tag.mthwCm != null && tag.mtnwCm != null" class="mittel">
          <line :x1="innen.x0" :x2="innen.x1" :y1="y(tag.mthwCm)" :y2="y(tag.mthwCm)" />
          <line :x1="innen.x0" :x2="innen.x1" :y1="y(tag.mtnwCm)" :y2="y(tag.mtnwCm)" />
        </g>

        <path v-if="linien.messung" :d="linien.messung" class="l-messung" />
        <path v-if="linien.vorhersage && hat.vorhersage" :d="linien.vorhersage" class="l-vorhersage" />
        <path v-if="linien.berechnet" :d="linien.berechnet" class="l-astro gestrichelt" />
        <path v-if="linien.amtlich" :d="linien.amtlich" class="l-astro" />

        <g v-if="jetztX != null" class="jetzt">
          <line :x1="jetztX" :x2="jetztX" :y1="innen.y0" :y2="innen.y1" />
          <text :x="jetztX + 4" :y="innen.y0 + 11">jetzt</text>
        </g>

        <g v-for="s in scheitel" :key="s.zeit" class="scheitel">
          <circle :cx="s.px" :cy="s.py" r="4.5" />
          <text :x="s.px" :y="s.hw ? s.py - 22 : s.py + 18" :text-anchor="s.anker" class="s-zeit">{{ s.art }} {{ stunde(s.zeit) }}</text>
          <text :x="s.px" :y="s.hw ? s.py - 9 : s.py + 31" :text-anchor="s.anker" class="s-hoehe">{{ s.mond ? '≈' : '' }}{{ meter(s.cm) }} m{{ s.amtlich || s.mond ? '' : '*' }}</text>
        </g>

        <g v-if="aktuell" class="faden">
          <line :x1="x(aktuell.zeit)" :x2="x(aktuell.zeit)" :y1="innen.y0" :y2="innen.y1" />
          <circle v-if="aktuell.messungCm != null" :cx="x(aktuell.zeit)" :cy="y(aktuell.messungCm)" r="4" class="p-messung" />
          <circle v-if="aktuell.vorhersageCm != null && hat.vorhersage" :cx="x(aktuell.zeit)" :cy="y(aktuell.vorhersageCm)" r="4" class="p-vorhersage" />
          <circle v-if="aktuell.cm != null" :cx="x(aktuell.zeit)" :cy="y(aktuell.cm)" r="4" class="p-astro" />
        </g>
      </svg>

      <div v-if="aktuell" class="tip" :style="{ left: tipLinks + 'px' }" role="status">
        <div class="tip-zeit">{{ stunde(aktuell.zeit) }} Uhr</div>
        <div v-if="aktuell.cm != null"><span class="k k-astro" :class="{ gestrichelt: !aktuell.amtlich }"></span><strong>{{ meter(aktuell.cm) }} m</strong>
          {{ aktuell.amtlich ? 'Vorausberechnung' : berechnetText }}</div>
        <div v-if="aktuell.vorhersageCm != null && hat.vorhersage"><span class="k k-vorhersage"></span><strong>{{ meter(aktuell.vorhersageCm) }} m</strong> Vorhersage</div>
        <div v-if="aktuell.messungCm != null"><span class="k k-messung"></span><strong>{{ meter(aktuell.messungCm) }} m</strong> gemessen</div>
      </div>
    </div>
  </div>
</template>

<style scoped>
.tiden-kurve {
  --s-astro: #257de0;
  --s-vorhersage: #f47230;
  --s-messung: #00b894;
  --t-primaer: #191919;
  --t-sekundaer: #666666;
}
.huelle { position: relative; width: 100%; }
svg { display: block; outline: none; touch-action: pan-y; }
svg:focus-visible { outline: 2px solid var(--navy); outline-offset: 2px; }
.legende { display: flex; flex-wrap: wrap; gap: .3rem 1rem; list-style: none; padding: 0; margin: 0 0 .4rem; font-size: .8rem; color: var(--t-sekundaer); }
.legende li { display: inline-flex; align-items: center; gap: .35rem; }
.nacht-feld { display: inline-block; width: 14px; height: 10px; background: #e9edf2; border-radius: 2px; }
.nacht { fill: #eef1f5; }
.gitter line { stroke: #e6e9ed; stroke-width: 1; }
.gitter .strich, .gitter .achse { stroke: #b8c0c8; }
.gitter text { font-size: 11px; fill: var(--t-sekundaer); font-variant-numeric: tabular-nums; }
.gitter .einheit { font-size: 11px; }
.mittel line { stroke: #9aa5b1; stroke-width: 1; stroke-dasharray: 2 4; }
path, .legende line { fill: none; stroke-width: 2; stroke-linejoin: round; stroke-linecap: round; }
.l-astro { stroke: var(--s-astro); }
.l-vorhersage { stroke: var(--s-vorhersage); }
.l-messung { stroke: var(--s-messung); }
.l-mittel { stroke: #9aa5b1; stroke-width: 1.5; stroke-dasharray: 2 3; }
.gestrichelt { stroke-dasharray: 6 4; }
.jetzt line { stroke: var(--t-primaer); stroke-width: 1; }
.jetzt text { font-size: 11px; fill: var(--t-primaer); }
.scheitel circle { fill: var(--s-astro); stroke: #fff; stroke-width: 2; }
.scheitel text { fill: var(--t-primaer); font-variant-numeric: tabular-nums; paint-order: stroke; stroke: #fff; stroke-width: 3px; stroke-linejoin: round; }
.s-zeit { font-size: 12px; font-weight: 600; }
.s-hoehe { font-size: 11px; fill: var(--t-sekundaer) !important; }
.faden line { stroke: var(--t-sekundaer); stroke-width: 1; }
.faden circle { stroke: #fff; stroke-width: 2; }
.p-astro { fill: var(--s-astro); }
.p-vorhersage { fill: var(--s-vorhersage); }
.p-messung { fill: var(--s-messung); }
.tip {
  position: absolute; top: 6px; min-width: 180px; pointer-events: none; background: #fff; border: 1px solid var(--line);
  border-radius: 6px; padding: .35rem .55rem; font-size: .8rem; color: var(--t-sekundaer); box-shadow: 0 2px 8px rgba(0, 0, 0, .08);
}
.tip strong { color: var(--t-primaer); font-variant-numeric: tabular-nums; margin-right: .2rem; }
.tip-zeit { color: var(--t-primaer); font-weight: 600; margin-bottom: .15rem; }
.k { display: inline-block; width: 14px; height: 0; border-top: 2px solid; margin-right: .35rem; vertical-align: middle; }
.k-astro { border-color: var(--s-astro); }
.k-astro.gestrichelt { border-top-style: dashed; }
.k-vorhersage { border-color: var(--s-vorhersage); }
.k-messung { border-color: var(--s-messung); }
</style>
