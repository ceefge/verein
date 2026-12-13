<script setup lang="ts">
/**
 * Kleines Wettersymbol (inline SVG) für die Vorhersage des DWD im Tidenkalender. Symbole: klar, heiter, wolkig, bedeckt,
 * nebel, spruehregen, regen, schauer, gewitter, schnee, schneeregen.
 */
defineProps<{ symbol: string; titel?: string; groesse?: string }>();

const WOLKE = 'M7 19h10.5a4 4 0 0 0 .6-7.95A5.5 5.5 0 0 0 7.3 10 4.5 4.5 0 0 0 7 19z';
</script>

<template>
  <svg class="wetter-symbol" viewBox="0 0 24 24" :width="groesse ?? '1.6em'" :height="groesse ?? '1.6em'" role="img"
    :aria-label="titel ?? symbol">
    <title v-if="titel">{{ titel }}</title>
    <!-- Sonne: ganz bei klar, klein hinter der Wolke bei heiter/wolkig/schauer -->
    <g v-if="symbol === 'klar'" class="sonne">
      <circle cx="12" cy="12" r="4.5" />
      <path d="M12 2v3M12 19v3M2 12h3M19 12h3M4.9 4.9l2.1 2.1M17 17l2.1 2.1M4.9 19.1 7 17M17 7l2.1-2.1" />
    </g>
    <g v-else-if="symbol === 'heiter' || symbol === 'wolkig' || symbol === 'schauer'" class="sonne"
      :transform="symbol === 'heiter' ? 'translate(-2 -2)' : symbol === 'wolkig' ? 'translate(1 -3) scale(.8)' : 'translate(-3 -4) scale(.8)'">
      <circle cx="10" cy="10" r="4" />
      <path d="M10 2.5v2M2.5 10h2M4.7 4.7l1.4 1.4M15.3 4.7l-1.4 1.4M4.7 15.3l1.4-1.4" />
    </g>
    <!-- Wolke(n) -->
    <template v-if="symbol !== 'klar' && symbol !== 'nebel'">
      <path v-if="symbol === 'bedeckt'" class="wolke dunkel" :d="WOLKE" transform="translate(3 -4) scale(.8)" />
      <path class="wolke" :class="{ dunkel: ['regen', 'gewitter', 'bedeckt', 'schneeregen', 'schnee', 'spruehregen'].includes(symbol) }" :d="WOLKE"
        :transform="symbol === 'heiter' ? 'translate(5 4) scale(.75)' : ['klar', 'heiter', 'wolkig', 'bedeckt'].includes(symbol) ? 'translate(0 1)' : 'translate(0 -3)'" />
    </template>
    <g v-if="symbol === 'nebel'" class="nebel">
      <path d="M3 8h18M5 12h14M3 16h18M6 20h12" />
    </g>
    <g v-if="symbol === 'regen' || symbol === 'schauer'" class="regen">
      <path d="M8 18.5l-1 3M12 18.5l-1 3M16 18.5l-1 3" />
    </g>
    <g v-if="symbol === 'spruehregen'" class="tropfen">
      <circle cx="8" cy="19.5" r=".9" /><circle cx="12" cy="21" r=".9" /><circle cx="16" cy="19.5" r=".9" />
    </g>
    <path v-if="symbol === 'gewitter'" class="blitz" d="M12.5 15l-3 4.5h3l-1.5 4 4.5-5.5h-3l1.5-3z" />
    <g v-if="symbol === 'schnee' || symbol === 'schneeregen'" class="flocke">
      <path d="M9 18v4M7.3 19l3.4 2M7.3 21l3.4-2" />
      <path v-if="symbol === 'schnee'" d="M15 18v4M13.3 19l3.4 2M13.3 21l3.4-2" />
    </g>
    <path v-if="symbol === 'schneeregen'" class="regen" d="M16 18.5l-1 3" />
  </svg>
</template>

<style scoped>
.wetter-symbol { vertical-align: middle; flex: none; overflow: visible; }
.sonne { fill: #f6b40e; stroke: #f6b40e; stroke-width: 1.6; stroke-linecap: round; }
.wolke { fill: #fff; stroke: #8a99a6; stroke-width: 1.3; stroke-linejoin: round; }
.wolke.dunkel { fill: #dfe5ea; stroke: #6c7b88; }
.nebel { stroke: #8a99a6; stroke-width: 1.8; stroke-linecap: round; }
.regen { stroke: #2a7fd4; stroke-width: 1.6; stroke-linecap: round; fill: none; }
.tropfen { fill: #2a7fd4; }
.blitz { fill: #f6b40e; stroke: #c98f00; stroke-width: .6; stroke-linejoin: round; }
.flocke { stroke: #5aa7e6; stroke-width: 1.3; stroke-linecap: round; fill: none; }
</style>
