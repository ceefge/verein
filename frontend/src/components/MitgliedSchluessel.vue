<script setup lang="ts">
import { computed, reactive, ref, watch } from 'vue';
import { api } from '@/api/client';
import type { AusgabeEingabe, MitgliedSchluessel, Schliessmittel } from '@/api/types';
import AusgabeFormular from '@/components/AusgabeFormular.vue';
import SchliessmittelFormular from '@/components/SchliessmittelFormular.vue';
import { fmtTag, heuteIso, schliessmittelName } from '@/format';
import { useAuthStore } from '@/stores/auth';

/** Schlüssel und Chips eines Mitglieds und die Tore, die es damit öffnen kann; ausgeben und zurücknehmen (schluessel.bearbeiten). */
const props = defineProps<{ mitgliedId: string | 'ich' }>();
const auth = useAuthStore();
const daten = ref<MitgliedSchluessel | null>(null);
const fehler = ref('');
const meldung = ref('');
const laeuft = ref(false);
const darf = computed(() => auth.hat('schluessel.bearbeiten') && props.mitgliedId !== 'ich');
const lesen = computed(() => auth.hat('schluessel.lesen'));
const alte = ref(false);

/** Ausgeben: freien Schlüssel/Chip aus dem Bestand wählen oder neu anlegen. */
const ausgabe = reactive<{ offen: boolean; neu: boolean; stueck: Schliessmittel | null; suche: string }>({ offen: false, neu: false, stueck: null, suche: '' });
const frei = ref<Schliessmittel[]>([]);
const rueckgabe = reactive<{ id: string | null; bis: string }>({ id: null, bis: heuteIso() });

async function laden() {
  fehler.value = '';
  try {
    daten.value = await api.schluesselMitglied(props.mitgliedId);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

watch(() => props.mitgliedId, laden, { immediate: true });

const freiGefiltert = computed(() => {
  const s = ausgabe.suche.trim().toLowerCase();
  return frei.value.filter((x) => !s || `${x.nummer} ${x.bezeichnung} ${x.tore.map((t) => t.name).join(' ')}`.toLowerCase().includes(s)).slice(0, 30);
});

async function ausgabeOeffnen() {
  Object.assign(ausgabe, { offen: true, neu: false, stueck: null, suche: '' });
  try {
    frei.value = await api.schluesselBestand({ frei: true });
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function ausgeben(e: AusgabeEingabe) {
  const s = ausgabe.stueck!;
  fehler.value = '';
  meldung.value = '';
  laeuft.value = true;
  try {
    await api.schluesselAusgeben(s.id, props.mitgliedId, e);
    meldung.value = `${schliessmittelName(s)} ausgegeben.`;
    ausgabe.offen = false;
    await laden();
  } catch (err) {
    fehler.value = (err as Error).message;
  } finally {
    laeuft.value = false;
  }
}

function rueckgabeOeffnen(s: Schliessmittel) {
  Object.assign(rueckgabe, { id: s.inhaber!.id, bis: heuteIso() < s.inhaber!.von ? s.inhaber!.von : heuteIso() });
}

async function zuruecknehmen(s: Schliessmittel) {
  fehler.value = '';
  meldung.value = '';
  laeuft.value = true;
  try {
    await api.ausgabeZurueck(s.inhaber!.id, rueckgabe.bis);
    meldung.value = `${schliessmittelName(s)} zurückgenommen.`;
    rueckgabe.id = null;
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}
</script>

<template>
  <div>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>
    <template v-if="daten">
      <p>
        <span class="muted">Zugang zu:</span>
        <span v-for="t in daten.zugang" :key="t.id" class="tag ok" style="margin-left: .3rem">{{ t.name }}</span>
        <span v-if="!daten.zugang.length"> keinem Tor</span>
      </p>

      <div class="row" style="justify-content: space-between">
        <h3 style="margin: 0">{{ props.mitgliedId === 'ich' ? 'Meine Schlüssel und Chips' : 'Schlüssel und Chips' }}</h3>
        <button v-if="darf && !ausgabe.offen" type="button" class="btn small" @click="ausgabeOeffnen">Schlüssel / Chip ausgeben</button>
      </div>

      <div v-if="ausgabe.offen" class="einschub">
        <template v-if="ausgabe.stueck">
          <p><strong>{{ schliessmittelName(ausgabe.stueck) }}</strong> – öffnet {{ ausgabe.stueck.tore.map((t) => t.name).join(', ') || 'noch kein Tor' }}
            <button class="link small" type="button" @click="ausgabe.stueck = null">ändern</button></p>
          <AusgabeFormular knopf="Ausgeben" :laeuft="laeuft" @speichern="ausgeben" @abbrechen="ausgabe.offen = false" />
        </template>
        <SchliessmittelFormular v-else-if="ausgabe.neu" @gespeichert="(s) => (ausgabe.stueck = s)" @abbrechen="ausgabe.neu = false" />
        <template v-else>
          <div class="field">
            <label for="frei-suche">Freien Schlüssel oder Chip aus dem Bestand wählen</label>
            <input id="frei-suche" v-model="ausgabe.suche" placeholder="Nummer oder Tor" />
          </div>
          <ul class="frei">
            <li v-for="s in freiGefiltert" :key="s.id">
              <button type="button" class="link" @click="ausgabe.stueck = s">{{ schliessmittelName(s) }}</button>
              <span class="small muted"> {{ s.bezeichnung ? `${s.bezeichnung} · ` : '' }}{{ s.tore.map((t) => t.name).join(', ') || (s.art === 'Chip' ? 'nicht programmiert' : 'kein Tor') }}</span>
            </li>
            <li v-if="!freiGefiltert.length" class="small muted">Nichts Passendes im Bestand.</li>
          </ul>
          <div class="row">
            <button type="button" class="btn secondary small" @click="ausgabe.neu = true">Neuen Schlüssel / Chip anlegen</button>
            <button type="button" class="btn secondary small" @click="ausgabe.offen = false">Abbrechen</button>
          </div>
        </template>
      </div>

      <p v-if="!daten.schliessmittel.length" class="muted">{{ props.mitgliedId === 'ich' ? 'Du hast keinen Schlüssel und keinen Chip.' : 'Kein Schlüssel und kein Chip.' }}</p>
      <div v-else class="table-wrap">
        <table>
          <thead><tr><th>Schlüssel/Chip</th><th>Öffnet</th><th v-if="darf"></th></tr></thead>
          <tbody>
            <template v-for="s in daten.schliessmittel" :key="s.id">
              <tr>
                <td>
                  <RouterLink v-if="lesen" :to="`/schluessel/bestand/${s.id}`" style="white-space: nowrap">{{ schliessmittelName(s) }}</RouterLink>
                  <strong v-else style="white-space: nowrap">{{ schliessmittelName(s) }}</strong>
                  <div v-if="s.bezeichnung" class="small muted">{{ s.bezeichnung }}</div>
                  <div class="small">{{ s.inhaber!.aktiv ? 'seit' : 'ab' }} {{ fmtTag(s.inhaber!.von) }}<template v-if="s.inhaber!.bis"> bis {{ fmtTag(s.inhaber!.bis) }}</template></div>
                  <div v-if="s.inhaber!.bemerkung" class="small muted">{{ s.inhaber!.bemerkung }}</div>
                </td>
                <td><span v-for="t in s.tore" :key="t.id" class="tag">{{ t.name }}</span>
                  <span v-if="!s.tore.length" class="small muted">{{ s.art === 'Chip' ? 'nicht programmiert' : 'kein Tor' }}</span></td>
                <td v-if="darf" class="small aktionen">
                  <RouterLink :to="`/schluessel/bestand/${s.id}`">{{ s.art === 'Chip' ? 'programmieren' : 'bearbeiten' }}</RouterLink>
                  <button class="link" type="button" @click="rueckgabeOeffnen(s)">zurücknehmen</button>
                </td>
              </tr>
              <tr v-if="rueckgabe.id === s.inhaber!.id">
                <td colspan="3">
                  <form class="row" @submit.prevent="zuruecknehmen(s)">
                    <label :for="`rueck-${s.id}`">Letzter Tag (zurückgegeben)</label>
                    <input :id="`rueck-${s.id}`" v-model="rueckgabe.bis" type="date" required style="width: auto" />
                    <button class="btn small" type="submit" :disabled="laeuft">Zurücknehmen</button>
                    <button class="btn secondary small" type="button" @click="rueckgabe.id = null">Abbrechen</button>
                  </form>
                </td>
              </tr>
            </template>
          </tbody>
        </table>
      </div>

      <template v-if="daten.frueher.length">
        <button class="link small" type="button" style="margin-top: .75rem" @click="alte = !alte">
          {{ alte ? 'Frühere ausblenden' : `Frühere Schlüssel und Chips (${daten.frueher.length})` }}</button>
        <ul v-if="alte" class="small muted" style="margin-top: .4rem">
          <li v-for="f in daten.frueher" :key="`${f.schliessmittelId}-${f.von}`">{{ schliessmittelName(f) }}: {{ fmtTag(f.von) }} – {{ fmtTag(f.bis) }}</li>
        </ul>
      </template>
    </template>
  </div>
</template>

<style scoped>
.aktionen > * { display: block; margin: 0 0 .3rem; white-space: nowrap; }
.frei { list-style: none; padding: 0; margin: .25rem 0 .75rem; max-height: 16rem; overflow-y: auto; }
.frei li { padding: .2rem 0; }
</style>
