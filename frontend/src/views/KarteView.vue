<script setup lang="ts">
import { defineAsyncComponent, onMounted, ref } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { api } from '@/api/client';
import type { TidenRevier } from '@/api/types';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';
import { revierVonHafen } from '@/karte/auswahl';

/** Die Karte erst laden, wenn sie gebraucht wird (eigenes Bundle). */
const TidenKarte = defineAsyncComponent(() => import('@/components/TidenKarte.vue'));

/**
 * Eigener Menüpunkt „Karte“: Häfen mit Tidenauskunft, Wetter, Wind, Strömung, Seezeichen, Wasserstraßen, Schleusen, Marinas,
 * markierte Orte und Chat-Nachrichten mit Ort. Der hervorgehobene Hafen ist der zuletzt im Tidenkalender (oder hier) gewählte;
 * „Tabelle“ bzw. „Tagesverlauf“ im Hafenfenster wechselt zum Tidenkalender.
 */
const SPEICHER = 'verein.tiden.hafen';
const route = useRoute();
const router = useRouter();
/** Markierter Ort, den die Karte beim Öffnen zeigt (aus Chat [O] bzw. „Meine Daten“). */
const zielOrt = typeof route.query.ort === 'string' ? route.query.ort : null;
/** Fahrt eines Bootes (aus der Fahrtenliste am Boot), die die Karte zeigt. */
const zielFahrt = typeof route.query.fahrt === 'string' ? route.query.fahrt : null;
const reviere = ref<TidenRevier[]>([]);
const hafen = ref('');
const fehler = ref('');
const geladen = ref(false);

function ausKarte(id: string, a: 'tabelle' | 'verlauf') {
  localStorage.setItem(SPEICHER, id);
  void router.push({ path: '/tiden', query: { hafen: id, ansicht: a } });
}

function hafenAusKarte(id: string) {
  if (!revierVonHafen(reviere.value, id) || id === hafen.value) return;
  hafen.value = id;
  localStorage.setItem(SPEICHER, id);
}

onMounted(async () => {
  try {
    reviere.value = await api.tidenReviere();
  } catch (e) {
    fehler.value = (e as Error).message;
    return;
  }
  geladen.value = true;
  const alle = reviere.value.flatMap((r) => r.haefen);
  const wunsch = (route.query.hafen as string) || localStorage.getItem(SPEICHER) || '';
  hafen.value = (alle.find((h) => h.id === wunsch) ?? alle[0])?.id ?? '';
  if (zielOrt || zielFahrt) void router.replace({ path: '/karte' });
});
</script>

<template>
  <div class="container wide">
    <h1>Karte<SeitenKnoepfe /></h1>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <TidenKarte v-if="hafen" :hafen="hafen" :ort="zielOrt" :fahrt="zielFahrt" @waehlen="ausKarte" @hafen="hafenAusKarte" />
    <p v-else-if="geladen" class="muted">Die Häfen mit Tidenauskunft werden gerade vorbereitet – bitte gleich noch einmal laden.</p>
    <p v-else-if="!fehler" class="muted">Lade …</p>
  </div>
</template>
