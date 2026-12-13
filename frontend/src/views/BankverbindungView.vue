<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue';
import { sepaApi, type BankEinstellungen, type BankWerte } from '@/api/sepa';
import { fmtDatum, fmtEuro } from '@/format';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';

/**
 * Verwaltung → Bankverbindung & SEPA: Vereinskonto (Kontoinhaber, IBAN, BIC, Bank), Gläubiger-ID, Vorlauf der Lastschrift und Vorschlag für die
 * Rücklastschriftgebühr. Gespeichert gilt vor Umgebung/appsettings; „Zurücksetzen“ verwirft die gespeicherten Werte. Sehen mit „Beiträge lesen“,
 * ändern mit „Beiträge bearbeiten“. Änderungen stehen im Protokoll.
 */
const stand = ref<BankEinstellungen | null>(null);
const form = reactive<BankWerte>({ kontoinhaber: '', iban: '', bic: '', bank: '', glaeubigerId: '', vorlaufTage: 14, ruecklastschriftGebuehr: 0 });
const fehler = ref('');
const meldung = ref('');
const laeuft = ref(false);
const darf = computed(() => !!stand.value?.darfBearbeiten);

/** Wie das Backend: Test-ID der Bundesbank erkennen (Warnung schon beim Tippen). */
const testId = computed(() => form.glaeubigerId.toUpperCase().replace(/[\s.-]/g, '') === 'DE98ZZZ09999999999');

function uebernehmen(e: BankEinstellungen) {
  stand.value = e;
  Object.assign(form, { ...e.wirksam });
}

onMounted(async () => {
  try {
    uebernehmen(await sepaApi.bankverbindung());
  } catch (e) {
    fehler.value = (e as Error).message;
  }
});

function ibanFormatieren() {
  form.iban = form.iban.toUpperCase().replace(/[^A-Z0-9]/g, '').replace(/(.{4})(?=.)/g, '$1 ');
}

async function speichern() {
  laeuft.value = true;
  fehler.value = '';
  meldung.value = '';
  try {
    uebernehmen(await sepaApi.bankverbindungSpeichern({ ...form, vorlaufTage: Number(form.vorlaufTage), ruecklastschriftGebuehr: Number(form.ruecklastschriftGebuehr) }));
    meldung.value = 'Gespeichert. Gilt ab sofort für neue Rechnungen, Mahnungen, Mails und Lastschriftläufe (versendete Rechnungen bleiben unverändert).';
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

async function zuruecksetzen() {
  if (!window.confirm('Die gespeicherten Werte verwerfen? Danach gelten wieder die Werte aus der Konfiguration (Umgebung bzw. appsettings).')) return;
  laeuft.value = true;
  fehler.value = '';
  try {
    uebernehmen(await sepaApi.bankverbindungZuruecksetzen());
    meldung.value = 'Zurückgesetzt – es gelten die Werte aus der Konfiguration.';
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}
</script>

<template>
  <div class="container">
    <h1>Bankverbindung &amp; SEPA<SeitenKnoepfe /></h1>
    <p class="small muted" style="margin-top: 0">
      <RouterLink to="/verwaltung">Verwaltung</RouterLink> ·
      <RouterLink to="/beitraege/lastschrift">zu den Lastschriftläufen</RouterLink>
    </p>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>

    <template v-if="stand">
      <div v-if="testId" class="alert error">
        <strong>Test-Gläubiger-ID aktiv.</strong> DE98ZZZ09999999999 ist die Beispiel-ID der Bundesbank: Sie besteht die Prüfung, aber echte Banken lehnen
        Lastschriften damit ab. Bitte die eigene Gläubiger-ID des Vereins eintragen (Antrag bei der Deutschen Bundesbank, kostenlos).
      </div>
      <div v-else-if="stand.glaeubigerIdFehler" class="alert warn">{{ stand.glaeubigerIdFehler }} Ohne gültige Gläubiger-ID gibt es keine Lastschrift.</div>
      <p class="small muted">
        Quelle: <strong>{{ stand.quelle === 'Verwaltung' ? 'hier gespeichert' : 'Konfiguration (Umgebung bzw. appsettings, App:Verein)' }}</strong>
        <template v-if="stand.geaendertAm"> · zuletzt geändert {{ fmtDatum(stand.geaendertAm) }}{{ stand.geaendertVon ? ` von ${stand.geaendertVon}` : '' }}</template>
      </p>

      <form @submit.prevent="speichern">
        <fieldset :disabled="!darf" style="border: 0; padding: 0; margin: 0">
          <div class="card" style="margin-bottom: 1rem">
            <h2 style="margin-top: 0">Vereinskonto</h2>
            <p class="small muted" style="margin-top: 0">Steht auf Rechnungen und Mahnungen (Überweisung) und ist das Gutschriftkonto in der SEPA-Datei.</p>
            <div class="fields">
              <div class="field">
                <label for="b-inh">Kontoinhaber</label>
                <input id="b-inh" v-model="form.kontoinhaber" maxlength="70" :placeholder="stand.vereinsname" />
                <span class="small muted">Leer = Vereinsname. Erscheint als Zahlungsempfänger auf dem Kontoauszug der Mitglieder.</span>
              </div>
              <div class="field">
                <label for="b-iban">IBAN</label>
                <input id="b-iban" v-model="form.iban" autocomplete="off" spellcheck="false" required @blur="ibanFormatieren" />
              </div>
              <div class="field">
                <label for="b-bic">BIC</label>
                <input id="b-bic" v-model.trim="form.bic" maxlength="11" autocomplete="off" />
              </div>
              <div class="field">
                <label for="b-bank">Bank</label>
                <input id="b-bank" v-model="form.bank" maxlength="100" />
              </div>
            </div>
          </div>

          <div class="card" style="margin-bottom: 1rem">
            <h2 style="margin-top: 0">SEPA-Lastschrift</h2>
            <div class="fields">
              <div class="field">
                <label for="b-gid">Gläubiger-Identifikationsnummer</label>
                <input id="b-gid" v-model.trim="form.glaeubigerId" maxlength="35" autocomplete="off" spellcheck="false" required placeholder="DE00ZZZ00000000000" />
                <span class="small muted">Format DEnnZZZ0nnnnnnnnnn, Prüfziffern werden geprüft. Steht auf Mandaten, Vorabankündigungen und in der SEPA-Datei.</span>
              </div>
              <div class="field">
                <label for="b-vor">Vorlauf bis zum Einzug (Tage)</label>
                <input id="b-vor" v-model.number="form.vorlaufTage" type="number" :min="stand.mindestVorlaufTage" max="60" required />
                <span class="small muted">Einzugstag = Rechnungsdatum + Vorlauf (mindestens {{ stand.mindestVorlaufTage }} Tage – so steht es im Mandatstext).</span>
              </div>
              <div class="field">
                <label for="b-geb">Rücklastschriftgebühr (Vorschlag, €)</label>
                <input id="b-geb" v-model.number="form.ruecklastschriftGebuehr" type="number" min="0" max="50" step="0.01" required />
                <span class="small muted">Wird beim Erfassen einer Rücklastschrift vorgeschlagen und als Forderung weiterberechnet ({{ form.ruecklastschriftGebuehr ? fmtEuro(form.ruecklastschriftGebuehr) : 'keine' }}).</span>
              </div>
            </div>
          </div>

          <div class="row">
            <button v-if="darf" class="btn" type="submit" :disabled="laeuft">Speichern</button>
            <button v-if="darf && stand.quelle === 'Verwaltung'" class="btn secondary" type="button" :disabled="laeuft" @click="zuruecksetzen">Auf Konfiguration zurücksetzen</button>
            <span v-if="!darf" class="small muted">Ändern nur mit dem Recht „Beiträge bearbeiten“.</span>
          </div>
        </fieldset>
      </form>

      <details class="card small" style="margin-top: 1rem">
        <summary>Werte aus der Konfiguration</summary>
        <p class="muted">Gelten, solange hier nichts gespeichert ist (Umgebungsvariablen <code>App__Verein__Iban</code>, <code>App__Verein__GlaeubigerId</code> usw.).</p>
        <ul>
          <li>Kontoinhaber: {{ stand.konfiguration.kontoinhaber || stand.vereinsname }}</li>
          <li>IBAN: {{ stand.konfiguration.iban }} · BIC {{ stand.konfiguration.bic || '–' }} · {{ stand.konfiguration.bank || '–' }}</li>
          <li>Gläubiger-ID: {{ stand.konfiguration.glaeubigerId || '–' }}</li>
          <li>Vorlauf: {{ stand.konfiguration.vorlaufTage }} Tage · Rücklastschriftgebühr: {{ fmtEuro(stand.konfiguration.ruecklastschriftGebuehr) }}</li>
        </ul>
      </details>
    </template>
  </div>
</template>
