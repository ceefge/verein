<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { api, herunterladen } from '@/api/client';
import type { Kassenbuch, Kassenbuchung, KassenKategorie } from '@/api/types';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';
import { fmtEuro, fmtTag, fmtZeitstempel, heuteIso } from '@/format';
import { useAuthStore } from '@/stores/auth';

/**
 * Kassenbuch der Barkasse: Buchungen mit laufendem Saldo je Jahr/Monat, neue Buchung, Storno (Gegenbuchung),
 * Kassenzählung und CSV-Export. Gebuchtes lässt sich nicht ändern oder löschen (GoBD).
 */
const auth = useAuthStore();
const route = useRoute();
const router = useRouter();
const darf = computed(() => auth.hat('kassenbuch.bearbeiten'));

const KATEGORIEN: Record<KassenKategorie, string> = {
  Anfangsbestand: 'Anfangsbestand', Getraenke: 'Getränke', Gebuehren: 'Gebühren', Material: 'Material', Spenden: 'Spenden',
  Bank: 'Bank (Einzahlung/Abhebung)', Sonstiges: 'Sonstiges',
};
const MONATE = ['Januar', 'Februar', 'März', 'April', 'Mai', 'Juni', 'Juli', 'August', 'September', 'Oktober', 'November', 'Dezember'];

const heute = heuteIso();
const jahr = computed({
  get: () => Number(route.query.jahr) || Number(heute.slice(0, 4)),
  set: (j: number) => void router.replace({ query: { ...route.query, jahr: String(j) } }),
});
const monat = computed({
  get: () => (Number(route.query.monat) >= 1 && Number(route.query.monat) <= 12 ? Number(route.query.monat) : null),
  set: (m: number | null) => void router.replace({ query: { ...route.query, monat: m ? String(m) : undefined } }),
});

const buch = ref<Kassenbuch | null>(null);
const fehler = ref('');
const meldung = ref('');
const laedt = ref(false);

const neu = reactive({ offen: false, datum: heute, art: 'Einnahme' as 'Einnahme' | 'Ausgabe', betrag: '', kategorie: 'Sonstiges' as KassenKategorie, text: '', belegNr: '' });
const zaehlung = reactive({ offen: false, datum: heute, gezaehlt: '', bemerkung: '' });
const storno = reactive({ buchung: null as Kassenbuchung | null, grund: '' });

const kategorien = computed(() => (Object.keys(KATEGORIEN) as KassenKategorie[])
  .filter((k) => k !== 'Anfangsbestand' || buch.value?.anfangsbestandFehlt || neu.kategorie === 'Anfangsbestand'));

async function laden() {
  laedt.value = true;
  try {
    buch.value = await api.kassenbuch(jahr.value, monat.value);
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laedt.value = false;
  }
}

watch([jahr, monat], () => void laden());

function betragLesen(s: string): number {
  return Number(s.replace(/\s/g, '').replace(',', '.'));
}

function neueBuchung() {
  Object.assign(neu, { offen: true, datum: heute, art: 'Einnahme', betrag: '', text: '', belegNr: '',
    kategorie: buch.value?.anfangsbestandFehlt ? 'Anfangsbestand' : 'Sonstiges' });
  zaehlung.offen = false;
}

watch(() => neu.kategorie, (k) => { if (k === 'Anfangsbestand') neu.art = 'Einnahme'; });

async function buchen() {
  fehler.value = '';
  meldung.value = '';
  try {
    const b = await api.kassenBuchen({ datum: neu.datum, art: neu.art, betrag: betragLesen(neu.betrag), kategorie: neu.kategorie, text: neu.text, belegNr: neu.belegNr });
    neu.offen = false;
    meldung.value = `Buchung Nr. ${b.jahr}-${String(b.nummer).padStart(4, '0')} gespeichert – Kassenbestand danach ${fmtEuro(b.saldo)}.`;
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

function stornoStarten(b: Kassenbuchung) {
  storno.buchung = b;
  storno.grund = '';
}

async function stornieren() {
  if (!storno.buchung) return;
  fehler.value = '';
  meldung.value = '';
  try {
    const s = await api.kassenStorno(storno.buchung.id, storno.grund);
    meldung.value = `Buchung storniert – Gegenbuchung Nr. ${s.jahr}-${String(s.nummer).padStart(4, '0')}.`;
    storno.buchung = null;
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

function zaehlungStarten() {
  Object.assign(zaehlung, { offen: true, datum: heute, gezaehlt: '', bemerkung: '' });
  neu.offen = false;
}

async function zaehlen() {
  fehler.value = '';
  meldung.value = '';
  try {
    const z = await api.kassenZaehlen(zaehlung.datum, betragLesen(zaehlung.gezaehlt), zaehlung.bemerkung);
    zaehlung.offen = false;
    meldung.value = z.differenz === 0
      ? `Kasse gezählt: ${fmtEuro(z.gezaehlt)} – stimmt mit dem Buchbestand überein.`
      : `Kasse gezählt: ${fmtEuro(z.gezaehlt)}, Buchbestand ${fmtEuro(z.buchbestand)}, Differenz ${fmtEuro(z.differenz)}. Bitte die Ursache klären und ggf. buchen.`;
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function csv() {
  fehler.value = '';
  try {
    const name = monat.value ? `Kassenbuch-${jahr.value}-${String(monat.value).padStart(2, '0')}.csv` : `Kassenbuch-${jahr.value}.csv`;
    herunterladen(await api.kassenbuchCsv(jahr.value, monat.value), name);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

const nr = (b: Kassenbuchung) => `${b.jahr}-${String(b.nummer).padStart(4, '0')}`;
const zeitraum = computed(() => (monat.value ? `${MONATE[monat.value - 1]} ${jahr.value}` : `${jahr.value}`));

onMounted(laden);
</script>

<template>
  <div class="container">
    <h1>Kassenbuch<SeitenKnoepfe /></h1>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>

    <div class="row" style="margin-bottom: .75rem">
      <select v-model.number="jahr" aria-label="Jahr" style="width: auto">
        <option v-for="j in buch?.jahre ?? [jahr]" :key="j" :value="j">{{ j }}</option>
      </select>
      <select v-model="monat" aria-label="Monat" style="width: auto">
        <option :value="null">ganzes Jahr</option>
        <option v-for="(m, i) in MONATE" :key="m" :value="i + 1">{{ m }}</option>
      </select>
      <button type="button" class="btn secondary small" @click="csv">CSV-Export</button>
      <span class="spacer"></span>
      <template v-if="darf">
        <button v-if="!zaehlung.offen" type="button" class="btn secondary small" @click="zaehlungStarten">Kasse zählen</button>
        <button v-if="!neu.offen" type="button" class="btn small" @click="neueBuchung">Neue Buchung</button>
      </template>
    </div>

    <div v-if="buch?.anfangsbestandFehlt" class="alert warn">
      Noch keine Buchungen. Zähle zuerst das Bargeld und buche es als <strong>Anfangsbestand</strong>. Spätere Jahre beginnen automatisch mit dem Vortrag aus dem Vorjahr.
    </div>

    <form v-if="neu.offen" class="card" @submit.prevent="buchen">
      <h2 style="margin-top: 0">Neue Buchung</h2>
      <div class="fields">
        <div class="field">
          <span class="label">Art</span>
          <div class="row">
            <label class="check"><input v-model="neu.art" type="radio" value="Einnahme" /> Einnahme</label>
            <label class="check"><input v-model="neu.art" type="radio" value="Ausgabe" :disabled="neu.kategorie === 'Anfangsbestand'" /> Ausgabe</label>
          </div>
        </div>
        <div class="field"><label for="kb-datum">Datum</label><input id="kb-datum" v-model="neu.datum" type="date" :max="heute" required /></div>
        <div class="field"><label for="kb-betrag">Betrag (€)</label>
          <input id="kb-betrag" v-model="neu.betrag" inputmode="decimal" required placeholder="z. B. 12,50" pattern="\s*\d+([.,]\d{1,2})?\s*" /></div>
        <div class="field"><label for="kb-kat">Kategorie</label>
          <select id="kb-kat" v-model="neu.kategorie">
            <option v-for="k in kategorien" :key="k" :value="k">{{ KATEGORIEN[k] }}</option>
          </select></div>
        <div class="field"><label for="kb-text">Verwendungszweck</label>
          <input id="kb-text" v-model="neu.text" maxlength="300" required placeholder="z. B. Getränkeverkauf Absegeln" /></div>
        <div class="field"><label for="kb-beleg">Beleg-Nr. (optional)</label><input id="kb-beleg" v-model="neu.belegNr" maxlength="50" /></div>
      </div>
      <p class="small muted">Gespeicherte Buchungen lassen sich nicht mehr ändern oder löschen – Fehler korrigierst du per Storno.</p>
      <div class="row">
        <button class="btn small" type="submit">Buchen</button>
        <button class="btn secondary small" type="button" @click="neu.offen = false">Abbrechen</button>
      </div>
    </form>

    <form v-if="zaehlung.offen" class="card" @submit.prevent="zaehlen">
      <h2 style="margin-top: 0">Kasse zählen</h2>
      <p class="small muted">Gezähltes Bargeld eintragen – verglichen wird mit dem Buchbestand am gewählten Tag (aktuell {{ fmtEuro(buch?.bestand ?? 0) }}).</p>
      <div class="fields">
        <div class="field"><label for="kz-datum">Datum</label><input id="kz-datum" v-model="zaehlung.datum" type="date" :max="heute" required /></div>
        <div class="field"><label for="kz-betrag">Gezählt (€)</label>
          <input id="kz-betrag" v-model="zaehlung.gezaehlt" inputmode="decimal" required placeholder="z. B. 230,40" pattern="\s*\d+([.,]\d{1,2})?\s*" /></div>
        <div class="field"><label for="kz-bem">Bemerkung (optional)</label><input id="kz-bem" v-model="zaehlung.bemerkung" maxlength="500" placeholder="z. B. Kassenprüfung" /></div>
      </div>
      <div class="row">
        <button class="btn small" type="submit">Zählung speichern</button>
        <button class="btn secondary small" type="button" @click="zaehlung.offen = false">Abbrechen</button>
      </div>
    </form>

    <form v-if="storno.buchung" class="card" @submit.prevent="stornieren">
      <h2 style="margin-top: 0">Buchung Nr. {{ nr(storno.buchung) }} stornieren</h2>
      <p class="small">{{ fmtTag(storno.buchung.datum) }} · {{ storno.buchung.text }} · {{ storno.buchung.art }} {{ fmtEuro(storno.buchung.betrag) }}</p>
      <p class="small muted">Es entsteht eine Gegenbuchung mit heutigem Datum; die ursprüngliche Buchung bleibt sichtbar und wird als storniert markiert.</p>
      <div class="field"><label for="st-grund">Grund</label><input id="st-grund" v-model="storno.grund" maxlength="200" required placeholder="z. B. Betrag falsch erfasst" /></div>
      <div class="row">
        <button class="btn small" type="submit">Stornieren</button>
        <button class="btn secondary small" type="button" @click="storno.buchung = null">Abbrechen</button>
      </div>
    </form>

    <template v-if="buch">
      <div class="kennzahlen">
        <div class="kennzahl"><div class="name">Vortrag {{ fmtTag(buch.von) }}</div><div class="wert">{{ fmtEuro(buch.vortrag) }}</div></div>
        <div class="kennzahl"><div class="name">Einnahmen {{ zeitraum }}</div><div class="wert ok">{{ fmtEuro(buch.einnahmen) }}</div></div>
        <div class="kennzahl"><div class="name">Ausgaben {{ zeitraum }}</div><div class="wert bad">{{ fmtEuro(buch.ausgaben) }}</div></div>
        <div class="kennzahl"><div class="name">Bestand {{ fmtTag(buch.bis) }}</div><div class="wert">{{ fmtEuro(buch.endbestand) }}</div></div>
        <div class="kennzahl"><div class="name">Kassenbestand heute</div><div class="wert">{{ fmtEuro(buch.bestand) }}</div></div>
      </div>

      <div class="table-wrap">
        <table class="kasse">
          <thead>
            <tr><th>Nr.</th><th>Datum</th><th>Verwendungszweck</th><th class="zahl">Einnahme</th><th class="zahl">Ausgabe</th><th class="zahl">Saldo</th><th v-if="darf"></th></tr>
          </thead>
          <tbody>
            <tr class="summe">
              <td class="nr"></td><td class="datum">{{ fmtTag(buch.von) }}</td><td class="text"><em>Vortrag</em></td><td class="zahl ein"></td><td class="zahl aus"></td>
              <td class="zahl saldo"><strong>{{ fmtEuro(buch.vortrag) }}</strong></td><td v-if="darf" class="aktion"></td>
            </tr>
            <tr v-for="b in buch.buchungen" :key="b.id" :class="{ storniert: b.storniertDurchId }">
              <td class="nr">{{ nr(b) }}</td>
              <td class="datum">{{ fmtTag(b.datum) }}</td>
              <td class="text">
                {{ b.text }}
                <div class="small muted">
                  <span class="tag">{{ KATEGORIEN[b.kategorie] }}</span>
                  <span v-if="b.belegNr">Beleg {{ b.belegNr }} · </span>
                  <span v-if="b.storniertDurch" class="tag bad">storniert durch {{ b.storniertDurch }}</span>
                  <span v-if="b.stornoVon" class="tag warn">Storno zu {{ b.stornoVon }}</span>
                  <span :title="fmtZeitstempel(b.erfasstAm)">erfasst {{ b.erfasstVon ? `von ${b.erfasstVon}` : '' }} am {{ fmtZeitstempel(b.erfasstAm) }}</span>
                </div>
              </td>
              <td class="zahl ein">{{ b.art === 'Einnahme' ? fmtEuro(b.betrag) : '' }}</td>
              <td class="zahl aus">{{ b.art === 'Ausgabe' ? fmtEuro(b.betrag) : '' }}</td>
              <td class="zahl saldo">{{ fmtEuro(b.saldo) }}</td>
              <td v-if="darf" class="aktion">
                <button v-if="!b.storniertDurchId && !b.stornoVonId" type="button" class="btn secondary small" @click="stornoStarten(b)">Storno</button>
              </td>
            </tr>
            <tr v-if="buch.buchungen.length === 0"><td :colspan="darf ? 7 : 6" class="muted">{{ laedt ? 'Lädt …' : `Keine Buchungen im Zeitraum ${zeitraum}.` }}</td></tr>
            <tr class="summe">
              <td class="nr"></td><td class="datum">{{ fmtTag(buch.bis) }}</td><td class="text"><em>Bestand</em></td>
              <td class="zahl ein">{{ fmtEuro(buch.einnahmen) }}</td><td class="zahl aus">{{ fmtEuro(buch.ausgaben) }}</td>
              <td class="zahl saldo"><strong>{{ fmtEuro(buch.endbestand) }}</strong></td><td v-if="darf" class="aktion"></td>
            </tr>
          </tbody>
        </table>
      </div>

      <template v-if="buch.zaehlungen.length">
        <h2>Kassenzählungen {{ zeitraum }}</h2>
        <div class="table-wrap">
          <table>
            <thead><tr><th>Datum</th><th class="zahl">Gezählt</th><th class="zahl">Buchbestand</th><th class="zahl">Differenz</th></tr></thead>
            <tbody>
              <tr v-for="z in buch.zaehlungen" :key="z.id">
                <td>{{ fmtTag(z.datum) }}<div class="small muted">{{ z.bemerkung }}<template v-if="z.bemerkung"> · </template>{{ z.erfasstVon }}</div></td>
                <td class="zahl">{{ fmtEuro(z.gezaehlt) }}</td>
                <td class="zahl">{{ fmtEuro(z.buchbestand) }}</td>
                <td class="zahl"><span class="tag" :class="z.differenz === 0 ? 'ok' : 'bad'">{{ fmtEuro(z.differenz) }}</span></td>
              </tr>
            </tbody>
          </table>
        </div>
      </template>
    </template>
  </div>
</template>

<style scoped>
.kasse td.text { overflow-wrap: anywhere; }
.kasse td.nr, .kasse td.datum { white-space: nowrap; }
.kasse tr.summe td { background: #f7f9fb; }
.kasse tr.storniert td.text, .kasse tr.storniert td.ein, .kasse tr.storniert td.aus { color: var(--muted); text-decoration: line-through; }
.kasse tr.storniert td.text .small { text-decoration: none; }
.label { display: block; font-weight: 600; margin-bottom: .3rem; }

/* Handy: jede Buchung als kleine Karte statt Tabellenzeile. */
@media (max-width: 640px) {
  .kasse thead { display: none; }
  .kasse, .kasse tbody { display: block; }
  .kasse tr { display: grid; grid-template-columns: auto 1fr auto; gap: .1rem .6rem; padding: .5rem .6rem; border-bottom: 1px solid var(--line); }
  .kasse td { border: 0; padding: 0; }
  .kasse td:empty { display: none; }
  .kasse td.nr { grid-column: 1; font-size: .8rem; color: var(--muted); }
  .kasse td.datum { grid-column: 2; font-size: .8rem; color: var(--muted); }
  .kasse td.saldo { grid-column: 3; grid-row: 1; font-size: .8rem; text-align: right; }
  .kasse td.saldo::before { content: 'Saldo '; color: var(--muted); }
  .kasse td.text { grid-column: 1 / -1; }
  .kasse td.ein, .kasse td.aus { grid-column: 1 / 3; text-align: left; font-weight: 600; }
  .kasse td.ein { color: var(--ok); }
  .kasse td.aus { color: var(--bad); }
  .kasse td.aktion { grid-column: 3; text-align: right; }
}
</style>
