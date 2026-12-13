<script setup lang="ts">
import type { WetterAbschnitt } from '@/api/types';
import WetterSymbol from '@/components/WetterSymbol.vue';

/** Drei-Stunden-Werte eines Tages aus der DWD-Vorhersage (Beginn der drei Stunden, deutsche Zeit). */
defineProps<{ abschnitte: WetterAbschnitt[] }>();

function uhr(z: string) {
  return new Date(z).toLocaleTimeString('de-DE', { timeZone: 'Europe/Berlin', hour: '2-digit' });
}

function mm(x: number | null) {
  return x == null ? '–' : x < 0.05 ? '0' : x.toLocaleString('de-DE', { maximumFractionDigits: 1 });
}
</script>

<template>
  <ul class="abschnitte">
    <li v-for="a in abschnitte" :key="a.zeit">
      <span class="uhr">{{ uhr(a.zeit) }} Uhr</span>
      <WetterSymbol :symbol="a.symbol" groesse="1.3em" />
      <span class="t">{{ a.temp ?? '–' }}°</span>
      <span class="r">{{ mm(a.regenMm) }} mm</span>
      <span v-if="a.windBft != null" class="w" :title="`${a.windKn} kn${a.boeKn != null ? `, Böen ${a.boeKn} kn` : ''}`">
        <span v-if="a.richtungGrad != null" class="pfeil" aria-hidden="true" :style="{ transform: `rotate(${a.richtungGrad + 180}deg)` }">↑</span>
        {{ a.richtung }} {{ a.windBft }} Bft <small>{{ a.windKn }} kn<template v-if="a.boeKn != null">, Böen {{ a.boeKn }}</template></small>
      </span>
    </li>
  </ul>
</template>

<style scoped>
.abschnitte { list-style: none; margin: 0; padding: 0; display: grid; grid-template-columns: repeat(auto-fill, minmax(11.5rem, 1fr)); gap: .2rem .9rem; }
.abschnitte li { display: flex; align-items: center; flex-wrap: wrap; gap: 0 .35rem; font-size: .82rem; font-variant-numeric: tabular-nums; font-weight: normal; }
.uhr { color: var(--muted); min-width: 3.3rem; }
.t { font-weight: 600; color: var(--navy); min-width: 1.8rem; }
.r { color: #2a7fd4; }
.w small { color: var(--muted); }
.pfeil { display: inline-block; color: var(--navy); font-weight: 700; line-height: 1; }
</style>
