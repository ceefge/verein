<script setup lang="ts">
import { computed, onMounted, ref } from 'vue';
import { api } from '@/api/client';
import type { KommentarFeed } from '@/api/types';
import KommentarDialog from '@/components/KommentarDialog.vue';
import { hilfeAbschnitt } from '@/hilfe/inhalt';

/** Alle [K]-Kommentare, neueste zuerst – z. B. um Rückmeldungen zu sammeln. */
const PFAD: Record<string, string> = {
  start: '/', termine: '/termine', chat: '/chat', mitglieder: '/mitglieder', hafen: '/hafen', arbeitsstunden: '/arbeitsstunden',
  beitraege: '/beitraege', verwaltung: '/verwaltung', gruppen: '/verwaltung/gruppen', beitragsgruppen: '/verwaltung/beitragsgruppen',
  benutzer: '/verwaltung/benutzer', module: '/verwaltung/module', postausgang: '/verwaltung/postausgang', profil: '/profil',
};
const zeilen = ref<KommentarFeed[]>([]);
const fehler = ref('');
const filter = ref('');
const offen = ref<{ thema: string; titel: string } | null>(null);
const fmt = new Intl.DateTimeFormat('de-DE', { dateStyle: 'short', timeStyle: 'short' });

const seite = (thema: string) => (thema.startsWith('seite:') ? thema.slice(6) : '');
const titel = (thema: string) => hilfeAbschnitt(seite(thema))?.titel ?? thema;
const themen = computed(() => [...new Set(zeilen.value.map((z) => z.thema))].sort((a, b) => titel(a).localeCompare(titel(b))));
const sichtbar = computed(() => zeilen.value.filter((z) => !filter.value || z.thema === filter.value));

async function laden() {
  try {
    zeilen.value = await api.kommentareAlle();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}
onMounted(laden);
</script>

<template>
  <div class="container medium">
    <h1>Kommentare</h1>
    <p class="muted">Alle Kommentare aus den [K]-Symbolen, neueste zuerst. Ein Klick öffnet das Gespräch.</p>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div class="row" style="margin-bottom: .75rem">
      <label for="k-filter" style="margin: 0">Menüpunkt</label>
      <select id="k-filter" v-model="filter" style="width: auto">
        <option value="">alle ({{ zeilen.length }})</option>
        <option v-for="t in themen" :key="t" :value="t">{{ titel(t) }} ({{ zeilen.filter((z) => z.thema === t).length }})</option>
      </select>
    </div>
    <p v-if="!sichtbar.length" class="muted">Noch keine Kommentare.</p>
    <div v-for="z in sichtbar" :key="z.id" class="card k-zeile" role="button" tabindex="0"
      @click="offen = { thema: z.thema, titel: titel(z.thema) }" @keydown.enter="offen = { thema: z.thema, titel: titel(z.thema) }">
      <div class="small">
        <strong>{{ z.autor }}</strong>{{ z.eigener ? ' (du)' : '' }} · {{ fmt.format(new Date(z.erstelltAm)) }}
        · {{ z.antwort ? 'Antwort zu' : 'zu' }}
        <RouterLink v-if="PFAD[seite(z.thema)]" :to="PFAD[seite(z.thema)]!" @click.stop>{{ titel(z.thema) }}</RouterLink>
        <template v-else>{{ titel(z.thema) }}</template>
      </div>
      <p style="margin: .3rem 0 0; white-space: pre-wrap; overflow-wrap: anywhere">{{ z.text }}</p>
    </div>
    <KommentarDialog v-if="offen" :thema="offen.thema" :titel="offen.titel" @schliessen="offen = null; laden()" />
  </div>
</template>

<style scoped>
.k-zeile { margin-bottom: .5rem; padding: .7rem 1rem; cursor: pointer; }
.k-zeile:hover { background: var(--sky); }
</style>
