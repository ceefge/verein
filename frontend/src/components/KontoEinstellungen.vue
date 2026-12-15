<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue';
import { api } from '@/api/client';
import type { Benachrichtigungsweg, ChatMailModus, TidenRevier } from '@/api/types';
import { useAuthStore } from '@/stores/auth';
import { fmtDatum } from '@/format';

/**
 * Profil: Startseite (Hoch- und Niedrigwasser eines Hafens, Wetterwarnungen) und Benachrichtigungen – ungelesene
 * Chat-Nachrichten per Mail und/oder Signal (Nummer per Code bestätigt), neue Termine per Mail (mit Zu-/Absage per Link).
 */
const auth = useAuthStore();
const f = reactive({
  chatMail: 'Keine' as ChatMailModus, chatMailUhrzeit: '16:00', termineMail: false, chatWeg: 'Mail' as Benachrichtigungsweg,
  tidenStart: true, tidenHafen: 'bremen_weserwehr', tidenWarnungen: true, logbuchPrivat: true,
});
const reviere = ref<TidenRevier[]>([]);
const email = ref('');
const datenschutzGelesenAm = ref<string | null>(null);
const fehler = ref('');
const meldung = ref('');

// Signal: Nummer eingeben → Code kommt per Signal → Code eingeben. Erst dann lässt sich Signal als Weg wählen.
const signal = reactive({ verfuegbar: false, nummer: '', bestaetigt: false, eingabe: '', code: '', codeGesendet: false, fehler: '', laeuft: false });

async function laden() {
  const e = await api.einstellungen();
  Object.assign(f, {
    chatMail: e.chatMail, chatMailUhrzeit: e.chatMailUhrzeit, termineMail: e.termineMail, chatWeg: e.chatWeg,
    tidenStart: e.tidenStart, tidenHafen: e.tidenHafen, tidenWarnungen: e.tidenWarnungen, logbuchPrivat: e.logbuchPrivat,
  });
  email.value = e.email;
  datenschutzGelesenAm.value = e.datenschutzGelesenAm ?? null;
  Object.assign(signal, { verfuegbar: e.signalVerfuegbar, nummer: e.signalNummer, bestaetigt: e.signalBestaetigt });
  if (!signal.eingabe) signal.eingabe = e.signalNummer;
}

onMounted(async () => {
  try {
    await laden();
    if (auth.modulAktiv('tiden')) reviere.value = await api.tidenReviere();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
});

async function signalSchritt(aktion: () => Promise<unknown>) {
  signal.fehler = '';
  signal.laeuft = true;
  try {
    await aktion();
  } catch (e) {
    signal.fehler = (e as Error).message;
  } finally {
    signal.laeuft = false;
  }
}

const codeSenden = () => signalSchritt(async () => {
  const r = await api.signalCode(signal.eingabe);
  Object.assign(signal, { nummer: r.nummer, eingabe: r.nummer, bestaetigt: false, codeGesendet: true, code: '' });
});

const codeBestaetigen = () => signalSchritt(async () => {
  await api.signalBestaetigen(signal.code);
  signal.codeGesendet = false;
  await laden();
  meldung.value = 'Signal-Nummer bestätigt. Chat-Benachrichtigungen kommen jetzt per Mail und Signal – unten änderbar.';
});

const nummerEntfernen = () => signalSchritt(async () => {
  await api.signalEntfernen();
  Object.assign(signal, { nummer: '', eingabe: '', bestaetigt: false, codeGesendet: false, code: '' });
  f.chatWeg = 'Mail';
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

    <h3>Benachrichtigungen</h3>
    <p class="small muted" style="margin-top: 0">Mails gehen an <strong>{{ email }}</strong>.</p>

    <template v-if="auth.modulAktiv('chat')">
      <h4>Chat</h4>
      <p class="small muted" style="margin-top: 0">Nachricht an dich, wenn im Chat etwas ungelesen bleibt – auch in den Chats zu Terminen.</p>
      <div class="optionen">
        <label class="check"><input v-model="f.chatMail" type="radio" value="Keine" /> <span><strong>Nie</strong> – nur in der App</span></label>
        <label class="check">
          <input v-model="f.chatMail" type="radio" value="Taeglich" />
          <span><strong>Einmal täglich</strong> – Zusammenfassung um
            <input v-model="f.chatMailUhrzeit" type="time" step="900" :disabled="f.chatMail !== 'Taeglich'" style="width: 7rem; display: inline-block" /> Uhr</span>
        </label>
        <label class="check"><input v-model="f.chatMail" type="radio" value="Sofort" /> <span><strong>Sofort</strong> – bei jeder neuen Nachricht (nach wenigen Minuten, falls noch ungelesen; kurz hintereinander kommende Nachrichten in einer Mail)</span></label>
      </div>
      <p class="small muted">Was du inzwischen gelesen hast, wird nicht mehr gemeldet. Jede Nachricht wird höchstens einmal gemeldet.</p>

      <template v-if="signal.verfuegbar">
        <h4>Per Signal</h4>
        <div v-if="signal.fehler" class="alert error small">{{ signal.fehler }}</div>
        <div v-if="signal.bestaetigt" class="row signal-zeile">
          <span>Signal-Nummer <strong>{{ signal.nummer }}</strong> <span class="tag ok">bestätigt</span></span>
          <button class="btn secondary small" type="button" :disabled="signal.laeuft" @click="nummerEntfernen">Entfernen</button>
        </div>
        <template v-else>
          <p class="small muted" style="margin-top: 0">Deine Handynummer, unter der du Signal nutzt. Du bekommst einen Code per Signal, den du hier eingibst.</p>
          <div class="row signal-zeile">
            <input v-model="signal.eingabe" type="tel" autocomplete="tel" placeholder="0170 1234567" style="max-width: 14rem" @keydown.enter.prevent="codeSenden" />
            <button class="btn secondary small" type="button" :disabled="signal.laeuft || !signal.eingabe.trim()" @click="codeSenden">
              {{ signal.codeGesendet ? 'Neuen Code senden' : 'Code senden' }}</button>
          </div>
          <div v-if="signal.codeGesendet" class="row signal-zeile">
            <input v-model="signal.code" inputmode="numeric" autocomplete="one-time-code" maxlength="6" placeholder="6-stelliger Code" style="max-width: 10rem"
              @keydown.enter.prevent="codeBestaetigen" />
            <button class="btn small" type="button" :disabled="signal.laeuft || signal.code.trim().length < 6" @click="codeBestaetigen">Bestätigen</button>
          </div>
        </template>
        <div class="optionen">
          <label class="check"><input v-model="f.chatWeg" type="radio" value="Mail" /> <span><strong>Nur per Mail</strong></span></label>
          <label class="check"><input v-model="f.chatWeg" type="radio" value="Signal" :disabled="!signal.bestaetigt" /> <span><strong>Nur per Signal</strong></span></label>
          <label class="check"><input v-model="f.chatWeg" type="radio" value="Beide" :disabled="!signal.bestaetigt" /> <span><strong>Mail und Signal</strong></span></label>
        </div>
        <p class="small muted">Die Signal-Nachricht enthält den vollständigen Text der Chat-Nachrichten und einen Link in den Chat.
          Zeitpunkt (sofort oder täglich) wie oben gewählt.</p>
      </template>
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
.signal-zeile { align-items: center; gap: .5rem; margin: .3rem 0; }
</style>
