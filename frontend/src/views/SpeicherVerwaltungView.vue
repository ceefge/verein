<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue';
import { api } from '@/api/client';
import type { SpeicherKonto, SpeicherVerwaltung } from '@/api/types';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';

/**
 * Verwaltung → Speicherplatz: belegter Platz je Benutzer (Chat- und Logbuch-Anhänge, Fotos), Standard-Kontingent und
 * Ausnahmen je Benutzer. Inhalte sieht man hier nicht.
 */
const daten = ref<SpeicherVerwaltung | null>(null);
const fehler = ref('');
const meldung = ref('');
const laeuft = ref(false);
const standard = ref(200);
const filter = ref('');
/** Eingabe je Konto: '' = Standard. */
const eingabe = reactive(new Map<string, string>());

async function laden() {
  try {
    daten.value = await api.speicherVerwaltung();
    standard.value = daten.value.standardMb;
    eingabe.clear();
    for (const k of daten.value.konten) eingabe.set(k.kontoId, k.maxMb === null ? '' : String(k.maxMb));
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}
onMounted(laden);

const mb = (b: number) => (b === 0 ? '0 MB' : b < 1048576 ? `${Math.max(1, Math.round(b / 1024))} KB`
  : b >= 100 * 1048576 ? `${Math.round(b / 1048576)} MB` : `${(b / 1048576).toLocaleString('de-DE', { maximumFractionDigits: 1 })} MB`);
const anteil = (k: SpeicherKonto) => (k.max > 0 ? Math.min(1, k.belegt / k.max) : k.belegt ? 1 : 0);
const gefiltert = computed(() => {
  const f = filter.value.trim().toLowerCase();
  return (daten.value?.konten ?? []).filter((k) => !f || k.name.toLowerCase().includes(f) || k.email.toLowerCase().includes(f));
});
const gesamt = computed(() => (daten.value?.konten ?? []).reduce((s, k) => s + k.belegt, 0));

async function tun(f: () => Promise<unknown>, text: string) {
  fehler.value = '';
  meldung.value = '';
  laeuft.value = true;
  try {
    await f();
    await laden();
    meldung.value = text;
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

function kontoSpeichern(k: SpeicherKonto) {
  const w = (eingabe.get(k.kontoId) ?? '').trim();
  void tun(() => api.speicherKonto(k.kontoId, w === '' ? null : Number(w)), `${k.name}: ${w === '' ? 'Standard' : `${w} MB`}.`);
}
</script>

<template>
  <div class="container">
    <h1>Speicherplatz<SeitenKnoepfe /></h1>
    <p class="muted">Was Benutzer selbst hochladen – Chat-Anhänge, Logbuch-Anhänge, Portrait- und Bootsfotos – zählt gegen ihr Kontingent.
      Haftpflicht-Nachweise zählen nicht mit. Ist das Kontingent erreicht, lehnt die App neue Uploads ab; unter „Meine Daten → Speicherplatz“
      löscht jeder eigene Anhänge gezielt.</p>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>
    <p v-if="!daten" class="muted">Lade …</p>
    <template v-else>
      <section class="card">
        <form class="row" style="gap: .5rem; flex-wrap: wrap; align-items: end" @submit.prevent="tun(() => api.speicherStandard(standard), `Standard: ${standard} MB je Benutzer.`)">
          <div class="field" style="margin: 0">
            <label for="sp-standard">Standard je Benutzer (MB)</label>
            <input id="sp-standard" v-model.number="standard" type="number" min="0" max="100000" step="10" style="width: 9rem" />
          </div>
          <button class="btn" type="submit" :disabled="laeuft || standard === daten.standardMb">Speichern</button>
          <span class="spacer"></span>
          <span class="small muted">Belegt insgesamt: <strong>{{ mb(gesamt) }}</strong></span>
        </form>
      </section>
      <section class="card">
        <div class="row" style="margin-bottom: .5rem">
          <input v-model="filter" placeholder="Name oder E-Mail suchen …" aria-label="Benutzer filtern" style="max-width: 320px" />
        </div>
        <table class="tabelle small">
          <thead><tr><th>Benutzer</th><th class="zahl">Belegt</th><th>Anteil</th><th>Kontingent (MB, leer = Standard)</th></tr></thead>
          <tbody>
            <tr v-for="k in gefiltert" :key="k.kontoId">
              <td>{{ k.name }}<br /><span class="muted">{{ k.email }}</span></td>
              <td class="zahl">{{ mb(k.belegt) }}</td>
              <td style="min-width: 8rem">
                <div class="meter" :title="`${Math.round(anteil(k) * 100)} % von ${mb(k.max)}`">
                  <div class="fuellung" :class="{ voll: anteil(k) >= 0.9 }" :style="{ width: `${Math.max(anteil(k) * 100, k.belegt ? 1 : 0)}%` }"></div>
                </div>
                <span class="muted">{{ Math.round(anteil(k) * 100) }} % von {{ mb(k.max) }}</span>
              </td>
              <td>
                <form class="row" style="gap: .3rem" @submit.prevent="kontoSpeichern(k)">
                  <input :value="eingabe.get(k.kontoId)" type="number" min="0" max="100000" step="10" :placeholder="`${daten.standardMb} (Standard)`"
                    :aria-label="`Kontingent für ${k.name}`" style="width: 9rem" @input="eingabe.set(k.kontoId, ($event.target as HTMLInputElement).value)" />
                  <button class="btn small secondary" type="submit"
                    :disabled="laeuft || (eingabe.get(k.kontoId) ?? '') === (k.maxMb === null ? '' : String(k.maxMb))">Setzen</button>
                </form>
              </td>
            </tr>
          </tbody>
        </table>
      </section>
    </template>
  </div>
</template>

<style scoped>
.zahl { text-align: right; white-space: nowrap; }
.meter { height: 8px; border-radius: 4px; background: var(--line); overflow: hidden; margin-bottom: .15rem; }
.fuellung { height: 100%; background: var(--navy, #012a3f); border-radius: 4px; }
.fuellung.voll { background: var(--bad); }
</style>
