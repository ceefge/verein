<script setup lang="ts">
import { computed, reactive, ref, watch } from 'vue';
import { useRouter } from 'vue-router';
import { api } from '@/api/client';
import type { FreischaltungEingabe, MitgliedListe, TorDetail, TorFreischaltung } from '@/api/types';
import FreischaltungFormular from '@/components/FreischaltungFormular.vue';
import MitgliedSuche from '@/components/MitgliedSuche.vue';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';
import AenderungsHistorie from '@/components/AenderungsHistorie.vue';
import { fmtTag, heuteIso } from '@/format';
import { useAuthStore } from '@/stores/auth';

/** Ein Tor: wer freigeschaltet ist (mit Schlüssel-/Chipnummer), freischalten, beenden (Rückgabe), Tor bearbeiten. */
const props = defineProps<{ id: string }>();
const auth = useAuthStore();
const router = useRouter();
const daten = ref<TorDetail | null>(null);
const fehler = ref('');
const meldung = ref('');
const laeuft = ref(false);
const darf = computed(() => auth.hat('schluessel.bearbeiten'));
const alle = ref(false);
const suche = ref('');

const torForm = reactive({ offen: false, name: '', beschreibung: '', aktiv: true });
const neu = reactive<{ offen: boolean; mitglied: MitgliedListe | null }>({ offen: false, mitglied: null });
const bearbeiten = ref<string | null>(null);
const beenden = reactive<{ id: string | null; bis: string }>({ id: null, bis: heuteIso() });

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
  return (daten.value?.freischaltungen ?? []).filter((f) => (alle.value || f.aktiv || f.von > heuteIso())
    && (!s || `${f.name} ${f.mitgliedsnummer} ${f.schluessel}`.toLowerCase().includes(s)));
});
const beendete = computed(() => (daten.value?.freischaltungen ?? []).filter((f) => !f.aktiv && f.von <= heuteIso()).length);
const ausgetreten = computed(() => (daten.value?.freischaltungen ?? []).filter((f) => f.aktiv && f.ausgetreten).length);

async function ausfuehren(aktion: () => Promise<unknown>, text: string) {
  fehler.value = '';
  meldung.value = '';
  laeuft.value = true;
  try {
    await aktion();
    meldung.value = text;
    await laden();
    return true;
  } catch (e) {
    fehler.value = (e as Error).message;
    return false;
  } finally {
    laeuft.value = false;
  }
}

function torBearbeiten() {
  const t = daten.value!.tor;
  Object.assign(torForm, { offen: true, name: t.name, beschreibung: t.beschreibung, aktiv: t.aktiv });
}

async function torSpeichern() {
  if (await ausfuehren(() => api.torSpeichern(props.id, { name: torForm.name, beschreibung: torForm.beschreibung, aktiv: torForm.aktiv }),
    'Tor gespeichert.')) torForm.offen = false;
}

async function torLoeschen() {
  if (!window.confirm(`Tor „${daten.value!.tor.name}“ löschen?`)) return;
  fehler.value = '';
  try {
    await api.torLoeschen(props.id);
    await router.replace('/schluessel');
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function freischalten(e: FreischaltungEingabe) {
  const m = neu.mitglied!;
  if (await ausfuehren(() => api.freischalten(props.id, m.id, e), `${m.vorname} ${m.nachname} freigeschaltet.`)) {
    Object.assign(neu, { offen: false, mitglied: null });
  }
}

async function aendern(f: TorFreischaltung, e: FreischaltungEingabe) {
  if (await ausfuehren(() => api.freischaltungAendern(f.id, e), 'Gespeichert.')) bearbeiten.value = null;
}

function beendenOeffnen(f: TorFreischaltung) {
  Object.assign(beenden, { id: f.id, bis: heuteIso() < f.von ? f.von : heuteIso() });
}

async function beendenSpeichern(f: TorFreischaltung) {
  if (await ausfuehren(() => api.freischaltungBeenden(f.id, beenden.bis), `Freischaltung für ${f.name} beendet.`)) beenden.id = null;
}

async function loeschen(f: TorFreischaltung) {
  if (!window.confirm(`Freischaltung für ${f.name} ganz löschen? Nur für Fehleingaben – sonst „beenden“.`)) return;
  await ausfuehren(() => api.freischaltungLoeschen(f.id), 'Gelöscht.');
}
</script>

<template>
  <div class="container medium">
    <p class="small"><RouterLink to="/schluessel">← Alle Tore</RouterLink></p>
    <h1 v-if="daten">{{ daten.tor.name }}<span v-if="!daten.tor.aktiv" class="tag" style="margin-left: .5rem; vertical-align: middle">stillgelegt</span>
      <AenderungsHistorie v-if="auth.hat('schluessel.lesen')" typ="Tor" :id="daten.tor.id" :titel="daten.tor.name"
        style="margin-left: .5rem; vertical-align: middle" /><SeitenKnoepfe /></h1>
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
          <button class="btn small" type="submit" :disabled="laeuft">Speichern</button>
          <button class="btn secondary small" type="button" @click="torForm.offen = false">Abbrechen</button>
          <span class="spacer"></span>
          <button class="btn danger small" type="button" title="Nur möglich, solange niemand freigeschaltet war" @click="torLoeschen">Löschen</button>
        </div>
      </form>

      <div class="row" style="justify-content: space-between; margin-top: 1rem">
        <h3 style="margin: 0">Freigeschaltet <span class="muted small">{{ daten.tor.freigeschaltet }}</span></h3>
        <button v-if="darf && daten.tor.aktiv && !neu.offen" type="button" class="btn small" @click="neu.offen = true">Mitglied freischalten</button>
      </div>
      <div v-if="ausgetreten" class="alert warn" style="margin-top: .5rem">
        {{ ausgetreten }} ausgetretene{{ ausgetreten === 1 ? 's Mitglied ist' : ' Mitglieder sind' }} noch freigeschaltet – Schlüssel zurückholen und beenden.
      </div>
      <div v-if="neu.offen" class="einschub">
        <div class="field">
          <label>Mitglied</label>
          <div v-if="neu.mitglied" class="row"><strong>{{ neu.mitglied.vorname }} {{ neu.mitglied.nachname }}</strong>
            <button class="link small" type="button" @click="neu.mitglied = null">ändern</button></div>
          <MitgliedSuche v-else :ausschliessen="daten.freischaltungen.filter((f) => f.aktiv).map((f) => f.mitgliedId)"
            @waehlen="(m) => (neu.mitglied = m)" />
        </div>
        <FreischaltungFormular v-if="neu.mitglied" knopf="Freischalten" :laeuft="laeuft" @speichern="freischalten"
          @abbrechen="Object.assign(neu, { offen: false, mitglied: null })" />
        <button v-else class="btn secondary small" type="button" @click="neu.offen = false">Abbrechen</button>
      </div>
      <div class="row" style="margin: .75rem 0">
        <input v-model="suche" placeholder="Name, Nr. oder Schlüssel suchen" style="max-width: 18rem" />
        <label v-if="beendete" class="check"><input v-model="alle" type="checkbox" /> auch beendete ({{ beendete }})</label>
      </div>
      <div class="table-wrap">
        <table>
          <thead><tr><th>Mitglied</th><th>Schlüssel/Chip, Zeitraum</th><th v-if="darf"></th></tr></thead>
          <tbody>
            <template v-for="f in sichtbar" :key="f.id">
              <tr :style="f.aktiv ? '' : 'color: var(--muted)'">
                <td>
                  <RouterLink v-if="auth.hat('mitglieder.lesen')" :to="`/mitglieder/${f.mitgliedId}?tab=schluessel`">{{ f.name }}</RouterLink>
                  <template v-else>{{ f.name }}</template>
                  <span class="small muted" style="white-space: nowrap"> Nr. {{ f.mitgliedsnummer }}</span>
                  <span v-if="f.ausgetreten && f.aktiv" class="tag bad" style="margin-left: .3rem">ausgetreten</span>
                  <span v-if="f.von > heuteIso()" class="tag" style="margin-left: .3rem">künftig</span>
                  <div v-if="f.bemerkung" class="small muted">{{ f.bemerkung }}</div>
                </td>
                <td><strong style="white-space: nowrap">{{ f.schluessel || '–' }}</strong>
                  <div class="small">ab {{ fmtTag(f.von) }}<template v-if="f.bis"> bis {{ fmtTag(f.bis) }}</template></div></td>
                <td v-if="darf" class="small aktionen">
                  <button class="link" type="button" @click="bearbeiten = bearbeiten === f.id ? null : f.id">korrigieren</button>
                  <button v-if="!f.bis || f.bis >= heuteIso()" class="link" type="button" @click="beendenOeffnen(f)">beenden</button>
                  <button class="link" type="button" @click="loeschen(f)">löschen</button>
                </td>
              </tr>
              <tr v-if="beenden.id === f.id">
                <td colspan="4">
                  <form class="row" @submit.prevent="beendenSpeichern(f)">
                    <label :for="`ende-${f.id}`">Letzter Tag (Schlüssel zurück)</label>
                    <input :id="`ende-${f.id}`" v-model="beenden.bis" type="date" required style="width: auto" />
                    <button class="btn small" type="submit" :disabled="laeuft">Beenden</button>
                    <button class="btn secondary small" type="button" @click="beenden.id = null">Abbrechen</button>
                  </form>
                </td>
              </tr>
              <tr v-if="bearbeiten === f.id">
                <td colspan="4">
                  <FreischaltungFormular :wert="{ von: f.von, bis: f.bis, schluessel: f.schluessel, bemerkung: f.bemerkung }" knopf="Speichern"
                    :laeuft="laeuft" @speichern="(e) => aendern(f, e)" @abbrechen="bearbeiten = null" />
                </td>
              </tr>
            </template>
            <tr v-if="sichtbar.length === 0"><td :colspan="darf ? 3 : 2" class="muted">Niemand freigeschaltet.</td></tr>
          </tbody>
        </table>
      </div>
    </template>
  </div>
</template>

<style scoped>
.aktionen button { display: block; margin: 0 0 .3rem; white-space: nowrap; }
</style>
