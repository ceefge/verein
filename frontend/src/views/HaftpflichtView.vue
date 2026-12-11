<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import { api } from '@/api/client';
import type { HaftpflichtZeile } from '@/api/types';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';
import { fmtTag, HAFTPFLICHT_STAND, heuteIso } from '@/format';
import { useAuthStore } from '@/stores/auth';

/** Auswertung: Lieger mit/ohne gültigen Haftpflicht-Nachweis; ausstehende auswählen und per Chat oder Mail erinnern. */
const auth = useAuthStore();
const zeilen = ref<HaftpflichtZeile[]>([]);
const fehler = ref('');
const meldung = ref('');
const laeuft = ref(false);
const anlage = ref<'hafen' | 'winterlager' | 'alle'>('hafen');
const filter = ref<'alle' | 'ausstehend' | 'pruefen' | 'bald' | 'gueltig'>('ausstehend');
const gewaehlt = ref<Set<string>>(new Set());
const weg = ref<'chat' | 'mail'>(auth.modulAktiv('chat') ? 'chat' : 'mail');
const text = ref('');
const fmt = new Intl.DateTimeFormat('de-DE', { dateStyle: 'short' });

/** In 30 Tagen. */
const bald = (() => {
  const d = new Date();
  d.setDate(d.getDate() + 30);
  return d.toISOString().slice(0, 10);
})();

/** Ohne gültigen Nachweis: keiner, abgelehnt oder abgelaufen (ungeprüfte zählen extra unter „zu prüfen“). */
const ausstehend = (z: HaftpflichtZeile) => z.stand === 'Keine' || z.stand === 'Abgelehnt' || z.stand === 'Abgelaufen';
const laeuftBaldAb = (z: HaftpflichtZeile) => z.stand === 'Gueltig' && !!z.gueltigBis && z.gueltigBis <= bald;

const zaehler = computed(() => ({
  alle: zeilen.value.length,
  ausstehend: zeilen.value.filter(ausstehend).length,
  pruefen: zeilen.value.filter((z) => z.stand === 'Offen').length,
  bald: zeilen.value.filter(laeuftBaldAb).length,
  gueltig: zeilen.value.filter((z) => z.stand === 'Gueltig').length,
}));

const sichtbar = computed(() => zeilen.value.filter((z) => {
  switch (filter.value) {
    case 'ausstehend': return ausstehend(z);
    case 'pruefen': return z.stand === 'Offen';
    case 'bald': return laeuftBaldAb(z);
    case 'gueltig': return z.stand === 'Gueltig';
    default: return true;
  }
}));

/** Erinnern lässt sich nur an Eigner (nicht Vereinsboote) mit Konto (Chat) bzw. Mailadresse (Mail). */
const erreichbar = (z: HaftpflichtZeile) => !!z.eignerId && (weg.value === 'chat' ? z.hatKonto : z.hatMail);
const auswahl = computed(() => sichtbar.value.filter((z) => gewaehlt.value.has(z.bootId)));

async function laden() {
  fehler.value = '';
  try {
    zeilen.value = await api.haftpflichtAuswertung(anlage.value);
    gewaehlt.value = new Set([...gewaehlt.value].filter((id) => zeilen.value.some((z) => z.bootId === id)));
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}
watch(anlage, laden, { immediate: true });

function umschalten(id: string) {
  const s = new Set(gewaehlt.value);
  if (s.has(id)) s.delete(id);
  else s.add(id);
  gewaehlt.value = s;
}

function alleAusstehenden() {
  gewaehlt.value = new Set(zeilen.value.filter((z) => (ausstehend(z) || laeuftBaldAb(z)) && erreichbar(z)).map((z) => z.bootId));
  if (filter.value !== 'alle' && filter.value !== 'ausstehend') filter.value = 'alle';
}

function keine() {
  gewaehlt.value = new Set();
}

const alleSichtbarenGewaehlt = computed(() => sichtbar.value.length > 0 && sichtbar.value.every((z) => gewaehlt.value.has(z.bootId)));
function sichtbareUmschalten() {
  const s = new Set(gewaehlt.value);
  if (alleSichtbarenGewaehlt.value) sichtbar.value.forEach((z) => s.delete(z.bootId));
  else sichtbar.value.filter(erreichbar).forEach((z) => s.add(z.bootId));
  gewaehlt.value = s;
}

async function erinnern() {
  const ids = auswahl.value.map((z) => z.bootId);
  if (!ids.length) return;
  const art = weg.value === 'chat' ? 'Chat-Nachricht' : 'Mail';
  if (!window.confirm(`${ids.length} Erinnerung(en) per ${art} senden?`)) return;
  fehler.value = '';
  meldung.value = '';
  laeuft.value = true;
  try {
    const r = await api.haftpflichtErinnern(ids, weg.value, text.value);
    meldung.value = `${r.gesendet} Erinnerung(en) per ${art} ${weg.value === 'mail' ? 'in den Postausgang gelegt' : 'gesendet'}.`
      + (r.uebersprungen.length ? ` Nicht erreicht: ${r.uebersprungen.join('; ')}.` : '');
    gewaehlt.value = new Set();
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}
</script>

<template>
  <div class="container">
    <p class="small"><RouterLink to="/boote">← Boote</RouterLink></p>
    <h1>Haftpflicht der Lieger<SeitenKnoepfe /></h1>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>

    <div class="row" style="margin-bottom: .75rem">
      <select v-model="anlage" style="width: auto" aria-label="Lieger">
        <option value="hafen">Hafenlieger</option>
        <option value="winterlager">Winterlager</option>
        <option value="alle">alle mit Vereinsplatz</option>
      </select>
      <select v-model="filter" style="width: auto" aria-label="Stand">
        <option value="ausstehend">ohne gültigen Nachweis ({{ zaehler.ausstehend }})</option>
        <option value="pruefen">zu prüfen ({{ zaehler.pruefen }})</option>
        <option value="bald">läuft in 30 Tagen ab ({{ zaehler.bald }})</option>
        <option value="gueltig">gültig ({{ zaehler.gueltig }})</option>
        <option value="alle">alle ({{ zaehler.alle }})</option>
      </select>
    </div>
    <p class="small muted" style="margin-top: 0">
      {{ zaehler.gueltig }} von {{ zaehler.alle }} Booten mit gültigem Nachweis · {{ zaehler.pruefen }} warten auf Prüfung ·
      {{ zaehler.ausstehend }} ohne gültigen Nachweis</p>

    <div class="table-wrap">
      <table>
        <thead>
          <tr>
            <th style="width: 2rem"><input type="checkbox" :checked="alleSichtbarenGewaehlt" aria-label="Alle sichtbaren auswählen" @change="sichtbareUmschalten" /></th>
            <th>Boot / Eigner</th><th>Stand</th><th>Erinnert</th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="z in sichtbar" :key="z.bootId">
            <td><input type="checkbox" :checked="gewaehlt.has(z.bootId)" :disabled="!erreichbar(z) && !gewaehlt.has(z.bootId)"
              :title="!z.eignerId ? 'Vereinsboot' : !erreichbar(z) ? (weg === 'chat' ? 'Eigner hat kein Konto' : 'Eigner hat keine Mailadresse') : ''"
              :aria-label="`${z.boot} auswählen`" @change="umschalten(z.bootId)" /></td>
            <td>
              <RouterLink :to="`/boote/${z.bootId}`"><strong>{{ z.boot }}</strong></RouterLink>
              <div class="small">{{ z.eigner }}<span v-if="z.eignerId && !z.hatKonto" class="muted"> · kein Konto</span></div>
              <div class="small muted">{{ z.plaetze.join(', ') }}</div>
            </td>
            <td>
              <span class="tag" :class="laeuftBaldAb(z) ? 'warn' : HAFTPFLICHT_STAND[z.stand]?.klasse">{{ HAFTPFLICHT_STAND[z.stand]?.text }}</span>
              <div v-if="z.gueltigBis" class="small" style="white-space: nowrap">bis {{ fmtTag(z.gueltigBis) }}</div>
              <div v-if="z.versicherer" class="small muted">{{ z.versicherer }}</div>
            </td>
            <td class="small" style="white-space: nowrap">{{ z.letzteErinnerung ? fmt.format(new Date(z.letzteErinnerung)) : '–' }}</td>
          </tr>
          <tr v-if="!sichtbar.length"><td colspan="4" class="muted">Keine Boote in dieser Auswahl.</td></tr>
        </tbody>
      </table>
    </div>

    <section class="card" style="margin-top: 1rem">
      <h3 style="margin-top: 0">Erinnerung senden</h3>
      <div class="row" style="margin-bottom: .5rem">
        <button type="button" class="btn secondary small" @click="alleAusstehenden">Alle ausstehenden auswählen</button>
        <button v-if="gewaehlt.size" type="button" class="link small" @click="keine">Auswahl aufheben</button>
        <span class="small muted">{{ auswahl.length }} ausgewählt</span>
      </div>
      <div class="row" style="margin-bottom: .5rem">
        <label class="check"><input v-model="weg" type="radio" value="chat" :disabled="!auth.modulAktiv('chat')" /> Chat (Direktnachricht von dir)</label>
        <label class="check"><input v-model="weg" type="radio" value="mail" /> Mail</label>
      </div>
      <div class="field">
        <label for="er-text">Text (leer = Standardtext je nach Stand; {vorname} und {boot} werden ersetzt)</label>
        <textarea id="er-text" v-model="text" rows="3" maxlength="2000"
          placeholder="Hallo {vorname}, für dein Boot „{boot}“ liegt uns noch kein Nachweis der Haftpflichtversicherung vor. Bitte lade ein Foto oder einen Scan der aktuellen Police beim Boot hoch."></textarea>
        <p class="small muted" style="margin: .25rem 0 0">Der Link zum Boot wird angehängt. Stand heute: {{ fmtTag(heuteIso()) }}.</p>
      </div>
      <button type="button" class="btn small" :disabled="!auswahl.length || laeuft" @click="erinnern">
        Erinnerung an {{ auswahl.length }} senden</button>
    </section>
  </div>
</template>
