<script setup lang="ts">
import { computed } from 'vue';
import type { KartenStation } from '@/api/types';

/**
 * Wasserstand der nächsten 24 Stunden als kleine Kurve (Karte im Tidenkalender): Hochwasser als dunkler, Niedrigwasser als
 * heller Punkt, links „jetzt“. Mit achse zusätzlich Uhrzeiten alle sechs Stunden und die Höhen der Scheitel.
 */
const props = defineProps<{ station: KartenStation; breite?: number; hoehe?: number; achse?: boolean }>();

const B = computed(() => props.breite ?? 64);
const H = computed(() => props.hoehe ?? 20);
const RAND = computed(() => (props.achse ? { o: 12, u: 14 } : { o: 2, u: 2 }));
const ZONE = 'Europe/Berlin';

const startMs = computed(() => Date.parse(props.station.start));
const dauerMs = computed(() => (props.station.cm.length - 1) * props.station.schrittMinuten * 60_000);

const bereich = computed(() => {
  const werte = [...props.station.cm.filter((v): v is number => v != null), ...props.station.ereignisse.map((e) => e.cm)];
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
    if (v == null) {
      neu = true;
      return;
    }
    d += `${neu ? 'M' : 'L'}${x(startMs.value + i * schritt).toFixed(1)} ${y(v).toFixed(1)}`;
    neu = false;
  });
  return d;
});

const scheitel = computed(() => (bereich.value ? props.station.ereignisse : [])
  .map((e) => ({ ...e, ms: Date.parse(e.zeit) }))
  .filter((e) => e.ms >= startMs.value && e.ms <= startMs.value + dauerMs.value));

const jetzt = computed(() => Math.max(0, Math.min(B.value, x(Date.now()))));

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
    :aria-label="`Wasserstand ${station.name}, nächste 24 Stunden`">
    <template v-if="bereich">
      <line v-for="s in striche" :key="s.x" :x1="s.x" :x2="s.x" :y1="RAND.o" :y2="H - RAND.u" class="gitter" />
      <text v-for="s in striche" :key="`t${s.x}`" :x="s.x" :y="H - 2" class="achse" text-anchor="middle">{{ s.text }}</text>
      <path :d="linie" class="kurve" />
      <line :x1="jetzt" :x2="jetzt" :y1="RAND.o - 1" :y2="H - RAND.u + 1" class="jetzt" />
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
.hw { fill: var(--navy); }
.nw { fill: #fff; stroke: var(--navy); stroke-width: 1; }
.gitter { stroke: var(--line); stroke-width: 1; }
.achse { font-size: 9px; fill: var(--muted); }
.wert { font-size: 9px; fill: var(--navy); font-variant-numeric: tabular-nums; }
</style>
