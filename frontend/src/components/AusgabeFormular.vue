<script setup lang="ts">
import { reactive } from 'vue';
import type { AusgabeEingabe } from '@/api/types';
import { heuteIso } from '@/format';

/** Von/bis und Bemerkung (z. B. Pfand) einer Schlüsselausgabe – für neue und zum Korrigieren bestehender. */
const props = defineProps<{ wert?: AusgabeEingabe; knopf: string; laeuft?: boolean }>();
const emit = defineEmits<{ speichern: [e: AusgabeEingabe]; abbrechen: [] }>();

const f = reactive<AusgabeEingabe>({ von: heuteIso(), bis: null, bemerkung: '', ...props.wert });
const id = Math.random().toString(36).slice(2, 8);
</script>

<template>
  <form class="einschub" @submit.prevent="emit('speichern', { ...f, bis: f.bis || null })">
    <div class="fields">
      <div class="field"><label :for="`ag-von-${id}`">ab</label><input :id="`ag-von-${id}`" v-model="f.von" type="date" required /></div>
      <div class="field"><label :for="`ag-bis-${id}`">bis (optional)</label><input :id="`ag-bis-${id}`" v-model="f.bis" type="date" :min="f.von" /></div>
    </div>
    <div class="field"><label :for="`ag-bem-${id}`">Bemerkung</label>
      <input :id="`ag-bem-${id}`" v-model="f.bemerkung" maxlength="500" placeholder="z. B. Pfand 20 € erhalten" /></div>
    <div class="row">
      <button class="btn small" type="submit" :disabled="laeuft">{{ knopf }}</button>
      <button class="btn secondary small" type="button" @click="emit('abbrechen')">Abbrechen</button>
    </div>
  </form>
</template>
