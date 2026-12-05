<script setup lang="ts">
import { reactive, ref } from 'vue';
import { api } from '@/api/client';
import type { Boot, BootEingabe } from '@/api/types';
import MitgliedSuche from '@/components/MitgliedSuche.vue';

/**
 * Boot anlegen oder bearbeiten. Mit „eigner“ ist der Eigner fest vorgegeben (z. B. im Mitglied unter „Boote & Plätze“),
 * sonst wird er über die Mitgliedersuche gewählt.
 */
const props = defineProps<{ boot?: Boot | null; eigner?: { id: string; name: string } }>();
const emit = defineEmits<{ gespeichert: [name: string]; abbrechen: [] }>();

const leer: BootEingabe = { name: '', typ: '', eignerId: '', laenge: 8, breite: 2.8, tiefgang: 1.4, kiel: true, gewichtKg: null, kennzeichen: '', version: 0 };
const b = props.boot;
const form = reactive<BootEingabe>(b
  ? { name: b.name, typ: b.typ, eignerId: b.eignerId, laenge: b.laenge, breite: b.breite, tiefgang: b.tiefgang, kiel: b.kiel, gewichtKg: b.gewichtKg, kennzeichen: b.kennzeichen, version: b.version }
  : { ...leer, eignerId: props.eigner?.id ?? '' });
const eignerName = ref(b?.eigner ?? props.eigner?.name ?? '');
const fehler = ref('');
const laeuft = ref(false);

async function speichern() {
  fehler.value = '';
  laeuft.value = true;
  try {
    const daten = { ...form, gewichtKg: form.gewichtKg || null };
    if (b) await api.bootAendern(b.id, daten);
    else await api.bootAnlegen(daten);
    emit('gespeichert', form.name);
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}
</script>

<template>
  <form class="card" style="margin-bottom: 1rem" @submit.prevent="speichern">
    <h3 style="margin-top: 0">{{ b ? `Boot „${b.name}“ bearbeiten` : 'Neues Boot' }}</h3>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div class="field">
      <label>Eigner</label>
      <div v-if="form.eignerId" class="row"><strong>{{ eignerName }}</strong>
        <button v-if="!eigner" class="link small" type="button" @click="form.eignerId = ''">ändern</button></div>
      <MitgliedSuche v-else @waehlen="(m) => { form.eignerId = m.id; eignerName = `${m.vorname} ${m.nachname}`; }" />
    </div>
    <div class="fields">
      <div class="field"><label for="bn">Name</label><input id="bn" v-model="form.name" required maxlength="100" /></div>
      <div class="field"><label for="bt">Typ</label><input id="bt" v-model="form.typ" maxlength="100" placeholder="z. B. Hanse 315" /></div>
      <div class="field"><label for="bl">Länge (m)</label><input id="bl" v-model.number="form.laenge" type="number" step="0.01" min="1" max="40" required /></div>
      <div class="field"><label for="bb">Breite (m)</label><input id="bb" v-model.number="form.breite" type="number" step="0.01" min="0.5" max="12" required /></div>
      <div class="field"><label for="btg">Tiefgang (m)</label><input id="btg" v-model.number="form.tiefgang" type="number" step="0.01" min="0" max="6" required /></div>
      <div class="field"><label for="bg">Gewicht (kg)</label><input id="bg" v-model.number="form.gewichtKg" type="number" min="0" /></div>
      <div class="field"><label for="bk">Kennzeichen</label><input id="bk" v-model="form.kennzeichen" maxlength="50" /></div>
    </div>
    <label class="check" style="margin-bottom: .75rem"><input v-model="form.kiel" type="checkbox" /> Kielboot (darf nicht trockenfallen)</label>
    <div class="row">
      <button class="btn small" type="submit" :disabled="!form.eignerId || laeuft">Speichern</button>
      <button class="btn secondary small" type="button" @click="emit('abbrechen')">Abbrechen</button>
    </div>
  </form>
</template>
