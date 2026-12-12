<script setup lang="ts">
import { nextTick, onBeforeUnmount, reactive, ref, watch } from 'vue';
import { api, herunterladen } from '@/api/client';
import type { BootBeschreibung, BootDatei } from '@/api/types';
import { dateiAlsBase64 } from '@/bild';
import RichEditor from '@/components/RichEditor.vue';

/**
 * „Beschreibung des Boots“ (Rich Text mit Bildern) und „Anhänge“ (z. B. Bedienungsanleitung). Wer das Boot bearbeiten darf,
 * pflegt beides; „öffentlich“ = alle Mitglieder sehen es, sonst nur, wer das Boot sieht. Ohne Bootszugriff liefert die API
 * nur die öffentlichen Teile – dann erscheinen nur diese.
 */
const props = defineProps<{ bootId: string }>();

const daten = ref<BootBeschreibung | null>(null);
const fehler = ref('');
const anzeige = ref<HTMLElement | null>(null);
const editor = ref<InstanceType<typeof RichEditor> | null>(null);
const bearbeiten = reactive({ offen: false, oeffentlich: false, laeuft: false, neueBilder: [] as string[] });
const neu = reactive({ oeffentlich: false, laeuft: false });
const urls = new Map<string, string>();

async function bildUrl(id: string): Promise<string> {
  if (!urls.has(id)) urls.set(id, URL.createObjectURL(await api.bootDatei(id)));
  return urls.get(id)!;
}

async function laden() {
  fehler.value = '';
  try {
    daten.value = await api.bootBeschreibung(props.bootId);
  } catch (e) {
    daten.value = null;
    fehler.value = (e as Error).message;
  }
  await nextTick();
  for (const img of anzeige.value?.querySelectorAll<HTMLImageElement>('img[data-datei]') ?? []) {
    img.src = await bildUrl(img.dataset.datei!).catch(() => '');
  }
}

watch(() => props.bootId, laden, { immediate: true });
onBeforeUnmount(() => urls.forEach((u) => URL.revokeObjectURL(u)));

function oeffnen() {
  if (!daten.value) return;
  bearbeiten.oeffentlich = daten.value.oeffentlich;
  bearbeiten.neueBilder = [];
  bearbeiten.offen = true;
}

async function bildHochladen(datei: File): Promise<string> {
  const { daten: b64, name } = await dateiAlsBase64(datei);
  const d = await api.bootDateiHochladen(props.bootId, { daten: b64, dateiname: name, art: 'Bild', oeffentlich: false });
  bearbeiten.neueBilder.push(d.id);
  return d.id;
}

async function speichern() {
  if (!editor.value || editor.value.beschaeftigt()) return;
  bearbeiten.laeuft = true;
  fehler.value = '';
  try {
    await api.bootBeschreibungSpeichern(props.bootId, { html: editor.value.inhalt(), oeffentlich: bearbeiten.oeffentlich });
    bearbeiten.offen = false;
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    bearbeiten.laeuft = false;
  }
}

async function abbrechen() {
  bearbeiten.offen = false;
  // In dieser Sitzung hochgeladene, nicht gespeicherte Bilder wieder entfernen.
  await Promise.allSettled(bearbeiten.neueBilder.map((id) => api.bootDateiLoeschen(id)));
  bearbeiten.neueBilder = [];
  await laden();
}

async function anhangHochladen(e: Event) {
  const input = e.target as HTMLInputElement;
  const dateien = [...(input.files ?? [])];
  input.value = '';
  neu.laeuft = true;
  fehler.value = '';
  try {
    for (const datei of dateien) {
      const { daten: b64, name } = await dateiAlsBase64(datei);
      await api.bootDateiHochladen(props.bootId, { daten: b64, dateiname: name, art: 'Anhang', oeffentlich: neu.oeffentlich });
    }
  } catch (err) {
    fehler.value = (err as Error).message;
  } finally {
    neu.laeuft = false;
    await laden();
  }
}

const anzeigbar = (mime: string) => mime.startsWith('image/') || mime === 'application/pdf';

async function oeffnenDatei(d: BootDatei) {
  // Fenster sofort öffnen (Popup-Schutz), Inhalt nach dem Laden setzen.
  const fenster = anzeigbar(d.mimeTyp) ? window.open('', '_blank') : null;
  try {
    const b = await api.bootDatei(d.id);
    if (!anzeigbar(d.mimeTyp)) return herunterladen(b, d.dateiname);
    const url = URL.createObjectURL(b);
    if (fenster) fenster.location.href = url;
    else window.location.href = url;
    setTimeout(() => URL.revokeObjectURL(url), 60_000);
  } catch (e) {
    fenster?.close();
    fehler.value = (e as Error).message;
  }
}

async function sichtbar(d: BootDatei, oeffentlich: boolean) {
  try {
    await api.bootDateiSichtbar(d.id, oeffentlich);
    d.oeffentlich = oeffentlich;
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function loeschen(d: BootDatei) {
  if (!window.confirm(`Anhang „${d.dateiname}“ löschen?`)) return;
  try {
    await api.bootDateiLoeschen(d.id);
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

const groesse = (b: number) => (b >= 1024 * 1024 ? `${(b / 1024 / 1024).toFixed(1).replace('.', ',')} MB` : `${Math.max(1, Math.round(b / 1024))} KB`);
</script>

<template>
  <template v-if="daten">
    <section v-if="daten.html || daten.darfBearbeiten" class="card">
      <div class="row" style="justify-content: space-between">
        <h3 style="margin: 0">Beschreibung des Boots
          <span v-if="daten.oeffentlich && daten.html" class="tag" style="vertical-align: middle">für alle Mitglieder</span></h3>
        <button v-if="daten.darfBearbeiten && !bearbeiten.offen" type="button" class="btn small secondary" @click="oeffnen">
          {{ daten.html ? 'Bearbeiten' : 'Beschreibung schreiben' }}</button>
      </div>
      <div v-if="fehler" class="alert error" style="margin-top: .5rem">{{ fehler }}</div>
      <form v-if="bearbeiten.offen" class="einschub" @submit.prevent="speichern">
        <RichEditor ref="editor" :html="daten.html" :bild-hochladen="bildHochladen" :bild-url="bildUrl" />
        <label class="check" style="margin: .5rem 0"><input v-model="bearbeiten.oeffentlich" type="checkbox" /> öffentlich
          <span class="small muted">– alle Mitglieder sehen die Beschreibung (sonst nur, wer das Boot sieht)</span></label>
        <div class="row">
          <button class="btn small" type="submit" :disabled="bearbeiten.laeuft">Speichern</button>
          <button class="btn small secondary" type="button" @click="abbrechen">Abbrechen</button>
        </div>
      </form>
      <!-- eslint-disable-next-line vue/no-v-html -- vom Server bereinigt (HtmlSanitizer, wenige Tags, keine Attribute außer href/alt/data-datei) -->
      <div v-else-if="daten.html" ref="anzeige" class="rich" v-html="daten.html"></div>
      <p v-else class="small muted" style="margin-bottom: 0">Noch keine Beschreibung – z. B. Ausstattung, Besonderheiten, Hinweise für die Crew.</p>
    </section>

    <section v-if="daten.anhaenge.length || daten.darfBearbeiten" class="card">
      <h3 style="margin-top: 0">Anhänge</h3>
      <div v-if="fehler && !bearbeiten.offen && !daten.darfBearbeiten" class="alert error">{{ fehler }}</div>
      <ul v-if="daten.anhaenge.length" class="anhaenge">
        <li v-for="d in daten.anhaenge" :key="d.id">
          <button type="button" class="link" @click="oeffnenDatei(d)">{{ d.dateiname }}</button>
          <span class="small muted"> {{ groesse(d.groesse) }}</span>
          <label v-if="daten.darfBearbeiten" class="check small" style="margin-left: .6rem">
            <input type="checkbox" :checked="d.oeffentlich" @change="sichtbar(d, ($event.target as HTMLInputElement).checked)" /> öffentlich</label>
          <span v-else-if="d.oeffentlich" class="tag">für alle Mitglieder</span>
          <button v-if="daten.darfBearbeiten" type="button" class="link small" style="margin-left: .6rem" @click="loeschen(d)">löschen</button>
        </li>
      </ul>
      <p v-else class="small muted">Noch keine Anhänge – z. B. Bedienungsanleitungen, Schaltpläne, Checklisten.</p>
      <div v-if="daten.darfBearbeiten" class="row" style="gap: .8rem">
        <label class="btn small secondary" :class="{ disabled: neu.laeuft }">{{ neu.laeuft ? 'Lädt hoch …' : 'Anhang hochladen' }}
          <input type="file" multiple hidden :disabled="neu.laeuft" @change="anhangHochladen" /></label>
        <label class="check small"><input v-model="neu.oeffentlich" type="checkbox" /> öffentlich (alle Mitglieder)</label>
      </div>
    </section>
  </template>
</template>

<style scoped>
.anhaenge { list-style: none; padding: 0; margin: 0 0 .6rem; }
.anhaenge li { padding: .25rem 0; border-bottom: 1px solid var(--line); }
</style>

<style>
.rich img { max-width: 100%; height: auto; border-radius: 6px; display: block; margin: .4rem 0; }
.rich h2, .rich h3, .rich h4 { margin: .8rem 0 .3rem; }
.rich p { margin: .3rem 0; }
.rich blockquote { border-left: 3px solid var(--line); margin: .4rem 0; padding-left: .7rem; color: var(--muted, #555); }
</style>
