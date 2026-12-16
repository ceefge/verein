<script setup lang="ts">
import { computed, ref } from 'vue';
import { offlineStand, online } from '@/offline/netz';
import { sendetGerade, senden, verwerfen, vorgemerkt } from '@/offline/warteschlange';
import { fmtZeitstempel } from '@/format';

/**
 * Leiste unter dem Kopf: ohne Netz bzw. mit Daten aus dem Speicher des Geräts der Hinweis „Offline – Stand von …“;
 * dazu die Einträge, die auf dem Gerät auf die Verbindung warten (Logbuch, An Bord), mit „Jetzt senden“ und – bei vom
 * Server abgelehnten – der Meldung und „Verwerfen“.
 */
const offen = ref(false);
const wartend = computed(() => vorgemerkt.value.filter((e) => !e.fehler).length);
const abgelehnt = computed(() => vorgemerkt.value.filter((e) => e.fehler).length);
const zeigen = computed(() => !online.value || offlineStand.value !== null || vorgemerkt.value.length > 0);

async function wegwerfen(id: string, titel: string) {
  if (window.confirm(`„${titel}“ verwerfen? Der Eintrag ist dann verloren.`)) await verwerfen(id);
}
</script>

<template>
  <div v-if="zeigen" class="offline-leiste small" role="status">
    <div class="container row">
      <span v-if="!online || offlineStand !== null">
        <strong>Offline</strong>
        <template v-if="offlineStand"> – du siehst den gespeicherten Stand vom {{ fmtZeitstempel(offlineStand) }}.</template>
        <template v-else> – angezeigt wird, was zuletzt geladen wurde.</template>
      </span>
      <span v-if="wartend">⏳ {{ wartend }} {{ wartend === 1 ? 'Eintrag wartet' : 'Einträge warten' }} auf die Verbindung</span>
      <span v-if="abgelehnt" class="abgelehnt">⚠ {{ abgelehnt }} nicht angenommen</span>
      <span class="spacer"></span>
      <button v-if="vorgemerkt.length" type="button" class="link small" :aria-expanded="offen" @click="offen = !offen">{{ offen ? 'zuklappen' : 'anzeigen' }}</button>
      <button v-if="wartend" type="button" class="btn small secondary" :disabled="sendetGerade" @click="senden()">{{ sendetGerade ? 'Sende …' : 'Jetzt senden' }}</button>
    </div>
    <ul v-if="offen && vorgemerkt.length" class="container liste">
      <li v-for="e in vorgemerkt" :key="e.id" class="row">
        <span>{{ e.titel }} <span class="muted">· {{ fmtZeitstempel(e.erstellt) }}</span></span>
        <span v-if="e.fehler" class="abgelehnt">– {{ e.fehler }}</span>
        <span class="spacer"></span>
        <button type="button" class="link small" @click="wegwerfen(e.id, e.titel)">verwerfen</button>
      </li>
    </ul>
  </div>
</template>

<style scoped>
.offline-leiste { background: var(--warn-bg); border-bottom: 1px solid var(--line); padding: .35rem 0; }
.offline-leiste .container { padding-top: 0; padding-bottom: 0; }
.offline-leiste .row { gap: .6rem; align-items: center; flex-wrap: wrap; }
.offline-leiste .liste { margin: .3rem auto 0; padding-left: 1rem; }
.abgelehnt { color: var(--bad); }
</style>
