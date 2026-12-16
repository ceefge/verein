<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { useAuthStore } from '@/stores/auth';
import { useChatStore } from '@/stores/chat';
import { useVerwaltung } from '@/verwaltung';
import { api } from '@/api/client';
import DatenschutzHinweis from '@/components/DatenschutzHinweis.vue';
import KiAssistent from '@/components/KiAssistent.vue';
import OfflineHinweis from '@/components/OfflineHinweis.vue';

const auth = useAuthStore();
const chat = useChatStore();
const router = useRouter();
const basis = import.meta.env.BASE_URL;
const route = useRoute();
const verwaltung = useVerwaltung();
const menueOffen = ref(false);
// Handy: Navigation hinter dem Menü-Knopf.
const navOffen = ref(false);
const menue = ref<HTMLElement | null>(null);

watch(() => route.fullPath, () => { menueOffen.value = false; navOffen.value = false; });
function draussen(e: MouseEvent) {
  if (menue.value && !menue.value.contains(e.target as Node)) menueOffen.value = false;
}
onMounted(() => document.addEventListener('click', draussen));
onBeforeUnmount(() => document.removeEventListener('click', draussen));

const chatAktiv = computed(() => auth.modulAktiv('chat'));

// Trainingsplattform: Menüpunkt nur, wenn der Absprung eingerichtet ist; öffnet sie angemeldet in einem neuen Tab.
const trainingAktiv = ref(false);
watch(() => auth.konto?.id, async (id) => {
  trainingAktiv.value = id ? (await api.trainingStatus().catch(() => ({ aktiv: false }))).aktiv : false;
}, { immediate: true });
const trainingFehler = ref('');
async function zurTrainingsplattform() {
  trainingFehler.value = '';
  // Fenster sofort öffnen (sonst blockiert der Browser das Popup nach dem await), dann die Adresse mit Token setzen.
  const fenster = window.open('', '_blank');
  try {
    const { url } = await api.trainingAbsprung();
    if (fenster) {
      fenster.opener = null;
      fenster.location.href = url;
    } else {
      window.location.href = url;
    }
  } catch (e) {
    fenster?.close();
    trainingFehler.value = (e as Error).message;
  }
}

// Chat-Verbindung, sobald angemeldet und das Modul aktiv ist.
watch(
  () => [auth.konto?.id, chatAktiv.value] as const,
  async ([kontoId, aktiv]) => {
    if (kontoId && aktiv) {
      await chat.ladeKanaele().catch(() => {});
      await chat.verbinden(kontoId);
    } else {
      await chat.trennen();
    }
  },
  { immediate: true },
);

async function abmelden() {
  await chat.trennen();
  await auth.logout();
  await router.push({ name: 'login' });
}
</script>

<template>
  <header class="topbar">
    <div class="topbar-inner">
      <RouterLink to="/" class="brand">
        <img :src="`${basis}brand/svw-stander.png`" alt="" width="58" height="44" class="brand-logo" />
        <span class="brand-text">
          <span class="brand-name">Vereinsverwaltung</span>
          <span class="brand-sub">Segelverein »Weser« e.V. · PoC</span>
        </span>
      </RouterLink>
      <button v-if="auth.isLoggedIn" type="button" class="nav-toggle" :aria-expanded="navOffen" aria-label="Menü" @click="navOffen = !navOffen">
        {{ navOffen ? '✕' : '☰' }}<span v-if="!navOffen && chatAktiv && chat.ungelesen > 0" class="badge">{{ chat.ungelesen > 99 ? '99+' : chat.ungelesen }}</span>
      </button>
      <nav v-if="auth.isLoggedIn" class="nav" :class="{ offen: navOffen }">
        <RouterLink to="/" class="start">Übersicht</RouterLink>
        <RouterLink v-if="auth.modulAktiv('events')" to="/termine">Termine</RouterLink>
        <RouterLink v-if="chatAktiv" to="/chat" class="nav-chat">
          Chat<span v-if="chat.ungelesen > 0" class="badge">{{ chat.ungelesen > 99 ? '99+' : chat.ungelesen }}</span>
        </RouterLink>
        <RouterLink v-if="auth.hat('mitglieder.lesen')" to="/mitglieder">Mitglieder</RouterLink>
        <RouterLink v-if="auth.modulAktiv('boote')" to="/boote">Boote</RouterLink>
        <RouterLink v-if="auth.modulAktiv('hafen') && auth.hat('hafen.lesen')" to="/hafen">Hafen &amp; Halle</RouterLink>
        <RouterLink v-if="auth.modulAktiv('schluessel') && auth.hat('schluessel.lesen')" to="/schluessel">Schlüssel</RouterLink>
        <RouterLink v-if="auth.modulAktiv('tiden')" to="/tiden">Tiden &amp; Wetter</RouterLink>
        <RouterLink v-if="auth.modulAktiv('tiden')" to="/karte">Karte</RouterLink>
        <RouterLink v-if="auth.modulAktiv('arbeitsstunden')" to="/arbeitsstunden">Arbeitsstunden</RouterLink>
        <RouterLink v-if="auth.modulAktiv('beitraege') && auth.hat('beitraege.lesen')" to="/beitraege">Beiträge</RouterLink>
        <RouterLink v-if="auth.modulAktiv('kassenbuch') && auth.hat('kassenbuch.lesen')" to="/kassenbuch">Kassenbuch</RouterLink>
        <button v-if="trainingAktiv" type="button" class="link nav-extern" title="Trainingsplattform in neuem Tab öffnen, ohne erneute Anmeldung"
          @click="zurTrainingsplattform">Trainingsplattform ↗</button>
        <div v-if="verwaltung.length" ref="menue" class="nav-menue" :class="{ aktiv: route.path.startsWith('/verwaltung') }">
          <button type="button" class="link" :aria-expanded="menueOffen" @click="menueOffen = !menueOffen">Verwaltung ▾</button>
          <div v-if="menueOffen" class="nav-dropdown">
            <RouterLink v-for="e in verwaltung" :key="e.pfad" :to="e.pfad">{{ e.titel }}</RouterLink>
          </div>
        </div>
        <RouterLink to="/hilfe" title="Hilfe zu allen Menüpunkten">Hilfe</RouterLink>
        <RouterLink to="/profil" class="nav-user" :title="auth.konto?.email">{{ auth.konto?.name }}</RouterLink>
        <button class="link" type="button" @click="abmelden">Abmelden</button>
      </nav>
    </div>
  </header>
  <OfflineHinweis v-if="auth.isLoggedIn" />
  <main>
    <div v-if="trainingFehler" class="container"><div class="alert error">{{ trainingFehler }}</div></div>
    <RouterView />
  </main>
  <KiAssistent v-if="auth.isLoggedIn && auth.hat('ki.nutzen')" :key="auth.konto?.id" />
  <DatenschutzHinweis v-if="auth.konto?.datenschutzOffen && route.name !== 'datenschutz' && route.name !== 'impressum'" />
  <footer class="fuss small">
    <RouterLink to="/impressum">Impressum</RouterLink>
    <RouterLink to="/datenschutz">Datenschutz</RouterLink>
    <RouterLink to="/nutzungsbedingungen">Nutzungsbedingungen</RouterLink>
  </footer>
</template>
