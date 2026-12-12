<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue';
import { api } from '@/api/client';
import type { KiEinstellungen, KiEinstellungenEingabe, TestErgebnis } from '@/api/types';
import { fmtDatum, fmtZeit } from '@/format';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';

/**
 * Verwaltung → KI-Assistent: Anbieter, API-Schlüssel (verschlüsselt gespeichert, nie angezeigt), Modell, an/aus und
 * Tageslimit je Benutzer. Wer den Assistenten benutzen darf, regelt das Recht „KI-Assistent benutzen“ (ki.nutzen).
 */
const stand = ref<KiEinstellungen | null>(null);
const form = reactive<KiEinstellungenEingabe>({ aktiv: false, anbieter: 'mistral', modell: '', schluessel: '', schluesselLoeschen: false, tagesLimit: 20 });
const fehler = ref('');
const meldung = ref('');
const test = ref<TestErgebnis | null>(null);
const laeuft = ref(false);

const standardModell = computed(() => stand.value?.anbieterliste.find((a) => a.key === form.anbieter)?.standardModell ?? '');

function uebernehmen(e: KiEinstellungen) {
  stand.value = e;
  Object.assign(form, { aktiv: e.aktiv, anbieter: e.anbieter, modell: e.modell, schluessel: '', schluesselLoeschen: false, tagesLimit: e.tagesLimit });
}

onMounted(async () => {
  try {
    uebernehmen(await api.kiEinstellungen());
  } catch (e) {
    fehler.value = (e as Error).message;
  }
});

async function ausfuehren(aktion: () => Promise<void>) {
  laeuft.value = true;
  fehler.value = '';
  meldung.value = '';
  test.value = null;
  try {
    await aktion();
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

const speichern = () => ausfuehren(async () => {
  uebernehmen(await api.kiEinstellungenSpeichern({ ...form, tagesLimit: Number(form.tagesLimit) || 0 }));
  meldung.value = form.aktiv ? 'Gespeichert. Der Assistent steht allen mit dem Recht „KI-Assistent benutzen“ zur Verfügung.' : 'Gespeichert. Der Assistent ist ausgeschaltet.';
});

const testen = () => {
  if (!window.confirm('Jetzt eine kurze Testfrage an den Anbieter schicken? Das ist eine (kostenpflichtige) Anfrage beim Anbieter.')) return;
  return ausfuehren(async () => { test.value = await api.kiVerbindungTesten({ ...form, tagesLimit: Number(form.tagesLimit) || 0 }); });
};
</script>

<template>
  <div class="container">
    <h1>KI-Assistent<SeitenKnoepfe /></h1>
    <p class="small muted" style="margin-top: 0"><RouterLink to="/verwaltung">Verwaltung</RouterLink></p>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>

    <form v-if="stand" class="card" @submit.prevent="speichern">
      <p style="margin-top: 0">
        Der Assistent beantwortet Fragen zur Vereinsverwaltung mit der Onlinehilfe und liest dazu – nur lesend und nur, was der jeweilige
        Benutzer ohnehin sehen darf – Daten wie Termine, Boote oder die eigenen Arbeitsstunden.
        <strong>Fragen und die dafür nötigen Daten gehen an den gewählten Anbieter.</strong>
        Benutzen dürfen ihn Benutzer mit dem Recht „KI-Assistent benutzen“ (Berechtigungsgruppen unter Verwaltung → Benutzer).
      </p>
      <label class="row" style="gap: .4rem"><input v-model="form.aktiv" type="checkbox" style="width: auto" /> <strong>Assistent eingeschaltet</strong></label>
      <div class="fields" style="margin-top: .75rem">
        <div>
          <label for="ka">Anbieter</label>
          <select id="ka" v-model="form.anbieter">
            <option v-for="a in stand.anbieterliste" :key="a.key" :value="a.key">{{ a.name }}</option>
          </select>
        </div>
        <div>
          <label for="km">Modell</label>
          <input id="km" v-model.trim="form.modell" maxlength="100" :placeholder="`leer = ${standardModell}`" autocomplete="off" />
          <span class="small muted">Leer lassen für die Vorgabe ({{ standardModell }}).</span>
        </div>
        <div>
          <label for="ks">API-Schlüssel</label>
          <input id="ks" v-model="form.schluessel" type="password" maxlength="1000" autocomplete="new-password" :disabled="form.schluesselLoeschen"
            :placeholder="stand.schluesselGesetzt ? 'leer lassen = bisheriger bleibt' : 'Schlüssel des Anbieters'" />
          <span class="small muted">Schlüssel gesetzt: <strong>{{ stand.schluesselGesetzt ? 'ja' : 'nein' }}</strong>. Er wird verschlüsselt gespeichert und nie angezeigt.</span>
          <label v-if="stand.schluesselGesetzt" class="row small" style="gap: .4rem">
            <input v-model="form.schluesselLoeschen" type="checkbox" style="width: auto" /> Schlüssel löschen
          </label>
        </div>
        <div>
          <label for="kl">Tageslimit je Benutzer</label>
          <input id="kl" v-model.number="form.tagesLimit" type="number" min="0" max="10000" />
          <span class="small muted">Fragen je Benutzer und Tag; 0 = unbegrenzt. Heute insgesamt: {{ stand.anfragenHeute }}.</span>
        </div>
      </div>
      <div v-if="stand.schluesselUnlesbar" class="alert error small">
        Der gespeicherte Schlüssel lässt sich nicht mehr entschlüsseln (Schlüssel des Servers wurden ersetzt). Bitte neu eingeben.
      </div>
      <div class="row" style="margin-top: 1rem">
        <button class="btn" type="submit" :disabled="laeuft">Speichern</button>
        <button class="btn secondary" type="button" :disabled="laeuft" @click="testen">Verbindung testen</button>
        <span v-if="stand.geaendertAm" class="small muted">zuletzt geändert {{ fmtDatum(stand.geaendertAm) }}, {{ fmtZeit(stand.geaendertAm) }}{{ stand.geaendertVon ? ` von ${stand.geaendertVon}` : '' }}</span>
      </div>
      <div v-if="test" class="alert small" :class="test.ok ? 'ok' : 'error'" style="margin: .75rem 0 0">{{ test.meldung }}</div>
    </form>
  </div>
</template>
