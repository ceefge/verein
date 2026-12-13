<script setup lang="ts">
import { computed, onMounted, ref } from 'vue';
import { api } from '@/api/client';
import type { SpeicherAnhang, SpeicherArt, SpeicherUebersicht } from '@/api/types';
import { fmtDatum } from '@/format';

/**
 * Meine Daten → Speicherplatz: wie viel meiner Anhänge und Fotos belegen, gemessen am Kontingent, und die Liste zum gezielten
 * Löschen (größte zuerst). Chat-Nachrichten und Logbucheinträge bleiben dabei stehen – nur der Anhang verschwindet.
 */
const daten = ref<SpeicherUebersicht | null>(null);
const fehler = ref('');
const laeuft = ref(false);
const filter = ref<SpeicherArt | ''>('');
const sortierung = ref<'groesse' | 'datum'>('groesse');
const gewaehlt = ref(new Set<string>());

const ARTEN: Record<SpeicherArt, string> = { chat: 'Chat', logbuch: 'Logbuch', bild: 'Foto', boot: 'Boot', ort: 'Ort' };
const schluessel = (a: SpeicherAnhang) => `${a.art}:${a.id}`;

async function laden() {
  try {
    daten.value = await api.speicher();
    gewaehlt.value = new Set();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}
onMounted(laden);

const mb = (b: number) => (b === 0 ? '0 MB' : b < 1048576 ? `${Math.max(1, Math.round(b / 1024))} KB`
  : b >= 100 * 1048576 ? `${Math.round(b / 1048576)} MB` : `${(b / 1048576).toLocaleString('de-DE', { maximumFractionDigits: 1 })} MB`);
const anteil = computed(() => (daten.value && daten.value.max > 0 ? Math.min(1, daten.value.belegt / daten.value.max) : daten.value?.belegt ? 1 : 0));
const liste = computed(() => (daten.value?.anhaenge ?? [])
  .filter((a) => !filter.value || a.art === filter.value)
  .slice()
  .sort((x, y) => (sortierung.value === 'groesse' ? y.groesse - x.groesse : y.datum.localeCompare(x.datum))));
const auswahlGroesse = computed(() => liste.value.filter((a) => gewaehlt.value.has(schluessel(a))).reduce((s, a) => s + a.groesse, 0));

function umschalten(a: SpeicherAnhang, an: boolean) {
  const s = new Set(gewaehlt.value);
  if (an) s.add(schluessel(a));
  else s.delete(schluessel(a));
  gewaehlt.value = s;
}

function link(a: SpeicherAnhang) {
  if (!a.ortId) return null;
  if (a.art === 'chat') return `/chat/${a.ortId}`;
  if (a.art === 'logbuch' || a.art === 'boot' || a.ort === 'Bootsfoto') return `/boote/${a.ortId}`;
  if (a.art === 'ort') return { path: '/tiden', query: { ansicht: 'karte', ort: a.ortId } };
  return '/profil';
}

async function loeschen() {
  const weg = liste.value.filter((a) => gewaehlt.value.has(schluessel(a)));
  if (!weg.length || !window.confirm(`${weg.length} ${weg.length === 1 ? 'Anhang' : 'Anhänge'} (${mb(auswahlGroesse.value)}) endgültig löschen? Nachrichten und Logbucheinträge bleiben ohne Anhang stehen.`)) return;
  laeuft.value = true;
  fehler.value = '';
  try {
    for (const a of weg) {
      if (a.art === 'bild') await api.bildLoeschen(a.id);
      else if (a.art === 'boot') await api.bootDateiLoeschen(a.id);
      else await api.speicherLoeschen(a.art, a.id);
    }
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
    await laden();
  }
}
</script>

<template>
  <section class="card">
    <h2 style="margin-top: 0">Speicherplatz</h2>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <p v-if="!daten" class="muted">Lade …</p>
    <template v-else>
      <div class="meter-kopf">
        <span class="wert">{{ mb(daten.belegt) }}</span>
        <span class="muted">von {{ mb(daten.max) }} belegt ({{ Math.round(anteil * 100) }} %)</span>
      </div>
      <div class="meter" role="meter" :aria-valuenow="daten.belegt" aria-valuemin="0" :aria-valuemax="daten.max"
        :aria-label="`Speicherplatz: ${mb(daten.belegt)} von ${mb(daten.max)} belegt`">
        <div class="fuellung" :class="{ voll: anteil >= 0.9 }" :style="{ width: `${Math.max(anteil * 100, daten.belegt ? 1 : 0)}%` }"></div>
      </div>
      <p v-if="anteil >= 0.9" class="small" role="status">⚠️ Fast voll – neue Anhänge werden abgelehnt, sobald das Kontingent erreicht ist.</p>
      <p class="small muted">Chat-Anhänge {{ mb(daten.chat) }} · Logbuch {{ mb(daten.logbuch) }} · Fotos {{ mb(daten.bilder) }} · Bootsbeschreibungen und -anhänge {{ mb(daten.boot) }}.
        Haftpflicht-Nachweise zählen nicht mit. Mehr Platz vergibt die Verwaltung.</p>

      <div class="row werkzeug">
        <select v-model="filter" aria-label="Art filtern">
          <option value="">Alle ({{ daten.anhaenge.length }})</option>
          <option v-for="(t, k) in ARTEN" :key="k" :value="k">{{ t }} ({{ daten.anhaenge.filter((a) => a.art === k).length }})</option>
        </select>
        <select v-model="sortierung" aria-label="Sortierung">
          <option value="groesse">größte zuerst</option>
          <option value="datum">neueste zuerst</option>
        </select>
        <span class="spacer"></span>
        <button type="button" class="btn small danger" :disabled="laeuft || !gewaehlt.size" @click="loeschen">
          {{ gewaehlt.size ? `${gewaehlt.size} löschen (${mb(auswahlGroesse)})` : 'Auswahl löschen' }}</button>
      </div>
      <p v-if="!liste.length" class="muted">Keine Anhänge.</p>
      <table v-else class="tabelle small">
        <thead><tr><th></th><th>Datei</th><th>Art</th><th>Wo</th><th>Datum</th><th class="zahl">Größe</th></tr></thead>
        <tbody>
          <tr v-for="a in liste" :key="schluessel(a)">
            <td><input type="checkbox" :checked="gewaehlt.has(schluessel(a))" :aria-label="`${a.dateiname} auswählen`"
              @change="umschalten(a, ($event.target as HTMLInputElement).checked)" /></td>
            <td class="datei">{{ a.dateiname }}</td>
            <td>{{ ARTEN[a.art] }}</td>
            <td><RouterLink v-if="link(a)" :to="link(a)!">{{ a.ort }}</RouterLink><template v-else>{{ a.ort }}</template></td>
            <td>{{ fmtDatum(a.datum) }}</td>
            <td class="zahl">{{ mb(a.groesse) }}</td>
          </tr>
        </tbody>
      </table>
    </template>
  </section>
</template>

<style scoped>
.meter-kopf { display: flex; gap: .5rem; align-items: baseline; }
.meter-kopf .wert { font-size: 1.6rem; font-weight: 600; }
.meter { height: 10px; border-radius: 5px; background: var(--line); overflow: hidden; margin: .3rem 0 .4rem; }
.fuellung { height: 100%; background: var(--navy, #012a3f); border-radius: 5px; }
.fuellung.voll { background: var(--bad); }
.werkzeug { gap: .4rem; margin: .6rem 0; flex-wrap: wrap; }
.werkzeug select { width: auto; }
.zahl { text-align: right; white-space: nowrap; }
.datei { overflow-wrap: anywhere; }
</style>
