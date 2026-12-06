<script setup lang="ts">
import { computed, nextTick, onMounted, ref } from 'vue';
import { api } from '@/api/client';
import type { BootHistorieZeile } from '@/api/types';
import { BOOT_EREIGNIS } from '@/format';

/**
 * [K] eines Bootes: die Historie (Änderungen, Plätze, Bootsleute, Schäden) mit freien Einträgen als Kommentare.
 * Gibt die neue Anzahl freier Einträge über „anzahl“ zurück.
 */
const props = defineProps<{ bootId: string; titel: string }>();
const emit = defineEmits<{ schliessen: []; anzahl: [n: number] }>();

const MAX = 2000;
const zeilen = ref<BootHistorieZeile[] | null>(null);
const fehler = ref('');
const text = ref('');
const laeuft = ref(false);
const nurKommentare = ref(false);
const eingabe = ref<HTMLTextAreaElement | null>(null);
const fmt = new Intl.DateTimeFormat('de-DE', { dateStyle: 'short', timeStyle: 'short' });
const sichtbar = computed(() => (zeilen.value ?? []).filter((z) => !nurKommentare.value || z.art === 'Notiz'));

async function ausfuehren(aktion: () => Promise<BootHistorieZeile[]>) {
  laeuft.value = true;
  fehler.value = '';
  try {
    zeilen.value = await aktion();
    emit('anzahl', zeilen.value.filter((z) => z.art === 'Notiz').length);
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
  if (t && (await ausfuehren(() => api.bootNotiz(props.bootId, t)))) text.value = '';
}

async function loeschen(id: string) {
  if (!window.confirm('Kommentar löschen?')) return;
  await ausfuehren(() => api.bootNotizLoeschen(props.bootId, id));
}

onMounted(async () => {
  await ausfuehren(() => api.bootHistorie(props.bootId));
  await nextTick();
  eingabe.value?.focus();
});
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
          Änderungen, Plätze, Bootsleute und Schäden werden automatisch eingetragen. Kommentare sind freie Einträge.
        </p>
        <div v-if="fehler" class="alert error">{{ fehler }}</div>
        <label for="bh-neu">Neuer Kommentar</label>
        <textarea id="bh-neu" ref="eingabe" v-model="text" rows="2" :maxlength="MAX"
          placeholder="z. B. Pflege, Hinweis zur Nutzung, Beobachtung" @keydown.ctrl.enter="senden"></textarea>
        <div class="row" style="margin: .4rem 0 .6rem">
          <button type="button" class="btn small" :disabled="laeuft || !text.trim()" @click="senden">Eintragen</button>
          <span class="small muted">Strg+Enter · {{ text.length }}/{{ MAX }}</span>
          <span class="spacer"></span>
          <label class="check small"><input v-model="nurKommentare" type="checkbox" /> nur Kommentare</label>
        </div>
        <p v-if="!zeilen" class="muted">Lade …</p>
        <p v-else-if="!sichtbar.length" class="small muted">Noch keine Einträge.</p>
        <ul v-else class="bh-liste">
          <li v-for="z in sichtbar" :key="z.id" :class="{ eigen: z.eigener && z.art === 'Notiz' }">
            <div class="bh-kopf">
              <span class="tag" :style="{ background: BOOT_EREIGNIS[z.art]?.farbe, color: '#fff' }">{{ BOOT_EREIGNIS[z.art]?.text ?? z.art }}</span>
              <span class="muted">{{ fmt.format(new Date(z.zeit)) }}</span>
              <strong v-if="z.autor">{{ z.autor }}</strong>
              <span class="spacer"></span>
              <button v-if="z.darfLoeschen" type="button" class="k-link" :disabled="laeuft" @click="loeschen(z.id)">Löschen</button>
            </div>
            <p class="bh-text">{{ z.text }}</p>
          </li>
        </ul>
      </div>
    </div>
  </Teleport>
</template>

<style scoped>
.dlg-hinten { position: fixed; inset: 0; z-index: 1000; display: flex; align-items: center; justify-content: center; padding: 16px; background: rgba(0, 0, 0, .45); }
.dlg { width: min(680px, 100%); max-height: calc(100vh - 32px); overflow-y: auto; text-align: left; font-size: 1rem; font-weight: normal; }
.dlg textarea { width: 100%; }
.bh-liste { list-style: none; margin: 0; padding: 0; }
.bh-liste li { border-top: 1px solid var(--line); padding: .4rem .5rem; }
.bh-liste li.eigen { background: var(--sky); }
.bh-kopf { display: flex; gap: .5rem; align-items: baseline; flex-wrap: wrap; font-size: .85rem; }
.bh-text { margin: .2rem 0 0; white-space: pre-wrap; overflow-wrap: anywhere; }
.k-link { background: none; border: 0; padding: 0; color: var(--navy); font: inherit; font-size: .85rem; cursor: pointer; text-decoration: underline; }
</style>
