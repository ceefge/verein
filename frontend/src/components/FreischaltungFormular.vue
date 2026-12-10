<script setup lang="ts">
import { reactive } from 'vue';
import type { FreischaltungEingabe } from '@/api/types';
import { heuteIso } from '@/format';

/** Von/bis, Schlüssel- bzw. Chipnummer und Bemerkung einer Freischaltung – für neue und zum Korrigieren bestehender. */
const props = defineProps<{ wert?: FreischaltungEingabe; knopf: string; laeuft?: boolean }>();
const emit = defineEmits<{ speichern: [e: FreischaltungEingabe]; abbrechen: [] }>();

const f = reactive<FreischaltungEingabe>({ von: heuteIso(), bis: null, schluessel: '', bemerkung: '', ...props.wert });
const id = Math.random().toString(36).slice(2, 8);

function absenden() {
  emit('speichern', { ...f, bis: f.bis || null });
}
</script>

<template>
  <form class="einschub" @submit.prevent="absenden">
    <div class="fields">
      <div class="field"><label :for="`fs-von-${id}`">ab</label><input :id="`fs-von-${id}`" v-model="f.von" type="date" required /></div>
      <div class="field"><label :for="`fs-bis-${id}`">bis (optional)</label><input :id="`fs-bis-${id}`" v-model="f.bis" type="date" :min="f.von" /></div>
      <div class="field"><label :for="`fs-nr-${id}`">Schlüssel-/Chip-Nr.</label>
        <input :id="`fs-nr-${id}`" v-model="f.schluessel" maxlength="50" placeholder="z. B. S-017" /></div>
    </div>
    <div class="field"><label :for="`fs-bem-${id}`">Bemerkung</label>
      <input :id="`fs-bem-${id}`" v-model="f.bemerkung" maxlength="500" placeholder="z. B. Pfand 20 € erhalten" /></div>
    <div class="row">
      <button class="btn small" type="submit" :disabled="laeuft">{{ knopf }}</button>
      <button class="btn secondary small" type="button" @click="emit('abbrechen')">Abbrechen</button>
    </div>
  </form>
</template>
