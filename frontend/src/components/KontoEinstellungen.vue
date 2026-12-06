<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue';
import { api } from '@/api/client';
import type { ChatMailModus } from '@/api/types';
import { useAuthStore } from '@/stores/auth';

/** Profil: Mail-Benachrichtigungen – ungelesene Chat-Nachrichten und neue Termine (mit Zu-/Absage per Link). */
const auth = useAuthStore();
const f = reactive({ chatMail: 'Keine' as ChatMailModus, chatMailUhrzeit: '16:00', termineMail: false });
const email = ref('');
const fehler = ref('');
const meldung = ref('');

onMounted(async () => {
  try {
    const e = await api.einstellungen();
    Object.assign(f, { chatMail: e.chatMail, chatMailUhrzeit: e.chatMailUhrzeit, termineMail: e.termineMail });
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
    <h2 style="margin-top: 0">Benachrichtigungen per E-Mail</h2>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>
    <p class="small muted" style="margin-top: 0">Mails gehen an <strong>{{ email }}</strong>.</p>

    <template v-if="auth.modulAktiv('chat')">
      <h3>Chat</h3>
      <p class="small muted" style="margin-top: 0">Mail, wenn im Chat Nachrichten an dich ungelesen bleiben.</p>
      <div class="optionen">
        <label class="check"><input v-model="f.chatMail" type="radio" value="Keine" /> <span><strong>Nie</strong> – nur in der App</span></label>
        <label class="check">
          <input v-model="f.chatMail" type="radio" value="Taeglich" />
          <span><strong>Einmal täglich</strong> – Zusammenfassung um
            <input v-model="f.chatMailUhrzeit" type="time" step="900" :disabled="f.chatMail !== 'Taeglich'" style="width: 7rem; display: inline-block" /> Uhr</span>
        </label>
        <label class="check"><input v-model="f.chatMail" type="radio" value="Sofort" /> <span><strong>Sofort</strong> – bei jeder neuen Nachricht (nach wenigen Minuten, falls noch ungelesen; kurz hintereinander kommende Nachrichten in einer Mail)</span></label>
      </div>
      <p class="small muted">Was du inzwischen gelesen hast, kommt nicht mehr per Mail. Jede Nachricht wird höchstens einmal gemeldet.</p>
    </template>

    <template v-if="auth.modulAktiv('events')">
      <h3>Termine</h3>
      <label class="check">
        <input v-model="f.termineMail" type="checkbox" />
        <span><strong>Neue Termine per E-Mail</strong> – mit Kalenderdatei zum Übernehmen in deinen Kalender. Bei Terminen mit Anmeldung
          enthält die Mail die Links „Zusagen“ und „Absagen“: ein Klick trägt dich ein, ohne Anmeldung in der App. Absagen und Verlegungen kommen ebenfalls per Mail.</span>
      </label>
    </template>

    <button class="btn" type="submit" style="margin-top: 1rem">Speichern</button>
  </form>
</template>
