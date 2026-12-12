<script setup lang="ts">
import { onMounted, ref } from 'vue';

/**
 * Schlanker Rich-Text-Editor (contenteditable): Überschrift, fett, kursiv, Listen, Zitat, Link, Bild. Bilder werden sofort
 * hochgeladen (auch per Einfügen/Ziehen) und stehen als <img data-datei="…"> im HTML; der Server bereinigt das HTML ohnehin.
 */
const props = defineProps<{
  html: string;
  bildHochladen: (datei: File) => Promise<string>;
  bildUrl: (id: string) => Promise<string>;
}>();

const el = ref<HTMLDivElement | null>(null);
const dateiInput = ref<HTMLInputElement | null>(null);
const laeuft = ref(0);
const fehler = ref('');
const linkForm = ref<{ url: string } | null>(null);
let auswahl: Range | null = null;

onMounted(() => {
  if (!el.value) return;
  el.value.innerHTML = props.html;
  void bilderAufloesen();
});

async function bilderAufloesen() {
  for (const img of el.value?.querySelectorAll<HTMLImageElement>('img[data-datei]') ?? []) {
    if (!img.getAttribute('src')) img.src = await props.bildUrl(img.dataset.datei!).catch(() => '');
  }
}

function merken() {
  const s = window.getSelection();
  if (s && s.rangeCount && el.value?.contains(s.anchorNode)) auswahl = s.getRangeAt(0).cloneRange();
}

function wiederherstellen() {
  el.value?.focus();
  if (!auswahl) return;
  const s = window.getSelection();
  s?.removeAllRanges();
  s?.addRange(auswahl);
}

function befehl(cmd: string, wert?: string) {
  wiederherstellen();
  document.execCommand(cmd, false, wert);
  merken();
}

function linkOeffnen() {
  merken();
  linkForm.value = { url: 'https://' };
}

function linkSetzen() {
  const url = linkForm.value?.url.trim() ?? '';
  linkForm.value = null;
  if (/^(https?:\/\/|mailto:)\S+$/i.test(url)) befehl('createLink', url);
  else if (url && url !== 'https://') fehler.value = 'Link bitte mit https:// oder mailto: beginnen.';
}

async function bilderEinfuegen(dateien: File[]) {
  fehler.value = '';
  for (const d of dateien.filter((x) => x.type.startsWith('image/'))) {
    laeuft.value++;
    try {
      const id = await props.bildHochladen(d);
      wiederherstellen();
      document.execCommand('insertHTML', false, `<img data-datei="${id}" alt=""><br>`);
      merken();
      await bilderAufloesen();
    } catch (e) {
      fehler.value = (e as Error).message;
    } finally {
      laeuft.value--;
    }
  }
}

function dateiGewaehlt(e: Event) {
  const input = e.target as HTMLInputElement;
  void bilderEinfuegen([...(input.files ?? [])]);
  input.value = '';
}

function einfuegen(e: ClipboardEvent) {
  const dateien = [...(e.clipboardData?.files ?? [])].filter((f) => f.type.startsWith('image/'));
  if (dateien.length) {
    e.preventDefault();
    merken();
    void bilderEinfuegen(dateien);
  }
}

function ablegen(e: DragEvent) {
  const dateien = [...(e.dataTransfer?.files ?? [])].filter((f) => f.type.startsWith('image/'));
  if (dateien.length) {
    e.preventDefault();
    void bilderEinfuegen(dateien);
  }
}

/** HTML zum Speichern: Bild-Adressen (Blob-URLs) entfernen, nur data-datei bleibt. */
function inhalt(): string {
  const kopie = el.value?.cloneNode(true) as HTMLDivElement | undefined;
  if (!kopie) return '';
  kopie.querySelectorAll('img').forEach((img) => img.removeAttribute('src'));
  return kopie.innerHTML;
}

defineExpose({ inhalt, beschaeftigt: () => laeuft.value > 0 });
</script>

<template>
  <div class="rich-editor">
    <div class="leiste" role="toolbar" aria-label="Formatierung">
      <button type="button" title="Überschrift" @mousedown.prevent @click="befehl('formatBlock', 'h3')">Ü</button>
      <button type="button" title="Absatz" @mousedown.prevent @click="befehl('formatBlock', 'p')">¶</button>
      <button type="button" title="Fett" @mousedown.prevent @click="befehl('bold')"><b>F</b></button>
      <button type="button" title="Kursiv" @mousedown.prevent @click="befehl('italic')"><i>K</i></button>
      <button type="button" title="Liste" @mousedown.prevent @click="befehl('insertUnorderedList')">• Liste</button>
      <button type="button" title="Nummerierte Liste" @mousedown.prevent @click="befehl('insertOrderedList')">1. Liste</button>
      <button type="button" title="Zitat" @mousedown.prevent @click="befehl('formatBlock', 'blockquote')">„“</button>
      <button type="button" title="Link" @mousedown.prevent @click="linkOeffnen">Link</button>
      <button type="button" title="Bild einfügen" @mousedown.prevent="merken" @click="dateiInput?.click()">Bild</button>
      <button type="button" title="Formatierung entfernen" @mousedown.prevent @click="befehl('removeFormat')">✕ Format</button>
      <span v-if="laeuft" class="small muted">Bild wird hochgeladen …</span>
      <input ref="dateiInput" type="file" accept="image/*" multiple hidden @change="dateiGewaehlt" />
    </div>
    <form v-if="linkForm" class="row" style="gap: .4rem; margin: .3rem 0" @submit.prevent="linkSetzen">
      <input v-model="linkForm.url" aria-label="Link-Adresse" style="flex: 1" />
      <button class="btn small" type="submit">Link setzen</button>
      <button class="btn small secondary" type="button" @click="linkForm = null">Abbrechen</button>
    </form>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div ref="el" class="rich flaeche" contenteditable="true" role="textbox" aria-multiline="true" aria-label="Beschreibung des Boots"
      @keyup="merken" @mouseup="merken" @blur="merken" @paste="einfuegen" @drop="ablegen" @dragover.prevent></div>
  </div>
</template>

<style scoped>
.leiste { display: flex; flex-wrap: wrap; gap: .25rem; align-items: center; margin-bottom: .3rem; }
.leiste button { border: 1px solid var(--line); background: var(--bg, #fff); color: inherit; border-radius: 6px; padding: .15rem .5rem; font: inherit; font-size: .85rem; cursor: pointer; }
.flaeche { min-height: 10rem; max-height: 60vh; overflow: auto; border: 1px solid var(--line); border-radius: 8px; padding: .5rem .7rem; }
.flaeche:focus { outline: 2px solid var(--accent, #2563eb); outline-offset: 1px; }
</style>
