<script setup lang="ts">
import { computed, reactive, ref, watch } from 'vue';
import { useRouter } from 'vue-router';
import { api } from '@/api/client';
import type { GruppeDetail, MitgliedListe } from '@/api/types';
import MitgliedSuche from '@/components/MitgliedSuche.vue';
import { useAuthStore } from '@/stores/auth';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';

const props = defineProps<{ id: string }>();
const auth = useAuthStore();
const router = useRouter();
const gruppe = ref<GruppeDetail | null>(null);
const fehler = ref('');
const meldung = ref('');
const nurAktive = ref(true);
const filter = ref('');
const form = reactive({ name: '', beschreibung: '', bearbeiten: false });
const loeschenFragen = ref(false);

const darf = computed(() => auth.hat('gruppen.bearbeiten'));
const liste = computed(() => {
  const f = filter.value.trim().toLowerCase();
  return (gruppe.value?.mitglieder ?? [])
    .filter((m) => !nurAktive.value || m.aktiv)
    .filter((m) => !f || `${m.vorname} ${m.nachname} ${m.mitgliedsnummer} ${m.ort}`.toLowerCase().includes(f));
});

async function laden() {
  fehler.value = '';
  try {
    gruppe.value = await api.gruppe(props.id);
    form.name = gruppe.value.name;
    form.beschreibung = gruppe.value.beschreibung;
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

watch(() => props.id, laden, { immediate: true });

async function aktion(fn: () => Promise<unknown>, ok: string) {
  fehler.value = '';
  meldung.value = '';
  try {
    await fn();
    meldung.value = ok;
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

function speichern() {
  void aktion(() => api.gruppeAendern(props.id, form.name, form.beschreibung), 'Gespeichert.').then(() => (form.bearbeiten = false));
}

function hinzufuegen(m: MitgliedListe) {
  void aktion(() => api.gruppeZuordnen(props.id, [m.id]), `${m.vorname} ${m.nachname} hinzugefügt.`);
}

function entfernen(id: string, name: string) {
  void aktion(() => api.gruppeEntfernen(props.id, id), `${name} entfernt.`);
}

async function loeschen() {
  fehler.value = '';
  try {
    await api.gruppeLoeschen(props.id);
    await router.replace('/verwaltung/gruppen');
  } catch (e) {
    fehler.value = (e as Error).message;
    loeschenFragen.value = false;
  }
}
</script>

<template>
  <div class="container medium">
    <RouterLink to="/verwaltung/gruppen" class="small">← Alle Gruppen</RouterLink>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>
    <template v-if="gruppe">
      <h1>{{ gruppe.name }}<SeitenKnoepfe /></h1>
      <div class="card">
        <template v-if="!form.bearbeiten">
          <p style="margin-top: 0">{{ gruppe.beschreibung || 'Keine Beschreibung.' }}</p>
          <p class="small muted">
            {{ gruppe.mitglieder.filter((m) => m.aktiv).length }} aktive Mitglieder ·
            {{ gruppe.termine }} Termin(e) mit Sichtbarkeit „{{ gruppe.name }}“
          </p>
          <div v-if="darf" class="row">
            <button class="btn secondary small" type="button" @click="form.bearbeiten = true">Bearbeiten</button>
            <button v-if="!loeschenFragen" class="btn secondary small" type="button" @click="loeschenFragen = true">Löschen …</button>
            <template v-else>
              <span class="small">Gruppe wirklich löschen? Der Gruppenkanal im Chat wird mit gelöscht.</span>
              <button class="btn danger small" type="button" @click="loeschen">Ja, löschen</button>
              <button class="btn secondary small" type="button" @click="loeschenFragen = false">Abbrechen</button>
            </template>
          </div>
        </template>
        <form v-else @submit.prevent="speichern">
          <div class="fields">
            <div class="field"><label for="n">Name</label><input id="n" v-model="form.name" required maxlength="100" /></div>
            <div class="field"><label for="b">Beschreibung</label><input id="b" v-model="form.beschreibung" /></div>
          </div>
          <div class="row">
            <button class="btn small" type="submit">Speichern</button>
            <button class="btn secondary small" type="button" @click="form.bearbeiten = false">Abbrechen</button>
          </div>
        </form>
      </div>

      <h2>Mitglieder</h2>
      <div v-if="darf" class="field">
        <label>Mitglied hinzufügen</label>
        <MitgliedSuche :ausschliessen="gruppe.mitglieder.map((m) => m.id)" @waehlen="hinzufuegen" />
      </div>
      <div class="row" style="margin-bottom: .5rem">
        <input v-model="filter" placeholder="In der Gruppe filtern" style="max-width: 20rem" />
        <label class="check"><input v-model="nurAktive" type="checkbox" /> nur aktive</label>
      </div>
      <div class="table-wrap">
        <table>
          <thead><tr><th>Nr.</th><th>Name</th><th>Ort</th><th v-if="darf"></th></tr></thead>
          <tbody>
            <tr v-for="m in liste" :key="m.id">
              <td>{{ m.mitgliedsnummer }}</td>
              <td>
                <RouterLink :to="`/mitglieder/${m.id}`"><strong>{{ m.nachname }}</strong>, {{ m.vorname }}</RouterLink>
                <span v-if="!m.aktiv" class="tag bad" style="margin-left: .3rem">ausgetreten</span>
              </td>
              <td>{{ m.ort }}</td>
              <td v-if="darf" class="zahl">
                <button class="link small" type="button" @click="entfernen(m.id, `${m.vorname} ${m.nachname}`)">entfernen</button>
              </td>
            </tr>
            <tr v-if="liste.length === 0"><td :colspan="darf ? 4 : 3" class="muted">Keine Mitglieder.</td></tr>
          </tbody>
        </table>
      </div>
    </template>
  </div>
</template>
