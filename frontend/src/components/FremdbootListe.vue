<script setup lang="ts">
import { onMounted, reactive, ref, watch } from 'vue';
import { useRouter } from 'vue-router';
import { api } from '@/api/client';
import type { FremdbootZeile } from '@/api/types';
import BootBild from '@/components/BootBild.vue';
import { fmtDatum } from '@/format';

/**
 * Vereinsfremde Boote (Charter, Mitfahrt): jedes Mitglied legt eins an oder steigt bei einem vorhandenen ein und schreibt dann
 * Logbuch. Die Boote bleiben im Bestand, damit oft genutzte Charterboote nicht doppelt angelegt werden.
 */
const router = useRouter();
const liste = ref<FremdbootZeile[]>([]);
const suche = ref('');
const fehler = ref('');
const alle = ref(false);
const neu = reactive({ offen: false, name: '', typ: '', fremdEigner: '', liegeort: '', laenge: null as number | null, laeuft: false });

async function laden() {
  try {
    liste.value = await api.fremdboote(suche.value);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}
let timer: ReturnType<typeof setTimeout> | undefined;
watch(suche, () => {
  clearTimeout(timer);
  timer = setTimeout(() => void laden(), 250);
});
onMounted(laden);

const sichtbar = () => (alle.value || suche.value ? liste.value : liste.value.slice(0, 8));

async function mitfahren(b: FremdbootZeile) {
  fehler.value = '';
  try {
    await api.fremdbootMitfahren(b.id);
    await router.push(`/boote/${b.id}`);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function anlegen() {
  fehler.value = '';
  neu.laeuft = true;
  try {
    const r = await api.fremdbootAnlegen({ name: neu.name, typ: neu.typ, fremdEigner: neu.fremdEigner, liegeort: neu.liegeort, laenge: neu.laenge || null });
    await router.push(`/boote/${r.id}`);
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    neu.laeuft = false;
  }
}
</script>

<template>
  <section class="card">
    <div class="row" style="justify-content: space-between">
      <h3 style="margin: 0">Charter &amp; Mitfahrt</h3>
      <button v-if="!neu.offen" type="button" class="btn small" @click="neu.offen = true">Boot hinzufügen</button>
    </div>
    <p class="small muted">Vereinsfremde Boote – gechartert oder zum Mitsegeln. Wer an Bord geht, schreibt Logbuch, lädt Bilder hoch und
      holt weitere Mitglieder dazu. Oft genutzte Boote bleiben hier stehen: einfach wieder „Mitfahren“.</p>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <form v-if="neu.offen" class="einschub" @submit.prevent="anlegen">
      <div class="fields">
        <div class="field"><label for="fb-name">Name des Bootes</label><input id="fb-name" v-model="neu.name" required maxlength="100" /></div>
        <div class="field"><label for="fb-typ">Typ</label><input id="fb-typ" v-model="neu.typ" maxlength="100" placeholder="z. B. Bavaria 37" /></div>
        <div class="field"><label for="fb-eigner">Eigner / Vercharterer</label>
          <input id="fb-eigner" v-model="neu.fremdEigner" maxlength="100" placeholder="z. B. Yachtcharter Müller" /></div>
        <div class="field"><label for="fb-ort">Heimathafen</label><input id="fb-ort" v-model="neu.liegeort" maxlength="200" placeholder="z. B. Heiligenhafen" /></div>
        <div class="field"><label for="fb-l">Länge (m, optional)</label><input id="fb-l" v-model.number="neu.laenge" type="number" step="0.01" min="0" max="40" /></div>
      </div>
      <p class="small muted">Du gehst damit gleich an Bord. Weitere Daten, Bilder und Crew pflegst du danach auf der Seite des Bootes.</p>
      <div class="row">
        <button class="btn small" type="submit" :disabled="!neu.name.trim() || neu.laeuft">Anlegen und an Bord gehen</button>
        <button class="btn secondary small" type="button" @click="neu.offen = false">Abbrechen</button>
      </div>
    </form>
    <div class="row" style="margin: .5rem 0">
      <input v-model="suche" placeholder="Boot, Vercharterer oder Hafen suchen" style="max-width: 20rem" aria-label="Fremdboote suchen" />
      <span class="small muted">{{ liste.length }} Boote</span>
    </div>
    <p v-if="!liste.length" class="muted" style="margin-bottom: 0">{{ suche ? 'Nichts gefunden.' : 'Noch keine vereinsfremden Boote.' }}</p>
    <ul v-else class="liste">
      <li v-for="b in sichtbar()" :key="b.id" class="row klickbar" style="gap: .6rem" @click="router.push(`/boote/${b.id}`)">
        <BootBild :bild-id="b.hauptbildId" :groesse="34" />
        <div style="flex: 1; min-width: 0">
          <strong>{{ b.name }}</strong>
          <span v-if="b.ich" class="tag ok" style="margin-left: .3rem">an Bord</span>
          <span v-else-if="b.frueher" class="tag" style="margin-left: .3rem">schon mitgefahren</span>
          <div class="small muted">{{ [b.typ, b.fremdEigner, b.liegeort].filter(Boolean).join(' · ') || '–' }}
            <template v-if="b.crew"> · {{ b.crew }} an Bord</template>
            <template v-if="b.zuletztGenutzt"> · zuletzt {{ fmtDatum(b.zuletztGenutzt) }}</template></div>
        </div>
        <button v-if="!b.ich" type="button" class="btn small secondary" @click.stop="mitfahren(b)">Mitfahren</button>
      </li>
    </ul>
    <button v-if="!alle && !suche && liste.length > 8" type="button" class="link small" @click="alle = true">alle {{ liste.length }} anzeigen</button>
  </section>
</template>
