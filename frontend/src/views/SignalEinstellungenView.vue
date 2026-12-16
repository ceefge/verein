<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue';
import { api } from '@/api/client';
import type { SignalEinstellungen, SignalEinstellungenEingabe, SignalTestErgebnis } from '@/api/types';
import { fmtDatum, fmtZeit } from '@/format';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';

/**
 * Verwaltung → Signal-Versand: Adresse der signal-cli-rest-api, Absendernummer des Vereins und Begrenzung. Gespeicherte Werte
 * gelten vor Umgebung/appsettings (wie beim Mail-Versand). Dazu: Verbindung prüfen, Vereinsnummer bei Signal registrieren und
 * bestätigen, Testnachricht an die eigene (im Profil bestätigte) Nummer.
 */
const stand = ref<SignalEinstellungen | null>(null);
const form = reactive<SignalEinstellungenEingabe>({ url: '', absender: '', jeMinute: 20 });
const registrierung = reactive({ captcha: '', sprachanruf: false, code: '', codeAngefordert: false });
const fehler = ref('');
const meldung = ref('');
const test = ref<SignalTestErgebnis | null>(null);
const laeuft = ref(false);

function uebernehmen(e: SignalEinstellungen) {
  stand.value = e;
  Object.assign(form, { url: e.wirksam.url, absender: e.wirksam.absender, jeMinute: e.wirksam.jeMinute });
}

onMounted(async () => {
  try {
    uebernehmen(await api.signalEinstellungen());
  } catch (e) {
    fehler.value = (e as Error).message;
  }
});

async function ausfuehren(aktion: () => Promise<void>) {
  laeuft.value = true;
  fehler.value = '';
  meldung.value = '';
  test.value = null;
  try {
    await aktion();
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

const speichern = () => ausfuehren(async () => {
  uebernehmen(await api.signalEinstellungenSpeichern({ ...form }));
  meldung.value = stand.value?.wirksam.aktiv
    ? 'Gespeichert. Signal ist eingeschaltet: Mitglieder können ihre Nummer im Profil bestätigen; der Versand nimmt die Werte ab der nächsten Runde.'
    : 'Gespeichert. Signal ist aus (Adresse oder Absendernummer leer).';
});

const zuruecksetzen = () => {
  if (!window.confirm('Gespeicherte Einstellungen verwerfen? Danach gelten wieder die Werte aus der Server-Konfiguration.')) return;
  return ausfuehren(async () => {
    uebernehmen(await api.signalEinstellungenZuruecksetzen());
    meldung.value = 'Zurückgesetzt – es gelten die Werte aus der Server-Konfiguration.';
  });
};

const pruefen = () => ausfuehren(async () => { test.value = await api.signalPruefen({ ...form }); });

const registrieren = () => ausfuehren(async () => {
  test.value = await api.signalRegistrieren({ ...form }, registrierung.captcha, registrierung.sprachanruf);
  if (test.value.ok) Object.assign(registrierung, { codeAngefordert: true, code: '' });
});

const bestaetigen = () => ausfuehren(async () => {
  test.value = await api.signalRegistrierungBestaetigen({ ...form }, registrierung.code);
  if (test.value.ok) Object.assign(registrierung, { codeAngefordert: false, code: '', captcha: '' });
});

const testnachricht = () => {
  if (!window.confirm('Jetzt eine Testnachricht an deine eigene Signal-Nummer schicken?')) return;
  return ausfuehren(async () => { test.value = await api.signalTestnachricht({ ...form }); });
};
</script>

<template>
  <div class="container">
    <h1>Signal-Versand<SeitenKnoepfe /></h1>
    <p class="small muted" style="margin-top: 0">
      <RouterLink to="/verwaltung">Verwaltung</RouterLink> ·
      <RouterLink to="/verwaltung/postausgang">zum Postausgang</RouterLink> ·
      <RouterLink to="/verwaltung/mail">Mail-Versand</RouterLink>
    </p>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>

    <template v-if="stand">
      <div class="card" style="margin-bottom: 1rem">
        <p style="margin: 0">
          Es gelten die Einstellungen aus
          <span class="tag" :class="stand.quelle === 'Verwaltung' ? 'ok' : ''">{{ stand.quelle === 'Verwaltung' ? 'der Verwaltung (gespeichert)' : 'der Server-Konfiguration' }}</span>
          <span v-if="stand.quelle === 'Verwaltung' && stand.geaendertAm" class="small muted">
            – zuletzt geändert {{ fmtDatum(stand.geaendertAm) }}, {{ fmtZeit(stand.geaendertAm) }}{{ stand.geaendertVon ? ` von ${stand.geaendertVon}` : '' }}
          </span>
        </p>
        <p class="small" style="margin: .5rem 0 0">
          <span v-if="stand.wirksam.aktiv" class="tag ok">eingeschaltet</span>
          <template v-else><span class="tag warn">aus</span> Ohne Adresse und Absendernummer gibt es keine Benachrichtigungen per Signal; im Profil ist die Möglichkeit ausgeblendet.</template>
        </p>
        <p class="small muted" style="margin: .5rem 0 0">
          Signal hat keine offizielle Schnittstelle für Vereine. Der Versand läuft über den Dienst „signal-cli-rest-api“ auf dem Server
          (inoffiziell – nach Änderungen bei Signal kann ein Update nötig sein) mit einer eigenen Nummer des Vereins.
        </p>
      </div>

      <form class="card" style="margin-bottom: 1rem" @submit.prevent="speichern">
        <h2 style="margin-top: 0">Anbindung</h2>
        <div class="fields">
          <div>
            <label for="su">Adresse des Signal-Dienstes</label>
            <input id="su" v-model.trim="form.url" maxlength="500" placeholder="http://signal:8080 – leer = aus" autocomplete="off" />
          </div>
          <div>
            <label for="sa">Absendernummer des Vereins</label>
            <input id="sa" v-model.trim="form.absender" type="tel" maxlength="30" placeholder="+49 421 123456" autocomplete="off" />
            <span class="small muted">Eigene Nummer (Prepaid-SIM oder Festnetz), nicht schon in einer Signal-App auf einem Handy registriert.</span>
          </div>
          <div>
            <label for="sj">Höchstens Nachrichten je Minute</label>
            <input id="sj" v-model.number="form.jeMinute" type="number" min="1" max="300" required />
            <span class="small muted">Signal sperrt Nummern, die zu viel auf einmal senden.</span>
          </div>
        </div>
        <div class="row" style="margin-top: 1rem">
          <button class="btn" type="submit" :disabled="laeuft">Speichern</button>
          <button class="btn secondary" type="button" :disabled="laeuft || !form.url" @click="pruefen">Verbindung prüfen</button>
          <button class="btn secondary" type="button" :disabled="laeuft || !form.url || !form.absender" @click="testnachricht">Testnachricht an mich</button>
          <button v-if="stand.quelle === 'Verwaltung'" class="btn secondary" type="button" :disabled="laeuft" @click="zuruecksetzen">Auf Server-Konfiguration zurücksetzen</button>
        </div>
        <p class="small muted" style="margin-bottom: 0">
          „Verbindung prüfen“ fragt den Dienst, ob er läuft und ob die Absendernummer dort registriert ist – ohne etwas zu verschicken.
          „Testnachricht an mich“ geht an deine eigene Signal-Nummer, die du im Profil bestätigt hast. Beide verwenden die Werte im Formular, auch ungespeicherte.
        </p>
        <div v-if="test" class="alert small" :class="test.ok ? 'ok' : 'error'" style="margin: .75rem 0 0">{{ test.meldung }}</div>
      </form>

      <div class="card" style="margin-bottom: 1rem">
        <h2 style="margin-top: 0">Absendernummer registrieren</h2>
        <p class="small muted" style="margin-top: 0">
          Einmalig nötig, wenn „Verbindung prüfen“ meldet, dass die Nummer noch nicht registriert ist. Signal verlangt dafür meist ein Captcha:
          <a href="https://signalcaptchas.org/registration/generate.html" target="_blank" rel="noopener">Captcha-Seite öffnen</a>, lösen und den
          Link hinter „Open Signal“ kopieren (Rechtsklick → Link-Adresse kopieren; er beginnt mit <code>signalcaptcha://</code>).
        </p>
        <div class="fields">
          <div>
            <label for="sc">Captcha</label>
            <input id="sc" v-model.trim="registrierung.captcha" maxlength="4000" placeholder="signalcaptcha://…" autocomplete="off" />
          </div>
          <div>
            <label class="row" style="gap: .4rem; margin-top: 1.6rem"><input v-model="registrierung.sprachanruf" type="checkbox" style="width: auto" />
              Code per Anruf statt SMS (für Festnetznummern)</label>
          </div>
        </div>
        <div class="row" style="margin-top: .75rem">
          <button class="btn secondary" type="button" :disabled="laeuft || !form.url || !form.absender" @click="registrieren">Code anfordern</button>
        </div>
        <div v-if="registrierung.codeAngefordert" class="row" style="margin-top: .75rem; align-items: flex-end">
          <div>
            <label for="sk">Code aus SMS bzw. Anruf</label>
            <input id="sk" v-model.trim="registrierung.code" inputmode="numeric" maxlength="7" placeholder="123-456" autocomplete="one-time-code" style="max-width: 10rem" />
          </div>
          <button class="btn" type="button" :disabled="laeuft || registrierung.code.replace(/\D/g, '').length !== 6" @click="bestaetigen">Registrierung abschließen</button>
        </div>
      </div>

      <details class="card">
        <summary>Werte aus der Server-Konfiguration</summary>
        <table class="small" style="margin-top: .5rem">
          <tbody>
            <tr><th>Adresse</th><td>{{ stand.konfiguration.url || '–' }}</td></tr>
            <tr><th>Absendernummer</th><td>{{ stand.konfiguration.absender || '–' }}</td></tr>
            <tr><th>Nachrichten je Minute</th><td>{{ stand.konfiguration.jeMinute }}</td></tr>
          </tbody>
        </table>
      </details>
    </template>
  </div>
</template>
