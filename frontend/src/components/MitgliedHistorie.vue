<script setup lang="ts">
import { computed, reactive, ref, watch } from 'vue';
import { api } from '@/api/client';
import type { Ereignis } from '@/api/types';
import { EREIGNIS, fmtTag, heuteIso } from '@/format';

/** Historie eines Mitglieds wie im CRM: alle Ereignisse als Zeitleiste, Notizen und Kontakte von Hand. */
const props = defineProps<{ mitgliedId: string; darfNotiz: boolean }>();
const eintraege = ref<Ereignis[]>([]);
const fehler = ref('');
const art = ref('');
const form = reactive({ art: 'Notiz' as 'Notiz' | 'Kontakt', datum: heuteIso(), text: '' });

const FILTER = [
  { wert: '', text: 'alles' },
  { wert: 'mitgliedschaft', text: 'Mitgliedschaft' },
  { wert: 'geld', text: 'Beiträge & Zahlungen' },
  { wert: 'Arbeitsstunden', text: 'Arbeitsstunden' },
  { wert: 'Liegeplatz', text: 'Hafen' },
  { wert: 'Schluessel', text: 'Schlüssel' },
  { wert: 'notizen', text: 'Notizen & Kontakte' },
];
const GRUPPEN: Record<string, string[]> = {
  mitgliedschaft: ['Eintritt', 'Austritt', 'Aenderung', 'GruppeBeigetreten', 'GruppeVerlassen'],
  geld: ['Beitrag', 'Zahlung'],
  notizen: ['Notiz', 'Kontakt'],
};

const gefiltert = computed(() =>
  !art.value ? eintraege.value : eintraege.value.filter((e) => (GRUPPEN[art.value] ?? [art.value]).includes(e.art)));

async function laden() {
  fehler.value = '';
  try {
    eintraege.value = await api.historie(props.mitgliedId);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

watch(() => props.mitgliedId, laden, { immediate: true });

async function speichern() {
  fehler.value = '';
  try {
    await api.notiz(props.mitgliedId, form.art, form.datum, form.text);
    form.text = '';
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}
</script>

<template>
  <div>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <form v-if="darfNotiz" class="card" style="margin-bottom: 1rem" @submit.prevent="speichern">
      <div class="fields">
        <div class="field">
          <label for="na">Eintrag</label>
          <select id="na" v-model="form.art"><option value="Notiz">Notiz</option><option value="Kontakt">Kontakt (Telefonat, E-Mail, Gespräch)</option></select>
        </div>
        <div class="field"><label for="nd">Datum</label><input id="nd" v-model="form.datum" type="date" required /></div>
      </div>
      <div class="field"><label for="nt">Text</label><textarea id="nt" v-model="form.text" rows="2" required maxlength="2000"></textarea></div>
      <button class="btn small" type="submit">Eintragen</button>
      <span class="small muted" style="margin-left: .5rem">Einträge sind nur für den Vorstand sichtbar und werden nicht geändert.</span>
    </form>
    <div class="row" style="margin-bottom: .75rem">
      <button v-for="f in FILTER" :key="f.wert" type="button" class="btn small" :class="{ secondary: art !== f.wert }" @click="art = f.wert">{{ f.text }}</button>
    </div>
    <p v-if="gefiltert.length === 0" class="muted">Keine Einträge.</p>
    <ul class="zeitleiste">
      <li v-for="e in gefiltert" :key="e.id" :style="{ '--punkt': EREIGNIS[e.art]?.farbe }">
        <div class="kopf">
          {{ fmtTag(e.datum) }} · <strong :style="{ color: EREIGNIS[e.art]?.farbe }">{{ EREIGNIS[e.art]?.text ?? e.art }}</strong>
          <template v-if="e.von"> · {{ e.von }}</template>
        </div>
        <div>{{ e.text }}</div>
      </li>
    </ul>
  </div>
</template>
