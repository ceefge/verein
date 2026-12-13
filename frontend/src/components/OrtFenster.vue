<script setup lang="ts">
import { computed, onMounted, onUnmounted, reactive, ref, watch } from 'vue';
import { api } from '@/api/client';
import type { OrtDetail, OrtEintrag, OrtKategorie, ZugeordnetesBoot } from '@/api/types';
import { useAuthStore } from '@/stores/auth';
import { dateiAlsBase64 } from '@/bild';
import { fotoDatenLesen, positionText, standortBestimmen } from '@/exif';
import { fmtDatum, fmtZeit } from '@/format';
import { KATEGORIEN, kategorieText, rautenFarbe, schnittText, sterneText } from '@/karte/orte';

/**
 * Fenster zu einem markierten Ort in der Karte: neu anlegen (Lage aus Rechtsklick bzw. langem Halten, wahlweise GPS des Geräts
 * oder aus einem Foto) oder ansehen – mit Bewertung im Schnitt und den Einträgen (Text, Sterne, Fotos, Boot) wie im Chat.
 */
/** neu: Lage eines neuen Ortes, wahlweise mit vorbelegtem Namen und Kategorie (z. B. aus einer Marina der Karte). */
const props = defineProps<{ ortId?: string | null; neu?: { breite: number; laenge: number; name?: string; kategorie?: OrtKategorie } | null }>();
const emit = defineEmits<{
  schliessen: [];
  /** Ort angelegt, geändert oder gelöscht (null): Karte lädt die Liste neu. */
  geaendert: [id: string | null];
  /** Lage geändert (z. B. GPS übernommen) – die Karte zeigt die vorläufige Raute dort. */
  lage: [{ breite: number; laenge: number }];
}>();
const auth = useAuthStore();

const detail = ref<OrtDetail | null>(null);
const fehler = ref('');
const laeuft = ref(false);
const boote = ref<ZugeordnetesBoot[]>([]);

// ---------- Formular für den Ort (neu oder bearbeiten) ----------
const ortForm = reactive({ name: '', kategorie: 'Ankerplatz' as OrtKategorie, oeffentlich: false, breite: 0, laenge: 0 });
const bearbeiten = ref(false);

// ---------- Formular für einen Eintrag ----------
const MAX_FOTOS = 6;
const eintrag = reactive({ text: '', sterne: null as number | null, bootId: '' });
const fotos = ref<{ datei: File; url: string; breite: number | null; laenge: number | null }[]>([]);
const schreiben = ref(false);
const fotoMitLage = computed(() => fotos.value.find((f) => f.breite !== null && f.laenge !== null) ?? null);

async function fotosGewaehlt(e: Event) {
  const input = e.target as HTMLInputElement;
  const neu = [...(input.files ?? [])].filter((f) => f.type.startsWith('image/'));
  input.value = '';
  const platz = MAX_FOTOS - fotos.value.length;
  fehler.value = neu.length > platz ? `Höchstens ${MAX_FOTOS} Fotos je Eintrag.` : '';
  for (const datei of neu.slice(0, platz)) {
    const d = await fotoDatenLesen(datei);
    fotos.value.push({ datei, url: URL.createObjectURL(datei), breite: d.breite, laenge: d.laenge });
  }
}
function fotoEntfernen(i: number) {
  const [f] = fotos.value.splice(i, 1);
  if (f) URL.revokeObjectURL(f.url);
}
function eintragLeeren() {
  Object.assign(eintrag, { text: '', sterne: null });
  fotos.value.forEach((f) => URL.revokeObjectURL(f.url));
  fotos.value = [];
}

const gpsLaeuft = ref(false);
async function gpsUebernehmen() {
  fehler.value = '';
  gpsLaeuft.value = true;
  try {
    const s = await standortBestimmen();
    lageSetzen(s.breite, s.laenge);
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    gpsLaeuft.value = false;
  }
}
function lageSetzen(breite: number, laenge: number) {
  ortForm.breite = breite;
  ortForm.laenge = laenge;
  emit('lage', { breite, laenge });
}

async function eintragDaten() {
  return {
    text: eintrag.text.trim(),
    sterne: eintrag.sterne,
    bootId: eintrag.bootId || null,
    fotos: await Promise.all(fotos.value.map(async (f) => {
      const d = await dateiAlsBase64(f.datei);
      return { daten: d.daten, dateiname: d.name };
    })),
  };
}

async function anlegen() {
  if (!ortForm.name.trim()) {
    fehler.value = 'Bitte einen Namen angeben.';
    return;
  }
  fehler.value = '';
  laeuft.value = true;
  try {
    const d = await api.ortAnlegen({ name: ortForm.name.trim(), kategorie: ortForm.kategorie, oeffentlich: ortForm.oeffentlich,
      breite: ortForm.breite, laenge: ortForm.laenge, ...(await eintragDaten()) });
    eintragLeeren();
    emit('geaendert', d.ort.id);
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

async function eintragSenden() {
  const d = detail.value;
  if (!d) return;
  if (!eintrag.text.trim() && eintrag.sterne === null && !fotos.value.length) {
    fehler.value = 'Bitte Text, Sterne oder ein Foto angeben.';
    return;
  }
  fehler.value = '';
  laeuft.value = true;
  try {
    detail.value = await api.ortEintrag(d.ort.id, await eintragDaten());
    eintragLeeren();
    schreiben.value = false;
    emit('geaendert', d.ort.id);
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

function bearbeitenStarten() {
  const o = detail.value!.ort;
  Object.assign(ortForm, { name: o.name, kategorie: o.kategorie, oeffentlich: o.oeffentlich, breite: o.breite, laenge: o.laenge });
  bearbeiten.value = true;
}
async function ortSpeichern() {
  const d = detail.value;
  if (!d) return;
  fehler.value = '';
  laeuft.value = true;
  try {
    detail.value = await api.ortAendern(d.ort.id, { name: ortForm.name.trim(), kategorie: ortForm.kategorie, oeffentlich: ortForm.oeffentlich,
      breite: ortForm.breite, laenge: ortForm.laenge });
    bearbeiten.value = false;
    emit('geaendert', d.ort.id);
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}
async function ortLoeschen() {
  const d = detail.value;
  if (!d || !window.confirm(`„${d.ort.name}“ mit allen Einträgen und Fotos löschen?`)) return;
  try {
    await api.ortLoeschen(d.ort.id);
    emit('geaendert', null);
    emit('schliessen');
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

// ---------- Eigene Einträge ändern / löschen ----------
const aendern = reactive({ id: '', text: '', sterne: null as number | null });
function aendernStarten(e: OrtEintrag) {
  Object.assign(aendern, { id: e.id, text: e.text, sterne: e.sterne });
}
async function aendernSpeichern() {
  try {
    detail.value = await api.ortEintragAendern(aendern.id, aendern.text.trim(), aendern.sterne);
    aendern.id = '';
    emit('geaendert', detail.value.ort.id);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}
async function eintragLoeschen(e: OrtEintrag) {
  if (!window.confirm('Diesen Eintrag löschen?')) return;
  try {
    detail.value = await api.ortEintragLoeschen(e.id);
    emit('geaendert', detail.value.ort.id);
  } catch (x) {
    fehler.value = (x as Error).message;
  }
}

// ---------- Fotos (mit Anmeldung geladen) ----------
const bilder = reactive(new Map<string, string>());
function bilderLaden(d: OrtDetail) {
  for (const e of d.eintraege) {
    for (const id of e.fotos) {
      if (bilder.has(id)) continue;
      bilder.set(id, '');
      api.ortFoto(id).then((b) => bilder.set(id, URL.createObjectURL(b))).catch(() => { /* ohne Foto */ });
    }
  }
}
const gross = ref<string | null>(null);

async function laden() {
  fehler.value = '';
  bearbeiten.value = false;
  schreiben.value = false;
  if (props.neu) {
    detail.value = null;
    Object.assign(ortForm, { name: props.neu.name ?? '', kategorie: props.neu.kategorie ?? 'Ankerplatz', oeffentlich: false, breite: props.neu.breite, laenge: props.neu.laenge });
    eintragLeeren();
    return;
  }
  if (!props.ortId) return;
  try {
    detail.value = await api.ort(props.ortId);
  } catch (e) {
    detail.value = null;
    fehler.value = (e as Error).message;
  }
}
watch(() => [props.ortId, !!props.neu, props.neu?.name, props.neu?.kategorie], laden);
// Neue Lage (GPS, Foto, andere Stelle) übernehmen, ohne schon Eingegebenes zu verwerfen.
watch(() => [props.neu?.breite, props.neu?.laenge], () => {
  if (props.neu) Object.assign(ortForm, { breite: props.neu.breite, laenge: props.neu.laenge });
});
watch(detail, (d) => d && bilderLaden(d));

onMounted(() => {
  void laden();
  if (auth.modulAktiv('boote') || auth.modulAktiv('hafen')) {
    api.booteZugeordnet().then((b) => (boote.value = b)).catch(() => { /* ohne Boote: kein Logbuch */ });
  }
});
onUnmounted(() => {
  bilder.forEach((u) => u && URL.revokeObjectURL(u));
  fotos.value.forEach((f) => URL.revokeObjectURL(f.url));
});

const lage = computed(() => (detail.value && !bearbeiten.value ? detail.value.ort : ortForm));
</script>

<template>
  <div class="ort-fenster">
    <button type="button" class="link schliessen" aria-label="Schließen" @click="emit('schliessen')">×</button>

    <!-- Kopf: neuer Ort oder Name mit Raute -->
    <template v-if="neu">
      <h3>Ort markieren</h3>
    </template>
    <template v-else-if="detail">
      <h3 class="titel">
        <span class="raute" :style="{ background: rautenFarbe(detail.ort.schnitt) }" aria-hidden="true"></span>
        {{ detail.ort.name }}
      </h3>
      <p class="small kopf">
        {{ kategorieText(detail.ort.kategorie) }} ·
        <span :class="detail.ort.oeffentlich ? 'tag ok' : 'tag'">{{ detail.ort.oeffentlich ? 'für alle im Verein' : 'privat' }}</span>
        <br /><strong>{{ schnittText(detail.ort.schnitt, detail.ort.bewertungen) }}</strong>
        <span class="muted"> · angelegt von {{ detail.ort.autor }}</span>
      </p>
    </template>
    <p v-else-if="!fehler" class="muted small">Lade …</p>

    <p class="small muted zeile">📍 {{ positionText(lage.breite, lage.laenge) }}</p>

    <!-- Ort anlegen oder bearbeiten -->
    <form v-if="neu || bearbeiten" class="formular" @submit.prevent="neu ? anlegen() : ortSpeichern()">
      <div class="row lage-knoepfe">
        <button type="button" class="btn secondary small" :disabled="gpsLaeuft" @click="gpsUebernehmen">
          {{ gpsLaeuft ? 'Position wird bestimmt …' : '📍 GPS-Position übernehmen' }}</button>
        <button v-if="fotoMitLage" type="button" class="btn secondary small" @click="lageSetzen(fotoMitLage.breite!, fotoMitLage.laenge!)">
          📷 Position aus Foto</button>
      </div>
      <label class="feld">Name
        <input v-model="ortForm.name" type="text" maxlength="100" required placeholder="z. B. Bucht vor Kalkgrund" />
      </label>
      <label class="feld">Kategorie
        <select v-model="ortForm.kategorie">
          <option v-for="k in KATEGORIEN" :key="k.wert" :value="k.wert">{{ k.text }}</option>
        </select>
      </label>
      <fieldset class="sichtbarkeit">
        <legend class="small">Markierung</legend>
        <label class="check"><input v-model="ortForm.oeffentlich" type="radio" :value="false" /> persönlich / privat (nur du)</label>
        <label class="check"><input v-model="ortForm.oeffentlich" type="radio" :value="true" /> für alle im Verein</label>
      </fieldset>
      <template v-if="neu">
        <p class="small muted">Erster Eintrag (optional):</p>
      </template>
      <template v-else>
        <div class="row knoepfe">
          <button type="submit" class="btn small" :disabled="laeuft">Speichern</button>
          <button type="button" class="btn secondary small" @click="bearbeiten = false">Abbrechen</button>
        </div>
      </template>
    </form>

    <!-- Eintrag: beim Anlegen gleich mit, sonst über „Eintrag schreiben“ -->
    <form v-if="neu || schreiben" class="formular" @submit.prevent="neu ? anlegen() : eintragSenden()">
      <div class="feld">
        <span class="small">Bewertung</span>
        <div class="sterne-wahl" role="radiogroup" aria-label="Bewertung in Sternen">
          <button v-for="n in [0, 1, 2, 3, 4, 5]" :key="n" type="button" class="stern" :class="{ an: eintrag.sterne !== null && n <= eintrag.sterne && n > 0, null: n === 0, gewaehlt: eintrag.sterne === n }"
            role="radio" :aria-checked="eintrag.sterne === n" :title="`${n} Sterne`" @click="eintrag.sterne = n">{{ n === 0 ? '0' : '★' }}</button>
          <button v-if="eintrag.sterne !== null" type="button" class="link small" @click="eintrag.sterne = null">keine</button>
        </div>
      </div>
      <label class="feld">Text
        <textarea v-model="eintrag.text" rows="4" maxlength="4000" placeholder="Wie war es? Grund, Wassertiefe, Service, Tipps …"></textarea>
      </label>
      <div class="feld">
        <label class="btn secondary small foto-knopf">📷 Fotos ({{ fotos.length }}/{{ MAX_FOTOS }})
          <input type="file" accept="image/*" multiple :disabled="fotos.length >= MAX_FOTOS" @change="fotosGewaehlt" />
        </label>
        <div v-if="fotos.length" class="vorschauen">
          <span v-for="(f, i) in fotos" :key="f.url" class="vorschau">
            <img :src="f.url" alt="" />
            <button type="button" class="weg" aria-label="Foto entfernen" @click="fotoEntfernen(i)">×</button>
          </span>
        </div>
      </div>
      <label v-if="boote.length" class="feld">Boot (Eintrag kommt ins Logbuch)
        <select v-model="eintrag.bootId">
          <option value="">– ohne Boot –</option>
          <option v-for="b in boote" :key="b.id" :value="b.id">{{ b.name }}{{ b.anBord ? ' (an Bord)' : '' }}</option>
        </select>
      </label>
      <div class="row knoepfe">
        <button type="submit" class="btn small" :disabled="laeuft">{{ laeuft ? 'Speichert …' : neu ? 'Ort speichern' : 'Eintrag speichern' }}</button>
        <button type="button" class="btn secondary small" @click="neu ? emit('schliessen') : (schreiben = false)">Abbrechen</button>
      </div>
    </form>

    <div v-if="fehler" class="alert error small">{{ fehler }}</div>

    <!-- Ansicht: Aktionen und Einträge -->
    <template v-if="detail && !neu">
      <div v-if="!bearbeiten && !schreiben" class="row knoepfe">
        <button type="button" class="btn small" @click="schreiben = true">Eintrag schreiben</button>
        <button v-if="detail.darfAendern" type="button" class="btn secondary small" @click="bearbeitenStarten">Bearbeiten</button>
        <button v-if="detail.darfLoeschen" type="button" class="btn secondary small" @click="ortLoeschen">Löschen</button>
      </div>
      <ul class="eintraege">
        <li v-for="e in detail.eintraege" :key="e.id">
          <div class="small">
            <strong>{{ e.autor }}</strong> <span class="muted">{{ fmtDatum(e.zeit) }} {{ fmtZeit(e.zeit) }}<template v-if="e.bearbeitet"> · bearbeitet</template></span>
            <template v-if="e.boot"> <span class="muted">· ⛵ {{ e.boot }}</span></template>
          </div>
          <template v-if="aendern.id === e.id">
            <div class="sterne-wahl">
              <button v-for="n in [0, 1, 2, 3, 4, 5]" :key="n" type="button" class="stern" :class="{ an: aendern.sterne !== null && n <= aendern.sterne && n > 0, null: n === 0, gewaehlt: aendern.sterne === n }"
                :title="`${n} Sterne`" @click="aendern.sterne = n">{{ n === 0 ? '0' : '★' }}</button>
              <button v-if="aendern.sterne !== null" type="button" class="link small" @click="aendern.sterne = null">keine</button>
            </div>
            <textarea v-model="aendern.text" rows="3" maxlength="4000"></textarea>
            <div class="row knoepfe">
              <button type="button" class="btn small" @click="aendernSpeichern">Speichern</button>
              <button type="button" class="btn secondary small" @click="aendern.id = ''">Abbrechen</button>
            </div>
          </template>
          <template v-else>
            <div v-if="e.sterne !== null" class="sterne" :title="`${e.sterne} von 5 Sternen`">{{ sterneText(e.sterne) }}</div>
            <div v-if="e.text" class="text">{{ e.text }}</div>
            <div v-if="e.fotos.length" class="fotos">
              <button v-for="id in e.fotos" :key="id" type="button" class="foto" :disabled="!bilder.get(id)" @click="gross = bilder.get(id) ?? null">
                <img v-if="bilder.get(id)" :src="bilder.get(id)" alt="Foto zum Eintrag" />
              </button>
            </div>
            <div v-if="e.eigener || e.darfLoeschen" class="row aktionen small">
              <button v-if="e.eigener" type="button" class="link" @click="aendernStarten(e)">ändern</button>
              <button v-if="e.darfLoeschen" type="button" class="link" @click="eintragLoeschen(e)">löschen</button>
            </div>
          </template>
        </li>
      </ul>
      <p v-if="!detail.eintraege.length" class="small muted">Noch keine Einträge.</p>
    </template>

    <div v-if="gross" class="gross" role="dialog" aria-label="Foto" @click="gross = null">
      <img :src="gross" alt="Foto zum Eintrag" />
    </div>
  </div>
</template>

<style scoped>
.ort-fenster { position: relative; }
.ort-fenster h3 { margin: 0 1.5rem .1rem 0; font-size: 1rem; }
.titel { display: flex; align-items: center; gap: .45rem; }
.raute { width: 12px; height: 12px; transform: rotate(45deg); border: 1.5px solid #fff; box-shadow: 0 0 0 1px rgba(0, 0, 0, .45); flex: none; }
.schliessen { position: absolute; right: 0; top: -.3rem; font-size: 1.3rem; text-decoration: none; }
.kopf { margin: 0 0 .3rem; line-height: 1.5; }
.kopf .tag { margin: 0; }
.zeile { margin: .2rem 0 .4rem; }
.formular { display: flex; flex-direction: column; gap: .45rem; margin: .3rem 0; }
.feld { display: flex; flex-direction: column; gap: .15rem; font-size: .85rem; margin: 0; }
.feld input, .feld select, .feld textarea, textarea { width: 100%; font: inherit; font-weight: 400; }
.sichtbarkeit { border: 0; padding: 0; margin: 0; display: flex; flex-direction: column; gap: .15rem; }
.sichtbarkeit legend { font-weight: 600; padding: 0; margin-bottom: .1rem; }
.sichtbarkeit .check { font-size: .85rem; margin: 0; }
.lage-knoepfe, .knoepfe { gap: .4rem; }
.sterne-wahl { display: flex; align-items: center; gap: .1rem; }
.stern { border: 0; background: none; padding: 0 .1rem; font-size: 1.35rem; line-height: 1; color: #c9ced3; cursor: pointer; }
.stern.an { color: #e0a800; }
.stern.null { font-size: .8rem; font-weight: 700; width: 1.5rem; height: 1.5rem; border: 1px solid #c9ced3; border-radius: 50%; margin-right: .2rem; color: var(--navy); }
.stern.null.gewaehlt { background: #000; color: #fff; border-color: #000; }
.foto-knopf { position: relative; overflow: hidden; align-self: flex-start; cursor: pointer; margin: 0; }
.foto-knopf input { position: absolute; inset: 0; opacity: 0; cursor: pointer; }
.vorschauen { display: flex; flex-wrap: wrap; gap: .3rem; margin-top: .3rem; }
.vorschau { position: relative; }
.vorschau img { width: 52px; height: 52px; object-fit: cover; border-radius: 4px; display: block; }
.weg { position: absolute; top: -6px; right: -6px; width: 18px; height: 18px; border-radius: 50%; border: 0; background: #333; color: #fff; font-size: .75rem; line-height: 18px; padding: 0; cursor: pointer; }
.eintraege { list-style: none; margin: .4rem 0 0; padding: 0; }
.eintraege li { padding: .4rem 0; border-top: 1px solid var(--line); font-size: .85rem; }
.sterne { color: #e0a800; letter-spacing: .05em; }
.text { white-space: pre-wrap; overflow-wrap: anywhere; }
.fotos { display: flex; flex-wrap: wrap; gap: .3rem; margin-top: .3rem; }
.foto { border: 0; padding: 0; background: #eef2f5; width: 64px; height: 64px; border-radius: 4px; overflow: hidden; cursor: zoom-in; }
.foto img { width: 100%; height: 100%; object-fit: cover; display: block; }
.aktionen { gap: .6rem; margin-top: .2rem; }
.gross { position: fixed; inset: 0; z-index: 50; background: rgba(0, 0, 0, .85); display: flex; align-items: center; justify-content: center; cursor: zoom-out; }
.gross img { max-width: 95vw; max-height: 92vh; border-radius: 4px; }
</style>
