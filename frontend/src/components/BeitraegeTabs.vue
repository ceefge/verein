<template>
  <nav class="tabs">
    <RouterLink to="/beitraege" class="tab" exact-active-class="aktiv">Forderungen &amp; Zahlungen</RouterLink>
    <RouterLink to="/beitraege/rechnungen" class="tab" :class="{ aktiv: route.path === '/beitraege/rechnungen' && route.query.art !== 'Liegeplatz' }">
      Beitragsrechnungen
    </RouterLink>
    <RouterLink :to="{ path: '/beitraege/rechnungen', query: { art: 'Liegeplatz' } }" class="tab"
      :class="{ aktiv: route.path === '/beitraege/rechnungen' && route.query.art === 'Liegeplatz' }">
      Liegeplatzrechnungen
    </RouterLink>
    <RouterLink to="/beitraege/mahnungen" class="tab" exact-active-class="aktiv">Mahnungen</RouterLink>
    <RouterLink to="/beitraege/lastschrift" class="tab" exact-active-class="aktiv">
      Lastschrift<span v-if="zuPruefen" class="badge" title="Online erteilte Mandate zu prüfen">{{ zuPruefen }}</span>
    </RouterLink>
  </nav>
</template>

<script setup lang="ts">
import { onMounted, ref } from 'vue';
import { useRoute } from 'vue-router';
import { sepaApi } from '@/api/sepa';

const route = useRoute();
/** Anzahl online erteilter Mandate, die der Kassenwart noch prüfen muss. */
const zuPruefen = ref(0);
onMounted(async () => {
  try {
    zuPruefen.value = (await sepaApi.mandateZuPruefen()).length;
  } catch { /* ohne Recht oder Modul: kein Hinweis */ }
});
</script>
