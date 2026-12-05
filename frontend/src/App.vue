<script setup lang="ts">
import { computed, watch } from 'vue';
import { useRouter } from 'vue-router';
import { useAuthStore } from '@/stores/auth';
import { useChatStore } from '@/stores/chat';

const auth = useAuthStore();
const chat = useChatStore();
const router = useRouter();

const chatAktiv = computed(() => auth.modulAktiv('chat'));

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
        <img src="/brand/svw-stander.png" alt="" width="58" height="44" class="brand-logo" />
        <span class="brand-text">
          <span class="brand-name">Vereinsverwaltung</span>
          <span class="brand-sub">Segelverein »Weser« e.V. · PoC</span>
        </span>
      </RouterLink>
      <nav v-if="auth.isLoggedIn" class="nav">
        <RouterLink to="/">Übersicht</RouterLink>
        <RouterLink v-if="auth.modulAktiv('events')" to="/termine">Termine</RouterLink>
        <RouterLink v-if="chatAktiv" to="/chat" class="nav-chat">
          Chat<span v-if="chat.ungelesen > 0" class="badge">{{ chat.ungelesen > 99 ? '99+' : chat.ungelesen }}</span>
        </RouterLink>
        <RouterLink v-if="auth.hat('mitglieder.lesen')" to="/mitglieder">Mitglieder</RouterLink>
        <RouterLink v-if="auth.hat('mitglieder.lesen')" to="/gruppen">Gruppen</RouterLink>
        <RouterLink v-if="auth.modulAktiv('hafen') && auth.hat('hafen.lesen')" to="/hafen">Hafen</RouterLink>
        <RouterLink v-if="auth.modulAktiv('arbeitsstunden')" to="/arbeitsstunden">Arbeitsstunden</RouterLink>
        <RouterLink v-if="auth.modulAktiv('beitraege') && auth.hat('beitraege.lesen')" to="/beitraege">Beiträge</RouterLink>
        <RouterLink v-if="auth.hat('system.module')" to="/verwaltung/module">Module</RouterLink>
        <RouterLink to="/profil" class="nav-user" :title="auth.konto?.email">{{ auth.konto?.name }}</RouterLink>
        <button class="link" type="button" @click="abmelden">Abmelden</button>
      </nav>
    </div>
  </header>
  <main>
    <RouterView />
  </main>
</template>
