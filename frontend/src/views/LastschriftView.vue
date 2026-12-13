<script setup lang="ts">
import { computed, onMounted, ref } from 'vue';
import { herunterladen } from '@/api/client';
import {
  EINZUG_STATUS_TEXT, POSTEN_STATUS_TEXT, SEQUENZ_TEXT, sepaApi,
  type EinzugDetail, type EinzugLauf, type EinzugPosten, type EinzugVorschau, type MandatPruefZeile, type RuecklastschriftErgebnis,
} from '@/api/sepa';
import BeitraegeTabs from '@/components/BeitraegeTabs.vue';
import RuecklastschriftDialog from '@/components/RuecklastschriftDialog.vue';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';
import { fmtDatum, fmtEuro, fmtZeitstempel, heuteIso } from '@/format';
import { useAuthStore } from '@/stores/auth';

/**
 * Beiträge → Lastschrift: SEPA-Lastschriftläufe (pain.008-Datei für das Online-Banking) mit Status erstellt → übergeben → gebucht (oder storniert),
 * Rücklastschriften und online erteilte Mandate „zu prüfen“. Später übernimmt ein Bankanschluss (Hibiscus) „gebucht“ und Rücklastschriften automatisch.
 */
const auth = useAuthStore();
const darf = computed(() => auth.hat('beitraege.bearbeiten'));
const fehler = ref('');
const meldung = ref('');
const laeuft = ref(false);

const laeufe = ref<EinzugLauf[]>([]);
const pruefen = ref<MandatPruefZeile[]>([]);
const detail = ref<EinzugDetail | null>(null);
const vorschau = ref<EinzugVorschau | null>(null);
const bis = ref(plusTage(14));
const buchungsdatum = ref(heuteIso());
const rueckgabe = ref<EinzugPosten | null>(null);
const ablehnen = ref<{ id: string; grund: string } | null>(null);

function plusTage(n: number) {
  const d = new Date();
  d.setDate(d.getDate() + n);
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}

async function laden() {
  fehler.value = '';
  try {
    [laeufe.value, pruefen.value] = await Promise.all([sepaApi.einzuege(), sepaApi.mandateZuPruefen()]);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}
onMounted(laden);

async function aktion<T>(fn: () => Promise<T>, ok: string | ((t: T) => string)): Promise<T | undefined> {
  laeuft.value = true;
  fehler.value = '';
  meldung.value = '';
  try {
    const t = await fn();
    meldung.value = typeof ok === 'function' ? ok(t) : ok;
    return t;
  } catch (e) {
    fehler.value = (e as Error).message;
    return undefined;
  } finally {
    laeuft.value = false;
  }
}

async function vorschauLaden() {
  detail.value = null;
  const v = await aktion(() => sepaApi.einzugVorschau(bis.value), (x) => `${x.zeilen.length} Lastschrift(en) fällig bis ${fmtDatum(x.bis)}.`);
  if (v) vorschau.value = v;
}

async function erstellen() {
  const d = await aktion(() => sepaApi.einzugErstellen(bis.value), (x) => `Lastschriftlauf ${x.lauf.msgId} erstellt – jetzt die SEPA-Datei herunterladen und im Online-Banking hochladen.`);
  if (d) {
    detail.value = d;
    vorschau.value = null;
    await laden();
  }
}

async function oeffnen(id: string) {
  vorschau.value = null;
  rueckgabe.value = null;
  if (detail.value?.lauf.id === id) {
    detail.value = null;
    return;
  }
  try {
    detail.value = await sepaApi.einzug(id);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function xml(l: EinzugLauf) {
  await aktion(async () => herunterladen(await sepaApi.einzugXml(l.id), l.dateiname), 'SEPA-Datei heruntergeladen (im Protokoll vermerkt).');
}

async function weiter(fn: () => Promise<EinzugDetail>, ok: string) {
  const d = await aktion(fn, ok);
  if (d) {
    detail.value = d;
    await laden();
  }
}

function stornieren(l: EinzugLauf) {
  const grund = window.prompt('Warum wird der Lauf storniert? (Die Rechnungen kommen danach in den nächsten Lauf. Bei der Bank schon eingereichte Dateien dort zurückziehen.)');
  if (!grund?.trim()) return;
  void weiter(() => sepaApi.einzugStornieren(l.id, grund.trim()), 'Lauf storniert.');
}

function buchen(l: EinzugLauf) {
  if (!window.confirm(`Alle offenen Lastschriften dieses Laufs mit Datum ${fmtDatum(buchungsdatum.value)} als eingegangen buchen?`)) return;
  void weiter(() => sepaApi.einzugGebucht(l.id, buchungsdatum.value), 'Gebucht: Zahlungen angelegt, Mandate als genutzt vermerkt.');
}

async function rueckgabeFertig(r: RuecklastschriftErgebnis) {
  rueckgabe.value = null;
  meldung.value = 'Rücklastschrift gebucht – die Rechnung ist wieder offen.'
    + (r.gebuehrSollId ? ' Gebühr als Forderung angelegt.' : '')
    + (r.mandatUngueltig ? ' Mandat unbrauchbar, Mitglied zahlt jetzt per Überweisung.' : '')
    + (r.warnung ? ' Achtung: mindestens zwei Rücklastschriften in 12 Monaten – Lastschrift für dieses Mitglied überdenken.' : '');
  if (detail.value) detail.value = await sepaApi.einzug(detail.value.lauf.id);
  await laden();
}

async function bestaetigen(z: MandatPruefZeile) {
  if (!window.confirm(`Online-Mandat ${z.mandatsreferenz} von ${z.name} bestätigen?${z.aktivesMandat ? ` Das bisherige Mandat ${z.aktivesMandat} wird dabei widerrufen.` : ''}`)) return;
  await aktion(() => sepaApi.mandatBestaetigen(z.mandatId), 'Mandat bestätigt – das Mitglied wird per Mail informiert.');
  await laden();
}

async function ablehnenSenden() {
  if (!ablehnen.value?.grund.trim()) return;
  const a = ablehnen.value;
  await aktion(() => sepaApi.mandatAblehnen(a.id, a.grund.trim()), 'Mandat abgelehnt – das Mitglied wird per Mail informiert.');
  ablehnen.value = null;
  await laden();
}

const STATUS_KLASSE: Record<string, string> = { Erstellt: 'warn', Uebergeben: 'warn', Gebucht: 'ok', Storniert: '', Offen: 'warn', Zurueckgegeben: 'bad' };
</script>

<template>
  <div class="container">
    <h1>Beiträge<SeitenKnoepfe /></h1>
    <BeitraegeTabs />
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>

    <!-- Online erteilte Mandate -->
    <div v-if="pruefen.length" class="card" style="margin-bottom: 1rem">
      <h2 style="margin-top: 0">Online-Mandate zu prüfen <span class="badge">{{ pruefen.length }}</span></h2>
      <p class="small muted" style="margin-top: 0">Von Mitgliedern im Profil erteilt. Bis zur Bestätigung gilt das bisherige Mandat weiter.</p>
      <table>
        <thead><tr><th>Mitglied</th><th>Mandat</th><th>Konto</th><th>erteilt</th><th>bisher</th><th v-if="darf"></th></tr></thead>
        <tbody>
          <tr v-for="z in pruefen" :key="z.mandatId">
            <td><RouterLink :to="`/mitglieder/${z.mitgliedId}?tab=beitraege`">{{ z.mitgliedsnummer }} {{ z.name }}</RouterLink></td>
            <td>{{ z.mandatsreferenz }}</td>
            <td>{{ z.kontoinhaber }}<br /><span class="small muted">{{ z.ibanMaskiert }}</span></td>
            <td>{{ z.onlineErteiltAm ? fmtZeitstempel(z.onlineErteiltAm) : '–' }}</td>
            <td>{{ z.aktivesMandat ?? '–' }}</td>
            <td v-if="darf" class="row" style="flex-wrap: nowrap">
              <template v-if="ablehnen?.id === z.mandatId">
                <input v-model="ablehnen.grund" placeholder="Grund (geht an das Mitglied)" maxlength="500" />
                <button class="btn danger small" type="button" :disabled="laeuft || !ablehnen.grund.trim()" @click="ablehnenSenden">Ablehnen</button>
                <button class="btn secondary small" type="button" @click="ablehnen = null">Abbrechen</button>
              </template>
              <template v-else>
                <button class="btn small" type="button" :disabled="laeuft" @click="bestaetigen(z)">Bestätigen</button>
                <button class="btn secondary small" type="button" :disabled="laeuft" @click="ablehnen = { id: z.mandatId, grund: '' }">Ablehnen…</button>
              </template>
            </td>
          </tr>
        </tbody>
      </table>
    </div>

    <!-- Neuer Lauf -->
    <div v-if="darf" class="card" style="margin-bottom: 1rem">
      <h2 style="margin-top: 0">Neuer Lastschriftlauf</h2>
      <p class="small muted" style="margin-top: 0">
        Nimmt alle versendeten Lastschrift-Rechnungen mit nutzbarem Mandat, die bis zum Stichtag fällig und noch in keinem Lauf sind.
        Ergebnis ist eine SEPA-Datei (pain.008) für das Online-Banking. Bankdaten und Gläubiger-ID: <RouterLink to="/verwaltung/bankverbindung">Verwaltung → Bankverbindung &amp; SEPA</RouterLink>.
      </p>
      <div class="row">
        <label for="ls-bis" style="margin: 0">fällig bis</label>
        <input id="ls-bis" v-model="bis" type="date" />
        <button class="btn secondary" type="button" :disabled="laeuft" @click="vorschauLaden">Vorschau</button>
        <button class="btn" type="button" :disabled="laeuft || (!!vorschau && (!vorschau.zeilen.length || !!vorschau.hindernis))" @click="erstellen">Lauf erstellen</button>
      </div>
      <template v-if="vorschau">
        <div v-if="vorschau.hindernis" class="alert error small">{{ vorschau.hindernis }}</div>
        <div v-else-if="vorschau.testGlaeubigerId" class="alert warn small">Die Test-Gläubiger-ID ist eingetragen – die Bank wird die Datei ablehnen.</div>
        <p class="small">
          {{ vorschau.zeilen.length }} Lastschrift(en), zusammen {{ fmtEuro(vorschau.summe) }} · frühester Einzugstag {{ fmtDatum(vorschau.fruehesterEinzug) }}
          <span v-for="s in vorschau.sammler" :key="s.sequenz + s.einzugsdatum" class="tag">{{ s.sequenz }} {{ fmtDatum(s.einzugsdatum) }}: {{ s.anzahl }} · {{ fmtEuro(s.summe) }}</span>
        </p>
        <table v-if="vorschau.zeilen.length" class="small">
          <thead><tr><th>Rechnung</th><th>Mitglied</th><th>fällig</th><th>Einzug</th><th>Art</th><th class="num">Betrag</th></tr></thead>
          <tbody>
            <tr v-for="z in vorschau.zeilen" :key="z.rechnungId">
              <td>{{ z.nummer }}</td><td>{{ z.mitgliedsnummer }} {{ z.name }}</td><td>{{ fmtDatum(z.faellig) }}</td><td>{{ fmtDatum(z.einzugsdatum) }}</td>
              <td :title="SEQUENZ_TEXT[z.sequenz]">{{ z.sequenz }}</td><td class="num">{{ fmtEuro(z.betrag) }}</td>
            </tr>
          </tbody>
        </table>
      </template>
    </div>

    <!-- Läufe -->
    <div class="card">
      <h2 style="margin-top: 0">Lastschriftläufe</h2>
      <p v-if="!laeufe.length" class="muted">Noch keine Lastschriftläufe.</p>
      <table v-else>
        <thead><tr><th>Lauf</th><th>erstellt</th><th>Einzug</th><th>Status</th><th class="num">Anzahl</th><th class="num">Summe</th></tr></thead>
        <tbody>
          <template v-for="l in laeufe" :key="l.id">
            <tr class="klickbar" @click="oeffnen(l.id)">
              <td>{{ l.msgId }}</td>
              <td>{{ fmtZeitstempel(l.erstellt) }}{{ l.erstelltVon ? ` · ${l.erstelltVon}` : '' }}</td>
              <td>{{ fmtDatum(l.einzugsdatum) }}</td>
              <td>
                <span class="tag" :class="STATUS_KLASSE[l.status]">{{ EINZUG_STATUS_TEXT[l.status] }}</span>
                <span v-if="l.zurueckgegeben" class="tag bad">{{ l.zurueckgegeben }} zurück</span>
              </td>
              <td class="num">{{ l.anzahl }}</td>
              <td class="num">{{ fmtEuro(l.summe) }}</td>
            </tr>
            <tr v-if="detail?.lauf.id === l.id">
              <td colspan="6" class="detail">
                <p class="small muted" style="margin-top: 0">
                  Gläubiger {{ detail.glaeubigerName }} · {{ detail.glaeubigerId }} ·
                  <span v-for="s in detail.sammler" :key="s.sequenz + s.einzugsdatum" class="tag">{{ s.sequenz }} {{ fmtDatum(s.einzugsdatum) }}: {{ s.anzahl }} · {{ fmtEuro(s.summe) }}</span>
                  <template v-if="l.stornoGrund"> · storniert: {{ l.stornoGrund }}</template>
                  <template v-if="l.uebergebenAm"> · übergeben {{ fmtZeitstempel(l.uebergebenAm) }}</template>
                  <template v-if="l.gebuchtAm"> · gebucht {{ fmtDatum(l.gebuchtAm) }}</template>
                </p>
                <div v-if="darf && l.status !== 'Storniert'" class="row" style="margin-bottom: .5rem">
                  <button v-if="l.status !== 'Gebucht'" class="btn small" type="button" :disabled="laeuft" @click="xml(l)">SEPA-Datei (XML)</button>
                  <button v-if="l.status === 'Erstellt'" class="btn secondary small" type="button" :disabled="laeuft"
                    @click="weiter(() => sepaApi.einzugUebergeben(l.id), 'Als an die Bank übergeben vermerkt.')">An Bank übergeben</button>
                  <template v-if="l.status === 'Erstellt' || l.status === 'Uebergeben'">
                    <input v-model="buchungsdatum" type="date" :max="heuteIso()" aria-label="Buchungsdatum" />
                    <button class="btn secondary small" type="button" :disabled="laeuft" @click="buchen(l)">Als eingegangen buchen</button>
                    <button class="btn danger small" type="button" :disabled="laeuft" @click="stornieren(l)">Stornieren…</button>
                  </template>
                </div>
                <RuecklastschriftDialog v-if="rueckgabe" :end-to-end-id="rueckgabe.endToEndId" :betrag="rueckgabe.betrag" :name="rueckgabe.name"
                  @fertig="rueckgabeFertig" @abbrechen="rueckgabe = null" />
                <table class="small">
                  <thead><tr><th>Rechnung</th><th>Mitglied</th><th>Mandat</th><th>Art</th><th>Status</th><th class="num">Betrag</th><th v-if="darf"></th></tr></thead>
                  <tbody>
                    <tr v-for="p in detail.posten" :key="p.id">
                      <td><RouterLink :to="{ path: '/beitraege/rechnungen', query: { id: p.rechnungId } }">{{ p.endToEndId }}</RouterLink></td>
                      <td><RouterLink :to="`/mitglieder/${p.mitgliedId}?tab=beitraege`">{{ p.mitgliedsnummer }} {{ p.name }}</RouterLink></td>
                      <td>{{ p.mandatsreferenz }}<br /><span class="muted">{{ p.ibanMaskiert }}</span></td>
                      <td :title="SEQUENZ_TEXT[p.sequenz]">{{ p.sequenz }}</td>
                      <td>
                        <span class="tag" :class="STATUS_KLASSE[p.status]">{{ POSTEN_STATUS_TEXT[p.status] }}</span>
                        <div v-if="p.rueckgabeGrund" class="muted">{{ fmtDatum(p.rueckgabeAm!) }}: {{ p.rueckgabeGrund }} – {{ p.rueckgabeText }}<template v-if="p.rueckgabeGebuehr"> · Gebühr {{ fmtEuro(p.rueckgabeGebuehr) }}</template></div>
                      </td>
                      <td class="num">{{ fmtEuro(p.betrag) }}</td>
                      <td v-if="darf">
                        <button v-if="p.status === 'Gebucht'" class="btn secondary small" type="button" @click="rueckgabe = p">Rücklastschrift…</button>
                      </td>
                    </tr>
                  </tbody>
                </table>
              </td>
            </tr>
          </template>
        </tbody>
      </table>
    </div>
  </div>
</template>

<style scoped>
.klickbar { cursor: pointer; }
.detail { background: var(--bg-soft, #f6f8fa); }
.num { text-align: right; white-space: nowrap; }
</style>
