<script setup lang="ts">
import { onMounted, ref, watch } from 'vue';
import { api, herunterladen } from '@/api/client';
import type { MailDetail, MailSeite } from '@/api/types';
import { fmtDatum, fmtZeit } from '@/format';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';

/** Postausgang: alle Mails gehen zuerst hierhin und werden mit Rate-Limit verschickt (ohne SMTP als .eml-Datei abgelegt). */
const seite = ref<MailSeite | null>(null);
const status = ref('');
const anlass = ref('');
const kanal = ref('');
const suche = ref('');
const nr = ref(1);
const offen = ref<MailDetail | null>(null);
const fehler = ref('');
let timer: ReturnType<typeof setTimeout> | undefined;

const STATUS: Record<string, { text: string; klasse: string }> = {
  Wartend: { text: 'wartet', klasse: 'warn' }, Gesendet: { text: 'gesendet', klasse: 'ok' }, Fehler: { text: 'Fehler', klasse: 'bad' },
};
const ANLASS: Record<string, string> = { chat: 'Chat', rechnung: 'Rechnung' };

async function laden() {
  fehler.value = '';
  try {
    seite.value = await api.mails({ status: status.value, anlass: anlass.value, kanal: kanal.value, suche: suche.value, seite: nr.value });
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

watch([status, anlass, kanal], () => { nr.value = 1; void laden(); });
watch(suche, () => { clearTimeout(timer); timer = setTimeout(() => { nr.value = 1; void laden(); }, 250); });
watch(nr, laden);
onMounted(laden);

async function oeffnen(id: string) {
  offen.value = offen.value?.id === id ? null : await api.mail(id);
}

async function anhang(m: MailDetail, a: { id: string; dateiname: string }) {
  herunterladen(await api.mailAnhang(m.id, a.id), a.dateiname);
}

async function wiederholen(id: string) {
  await api.mailWiederholen(id);
  offen.value = null;
  await laden();
}
</script>

<template>
  <div class="container">
    <h1>Postausgang<SeitenKnoepfe /></h1>
    <p class="small muted">
      Jede Mail landet zuerst hier und wird dann mit Begrenzung (Mails je Minute) verschickt; Fehlversuche werden wiederholt.
      Ist kein SMTP-Server eingerichtet (<RouterLink to="/verwaltung/mail">Verwaltung → Mail-Versand</RouterLink>), wird nichts verschickt:
      der Server legt die Mails als .eml-Dateien ab bzw. sie bleiben hier wartend.
      Chat-Benachrichtigungen per Signal stehen ebenfalls hier (Kanal „Signal“, an die bestätigte Nummer).
    </p>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="seite" class="kennzahlen">
      <div class="kennzahl"><div class="wert">{{ seite.zahlen.Wartend ?? 0 }}</div><div class="name">wartend</div></div>
      <div class="kennzahl"><div class="wert ok">{{ seite.zahlen.Gesendet ?? 0 }}</div><div class="name">gesendet</div></div>
      <div class="kennzahl"><div class="wert bad">{{ seite.zahlen.Fehler ?? 0 }}</div><div class="name">Fehler</div></div>
    </div>
    <div class="row" style="margin-bottom: .75rem">
      <select v-model="status" style="width: auto"><option value="">alle Status</option><option value="Wartend">wartend</option><option value="Gesendet">gesendet</option><option value="Fehler">Fehler</option></select>
      <select v-model="anlass" style="width: auto"><option value="">alle Anlässe</option><option value="rechnung">Rechnungen</option><option value="chat">Chat</option></select>
      <select v-model="kanal" style="width: auto"><option value="">Mail und Signal</option><option value="Mail">nur Mail</option><option value="Signal">nur Signal</option></select>
      <input v-model="suche" placeholder="Empfänger oder Betreff" style="max-width: 18rem" />
      <button class="btn secondary small" type="button" @click="laden">Aktualisieren</button>
    </div>
    <div class="table-wrap">
      <table>
        <thead><tr><th>Erstellt</th><th>An</th><th>Betreff</th><th>Anlass</th><th>Status</th></tr></thead>
        <tbody>
          <template v-for="m in seite?.eintraege ?? []" :key="m.id">
            <tr class="klickbar" @click="oeffnen(m.id)">
              <td class="small" style="white-space: nowrap">{{ fmtDatum(m.erstellt) }}, {{ fmtZeit(m.erstellt) }}</td>
              <td>{{ m.anName }}<div class="small muted"><span v-if="m.kanal === 'Signal'" class="tag">Signal</span> {{ m.an }}</div></td>
              <td>{{ m.betreff }}<span v-if="m.anhaenge" class="small muted"> · 📎 {{ m.anhaenge }}</span></td>
              <td class="small">{{ ANLASS[m.anlass] ?? m.anlass }}</td>
              <td><span class="tag" :class="STATUS[m.status]?.klasse">{{ STATUS[m.status]?.text }}</span><div v-if="m.versuche" class="small muted">{{ m.versuche }} Versuch(e)</div></td>
            </tr>
            <tr v-if="offen?.id === m.id">
              <td colspan="5">
                <div v-if="offen.fehler" class="alert error small">{{ offen.fehler }}</div>
                <pre class="mailtext">{{ offen.text }}</pre>
                <div class="row">
                  <button v-for="a in offen.anhaenge" :key="a.id" class="btn secondary small" type="button" @click="anhang(offen, a)">📎 {{ a.dateiname }} ({{ Math.round(a.groesse / 1024) }} KB)</button>
                  <button v-if="offen.status === 'Fehler'" class="btn small" type="button" @click="wiederholen(offen.id)">Erneut senden</button>
                  <span v-if="offen.gesendet" class="small muted">gesendet {{ fmtDatum(offen.gesendet) }}, {{ fmtZeit(offen.gesendet) }}</span>
                </div>
              </td>
            </tr>
          </template>
          <tr v-if="seite && seite.eintraege.length === 0"><td colspan="5" class="muted">Keine Mails.</td></tr>
        </tbody>
      </table>
    </div>
    <div v-if="seite && seite.seiten > 1" class="row" style="justify-content: center; margin-top: .75rem">
      <button class="btn secondary small" type="button" :disabled="nr <= 1" @click="nr--">← zurück</button>
      <span class="small">Seite {{ nr }} von {{ seite.seiten }}</span>
      <button class="btn secondary small" type="button" :disabled="nr >= seite.seiten" @click="nr++">weiter →</button>
    </div>
  </div>
</template>
