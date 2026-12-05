<script setup lang="ts">
import { nextTick, onMounted, ref } from 'vue';
import { api } from '@/api/client';
import type { KommentarThema } from '@/api/types';
import { anzahlSetzen } from '@/kommentare';

/** Kommentare zu einem Menüpunkt: lesen, schreiben, antworten, eigene bearbeiten, löschen. */
const props = defineProps<{ thema: string; titel: string }>();
const emit = defineEmits<{ schliessen: [] }>();

const MAX = 2000;
const daten = ref<KommentarThema | null>(null);
const fehler = ref('');
const text = ref('');
const antwortAuf = ref<string | null>(null);
const antwortText = ref('');
const bearbeite = ref<string | null>(null);
const bearbeitText = ref('');
const laeuft = ref(false);
const eingabe = ref<HTMLTextAreaElement | null>(null);
const fmt = new Intl.DateTimeFormat('de-DE', { dateStyle: 'short', timeStyle: 'short' });

async function ausfuehren(aktion: () => Promise<KommentarThema>) {
  laeuft.value = true;
  fehler.value = '';
  try {
    daten.value = await aktion();
    anzahlSetzen(props.thema, daten.value.anzahl);
    return true;
  } catch (e) {
    fehler.value = (e as Error).message;
    return false;
  } finally {
    laeuft.value = false;
  }
}

async function senden() {
  const t = text.value.trim();
  if (t && (await ausfuehren(() => api.kommentarSchreiben(props.thema, t)))) text.value = '';
}

async function antworten(id: string) {
  const t = antwortText.value.trim();
  if (t && (await ausfuehren(() => api.kommentarSchreiben(props.thema, t, id)))) {
    antwortAuf.value = null;
    antwortText.value = '';
  }
}

async function speichern() {
  const id = bearbeite.value;
  const t = bearbeitText.value.trim();
  if (id && t && (await ausfuehren(() => api.kommentarAendern(id, t)))) bearbeite.value = null;
}

async function loeschen(id: string, mitAntworten: boolean) {
  if (!window.confirm(mitAntworten ? 'Kommentar samt Antworten löschen?' : 'Kommentar löschen?')) return;
  await ausfuehren(() => api.kommentarLoeschen(id));
}

onMounted(async () => {
  await ausfuehren(() => api.kommentare(props.thema));
  await nextTick();
  eingabe.value?.focus();
});
</script>

<template>
  <Teleport to="body">
    <div class="dlg-hinten" @click.self="emit('schliessen')" @keydown.esc="emit('schliessen')">
      <div class="card dlg" role="dialog" aria-modal="true" aria-labelledby="k-titel">
        <div class="row" style="align-items: flex-start">
          <h2 id="k-titel" style="margin: 0; flex: 1">Kommentare: {{ titel }}</h2>
          <button type="button" class="btn secondary small" aria-label="Schließen" title="Schließen (Esc)" @click="emit('schliessen')">✕</button>
        </div>
        <p class="small muted" style="margin: .3rem 0 .6rem">Alle angemeldeten Mitglieder sehen die Kommentare und können antworten.</p>
        <div v-if="fehler" class="alert error">{{ fehler }}</div>
        <p v-if="!daten" class="muted">Lade …</p>
        <template v-else>
          <p v-if="!daten.gespraeche.length" class="small muted">Noch keine Kommentare. Schreib den ersten!</p>
          <article v-for="g in daten.gespraeche" :key="g.id" class="k-gespraech">
            <div v-for="it in [{ x: g, antwort: false }, ...g.antworten.map((a) => ({ x: a, antwort: true }))]" :key="it.x.id"
              class="k" :class="{ eigen: it.x.eigener, antwort: it.antwort }">
              <div class="k-kopf">
                <strong>{{ it.x.autor }}</strong> <span class="muted">{{ fmt.format(new Date(it.x.erstelltAm)) }}</span>
                <span v-if="it.x.bearbeitetAm" class="muted">(bearbeitet {{ fmt.format(new Date(it.x.bearbeitetAm)) }})</span>
                <span class="spacer"></span>
                <button v-if="!it.antwort" type="button" class="k-link" :disabled="laeuft" @click="antwortAuf = g.id; antwortText = ''">Antworten</button>
                <button v-if="it.x.eigener && bearbeite !== it.x.id" type="button" class="k-link" :disabled="laeuft"
                  @click="bearbeite = it.x.id; bearbeitText = it.x.text">Bearbeiten</button>
                <button v-if="it.x.darfLoeschen" type="button" class="k-link" :disabled="laeuft"
                  @click="loeschen(it.x.id, !it.antwort && g.antworten.length > 0)">Löschen</button>
              </div>
              <div v-if="bearbeite === it.x.id">
                <textarea v-model="bearbeitText" rows="3" :maxlength="MAX" aria-label="Kommentar bearbeiten" @keydown.ctrl.enter="speichern"></textarea>
                <div class="row" style="margin-top: .3rem">
                  <button type="button" class="btn small" :disabled="laeuft || !bearbeitText.trim()" @click="speichern">Speichern</button>
                  <button type="button" class="btn secondary small" @click="bearbeite = null">Abbrechen</button>
                </div>
              </div>
              <p v-else class="k-text">{{ it.x.text }}</p>
            </div>
            <div v-if="antwortAuf === g.id" class="antwort">
              <textarea v-model="antwortText" rows="2" :maxlength="MAX" placeholder="Antwort …" aria-label="Antwort" @keydown.ctrl.enter="antworten(g.id)"></textarea>
              <div class="row" style="margin-top: .3rem">
                <button type="button" class="btn small" :disabled="laeuft || !antwortText.trim()" @click="antworten(g.id)">Antworten</button>
                <button type="button" class="btn secondary small" @click="antwortAuf = null">Abbrechen</button>
              </div>
            </div>
          </article>
          <label for="k-neu" style="display: block; margin-top: .8rem">Neuer Kommentar</label>
          <textarea id="k-neu" ref="eingabe" v-model="text" rows="3" :maxlength="MAX"
            placeholder="z. B. Frage, Hinweis, Fehler oder Wunsch zu diesem Menüpunkt" @keydown.ctrl.enter="senden"></textarea>
          <div class="row" style="margin-top: .4rem">
            <button type="button" class="btn" :disabled="laeuft || !text.trim()" @click="senden">Kommentieren</button>
            <span class="small muted">Strg+Enter sendet · {{ text.length }}/{{ MAX }}</span>
          </div>
        </template>
      </div>
    </div>
  </Teleport>
</template>

<style scoped>
.dlg-hinten { position: fixed; inset: 0; z-index: 1000; display: flex; align-items: center; justify-content: center; padding: 16px; background: rgba(0, 0, 0, .45); }
.dlg { width: min(640px, 100%); max-height: calc(100vh - 32px); overflow-y: auto; text-align: left; font-size: 1rem; font-weight: normal; }
.dlg textarea { width: 100%; }
.k-gespraech { border-top: 1px solid var(--line); padding: .5rem 0; }
.k { padding: .35rem .5rem; border-radius: 6px; }
.k.eigen { background: var(--sky); }
.antwort { margin: .3rem 0 0 1.4rem; }
.k-kopf { display: flex; gap: .5rem; align-items: baseline; flex-wrap: wrap; font-size: .85rem; }
.k-text { margin: .2rem 0 0; white-space: pre-wrap; overflow-wrap: anywhere; }
.k-link { background: none; border: 0; padding: 0; color: var(--navy); font: inherit; font-size: .85rem; cursor: pointer; text-decoration: underline; }
.k-link:disabled { opacity: .5; cursor: default; }
</style>
