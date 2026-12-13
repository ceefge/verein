<script setup lang="ts">
import { nextTick, onMounted, ref } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { useAuthStore } from '@/stores/auth';
import { api } from '@/api/client';
import { merkenAnbieten } from '@/installieren';

const auth = useAuthStore();
const router = useRouter();
const route = useRoute();
const q = (n: string) => (typeof route.query[n] === 'string' ? (route.query[n] as string) : '');
// Link aus Zugangsdaten bzw. QR-Code: E-Mail vorbelegt (änderbar), dann gleich ins Kennwortfeld.
const email = ref(q('email'));
const password = ref('');
const fehler = ref('');
const laeuft = ref(false);
const pwFeld = ref<HTMLInputElement | null>(null);
const neuGesetzt = q('neu') === '1';

// „Kennwort vergessen?“
const vergessen = ref(q('vergessen') === '1');
const vergessenEmail = ref(email.value);
const vergessenMeldung = ref('');
const vergessenFehler = ref('');

onMounted(async () => {
  await nextTick();
  if (email.value && !vergessen.value) pwFeld.value?.focus();
});

function vergessenOeffnen() {
  vergessen.value = true;
  vergessenEmail.value = email.value;
  vergessenMeldung.value = '';
  vergessenFehler.value = '';
}

async function vergessenSenden() {
  vergessenFehler.value = '';
  laeuft.value = true;
  try {
    vergessenMeldung.value = (await api.kennwortVergessen(vergessenEmail.value)).meldung;
  } catch (e) {
    vergessenFehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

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
    if (neuGesetzt && auth.konto) merkenAnbieten(auth.konto.id);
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
      <form v-if="vergessen" class="card" @submit.prevent="vergessenSenden">
        <h1>Kennwort vergessen</h1>
        <p class="small">Gib die E-Mail-Adresse deines Zugangs ein. Du bekommst einen Link, mit dem du ein neues Kennwort festlegst.</p>
        <div class="field">
          <label for="v-email">E-Mail-Adresse</label>
          <input id="v-email" v-model="vergessenEmail" type="email" autocomplete="username" required :disabled="!!vergessenMeldung" />
        </div>
        <div v-if="vergessenMeldung" class="alert ok">{{ vergessenMeldung }} Schau auch im Spam-Ordner nach.</div>
        <div v-if="vergessenFehler" class="alert error">{{ vergessenFehler }}</div>
        <div class="row">
          <button v-if="!vergessenMeldung" class="btn" type="submit" :disabled="laeuft">Link anfordern</button>
          <button class="link" type="button" @click="vergessen = false">Zurück zur Anmeldung</button>
        </div>
      </form>
      <form v-else class="card" @submit.prevent="anmelden">
        <h1>Anmelden</h1>
        <div v-if="neuGesetzt" class="alert ok">Dein neues Kennwort ist gespeichert. Melde dich jetzt damit an.</div>
        <div class="field">
          <label for="email">E-Mail-Adresse</label>
          <input id="email" v-model="email" type="email" autocomplete="username" required />
        </div>
        <div class="field">
          <label for="pw">Kennwort</label>
          <input id="pw" ref="pwFeld" v-model="password" type="password" autocomplete="current-password" required />
          <button class="link small" type="button" style="align-self: flex-start" @click="vergessenOeffnen">Kennwort vergessen?</button>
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
