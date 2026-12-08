<script setup lang="ts">
import { computed, nextTick, onMounted, reactive, ref, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { api, herunterladen } from '@/api/client';
import type { EinsatzStatus, MitgliedListe, Zettel } from '@/api/types';
import MitgliedSuche from '@/components/MitgliedSuche.vue';
import { fmtDatum, fmtRelativ, fmtZahl, heuteIso } from '@/format';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';
import AenderungsHistorie from '@/components/AenderungsHistorie.vue';

/**
 * Stundenzettel zentral eingeben (Geschäftsstelle, Vorstand, Admin): Kopf mit Datum und Bezeichnung (optional
 * Arbeitsdienst), darunter je Zeile Mitglied und Stunden. Ausgelegt auf schnelles Abtippen: Mitglied suchen → Enter →
 * Stunden → Enter = nächste Zeile. Alle Zeilen gelten nach dem Speichern als bestätigt.
 */
const props = defineProps<{ id: string }>();
const route = useRoute();
const router = useRouter();
const neu = computed(() => props.id === 'neu');

interface Zeile { key: number; id: string | null; mitgliedId: string; name: string; nr: number | null; stunden: number | null; taetigkeit: string; datum: string; status?: EinsatzStatus }

let naechster = 1;
const kopf = reactive({ datum: heuteIso(), bezeichnung: '', terminId: '', bemerkung: '', vorgabe: 3 as number | null });
const zeilen = ref<Zeile[]>([]);
const geladen = ref<Zettel | null>(null);
const termine = ref<{ id: string; titel: string; beginn: string }[]>([]);
const fehler = ref('');
const meldung = ref(route.query.gespeichert ? 'Stundenzettel gespeichert – die Stunden sind bestätigt.' : '');
const laeuft = ref(false);
const geaendert = ref(false);
const loeschenFragen = ref(false);

const gefuellt = computed(() => zeilen.value.filter((z) => z.mitgliedId));
const summe = computed(() => gefuellt.value.reduce((a, z) => a + (z.stunden ?? 0), 0));
const doppelt = computed(() => {
  const gesehen = new Set<string>();
  const d = new Set<string>();
  for (const z of gefuellt.value) {
    const k = `${z.mitgliedId}|${z.datum || kopf.datum}`;
    if (gesehen.has(k)) d.add(k);
    gesehen.add(k);
  }
  return d;
});
const istDoppelt = (z: Zeile) => !!z.mitgliedId && doppelt.value.has(`${z.mitgliedId}|${z.datum || kopf.datum}`);

function leereZeile(): Zeile {
  return { key: naechster++, id: null, mitgliedId: '', name: '', nr: null, stunden: kopf.vorgabe, taetigkeit: '', datum: '' };
}

/** Am Ende steht immer eine leere Zeile zum Weitertippen. */
function leerAmEnde() {
  const letzte = zeilen.value[zeilen.value.length - 1];
  if (!letzte || letzte.mitgliedId) zeilen.value.push(leereZeile());
}

async function fokus(key: number, feld: 'suche' | 'stunden') {
  await nextTick();
  const el = document.querySelector<HTMLInputElement>(`[data-zeile="${key}"] ${feld === 'suche' ? '.suche input' : 'input.stunden'}`);
  el?.focus();
  el?.select?.();
}

function waehlen(z: Zeile, m: MitgliedListe) {
  z.mitgliedId = m.id;
  z.name = `${m.nachname}, ${m.vorname}`;
  z.nr = m.mitgliedsnummer;
  if (z.stunden == null) z.stunden = kopf.vorgabe;
  geaendert.value = true;
  leerAmEnde();
  void fokus(z.key, 'stunden');
}

function weiter(z: Zeile) {
  leerAmEnde();
  const i = zeilen.value.indexOf(z);
  const n = zeilen.value[i + 1];
  if (n) void fokus(n.key, n.mitgliedId ? 'stunden' : 'suche');
}

function mitgliedAendern(z: Zeile) {
  z.mitgliedId = '';
  z.name = '';
  z.nr = null;
  void fokus(z.key, 'suche');
}

function entfernen(z: Zeile) {
  zeilen.value = zeilen.value.filter((x) => x !== z);
  geaendert.value = true;
  leerAmEnde();
}

function terminGewaehlt() {
  const t = termine.value.find((x) => x.id === kopf.terminId);
  if (!t) return;
  kopf.datum = t.beginn.slice(0, 10);
  if (!kopf.bezeichnung.trim()) kopf.bezeichnung = t.titel;
}

function uebernehmen(z: Zettel) {
  geladen.value = z;
  kopf.datum = z.datum;
  kopf.bezeichnung = z.bezeichnung;
  kopf.terminId = z.terminId ?? '';
  kopf.bemerkung = z.bemerkung;
  zeilen.value = z.zeilen.map((x) => ({
    key: naechster++, id: x.id, mitgliedId: x.mitgliedId, name: x.name, nr: x.mitgliedsnummer, stunden: x.stunden,
    taetigkeit: x.taetigkeit === z.bezeichnung ? '' : x.taetigkeit, datum: x.datum === z.datum ? '' : x.datum, status: x.status,
  }));
  leerAmEnde();
  geaendert.value = false;
}

async function laden() {
  fehler.value = '';
  termine.value = await api.stundenTermine().catch(() => []);
  if (neu.value) {
    geladen.value = null;
    Object.assign(kopf, { datum: heuteIso(), bezeichnung: '', terminId: '', bemerkung: '' });
    zeilen.value = [leereZeile()];
    geaendert.value = false;
    void fokus(zeilen.value[0]!.key, 'suche');
    return;
  }
  try {
    uebernehmen(await api.zettel(props.id));
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function speichern() {
  fehler.value = '';
  meldung.value = '';
  if (doppelt.value.size) {
    fehler.value = 'Ein Mitglied steht für denselben Tag doppelt auf dem Zettel.';
    return;
  }
  const eingabe = {
    datum: kopf.datum, bezeichnung: kopf.bezeichnung, terminId: kopf.terminId || null, bemerkung: kopf.bemerkung,
    zeilen: gefuellt.value.map((z) => ({ id: z.id, mitgliedId: z.mitgliedId, stunden: z.stunden ?? 0, taetigkeit: z.taetigkeit, datum: z.datum || null })),
  };
  laeuft.value = true;
  try {
    if (neu.value) {
      const r = await api.zettelAnlegen(eingabe);
      geaendert.value = false;
      await router.replace({ path: `/arbeitsstunden/zettel/${r.id}`, query: { gespeichert: '1' } });
    } else {
      uebernehmen(await api.zettelAendern(props.id, eingabe));
      meldung.value = 'Änderungen gespeichert und in der Historie der Mitglieder vermerkt.';
    }
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

async function pdf() {
  if (!geladen.value) return;
  try {
    herunterladen(await api.zettelPdf(props.id), `Stundenzettel-${geladen.value.datum}.pdf`);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function loeschen() {
  laeuft.value = true;
  try {
    await api.zettelLoeschen(props.id);
    geaendert.value = false;
    await router.push({ path: '/arbeitsstunden', query: { tab: 'zettel' } });
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

watch(() => props.id, () => {
  meldung.value = route.query.gespeichert ? 'Stundenzettel gespeichert – die Stunden sind bestätigt.' : '';
  void laden();
});
watch(kopf, () => { geaendert.value = true; }, { deep: true, flush: 'sync' });
onMounted(laden);
</script>

<template>
  <div class="container">
    <p class="small"><RouterLink :to="{ path: '/arbeitsstunden', query: { tab: 'zettel' } }">← Stundenzettel</RouterLink></p>
    <h1>{{ neu ? 'Stundenzettel eingeben' : `Stundenzettel: ${geladen?.bezeichnung ?? ''}` }}<SeitenKnoepfe /></h1>
    <p v-if="geladen" class="small muted">
      Eingegeben von {{ geladen.erfasstVon ?? 'unbekannt' }} {{ fmtRelativ(geladen.erfasstAm) }}<template v-if="geladen.geaendertAm">, zuletzt geändert {{ fmtRelativ(geladen.geaendertAm) }}</template>.
    </p>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>

    <form @submit.prevent="speichern" @keydown.enter.ctrl.prevent="speichern">
      <div class="card">
        <div class="fields">
          <div v-if="termine.length" class="field">
            <label for="zt">Arbeitsdienst (optional)</label>
            <select id="zt" v-model="kopf.terminId" @change="terminGewaehlt">
              <option value="">– kein Arbeitsdienst –</option>
              <option v-for="t in termine" :key="t.id" :value="t.id">{{ t.titel }} ({{ fmtDatum(t.beginn) }})</option>
            </select>
          </div>
          <div class="field"><label for="zd">Datum laut Zettel</label><input id="zd" v-model="kopf.datum" type="date" :max="heuteIso()" required /></div>
          <div class="field"><label for="zv">Stunden je Zeile (Vorgabe)</label>
            <input id="zv" v-model.number="kopf.vorgabe" type="number" min="0.25" max="16" step="0.25" /></div>
        </div>
        <div class="field"><label for="zb">Bezeichnung / Tätigkeit</label>
          <input id="zb" v-model="kopf.bezeichnung" required maxlength="300" placeholder="z. B. Arbeitsdienst Kranen, Vereinsheim putzen" /></div>
        <div class="field" style="margin-bottom: 0"><label for="zm">Bemerkung (optional)</label>
          <input id="zm" v-model="kopf.bemerkung" maxlength="1000" placeholder="z. B. unterschrieben von …, Zettel-Nr." /></div>
      </div>

      <div class="card">
        <div class="row" style="margin-bottom: .5rem">
          <h2 style="margin: 0">Zeilen</h2>
          <span class="muted small">{{ gefuellt.length }} Mitglieder · {{ fmtZahl(summe) }} Stunden</span>
          <span class="spacer"></span>
          <span class="small muted">Mitglied suchen → Enter → Stunden → Enter = nächste Zeile · Strg+Enter speichert</span>
        </div>
        <div class="table-wrap">
          <table class="zettel">
            <thead><tr><th style="width: 2rem">#</th><th>Mitglied</th><th class="zahl" style="width: 6rem">Stunden</th>
              <th>Tätigkeit (leer = Bezeichnung)</th><th style="width: 10rem">Datum (leer = Zettel)</th><th style="width: 2rem"></th></tr></thead>
            <tbody>
              <tr v-for="(z, i) in zeilen" :key="z.key" :data-zeile="z.key" :class="{ doppelt: istDoppelt(z) }">
                <td class="muted">{{ z.mitgliedId ? i + 1 : '' }}</td>
                <td>
                  <div v-if="z.mitgliedId" class="row" style="gap: .4rem; flex-wrap: nowrap">
                    <RouterLink :to="`/mitglieder/${z.mitgliedId}?tab=stunden`" target="_blank">{{ z.name }}</RouterLink>
                    <span class="muted small">Nr. {{ z.nr }}</span>
                    <span v-if="z.status && z.status !== 'Bestaetigt'" class="tag warn small" title="Wird beim Speichern wieder bestätigt.">{{ z.status === 'Abgelehnt' ? 'abgelehnt' : 'offen' }}</span>
                    <span v-if="istDoppelt(z)" class="tag bad small">doppelt</span>
                    <button class="btn secondary small" type="button" tabindex="-1" @click="mitgliedAendern(z)">ändern</button>
                  </div>
                  <MitgliedSuche v-else :platzhalter="i === 0 ? 'Mitglied suchen (Name oder Nummer)' : 'nächstes Mitglied …'" @waehlen="(m) => waehlen(z, m)" />
                </td>
                <td class="zahl">
                  <input v-if="z.mitgliedId" v-model.number="z.stunden" class="stunden" type="number" min="0.25" max="16" step="0.25" required
                    @input="geaendert = true" @keydown.enter.exact.prevent="weiter(z)" />
                </td>
                <td><input v-if="z.mitgliedId" v-model="z.taetigkeit" maxlength="300" :placeholder="kopf.bezeichnung" @input="geaendert = true"
                  @keydown.enter.exact.prevent="weiter(z)" /></td>
                <td><input v-if="z.mitgliedId" v-model="z.datum" type="date" :max="heuteIso()" @input="geaendert = true" /></td>
                <td><button v-if="z.mitgliedId" class="btn secondary small" type="button" tabindex="-1" title="Zeile entfernen" @click="entfernen(z)">✕</button></td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>

      <div class="row">
        <button class="btn" type="submit" :disabled="laeuft || gefuellt.length === 0 || (!neu && !geaendert)">
          {{ neu ? `Speichern und ${fmtZahl(summe)} Std. bestätigen` : 'Änderungen speichern' }}
        </button>
        <RouterLink v-if="!neu" class="btn secondary" to="/arbeitsstunden/zettel/neu">Nächster Zettel</RouterLink>
        <button v-if="!neu" class="btn secondary" type="button" :disabled="geaendert" :title="geaendert ? 'Erst speichern' : ''" @click="pdf">PDF</button>
        <AenderungsHistorie v-if="!neu && geladen" typ="Stundenzettel" :id="geladen.id" :titel="geladen.bezeichnung" />
        <span class="spacer"></span>
        <template v-if="!neu">
          <button v-if="!loeschenFragen" class="btn secondary" type="button" @click="loeschenFragen = true">Zettel löschen …</button>
          <template v-else>
            <span class="small">Alle {{ geladen?.zeilen.length }} Einträge werden zurückgenommen.</span>
            <button class="btn danger" type="button" :disabled="laeuft" @click="loeschen">Endgültig löschen</button>
            <button class="btn secondary" type="button" @click="loeschenFragen = false">Abbrechen</button>
          </template>
        </template>
      </div>
    </form>
  </div>
</template>

<style scoped>
.zettel td { vertical-align: middle; }
.zettel input { margin: 0; }
.zettel input.stunden { width: 5.5rem; text-align: right; }
.zettel tr.doppelt td { background: var(--bad-bg); }
</style>
