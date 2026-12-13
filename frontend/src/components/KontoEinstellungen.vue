<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue';
import { api } from '@/api/client';
import type { ChatMailModus, TidenRevier } from '@/api/types';
import { useAuthStore } from '@/stores/auth';
import { fmtDatum } from '@/format';

/**
 * Profil: Startseite (Hoch- und Niedrigwasser eines Hafens, Wetterwarnungen) und Mail-Benachrichtigungen – ungelesene
 * Chat-Nachrichten und neue Termine (mit Zu-/Absage per Link).
 */
const auth = useAuthStore();
const f = reactive({
  chatMail: 'Keine' as ChatMailModus, chatMailUhrzeit: '16:00', termineMail: false,
  tidenStart: true, tidenHafen: 'bremen_weserwehr', tidenWarnungen: true, logbuchPrivat: true,
});
const reviere = ref<TidenRevier[]>([]);
const email = ref('');
const datenschutzGelesenAm = ref<string | null>(null);
const fehler = ref('');
const meldung = ref('');

onMounted(async () => {
  try {
    const e = await api.einstellungen();
    Object.assign(f, {
      chatMail: e.chatMail, chatMailUhrzeit: e.chatMailUhrzeit, termineMail: e.termineMail,
      tidenStart: e.tidenStart, tidenHafen: e.tidenHafen, tidenWarnungen: e.tidenWarnungen, logbuchPrivat: e.logbuchPrivat,
    });
    email.value = e.email;
    datenschutzGelesenAm.value = e.datenschutzGelesenAm ?? null;
    if (auth.modulAktiv('tiden')) reviere.value = await api.tidenReviere();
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
    <h2 style="margin-top: 0">Einstellungen</h2>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>

    <template v-if="auth.modulAktiv('tiden')">
      <h3>Startseite: Tiden</h3>
      <label class="check">
        <input v-model="f.tidenStart" type="checkbox" />
        <span><strong>Nächste Hoch- und Niedrigwasser</strong> ganz oben auf der Startseite zeigen</span>
      </label>
      <div class="field hafen-wahl">
        <label for="tiden-hafen">Hafen</label>
        <select id="tiden-hafen" v-model="f.tidenHafen" :disabled="!f.tidenStart">
          <optgroup v-for="r in reviere" :key="r.name" :label="r.name">
            <option v-for="h in r.haefen" :key="h.id" :value="h.id">{{ h.name }}</option>
          </optgroup>
        </select>
      </div>
      <label class="check">
        <input v-model="f.tidenWarnungen" type="checkbox" :disabled="!f.tidenStart" />
        <span><strong>Wetterwarnungen dazu</strong> – amtliche Warnungen des Deutschen Wetterdienstes für den Ort des Hafens und die
          Seewetterwarnungen für das zugehörige Küstengebiet (z. B. Starkwind, Sturm, Gewitter, Glätte)</span>
      </label>
    </template>

    <template v-if="auth.modulAktiv('boote')">
      <h3>Boote: Logbuch</h3>
      <label class="check">
        <input v-model="f.logbuchPrivat" type="checkbox" />
        <span><strong>Neue Logbucheinträge zunächst privat</strong> – nur du siehst sie. Jeden Eintrag kannst du einzeln öffentlich machen;
          dann sehen ihn alle, die das Boot sehen, und er erscheint im Chat unter „Logbuch [L]“.</span>
      </label>
    </template>

    <h3>Benachrichtigungen per E-Mail</h3>
    <p class="small muted" style="margin-top: 0">Mails gehen an <strong>{{ email }}</strong>.</p>

    <template v-if="auth.modulAktiv('chat')">
      <h4>Chat</h4>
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
      <h4>Termine</h4>
      <label class="check">
        <input v-model="f.termineMail" type="checkbox" />
        <span><strong>Neue Termine per E-Mail</strong> – mit Kalenderdatei zum Übernehmen in deinen Kalender. Bei Terminen mit Anmeldung
          enthält die Mail die Links „Zusagen“ und „Absagen“: ein Klick trägt dich ein, ohne Anmeldung in der App. Absagen und Verlegungen kommen ebenfalls per Mail.</span>
      </label>
    </template>

    <h3>Anmeldung</h3>
    <p class="small" style="margin-top: 0"><RouterLink to="/kennwort-festlegen">Kennwort ändern</RouterLink></p>

    <h3>Datenschutz</h3>
    <p class="small" style="margin-top: 0">
      <template v-if="datenschutzGelesenAm">Datenschutzerklärung zur Kenntnis genommen am {{ fmtDatum(datenschutzGelesenAm) }}.</template>
      <RouterLink to="/datenschutz">Datenschutzerklärung lesen</RouterLink>
    </p>

    <button class="btn" type="submit" style="margin-top: 1rem">Speichern</button>
  </form>
</template>

<style scoped>
.hafen-wahl { max-width: 22rem; margin: .5rem 0 .6rem 1.6rem; }
h4 { margin: .8rem 0 .3rem; }
</style>
