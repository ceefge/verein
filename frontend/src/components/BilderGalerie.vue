<script setup lang="ts">
import { computed, onBeforeUnmount, ref, watch } from 'vue';
import { api } from '@/api/client';
import type { BildInfo, BildListe, BildObjekt } from '@/api/types';
import { bildVerkleinern } from '@/bild';
import { fmtDatum } from '@/format';
import { portraitsLaden } from '@/portraits';

/**
 * Bilder zu einem Mitglied (Portrait) oder Boot: Vorschauen, großes Bild per Klick, Hochladen (im Browser verkleinert,
 * ohne Metadaten), Hauptbild festlegen, Bildunterschrift, Entfernen. Wer was darf, sagt der Server.
 */
const props = defineProps<{ typ: BildObjekt; objektId: string; titel?: string; hinweis?: string }>();
const emit = defineEmits<{ geaendert: [] }>();

function geaendert() {
  if (props.typ === 'Mitglied') void portraitsLaden(true);
  emit('geaendert');
}

const liste = ref<BildListe | null>(null);
const urls = ref<Record<string, string>>({});
const fehler = ref('');
const laeuft = ref(false);
const gross = ref<{ bild: BildInfo; url: string } | null>(null);
const datei = ref<HTMLInputElement | null>(null);
const bearbeiten = ref<string | null>(null);
const unterschrift = ref('');

const voll = computed(() => (liste.value ? liste.value.bilder.length >= liste.value.max : false));

function freigeben() {
  Object.values(urls.value).forEach((u) => URL.revokeObjectURL(u));
  urls.value = {};
  if (gross.value) URL.revokeObjectURL(gross.value.url);
  gross.value = null;
}

async function laden() {
  fehler.value = '';
  try {
    const l = await api.bilder(props.typ, props.objektId);
    liste.value = l;
    for (const b of l.bilder) {
      if (!urls.value[b.id]) urls.value[b.id] = URL.createObjectURL(await api.bildDatei(b.id, true));
    }
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

watch(() => [props.typ, props.objektId], () => {
  freigeben();
  liste.value = null;
  void laden();
}, { immediate: true });
onBeforeUnmount(() => {
  freigeben();
  window.removeEventListener('keydown', taste);
});

function taste(e: KeyboardEvent) {
  if (e.key === 'Escape') schliessen();
  else if (e.key === 'ArrowLeft') blaettern(-1);
  else if (e.key === 'ArrowRight') blaettern(1);
}
watch(() => gross.value !== null, (offen) => {
  if (offen) window.addEventListener('keydown', taste);
  else window.removeEventListener('keydown', taste);
});

async function hochladen(ev: Event) {
  const dateien = [...((ev.target as HTMLInputElement).files ?? [])];
  (ev.target as HTMLInputElement).value = '';
  if (!dateien.length || !liste.value) return;
  laeuft.value = true;
  fehler.value = '';
  try {
    const frei = liste.value.max - liste.value.bilder.length;
    if (dateien.length > frei) throw new Error(`Es ist nur noch Platz für ${frei} Bild${frei === 1 ? '' : 'er'}.`);
    for (const d of dateien) {
      const v = await bildVerkleinern(d);
      await api.bildHochladen(props.typ, props.objektId, { ...v, unterschrift: '', hauptbild: false });
    }
    await laden();
    geaendert();
  } catch (e) {
    fehler.value = (e as Error).message;
    await laden();
  } finally {
    laeuft.value = false;
  }
}

async function aktion(f: () => Promise<unknown>) {
  laeuft.value = true;
  fehler.value = '';
  try {
    await f();
    await laden();
    geaendert();
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

async function oeffnen(b: BildInfo) {
  try {
    const url = URL.createObjectURL(await api.bildDatei(b.id, false));
    if (gross.value) URL.revokeObjectURL(gross.value.url);
    gross.value = { bild: b, url };
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

function schliessen() {
  if (gross.value) URL.revokeObjectURL(gross.value.url);
  gross.value = null;
}

function blaettern(schritt: number) {
  const l = liste.value?.bilder ?? [];
  const i = l.findIndex((b) => b.id === gross.value?.bild.id);
  const n = l[(i + schritt + l.length) % l.length];
  if (n) void oeffnen(n);
}

function loeschen(b: BildInfo) {
  if (!window.confirm('Bild entfernen?')) return;
  if (gross.value?.bild.id === b.id) schliessen();
  void aktion(() => api.bildLoeschen(b.id));
}

function zeigenUmschalten(ev: Event) {
  const zeigen = (ev.target as HTMLInputElement).checked;
  void aktion(() => api.portraitZeigen(props.objektId, zeigen));
}

function unterschriftStarten(b: BildInfo) {
  bearbeiten.value = b.id;
  unterschrift.value = b.unterschrift;
}

function unterschriftSpeichern(b: BildInfo) {
  bearbeiten.value = null;
  if (unterschrift.value.trim() !== b.unterschrift) void aktion(() => api.bildAendern(b.id, { unterschrift: unterschrift.value }));
}
</script>

<template>
  <section class="card galerie">
    <div class="row" style="align-items: baseline">
      <h3 style="margin: 0; flex: 1">{{ titel ?? 'Bilder' }}</h3>
      <template v-if="liste?.darfHochladen">
        <input ref="datei" type="file" accept="image/*" multiple hidden @change="hochladen" />
        <button type="button" class="btn small" :disabled="laeuft || voll" :title="voll ? `Höchstens ${liste.max} Bilder` : ''"
          @click="datei?.click()">{{ laeuft ? 'Lade hoch …' : 'Bild hinzufügen' }}</button>
      </template>
    </div>
    <p v-if="hinweis && liste?.darfHochladen" class="small muted" style="margin: .3rem 0 0">{{ hinweis }}</p>
    <label v-if="liste?.darfZeigenAendern" class="small zeigen">
      <input type="checkbox" :checked="liste.zeigen ?? true" :disabled="laeuft" @change="zeigenUmschalten" />
      Hauptbild auch in Mitgliederliste und Chat zeigen (für alle angemeldeten Mitglieder sichtbar)
    </label>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <p v-if="!liste && !fehler" class="muted small">Lade …</p>
    <p v-else-if="liste && !liste.bilder.length" class="small muted">Noch keine Bilder.</p>
    <ul v-else-if="liste" class="bilder">
      <li v-for="b in liste.bilder" :key="b.id" :class="{ haupt: b.hauptbild }">
        <button type="button" class="vorschau" :title="b.unterschrift || 'Vergrößern'" @click="oeffnen(b)">
          <img v-if="urls[b.id]" :src="urls[b.id]" :alt="b.unterschrift || titel || 'Bild'" loading="lazy" />
        </button>
        <span v-if="b.hauptbild" class="tag haupt-tag">Hauptbild</span>
        <div v-if="bearbeiten === b.id" class="unterschrift">
          <input v-model="unterschrift" maxlength="300" placeholder="Bildunterschrift" @keydown.enter="unterschriftSpeichern(b)"
            @keydown.esc="bearbeiten = null" />
          <button type="button" class="link small" @click="unterschriftSpeichern(b)">OK</button>
        </div>
        <p v-else-if="b.unterschrift" class="small unterschrift-text">{{ b.unterschrift }}</p>
        <div v-if="b.darfAendern" class="aktionen small">
          <button v-if="!b.hauptbild" type="button" class="link" :disabled="laeuft" @click="aktion(() => api.bildAendern(b.id, { hauptbild: true }))">Als Hauptbild</button>
          <button type="button" class="link" :disabled="laeuft" @click="unterschriftStarten(b)">Text</button>
          <button type="button" class="link" :disabled="laeuft" @click="loeschen(b)">Entfernen</button>
        </div>
      </li>
    </ul>
  </section>

  <Teleport v-if="gross" to="body">
    <div class="lb-hinten" @click.self="schliessen">
      <figure class="lb" role="dialog" aria-modal="true">
        <img :src="gross.url" :alt="gross.bild.unterschrift || titel || 'Bild'" />
        <figcaption class="small">
          <span>{{ gross.bild.unterschrift }}</span>
          <span class="muted">{{ gross.bild.von ? `${gross.bild.von}, ` : '' }}{{ fmtDatum(gross.bild.am) }}</span>
        </figcaption>
        <div class="lb-knoepfe">
          <button v-if="(liste?.bilder.length ?? 0) > 1" type="button" class="btn secondary small" aria-label="Vorheriges Bild" @click="blaettern(-1)">‹</button>
          <button v-if="(liste?.bilder.length ?? 0) > 1" type="button" class="btn secondary small" aria-label="Nächstes Bild" @click="blaettern(1)">›</button>
          <button type="button" class="btn secondary small" aria-label="Schließen" @click="schliessen">✕</button>
        </div>
      </figure>
    </div>
  </Teleport>
</template>

<style scoped>
.zeigen { display: flex; gap: .4rem; align-items: center; margin-top: .4rem; }
.bilder { list-style: none; margin: .6rem 0 0; padding: 0; display: grid; grid-template-columns: repeat(auto-fill, minmax(140px, 1fr)); gap: .8rem; }
.bilder li { position: relative; }
.vorschau { display: block; width: 100%; aspect-ratio: 1; padding: 0; border: 1px solid var(--line); border-radius: 8px; overflow: hidden; background: #f4f6f9; cursor: zoom-in; }
.haupt .vorschau { border: 2px solid var(--navy); }
.vorschau img { width: 100%; height: 100%; object-fit: cover; display: block; }
.haupt-tag { position: absolute; top: .35rem; left: .35rem; background: var(--navy); color: #fff; font-size: .7rem; }
.unterschrift { display: flex; gap: .3rem; margin-top: .3rem; }
.unterschrift input { flex: 1; min-width: 0; font-size: .85rem; padding: .2rem .4rem; }
.unterschrift-text { margin: .25rem 0 0; overflow-wrap: anywhere; }
.aktionen { display: flex; gap: .6rem; flex-wrap: wrap; margin-top: .2rem; }
.aktionen .link { font-size: .8rem; }
.lb-hinten { position: fixed; inset: 0; z-index: 1100; display: flex; align-items: center; justify-content: center; padding: 16px; background: rgba(0, 0, 0, .8); }
.lb { margin: 0; max-width: 100%; max-height: 100%; display: flex; flex-direction: column; align-items: center; gap: .5rem; }
.lb img { max-width: min(1600px, 100%); max-height: calc(100vh - 110px); object-fit: contain; border-radius: 6px; background: #fff; }
.lb figcaption { color: #fff; display: flex; gap: 1rem; flex-wrap: wrap; justify-content: center; }
.lb figcaption .muted { color: #cfd6df; }
.lb-knoepfe { display: flex; gap: .5rem; }
</style>
