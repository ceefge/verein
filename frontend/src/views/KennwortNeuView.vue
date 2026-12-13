<script setup lang="ts">
import { ref } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { api, ApiError } from '@/api/client';

/** Link aus der Mail „Kennwort vergessen“: neues Kennwort festlegen (Token einmalig, 60 Minuten gültig). */
const route = useRoute();
const router = useRouter();
const token = typeof route.query.token === 'string' ? route.query.token : '';
const neu = ref('');
const wiederholung = ref('');
const fehler = ref('');
const ungueltig = ref(!token);
const laeuft = ref(false);

async function speichern() {
  fehler.value = '';
  if (neu.value !== wiederholung.value) {
    fehler.value = 'Die beiden Kennwörter stimmen nicht überein.';
    return;
  }
  laeuft.value = true;
  try {
    const r = await api.kennwortNeu(token, neu.value);
    await router.replace({ name: 'login', query: { email: r.email, neu: '1' } });
  } catch (e) {
    if (e instanceof ApiError && e.daten?.code === 'token-ungueltig') ungueltig.value = true;
    else fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}
</script>

<template>
  <div class="container">
    <div class="narrow">
      <div v-if="ungueltig" class="card">
        <h1>Link ungültig</h1>
        <p>Der Link ist abgelaufen oder wurde schon benutzt. Links zum Zurücksetzen gelten 60 Minuten und nur einmal.</p>
        <RouterLink class="btn" :to="{ name: 'login', query: { vergessen: '1' } }">Neuen Link anfordern</RouterLink>
      </div>
      <form v-else class="card" @submit.prevent="speichern">
        <h1>Neues Kennwort festlegen</h1>
        <div class="field">
          <label for="kn-neu">Neues Kennwort</label>
          <input id="kn-neu" v-model="neu" type="password" autocomplete="new-password" minlength="10" maxlength="200" required />
          <span class="small muted">Mindestens 10 Zeichen, nicht deine E-Mail-Adresse.</span>
        </div>
        <div class="field">
          <label for="kn-wdh">Neues Kennwort wiederholen</label>
          <input id="kn-wdh" v-model="wiederholung" type="password" autocomplete="new-password" required />
        </div>
        <div v-if="fehler" class="alert error">{{ fehler }}</div>
        <button class="btn" type="submit" :disabled="laeuft">Kennwort speichern</button>
        <p class="small muted" style="margin: .8rem 0 0">Danach meldest du dich mit dem neuen Kennwort an; alle bisherigen Sitzungen werden beendet.</p>
      </form>
    </div>
  </div>
</template>
