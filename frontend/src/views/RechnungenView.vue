<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, reactive, ref, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { api, herunterladen } from '@/api/client';
import type { RechnungArt, RechnungDetail, RechnungSeite, RechnungStatus, RechnungZeile, Zahlweg } from '@/api/types';
import BeitraegeTabs from '@/components/BeitraegeTabs.vue';
import RuecklastschriftDialog from '@/components/RuecklastschriftDialog.vue';
import { POSTEN_STATUS_TEXT } from '@/api/sepa';
import { fmtDatum, fmtEuro, fmtTag, heuteIso, HERKUNFT_TEXT, ZAHLWEG_TEXT } from '@/format';
import { useAuthStore } from '@/stores/auth';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';

/**
 * Rechnungen: Entwürfe je Mitglied aus offenen Forderungen erzeugen, mit PDF-Vorschau prüfen, versenden (Mail über den
 * Postausgang, ohne Mailadresse Sammeldruck für die Post). Nummern werden erst beim Versand vergeben.
 */
const auth = useAuthStore();
const route = useRoute();
const router = useRouter();
// Beitrags- und Liegeplatzrechnungen sind getrennte Läufe (eigene Entwürfe, gleiche Prüfung und gleicher Versand).
const art = computed<RechnungArt>(() => (route.query.art === 'Liegeplatz' ? 'Liegeplatz' : 'Beitrag'));
const darf = computed(() => auth.hat('beitraege.bearbeiten'));
const jetzt = new Date().getFullYear();
const fehler = ref('');
const meldung = ref('');
const laeuft = ref(false);
const fortschritt = ref('');

const erzeugen = reactive({ jahr: jetzt });
const filter = reactive({ status: 'Entwurf' as RechnungStatus, jahr: (route.query.jahr ? Number(route.query.jahr) : jetzt) as number | '', suche: (route.query.suche as string) ?? '', seite: 1,
  zahlweg: '' as Zahlweg | '' });
// Liste „Lastschriften zum Einzug“ (CSV): fällige Lastschrift-Rechnungen bis zu diesem Tag.
const einzugBis = ref(new Date(Date.now() + 14 * 86_400_000).toISOString().slice(0, 10));
const seite = ref<RechnungSeite | null>(null);
const auswahl = ref<Set<string>>(new Set());
const aktuell = ref<RechnungDetail | null>(null);
const pdfUrl = ref('');
const postIds = ref<string[]>([]);
let timer: ReturnType<typeof setTimeout> | undefined;

const STATUS_TABS: { key: RechnungStatus; text: string }[] = [
  { key: 'Entwurf', text: 'Entwürfe' }, { key: 'Geprueft', text: 'Geprüft' }, { key: 'Versendet', text: 'Versendet' },
];
const zeilen = computed(() => seite.value?.eintraege ?? []);
const alleGewaehlt = computed(() => zeilen.value.length > 0 && zeilen.value.every((z) => auswahl.value.has(z.id)));
const gewaehlt = computed(() => zeilen.value.filter((z) => auswahl.value.has(z.id)));
const anzahl = (s: RechnungStatus) => seite.value?.zahlen[s] ?? 0;

async function laden() {
  fehler.value = '';
  try {
    seite.value = await api.rechnungen({ art: art.value, status: filter.status, jahr: filter.jahr || undefined, suche: filter.suche, seite: filter.seite,
      zahlweg: filter.zahlweg || undefined });
    auswahl.value = new Set([...auswahl.value].filter((id) => zeilen.value.some((z) => z.id === id)));
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

watch(() => [filter.status, filter.jahr, filter.zahlweg, art.value], () => { filter.seite = 1; schliessen(); auswahl.value = new Set(); postIds.value = []; meldung.value = ''; void laden(); });
watch(() => filter.seite, laden);
watch(() => filter.suche, () => { clearTimeout(timer); timer = setTimeout(() => { filter.seite = 1; void laden(); }, 250); });
onMounted(async () => {
  // Direkt geöffnet (vom Mitglied oder von der Forderung): passenden Reiter und Jahr wählen, Vorschau zeigen.
  const id = route.query.id as string | undefined;
  if (id) {
    try {
      const d = await api.rechnung(id);
      filter.status = d.status;
      filter.jahr = d.jahr;
      await laden();
      await oeffnen(id);
      void router.replace({ query: { ...route.query, id: undefined } });
      return;
    } catch { /* weiter mit Liste */ }
  }
  await laden();
});
onBeforeUnmount(() => { if (pdfUrl.value) URL.revokeObjectURL(pdfUrl.value); });

function umschalten(id: string) {
  const s = new Set(auswahl.value);
  if (s.has(id)) s.delete(id); else s.add(id);
  auswahl.value = s;
}

function alleUmschalten() {
  auswahl.value = alleGewaehlt.value ? new Set() : new Set(zeilen.value.filter((z) => z.status !== 'Versendet').map((z) => z.id));
}

/** Rücklastschrift an der Rechnung erfassen (gebuchte Lastschrift aus einem Lastschriftlauf). */
const rueckgabeOffen = ref(false);

async function rueckgabeFertig(r: { mandatUngueltig: boolean; warnung: boolean }) {
  rueckgabeOffen.value = false;
  meldung.value = 'Rücklastschrift gebucht – die Rechnung ist wieder offen und erscheint im Mahnwesen.'
    + (r.mandatUngueltig ? ' Mandat unbrauchbar, Mitglied zahlt jetzt per Überweisung.' : '')
    + (r.warnung ? ' Achtung: mindestens zwei Rücklastschriften in 12 Monaten.' : '');
  if (aktuell.value) await oeffnen(aktuell.value.id);
}

async function oeffnen(id: string) {
  fehler.value = '';
  rueckgabeOffen.value = false;
  try {
    const [d, b] = await Promise.all([api.rechnung(id), api.rechnungPdf(id)]);
    if (pdfUrl.value) URL.revokeObjectURL(pdfUrl.value);
    pdfUrl.value = URL.createObjectURL(b);
    aktuell.value = d;
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

function schliessen() {
  aktuell.value = null;
  if (pdfUrl.value) URL.revokeObjectURL(pdfUrl.value);
  pdfUrl.value = '';
}

/** Nächste Rechnung in der Liste nach der aktuellen (für „Prüfen & weiter“). */
function naechste(id: string): string | null {
  const i = zeilen.value.findIndex((z) => z.id === id);
  return zeilen.value[i + 1]?.id ?? null;
}

async function entwuerfe() {
  laeuft.value = true;
  fehler.value = '';
  meldung.value = '';
  try {
    const r = await api.rechnungsEntwuerfe(erzeugen.jahr, art.value);
    meldung.value = r.positionen === 0
      ? 'Keine offenen, noch nicht abgerechneten Forderungen gefunden.'
      : `${r.neu} Entwürfe erzeugt${r.ergaenzt ? `, ${r.ergaenzt} ergänzt` : ''} (${r.positionen} Positionen). Bitte prüfen.`;
    filter.status = 'Entwurf';
    filter.jahr = erzeugen.jahr;
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

async function pruefen(ids: string[], geprueft: boolean, weiter = false) {
  fehler.value = '';
  try {
    const next = weiter && aktuell.value ? naechste(aktuell.value.id) : null;
    await api.rechnungenPruefen(ids, geprueft);
    auswahl.value = new Set();
    await laden();
    if (next && zeilen.value.some((z) => z.id === next)) await oeffnen(next);
    else if (weiter && zeilen.value[0]) await oeffnen(zeilen.value[0].id);
    else if (aktuell.value && ids.includes(aktuell.value.id)) await oeffnen(aktuell.value.id).catch(schliessen);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function loeschen(r: RechnungDetail) {
  if (!window.confirm(`Entwurf für ${r.inhalt.name} löschen? Die Forderungen werden wieder frei und können neu abgerechnet werden.`)) return;
  try {
    await api.rechnungLoeschen(r.id);
    schliessen();
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

/** Versand in Paketen, damit der Fortschritt sichtbar bleibt; Nummern vergibt der Server. */
async function versenden(ids: string[] | 'geprueft') {
  const menge = ids === 'geprueft' ? anzahl('Geprueft') : ids.length;
  if (menge === 0) return;
  const liste = ids === 'geprueft' ? [] : zeilen.value.filter((z) => ids.includes(z.id));
  const post = liste.filter((z) => z.versandweg === 'Post').length;
  const text = ids === 'geprueft'
    ? `${menge} geprüfte Rechnungen jetzt versenden? Rechnungsnummern werden vergeben, der Inhalt wird eingefroren.`
    : `${menge} Rechnungen versenden (${menge - post} per E-Mail, ${post} per Post)? Rechnungsnummern werden vergeben, der Inhalt wird eingefroren.`;
  if (!window.confirm(text)) return;
  laeuft.value = true;
  fehler.value = '';
  meldung.value = '';
  postIds.value = [];
  let mail = 0, entfallen = 0, fertig = 0, ohneMandat = 0;
  try {
    if (ids === 'geprueft') {
      for (;;) {
        fortschritt.value = `Versende … ${fertig} von ${menge}`;
        const r = await api.rechnungenVersenden({ alleGeprueften: true, max: 20 });
        const n = r.perMail + r.perPost + r.entfallen;
        mail += r.perMail; entfallen += r.entfallen; ohneMandat += r.ohneMandat; postIds.value.push(...r.post); fertig += n;
        if (n === 0) break;
      }
    } else {
      for (let i = 0; i < ids.length; i += 20) {
        fortschritt.value = `Versende … ${i} von ${ids.length}`;
        const r = await api.rechnungenVersenden({ ids: ids.slice(i, i + 20) });
        mail += r.perMail; entfallen += r.entfallen; ohneMandat += r.ohneMandat; postIds.value.push(...r.post);
      }
    }
    meldung.value = `${mail} per E-Mail in den Postausgang gestellt, ${postIds.value.length} für den Postversand.`
      + (entfallen ? ` ${entfallen} entfielen (inzwischen bezahlt).` : '')
      + (ohneMandat ? ` ${ohneMandat} ohne nutzbares Lastschriftmandat gingen als Überweisung hinaus.` : '');
    auswahl.value = new Set();
    schliessen();
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
    fortschritt.value = '';
  }
}

async function druck(p: { ids?: string[]; jahr?: number }) {
  try {
    herunterladen(await api.rechnungenDruck({ ...p, art: art.value }), `Rechnungen-Postversand.pdf`);
  } catch (e) {
    fehler.value = (e as Error).message === 'Nicht gefunden.' ? 'Keine Rechnungen für den Postversand.' : (e as Error).message;
  }
}

async function zahlwegAendern(r: RechnungDetail, zahlweg: Zahlweg) {
  fehler.value = '';
  try {
    await api.rechnungZahlweg(r.id, zahlweg);
    await laden();
    await oeffnen(r.id);
  } catch (e) {
    fehler.value = (e as Error).message;
    await oeffnen(r.id);
  }
}

async function einzugCsv() {
  fehler.value = '';
  try {
    herunterladen(await api.lastschriftEinzugCsv({ bis: einzugBis.value || undefined }), `Lastschriften-bis-${einzugBis.value || heuteIso()}.csv`);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function pdfLaden(r: RechnungDetail) {
  herunterladen(await api.rechnungPdf(r.id), r.nummer ? `Rechnung-${r.nummer}.pdf` : `Rechnung-Entwurf-${r.inhalt.mitgliedsnummer}.pdf`);
}

function versandText(z: RechnungZeile) {
  return z.versandweg === 'Mail' ? '✉ E-Mail' : '🖨 Post';
}
</script>

<template>
  <div class="container wide">
    <h1 style="margin-bottom: .5rem">Beiträge<SeitenKnoepfe /></h1>
    <BeitraegeTabs />
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">
      {{ meldung }}
      <button v-if="postIds.length" class="btn small" type="button" style="margin-left: .5rem" @click="druck({ ids: postIds })">
        Druckdatei für Postversand ({{ postIds.length }})
      </button>
    </div>

    <div v-if="darf" class="card" style="margin-bottom: 1rem">
      <h2 style="margin-top: 0">{{ art === 'Liegeplatz' ? 'Liegeplatzrechnungen erzeugen' : 'Beitragsrechnungen erzeugen' }}</h2>
      <p v-if="art === 'Liegeplatz'" class="small muted" style="margin-top: 0">
        Die Gebühren nach Bootslänge werden unter <RouterLink to="/hafen?tab=abrechnung">Hafen → Abrechnung</RouterLink> berechnet; dort entstehen
        Forderungen und Entwürfe. Hier werden sie geprüft und versendet. „Entwürfe erzeugen“ nimmt zusätzlich offene Liegeplatz- und
        Winterlager-Forderungen auf, die noch auf keiner Rechnung stehen.
      </p>
      <p v-else class="small muted" style="margin-top: 0">
        Je Mitglied ein Entwurf über alle offenen, noch nicht abgerechneten Beitragsforderungen des Jahres (inkl. Arbeitsdienst-Ersatz).
        Entwürfe zeigen den aktuellen Stand; beim Versand werden Nummer, Datum und Inhalt festgeschrieben und das PDF archiviert.
      </p>
      <div class="row">
        <label for="ej" class="small">Jahr</label>
        <select id="ej" v-model.number="erzeugen.jahr" style="width: auto"><option v-for="j in [jetzt + 1, jetzt, jetzt - 1]" :key="j" :value="j">{{ j }}</option></select>
        <button class="btn" type="button" :disabled="laeuft" @click="entwuerfe">Entwürfe erzeugen</button>
      </div>
    </div>

    <nav class="tabs">
      <button v-for="t in STATUS_TABS" :key="t.key" type="button" :class="{ aktiv: filter.status === t.key }" @click="filter.status = t.key">
        {{ t.text }}<span class="zahl">{{ anzahl(t.key) }}</span>
      </button>
    </nav>
    <div class="row" style="margin-bottom: .75rem">
      <select v-model="filter.jahr" style="width: auto"><option value="">alle Jahre</option><option v-for="j in [jetzt + 1, jetzt, jetzt - 1, jetzt - 2]" :key="j" :value="j">{{ j }}</option></select>
      <input v-model="filter.suche" placeholder="Name oder Nummer" style="max-width: 16rem" />
      <select v-model="filter.zahlweg" style="width: auto" aria-label="Zahlweg">
        <option value="">alle Zahlwege</option><option value="Lastschrift">Lastschrift</option><option value="Ueberweisung">Überweisung</option>
      </select>
      <span class="spacer"></span>
      <button v-if="darf && filter.status === 'Geprueft' && anzahl('Geprueft')" class="btn" type="button" :disabled="laeuft" @click="versenden('geprueft')">
        Alle {{ anzahl('Geprueft') }} geprüften versenden
      </button>
      <button v-if="filter.status === 'Versendet'" class="btn secondary small" type="button" @click="druck({ jahr: filter.jahr || undefined })">
        Sammeldruck Postversand
      </button>
      <span v-if="darf && filter.status === 'Versendet'" class="row einzug">
        <label for="einzug-bis" class="small">Lastschriften fällig bis</label>
        <input id="einzug-bis" v-model="einzugBis" type="date" style="width: auto" />
        <button class="btn secondary small" type="button" title="Liste für das Online-Banking (enthält die vollständigen IBANs; wird protokolliert)" @click="einzugCsv">
          Einzugsliste (CSV)
        </button>
        <RouterLink class="btn small" to="/beitraege/lastschrift" title="SEPA-Datei (pain.008) für das Online-Banking, mit Status und Rücklastschriften">SEPA-Lastschriftlauf</RouterLink>
      </span>
    </div>
    <div v-if="fortschritt" class="alert info">{{ fortschritt }}</div>

    <div class="pruefung" :class="{ 'mit-vorschau': aktuell }">
      <div>
        <div class="table-wrap">
          <table>
            <thead>
              <tr>
                <th v-if="darf && filter.status !== 'Versendet'" style="width: 2rem"><input type="checkbox" :checked="alleGewaehlt" @change="alleUmschalten" /></th>
                <th v-if="filter.status === 'Versendet'">Nr.</th>
                <th>Mitglied</th><th class="zahl">Pos.</th><th class="zahl">{{ filter.status === 'Versendet' ? 'Betrag' : 'offen' }}</th><th>Versand</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="z in zeilen" :key="z.id" class="klickbar" :class="{ gewaehlt: aktuell?.id === z.id }" @click="oeffnen(z.id)">
                <td v-if="darf && filter.status !== 'Versendet'" @click.stop><input type="checkbox" :checked="auswahl.has(z.id)" @change="umschalten(z.id)" /></td>
                <td v-if="filter.status === 'Versendet'">{{ z.nummer }}</td>
                <td><strong>{{ z.name }}</strong> <span class="small muted">{{ z.mitgliedsnummer }}</span></td>
                <td class="zahl">{{ z.positionen || '' }}</td>
                <td class="zahl">{{ fmtEuro(z.betrag) }}</td>
                <td class="small" style="white-space: nowrap">
                  {{ versandText(z) }}
                  <span v-if="z.zahlweg === 'Lastschrift'" class="tag" title="Zahlweg SEPA-Lastschrift">Lastschrift</span>
                  <span v-if="z.mailStatus === 'Wartend'" class="tag warn">wartet</span>
                  <span v-else-if="z.mailStatus === 'Gesendet'" class="tag ok">gesendet</span>
                  <span v-else-if="z.mailStatus === 'Fehler'" class="tag bad">Fehler</span>
                </td>
              </tr>
              <tr v-if="zeilen.length === 0"><td colspan="6" class="muted">Keine Rechnungen.</td></tr>
            </tbody>
          </table>
        </div>
        <div v-if="seite && seite.seiten > 1" class="row" style="justify-content: center; margin-top: .75rem">
          <button class="btn secondary small" type="button" :disabled="filter.seite <= 1" @click="filter.seite--">← zurück</button>
          <span class="small">Seite {{ filter.seite }} von {{ seite.seiten }}</span>
          <button class="btn secondary small" type="button" :disabled="filter.seite >= seite.seiten" @click="filter.seite++">weiter →</button>
        </div>
        <div v-if="darf && gewaehlt.length" class="leiste row">
          <strong>{{ gewaehlt.length }} ausgewählt</strong>
          <span class="spacer"></span>
          <button v-if="filter.status === 'Entwurf'" class="btn secondary small" type="button" @click="pruefen(gewaehlt.map((z) => z.id), true)">Als geprüft markieren</button>
          <button v-if="filter.status === 'Geprueft'" class="btn secondary small" type="button" @click="pruefen(gewaehlt.map((z) => z.id), false)">Zurück auf Entwurf</button>
          <button class="btn small" type="button" :disabled="laeuft" @click="versenden(gewaehlt.map((z) => z.id))">Ausgewählte versenden</button>
        </div>
      </div>

      <div v-if="aktuell" class="card vorschau">
        <div class="row" style="justify-content: space-between">
          <div>
            <strong>{{ aktuell.inhalt.name }}</strong>
            <span class="small muted"> · {{ aktuell.nummer ? `Nr. ${aktuell.nummer}` : 'Entwurf' }} · {{ aktuell.versandweg === 'Mail' ? `✉ ${aktuell.inhalt.email}` : '🖨 Post (keine Mailadresse)' }}</span>
          </div>
          <button class="btn secondary small" type="button" @click="schliessen">✕</button>
        </div>
        <div class="small muted" style="margin: .3rem 0">
          {{ aktuell.inhalt.positionen.length }} Position(en):
          <span v-for="(p, i) in aktuell.inhalt.positionen" :key="i">{{ i ? ', ' : '' }}{{ HERKUNFT_TEXT[p.herkunft] }} {{ fmtEuro(p.betrag - p.bezahlt) }}</span>
          · zu zahlen <strong>{{ fmtEuro(aktuell.offen) }}</strong>
          <template v-if="aktuell.geprueftVon"> · geprüft von {{ aktuell.geprueftVon }}</template>
          <template v-if="aktuell.versendetAm"> · versendet {{ fmtDatum(aktuell.versendetAm) }}, fällig {{ fmtTag(aktuell.inhalt.faellig) }}</template>
        </div>
        <div v-if="aktuell.mailFehler" class="alert error small">Mail: {{ aktuell.mailFehler }}</div>
        <div class="row small" style="margin-bottom: .4rem">
          <label for="rz">Zahlweg</label>
          <select v-if="darf && aktuell.status !== 'Versendet'" id="rz" :value="aktuell.zahlweg" style="width: auto"
            @change="zahlwegAendern(aktuell, ($event.target as HTMLSelectElement).value as Zahlweg)">
            <option value="Ueberweisung">Überweisung</option><option value="Lastschrift">Lastschrift</option>
          </select>
          <strong v-else id="rz">{{ ZAHLWEG_TEXT[aktuell.inhalt.zahlweg] }}</strong>
          <span v-if="aktuell.inhalt.lastschrift" class="muted">Mandat {{ aktuell.inhalt.lastschrift.mandatsreferenz }} · {{ aktuell.inhalt.lastschrift.ibanMaskiert }}
            · Einzug {{ fmtTag(aktuell.inhalt.faellig) }}</span>
        </div>
        <div v-if="aktuell.lastschriftHinweis" class="alert warn small">{{ aktuell.lastschriftHinweis }}</div>
        <div v-if="aktuell.einzug" class="small" style="margin-bottom: .5rem">
          Lastschriftlauf <RouterLink to="/beitraege/lastschrift">{{ aktuell.einzug.msgId }}</RouterLink> · Einzug {{ fmtTag(aktuell.einzug.einzugsdatum) }}
          · {{ fmtEuro(aktuell.einzug.betrag) }} · <strong>{{ POSTEN_STATUS_TEXT[aktuell.einzug.status] }}</strong>
          <template v-if="aktuell.einzug.rueckgabeGrund"> ({{ fmtTag(aktuell.einzug.rueckgabeAm!) }}: {{ aktuell.einzug.rueckgabeGrund }} – {{ aktuell.einzug.rueckgabeText }})</template>
          <button v-if="darf && aktuell.einzug.status === 'Gebucht' && !rueckgabeOffen" class="btn secondary small" type="button" style="margin-left: .4rem"
            @click="rueckgabeOffen = true">Rücklastschrift…</button>
          <RuecklastschriftDialog v-if="rueckgabeOffen" :end-to-end-id="aktuell.einzug.endToEndId" :betrag="aktuell.einzug.betrag" :name="aktuell.inhalt.name"
            @fertig="rueckgabeFertig" @abbrechen="rueckgabeOffen = false" />
        </div>
        <div class="row" style="margin-bottom: .5rem">
          <template v-if="darf && aktuell.status === 'Entwurf'">
            <button class="btn small" type="button" @click="pruefen([aktuell.id], true, true)">✓ Geprüft &amp; weiter</button>
            <button class="btn danger small" type="button" @click="loeschen(aktuell)">Entwurf löschen</button>
          </template>
          <template v-if="darf && aktuell.status === 'Geprueft'">
            <button class="btn secondary small" type="button" @click="pruefen([aktuell.id], false)">Zurück auf Entwurf</button>
            <button class="btn small" type="button" :disabled="laeuft" @click="versenden([aktuell.id])">Jetzt versenden</button>
          </template>
          <button class="btn secondary small" type="button" @click="pdfLaden(aktuell)">PDF herunterladen</button>
        </div>
        <iframe v-if="pdfUrl" :src="pdfUrl" title="Rechnung"></iframe>
      </div>
    </div>
  </div>
</template>
