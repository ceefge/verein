<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import { api } from '@/api/client';
import type { Boot, MeinHafen } from '@/api/types';
import BootFormular from '@/components/BootFormular.vue';
import BootKnopf from '@/components/BootKnopf.vue';
import { BOOTSART, fmtTag, fmtZahl, heuteIso } from '@/format';
import { useRouter } from 'vue-router';
import { useAuthStore } from '@/stores/auth';

/** Boote, Liege- und Winterlagerplätze sowie Wartelisteneinträge eines Mitglieds. */
const props = defineProps<{ mitgliedId: string | 'ich'; eigner?: { id: string; name: string } }>();
const auth = useAuthStore();
const router = useRouter();
const daten = ref<MeinHafen | null>(null);
const fehler = ref('');
const heute = heuteIso();

const meldung = ref('');
const darf = computed(() => auth.hat('boote.bearbeiten') && !!props.eigner);
const formular = ref<{ boot: Boot | null } | null>(null);

async function laden() {
  fehler.value = '';
  try {
    daten.value = await api.hafenMitglied(props.mitgliedId);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

watch(() => props.mitgliedId, laden, { immediate: true });

async function gespeichert(name: string) {
  meldung.value = `Boot „${name}“ gespeichert.`;
  formular.value = null;
  await laden();
}

const aktuell = (b: { von: string; bis: string | null }) => b.von <= heute && (!b.bis || b.bis >= heute);
</script>

<template>
  <div>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <template v-if="daten">
      <div v-if="meldung" class="alert ok">{{ meldung }}</div>
      <div class="row" style="justify-content: space-between">
        <h3 style="margin-top: 0">Boote</h3>
        <button v-if="darf && !formular" type="button" class="btn small" @click="formular = { boot: null }">Boot anlegen</button>
      </div>
      <BootFormular v-if="formular && eigner" :key="formular.boot?.id ?? 'neu'" :boot="formular.boot" :eigner="eigner"
        @gespeichert="gespeichert" @abbrechen="formular = null" />
      <p v-if="daten.boote.length === 0 && !formular" class="muted">Kein Boot eingetragen.</p>
      <div class="grid">
        <div v-for="b in daten.boote" :key="b.id" class="card klickbar" title="Boot öffnen" @click="router.push(`/boote/${b.id}`)">
          <div class="row" style="align-items: baseline"><strong>{{ b.name }}</strong> <span class="muted">{{ b.typ }}</span><span class="spacer"></span>
            <span v-if="b.offeneSchaeden" class="tag bad">⚠ {{ b.offeneSchaeden }}</span>
            <BootKnopf :boot-id="b.id" :name="b.name" :anzahl="b.notizen" /></div>
          <div class="small">{{ fmtZahl(b.laenge, 'm') }} × {{ fmtZahl(b.breite, 'm') }}, Tiefgang {{ fmtZahl(b.tiefgang, 'm') }} · {{ BOOTSART[b.art]?.text }}
            <template v-if="b.gewichtKg">, {{ fmtZahl(b.gewichtKg, 'kg') }}</template></div>
          <div v-if="b.kennzeichen" class="small muted">{{ b.kennzeichen }}</div>
          <div><span v-for="p in b.plaetze" :key="p" class="tag">{{ p }}</span>
            <span v-if="b.liegeort" class="small muted">{{ b.plaetze.length ? ' · ' : '' }}{{ b.liegeort }}</span></div>
        </div>
      </div>
      <template v-if="daten.betreut.length">
        <h3>Bootsmann für Vereinsboote</h3>
        <div class="grid">
          <div v-for="b in daten.betreut" :key="b.id" class="card klickbar" title="Boot öffnen" @click="router.push(`/boote/${b.id}`)">
            <div class="row" style="align-items: baseline"><strong>{{ b.name }}</strong> <span class="muted">{{ b.typ }}</span><span class="spacer"></span>
              <span v-if="b.offeneSchaeden" class="tag bad">⚠ {{ b.offeneSchaeden }}</span>
              <BootKnopf :boot-id="b.id" :name="b.name" :anzahl="b.notizen" /></div>
            <div class="small">Bootsleute: {{ b.bootsleute.join(', ') }}</div>
            <div><span v-for="p in b.plaetze" :key="p" class="tag">{{ p }}</span></div>
          </div>
        </div>
      </template>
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
