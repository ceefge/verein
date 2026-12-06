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
  </nav>
</template>

<script setup lang="ts">
import { useRoute } from 'vue-router';

const route = useRoute();
</script>
