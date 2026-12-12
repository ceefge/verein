<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import { api } from '@/api/client';
import type { RechtstextArt, RechtstextQuelle } from '@/api/types';
import { markdownZuHtml } from '@/markdown';
import { fmtDatum } from '@/format';

/** Verwaltung → Rechtliches: Impressum, Datenschutzerklärung und Nutzungsbedingungen pflegen (Markdown mit Platzhaltern, Vorschau). */
const art = ref<RechtstextArt>('impressum');
const quelle = ref<RechtstextQuelle | null>(null);
const text = ref('');
const fehler = ref('');
const meldung = ref('');
const laeuft = ref(false);
/** Datenschutz: alle Konten müssen die Erklärung erneut zur Kenntnis nehmen. */
const erneut = ref(false);

async function laden() {
  quelle.value = null;
  fehler.value = '';
  meldung.value = '';
  try {
    quelle.value = await api.rechtstextQuelle(art.value);
    text.value = quelle.value.text;
    erneut.value = quelle.value.muster;
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}
watch(art, laden, { immediate: true });

const geaendert = computed(() => quelle.value !== null && (text.value !== quelle.value.text || quelle.value.muster));

/** Vorschau mit eingesetzten Platzhaltern. */
const vorschau = computed(() => {
  let t = text.value;
  for (const p of quelle.value?.platzhalter ?? []) t = t.replace(new RegExp(`\{\{\s*${p.name.replace('.', '\.')}\s*\}\}`, 'g'), p.wert);
  return markdownZuHtml(t);
});

async function speichern() {
  laeuft.value = true;
  fehler.value = '';
  meldung.value = '';
  try {
    const neu = art.value !== 'impressum' && erneut.value;
    await api.rechtstextSpeichern(art.value, text.value, neu);
    await laden();
    meldung.value = 'Gespeichert. Die Seite ist sofort öffentlich sichtbar.'
      + (neu ? (art.value === 'datenschutz' ? ' Alle Benutzer werden beim nächsten Öffnen der App gebeten, die Erklärung zur Kenntnis zu nehmen.'
        : ' Alle Benutzer müssen die Nutzungsbedingungen vor dem nächsten Beitrag im Chat erneut annehmen.') : '');
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

function einfuegen(name: string) {
  text.value += `{{${name}}}`;
}
</script>

<template>
  <div class="container wide">
    <h1>Rechtliches</h1>
    <p class="muted">
      Alle Seiten sind ohne Anmeldung erreichbar und unten auf jeder Seite sowie auf der Anmeldeseite verlinkt.
      Formatierung: <code># Überschrift</code>, <code>- Liste</code>, <code>**fett**</code>, <code>[Text](https://…)</code>.
      Platzhalter wie <code>{{ '{' + '{verein.name}' + '}' }}</code> werden beim Anzeigen ersetzt – so stimmen Fristen und Vereinsdaten automatisch.
    </p>
    <div class="alert warn small">Die Mustertexte sind ein Ausgangspunkt und ersetzen keine Rechtsberatung. Bitte vor dem Einsatz prüfen lassen.</div>
    <nav class="tabs">
      <button type="button" :class="{ aktiv: art === 'impressum' }" @click="art = 'impressum'">Impressum</button>
      <button type="button" :class="{ aktiv: art === 'datenschutz' }" @click="art = 'datenschutz'">Datenschutzerklärung</button>
      <button type="button" :class="{ aktiv: art === 'nutzungsbedingungen' }" @click="art = 'nutzungsbedingungen'">Nutzungsbedingungen</button>
      <span class="spacer"></span>
      <RouterLink :to="`/${art}`" target="_blank" class="tab">Öffentliche Seite ↗</RouterLink>
    </nav>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>
    <p v-if="!quelle" class="muted">Lade …</p>
    <template v-else>
      <div v-for="h in quelle.hinweise" :key="h" class="alert warn small">⚠️ {{ h }} (Vereinsdaten in der Konfiguration, <code>App:Verein</code>)</div>
      <p class="small muted">
        <template v-if="quelle.muster">Noch nicht gespeichert – angezeigt wird der Mustertext.</template>
        <template v-else-if="quelle.stand">Zuletzt gespeichert: {{ fmtDatum(quelle.stand) }}</template>
        <template v-if="art !== 'impressum' && quelle.kenntnisnahmeAb">
          · {{ art === 'datenschutz' ? 'Zur Kenntnis genommen' : 'Angenommen' }} (Stand {{ fmtDatum(quelle.kenntnisnahmeAb) }}): <strong>{{ quelle.bestaetigt }} von {{ quelle.konten }}</strong> Benutzern
        </template>
      </p>
      <div class="rt-raster">
        <div>
          <label for="rt-text">Text</label>
          <textarea id="rt-text" v-model="text" rows="28" spellcheck="true"></textarea>
          <label v-if="art !== 'impressum'" class="check small" style="margin-top: .5rem">
            <input v-model="erneut" type="checkbox" :disabled="quelle.muster" />
            <span><strong>Wesentliche Änderung</strong> – {{ art === 'datenschutz'
              ? 'alle Benutzer beim nächsten Öffnen der App bitten, die Erklärung erneut zur Kenntnis zu nehmen.'
              : 'alle Benutzer müssen die Nutzungsbedingungen vor dem nächsten Chat-Beitrag erneut annehmen.' }}
              Für Tippfehler und Formulierungen ohne Haken speichern.</span>
          </label>
          <div class="row" style="margin-top: .5rem">
            <button type="button" class="btn" :disabled="laeuft || !geaendert || !text.trim()" @click="speichern">Speichern</button>
            <button type="button" class="btn secondary" :disabled="laeuft || text === quelle.text" @click="text = quelle.text">Verwerfen</button>
          </div>
          <details class="small" style="margin-top: .8rem">
            <summary>Platzhalter</summary>
            <table class="kompakt small">
              <tbody>
                <tr v-for="p in quelle.platzhalter" :key="p.name">
                  <td><button type="button" class="link" title="Am Ende einfügen" @click="einfuegen(p.name)"><code>{{ '{' + '{' + p.name + '}' + '}' }}</code></button></td>
                  <td>{{ p.wert }}</td>
                </tr>
              </tbody>
            </table>
          </details>
        </div>
        <div>
          <span class="label">Vorschau</span>
          <!-- eslint-disable-next-line vue/no-v-html -- markdownZuHtml maskiert jedes HTML -->
          <article class="card rt-vorschau" v-html="vorschau"></article>
        </div>
      </div>
    </template>
  </div>
</template>

<style scoped>
.rt-raster { display: grid; grid-template-columns: 1fr 1fr; gap: 1rem; }
@media (max-width: 900px) { .rt-raster { grid-template-columns: 1fr; } }
.rt-raster textarea { width: 100%; font-family: ui-monospace, Consolas, monospace; font-size: .85rem; }
.rt-vorschau { max-height: 70vh; overflow-y: auto; margin-top: .3rem; }
.rt-vorschau :deep(h2) { margin-top: 0; }
.rt-vorschau :deep(h3) { margin: 1rem 0 .3rem; font-size: 1.05rem; }
.label { font-weight: 600; font-size: .9rem; }
</style>
