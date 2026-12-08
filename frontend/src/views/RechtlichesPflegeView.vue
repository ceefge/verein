<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import { api } from '@/api/client';
import type { RechtstextArt, RechtstextQuelle } from '@/api/types';
import { markdownZuHtml } from '@/markdown';
import { fmtDatum } from '@/format';

/** Verwaltung → Rechtliches: Impressum und Datenschutzerklärung pflegen (Markdown mit Platzhaltern, Vorschau). */
const art = ref<RechtstextArt>('impressum');
const quelle = ref<RechtstextQuelle | null>(null);
const text = ref('');
const fehler = ref('');
const meldung = ref('');
const laeuft = ref(false);

async function laden() {
  quelle.value = null;
  fehler.value = '';
  meldung.value = '';
  try {
    quelle.value = await api.rechtstextQuelle(art.value);
    text.value = quelle.value.text;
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
    await api.rechtstextSpeichern(art.value, text.value);
    await laden();
    meldung.value = 'Gespeichert. Die Seite ist sofort öffentlich sichtbar.';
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
    <h1>Impressum und Datenschutz</h1>
    <p class="muted">
      Beide Seiten sind ohne Anmeldung erreichbar und unten auf jeder Seite sowie auf der Anmeldeseite verlinkt.
      Formatierung: <code># Überschrift</code>, <code>- Liste</code>, <code>**fett**</code>, <code>[Text](https://…)</code>.
      Platzhalter wie <code>{{ '{' + '{verein.name}' + '}' }}</code> werden beim Anzeigen ersetzt – so stimmen Fristen und Vereinsdaten automatisch.
    </p>
    <div class="alert warn small">Die Mustertexte sind ein Ausgangspunkt und ersetzen keine Rechtsberatung. Bitte vor dem Einsatz prüfen lassen.</div>
    <nav class="tabs">
      <button type="button" :class="{ aktiv: art === 'impressum' }" @click="art = 'impressum'">Impressum</button>
      <button type="button" :class="{ aktiv: art === 'datenschutz' }" @click="art = 'datenschutz'">Datenschutzerklärung</button>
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
      </p>
      <div class="rt-raster">
        <div>
          <label for="rt-text">Text</label>
          <textarea id="rt-text" v-model="text" rows="28" spellcheck="true"></textarea>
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
