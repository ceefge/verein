<script setup lang="ts">
import { computed, reactive, ref, watch } from 'vue';
import { ApiError, api } from '@/api/client';
import type { Befund, BelegungsArt, Boot, PlatzDetail, PlatzEingabe, Vorschlag } from '@/api/types';
import { fmtTag, fmtZahl, heuteIso, PLATZART_TEXT } from '@/format';
import { useAuthStore } from '@/stores/auth';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';
import AenderungsHistorie from '@/components/AenderungsHistorie.vue';

const props = defineProps<{ id: string }>();
const auth = useAuthStore();
const darf = computed(() => auth.hat('hafen.bearbeiten'));
const daten = ref<PlatzDetail | null>(null);
const fehler = ref('');
const meldung = ref('');
const heute = heuteIso();

async function laden() {
  fehler.value = '';
  try {
    daten.value = await api.platz(props.id);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

watch(() => props.id, laden, { immediate: true });

// ---------- Platz bearbeiten ----------
const bearbeiten = ref(false);
const pf = reactive<PlatzEingabe>({ bereichId: '', nummer: '', platzart: 'Ausleger', maxLaenge: 0, maxBreite: 0, wassertiefe: null, faelltTrocken: false,
  strom: false, wasser: false, gesperrt: false, bemerkung: '', version: 0 });

function bearbeitenStarten() {
  const p = daten.value!.platz;
  Object.assign(pf, { ...p, version: daten.value!.version });
  bearbeiten.value = true;
}

async function platzSpeichern() {
  fehler.value = '';
  try {
    await api.platzAendern(props.id, { ...pf, wassertiefe: pf.wassertiefe === null || (pf.wassertiefe as unknown) === '' ? null : pf.wassertiefe });
    bearbeiten.value = false;
    meldung.value = 'Platz gespeichert.';
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

// ---------- Vergabe ----------
const bootSuche = ref('');
const boote = ref<Boot[]>([]);
const vf = reactive({ boot: null as Boot | null, von: heute, bis: '', art: 'Saison' as BelegungsArt, bemerkung: '', uebergehen: '' });
const befunde = ref<Befund[] | null>(null);
const brauchtBegruendung = ref(false);
const vorschlaege = ref<Vorschlag[]>([]);
let timer: ReturnType<typeof setTimeout> | undefined;

watch(bootSuche, (s) => {
  clearTimeout(timer);
  if (s.trim().length < 2) {
    boote.value = [];
    return;
  }
  timer = setTimeout(async () => { boote.value = await api.boote(s).catch(() => []); }, 200);
});

watch(() => [vf.boot?.id, vf.von, vf.bis], async () => {
  befunde.value = null;
  brauchtBegruendung.value = false;
  vorschlaege.value = [];
  if (!vf.boot || !vf.von) return;
  befunde.value = await api.platzPruefen(props.id, vf.boot.id, vf.von, vf.bis || null).catch(() => null);
  if (befunde.value?.some((b) => b.schwere === 'Fehler') && daten.value) {
    vorschlaege.value = await api.vorschlaege(vf.boot.id, vf.von, vf.bis || null, daten.value.anlage).catch(() => []);
  }
});

async function vergeben() {
  if (!vf.boot) return;
  fehler.value = '';
  meldung.value = '';
  try {
    await api.belegen({ platzId: props.id, bootId: vf.boot.id, von: vf.von, bis: vf.bis || null, art: vf.art, bemerkung: vf.bemerkung, uebergehen: vf.uebergehen });
    meldung.value = `Platz an „${vf.boot.name}“ vergeben.`;
    Object.assign(vf, { boot: null, bemerkung: '', uebergehen: '' });
    bootSuche.value = '';
    await laden();
  } catch (e) {
    if (e instanceof ApiError && e.daten?.befunde) {
      befunde.value = e.daten.befunde as Befund[];
      brauchtBegruendung.value = e.status === 409;
    }
    fehler.value = (e as Error).message;
  }
}

// ---------- Beenden ----------
const beendenId = ref<string | null>(null);
const beendenBis = ref(heute);

async function beenden() {
  if (!beendenId.value) return;
  fehler.value = '';
  try {
    await api.belegungBeenden(beendenId.value, beendenBis.value);
    beendenId.value = null;
    meldung.value = 'Belegung beendet.';
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

const offen = (b: { bis: string | null }) => !b.bis || b.bis >= heute;
</script>

<template>
  <div class="container medium">
    <RouterLink to="/hafen" class="small">← Hafen</RouterLink>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>
    <template v-if="daten">
      <h1>{{ daten.bereich }} {{ daten.platz.nummer }} <span class="small muted">{{ daten.anlage }}</span>
        <AenderungsHistorie typ="Platz" :id="daten.platz.id" :titel="`${daten.bereich} ${daten.platz.nummer}`" style="margin-left: .5rem; vertical-align: middle" /><SeitenKnoepfe /></h1>
      <div class="card">
        <template v-if="!bearbeiten">
          <div class="kennzahlen" style="margin-bottom: .5rem">
            <div class="kennzahl"><div class="wert">{{ fmtZahl(daten.platz.maxLaenge, 'm') }}</div><div class="name">max. Länge</div></div>
            <div class="kennzahl"><div class="wert">{{ fmtZahl(daten.platz.maxBreite, 'm') }}</div><div class="name">max. Breite</div></div>
            <div v-if="daten.platz.wassertiefe !== null" class="kennzahl"><div class="wert">{{ fmtZahl(daten.platz.wassertiefe, 'm') }}</div>
              <div class="name">Wassertiefe MNW{{ daten.platz.faelltTrocken ? ' · fällt trocken' : '' }}</div></div>
          </div>
          <p class="small" style="margin: 0">
            {{ PLATZART_TEXT[daten.platz.platzart] }}<template v-if="daten.platz.strom"> · Strom</template><template v-if="daten.platz.wasser"> · Wasser</template>
            <span v-if="daten.platz.gesperrt" class="tag bad" style="margin-left: .4rem">gesperrt</span>
          </p>
          <p v-if="daten.platz.bemerkung" class="small muted">{{ daten.platz.bemerkung }}</p>
          <button v-if="darf" class="btn secondary small" type="button" style="margin-top: .5rem" @click="bearbeitenStarten">Platz bearbeiten</button>
        </template>
        <form v-else @submit.prevent="platzSpeichern">
          <div class="fields">
            <div class="field"><label for="n">Nummer</label><input id="n" v-model="pf.nummer" required /></div>
            <div class="field"><label for="a">Art</label>
              <select id="a" v-model="pf.platzart"><option v-for="(t, k) in PLATZART_TEXT" :key="k" :value="k">{{ t }}</option></select></div>
            <div class="field"><label for="l">max. Länge (m)</label><input id="l" v-model.number="pf.maxLaenge" type="number" step="0.1" required /></div>
            <div class="field"><label for="b">max. Breite (m)</label><input id="b" v-model.number="pf.maxBreite" type="number" step="0.1" required /></div>
            <div v-if="daten.anlage === 'Hafen'" class="field"><label for="t">Wassertiefe MNW (m)</label><input id="t" v-model.number="pf.wassertiefe" type="number" step="0.1" /></div>
          </div>
          <div class="row" style="margin-bottom: .75rem">
            <label v-if="daten.anlage === 'Hafen'" class="check"><input v-model="pf.faelltTrocken" type="checkbox" /> fällt trocken</label>
            <label class="check"><input v-model="pf.strom" type="checkbox" /> Strom</label>
            <label class="check"><input v-model="pf.wasser" type="checkbox" /> Wasser</label>
            <label class="check"><input v-model="pf.gesperrt" type="checkbox" /> gesperrt</label>
          </div>
          <div class="field"><label for="bm">Bemerkung</label><input id="bm" v-model="pf.bemerkung" maxlength="500" /></div>
          <div class="row">
            <button class="btn small" type="submit">Speichern</button>
            <button class="btn secondary small" type="button" @click="bearbeiten = false">Abbrechen</button>
          </div>
        </form>
      </div>

      <form v-if="darf" class="card" @submit.prevent="vergeben">
        <h2 style="margin-top: 0">Platz vergeben</h2>
        <div class="field">
          <label>Boot</label>
          <div v-if="vf.boot" class="row">
            <strong>{{ vf.boot.name }}</strong> <span class="small muted">{{ vf.boot.typ }} · {{ fmtZahl(vf.boot.laenge) }} × {{ fmtZahl(vf.boot.breite) }} × {{ fmtZahl(vf.boot.tiefgang) }} m · {{ vf.boot.eigner }}</span>
            <button class="link small" type="button" @click="vf.boot = null">ändern</button>
          </div>
          <div v-else class="suche">
            <input v-model="bootSuche" placeholder="Boot oder Eigner suchen" />
            <ul v-if="boote.length" class="suche-liste">
              <li v-for="b in boote" :key="b.id" @mousedown.prevent="vf.boot = b; boote = []">
                <strong>{{ b.name }}</strong> <span class="small muted">{{ b.typ }} · {{ fmtZahl(b.laenge) }} m · {{ b.eigner }}</span>
                <span v-for="p in b.plaetze" :key="p" class="tag">{{ p }}</span>
              </li>
            </ul>
          </div>
        </div>
        <div class="fields">
          <div class="field"><label for="vv">von</label><input id="vv" v-model="vf.von" type="date" required /></div>
          <div class="field"><label for="vb">bis (leer = unbefristet)</label><input id="vb" v-model="vf.bis" type="date" /></div>
          <div class="field"><label for="va">Art</label>
            <select id="va" v-model="vf.art"><option value="Saison">Saison</option><option value="Gast">Gastlieger</option><option value="Vertretung">Vertretung</option></select></div>
        </div>
        <div class="field"><label for="vbm">Bemerkung</label><input id="vbm" v-model="vf.bemerkung" maxlength="500" /></div>
        <template v-if="befunde">
          <div v-if="befunde.length === 0" class="alert ok small">Platzprüfung: passt.</div>
          <div v-for="(b, i) in befunde" :key="i" class="alert small" :class="b.schwere === 'Fehler' ? 'error' : 'warn'">
            <strong>{{ b.schwere }}:</strong> {{ b.text }}
          </div>
        </template>
        <div v-if="vorschlaege.length" class="small" style="margin-bottom: .75rem">
          Passende freie Plätze:
          <RouterLink v-for="v in vorschlaege" :key="v.platzId" :to="`/hafen/platz/${v.platzId}`" class="tag" style="text-decoration: none">
            {{ v.bereich }} {{ v.nummer }} ({{ fmtZahl(v.maxLaenge) }} m)
          </RouterLink>
        </div>
        <div v-if="befunde?.some((b) => b.schwere === 'Warnung') && !befunde.some((b) => b.schwere === 'Fehler')" class="field">
          <label for="vu">Warnungen übergehen – Begründung {{ brauchtBegruendung ? '(erforderlich)' : '' }}</label>
          <input id="vu" v-model="vf.uebergehen" maxlength="300" placeholder="wird protokolliert" />
        </div>
        <button class="btn" type="submit" :disabled="!vf.boot || befunde?.some((b) => b.schwere === 'Fehler')">Vergeben</button>
      </form>

      <h2>Belegungen</h2>
      <div class="table-wrap">
        <table>
          <thead><tr><th>Zeitraum</th><th>Boot</th><th>Eigner</th><th>Art</th><th v-if="darf"></th></tr></thead>
          <tbody>
            <template v-for="b in daten.belegungen" :key="b.id">
              <tr :style="offen(b) ? '' : 'color: var(--muted)'">
                <td>{{ fmtTag(b.von) }} – {{ b.bis ? fmtTag(b.bis) : 'unbefristet' }}</td>
                <td><RouterLink :to="`/hafen/boot/${b.bootId}`"><strong>{{ b.boot }}</strong></RouterLink> <span class="small muted">{{ fmtZahl(b.laenge) }} m</span>
                  <div v-if="b.uebergangen" class="small" style="color: #8a6100">⚠ {{ b.uebergangen }}</div></td>
                <td><RouterLink v-if="b.eignerId" :to="`/mitglieder/${b.eignerId}?tab=hafen`">{{ b.eigner }}</RouterLink><template v-else>{{ b.eigner }}</template></td>
                <td>{{ b.art }}</td>
                <td v-if="darf" class="zahl"><button v-if="offen(b)" class="link small" type="button" @click="beendenId = b.id; beendenBis = b.bis && b.bis < heute ? b.bis : (b.von > heute ? b.von : heute)">beenden</button></td>
              </tr>
              <tr v-if="beendenId === b.id">
                <td colspan="5">
                  <form class="row" @submit.prevent="beenden">
                    <label for="bb" style="margin: 0">letzter Tag</label>
                    <input id="bb" v-model="beendenBis" type="date" :min="b.von" :max="b.bis ?? undefined" style="width: auto" required />
                    <button class="btn small" type="submit">Beenden</button>
                    <button class="btn secondary small" type="button" @click="beendenId = null">Abbrechen</button>
                  </form>
                </td>
              </tr>
            </template>
            <tr v-if="daten.belegungen.length === 0"><td :colspan="darf ? 5 : 4" class="muted">Noch nie belegt.</td></tr>
          </tbody>
        </table>
      </div>
    </template>
  </div>
</template>
