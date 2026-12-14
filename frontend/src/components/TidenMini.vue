<script setup lang="ts">
import { computed } from 'vue';
import type { KartenStation } from '@/api/types';

/**
 * Wasserstand über 24 Stunden als kleine Kurve (Karte): Hochwasser als dunkler, Niedrigwasser als heller Punkt, „jetzt“ rot
 * gestrichelt. Mit ab (gewählter Zeitpunkt der Wind-/Strömungspfeile, ms) beginnt das Fenster drei Stunden davor und der
 * Zeitpunkt ist als dunkle Linie markiert. Mit achse zusätzlich Uhrzeiten alle sechs Stunden und die Höhen der Scheitel.
 */
const props = defineProps<{ station: KartenStation; breite?: number; hoehe?: number; achse?: boolean; ab?: number | null }>();

const B = computed(() => props.breite ?? 64);
const H = computed(() => props.hoehe ?? 20);
const RAND = computed(() => (props.achse ? { o: 12, u: 14 } : { o: 2, u: 2 }));
const ZONE = 'Europe/Berlin';

const FENSTER = 24 * 3_600_000;
const datenStart = computed(() => Date.parse(props.station.start));
const datenEnde = computed(() => datenStart.value + (props.station.cm.length - 1) * props.station.schrittMinuten * 60_000);
/** Sichtbares Fenster: 24 h ab drei Stunden vor dem gewählten Zeitpunkt (bzw. ab jetzt), innerhalb der Daten. */
const startMs = computed(() => {
  const wunsch = props.ab != null ? props.ab - 3 * 3_600_000 : datenStart.value;
  return Math.max(datenStart.value, Math.min(wunsch, datenEnde.value - FENSTER));
});
const dauerMs = computed(() => Math.min(FENSTER, datenEnde.value - datenStart.value));
const endeMs = computed(() => startMs.value + dauerMs.value);

const bereich = computed(() => {
  const schritt = props.station.schrittMinuten * 60_000;
  const werte = [
    ...props.station.cm.filter((v, i): v is number => v != null && datenStart.value + i * schritt >= startMs.value - schritt
      && datenStart.value + i * schritt <= endeMs.value + schritt),
    ...scheitelRoh.value.map((e) => e.cm),
  ];
  if (!werte.length) return null;
  const min = Math.min(...werte);
  const max = Math.max(...werte);
  return { min, max: max - min < 20 ? min + 20 : max };
});

function x(ms: number) {
  return ((ms - startMs.value) / dauerMs.value) * B.value;
}
function y(cm: number) {
  const b = bereich.value!;
  return RAND.value.o + (1 - (cm - b.min) / (b.max - b.min)) * (H.value - RAND.value.o - RAND.value.u);
}

const linie = computed(() => {
  if (!bereich.value) return '';
  const schritt = props.station.schrittMinuten * 60_000;
  let d = '';
  let neu = true;
  props.station.cm.forEach((v, i) => {
    const t = datenStart.value + i * schritt;
    if (t < startMs.value - schritt || t > endeMs.value + schritt) return;
    if (v == null) {
      neu = true;
      return;
    }
    d += `${neu ? 'M' : 'L'}${x(t).toFixed(1)} ${y(v).toFixed(1)}`;
    neu = false;
  });
  return d;
});

const scheitelRoh = computed(() => props.station.ereignisse
  .map((e) => ({ ...e, ms: Date.parse(e.zeit) }))
  .filter((e) => e.ms >= startMs.value && e.ms <= endeMs.value));
const scheitel = computed(() => (bereich.value ? scheitelRoh.value : []));

/** „Jetzt“ nur, wenn im Fenster; der gewählte Zeitpunkt nur, wenn er nicht „jetzt“ ist. */
const jetzt = computed(() => {
  const t = Date.now();
  return t >= startMs.value - 60_000 && t <= endeMs.value ? Math.max(0, x(t)) : null;
});
const gewaehlt = computed(() => (props.ab != null && Math.abs(props.ab - Date.now()) > 30 * 60_000 && props.ab >= startMs.value && props.ab <= endeMs.value
  ? x(props.ab) : null));

const striche = computed(() => {
  if (!props.achse) return [];
  const erg: { x: number; text: string }[] = [];
  const h = 3_600_000;
  for (let t = Math.ceil(startMs.value / (6 * h)) * 6 * h; t <= startMs.value + dauerMs.value; t += 6 * h)
    erg.push({ x: x(t), text: new Date(t).toLocaleTimeString('de-DE', { timeZone: ZONE, hour: '2-digit', minute: '2-digit' }) });
  return erg;
});

function meter(cm: number) {
  return (cm / 100).toLocaleString('de-DE', { minimumFractionDigits: 1, maximumFractionDigits: 1 });
}
</script>

<template>
  <svg class="tiden-mini" :width="B" :height="H" :viewBox="`0 0 ${B} ${H}`" role="img"
    :aria-label="`Wasserstand ${station.name}, 24 Stunden`">
    <template v-if="bereich">
      <line v-for="s in striche" :key="s.x" :x1="s.x" :x2="s.x" :y1="RAND.o" :y2="H - RAND.u" class="gitter" />
      <text v-for="s in striche" :key="`t${s.x}`" :x="s.x" :y="H - 2" class="achse" text-anchor="middle">{{ s.text }}</text>
      <path :d="linie" class="kurve" />
      <line v-if="jetzt != null" :x1="jetzt" :x2="jetzt" :y1="RAND.o - 1" :y2="H - RAND.u + 1" class="jetzt" />
      <line v-if="gewaehlt != null" :x1="gewaehlt" :x2="gewaehlt" :y1="RAND.o - 2" :y2="H - RAND.u + 2" class="gewaehlt" />
      <template v-for="e in scheitel" :key="e.zeit">
        <circle :cx="x(e.ms)" :cy="y(e.cm)" :r="achse ? 3 : 2" :class="e.art === 'HW' ? 'hw' : 'nw'" />
        <text v-if="achse" :x="x(e.ms)" :y="e.art === 'HW' ? y(e.cm) - 5 : y(e.cm) + 11" class="wert" text-anchor="middle">{{ meter(e.cm) }}</text>
      </template>
    </template>
  </svg>
</template>

<style scoped>
.tiden-mini { display: block; overflow: visible; }
.kurve { fill: none; stroke: #2a6f9b; stroke-width: 1.5; stroke-linejoin: round; }
.jetzt { stroke: var(--red); stroke-width: 1; stroke-dasharray: 2 2; }
.gewaehlt { stroke: var(--navy); stroke-width: 1.5; }
.hw { fill: var(--navy); }
.nw { fill: #fff; stroke: var(--navy); stroke-width: 1; }
.gitter { stroke: var(--line); stroke-width: 1; }
.achse { font-size: 9px; fill: var(--muted); }
.wert { font-size: 9px; fill: var(--navy); font-variant-numeric: tabular-nums; }
</style>
