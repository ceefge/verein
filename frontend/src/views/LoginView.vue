<script setup lang="ts">
import { ref } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { useAuthStore } from '@/stores/auth';

const auth = useAuthStore();
const router = useRouter();
const route = useRoute();
const email = ref('');
const password = ref('');
const fehler = ref('');
const laeuft = ref(false);

const demo = [
  { email: 'admin@verein.local', rolle: 'Admin – alles, auch Module' },
  { email: 'vorstand@verein.local', rolle: 'Vorstand – Mitglieder, Gruppen, Termine, Historie, Stunden bestätigen' },
  { email: 'hafenwart@verein.local', rolle: 'Hafenwart – Liegeplätze, Boote, Warteliste' },
  { email: 'kasse@verein.local', rolle: 'Kassenwart – Beiträge, Zahlungen, Beitragslauf' },
  { email: 'trainer@verein.local', rolle: 'Trainingsleiter – Termine bearbeiten, Mitglieder lesen' },
  { email: 'geschaeftsstelle@verein.local', rolle: 'Geschäftsstelle – Stundenzettel zentral eingeben, Mitglieder lesen' },
  { email: 'mitglied@verein.local', rolle: 'Mitglied – Kalender, Chat, eigenes Profil, Stunden erfassen' },
];

async function anmelden() {
  fehler.value = '';
  laeuft.value = true;
  try {
    await auth.login(email.value, password.value);
    await router.replace(typeof route.query.weiter === 'string' ? route.query.weiter : '/');
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

function waehle(adresse: string) {
  email.value = adresse;
  password.value = 'Demo-Verein-2026';
}
</script>

<template>
  <div class="container">
    <div class="narrow">
      <form class="card" @submit.prevent="anmelden">
        <h1>Anmelden</h1>
        <div class="field">
          <label for="email">E-Mail-Adresse</label>
          <input id="email" v-model="email" type="email" autocomplete="username" required />
        </div>
        <div class="field">
          <label for="pw">Kennwort</label>
          <input id="pw" v-model="password" type="password" autocomplete="current-password" required />
        </div>
        <div v-if="fehler" class="alert error">{{ fehler }}</div>
        <button class="btn" type="submit" :disabled="laeuft">Anmelden</button>
        <p class="small muted" style="margin: .8rem 0 0">
          Anmeldungen und Fehlversuche werden mit IP-Adresse protokolliert; nach mehreren Fehlversuchen wird vorübergehend gesperrt.
          <RouterLink to="/datenschutz">Datenschutzerklärung</RouterLink> · <RouterLink to="/impressum">Impressum</RouterLink>
        </p>
      </form>
      <div class="card">
        <h2 style="margin-top: 0">Demo-Konten (PoC)</h2>
        <p class="small muted">Kennwort für alle: <code>Demo-Verein-2026</code>. Klick übernimmt die Daten.</p>
        <ul class="liste small">
          <li v-for="d in demo" :key="d.email">
            <button class="link" type="button" @click="waehle(d.email)">{{ d.email }}</button><br />
            <span class="muted">{{ d.rolle }}</span>
          </li>
        </ul>
      </div>
    </div>
  </div>
</template>
