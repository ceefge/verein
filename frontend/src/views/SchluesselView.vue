<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { api } from '@/api/client';
import type { Schliessmittel, Tor } from '@/api/types';
import SchliessmittelFormular from '@/components/SchliessmittelFormular.vue';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';
import { fmtTag, SCHLIESSMITTEL_STATUS, schliessmittelName } from '@/format';
import { useAuthStore } from '@/stores/auth';

/** Schlüssel & Chips (Bestand, wer welchen hat) und Tore (wie viele sie öffnen können). */
const auth = useAuthStore();
const route = useRoute();
const router = useRouter();
const darf = computed(() => auth.hat('schluessel.bearbeiten'));
const ansicht = computed({
  get: () => (route.query.ansicht === 'tore' ? 'tore' : 'bestand'),
  set: (a: string) => void router.replace({ query: { ...route.query, ansicht: a === 'bestand' ? undefined : a } }),
});

const tore = ref<Tor[]>([]);
const bestand = ref<Schliessmittel[]>([]);
const fehler = ref('');
const meldung = ref('');
const suche = ref('');
const filter = ref<'alle' | 'ausgegeben' | 'frei' | 'inaktiv'>('alle');
const torFilter = ref('');
const neuesStueck = ref(false);
const neuesTor = reactive({ offen: false, name: '', beschreibung: '' });
let timer: ReturnType<typeof setTimeout> | undefined;

async function ladeTore() {
  tore.value = await api.tore();
}

async function ladeBestand() {
  bestand.value = await api.schluesselBestand({ suche: suche.value.trim() || undefined, tor: torFilter.value || undefined });
}

async function laden() {
  fehler.value = '';
  try {
    await Promise.all([ladeTore(), ladeBestand()]);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

watch([suche, torFilter], () => {
  clearTimeout(timer);
  timer = setTimeout(() => ladeBestand().catch((e) => (fehler.value = (e as Error).message)), 250);
});

const sichtbar = computed(() => bestand.value.filter((s) => {
  switch (filter.value) {
    case 'ausgegeben': return s.inhaber !== null;
    case 'frei': return s.inhaber === null && s.status === 'Aktiv';
    case 'inaktiv': return s.status !== 'Aktiv';
    default: return true;
  }
}));
const anzahl = computed(() => ({
  ausgegeben: bestand.value.filter((s) => s.inhaber).length,
  frei: bestand.value.filter((s) => !s.inhaber && s.status === 'Aktiv').length,
}));

async function torAnlegen() {
  fehler.value = '';
  meldung.value = '';
  try {
    const t = await api.torSpeichern(null, { name: neuesTor.name, beschreibung: neuesTor.beschreibung, aktiv: true });
    Object.assign(neuesTor, { offen: false, name: '', beschreibung: '' });
    meldung.value = `Tor „${t.name}“ angelegt.`;
    await ladeTore();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function stueckAngelegt(s: Schliessmittel) {
  neuesStueck.value = false;
  await router.push(`/schluessel/bestand/${s.id}`);
}

onMounted(laden);
</script>

<template>
  <div class="container">
    <h1>Schlüssel &amp; Tore<SeitenKnoepfe /></h1>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>
    <nav class="tabs">
      <button type="button" :class="{ aktiv: ansicht === 'bestand' }" @click="ansicht = 'bestand'">Schlüssel &amp; Chips</button>
      <button type="button" :class="{ aktiv: ansicht === 'tore' }" @click="ansicht = 'tore'">Tore</button>
    </nav>

    <template v-if="ansicht === 'bestand'">
      <div class="row" style="margin-bottom: .75rem">
        <input v-model="suche" placeholder="Nummer, Bezeichnung oder Mitglied" style="max-width: 18rem" />
        <select v-model="torFilter" style="width: auto" aria-label="Tor">
          <option value="">alle Tore</option>
          <option v-for="t in tore" :key="t.id" :value="t.id">öffnet {{ t.name }}</option>
        </select>
        <select v-model="filter" style="width: auto" aria-label="Filter">
          <option value="alle">alle</option>
          <option value="ausgegeben">ausgegeben ({{ anzahl.ausgegeben }})</option>
          <option value="frei">im Bestand ({{ anzahl.frei }})</option>
          <option value="inaktiv">verloren / ausgemustert</option>
        </select>
        <span class="spacer"></span>
        <button v-if="darf && !neuesStueck" type="button" class="btn small" @click="neuesStueck = true">Neuer Schlüssel / Chip</button>
      </div>
      <SchliessmittelFormular v-if="neuesStueck" @gespeichert="stueckAngelegt" @abbrechen="neuesStueck = false" />
      <div class="table-wrap">
        <table>
          <thead><tr><th>Schlüssel/Chip</th><th>Öffnet</th><th>Bei</th></tr></thead>
          <tbody>
            <tr v-for="s in sichtbar" :key="s.id" class="klickbar" :style="s.status === 'Aktiv' ? '' : 'color: var(--muted)'" title="Öffnen"
              @click="router.push(`/schluessel/bestand/${s.id}`)">
              <td><strong style="white-space: nowrap">{{ schliessmittelName(s) }}</strong>
                <div v-if="s.bezeichnung" class="small muted">{{ s.bezeichnung }}</div></td>
              <td><span v-for="t in s.tore" :key="t.id" class="tag">{{ t.name }}</span>
                <span v-if="!s.tore.length" class="small muted">{{ s.art === 'Chip' ? 'nicht programmiert' : 'kein Tor' }}</span></td>
              <td>
                <span v-if="s.status !== 'Aktiv'" class="tag" :class="SCHLIESSMITTEL_STATUS[s.status]?.klasse">{{ SCHLIESSMITTEL_STATUS[s.status]?.text }}</span>
                <template v-if="s.inhaber">
                  {{ s.inhaber.name }}
                  <span v-if="s.inhaber.ausgetreten" class="tag bad">ausgetreten</span>
                  <div class="small muted">{{ s.inhaber.aktiv ? 'seit' : 'ab' }} {{ fmtTag(s.inhaber.von) }}</div>
                </template>
                <span v-else-if="s.status === 'Aktiv'" class="small muted">im Bestand</span>
              </td>
            </tr>
            <tr v-if="sichtbar.length === 0"><td colspan="3" class="muted">Keine Schlüssel oder Chips gefunden.</td></tr>
          </tbody>
        </table>
      </div>
    </template>

    <template v-else>
      <div class="row" style="margin-bottom: .75rem">
        <span class="small muted">„Zugang“: Mitglieder, die das Tor heute mit einem ausgegebenen Schlüssel oder Chip öffnen können.</span>
        <span class="spacer"></span>
        <button v-if="darf && !neuesTor.offen" type="button" class="btn small" @click="neuesTor.offen = true">Neues Tor</button>
      </div>
      <form v-if="neuesTor.offen" class="einschub" @submit.prevent="torAnlegen">
        <div class="fields">
          <div class="field"><label for="tor-name">Name</label><input id="tor-name" v-model="neuesTor.name" maxlength="100" required placeholder="z. B. Haupttor Hafen" /></div>
          <div class="field"><label for="tor-beschr">Beschreibung</label>
            <input id="tor-beschr" v-model="neuesTor.beschreibung" maxlength="500" placeholder="Lage, Schlüssel/Chip" /></div>
        </div>
        <div class="row">
          <button class="btn small" type="submit">Anlegen</button>
          <button class="btn secondary small" type="button" @click="neuesTor.offen = false">Abbrechen</button>
        </div>
      </form>
      <div class="table-wrap">
        <table>
          <thead><tr><th>Tor</th><th class="zahl">Zugang</th><th class="zahl">Schlüssel/Chips</th></tr></thead>
          <tbody>
            <tr v-for="t in tore" :key="t.id" class="klickbar" :style="t.aktiv ? '' : 'color: var(--muted)'" title="Tor öffnen"
              @click="router.push(`/schluessel/tor/${t.id}`)">
              <td><strong>{{ t.name }}</strong><span v-if="!t.aktiv" class="tag" style="margin-left: .3rem">stillgelegt</span>
                <div v-if="t.beschreibung" class="small muted">{{ t.beschreibung }}</div></td>
              <td class="zahl">{{ t.zugang }}</td>
              <td class="zahl">{{ t.schliessmittel }}</td>
            </tr>
            <tr v-if="tore.length === 0"><td colspan="3" class="muted">Noch keine Tore angelegt.</td></tr>
          </tbody>
        </table>
      </div>
    </template>
  </div>
</template>
