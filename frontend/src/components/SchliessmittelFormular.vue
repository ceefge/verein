<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue';
import { api } from '@/api/client';
import type { Schliessmittel, SchliessmittelEingabe, Tor } from '@/api/types';

/** Schlüssel oder Chip anlegen bzw. bearbeiten – Nummer, Art und die Tore, die er öffnet (beim Chip: programmiert). */
const props = defineProps<{ wert?: Schliessmittel | null; vorbelegtTor?: string }>();
const emit = defineEmits<{ gespeichert: [s: Schliessmittel]; abbrechen: [] }>();

const tore = ref<Tor[]>([]);
const fehler = ref('');
const laeuft = ref(false);
const id = Math.random().toString(36).slice(2, 8);
const f = reactive<SchliessmittelEingabe>({
  nummer: props.wert?.nummer ?? '',
  art: props.wert?.art ?? 'Chip',
  bezeichnung: props.wert?.bezeichnung ?? '',
  bemerkung: props.wert?.bemerkung ?? '',
  status: props.wert?.status ?? 'Aktiv',
  torIds: props.wert?.tore.map((t) => t.id) ?? (props.vorbelegtTor ? [props.vorbelegtTor] : []),
});

// In Betrieb befindliche Tore, dazu schon zugeordnete stillgelegte.
const auswahl = computed(() => tore.value.filter((t) => t.aktiv || f.torIds.includes(t.id)));

onMounted(async () => {
  try {
    tore.value = await api.tore();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
});

function umschalten(torId: string, an: boolean) {
  f.torIds = an ? [...f.torIds, torId] : f.torIds.filter((t) => t !== torId);
}

async function speichern() {
  fehler.value = '';
  laeuft.value = true;
  try {
    emit('gespeichert', await api.schliessmittelSpeichern(props.wert?.id ?? null, { ...f }));
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}
</script>

<template>
  <form class="einschub" @submit.prevent="speichern">
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div class="row" role="radiogroup" aria-label="Art">
      <label class="check"><input v-model="f.art" type="radio" value="Chip" /> Chip / Transponder (programmierbar)</label>
      <label class="check"><input v-model="f.art" type="radio" value="Schluessel" /> Schlüssel</label>
    </div>
    <div class="fields">
      <div class="field"><label :for="`sm-nr-${id}`">Nummer</label>
        <input :id="`sm-nr-${id}`" v-model="f.nummer" maxlength="50" :placeholder="f.art === 'Chip' ? 'z. B. C-126' : 'z. B. S-017'" /></div>
      <div class="field"><label :for="`sm-bez-${id}`">Bezeichnung (optional)</label>
        <input :id="`sm-bez-${id}`" v-model="f.bezeichnung" maxlength="100" placeholder="z. B. Generalschlüssel" /></div>
    </div>
    <fieldset class="field">
      <legend>{{ f.art === 'Chip' ? 'Programmiert für' : 'Schließt' }}</legend>
      <label v-for="t in auswahl" :key="t.id" class="check" style="display: block">
        <input type="checkbox" :checked="f.torIds.includes(t.id)" @change="umschalten(t.id, ($event.target as HTMLInputElement).checked)" />
        {{ t.name }}<span v-if="!t.aktiv" class="small muted"> (stillgelegt)</span>
      </label>
      <p v-if="auswahl.length === 0" class="small muted">Noch keine Tore angelegt.</p>
    </fieldset>
    <div class="field"><label :for="`sm-bem-${id}`">Bemerkung</label>
      <input :id="`sm-bem-${id}`" v-model="f.bemerkung" maxlength="500" /></div>
    <div v-if="props.wert" class="field">
      <label :for="`sm-st-${id}`">Status</label>
      <select :id="`sm-st-${id}`" v-model="f.status" style="width: auto">
        <option value="Aktiv">aktiv</option>
        <option value="Verloren">verloren (beendet die Ausgabe)</option>
        <option value="Ausgemustert">ausgemustert (beendet die Ausgabe)</option>
      </select>
    </div>
    <div class="row">
      <button class="btn small" type="submit" :disabled="laeuft">Speichern</button>
      <button class="btn secondary small" type="button" @click="emit('abbrechen')">Abbrechen</button>
    </div>
  </form>
</template>
