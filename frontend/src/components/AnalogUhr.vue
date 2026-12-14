<script setup lang="ts">
import { computed } from 'vue';

/**
 * Analoge Uhr für die Karte: zeigt, zu welchem Zeitpunkt Wind und Strömung gerade dargestellt sind (deutsche Zeit), darunter
 * Wochentag und Uhrzeit bzw. „jetzt“. Nachts (vor 6 und ab 18 Uhr) mit dunklem Zifferblatt.
 */
const props = defineProps<{ zeit: number; jetzt?: boolean; groesse?: number }>();
const ZONE = 'Europe/Berlin';
const G = computed(() => props.groesse ?? 64);

const teile = computed(() => {
  const f = new Intl.DateTimeFormat('de-DE', { timeZone: ZONE, hour: 'numeric', minute: 'numeric', hourCycle: 'h23' }).formatToParts(new Date(props.zeit));
  const h = Number(f.find((p) => p.type === 'hour')?.value ?? 0);
  const m = Number(f.find((p) => p.type === 'minute')?.value ?? 0);
  return { h, m };
});
const nacht = computed(() => teile.value.h < 6 || teile.value.h >= 18);
const stundeGrad = computed(() => ((teile.value.h % 12) + teile.value.m / 60) * 30);
const minuteGrad = computed(() => teile.value.m * 6);
const text = computed(() => new Intl.DateTimeFormat('de-DE', { timeZone: ZONE, weekday: 'short', hour: '2-digit', minute: '2-digit' })
  .format(new Date(props.zeit)));
const striche = Array.from({ length: 12 }, (_, i) => i * 30);
</script>

<template>
  <div class="analog-uhr" :class="{ nacht }" :title="`Dargestellter Zeitpunkt: ${text}`" role="img" :aria-label="`Dargestellter Zeitpunkt: ${text}`">
    <svg :width="G" :height="G" viewBox="-50 -50 100 100" aria-hidden="true">
      <circle r="46" class="blatt" />
      <line v-for="g in striche" :key="g" :transform="`rotate(${g})`" y1="-42" :y2="g % 90 === 0 ? -33 : -37" class="strich" />
      <line :transform="`rotate(${stundeGrad})`" y1="6" y2="-24" class="stunde" />
      <line :transform="`rotate(${minuteGrad})`" y1="8" y2="-36" class="minute" />
      <circle r="3.5" class="mitte" />
    </svg>
    <div class="uhr-text">{{ jetzt ? 'jetzt' : text }}</div>
  </div>
</template>

<style scoped>
.analog-uhr { display: flex; flex-direction: column; align-items: center; background: rgba(255, 255, 255, .85); border-radius: .5rem;
  padding: .2rem .3rem; box-shadow: 0 1px 3px rgba(0, 0, 0, .25); pointer-events: none; }
.blatt { fill: #fff; stroke: var(--navy, #0b2a40); stroke-width: 3; }
.nacht .blatt { fill: #1d2b3a; }
.strich { stroke: var(--navy, #0b2a40); stroke-width: 3; stroke-linecap: round; }
.nacht .strich { stroke: #cfd8dc; }
.stunde { stroke: var(--navy, #0b2a40); stroke-width: 6; stroke-linecap: round; }
.minute { stroke: var(--navy, #0b2a40); stroke-width: 3.5; stroke-linecap: round; }
.nacht .stunde, .nacht .minute { stroke: #fff; }
.mitte { fill: var(--red, #c62828); }
.uhr-text { font-size: .75rem; font-weight: 600; color: var(--navy, #0b2a40); font-variant-numeric: tabular-nums; white-space: nowrap; }
</style>
