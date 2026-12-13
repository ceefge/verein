<script setup lang="ts">
import { computed, ref } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { api } from '@/api/client';
import { useAuthStore } from '@/stores/auth';
import { merkenAnbieten } from '@/installieren';

/**
 * Eigenes Kennwort festlegen: Pflicht nach der ersten Anmeldung bzw. nach Zurücksetzen durch einen Admin (dann ohne
 * bisheriges Kennwort), sonst freiwillig über Einstellungen (mit bisherigem Kennwort).
 */
const auth = useAuthStore();
const route = useRoute();
const router = useRouter();
const pflicht = computed(() => !!auth.konto?.mussKennwortAendern);
const alt = ref('');
const neu = ref('');
const wiederholung = ref('');
const fehler = ref('');
const meldung = ref('');
const laeuft = ref(false);

async function speichern() {
  fehler.value = '';
  meldung.value = '';
  if (neu.value !== wiederholung.value) {
    fehler.value = 'Die beiden neuen Kennwörter stimmen nicht überein.';
    return;
  }
  laeuft.value = true;
  try {
    await api.kennwortAendern(alt.value, neu.value);
    if (pflicht.value) {
      if (auth.konto) merkenAnbieten(auth.konto.id);
      await auth.kennwortGeaendert();
      await router.replace(typeof route.query.weiter === 'string' && route.query.weiter !== route.path ? route.query.weiter : '/');
      return;
    }
    alt.value = neu.value = wiederholung.value = '';
    meldung.value = 'Dein Kennwort wurde geändert.';
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

async function abmelden() {
  await auth.logout();
  await router.push({ name: 'login' });
}
</script>

<template>
  <div class="container">
    <div class="narrow">
      <form class="card" @submit.prevent="speichern">
        <h1>{{ pflicht ? 'Eigenes Kennwort festlegen' : 'Kennwort ändern' }}</h1>
        <p v-if="pflicht" class="small">Willkommen, {{ auth.konto?.name.split(' ')[0] }}! Das Kennwort, mit dem du dich gerade angemeldet hast,
          galt nur für diese eine Anmeldung. Lege jetzt dein eigenes fest – danach geht es direkt weiter.</p>
        <input type="email" :value="auth.konto?.email" autocomplete="username" hidden readonly />
        <div v-if="!pflicht" class="field">
          <label for="kw-alt">Bisheriges Kennwort</label>
          <input id="kw-alt" v-model="alt" type="password" autocomplete="current-password" required />
        </div>
        <div class="field">
          <label for="kw-neu">Neues Kennwort</label>
          <input id="kw-neu" v-model="neu" type="password" autocomplete="new-password" minlength="10" maxlength="200" required />
          <span class="small muted">Mindestens 10 Zeichen, nicht deine E-Mail-Adresse. Ein Satz aus mehreren Wörtern lässt sich gut merken.</span>
        </div>
        <div class="field">
          <label for="kw-wdh">Neues Kennwort wiederholen</label>
          <input id="kw-wdh" v-model="wiederholung" type="password" autocomplete="new-password" required />
        </div>
        <div v-if="fehler" class="alert error">{{ fehler }}</div>
        <div v-if="meldung" class="alert ok">{{ meldung }}</div>
        <div class="row">
          <button class="btn" type="submit" :disabled="laeuft">Kennwort speichern</button>
          <span class="spacer"></span>
          <button v-if="pflicht" class="link small" type="button" @click="abmelden">Abmelden</button>
        </div>
      </form>
    </div>
  </div>
</template>
