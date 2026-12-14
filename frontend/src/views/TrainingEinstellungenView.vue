<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue';
import { api } from '@/api/client';
import type { TrainingEinstellungen, TrainingEinstellungenEingabe } from '@/api/types';
import { fmtDatum, fmtZeit } from '@/format';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';

/**
 * Verwaltung → Trainingsplattform: Adresse der Plattform und gemeinsames Geheimnis für den Absprung ohne zweite Anmeldung.
 * Das Geheimnis erzeugt die Trainingsplattform (Admin → Sicherheit); hier wird es nur eingetragen, verschlüsselt gespeichert und
 * nie wieder angezeigt.
 */
const stand = ref<TrainingEinstellungen | null>(null);
const form = reactive<TrainingEinstellungenEingabe>({ aktiv: false, url: '', geheimnis: '', geheimnisLoeschen: false });
const fehler = ref('');
const meldung = ref('');
const laeuft = ref(false);

function uebernehmen(e: TrainingEinstellungen) {
  stand.value = e;
  Object.assign(form, { aktiv: e.aktiv, url: e.url, geheimnis: '', geheimnisLoeschen: false });
}

onMounted(async () => {
  try {
    uebernehmen(await api.trainingEinstellungen());
  } catch (e) {
    fehler.value = (e as Error).message;
  }
});

async function speichern() {
  laeuft.value = true;
  fehler.value = '';
  meldung.value = '';
  try {
    uebernehmen(await api.trainingEinstellungenSpeichern({ ...form }));
    meldung.value = form.aktiv ? 'Gespeichert. Alle Benutzer sehen im Menü „Trainingsplattform“.' : 'Gespeichert. Der Absprung ist ausgeschaltet.';
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}
</script>

<template>
  <div class="container">
    <h1>Trainingsplattform<SeitenKnoepfe /></h1>
    <p class="small muted" style="margin-top: 0"><RouterLink to="/verwaltung">Verwaltung</RouterLink></p>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>

    <form v-if="stand" class="card" @submit.prevent="speichern">
      <p style="margin-top: 0">
        Mit dem Menüpunkt „Trainingsplattform“ wechseln Benutzer ohne erneute Anmeldung auf die Trainingsplattform. Mitgegeben werden
        nur <strong>E-Mail-Adresse und Name</strong> in einem signierten Token, das zwei Minuten gilt und nur einmal benutzt werden kann.
        Gibt es den Benutzer dort noch nicht, legt die Plattform ihn als normalen Teilnehmer an (nicht Ausbilder, Prüfer oder Admin).
      </p>
      <label class="row" style="gap: .4rem"><input v-model="form.aktiv" type="checkbox" style="width: auto" /> <strong>Absprung eingeschaltet</strong></label>
      <div class="fields" style="margin-top: .75rem">
        <div>
          <label for="tu">Adresse der Trainingsplattform</label>
          <input id="tu" v-model.trim="form.url" type="url" maxlength="500" placeholder="https://training.example.org" autocomplete="off" />
          <span class="small muted">Startadresse der Plattform, ohne „/login“.</span>
        </div>
        <div>
          <label for="tg">Gemeinsames Geheimnis</label>
          <input id="tg" v-model="form.geheimnis" type="password" maxlength="500" autocomplete="new-password" :disabled="form.geheimnisLoeschen"
            :placeholder="stand.geheimnisGesetzt ? 'leer lassen = bisheriges bleibt' : 'von der Trainingsplattform kopieren'" />
          <span class="small muted">Auf der Trainingsplattform unter Admin → Sicherheit → „Anmeldung aus der Vereinsverwaltung“ erzeugen und hier einfügen.
            Gesetzt: <strong>{{ stand.geheimnisGesetzt ? 'ja' : 'nein' }}</strong>. Es wird verschlüsselt gespeichert und nie angezeigt.</span>
          <label v-if="stand.geheimnisGesetzt" class="row small" style="gap: .4rem">
            <input v-model="form.geheimnisLoeschen" type="checkbox" style="width: auto" /> Geheimnis löschen
          </label>
        </div>
      </div>
      <div v-if="stand.geheimnisUnlesbar" class="alert error small">
        Das gespeicherte Geheimnis lässt sich nicht mehr entschlüsseln (Schlüssel des Servers wurden ersetzt). Bitte neu eintragen.
      </div>
      <div class="row" style="margin-top: 1rem">
        <button class="btn" type="submit" :disabled="laeuft">Speichern</button>
        <span v-if="stand.geaendertAm" class="small muted">zuletzt geändert {{ fmtDatum(stand.geaendertAm) }}, {{ fmtZeit(stand.geaendertAm) }}{{ stand.geaendertVon ? ` von ${stand.geaendertVon}` : '' }}</span>
      </div>
    </form>
  </div>
</template>
