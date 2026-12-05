<script setup lang="ts">
import { computed, onMounted, ref } from 'vue';
import { api } from '@/api/client';
import type { TerminListe } from '@/api/types';
import { fmtRelativ, fmtZeitraum, kategorieFarbe } from '@/format';
import { useAuthStore } from '@/stores/auth';
import { useChatStore } from '@/stores/chat';

const auth = useAuthStore();
const chat = useChatStore();
const termine = ref<TerminListe[]>([]);
const fehler = ref('');

const meine = computed(() => termine.value.filter((t) => t.meinStatus));
const naechste = computed(() => termine.value.filter((t) => !t.abgesagt).slice(0, 8));
const ungeleseneKanaele = computed(() => chat.kanaele.filter((k) => k.ungelesen > 0));

onMounted(async () => {
  if (!auth.modulAktiv('events')) return;
  try {
    const von = new Date();
    termine.value = await api.termine(von, new Date(von.getTime() + 60 * 86400_000));
  } catch (e) {
    fehler.value = (e as Error).message;
  }
});
</script>

<template>
  <div class="container">
    <h1>Moin, {{ auth.konto?.name.split(' ')[0] }}!</h1>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div class="grid">
      <section v-if="auth.modulAktiv('events')" class="card">
        <h2 style="margin-top: 0">Meine Anmeldungen</h2>
        <p v-if="meine.length === 0" class="muted">Du bist zu keinem kommenden Termin angemeldet.</p>
        <ul class="liste">
          <li v-for="t in meine" :key="t.id">
            <RouterLink :to="`/termine/${t.id}`">{{ t.titel }}</RouterLink>
            <span v-if="t.meinStatus === 'Warteliste'" class="tag warn" style="margin-left: .4rem">Warteliste</span>
            <div class="small muted">{{ fmtZeitraum(t.beginn, t.ende, t.ganztags) }}</div>
          </li>
        </ul>
      </section>
      <section v-if="auth.modulAktiv('events')" class="card">
        <h2 style="margin-top: 0">Nächste Termine</h2>
        <ul class="liste">
          <li v-for="t in naechste" :key="t.id">
            <span class="dot" :style="{ background: kategorieFarbe(t.kategorie) }"></span>
            <RouterLink :to="`/termine/${t.id}`">{{ t.titel }}</RouterLink>
            <div class="small muted">{{ fmtZeitraum(t.beginn, t.ende, t.ganztags) }}<template v-if="t.ort"> · {{ t.ort }}</template></div>
          </li>
        </ul>
        <RouterLink to="/termine" class="small">Zum Kalender →</RouterLink>
      </section>
      <section v-if="auth.modulAktiv('chat')" class="card">
        <h2 style="margin-top: 0">Chat</h2>
        <p v-if="ungeleseneKanaele.length === 0" class="muted">Keine ungelesenen Nachrichten.</p>
        <ul class="liste">
          <li v-for="k in ungeleseneKanaele" :key="k.id">
            <RouterLink :to="`/chat/${k.id}`">{{ k.name }}</RouterLink> <span class="badge">{{ k.ungelesen }}</span>
            <div class="small muted">
              <template v-if="k.letzteZeit">{{ fmtRelativ(k.letzteZeit) }} · </template>{{ k.letzterAutor }}: {{ k.letzteNachricht }}
            </div>
          </li>
        </ul>
        <RouterLink to="/chat" class="small">Zum Chat →</RouterLink>
      </section>
    </div>
  </div>
</template>
