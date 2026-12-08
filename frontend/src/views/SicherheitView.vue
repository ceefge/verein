<script setup lang="ts">
import { onMounted, ref, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';
import { api } from '@/api/client';
import type { Anmeldesperre, ProtokollEinstellungen } from '@/api/types';
import { fmtZeitstempel } from '@/format';
import { useAuthStore } from '@/stores/auth';

/**
 * Verwaltung → Sicherheit: aktive Anmeldesperren (aufheben) und Einstellungen des Anmeldeschutzes
 * (Schwellen, Sperrdauer, Ausnahme-IPs, Hinweis im Chat-Kanal „Sicherheit“).
 */
const route = useRoute();
const router = useRouter();
const auth = useAuthStore();

type Reiter = 'sperren' | 'anmeldeschutz';
const darfEinstellen = auth.hat('system.protokoll');
const reiter = ref<Reiter>(route.query.reiter === 'anmeldeschutz' && darfEinstellen ? 'anmeldeschutz' : 'sperren');
watch(reiter, (r) => {
  void router.replace({ query: r === 'sperren' ? {} : { reiter: r } });
  if (r === 'sperren') void sperrenLaden();
  else void einstellungenLaden();
});

// ---- Sperren ----
const sperren = ref<Anmeldesperre[] | null>(null);
const sperrenFehler = ref('');
async function sperrenLaden() {
  sperrenFehler.value = '';
  try {
    sperren.value = await api.sperren();
  } catch (e) {
    sperrenFehler.value = (e as Error).message;
  }
}
async function aufheben(s: Anmeldesperre) {
  if (!window.confirm(`Sperre für ${s.bezeichnung} aufheben?`)) return;
  try {
    await api.sperreAufheben(s.id);
    await sperrenLaden();
  } catch (e) {
    sperrenFehler.value = (e as Error).message;
  }
}

// ---- Anmeldeschutz ----
const einst = ref<ProtokollEinstellungen | null>(null);
const ausnahmen = ref('');
const einstMeldung = ref('');
const einstFehler = ref('');
async function einstellungenLaden() {
  einstFehler.value = '';
  try {
    einst.value = await api.protokollEinstellungen();
    ausnahmen.value = einst.value.ausnahmeIps.join('\n');
  } catch (e) {
    einstFehler.value = (e as Error).message;
  }
}
async function einstellungenSpeichern() {
  if (!einst.value) return;
  einstFehler.value = '';
  einstMeldung.value = '';
  try {
    einst.value = await api.protokollEinstellungenSpeichern({
      ...einst.value, ausnahmeIps: ausnahmen.value.split(/[\s,;]+/).map((x) => x.trim()).filter(Boolean),
    });
    ausnahmen.value = einst.value.ausnahmeIps.join('\n');
    einstMeldung.value = 'Gespeichert.';
  } catch (e) {
    einstFehler.value = (e as Error).message;
  }
}

onMounted(() => {
  void sperrenLaden();
  if (reiter.value === 'anmeldeschutz') void einstellungenLaden();
});
</script>

<template>
  <div class="container wide">
    <h1>Sicherheit<SeitenKnoepfe /></h1>
    <nav class="tabs">
      <button type="button" :class="{ aktiv: reiter === 'sperren' }" @click="reiter = 'sperren'">
        Sperren<span v-if="sperren?.length" class="zahl">{{ sperren.length }}</span>
      </button>
      <button v-if="darfEinstellen" type="button" :class="{ aktiv: reiter === 'anmeldeschutz' }" @click="reiter = 'anmeldeschutz'">Anmeldeschutz</button>
    </nav>

    <template v-if="reiter === 'sperren'">
      <p class="muted">
        Vorübergehende Sperren nach Fehlversuchen bei der Anmeldung. Abgelaufene Sperren verschwinden von selbst.
        Jede Sperre und jedes Aufheben steht im Protokoll; bei jeder neuen Sperre geht ein Hinweis in den Chat-Kanal „Sicherheit“.
      </p>
      <div v-if="sperrenFehler" class="alert error">{{ sperrenFehler }}</div>
      <p v-if="!sperren" class="muted">Lade …</p>
      <p v-else-if="!sperren.length" class="alert ok">Zurzeit ist nichts gesperrt.</p>
      <div v-else class="table-wrap">
        <table>
          <thead><tr><th>Art</th><th>Konto / IP</th><th>Grund</th><th>seit</th><th>bis</th><th></th></tr></thead>
          <tbody>
            <tr v-for="s in sperren" :key="s.id">
              <td>{{ s.art === 'Ip' ? 'IP-Adresse' : 'Konto' }}</td>
              <td><strong>{{ s.bezeichnung }}</strong></td>
              <td>{{ s.grund }}</td>
              <td class="nowrap">{{ fmtZeitstempel(s.erstellt) }}</td>
              <td class="nowrap">{{ fmtZeitstempel(s.bis) }}</td>
              <td><button v-if="auth.hat('system.benutzer')" type="button" class="btn secondary small" @click="aufheben(s)">Aufheben</button></td>
            </tr>
          </tbody>
        </table>
      </div>
      <p v-if="auth.hat('system.protokoll')" class="small" style="margin-top: .8rem">
        <RouterLink :to="{ path: '/verwaltung/protokoll', query: { art: 'Sicherheit', zeitraum: '30' } }">Sperren der letzten 30 Tage im Protokoll</RouterLink>
      </p>
    </template>

    <template v-else>
      <div v-if="einstFehler" class="alert error">{{ einstFehler }}</div>
      <div v-if="einstMeldung" class="alert ok">{{ einstMeldung }}</div>
      <p v-if="!einst" class="muted">Lade …</p>
      <form v-else class="einst" @submit.prevent="einstellungenSpeichern">
        <fieldset class="card">
          <legend>Anmeldeschutz</legend>
          <div class="einst-raster">
            <label>Falsche Kennwörter bis zur Kontosperre<input v-model.number="einst.schwelleKennwort" type="number" min="2" max="50" /></label>
            <label>Unbekannte Benutzernamen bis zur IP-Sperre<input v-model.number="einst.schwelleBenutzer" type="number" min="2" max="50" /></label>
            <label>Zeitfenster für die Zählung (Minuten)<input v-model.number="einst.fensterMinuten" type="number" min="5" max="1440" /></label>
            <label>Dauer der Kontosperre (Minuten)<input v-model.number="einst.sperreKontoMinuten" type="number" min="1" max="1440" /></label>
            <label>Dauer der IP-Sperre (Minuten)<input v-model.number="einst.sperreIpMinuten" type="number" min="1" max="1440" /></label>
          </div>
          <label for="s-ausnahmen" style="margin-top: .6rem">Ausnahme-IPs (nie sperren, z. B. Vereinsheim) – eine je Zeile</label>
          <textarea id="s-ausnahmen" v-model="ausnahmen" rows="3"></textarea>
          <label class="check" style="margin-top: .6rem"><input v-model="einst.hinweisChat" type="checkbox" /> Bei jeder Sperre Hinweis an die Benutzer-Admins im Chat-Kanal „Sicherheit“ (und per Mail je nach deren Chat-Einstellung)</label>
        </fieldset>
        <button type="submit" class="btn">Speichern</button>
      </form>
    </template>
  </div>
</template>

<style scoped>
.nowrap { white-space: nowrap; }
.einst fieldset { border: 1px solid var(--line); margin-bottom: 1rem; }
.einst legend { font-weight: 700; padding: 0 .3rem; }
.einst-raster { display: grid; grid-template-columns: repeat(auto-fill, minmax(240px, 1fr)); gap: .6rem 1rem; }
.einst-raster label { display: flex; flex-direction: column; font-size: .9rem; gap: .2rem; }
.einst textarea { width: 100%; max-width: 30rem; }
</style>
