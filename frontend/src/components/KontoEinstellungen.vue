<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue';
import { api } from '@/api/client';
import type { ChatMailModus } from '@/api/types';
import { useAuthStore } from '@/stores/auth';

/** Profil: Benachrichtigung bei ungelesenen Chat-Nachrichten per Mail. */
const auth = useAuthStore();
const f = reactive({ chatMail: 'Keine' as ChatMailModus, chatMailUhrzeit: '18:00' });
const email = ref('');
const fehler = ref('');
const meldung = ref('');

onMounted(async () => {
  try {
    const e = await api.einstellungen();
    Object.assign(f, { chatMail: e.chatMail, chatMailUhrzeit: e.chatMailUhrzeit });
    email.value = e.email;
  } catch (e) {
    fehler.value = (e as Error).message;
  }
});

async function speichern() {
  fehler.value = '';
  meldung.value = '';
  try {
    await api.einstellungenSpeichern(f);
    meldung.value = 'Gespeichert.';
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}
</script>

<template>
  <form class="card" @submit.prevent="speichern">
    <h2 style="margin-top: 0">Benachrichtigungen</h2>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>
    <template v-if="auth.modulAktiv('chat')">
      <p class="small muted" style="margin-top: 0">Mail an <strong>{{ email }}</strong>, wenn im Chat Nachrichten an dich ungelesen bleiben.</p>
      <div class="optionen">
        <label class="check"><input v-model="f.chatMail" type="radio" value="Keine" /> <span><strong>Keine</strong> – nur in der App</span></label>
        <label class="check"><input v-model="f.chatMail" type="radio" value="Sofort" /> <span><strong>Sofort</strong> – wenige Minuten nach einer neuen Nachricht, mehrere gebündelt</span></label>
        <label class="check">
          <input v-model="f.chatMail" type="radio" value="Taeglich" />
          <span><strong>Einmal täglich</strong> – Zusammenfassung um
            <input v-model="f.chatMailUhrzeit" type="time" step="900" :disabled="f.chatMail !== 'Taeglich'" style="width: 7rem; display: inline-block" /> Uhr</span>
        </label>
      </div>
      <p class="small muted">Was du inzwischen gelesen hast, kommt nicht mehr per Mail. Jede Nachricht wird höchstens einmal gemeldet.</p>
      <button class="btn" type="submit">Speichern</button>
    </template>
    <p v-else class="muted">Der Chat ist nicht aktiv.</p>
  </form>
</template>
