<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue';
import { api } from '@/api/client';
import type { MailEinstellungen, MailEinstellungenEingabe, TestErgebnis } from '@/api/types';
import { fmtDatum, fmtZeit } from '@/format';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';

/**
 * Verwaltung → Mail-Versand: SMTP-Server, Absender und Zugangsdaten. Gespeicherte Werte gelten vor Umgebung/appsettings;
 * das Kennwort wird verschlüsselt gespeichert und nie angezeigt. Ohne Server bleibt es beim Postausgang ohne Versand.
 */
const stand = ref<MailEinstellungen | null>(null);
const form = reactive<MailEinstellungenEingabe>({
  host: '', port: 587, startTls: true, benutzer: '', kennwort: '', kennwortLoeschen: false, von: '', vonName: '', jeMinute: 60,
});
const fehler = ref('');
const meldung = ref('');
const test = ref<TestErgebnis | null>(null);
const laeuft = ref(false);

function uebernehmen(e: MailEinstellungen) {
  stand.value = e;
  const w = e.wirksam;
  Object.assign(form, {
    host: w.host, port: w.port, startTls: w.startTls, benutzer: w.benutzer, kennwort: '', kennwortLoeschen: false,
    von: w.von, vonName: w.vonName, jeMinute: w.jeMinute,
  });
}

onMounted(async () => {
  try {
    uebernehmen(await api.mailEinstellungen());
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
  uebernehmen(await api.mailEinstellungenSpeichern({ ...form }));
  meldung.value = 'Gespeichert. Der Postausgang verwendet die neuen Einstellungen ab der nächsten Runde (spätestens nach 10 Sekunden).';
});

const zuruecksetzen = () => {
  if (!window.confirm('Gespeicherte Einstellungen verwerfen? Danach gelten wieder die Werte aus der Server-Konfiguration.')) return;
  return ausfuehren(async () => {
    uebernehmen(await api.mailEinstellungenZuruecksetzen());
    meldung.value = 'Zurückgesetzt – es gelten die Werte aus der Server-Konfiguration.';
  });
};

const verbindungTesten = () => ausfuehren(async () => { test.value = await api.mailVerbindungTesten({ ...form }); });

const testmail = () => {
  if (!window.confirm('Jetzt eine Testmail an deine eigene Adresse verschicken? Sie geht direkt über den eingetragenen Server hinaus.')) return;
  return ausfuehren(async () => { test.value = await api.mailTestmail({ ...form }); });
};
</script>

<template>
  <div class="container">
    <h1>Mail-Versand<SeitenKnoepfe /></h1>
    <p class="small muted" style="margin-top: 0">
      <RouterLink to="/verwaltung">Verwaltung</RouterLink> ·
      <RouterLink to="/verwaltung/postausgang">zum Postausgang</RouterLink>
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
        <p v-if="!stand.wirksam.host" class="small" style="margin: .5rem 0 0">
          <span class="tag warn">kein Versand</span> Es ist kein SMTP-Server eingetragen: Mails werden nicht verschickt, sondern bleiben im Postausgang
          (bzw. werden als .eml-Datei in der Ablage <code>{{ stand.ablage }}</code> abgelegt, wenn der Server dorthin schreiben darf).
        </p>
        <p v-if="stand.quelle === 'Konfiguration'" class="small muted" style="margin: .5rem 0 0">
          Die Werte unten stammen aus der Server-Konfiguration (Umgebungsvariablen <code>SMTP_*</code> bzw. <code>App:Mail</code>).
          Sobald du hier speicherst, gelten die gespeicherten Werte – ohne Neustart.
        </p>
        <div v-if="stand.kennwortUnlesbar" class="alert error small" style="margin: .5rem 0 0">
          Das gespeicherte Kennwort lässt sich nicht mehr entschlüsseln (Schlüssel des Servers wurden ersetzt). Bitte neu eingeben.
        </div>
      </div>

      <form class="card" style="margin-bottom: 1rem" @submit.prevent="speichern">
        <h2 style="margin-top: 0">SMTP-Server</h2>
        <div class="fields">
          <div>
            <label for="mh">Server (Host)</label>
            <input id="mh" v-model.trim="form.host" maxlength="255" placeholder="leer = kein Versand" autocomplete="off" />
          </div>
          <div>
            <label for="mp">Port</label>
            <input id="mp" v-model.number="form.port" type="number" min="1" max="65535" required />
            <span class="small muted">Meist 587 mit STARTTLS. Port 465 (SSL ab Verbindungsbeginn) wird nicht unterstützt.</span>
          </div>
          <div>
            <label class="row" style="gap: .4rem; margin-top: 1.6rem"><input v-model="form.startTls" type="checkbox" style="width: auto" /> STARTTLS (verschlüsselt)</label>
          </div>
          <div>
            <label for="mb">Benutzer</label>
            <input id="mb" v-model.trim="form.benutzer" maxlength="320" autocomplete="off" placeholder="leer = ohne Anmeldung" />
          </div>
          <div>
            <label for="mk">Kennwort</label>
            <input id="mk" v-model="form.kennwort" type="password" maxlength="1000" autocomplete="new-password" :disabled="form.kennwortLoeschen"
              :placeholder="stand.wirksam.kennwortGesetzt ? 'leer lassen = bisheriges bleibt' : 'kein Kennwort gesetzt'" />
            <span class="small muted">Kennwort gesetzt: <strong>{{ stand.wirksam.kennwortGesetzt ? 'ja' : 'nein' }}</strong>. Es wird verschlüsselt gespeichert und nie angezeigt.</span>
            <label v-if="stand.wirksam.kennwortGesetzt || stand.kennwortUnlesbar" class="row small" style="gap: .4rem">
              <input v-model="form.kennwortLoeschen" type="checkbox" style="width: auto" /> Kennwort löschen
            </label>
          </div>
        </div>
        <h2>Absender und Begrenzung</h2>
        <div class="fields">
          <div>
            <label for="mv">Absenderadresse</label>
            <input id="mv" v-model.trim="form.von" type="email" maxlength="320" required />
          </div>
          <div>
            <label for="mn">Absendername</label>
            <input id="mn" v-model.trim="form.vonName" maxlength="200" />
          </div>
          <div>
            <label for="mj">Höchstens Mails je Minute</label>
            <input id="mj" v-model.number="form.jeMinute" type="number" min="1" max="1000" required />
            <span class="small muted">Schutz vor einer Sperre beim Mail-Anbieter.</span>
          </div>
        </div>
        <div class="row" style="margin-top: 1rem">
          <button class="btn" type="submit" :disabled="laeuft">Speichern</button>
          <button class="btn secondary" type="button" :disabled="laeuft || !form.host" @click="verbindungTesten">Verbindung testen</button>
          <button class="btn secondary" type="button" :disabled="laeuft || !form.host" @click="testmail">Testmail an mich</button>
          <button v-if="stand.quelle === 'Verwaltung'" class="btn secondary" type="button" :disabled="laeuft" @click="zuruecksetzen">Auf Server-Konfiguration zurücksetzen</button>
        </div>
        <p class="small muted" style="margin-bottom: 0">
          „Verbindung testen“ meldet sich nur am Server an (ohne Mail). Beide Tests verwenden die Werte im Formular – auch ungespeicherte;
          ein leeres Kennwortfeld heißt: das bisherige Kennwort.
        </p>
        <div v-if="test" class="alert small" :class="test.ok ? 'ok' : 'error'" style="margin: .75rem 0 0">{{ test.meldung }}</div>
      </form>

      <details class="card">
        <summary>Werte aus der Server-Konfiguration</summary>
        <table class="small" style="margin-top: .5rem">
          <tbody>
            <tr><th>Server</th><td>{{ stand.konfiguration.host || '– (kein Versand)' }}</td></tr>
            <tr><th>Port / STARTTLS</th><td>{{ stand.konfiguration.port }} / {{ stand.konfiguration.startTls ? 'ja' : 'nein' }}</td></tr>
            <tr><th>Benutzer</th><td>{{ stand.konfiguration.benutzer || '–' }}</td></tr>
            <tr><th>Kennwort gesetzt</th><td>{{ stand.konfiguration.kennwortGesetzt ? 'ja' : 'nein' }}</td></tr>
            <tr><th>Absender</th><td>{{ stand.konfiguration.vonName }} &lt;{{ stand.konfiguration.von }}&gt;</td></tr>
            <tr><th>Mails je Minute</th><td>{{ stand.konfiguration.jeMinute }}</td></tr>
          </tbody>
        </table>
      </details>
    </template>
  </div>
</template>
