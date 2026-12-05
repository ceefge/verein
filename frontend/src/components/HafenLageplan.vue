<script setup lang="ts">
import { computed, nextTick, onMounted, ref, watch } from 'vue';
import type { Anlage, Bereich, Platz } from '@/api/types';
import { fmtZahl } from '@/format';

/**
 * Grafischer Lageplan, automatisch aus den Platzmaßen gezeichnet (maßstäblich, 1 m = M px):
 * Hafen – Stege ragen vom Ufer ins Wasser, Plätze abwechselnd links/rechts, Boote als Rumpf in Originallänge
 * (rot umrandet, wenn das Boot länger als der Platz ist). Winterlager – Hallen/Flächen mit Stellplätzen in Reihen.
 */
const props = defineProps<{ bereiche: Bereich[]; anlage: Anlage; markiert?: string | null }>();
const emit = defineEmits<{ waehlen: [platzId: string] }>();

const M = 14; // Pixel je Meter
const STEG = 2.2 * M;
const ABSTAND = 0.35 * M;
const UFER = 70;
const RAND = 24;

interface Kasten { p: Platz; x: number; y: number; w: number; h: number; links: boolean }
interface Steg { b: Bereich; x: number; y: number; w: number; h: number; kaesten: Kasten[] }

const hafen = computed(() => {
  const stege: Steg[] = [];
  let x = RAND;
  let tiefe = 0;
  for (const b of props.bereiche) {
    const links = b.plaetze.filter((_, i) => i % 2 === 0);
    const rechts = b.plaetze.filter((_, i) => i % 2 === 1);
    const lw = Math.max(4 * M, ...links.map((p) => p.maxLaenge * M));
    const rw = Math.max(4 * M, ...rechts.map((p) => p.maxLaenge * M));
    const sx = x + lw;
    const kaesten: Kasten[] = [];
    const stapeln = (liste: Platz[], seite: boolean) => {
      let y = UFER + 1.2 * M;
      for (const p of liste) {
        const w = p.maxLaenge * M;
        const h = Math.max(p.maxBreite * M, 18);
        kaesten.push({ p, x: seite ? sx - w : sx + STEG, y, w, h, links: seite });
        y += h + ABSTAND;
      }
      return y;
    };
    const h = Math.max(stapeln(links, true), stapeln(rechts, false), UFER + 6 * M) - UFER + 1 * M;
    stege.push({ b, x: sx, y: UFER, w: STEG, h, kaesten });
    tiefe = Math.max(tiefe, UFER + h);
    x = sx + STEG + rw + 4 * M;
  }
  return { stege, breite: Math.max(x - 4 * M + RAND, 400), hoehe: tiefe + 2.5 * M };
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
  ? { breite: hafen.value.breite, hoehe: hafen.value.hoehe }
  : { breite: winterlager.value.breite, hoehe: winterlager.value.hoehe }));

// ---------- Zoom ----------
const huelle = ref<HTMLElement | null>(null);
const zoom = ref(1);
function einpassen() {
  const w = huelle.value?.clientWidth ?? 800;
  zoom.value = Math.min(1, Math.max(0.35, (w - 2) / masse.value.breite));
}
onMounted(() => nextTick(einpassen));
watch(() => [props.anlage, props.bereiche.length], () => nextTick(einpassen));

// ---------- Zeichnen ----------
function zustand(p: Platz) {
  return p.gesperrt ? 'gesperrt' : p.belegung ? 'belegt' : 'frei';
}

function zuLang(p: Platz) {
  return !!p.belegung && p.belegung.laenge > p.maxLaenge;
}

/** Rumpf in Draufsicht; Heck am Steg, Bug zeigt ins Wasser (bzw. nach oben im Winterlager). */
function rumpf(k: Kasten, quer: boolean): string {
  const b = k.p.belegung!;
  const L = b.laenge * M;
  const B = Math.min(Math.max((b.breite || b.laenge / 3.2) * M, 10), (quer ? k.h : k.w) - 3);
  if (quer) {
    const cy = k.y + k.h / 2;
    const heck = k.links ? k.x + k.w - 2 : k.x + 2;
    const r = k.links ? -1 : 1;
    const bug = heck + r * L;
    const schulter = heck + r * L * 0.62;
    return `M ${heck} ${cy - B * 0.42} Q ${heck} ${cy - B / 2} ${heck + r * 4} ${cy - B / 2} L ${schulter} ${cy - B / 2} `
      + `Q ${bug - r * L * 0.08} ${cy - B * 0.42} ${bug} ${cy} Q ${bug - r * L * 0.08} ${cy + B * 0.42} ${schulter} ${cy + B / 2} `
      + `L ${heck + r * 4} ${cy + B / 2} Q ${heck} ${cy + B / 2} ${heck} ${cy + B * 0.42} Z`;
  }
  const cx = k.x + k.w / 2;
  const B2 = Math.min(Math.max((b.breite || b.laenge / 3.2) * M, 10), k.w - 3);
  const heck = k.y + k.h - 2;
  const bug = heck - L;
  const schulter = heck - L * 0.62;
  return `M ${cx - B2 * 0.42} ${heck} Q ${cx - B2 / 2} ${heck} ${cx - B2 / 2} ${heck - 4} L ${cx - B2 / 2} ${schulter} `
    + `Q ${cx - B2 * 0.42} ${bug + L * 0.08} ${cx} ${bug} Q ${cx + B2 * 0.42} ${bug + L * 0.08} ${cx + B2 / 2} ${schulter} `
    + `L ${cx + B2 / 2} ${heck - 4} Q ${cx + B2 / 2} ${heck} ${cx + B2 * 0.42} ${heck} Z`;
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
      <button type="button" class="btn secondary small" aria-label="Verkleinern" @click="zoom = Math.max(0.3, zoom / 1.25)">−</button>
      <button type="button" class="btn secondary small" @click="einpassen">Einpassen</button>
      <button type="button" class="btn secondary small" aria-label="Vergrößern" @click="zoom = Math.min(3, zoom * 1.25)">+</button>
    </div>
    <div ref="huelle" class="lageplan">
      <svg :width="masse.breite * zoom" :height="masse.hoehe * zoom" :viewBox="`0 0 ${masse.breite} ${masse.hoehe}`" role="img"
        :aria-label="anlage === 'Hafen' ? 'Lageplan Hafen' : 'Lageplan Winterlager'">
        <defs>
          <pattern id="schraffur" width="8" height="8" patternUnits="userSpaceOnUse" patternTransform="rotate(45)">
            <rect width="8" height="8" fill="#fbe9e9" /><line x1="0" y1="0" x2="0" y2="8" stroke="#c0392b" stroke-width="2" />
          </pattern>
          <linearGradient id="wasser" x1="0" y1="0" x2="0" y2="1">
            <stop offset="0" stop-color="#cfe6f3" /><stop offset="1" stop-color="#9fcbe4" />
          </linearGradient>
        </defs>

        <!-- Hafen -->
        <template v-if="anlage === 'Hafen'">
          <rect x="0" y="0" :width="masse.breite" :height="masse.hoehe" fill="url(#wasser)" />
          <rect x="0" y="0" :width="masse.breite" :height="UFER" fill="#e9e4d8" />
          <rect x="0" :y="UFER - 6" :width="masse.breite" height="6" fill="#b9b1a0" />
          <text x="14" y="26" class="lp-ufer">Ufer · Vereinsgelände</text>
          <text x="14" :y="masse.hoehe - 12" class="lp-wasser">Weser ↓ Fahrwasser</text>
          <g v-for="s in hafen.stege" :key="s.b.id">
            <rect :x="s.x" :y="s.y - 6" :width="s.w" :height="s.h + 6" fill="#a47c52" stroke="#7a5a39" rx="2" />
            <text :x="s.x + s.w / 2" :y="s.y + s.h + 16" text-anchor="middle" class="lp-steg">{{ s.b.name }}</text>
            <g v-for="k in s.kaesten" :key="k.p.id" class="lp-platz" :class="[zustand(k.p), { markiert: markiert === k.p.id }]"
              tabindex="0" role="button" @click="emit('waehlen', k.p.id)" @keydown.enter="emit('waehlen', k.p.id)">
              <title>{{ tipp(k.p) }}</title>
              <rect :x="k.x" :y="k.y" :width="k.w" :height="k.h" class="lp-kasten" />
              <line v-if="k.p.platzart === 'Ausleger' || k.p.platzart === 'Fingersteg'" :x1="k.links ? k.x : k.x + k.w * 0.15"
                :x2="k.links ? k.x + k.w * 0.85 : k.x + k.w" :y1="k.y + k.h + ABSTAND / 2" :y2="k.y + k.h + ABSTAND / 2" class="lp-finger" />
              <path v-if="k.p.belegung" :d="rumpf(k, true)" class="lp-rumpf" :class="{ zulang: zuLang(k.p) }" />
              <text :x="k.links ? k.x + 4 : k.x + k.w - 4" :y="k.y + 11" :text-anchor="k.links ? 'start' : 'end'" class="lp-nr">{{ k.p.nummer }}</text>
              <text v-if="k.p.belegung && k.h >= 24" :x="k.links ? k.x + k.w - 8 : k.x + 8" :y="k.y + k.h / 2 + 3.5"
                :text-anchor="k.links ? 'end' : 'start'" class="lp-boot">{{ kurz(k.p.belegung.boot, Math.min(k.w, k.p.belegung.laenge * M) * 0.62 - 6) }}</text>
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
              <path v-if="k.p.belegung" :d="rumpf(k, false)" class="lp-rumpf" :class="{ zulang: zuLang(k.p) }" />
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
.lp-rumpf { fill: var(--navy); stroke: #fff; stroke-width: 1; }
.lp-rumpf.zulang { stroke: var(--bad); stroke-width: 2.5; }
.lp-nr { font-size: 10px; fill: #24323f; font-weight: 700; pointer-events: none; }
.lp-platz.belegt .lp-nr { fill: #24323f; }
.lp-boot { font-size: 10px; fill: #fff; pointer-events: none; }
</style>
