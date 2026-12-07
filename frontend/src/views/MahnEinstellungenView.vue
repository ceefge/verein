<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue';
import { api } from '@/api/client';
import type { MahnEinstellungen } from '@/api/types';
import { fmtDatum, fmtEuro, MAHNSTUFE } from '@/format';
import { useAuthStore } from '@/stores/auth';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';

/** Verwaltung → Mahnwesen: Fristen, Gebühren und Anschreiben je Mahnstufe. Gilt sofort für alles noch nicht Versendete. */
const auth = useAuthStore();
const darf = computed(() => auth.hat('beitraege.bearbeiten'));
const stand = ref<MahnEinstellungen | null>(null);
const form = reactive({ karenzTage: 7, abstandTage: 14, fristTage: 14, gebuehren: [0, 5, 10], texte: ['', '', ''] });
const fehler = ref('');
const meldung = ref('');
const laeuft = ref(false);
const STUFEN = [1, 2, 3];

function uebernehmen(e: MahnEinstellungen) {
  stand.value = e;
  Object.assign(form, {
    karenzTage: e.karenzTage, abstandTage: e.abstandTage, fristTage: e.fristTage,
    gebuehren: [...e.gebuehren], texte: e.texte.map((t, i) => t || e.standardTexte[i]),
  });
}

onMounted(async () => {
  try {
    uebernehmen(await api.mahnEinstellungen());
  } catch (e) {
    fehler.value = (e as Error).message;
  }
});

async function speichern() {
  laeuft.value = true;
  fehler.value = '';
  meldung.value = '';
  try {
    uebernehmen(await api.mahnEinstellungenSpeichern({ ...form, gebuehren: form.gebuehren.map(Number), texte: [...form.texte] }));
    meldung.value = 'Gespeichert. Gilt ab sofort für neue Mahnvorschläge und noch nicht versendete Mahnungen.';
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

const geaendert = (i: number) => !!stand.value && (form.texte[i] ?? '').trim() !== stand.value.standardTexte[i];
function standard(i: number) { form.texte[i] = stand.value?.standardTexte[i] ?? ''; }
</script>

<template>
  <div class="container">
    <h1>Mahnwesen<SeitenKnoepfe /></h1>
    <p class="small muted" style="margin-top: 0">
      <RouterLink to="/verwaltung">Verwaltung</RouterLink> ·
      <RouterLink to="/beitraege/mahnungen">zu den Mahnungen</RouterLink>
    </p>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>

    <form v-if="stand" @submit.prevent="speichern">
      <fieldset :disabled="!darf" style="border: 0; padding: 0; margin: 0">
        <div class="card" style="margin-bottom: 1rem">
          <h2 style="margin-top: 0">Fristen</h2>
          <div class="fields">
            <div>
              <label for="k">Karenz nach Fälligkeit (Tage)</label>
              <input id="k" v-model.number="form.karenzTage" type="number" min="0" max="365" required />
              <span class="small muted">Erst danach schlägt der Mahnlauf eine Zahlungserinnerung vor.</span>
            </div>
            <div>
              <label for="a">Abstand zwischen den Stufen (Tage)</label>
              <input id="a" v-model.number="form.abstandTage" type="number" min="1" max="365" required />
              <span class="small muted">Mindestzeit ab der letzten Mahnung bis zur nächsten Stufe.</span>
            </div>
            <div>
              <label for="f">Zahlungsfrist in der Mahnung (Tage)</label>
              <input id="f" v-model.number="form.fristTage" type="number" min="1" max="365" required />
              <span class="small muted">„Zahlbar bis“ = Mahndatum + Frist.</span>
            </div>
          </div>
        </div>

        <div v-for="(s, i) in STUFEN" :key="s" class="card" style="margin-bottom: 1rem">
          <div class="row" style="justify-content: space-between">
            <h2 style="margin: 0">{{ MAHNSTUFE[s] }}</h2>
            <div class="row">
              <label :for="`g${s}`" style="margin: 0">Gebühr (€)</label>
              <input :id="`g${s}`" v-model.number="form.gebuehren[i]" type="number" min="0" max="1000" step="0.01" style="width: 7rem" required />
            </div>
          </div>
          <label :for="`t${s}`" style="margin-top: .6rem">Anschreiben <span class="small muted">(nach „Hallo Vorname Nachname,“ – Tabelle, Summe, Frist und Bankverbindung ergänzt das Programm)</span></label>
          <textarea :id="`t${s}`" v-model="form.texte[i]" rows="4" maxlength="2000" style="width: 100%"></textarea>
          <div class="row small" style="justify-content: space-between">
            <span class="muted">{{ geaendert(i) ? 'eigener Text' : 'Standardtext' }}{{ form.gebuehren[i] ? ` · Gebühr ${fmtEuro(form.gebuehren[i])}` : ' · ohne Gebühr' }}</span>
            <button v-if="darf && geaendert(i)" class="btn secondary small" type="button" @click="standard(i)">Standardtext wiederherstellen</button>
          </div>
        </div>

        <div class="row">
          <button v-if="darf" class="btn" type="submit" :disabled="laeuft">Speichern</button>
          <span v-if="stand.geaendertAm" class="small muted">zuletzt geändert {{ fmtDatum(stand.geaendertAm) }}{{ stand.geaendertVon ? ` von ${stand.geaendertVon}` : '' }}</span>
          <span v-else class="small muted">Es gelten die Vorgaben.</span>
        </div>
      </fieldset>
    </form>
  </div>
</template>
