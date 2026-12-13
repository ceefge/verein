<script setup lang="ts">
import { computed } from 'vue';
import type { WetterTag } from '@/api/types';
import WetterSymbol from '@/components/WetterSymbol.vue';

/**
 * Wetter eines Tages in einer Zeile: Symbol, Höchst-/Tiefsttemperatur, Niederschlag (mit Wahrscheinlichkeit) und Wind
 * (Pfeil in Zugrichtung, Beaufort; Knoten und Böen daneben bzw. – kompakt – im Tooltip).
 */
const props = defineProps<{ tag: WetterTag; kompakt?: boolean }>();

function zahl(x: number | null | undefined, stellen = 0) {
  return x == null ? '–' : x.toLocaleString('de-DE', { minimumFractionDigits: stellen, maximumFractionDigits: stellen });
}

const regen = computed(() => {
  const mm = props.tag.regenMm;
  if (mm == null) return '–';
  return mm < 0.05 ? '0' : zahl(mm, mm >= 10 ? 0 : 1);
});

const titel = computed(() => {
  const t = props.tag;
  const teile = [t.beschreibung || 'Wetter'];
  teile.push(`${zahl(t.tempMax)} °C / ${zahl(t.tempMin)} °C`);
  teile.push(`Niederschlag ${regen.value} mm${t.regenRisiko != null ? ` (Wahrscheinlichkeit ${t.regenRisiko} %)` : ''}`);
  if (t.windBft != null)
    teile.push(`Wind tagsüber ${t.richtung ?? ''} ${t.windBft} Bft (${t.windKn} kn)${t.boeBft != null ? `, Böen bis ${t.boeBft} Bft (${t.boeKn} kn)` : ''}`);
  return teile.join(' · ');
});
</script>

<template>
  <span class="wk" :class="{ kompakt }" :title="titel">
    <WetterSymbol :symbol="tag.symbol" :titel="tag.beschreibung" :groesse="kompakt ? '1.35em' : '1.6em'" />
    <span class="temp"><strong>{{ zahl(tag.tempMax) }}°</strong>/{{ zahl(tag.tempMin) }}°</span>
    <span class="regen" :class="{ trocken: regen === '0' }">
      <svg viewBox="0 0 10 14" width=".6em" height=".85em" aria-hidden="true"><path d="M5 1C3.5 4 1 6.5 1 9a4 4 0 0 0 8 0C9 6.5 6.5 4 5 1z" /></svg>
      {{ regen }} mm<small v-if="!kompakt && tag.regenRisiko != null"> {{ tag.regenRisiko }} %</small>
    </span>
    <span v-if="tag.windBft != null" class="wind">
      <span v-if="tag.richtungGrad != null" class="pfeil" aria-hidden="true" :style="{ transform: `rotate(${tag.richtungGrad + 180}deg)` }">↑</span>
      <span v-if="!kompakt && tag.richtung">{{ tag.richtung }}</span>
      {{ tag.windBft }}<template v-if="!kompakt"> Bft</template><small v-if="!kompakt"> {{ tag.windKn }} kn<template v-if="tag.boeKn != null">, Böen {{ tag.boeKn }}</template></small>
    </span>
  </span>
</template>

<style scoped>
.wk { display: inline-flex; align-items: center; flex-wrap: wrap; gap: .1rem .55rem; font-variant-numeric: tabular-nums; font-weight: normal; }
.wk small { color: var(--muted); font-size: .78em; }
.temp strong { font-weight: 700; color: var(--navy); }
.regen svg { fill: #2a7fd4; vertical-align: -.05em; }
.regen.trocken { color: var(--muted); }
.regen.trocken svg { fill: #b9c6d1; }
.pfeil { display: inline-block; color: var(--navy); font-weight: 700; line-height: 1; }
.wind { white-space: nowrap; }
.kompakt { gap: 0 .35rem; font-size: .78rem; max-width: 6.2rem; }
</style>
