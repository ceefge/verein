<script setup lang="ts">
import { onMounted, ref } from 'vue';
import { useRoute } from 'vue-router';
import { api } from '@/api/client';
import type { TerminAntwortInfo } from '@/api/types';
import { fmtZeitraum } from '@/format';
import { useAuthStore } from '@/stores/auth';

/**
 * Zu- oder Absage per persönlichem Link aus der Termin-Mail – ohne Anmeldung. Der Link aus der Mail führt die
 * gewählte Antwort direkt aus; danach lässt sie sich hier noch umentscheiden.
 */
const route = useRoute();
const auth = useAuthStore();
const token = String(route.query.t ?? '');
const info = ref<TerminAntwortInfo | null>(null);
const fehler = ref('');
const meldung = ref('');
const laeuft = ref(false);

async function laden() {
  info.value = await api.terminAntwortInfo(token);
}

async function antworten(zusage: boolean) {
  fehler.value = '';
  laeuft.value = true;
  try {
    const r = await api.terminAntworten(token, zusage);
    meldung.value = !zusage ? 'Du hast abgesagt. Danke für die Rückmeldung!'
      : r.status === 'Warteliste' ? 'Der Termin ist voll – du stehst auf der Warteliste und rückst automatisch nach.'
        : 'Danke! Deine Zusage ist eingetragen.';
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

onMounted(async () => {
  try {
    await laden();
  } catch {
    fehler.value = 'Der Link ist ungültig oder abgelaufen.';
    return;
  }
  const a = route.query.a;
  const i = info.value;
  if (i && i.anmeldungMoeglich && !i.abgesagt && !i.vorbei && (a === 'ja' || a === 'nein')) {
    if ((a === 'ja') !== (i.status !== null)) await antworten(a === 'ja');
    else meldung.value = a === 'ja' ? 'Du bist bereits angemeldet.' : 'Du bist nicht angemeldet.';
  }
});
</script>

<template>
  <div class="container" style="max-width: 36rem">
    <h1>Termin</h1>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>
    <div v-if="info" class="card">
      <h2 style="margin-top: 0">{{ info.titel }}</h2>
      <p>{{ fmtZeitraum(info.beginn, info.ende, info.ganztags) }}<template v-if="info.ort"><br />{{ info.ort }}</template></p>
      <p class="small muted">Antwort für {{ info.name }}</p>
      <p v-if="info.abgesagt" class="tag bad">Der Termin ist abgesagt.</p>
      <p v-else-if="info.vorbei" class="muted">Der Termin ist vorbei.</p>
      <template v-else-if="info.anmeldungMoeglich">
        <p>
          Dein Stand:
          <strong v-if="info.status === 'Angemeldet'">zugesagt</strong>
          <strong v-else-if="info.status === 'Warteliste'">auf der Warteliste</strong>
          <strong v-else>nicht angemeldet</strong>
        </p>
        <div class="row">
          <button v-if="!info.status" class="btn" type="button" :disabled="laeuft" @click="antworten(true)">Zusagen</button>
          <button v-if="info.status" class="btn secondary" type="button" :disabled="laeuft" @click="antworten(false)">Absagen</button>
        </div>
      </template>
      <p class="small" style="margin-top: 1rem">
        <RouterLink :to="auth.isLoggedIn ? `/termine/${info.terminId}` : { name: 'login', query: { weiter: `/termine/${info.terminId}` } }">Termin in der Vereinsverwaltung öffnen</RouterLink>
      </p>
    </div>
  </div>
</template>
