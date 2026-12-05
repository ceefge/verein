<script setup lang="ts">
import { useVerwaltung } from '@/verwaltung';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';

const eintraege = useVerwaltung();
</script>

<template>
  <div class="container">
    <h1>Verwaltung<SeitenKnoepfe /></h1>
    <p v-if="eintraege.length === 0" class="muted">Für die Verwaltung fehlen dir die Rechte.</p>
    <div class="karten">
      <RouterLink v-for="e in eintraege" :key="e.pfad" :to="e.pfad" class="card karte">
        <strong>{{ e.titel }}</strong>
        <p class="small muted" style="margin: .3rem 0 0">{{ e.text }}</p>
      </RouterLink>
    </div>
  </div>
</template>
