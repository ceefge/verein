<script setup lang="ts">
import { computed, reactive, ref, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { api } from '@/api/client';
import type { Dienst, DienstTeilnehmer } from '@/api/types';
import { fmtDatum, fmtZahl, fmtZeit, fmtZeitraum } from '@/format';
import { useAuthStore } from '@/stores/auth';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';

/** Ein Arbeitsdienst: zusagen, Stunden einreichen (vor dem Ende mit Hinweis); der Einladende bestätigt oder weist zurück. */
const props = defineProps<{ id: string }>();
const auth = useAuthStore();
const route = useRoute();
const router = useRouter();
const d = ref<Dienst | null>(null);
const fehler = ref('');
const meldung = ref(route.query.neu ? 'Eingeladen – der Termin steht im Kalender, die Einladung im Chat.' : '');
const laeuft = ref(false);
const kommentar = ref('');
const eingabe = reactive({ stunden: 0, taetigkeit: '' });
const zurueck = reactive({ id: '', grund: '' });
const erfassen = reactive({ mitgliedId: '', stunden: 0 });

const zugesagt = computed(() => d.value?.teilnehmer.filter((t) => t.status === 'Angemeldet') ?? []);
const eingereicht = computed(() => d.value?.teilnehmer.filter((t) => t.einsatz?.status === 'Erfasst') ?? []);
// Einreichen geht schon vor dem Ende (mit Hinweis), aber nur mit Zusage.
const darfEinreichen = computed(() => !!d.value && !d.value.abgesagt && d.value.meinStatus === 'Angemeldet'
  && d.value.meinEinsatz?.status !== 'Bestaetigt');
const begonnen = computed(() => !!d.value && new Date(d.value.beginn).getTime() <= Date.now());
// Einladender sieht Stunden und Prüfknöpfe, sobald der Dienst vorbei ist oder schon etwas eingereicht wurde.
const pruefAnsicht = computed(() => !!d.value?.darfPruefen && (d.value.vorbei || d.value.teilnehmer.some((t) => t.einsatz)));
const summe = computed(() => d.value?.teilnehmer.filter((t) => t.einsatz?.status === 'Bestaetigt').reduce((a, t) => a + t.einsatz!.stunden, 0) ?? 0);

async function laden() {
  fehler.value = '';
  try {
    d.value = await api.dienst(props.id);
    eingabe.stunden = d.value.meinEinsatz?.stunden ?? d.value.dauer;
    eingabe.taetigkeit = d.value.meinEinsatz?.taetigkeit ?? '';
    erfassen.stunden = d.value.dauer;
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

watch(() => props.id, laden, { immediate: true });

async function aktion(fn: () => Promise<unknown>, ok: string) {
  laeuft.value = true;
  fehler.value = '';
  meldung.value = '';
  try {
    await fn();
    meldung.value = ok;
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

async function zumChat() {
  try {
    const k = await api.terminKanal(props.id);
    await router.push(`/chat/${k.id}`);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

const bestaetigen = (t: DienstTeilnehmer) =>
  aktion(() => api.stundenPruefen(t.einsatz!.id, true, ''), `${fmtZahl(t.einsatz!.stunden)} Std. von ${t.name} bestätigt.`);

async function alleBestaetigen() {
  await aktion(async () => {
    for (const t of eingereicht.value) await api.stundenPruefen(t.einsatz!.id, true, '');
  }, 'Alle eingereichten Stunden bestätigt.');
}

const zurueckweisen = (t: DienstTeilnehmer) => aktion(async () => {
  await api.stundenPruefen(t.einsatz!.id, false, zurueck.grund);
  zurueck.id = '';
  zurueck.grund = '';
}, `Stunden von ${t.name} zurückgewiesen – ${t.name} wurde per Direktnachricht informiert.`);

function absagen() {
  if (!window.confirm('Arbeitsdienst absagen? Die Teilnehmer werden im Chat informiert.')) return;
  void aktion(() => api.dienstAbsagen(props.id), 'Abgesagt.');
}
</script>

<template>
  <div class="container medium">
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>
    <template v-if="d">
      <div class="card">
        <div class="row">
          <span class="tag" style="background: #8d6e63; color: #fff">Arbeitsdienst</span>
          <span v-if="d.gruppe" class="tag">nur {{ d.gruppe }}</span>
          <span v-if="d.abgesagt" class="tag bad">abgesagt</span>
          <span v-else-if="d.vorbei" class="tag">vorbei</span>
        </div>
        <h1 style="margin-top: .5rem">{{ d.titel }}<SeitenKnoepfe /></h1>
        <p>
          <strong>{{ fmtZeitraum(d.beginn, d.ende, false) }}</strong> ({{ fmtZahl(d.dauer) }} Std.)
          <template v-if="d.ort"><br />{{ d.ort }}</template>
          <br /><span class="muted small">eingeladen von {{ d.einladender }}</span>
        </p>
        <p v-if="d.beschreibung" style="white-space: pre-line">{{ d.beschreibung }}</p>
        <div class="row">
          <button v-if="auth.modulAktiv('chat')" class="btn secondary" type="button" @click="zumChat">Chat zum Arbeitsdienst</button>
          <RouterLink :to="`/termine/${d.id}`" class="btn secondary">Im Kalender</RouterLink>
          <button v-if="d.darfPruefen && !d.abgesagt && !d.vorbei" class="btn danger small" type="button" :disabled="laeuft" @click="absagen">Absagen</button>
        </div>
      </div>

      <!-- Teilnehmer-Sicht -->
      <div v-if="d.binMitglied && !d.abgesagt && !(d.darfPruefen && d.vorbei && !d.meinStatus && !d.meinEinsatz)" class="card">
        <h2 style="margin-top: 0">Deine Teilnahme</h2>
        <template v-if="!d.vorbei">
          <p class="small muted">
            {{ zugesagt.length }}<template v-if="d.teilnehmerlimit"> von {{ d.teilnehmerlimit }}</template> zugesagt
            <template v-if="d.anmeldeschluss"> · Zusage bis {{ fmtDatum(d.anmeldeschluss) }}, {{ fmtZeit(d.anmeldeschluss) }}</template>
          </p>
          <template v-if="d.meinStatus">
            <p><span class="tag" :class="d.meinStatus === 'Angemeldet' ? 'ok' : 'warn'">{{ d.meinStatus === 'Angemeldet' ? 'Du hast zugesagt' : 'Du stehst auf der Warteliste' }}</span></p>
            <button v-if="!d.meinEinsatz" class="btn secondary" type="button" :disabled="laeuft" @click="aktion(() => api.abmelden(d!.id), 'Zusage zurückgezogen.')">Zusage zurückziehen</button>
          </template>
          <form v-else class="row" @submit.prevent="aktion(() => api.anmelden(d!.id, kommentar), 'Danke für deine Zusage!')">
            <input v-model="kommentar" maxlength="500" placeholder="Kommentar (optional, z. B. „bringe Akkuschrauber mit“)" style="flex: 1; min-width: 220px" />
            <button class="btn" type="submit" :disabled="laeuft">Zusagen</button>
          </form>
        </template>
        <p v-else-if="!d.meinStatus && !d.meinEinsatz" class="muted">Du hattest nicht zugesagt. Wenn du trotzdem geholfen hast, melde dich bei {{ d.einladender }}.</p>
        <template v-if="d.meinEinsatz || darfEinreichen">
          <div v-if="d.meinEinsatz" style="margin-bottom: .75rem">
            <span class="tag" :class="{ ok: d.meinEinsatz.status === 'Bestaetigt', warn: d.meinEinsatz.status === 'Erfasst', bad: d.meinEinsatz.status === 'Abgelehnt' }">
              {{ { Bestaetigt: 'bestätigt', Erfasst: 'eingereicht, wartet auf Bestätigung', Abgelehnt: 'zurückgewiesen' }[d.meinEinsatz.status] }}
            </span>
            {{ fmtZahl(d.meinEinsatz.stunden) }} Std. – {{ d.meinEinsatz.taetigkeit }}
            <div v-if="d.meinEinsatz.status === 'Abgelehnt'" class="alert warn small">Begründung: {{ d.meinEinsatz.begruendung }} – bitte korrigieren und neu einreichen.</div>
          </div>
          <div v-if="darfEinreichen && !d.vorbei" class="alert warn small">
            Der Arbeitsdienst {{ begonnen ? 'läuft noch' : 'hat noch nicht begonnen' }} (bis {{ fmtZeit(d.ende) }} Uhr). Du kannst deine Stunden
            schon eintragen – bitte nur die tatsächlich geleistete Zeit; {{ d.einladender }} prüft sie.
          </div>
          <form v-if="darfEinreichen" class="row" @submit.prevent="aktion(() => api.dienstStunden(d!.id, eingabe.stunden, eingabe.taetigkeit), 'Stunden eingereicht – ' + d!.einladender + ' bestätigt sie.')">
            <label for="st" class="small">Stunden</label>
            <input id="st" v-model.number="eingabe.stunden" type="number" min="0.25" step="0.25" max="16" required style="width: 6rem" />
            <input v-model="eingabe.taetigkeit" maxlength="300" placeholder="Was hast du gemacht? (optional)" style="flex: 1; min-width: 200px" />
            <button class="btn" type="submit" :disabled="laeuft">{{ d.meinEinsatz ? 'Neu einreichen' : 'Stunden einreichen' }}</button>
          </form>
          <div v-if="darfEinreichen && eingabe.stunden > d.dauer" class="alert warn small" style="margin-top: .5rem">
            Mehr als geplant ({{ fmtZahl(d.dauer) }} Std.). Das geht – bitte kurz unter „Was hast du gemacht?“ begründen; {{ d.einladender }} sieht den Hinweis beim Prüfen.
          </div>
        </template>
      </div>

      <!-- Einladender: Teilnehmer und Stunden prüfen -->
      <div class="card">
        <div class="row" style="justify-content: space-between">
          <h2 style="margin: 0">Teilnehmer</h2>
          <span v-if="pruefAnsicht" class="small muted">bestätigt: {{ fmtZahl(summe) }} Std.</span>
          <button v-if="d.darfPruefen && eingereicht.length > 1" class="btn small" type="button" :disabled="laeuft" @click="alleBestaetigen">
            Alle {{ eingereicht.length }} eingereichten bestätigen
          </button>
        </div>
        <p v-if="d.teilnehmer.length === 0" class="muted">Noch keine Zusagen.</p>
        <div v-else class="table-wrap" style="margin-top: .5rem">
          <table>
            <thead><tr><th>Name</th><th>Zusage</th><th v-if="pruefAnsicht" class="zahl">Stunden</th><th v-if="pruefAnsicht"></th></tr></thead>
            <tbody>
              <template v-for="t in d.teilnehmer" :key="t.kontoId + (t.einsatz?.id ?? '')">
                <tr>
                  <td>{{ t.name }}<div v-if="t.kommentar" class="small muted">{{ t.kommentar }}</div></td>
                  <td><span class="tag" :class="t.status === 'Angemeldet' ? 'ok' : 'warn'">{{ t.status === 'Angemeldet' ? 'zugesagt' : 'Warteliste' }}</span></td>
                  <template v-if="pruefAnsicht">
                    <td class="zahl">
                      <template v-if="t.einsatz">
                        {{ fmtZahl(t.einsatz.stunden) }}
                        <div v-if="t.einsatz.stunden > d.dauer" class="tag warn small" :title="`geplant: ${fmtZahl(d.dauer)} Std.`">+{{ fmtZahl(t.einsatz.stunden - d.dauer) }} über Plan</div>
                        <div class="small muted">{{ t.einsatz.taetigkeit }}</div>
                      </template>
                      <span v-else class="muted small">nicht eingereicht</span>
                    </td>
                    <td class="zahl" style="white-space: nowrap">
                      <template v-if="t.einsatz?.status === 'Erfasst'">
                        <button class="btn small" type="button" :disabled="laeuft" @click="bestaetigen(t)">Bestätigen</button>
                        <button class="btn secondary small" type="button" style="margin-left: .3rem" @click="zurueck.id = t.einsatz!.id">Zurückweisen</button>
                      </template>
                      <span v-else-if="t.einsatz?.status === 'Bestaetigt'" class="tag ok">bestätigt</span>
                      <span v-else-if="t.einsatz?.status === 'Abgelehnt'" class="tag bad" :title="t.einsatz.begruendung">zurückgewiesen</span>
                      <button v-else-if="t.mitgliedId" class="btn secondary small" type="button" @click="erfassen.mitgliedId = t.mitgliedId">Stunden eintragen</button>
                    </td>
                  </template>
                </tr>
                <tr v-if="t.einsatz && zurueck.id === t.einsatz.id">
                  <td colspan="4">
                    <form class="row" @submit.prevent="zurueckweisen(t)">
                      <input v-model="zurueck.grund" placeholder="Begründung (bekommt das Mitglied per Direktnachricht)" required style="flex: 1" />
                      <button class="btn danger small" type="submit">Zurückweisen</button>
                      <button class="btn secondary small" type="button" @click="zurueck.id = ''">Abbrechen</button>
                    </form>
                  </td>
                </tr>
                <tr v-if="t.mitgliedId && !t.einsatz && erfassen.mitgliedId === t.mitgliedId">
                  <td colspan="4">
                    <form class="row" @submit.prevent="aktion(() => api.dienstErfassen(d!.id, t.mitgliedId!, erfassen.stunden, ''), `${fmtZahl(erfassen.stunden)} Std. für ${t.name} eingetragen und bestätigt.`).then(() => (erfassen.mitgliedId = ''))">
                      <span class="small">Stunden für {{ t.name }}:</span>
                      <input v-model.number="erfassen.stunden" type="number" min="0.25" step="0.25" max="16" required style="width: 6rem" />
                      <span v-if="erfassen.stunden > d.dauer" class="tag warn small">mehr als geplant ({{ fmtZahl(d.dauer) }} Std.)</span>
                      <button class="btn small" type="submit">Eintragen (bestätigt)</button>
                      <button class="btn secondary small" type="button" @click="erfassen.mitgliedId = ''">Abbrechen</button>
                    </form>
                  </td>
                </tr>
              </template>
            </tbody>
          </table>
        </div>
      </div>
    </template>
    <p><RouterLink to="/arbeitsstunden">← Arbeitsdienste</RouterLink></p>
  </div>
</template>
