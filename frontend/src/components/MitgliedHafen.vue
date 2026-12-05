<script setup lang="ts">
import { ref, watch } from 'vue';
import { api } from '@/api/client';
import type { MeinHafen } from '@/api/types';
import { fmtTag, fmtZahl, heuteIso } from '@/format';
import { useAuthStore } from '@/stores/auth';

/** Boote, Liege- und Winterlagerplätze sowie Wartelisteneinträge eines Mitglieds. */
const props = defineProps<{ mitgliedId: string | 'ich' }>();
const auth = useAuthStore();
const daten = ref<MeinHafen | null>(null);
const fehler = ref('');
const heute = heuteIso();

watch(() => props.mitgliedId, async () => {
  fehler.value = '';
  try {
    daten.value = await api.hafenMitglied(props.mitgliedId);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}, { immediate: true });

const aktuell = (b: { von: string; bis: string | null }) => b.von <= heute && (!b.bis || b.bis >= heute);
</script>

<template>
  <div>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <template v-if="daten">
      <h3 style="margin-top: 0">Boote</h3>
      <p v-if="daten.boote.length === 0" class="muted">Kein Boot eingetragen.</p>
      <div class="grid">
        <div v-for="b in daten.boote" :key="b.id" class="card">
          <strong>{{ b.name }}</strong> <span class="muted">{{ b.typ }}</span>
          <div class="small">{{ fmtZahl(b.laenge, 'm') }} × {{ fmtZahl(b.breite, 'm') }}, Tiefgang {{ fmtZahl(b.tiefgang, 'm') }}{{ b.kiel ? ', Kiel' : '' }}
            <template v-if="b.gewichtKg">, {{ fmtZahl(b.gewichtKg, 'kg') }}</template></div>
          <div v-if="b.kennzeichen" class="small muted">{{ b.kennzeichen }}</div>
          <div><span v-for="p in b.plaetze" :key="p" class="tag">{{ p }}</span></div>
        </div>
      </div>
      <h3>Plätze</h3>
      <div class="table-wrap">
        <table>
          <thead><tr><th>Anlage</th><th>Platz</th><th>Boot</th><th>Zeitraum</th><th>Art</th></tr></thead>
          <tbody>
            <tr v-for="b in daten.belegungen" :key="b.id" :style="aktuell(b) ? 'font-weight: 600' : 'color: var(--muted)'">
              <td>{{ b.anlage }}</td>
              <td>{{ b.bereich }} {{ b.platz }}</td>
              <td>{{ b.boot }}</td>
              <td>{{ fmtTag(b.von) }} – {{ b.bis ? fmtTag(b.bis) : 'unbefristet' }}</td>
              <td>{{ b.art }}</td>
            </tr>
            <tr v-if="daten.belegungen.length === 0"><td colspan="5" class="muted">Keine Plätze.</td></tr>
          </tbody>
        </table>
      </div>
      <template v-if="daten.warteliste.length">
        <h3>Warteliste</h3>
        <ul class="liste">
          <li v-for="w in daten.warteliste" :key="w.id">
            {{ w.anlage }} seit {{ fmtTag(w.eingang) }} –
            <template v-if="w.status === 'Wartend'"><strong>Platz {{ w.rang }}</strong> in der Warteliste</template>
            <template v-else>{{ w.status === 'Vergeben' ? 'erledigt (Platz vergeben)' : 'zurückgezogen' }}</template>
          </li>
        </ul>
      </template>
      <p v-if="auth.hat('hafen.lesen')" class="small" style="margin-top: 1rem"><RouterLink to="/hafen">Zum Hafen →</RouterLink></p>
    </template>
  </div>
</template>
