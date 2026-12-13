<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue';
import { sepaApi, type RueckgabeGrund, type RuecklastschriftErgebnis } from '@/api/sepa';
import { fmtEuro, heuteIso } from '@/format';

/**
 * Rücklastschrift erfassen (an einer gebuchten Lastschrift im Lauf oder an der Rechnung): Datum, SEPA-Rückgabegrund, weiterberechnete Bankgebühr
 * (Vorschlag aus Verwaltung → Bankverbindung & SEPA), Mail an das Mitglied (nur in den Postausgang). Bucht die Zahlung zurück; bei endgültigen
 * Gründen wird das Mandat unbrauchbar und das Mitglied zahlt künftig per Überweisung.
 */
const props = defineProps<{ endToEndId: string; betrag: number; name?: string }>();
const emit = defineEmits<{ fertig: [ergebnis: RuecklastschriftErgebnis]; abbrechen: [] }>();

const gruende = ref<RueckgabeGrund[]>([]);
const form = reactive({ datum: heuteIso(), grund: 'AM04', gebuehr: 0, mailSenden: true });
const fehler = ref('');
const laeuft = ref(false);
const gewaehlt = computed(() => gruende.value.find((g) => g.code === form.grund));

onMounted(async () => {
  try {
    const [g, bank] = await Promise.all([sepaApi.rueckgabeGruende(), sepaApi.bankverbindung().catch(() => null)]);
    gruende.value = g;
    form.gebuehr = bank?.wirksam.ruecklastschriftGebuehr ?? 0;
  } catch (e) {
    fehler.value = (e as Error).message;
  }
});

async function erfassen() {
  laeuft.value = true;
  fehler.value = '';
  try {
    emit('fertig', await sepaApi.ruecklastschrift({ endToEndId: props.endToEndId, datum: form.datum, grund: form.grund, gebuehr: Number(form.gebuehr) || 0, mailSenden: form.mailSenden }));
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}
</script>

<template>
  <form class="rueckgabe" @submit.prevent="erfassen">
    <h4>Rücklastschrift erfassen – Rechnung {{ props.endToEndId }}{{ props.name ? ` (${props.name})` : '' }}, {{ fmtEuro(props.betrag) }}</h4>
    <div v-if="fehler" class="alert error small">{{ fehler }}</div>
    <div class="fields">
      <div class="field"><label for="rl-dat">Datum der Rückgabe</label><input id="rl-dat" v-model="form.datum" type="date" :max="heuteIso()" required /></div>
      <div class="field breit">
        <label for="rl-grund">Rückgabegrund</label>
        <select id="rl-grund" v-model="form.grund" required>
          <option v-for="g in gruende" :key="g.code" :value="g.code">{{ g.code }} – {{ g.text }}</option>
        </select>
      </div>
      <div class="field"><label for="rl-geb">Bankgebühr weiterberechnen (€)</label><input id="rl-geb" v-model.number="form.gebuehr" type="number" min="0" max="50" step="0.01" /></div>
    </div>
    <div v-if="gewaehlt?.mandatUngueltig" class="alert warn small">
      Bei diesem Grund wird das Mandat unbrauchbar (widerrufen) und das Mitglied zahlt künftig per Überweisung.
    </div>
    <label class="check"><input v-model="form.mailSenden" type="checkbox" /> Freundliche Mail an das Mitglied in den Postausgang stellen (mit Bankverbindung und offenem Betrag)</label>
    <p class="small muted">Die Lastschrift-Zahlung wird als Gegenbuchung zurückgenommen – die Rechnung ist wieder offen und erscheint im Mahnwesen. Die Gebühr wird eine eigene Forderung.</p>
    <div class="row">
      <button class="btn danger small" type="submit" :disabled="laeuft || !gruende.length">Rücklastschrift buchen</button>
      <button class="btn secondary small" type="button" @click="emit('abbrechen')">Abbrechen</button>
    </div>
  </form>
</template>

<style scoped>
.rueckgabe { border: 1px solid var(--line, #dde3ea); border-radius: 8px; padding: .6rem .75rem; margin: .5rem 0; background: var(--card, #fff); }
.rueckgabe h4 { margin: .1rem 0 .5rem; }
</style>
