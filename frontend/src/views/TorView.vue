<script setup lang="ts">
import { computed, reactive, ref, watch } from 'vue';
import { useRouter } from 'vue-router';
import { api } from '@/api/client';
import type { Schliessmittel, TorDetail } from '@/api/types';
import AenderungsHistorie from '@/components/AenderungsHistorie.vue';
import SchliessmittelFormular from '@/components/SchliessmittelFormular.vue';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';
import { fmtTag, schliessmittelName } from '@/format';
import { useAuthStore } from '@/stores/auth';

/** Ein Tor: wer es öffnen kann (über welchen Schlüssel oder Chip), freie Schlüssel/Chips dafür, Tor bearbeiten. */
const props = defineProps<{ id: string }>();
const auth = useAuthStore();
const router = useRouter();
const daten = ref<TorDetail | null>(null);
const fehler = ref('');
const meldung = ref('');
const darf = computed(() => auth.hat('schluessel.bearbeiten'));
const suche = ref('');
const neuesStueck = ref(false);
const torForm = reactive({ offen: false, name: '', beschreibung: '', aktiv: true });

async function laden() {
  fehler.value = '';
  try {
    daten.value = await api.tor(props.id);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

watch(() => props.id, laden, { immediate: true });

const sichtbar = computed(() => {
  const s = suche.value.trim().toLowerCase();
  return (daten.value?.zugaenge ?? []).filter((z) => !s || `${z.ausgabe.name} ${z.ausgabe.mitgliedsnummer} ${z.nummer}`.toLowerCase().includes(s));
});
const ausgetreten = computed(() => (daten.value?.zugaenge ?? []).filter((z) => z.ausgabe.ausgetreten).length);

function torBearbeiten() {
  const t = daten.value!.tor;
  Object.assign(torForm, { offen: true, name: t.name, beschreibung: t.beschreibung, aktiv: t.aktiv });
}

async function torSpeichern() {
  fehler.value = '';
  meldung.value = '';
  try {
    await api.torSpeichern(props.id, { name: torForm.name, beschreibung: torForm.beschreibung, aktiv: torForm.aktiv });
    torForm.offen = false;
    meldung.value = 'Tor gespeichert.';
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function torLoeschen() {
  if (!window.confirm(`Tor „${daten.value!.tor.name}“ löschen?`)) return;
  fehler.value = '';
  try {
    await api.torLoeschen(props.id);
    await router.replace('/schluessel?ansicht=tore');
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function stueckAngelegt(s: Schliessmittel) {
  neuesStueck.value = false;
  await router.push(`/schluessel/bestand/${s.id}`);
}
</script>

<template>
  <div class="container medium">
    <p class="small"><RouterLink to="/schluessel?ansicht=tore">← Alle Tore</RouterLink></p>
    <h1 v-if="daten">{{ daten.tor.name }}<span v-if="!daten.tor.aktiv" class="tag" style="margin-left: .5rem; vertical-align: middle">stillgelegt</span>
      <AenderungsHistorie typ="Tor" :id="daten.tor.id" :titel="daten.tor.name" style="margin-left: .5rem; vertical-align: middle" /><SeitenKnoepfe /></h1>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>
    <template v-if="daten">
      <div v-if="!torForm.offen" class="row" style="margin-bottom: .75rem">
        <span class="muted">{{ daten.tor.beschreibung }}</span>
        <span class="spacer"></span>
        <button v-if="darf" type="button" class="btn secondary small" @click="torBearbeiten">Tor bearbeiten</button>
      </div>
      <form v-else class="einschub" @submit.prevent="torSpeichern">
        <div class="fields">
          <div class="field"><label for="t-name">Name</label><input id="t-name" v-model="torForm.name" maxlength="100" required /></div>
          <div class="field"><label for="t-beschr">Beschreibung</label><input id="t-beschr" v-model="torForm.beschreibung" maxlength="500" /></div>
        </div>
        <label class="check"><input v-model="torForm.aktiv" type="checkbox" /> in Betrieb (stillgelegte Tore stehen nicht mehr zur Auswahl)</label>
        <div class="row" style="margin-top: .5rem">
          <button class="btn small" type="submit">Speichern</button>
          <button class="btn secondary small" type="button" @click="torForm.offen = false">Abbrechen</button>
          <span class="spacer"></span>
          <button class="btn danger small" type="button" title="Nur möglich, solange kein Schlüssel/Chip dieses Tor öffnet" @click="torLoeschen">Löschen</button>
        </div>
      </form>

      <h3 style="margin-top: 1rem">Zugang <span class="muted small">{{ daten.tor.zugang }} Mitglieder</span></h3>
      <div v-if="ausgetreten" class="alert warn" style="margin-top: .5rem">
        {{ ausgetreten }} ausgetretene{{ ausgetreten === 1 ? 's Mitglied hat' : ' Mitglieder haben' }} noch einen Schlüssel oder Chip für dieses Tor.
      </div>
      <div class="row" style="margin: .75rem 0">
        <input v-model="suche" placeholder="Name, Nr. oder Schlüssel suchen" style="max-width: 18rem" />
      </div>
      <div class="table-wrap">
        <table>
          <thead><tr><th>Mitglied</th><th>über</th></tr></thead>
          <tbody>
            <tr v-for="z in sichtbar" :key="z.schliessmittelId" :style="z.ausgabe.aktiv ? '' : 'color: var(--muted)'">
              <td>
                <RouterLink v-if="auth.hat('mitglieder.lesen')" :to="`/mitglieder/${z.ausgabe.mitgliedId}?tab=schluessel`">{{ z.ausgabe.name }}</RouterLink>
                <template v-else>{{ z.ausgabe.name }}</template>
                <span class="small muted" style="white-space: nowrap"> Nr. {{ z.ausgabe.mitgliedsnummer }}</span>
                <span v-if="z.ausgabe.ausgetreten" class="tag bad" style="margin-left: .3rem">ausgetreten</span>
                <span v-if="!z.ausgabe.aktiv" class="tag" style="margin-left: .3rem">ab {{ fmtTag(z.ausgabe.von) }}</span>
              </td>
              <td><RouterLink :to="`/schluessel/bestand/${z.schliessmittelId}`" style="white-space: nowrap">{{ schliessmittelName(z) }}</RouterLink>
                <div v-if="z.bezeichnung" class="small muted">{{ z.bezeichnung }}</div></td>
            </tr>
            <tr v-if="sichtbar.length === 0"><td colspan="2" class="muted">Niemand hat Zugang.</td></tr>
          </tbody>
        </table>
      </div>

      <div class="row" style="justify-content: space-between; margin-top: 1.25rem">
        <h3 style="margin: 0">Im Bestand <span class="muted small">{{ daten.imBestand.length }}</span></h3>
        <button v-if="darf && daten.tor.aktiv && !neuesStueck" type="button" class="btn small" @click="neuesStueck = true">Neuer Schlüssel / Chip</button>
      </div>
      <SchliessmittelFormular v-if="neuesStueck" :vorbelegt-tor="daten.tor.id" @gespeichert="stueckAngelegt" @abbrechen="neuesStueck = false" />
      <p v-if="!daten.imBestand.length" class="muted small">Kein freier Schlüssel oder Chip für dieses Tor.</p>
      <ul v-else class="bestand">
        <li v-for="s in daten.imBestand" :key="s.id">
          <RouterLink :to="`/schluessel/bestand/${s.id}`">{{ schliessmittelName(s) }}</RouterLink>
          <span class="small muted"> öffnet {{ s.tore.map((t) => t.name).join(', ') }}</span>
        </li>
      </ul>
    </template>
  </div>
</template>

<style scoped>
.bestand { padding-left: 1.1rem; margin: .5rem 0; }
.bestand li { margin: .2rem 0; }
</style>
