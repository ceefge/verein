<script setup lang="ts">
import { inApp } from '@/app/bord';
import { computed, nextTick, onMounted, onUnmounted, reactive, ref, watch } from 'vue';
import { api } from '@/api/client';
import type { BootHistorieZeile } from '@/api/types';
import { dateiAlsBase64 } from '@/bild';
import { fotoDatenLesen, kartenLink, positionText, type FotoDaten } from '@/exif';
import { BOOT_EREIGNIS } from '@/format';
import FotoAnsicht from './FotoAnsicht.vue';
import { nachgesendet, neueId, oderVormerken } from '@/offline/warteschlange';

/**
 * [K] eines Bootes: die Historie (Änderungen, Plätze, Bootsleute, Schäden) mit freien Einträgen als Kommentare und
 * dem Logbuch (eigene Einträge mit Foto/PDF; privat oder öffentlich, öffentliche erscheinen auch im Chat unter „Logbuch [L]“).
 * Gibt die neue Anzahl sichtbarer freier Einträge über „anzahl“ zurück.
 */
const props = defineProps<{ bootId: string; titel: string }>();
const emit = defineEmits<{ schliessen: []; anzahl: [n: number] }>();

const MAX = 2000;
const zeilen = ref<BootHistorieZeile[] | null>(null);
const fehler = ref('');
/** Ohne Netz auf dem Gerät vorgemerkter Logbucheintrag (Hinweis bis zum nächsten Eintrag). */
const vorgemerktHinweis = ref('');
const text = ref('');
const laeuft = ref(false);
const filter = ref<'alle' | 'kommentare' | 'logbuch'>('alle');
const art = ref<'Notiz' | 'Logbuch'>('Notiz');
const logbuch = reactive({ oeffentlich: false, datei: null as File | null, foto: null as FotoDaten | null, zeitUebernehmen: true, positionUebernehmen: true,
  /** Zeitpunkt des Eintrags als „YYYY-MM-DDTHH:mm“ (Ortszeit); leer = jetzt. */
  zeit: '', schaden: false, schadenTitel: '' });

/** ISO-Zeit → Wert für <input type="datetime-local"> in Ortszeit. */
function lokal(iso: string) {
  const d = new Date(iso);
  const p = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())}T${p(d.getHours())}:${p(d.getMinutes())}`;
}
const jetztLokal = () => lokal(new Date().toISOString());
/** Ortszeit aus dem Eingabefeld → ISO mit Zeitzone; leer → null. */
const alsIso = (v: string) => (v ? new Date(v).toISOString() : null);

// ---------- Eigenen Logbucheintrag nachträglich bearbeiten ----------
const bearbeiten = reactive({ id: null as string | null, text: '', zeit: '' });
function bearbeitenStarten(z: BootHistorieZeile) {
  Object.assign(bearbeiten, { id: z.id, text: z.text, zeit: lokal(z.zeit) });
}
async function bearbeitenSpeichern() {
  const id = bearbeiten.id;
  if (!id) return;
  if (await ausfuehren(() => api.bootLogbuchAendern(props.bootId, id, bearbeiten.text.trim(), alsIso(bearbeiten.zeit)))) bearbeiten.id = null;
}
/** Aktuelle Position des Geräts (Standortabfrage des Browsers, nur auf Knopfdruck; braucht HTTPS und die Erlaubnis). */
const standort = reactive({ breite: null as number | null, laenge: null as number | null, genauigkeit: 0, laedt: false, fehler: '' });
const kannStandort = 'geolocation' in navigator;
const fotoPosition = computed(() => !!logbuch.foto && logbuch.positionUebernehmen && logbuch.foto.breite !== null && logbuch.foto.laenge !== null);

function standortAbfragen() {
  standort.fehler = '';
  if (!window.isSecureContext) {
    standort.fehler = 'Die Position lässt sich nur über eine sichere Verbindung (https) abfragen.';
    return;
  }
  standort.laedt = true;
  navigator.geolocation.getCurrentPosition((p) => {
    Object.assign(standort, { breite: p.coords.latitude, laenge: p.coords.longitude, genauigkeit: Math.round(p.coords.accuracy), laedt: false });
  }, (e) => {
    standort.laedt = false;
    standort.fehler = e.code === e.PERMISSION_DENIED
      ? 'Standort nicht erlaubt – in den Browser-Einstellungen für diese Seite freigeben.'
      : 'Position konnte nicht bestimmt werden (kein GPS-Empfang?).';
  }, { enableHighAccuracy: true, timeout: 20000, maximumAge: 60000 });
}

function standortEntfernen() {
  Object.assign(standort, { breite: null, laenge: null, genauigkeit: 0, fehler: '' });
}

const fmtAufnahme = new Intl.DateTimeFormat('de-DE', { dateStyle: 'medium', timeStyle: 'short' });

/** Aufnahmezeit und GPS-Position aus dem Foto lesen, bevor es beim Verkleinern ohne Metadaten neu kodiert wird. */
async function dateiGewaehlt(e: Event) {
  const datei = (e.target as HTMLInputElement).files?.[0] ?? null;
  logbuch.datei = datei;
  logbuch.foto = datei?.type === 'image/jpeg' ? await fotoDatenLesen(datei) : null;
  logbuch.zeitUebernehmen = true;
  logbuch.positionUebernehmen = true;
}
const dateiFeld = ref<HTMLInputElement | null>(null);
const eingabe = ref<HTMLTextAreaElement | null>(null);
const fmt = new Intl.DateTimeFormat('de-DE', { dateStyle: 'short', timeStyle: 'short' });
const sichtbar = computed(() => (zeilen.value ?? []).filter((z) =>
  filter.value === 'alle' || (filter.value === 'kommentare' ? z.art === 'Notiz' : z.art === 'Logbuch' || z.art === 'Schaden' || z.art === 'Bord')));

/** Vorschaubilder der Foto-Anhänge (Objekt-URLs, beim Schließen freigegeben). */
const fotos = reactive(new Map<string, string>());

function fotosLaden() {
  for (const z of zeilen.value ?? []) {
    if (z.anhang?.startsWith('image/') && !fotos.has(z.id)) {
      fotos.set(z.id, '');
      api.bootLogbuchAnhang(z.id).then((b) => fotos.set(z.id, URL.createObjectURL(b))).catch(() => fotos.delete(z.id));
    }
  }
}

async function ausfuehren(aktion: () => Promise<BootHistorieZeile[]>) {
  laeuft.value = true;
  fehler.value = '';
  try {
    zeilen.value = await aktion();
    emit('anzahl', zeilen.value.filter((z) => z.art === 'Notiz' || (z.art === 'Logbuch' && z.oeffentlich)).length);
    fotosLaden();
    return true;
  } catch (e) {
    fehler.value = (e as Error).message;
    return false;
  } finally {
    laeuft.value = false;
  }
}

const kannSenden = computed(() => !laeuft.value && (!!text.value.trim() || (art.value === 'Logbuch' && !!logbuch.datei)));

async function senden() {
  if (!kannSenden.value) return;
  const t = text.value.trim();
  let ok: boolean;
  if (art.value === 'Notiz') {
    ok = await ausfuehren(() => api.bootNotiz(props.bootId, t));
  } else {
    ok = await ausfuehren(async () => {
      const d = logbuch.datei ? await dateiAlsBase64(logbuch.datei) : null;
      const f = logbuch.foto;
      // Position: aus dem Foto (wenn übernommen), sonst die abgefragte aktuelle Position.
      const pos = fotoPosition.value && f ? { breite: f.breite, laenge: f.laenge } : { breite: standort.breite, laenge: standort.laenge };
      // Ohne Netz wartet der Eintrag auf dem Gerät (mit Zeitpunkt der Eingabe); die Id verhindert doppelte Einträge beim Nachsenden.
      const kurz = t ? (t.length > 40 ? `${t.slice(0, 40)}…` : t) : '📷 Foto';
      const antwort = await oderVormerken<BootHistorieZeile[]>(`${logbuch.schaden ? 'Schaden' : 'Logbuch'} „${props.titel}“: ${kurz}`, 'POST',
        `/api/boote/${props.bootId}/logbuch`, {
          id: neueId(), text: t, oeffentlich: logbuch.oeffentlich, daten: d?.daten ?? null, dateiname: d?.name ?? null,
          aufnahmeZeit: f && logbuch.zeitUebernehmen ? f.aufnahme : null, breite: pos.breite, laenge: pos.laenge,
          zeit: alsIso(logbuch.zeit), schaden: logbuch.schaden, schadenTitel: logbuch.schaden ? logbuch.schadenTitel.trim() || null : null,
        });
      vorgemerktHinweis.value = antwort ? '' : 'Keine Verbindung: Der Eintrag ist auf diesem Gerät gespeichert und wird gesendet, sobald wieder Netz da ist.';
      return antwort ?? zeilen.value ?? [];
    });
  }
  if (ok) {
    text.value = '';
    logbuch.datei = null;
    logbuch.foto = null;
    Object.assign(logbuch, { zeit: '', schaden: false, schadenTitel: '' });
    standortEntfernen();
    if (dateiFeld.value) dateiFeld.value.value = '';
  }
}

async function loeschen(z: BootHistorieZeile) {
  if (!window.confirm(z.art === 'Logbuch' ? 'Logbucheintrag löschen?' : 'Kommentar löschen?')) return;
  await ausfuehren(() => api.bootNotizLoeschen(props.bootId, z.id));
}

async function sichtbarkeit(z: BootHistorieZeile) {
  await ausfuehren(() => api.bootLogbuchOeffentlich(props.bootId, z.id, !z.oeffentlich));
}

async function pdfAnsehen(z: BootHistorieZeile) {
  const fenster = window.open('', '_blank');
  try {
    const url = URL.createObjectURL(await api.bootLogbuchAnhang(z.id));
    if (fenster) fenster.location.href = url;
    else window.location.href = url;
  } catch (e) {
    fenster?.close();
    fehler.value = (e as Error).message;
  }
}

/** Foto groß (Zoom, Schließen auch per Zurück-Taste) – in der App würde ein neues Fenster die Seite ersetzen. */
const grossFoto = ref<string | null>(null);
function fotoOeffnen(id: string) {
  if (fotos.get(id)) grossFoto.value = id;
}

onMounted(async () => {
  await ausfuehren(() => api.bootHistorie(props.bootId));
  logbuch.oeffentlich = await api.einstellungen().then((e) => !e.logbuchPrivat, () => false);
  await nextTick();
  eingabe.value?.focus();
});

// Nachgesendete Einträge (Warteschlange) erscheinen ohne Neuladen.
watch(nachgesendet, () => void ausfuehren(() => api.bootHistorie(props.bootId)));

onUnmounted(() => fotos.forEach((url) => url && URL.revokeObjectURL(url)));
</script>

<template>
  <Teleport to="body">
    <div class="dlg-hinten" @click.self="emit('schliessen')" @keydown.esc="emit('schliessen')">
      <div class="card dlg" role="dialog" aria-modal="true" aria-labelledby="bh-titel">
        <div class="row" style="align-items: flex-start">
          <h2 id="bh-titel" style="margin: 0; flex: 1">Historie: {{ titel }}</h2>
          <button type="button" class="btn secondary small" aria-label="Schließen" title="Schließen (Esc)" @click="emit('schliessen')">✕</button>
        </div>
        <p class="small muted" style="margin: .3rem 0 .6rem">
          Änderungen, Plätze, Bootsleute und Schäden werden automatisch eingetragen. Kommentare sind freie Einträge für alle;
          das Logbuch ist für eigene Einträge mit Foto – privat oder öffentlich.
        </p>
        <div v-if="fehler" class="alert error">{{ fehler }}</div>
        <div v-if="vorgemerktHinweis" class="alert">⏳ {{ vorgemerktHinweis }}</div>
        <div class="row bh-art" role="radiogroup" aria-label="Art des Eintrags">
          <label class="check small"><input v-model="art" type="radio" value="Notiz" /> Kommentar</label>
          <label class="check small"><input v-model="art" type="radio" value="Logbuch" /> Logbuch</label>
        </div>
        <label for="bh-neu" class="sr-only">{{ art === 'Logbuch' ? 'Neuer Logbucheintrag' : 'Neuer Kommentar' }}</label>
        <textarea id="bh-neu" ref="eingabe" v-model="text" rows="2" :maxlength="MAX"
          :placeholder="art === 'Logbuch' ? 'z. B. Törn nach Helgoland, 5 Bft aus West; Motorstunden 1.240' : 'z. B. Pflege, Hinweis zur Nutzung, Beobachtung'"
          @keydown.ctrl.enter="senden"></textarea>
        <div v-if="art === 'Logbuch'" class="bh-logbuch">
          <label class="small" for="bh-datei">Anhang (Foto oder PDF, optional)</label>
          <input id="bh-datei" ref="dateiFeld" type="file" accept="image/*,application/pdf"
            @change="dateiGewaehlt" />
          <div v-if="logbuch.foto && (logbuch.foto.aufnahme || logbuch.foto.breite !== null)" class="bh-fotodaten small">
            <span class="muted">Aus dem Foto übernehmen:</span>
            <label v-if="logbuch.foto.aufnahme" class="check"><input v-model="logbuch.zeitUebernehmen" type="checkbox" />
              Aufnahme {{ fmtAufnahme.format(new Date(logbuch.foto.aufnahme)) }}</label>
            <label v-if="logbuch.foto.breite !== null && logbuch.foto.laenge !== null" class="check">
              <input v-model="logbuch.positionUebernehmen" type="checkbox" />
              Position {{ positionText(logbuch.foto.breite, logbuch.foto.laenge) }}
              <a :href="kartenLink(logbuch.foto.breite, logbuch.foto.laenge)" target="_blank" rel="noopener">Karte</a></label>
          </div>
          <p v-else-if="logbuch.datei && logbuch.datei.type.startsWith('image/')" class="small muted" style="margin: 0">
            Im Foto stehen keine Aufnahmezeit und Position (oder das Handy hat sie beim Auswählen entfernt).</p>
          <p v-if="logbuch.foto?.ortEntfernt" class="small muted" style="margin: 0">
            📍 Die Position hat das Handy beim Auswählen aus dem Foto entfernt – im Original ist sie noch. Es kann helfen, das Foto über
            „Dateien“ bzw. „Eigene Dateien“ statt über die Galerie zu wählen; sonst den aktuellen Standort übernehmen.<template v-if="inApp"> In der App: unter Einstellungen → Apps → Verein → Berechtigungen „Fotos“ auf „Alle zulassen“ stellen.</template></p>
          <div v-if="kannStandort && !fotoPosition" class="bh-standort small">
            <template v-if="standort.breite !== null && standort.laenge !== null">
              <span>📍 Position {{ positionText(standort.breite, standort.laenge) }}
                <span class="muted">(±{{ standort.genauigkeit }} m)</span></span>
              <a :href="kartenLink(standort.breite, standort.laenge)" target="_blank" rel="noopener">Karte</a>
              <button type="button" class="k-link" @click="standortEntfernen">entfernen</button>
            </template>
            <button v-else type="button" class="btn secondary small" :disabled="standort.laedt" @click="standortAbfragen">
              {{ standort.laedt ? 'Position wird bestimmt …' : '📍 Aktuelle Position übernehmen' }}</button>
            <span v-if="standort.fehler" class="muted">{{ standort.fehler }}</span>
          </div>
          <div class="bh-zeit small">
            <label for="bh-zeit">Zeitpunkt</label>
            <input id="bh-zeit" v-model="logbuch.zeit" type="datetime-local" :max="jetztLokal()" style="width: auto" />
            <span v-if="!logbuch.zeit" class="muted">leer = jetzt</span>
            <button v-if="logbuch.foto?.aufnahme" type="button" class="k-link" @click="logbuch.zeit = lokal(logbuch.foto.aufnahme)">Aufnahmezeit des Fotos</button>
            <button v-else-if="logbuch.zeit" type="button" class="k-link" @click="logbuch.zeit = ''">jetzt</button>
          </div>
          <label class="check small"><input v-model="logbuch.schaden" type="checkbox" />
            ⚠ als Schaden melden – erscheint unter „Schadensmeldungen“ am Boot</label>
          <div v-if="logbuch.schaden" class="field" style="margin: 0">
            <label for="bh-schaden" class="small">Schaden kurz benannt (leer = erste Zeile des Textes)</label>
            <input id="bh-schaden" v-model="logbuch.schadenTitel" maxlength="200" placeholder="z. B. Relingsstütze verbogen" />
          </div>
          <p v-if="logbuch.schaden" class="small muted" style="margin: 0">Bei Vereins- und Charterbooten ist die Schadensmeldung öffentlich (Boot und Chat „Logbuch [L]“), bei Privatbooten ein privater Logbucheintrag.
            Unter „Schadensmeldungen“ am Boot steht sie in jedem Fall.</p>
          <label v-else class="check small"><input v-model="logbuch.oeffentlich" type="checkbox" />
            öffentlich – alle, die das Boot sehen, und im Chat unter „Logbuch [L]“</label>
        </div>
        <div class="row" style="margin: .4rem 0 .6rem">
          <button type="button" class="btn small" :disabled="!kannSenden" @click="senden">
            {{ art === 'Logbuch' ? (logbuch.schaden ? 'Schaden melden' : logbuch.oeffentlich ? 'Öffentlich eintragen' : 'Privat eintragen') : 'Eintragen' }}</button>
          <span class="small muted">Strg+Enter · {{ text.length }}/{{ MAX }}</span>
          <span class="spacer"></span>
          <select v-model="filter" class="small" aria-label="Einträge filtern">
            <option value="alle">alle Einträge</option>
            <option value="kommentare">nur Kommentare</option>
            <option value="logbuch">nur Logbuch</option>
          </select>
        </div>
        <p v-if="!zeilen" class="muted">Lade …</p>
        <p v-else-if="!sichtbar.length" class="small muted">Noch keine Einträge.</p>
        <ul v-else class="bh-liste">
          <li v-for="z in sichtbar" :key="z.id" :class="{ eigen: z.eigener && (z.art === 'Notiz' || z.art === 'Logbuch') }">
            <div class="bh-kopf">
              <span class="tag" :style="{ background: BOOT_EREIGNIS[z.art]?.farbe, color: '#fff' }">{{ BOOT_EREIGNIS[z.art]?.text ?? z.art }}</span>
              <span v-if="z.art === 'Logbuch' && z.schadenId" class="tag bad">⚠ Schaden</span>
              <span v-if="z.art === 'Logbuch'" class="tag" :class="z.oeffentlich ? 'ok' : ''">{{ z.oeffentlich ? 'öffentlich' : 'privat' }}</span>
              <span class="muted">{{ fmt.format(new Date(z.zeit)) }}</span>
              <span v-if="z.bearbeitet" class="small muted" :title="`${z.eingetragen ? `eingetragen ${fmt.format(new Date(z.eingetragen))}, ` : ''}bearbeitet ${fmt.format(new Date(z.bearbeitet))}`">(bearbeitet)</span>
              <strong v-if="z.autor">{{ z.autor }}</strong>
              <span class="spacer"></span>
              <button v-if="z.art === 'Logbuch' && z.eigener && bearbeiten.id !== z.id" type="button" class="k-link" :disabled="laeuft"
                @click="bearbeitenStarten(z)">bearbeiten</button>
              <button v-if="z.art === 'Logbuch' && z.eigener && !z.schadenId" type="button" class="k-link" :disabled="laeuft" @click="sichtbarkeit(z)">
                {{ z.oeffentlich ? 'privat stellen' : 'öffentlich machen' }}</button>
              <button v-if="z.darfLoeschen" type="button" class="k-link" :disabled="laeuft" @click="loeschen(z)">Löschen</button>
            </div>
            <form v-if="bearbeiten.id === z.id" class="bh-bearbeiten" @submit.prevent="bearbeitenSpeichern">
              <label :for="`bh-b-${z.id}`" class="sr-only">Text</label>
              <textarea :id="`bh-b-${z.id}`" v-model="bearbeiten.text" rows="3" :maxlength="MAX"></textarea>
              <div class="row small" style="gap: .5rem">
                <label :for="`bh-bz-${z.id}`" style="margin: 0">Zeitpunkt</label>
                <input :id="`bh-bz-${z.id}`" v-model="bearbeiten.zeit" type="datetime-local" :max="jetztLokal()" required style="width: auto" />
                <button class="btn small" type="submit" :disabled="laeuft || (!bearbeiten.text.trim() && !z.anhang)">Speichern</button>
                <button class="btn secondary small" type="button" @click="bearbeiten.id = null">Abbrechen</button>
              </div>
            </form>
            <p v-else-if="z.text" class="bh-text">{{ z.text }}</p>
            <p v-if="z.aufnahmeZeit || z.breite !== null" class="small muted bh-ort">
              <template v-if="z.aufnahmeZeit">📷 {{ fmtAufnahme.format(new Date(z.aufnahmeZeit)) }}</template>
              <template v-if="z.breite !== null && z.laenge !== null">
                📍 <a :href="kartenLink(z.breite, z.laenge)" target="_blank" rel="noopener">{{ positionText(z.breite, z.laenge) }}</a></template>
            </p>
            <button v-if="z.anhang?.startsWith('image/')" type="button" class="bh-foto" title="Foto groß ansehen" @click="fotoOeffnen(z.id)">
              <img v-if="fotos.get(z.id)" :src="fotos.get(z.id)" alt="Foto zum Logbucheintrag" />
              <span v-else class="small muted">Foto lädt …</span>
            </button>
            <button v-else-if="z.anhang" type="button" class="k-link" @click="pdfAnsehen(z)">📎 PDF ansehen</button>
          </li>
        </ul>
      </div>
    </div>
  </Teleport>
  <FotoAnsicht v-if="grossFoto && fotos.get(grossFoto)" :url="fotos.get(grossFoto)!" alt="Foto zum Logbucheintrag" @schliessen="grossFoto = null" />
</template>

<style scoped>
.dlg-hinten { position: fixed; inset: 0; z-index: 1000; display: flex; align-items: center; justify-content: center; padding: 16px; background: rgba(0, 0, 0, .45); }
.dlg { width: min(680px, 100%); max-height: calc(100vh - 32px); overflow-y: auto; text-align: left; font-size: 1rem; font-weight: normal; }
.dlg textarea { width: 100%; }
.bh-art { gap: 1rem; margin-bottom: .3rem; }
.bh-logbuch { display: grid; gap: .3rem; margin-top: .4rem; }
.bh-logbuch input[type=file] { max-width: 100%; }
.bh-fotodaten { display: grid; gap: .15rem; padding: .3rem .5rem; border-left: 3px solid var(--line); }
.bh-zeit { display: flex; gap: .5rem; align-items: center; flex-wrap: wrap; }
.bh-bearbeiten { display: grid; gap: .3rem; margin-top: .3rem; }
.bh-standort { display: flex; gap: .6rem; align-items: center; flex-wrap: wrap; }
.bh-ort { margin: .2rem 0 0; display: flex; gap: .8rem; flex-wrap: wrap; }
.bh-liste { list-style: none; margin: 0; padding: 0; }
.bh-liste li { border-top: 1px solid var(--line); padding: .4rem .5rem; }
.bh-liste li.eigen { background: var(--sky); }
.bh-kopf { display: flex; gap: .5rem; align-items: baseline; flex-wrap: wrap; font-size: .85rem; }
.bh-text { margin: .2rem 0 0; white-space: pre-wrap; overflow-wrap: anywhere; }
.bh-foto { display: block; margin-top: .3rem; padding: 0; border: 0; background: none; cursor: zoom-in; }
.bh-foto img { max-width: min(100%, 320px); max-height: 240px; border-radius: 6px; display: block; }
.k-link { background: none; border: 0; padding: 0; color: var(--navy); font: inherit; font-size: .85rem; cursor: pointer; text-decoration: underline; }
.sr-only { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); white-space: nowrap; }
</style>
