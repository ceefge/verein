<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from 'vue';
import { api } from '@/api/client';
import type { StundenkontoDetail } from '@/api/types';
import { fmtDatum, fmtEuro, fmtTag, fmtZahl, heuteIso, STATUS_KLASSE, STATUS_TEXT } from '@/format';
import { useAuthStore } from '@/stores/auth';

/**
 * Arbeitsstundenkonto eines Mitglieds für ein Jahr. „ich“ = eigenes Konto mit Erfassung; mit Bestätigungsrecht
 * kann der Vorstand auch für andere erfassen (dann sofort bestätigt).
 */
const props = defineProps<{ mitgliedId: string | 'ich' }>();
const auth = useAuthStore();
const jahr = ref(new Date().getFullYear());
const daten = ref<StundenkontoDetail | null>(null);
const termine = ref<{ id: string; titel: string; beginn: string }[]>([]);
const fehler = ref('');
const meldung = ref('');
const form = reactive({ datum: heuteIso(), stunden: 2, taetigkeit: '', terminId: '' });

const darfErfassen = computed(() => props.mitgliedId === 'ich' || auth.hat('arbeitsstunden.bestaetigen'));
const anteil = computed(() => {
  const k = daten.value?.konto;
  return k && k.soll > 0 ? Math.min(100, (k.bestaetigt / k.soll) * 100) : 100;
});

async function laden() {
  fehler.value = '';
  try {
    daten.value = await api.stunden(props.mitgliedId, jahr.value);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

watch(() => [props.mitgliedId, jahr.value], laden, { immediate: true });
onMounted(async () => { termine.value = await api.stundenTermine().catch(() => []); });

async function erfassen() {
  fehler.value = '';
  meldung.value = '';
  try {
    const r = await api.stundenErfassen({
      mitgliedId: props.mitgliedId === 'ich' ? null : props.mitgliedId, datum: form.datum, stunden: form.stunden,
      taetigkeit: form.taetigkeit, terminId: form.terminId || null,
    });
    meldung.value = r.status === 'Bestaetigt' ? 'Erfasst und bestätigt.' : 'Erfasst – der Vorstand bestätigt die Stunden.';
    form.taetigkeit = '';
    jahr.value = Number(form.datum.slice(0, 4));
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function loeschen(id: string) {
  try {
    await api.stundenLoeschen(id);
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

function terminGewaehlt() {
  const t = termine.value.find((x) => x.id === form.terminId);
  if (t) {
    form.datum = t.beginn.slice(0, 10);
    if (!form.taetigkeit) form.taetigkeit = t.titel;
  }
}
</script>

<template>
  <div>
    <div class="row" style="margin-bottom: .75rem">
      <label for="sj" style="margin: 0">Jahr</label>
      <select id="sj" v-model.number="jahr" style="width: auto">
        <option v-for="j in [0, 1, 2].map((d) => new Date().getFullYear() - d)" :key="j" :value="j">{{ j }}</option>
      </select>
      <span v-if="daten" class="small muted">Beitragsgruppe: {{ daten.beitragsgruppe ?? 'keine' }}</span>
    </div>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>
    <template v-if="daten">
      <div class="kennzahlen">
        <div class="kennzahl"><div class="wert">{{ fmtZahl(daten.konto.bestaetigt) }} / {{ fmtZahl(daten.konto.soll) }}</div><div class="name">Stunden bestätigt / Soll</div>
          <div class="balken" style="margin-top: .3rem"><span :style="{ width: `${anteil}%` }"></span></div></div>
        <div class="kennzahl"><div class="wert">{{ fmtZahl(daten.konto.offen) }}</div><div class="name">noch zu prüfen</div></div>
        <div class="kennzahl"><div class="wert" :class="daten.konto.fehlstunden > 0 ? 'bad' : 'ok'">{{ fmtZahl(daten.konto.fehlstunden) }}</div><div class="name">Fehlstunden</div></div>
        <div v-if="daten.konto.ersatzbetrag > 0" class="kennzahl"><div class="wert bad">{{ fmtEuro(daten.konto.ersatzbetrag) }}</div><div class="name">Ersatz (falls es so bleibt)</div></div>
      </div>
      <form v-if="darfErfassen" class="card" style="margin-bottom: 1rem" @submit.prevent="erfassen">
        <h3 style="margin-top: 0">Stunden erfassen</h3>
        <div class="fields">
          <div v-if="termine.length" class="field">
            <label for="st">Termin (optional)</label>
            <select id="st" v-model="form.terminId" @change="terminGewaehlt">
              <option value="">–</option>
              <option v-for="t in termine" :key="t.id" :value="t.id">{{ t.titel }} ({{ fmtDatum(t.beginn) }})</option>
            </select>
          </div>
          <div class="field"><label for="sd">Datum</label><input id="sd" v-model="form.datum" type="date" :max="heuteIso()" required /></div>
          <div class="field"><label for="sh">Stunden</label><input id="sh" v-model.number="form.stunden" type="number" min="0.25" max="16" step="0.25" required /></div>
        </div>
        <div class="field"><label for="sa">Tätigkeit</label><input id="sa" v-model="form.taetigkeit" required maxlength="300" placeholder="z. B. Steg ausbessern" /></div>
        <button class="btn small" type="submit">Erfassen</button>
      </form>
      <div class="table-wrap">
        <table>
          <thead><tr><th>Datum</th><th>Tätigkeit</th><th class="zahl">Stunden</th><th>Status</th><th></th></tr></thead>
          <tbody>
            <tr v-for="e in daten.einsaetze" :key="e.id">
              <td>{{ fmtTag(e.datum) }}</td>
              <td>{{ e.taetigkeit }}<div v-if="e.termin" class="small muted">{{ e.termin }}</div><div v-if="e.stundenzettelId" class="small muted">vom Stundenzettel<template v-if="auth.hat('arbeitsstunden.stundenzettel')"> · <RouterLink :to="`/arbeitsstunden/zettel/${e.stundenzettelId}`">öffnen</RouterLink></template></div><div v-if="e.begruendung" class="small muted">{{ e.begruendung }}</div></td>
              <td class="zahl">{{ fmtZahl(e.stunden) }}</td>
              <td><span class="tag" :class="STATUS_KLASSE[e.status]">{{ STATUS_TEXT[e.status] }}</span></td>
              <td class="zahl"><button v-if="e.darfLoeschen" class="link small" type="button" @click="loeschen(e.id)">löschen</button></td>
            </tr>
            <tr v-if="daten.einsaetze.length === 0"><td colspan="5" class="muted">Keine Einsätze in {{ daten.jahr }}.</td></tr>
          </tbody>
        </table>
      </div>
    </template>
  </div>
</template>
