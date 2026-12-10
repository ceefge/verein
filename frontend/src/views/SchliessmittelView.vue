<script setup lang="ts">
import { computed, reactive, ref, watch } from 'vue';
import { useRouter } from 'vue-router';
import { api } from '@/api/client';
import type { AusgabeEingabe, MitgliedListe, Schliessmittel, SchliessmittelDetail, SchluesselAusgabe } from '@/api/types';
import AusgabeFormular from '@/components/AusgabeFormular.vue';
import AenderungsHistorie from '@/components/AenderungsHistorie.vue';
import MitgliedSuche from '@/components/MitgliedSuche.vue';
import SchliessmittelFormular from '@/components/SchliessmittelFormular.vue';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';
import { fmtTag, heuteIso, SCHLIESSMITTEL_STATUS, schliessmittelName } from '@/format';
import { useAuthStore } from '@/stores/auth';

/** Ein Schlüssel oder Chip: welche Tore er öffnet (programmieren), bei wem er ist, ausgeben und zurücknehmen, Verlauf. */
const props = defineProps<{ id: string }>();
const auth = useAuthStore();
const router = useRouter();
const daten = ref<SchliessmittelDetail | null>(null);
const fehler = ref('');
const meldung = ref('');
const laeuft = ref(false);
const darf = computed(() => auth.hat('schluessel.bearbeiten'));
const bearbeiten = ref(false);
const ausgeben = reactive<{ offen: boolean; mitglied: MitgliedListe | null }>({ offen: false, mitglied: null });
const korrigieren = ref<string | null>(null);
const rueckgabe = reactive<{ id: string | null; bis: string }>({ id: null, bis: heuteIso() });

const s = computed(() => daten.value?.schliessmittel ?? null);
const name = computed(() => (s.value ? schliessmittelName(s.value) : ''));

async function laden() {
  fehler.value = '';
  try {
    daten.value = await api.schliessmittel(props.id);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

watch(() => props.id, laden, { immediate: true });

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

async function gespeichert(neu: Schliessmittel) {
  bearbeiten.value = false;
  meldung.value = `${schliessmittelName(neu)} gespeichert.`;
  await laden();
}

async function ausgebenSpeichern(e: AusgabeEingabe) {
  const m = ausgeben.mitglied!;
  if (await ausfuehren(() => api.schluesselAusgeben(props.id, m.id, e), `An ${m.vorname} ${m.nachname} ausgegeben.`)) {
    Object.assign(ausgeben, { offen: false, mitglied: null });
  }
}

function rueckgabeOeffnen(a: SchluesselAusgabe) {
  Object.assign(rueckgabe, { id: a.id, bis: heuteIso() < a.von ? a.von : heuteIso() });
}

async function zuruecknehmen(a: SchluesselAusgabe) {
  if (await ausfuehren(() => api.ausgabeZurueck(a.id, rueckgabe.bis), `Von ${a.name} zurückgenommen.`)) rueckgabe.id = null;
}

async function korrigiert(a: SchluesselAusgabe, e: AusgabeEingabe) {
  if (await ausfuehren(() => api.ausgabeAendern(a.id, e), 'Gespeichert.')) korrigieren.value = null;
}

async function ausgabeLoeschen(a: SchluesselAusgabe) {
  if (!window.confirm(`Ausgabe an ${a.name} ganz löschen? Nur für Fehleingaben – sonst „zurücknehmen“.`)) return;
  await ausfuehren(() => api.ausgabeLoeschen(a.id), 'Gelöscht.');
}

async function loeschen() {
  if (!window.confirm(`${name.value} löschen?`)) return;
  fehler.value = '';
  try {
    await api.schliessmittelLoeschen(props.id);
    await router.replace('/schluessel');
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}
</script>

<template>
  <div class="container medium">
    <p class="small"><RouterLink to="/schluessel">← Schlüssel &amp; Chips</RouterLink></p>
    <h1 v-if="s">{{ name }}
      <span v-if="s.status !== 'Aktiv'" class="tag" :class="SCHLIESSMITTEL_STATUS[s.status]?.klasse" style="vertical-align: middle">
        {{ SCHLIESSMITTEL_STATUS[s.status]?.text }}</span>
      <AenderungsHistorie typ="Schliessmittel" :id="s.id" :titel="name" style="margin-left: .5rem; vertical-align: middle" /><SeitenKnoepfe /></h1>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>
    <template v-if="daten && s">
      <SchliessmittelFormular v-if="bearbeiten" :wert="s" @gespeichert="gespeichert" @abbrechen="bearbeiten = false" />
      <div v-else class="card">
        <div class="row" style="align-items: baseline">
          <span class="muted">{{ s.art === 'Chip' ? 'Programmiert für' : 'Schließt' }}</span>
          <span class="spacer"></span>
          <button v-if="darf" type="button" class="btn secondary small" @click="bearbeiten = true">
            {{ s.art === 'Chip' ? 'Programmieren / bearbeiten' : 'Bearbeiten' }}</button>
        </div>
        <div style="margin-top: .3rem">
          <RouterLink v-for="t in s.tore" :key="t.id" :to="`/schluessel/tor/${t.id}`" class="tag">{{ t.name }}</RouterLink>
          <span v-if="!s.tore.length" class="muted">{{ s.art === 'Chip' ? 'noch für kein Tor programmiert' : 'kein Tor eingetragen' }}</span>
        </div>
        <p v-if="s.bezeichnung || s.bemerkung" class="small" style="margin: .5rem 0 0">
          <strong v-if="s.bezeichnung">{{ s.bezeichnung }}</strong><template v-if="s.bezeichnung && s.bemerkung"> · </template>{{ s.bemerkung }}</p>
      </div>

      <h3>Ausgabe</h3>
      <template v-if="s.inhaber">
        <p>
          <RouterLink v-if="auth.hat('mitglieder.lesen')" :to="`/mitglieder/${s.inhaber.mitgliedId}?tab=schluessel`"><strong>{{ s.inhaber.name }}</strong></RouterLink>
          <strong v-else>{{ s.inhaber.name }}</strong>
          <span class="small muted"> Nr. {{ s.inhaber.mitgliedsnummer }}</span>
          <span v-if="s.inhaber.ausgetreten" class="tag bad" style="margin-left: .3rem">ausgetreten – zurückholen</span>
          <br /><span class="small">{{ s.inhaber.aktiv ? 'seit' : 'ab' }} {{ fmtTag(s.inhaber.von) }}<template v-if="s.inhaber.bis"> bis {{ fmtTag(s.inhaber.bis) }}</template>
            <template v-if="s.inhaber.bemerkung"> · {{ s.inhaber.bemerkung }}</template></span>
        </p>
        <div v-if="darf && rueckgabe.id !== s.inhaber.id" class="row">
          <button type="button" class="btn small" @click="rueckgabeOeffnen(s.inhaber)">Zurücknehmen</button>
        </div>
        <form v-if="rueckgabe.id === s.inhaber.id" class="row einschub" @submit.prevent="zuruecknehmen(s.inhaber)">
          <label for="rueck-bis">Letzter Tag (zurückgegeben)</label>
          <input id="rueck-bis" v-model="rueckgabe.bis" type="date" required style="width: auto" />
          <button class="btn small" type="submit" :disabled="laeuft">Zurücknehmen</button>
          <button class="btn secondary small" type="button" @click="rueckgabe.id = null">Abbrechen</button>
        </form>
      </template>
      <template v-else>
        <p class="muted">{{ s.status === 'Aktiv' ? 'Im Bestand.' : 'Nicht im Umlauf.' }}</p>
        <button v-if="darf && s.status === 'Aktiv' && !ausgeben.offen" type="button" class="btn small" @click="ausgeben.offen = true">Ausgeben an …</button>
        <div v-if="ausgeben.offen" class="einschub">
          <div class="field">
            <label>Mitglied</label>
            <div v-if="ausgeben.mitglied" class="row"><strong>{{ ausgeben.mitglied.vorname }} {{ ausgeben.mitglied.nachname }}</strong>
              <button class="link small" type="button" @click="ausgeben.mitglied = null">ändern</button></div>
            <MitgliedSuche v-else @waehlen="(m) => (ausgeben.mitglied = m)" />
          </div>
          <AusgabeFormular v-if="ausgeben.mitglied" knopf="Ausgeben" :laeuft="laeuft" @speichern="ausgebenSpeichern"
            @abbrechen="Object.assign(ausgeben, { offen: false, mitglied: null })" />
          <button v-else class="btn secondary small" type="button" @click="ausgeben.offen = false">Abbrechen</button>
        </div>
      </template>

      <template v-if="daten.ausgaben.length">
        <h3>Verlauf</h3>
        <div class="table-wrap">
          <table>
            <thead><tr><th>Mitglied</th><th>Zeitraum</th><th v-if="darf"></th></tr></thead>
            <tbody>
              <template v-for="a in daten.ausgaben" :key="a.id">
                <tr :style="a.aktiv ? '' : 'color: var(--muted)'">
                  <td>{{ a.name }}<div v-if="a.bemerkung" class="small muted">{{ a.bemerkung }}</div></td>
                  <td class="small">{{ fmtTag(a.von) }} – {{ a.bis ? fmtTag(a.bis) : 'heute' }}</td>
                  <td v-if="darf" class="small aktionen">
                    <button class="link" type="button" @click="korrigieren = korrigieren === a.id ? null : a.id">korrigieren</button>
                    <button class="link" type="button" @click="ausgabeLoeschen(a)">löschen</button>
                  </td>
                </tr>
                <tr v-if="korrigieren === a.id">
                  <td colspan="3">
                    <AusgabeFormular :wert="{ von: a.von, bis: a.bis, bemerkung: a.bemerkung }" knopf="Speichern" :laeuft="laeuft"
                      @speichern="(e) => korrigiert(a, e)" @abbrechen="korrigieren = null" />
                  </td>
                </tr>
              </template>
            </tbody>
          </table>
        </div>
      </template>
      <p v-if="darf && !daten.ausgaben.length" style="margin-top: 1.5rem">
        <button type="button" class="btn danger small" @click="loeschen">Löschen</button>
        <span class="small muted"> – nur solange er nie ausgegeben war; sonst als „ausgemustert“ kennzeichnen.</span>
      </p>
    </template>
  </div>
</template>

<style scoped>
.aktionen button { display: block; margin: 0 0 .3rem; white-space: nowrap; }
a.tag { text-decoration: none; }
</style>
