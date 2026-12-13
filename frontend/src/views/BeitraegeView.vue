<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from 'vue';
import { useRouter } from 'vue-router';
import { api } from '@/api/client';
import type { Herkunft, LaufErgebnis, MitgliedListe, SollListe, SollSeite, Zahlungsquelle } from '@/api/types';
import BeitraegeTabs from '@/components/BeitraegeTabs.vue';
import BelegAktionen from '@/components/BelegAktionen.vue';
import MitgliedSuche from '@/components/MitgliedSuche.vue';
import { fmtEuro, fmtTag, heuteIso, HERKUNFT_TEXT, QUELLE_TEXT, STATUS_KLASSE, STATUS_TEXT } from '@/format';
import { useAuthStore } from '@/stores/auth';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';

const auth = useAuthStore();
const router = useRouter();
const darf = computed(() => auth.hat('beitraege.bearbeiten'));
const fehler = ref('');
const meldung = ref('');
const jetzt = new Date().getFullYear();

const filter = reactive({ jahr: jetzt as number | '', status: 'offen', herkunft: '', suche: '', seite: 1 });
const seite = ref<SollSeite | null>(null);
let timer: ReturnType<typeof setTimeout> | undefined;

async function laden() {
  fehler.value = '';
  try {
    seite.value = await api.beitraege({ jahr: filter.jahr || undefined, status: filter.status, herkunft: filter.herkunft, suche: filter.suche, seite: filter.seite, groesse: 50 });
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

watch(() => [filter.jahr, filter.status, filter.herkunft], () => { filter.seite = 1; void laden(); });
watch(() => filter.suche, () => {
  clearTimeout(timer);
  timer = setTimeout(() => { filter.seite = 1; void laden(); }, 250);
});
const seiten = computed(() => (seite.value ? Math.max(1, Math.ceil(seite.value.gesamt / seite.value.groesse)) : 1));

// ---------- Zahlung / Storno je Zeile ----------
const aktiv = ref<string | null>(null);
const zf = reactive({ betrag: 0, datum: heuteIso(), quelle: 'Ueberweisung' as Zahlungsquelle, bemerkung: '', grund: '' });

function oeffnen(s: SollListe) {
  if (!darf.value || s.status === 'Storniert') {
    void router.push(`/mitglieder/${s.mitgliedId}?tab=beitraege`);
    return;
  }
  aktiv.value = aktiv.value === s.id ? null : s.id;
  // Rechnung per Lastschrift: Zahlungseingang mit Quelle Lastschrift vorbelegen.
  const quelle: Zahlungsquelle = s.beleg?.rechnungZahlweg === 'Lastschrift' ? 'Lastschrift' : 'Ueberweisung';
  Object.assign(zf, { betrag: Math.round((s.betrag - s.bezahlt) * 100) / 100, datum: heuteIso(), quelle, bemerkung: '', grund: '' });
}

async function aktion(fn: () => Promise<unknown>, ok: string) {
  fehler.value = '';
  meldung.value = '';
  try {
    await fn();
    meldung.value = ok;
    aktiv.value = null;
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

// ---------- Beitragslauf ----------
const laufJahr = ref(jetzt);
const vorschau = ref<LaufErgebnis | null>(null);

async function lauf(speichern: boolean) {
  fehler.value = '';
  meldung.value = '';
  try {
    const r = await api.beitragslauf(laufJahr.value, speichern);
    if (speichern) {
      vorschau.value = null;
      meldung.value = `Beitragslauf ${r.jahr}: ${r.anzahl} Forderungen über ${fmtEuro(r.betrag)} erzeugt.`;
      filter.jahr = r.jahr;
      await laden();
    } else {
      vorschau.value = r;
    }
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

// ---------- Einzelne Forderung ----------
const ef = reactive({ offen: false, mitglied: null as MitgliedListe | null, jahr: jetzt, herkunft: 'Sonstiges' as Herkunft, zweck: '', betrag: 0, faellig: '' });

async function forderungAnlegen() {
  if (!ef.mitglied) return;
  await aktion(() => api.forderungAnlegen({ mitgliedId: ef.mitglied!.id, jahr: ef.jahr, herkunft: ef.herkunft, zweck: ef.zweck, betrag: ef.betrag, faellig: ef.faellig || null }),
    `Forderung für ${ef.mitglied.vorname} ${ef.mitglied.nachname} angelegt.`);
  Object.assign(ef, { offen: false, mitglied: null, zweck: '', betrag: 0, faellig: '' });
}

onMounted(laden);
</script>

<template>
  <div class="container">
    <div class="row" style="margin-bottom: .75rem">
      <h1 style="margin: 0; border: 0">Beiträge<SeitenKnoepfe /></h1>
      <span class="spacer"></span>
      <button v-if="darf" class="btn secondary small" type="button" @click="ef.offen = !ef.offen">Einzelne Forderung</button>
    </div>
    <BeitraegeTabs />
    <p class="small muted">
      Zahlungen werden vorerst von Hand erfasst. Die Bankanbindung ist nur lesend geplant (Kontoauszüge abrufen). Lastschriften: Mandate am Mitglied, Einzugsliste unter Rechnungen → Versendet.
    </p>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>

    <div v-if="darf" class="card" style="margin-bottom: 1rem">
      <h2 style="margin-top: 0">Beitragslauf</h2>
      <p class="small muted" style="margin-top: 0">
        Erzeugt den Jahresbeitrag je Beitragsgruppe sowie Liegeplatz-, Winterlager- und Arbeitsdienst-Ersatzbeträge (Fehlstunden des Vorjahres) aus den
        aktiven Modulen. Schon erzeugte oder stornierte Forderungen werden übersprungen.
      </p>
      <div class="row">
        <label for="lj" style="margin: 0">Jahr</label>
        <select id="lj" v-model.number="laufJahr" style="width: auto">
          <option v-for="j in [jetzt + 1, jetzt, jetzt - 1]" :key="j" :value="j">{{ j }}</option>
        </select>
        <button class="btn secondary small" type="button" @click="lauf(false)">Vorschau</button>
      </div>
      <template v-if="vorschau">
        <table style="margin-top: .75rem; max-width: 30rem">
          <tbody>
            <tr v-for="h in vorschau.jeHerkunft" :key="h.herkunft"><td>{{ HERKUNFT_TEXT[h.herkunft] }}</td><td class="zahl">{{ h.anzahl }}</td><td class="zahl">{{ fmtEuro(h.betrag) }}</td></tr>
            <tr><th>neu gesamt</th><th class="zahl">{{ vorschau.anzahl }}</th><th class="zahl">{{ fmtEuro(vorschau.betrag) }}</th></tr>
          </tbody>
        </table>
        <p class="small muted">{{ vorschau.uebersprungen }} schon vorhanden.</p>
        <button class="btn small" type="button" :disabled="vorschau.anzahl === 0" @click="lauf(true)">{{ vorschau.anzahl }} Forderungen erzeugen</button>
      </template>
    </div>

    <form v-if="ef.offen" class="card" style="margin-bottom: 1rem" @submit.prevent="forderungAnlegen">
      <h2 style="margin-top: 0">Einzelne Forderung</h2>
      <div class="field">
        <label>Mitglied</label>
        <div v-if="ef.mitglied" class="row"><strong>{{ ef.mitglied.vorname }} {{ ef.mitglied.nachname }}</strong>
          <button class="link small" type="button" @click="ef.mitglied = null">ändern</button></div>
        <MitgliedSuche v-else @waehlen="(m) => (ef.mitglied = m)" />
      </div>
      <div class="fields">
        <div class="field"><label for="fz">Zweck</label><input id="fz" v-model="ef.zweck" required maxlength="200" placeholder="z. B. Spind 2026" /></div>
        <div class="field"><label for="fh">Art</label>
          <select id="fh" v-model="ef.herkunft"><option v-for="(t, k) in HERKUNFT_TEXT" :key="k" :value="k">{{ t }}</option></select></div>
        <div class="field"><label for="fj">Jahr</label><input id="fj" v-model.number="ef.jahr" type="number" required /></div>
        <div class="field"><label for="fb">Betrag (€)</label><input id="fb" v-model.number="ef.betrag" type="number" step="0.01" min="0.01" required /></div>
        <div class="field"><label for="ff">fällig</label><input id="ff" v-model="ef.faellig" type="date" /></div>
      </div>
      <button class="btn small" type="submit" :disabled="!ef.mitglied">Anlegen</button>
    </form>

    <div class="card" style="margin-bottom: 1rem">
      <div class="fields">
        <div><label for="j">Jahr</label>
          <select id="j" v-model="filter.jahr"><option value="">alle</option><option v-for="j in [jetzt + 1, jetzt, jetzt - 1, jetzt - 2]" :key="j" :value="j">{{ j }}</option></select></div>
        <div><label for="s">Status</label>
          <select id="s" v-model="filter.status"><option value="offen">offen</option><option value="ueberfaellig">überfällig</option><option value="bezahlt">bezahlt</option><option value="">alle (ohne storniert)</option><option value="storniert">storniert</option></select></div>
        <div><label for="h">Art</label>
          <select id="h" v-model="filter.herkunft"><option value="">alle</option><option v-for="(t, k) in HERKUNFT_TEXT" :key="k" :value="k">{{ t }}</option></select></div>
        <div><label for="q">Suche</label><input id="q" v-model="filter.suche" placeholder="Name oder Nummer" /></div>
      </div>
    </div>

    <template v-if="seite">
      <div class="kennzahlen">
        <div class="kennzahl"><div class="wert">{{ seite.gesamt }}</div><div class="name">Forderungen</div></div>
        <div class="kennzahl"><div class="wert">{{ fmtEuro(seite.summeSoll) }}</div><div class="name">Soll</div></div>
        <div class="kennzahl"><div class="wert ok">{{ fmtEuro(seite.summeBezahlt) }}</div><div class="name">bezahlt</div></div>
        <div class="kennzahl"><div class="wert bad">{{ fmtEuro(seite.summeSoll - seite.summeBezahlt) }}</div><div class="name">offen</div></div>
      </div>
      <div class="table-wrap">
        <table>
          <thead><tr><th>Mitglied</th><th>Zweck</th><th>fällig</th><th class="zahl">Betrag</th><th class="zahl">bezahlt</th><th>Status</th><th>Rechnung / Mahnung</th></tr></thead>
          <tbody>
            <template v-for="s in seite.eintraege" :key="s.id">
              <tr class="klickbar" @click="oeffnen(s)">
                <td><strong>{{ s.name }}</strong> <span class="small muted">{{ s.mitgliedsnummer }}</span></td>
                <td>{{ s.zweck }}</td>
                <td>{{ fmtTag(s.faellig) }}</td>
                <td class="zahl">{{ fmtEuro(s.betrag) }}</td>
                <td class="zahl">{{ fmtEuro(s.bezahlt) }}</td>
                <td><span class="tag" :class="STATUS_KLASSE[s.status]">{{ STATUS_TEXT[s.status] }}</span></td>
                <td><BelegAktionen :soll="s" kompakt /></td>
              </tr>
              <tr v-if="aktiv === s.id">
                <td colspan="7" style="background: var(--sky)">
                  <div class="row" style="margin-bottom: .5rem">
                    <strong class="small">Rechnung / Mahnung:</strong>
                    <BelegAktionen :soll="s" @geaendert="(t) => { meldung = t; aktiv = null; void laden(); }" />
                  </div>
                  <form v-if="s.status !== 'Bezahlt'" class="row" style="margin-bottom: .5rem"
                    @submit.prevent="aktion(() => api.zahlung(s.id, zf), `Zahlung über ${fmtEuro(zf.betrag)} gebucht.`)">
                    <strong class="small">Zahlungseingang:</strong>
                    <input v-model.number="zf.betrag" type="number" step="0.01" min="0.01" required style="width: 8rem" />
                    <input v-model="zf.datum" type="date" :max="heuteIso()" required style="width: auto" />
                    <select v-model="zf.quelle" style="width: auto"><option v-for="(t, k) in QUELLE_TEXT" :key="k" :value="k">{{ t }}</option></select>
                    <input v-model="zf.bemerkung" placeholder="Bemerkung" style="max-width: 14rem" />
                    <button class="btn small" type="submit">Zahlung buchen</button>
                  </form>
                  <form v-if="s.bezahlt === 0" class="row" style="margin-bottom: .5rem" @submit.prevent="aktion(() => api.storno(s.id, zf.grund), 'Forderung storniert.')">
                    <strong class="small">Storno:</strong>
                    <input v-model="zf.grund" placeholder="Grund (wird protokolliert)" required style="max-width: 20rem" />
                    <button class="btn danger small" type="submit">Stornieren</button>
                  </form>
                  <RouterLink :to="`/mitglieder/${s.mitgliedId}?tab=beitraege`" class="small">Alle Beiträge des Mitglieds →</RouterLink>
                </td>
              </tr>
            </template>
            <tr v-if="seite.eintraege.length === 0"><td colspan="7" class="muted">Keine Forderungen.</td></tr>
          </tbody>
        </table>
      </div>
      <div class="row" style="margin-top: .75rem">
        <button class="btn secondary small" type="button" :disabled="filter.seite <= 1" @click="filter.seite--; laden()">← zurück</button>
        <span class="small">Seite {{ filter.seite }} von {{ seiten }}</span>
        <button class="btn secondary small" type="button" :disabled="filter.seite >= seiten" @click="filter.seite++; laden()">weiter →</button>
      </div>
    </template>
  </div>
</template>
