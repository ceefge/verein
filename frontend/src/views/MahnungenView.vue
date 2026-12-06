<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, reactive, ref, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { api, herunterladen } from '@/api/client';
import type { MahnDetail, MahnSeite, MahnStatus, MahnVorschlag, MahnZeile } from '@/api/types';
import BeitraegeTabs from '@/components/BeitraegeTabs.vue';
import { fmtDatum, fmtEuro, fmtTag, MAHNSTUFE } from '@/format';
import { useAuthStore } from '@/stores/auth';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';

/**
 * Mahnungen: Der Mahnlauf erzeugt Mahnvorschläge für überfällige Forderungen (nächste Stufe je Mitglied). Vorschläge
 * werden mit PDF-Vorschau geprüft und versendet (Mail über den Postausgang, ohne Mailadresse Sammeldruck für die Post).
 */
const auth = useAuthStore();
const route = useRoute();
const router = useRouter();
const darf = computed(() => auth.hat('beitraege.bearbeiten'));
const fehler = ref('');
const meldung = ref('');
const laeuft = ref(false);
const fortschritt = ref('');

const filter = reactive({ status: 'Vorschlag' as MahnStatus, suche: '', seite: 1 });
const seite = ref<MahnSeite | null>(null);
const auswahl = ref<Set<string>>(new Set());
const aktuell = ref<MahnDetail | null>(null);
const pdfUrl = ref('');
const postIds = ref<string[]>([]);
const vorschau = ref<MahnVorschlag[] | null>(null);
let timer: ReturnType<typeof setTimeout> | undefined;

const STATUS_TABS: { key: MahnStatus; text: string }[] = [
  { key: 'Vorschlag', text: 'Mahnvorschläge' }, { key: 'Geprueft', text: 'Geprüft' }, { key: 'Versendet', text: 'Versendet' },
];
const zeilen = computed(() => seite.value?.eintraege ?? []);
const alleGewaehlt = computed(() => zeilen.value.length > 0 && zeilen.value.every((z) => auswahl.value.has(z.id)));
const gewaehlt = computed(() => zeilen.value.filter((z) => auswahl.value.has(z.id)));
const anzahl = (s: MahnStatus) => seite.value?.zahlen[s] ?? 0;
const vorschauSumme = computed(() => (vorschau.value ?? []).reduce((a, v) => a + v.offen + v.gebuehr, 0));

async function laden() {
  fehler.value = '';
  try {
    seite.value = await api.mahnungen({ status: filter.status, suche: filter.suche, seite: filter.seite });
    auswahl.value = new Set([...auswahl.value].filter((id) => zeilen.value.some((z) => z.id === id)));
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

watch(() => filter.status, () => { filter.seite = 1; schliessen(); auswahl.value = new Set(); postIds.value = []; void laden(); });
watch(() => filter.seite, laden);
watch(() => filter.suche, () => { clearTimeout(timer); timer = setTimeout(() => { filter.seite = 1; void laden(); }, 250); });
onBeforeUnmount(() => { if (pdfUrl.value) URL.revokeObjectURL(pdfUrl.value); });

onMounted(async () => {
  // Direkt geöffnet (z. B. vom Mitglied oder der Forderung): passenden Reiter wählen und Vorschau zeigen.
  const id = route.query.id as string | undefined;
  if (id) {
    try {
      const d = await api.mahnung(id);
      filter.status = d.status;
      await laden();
      await oeffnen(id);
      void router.replace({ query: {} });
      return;
    } catch { /* weiter mit Liste */ }
  }
  await laden();
});

function umschalten(id: string) {
  const s = new Set(auswahl.value);
  if (s.has(id)) s.delete(id); else s.add(id);
  auswahl.value = s;
}

function alleUmschalten() {
  auswahl.value = alleGewaehlt.value ? new Set() : new Set(zeilen.value.filter((z) => z.status !== 'Versendet').map((z) => z.id));
}

async function oeffnen(id: string) {
  fehler.value = '';
  try {
    const [d, b] = await Promise.all([api.mahnung(id), api.mahnPdf(id)]);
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

function naechste(id: string): string | null {
  const i = zeilen.value.findIndex((z) => z.id === id);
  return zeilen.value[i + 1]?.id ?? null;
}

async function mahnlauf(speichern: boolean) {
  laeuft.value = true;
  fehler.value = '';
  meldung.value = '';
  try {
    const r = await api.mahnLauf(speichern);
    if (speichern) {
      vorschau.value = null;
      meldung.value = r.erzeugt ? `${r.erzeugt} Mahnvorschläge erzeugt. Bitte prüfen und versenden.` : 'Keine neuen Mahnvorschläge.';
      filter.status = 'Vorschlag';
      await laden();
    } else {
      vorschau.value = r.vorschlaege;
    }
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
    await api.mahnPruefen(ids, geprueft);
    auswahl.value = new Set();
    await laden();
    if (next && zeilen.value.some((z) => z.id === next)) await oeffnen(next);
    else if (weiter && zeilen.value[0]) await oeffnen(zeilen.value[0].id);
    else if (aktuell.value && ids.includes(aktuell.value.id)) schliessen();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function loeschen(m: MahnDetail) {
  if (!window.confirm(`Mahnvorschlag für ${m.inhalt.name} verwerfen? Die Posten können später erneut gemahnt werden.`)) return;
  try {
    await api.mahnLoeschen(m.id);
    schliessen();
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function versenden(ids: string[] | 'geprueft') {
  const menge = ids === 'geprueft' ? anzahl('Geprueft') : ids.length;
  if (menge === 0) return;
  if (!window.confirm(`${menge} Mahnung(en) jetzt versenden? Datum, Frist und Gebühr werden festgeschrieben; Mahngebühren werden als Forderung angelegt.`)) return;
  laeuft.value = true;
  fehler.value = '';
  meldung.value = '';
  postIds.value = [];
  let mail = 0, entfallen = 0, fertig = 0;
  try {
    if (ids === 'geprueft') {
      for (;;) {
        fortschritt.value = `Versende … ${fertig} von ${menge}`;
        const r = await api.mahnVersenden({ alleGeprueften: true, max: 20 });
        const n = r.perMail + r.perPost + r.entfallen;
        mail += r.perMail; entfallen += r.entfallen; postIds.value.push(...r.post); fertig += n;
        if (n === 0) break;
      }
    } else {
      for (let i = 0; i < ids.length; i += 20) {
        fortschritt.value = `Versende … ${i} von ${ids.length}`;
        const r = await api.mahnVersenden({ ids: ids.slice(i, i + 20) });
        mail += r.perMail; entfallen += r.entfallen; postIds.value.push(...r.post);
      }
    }
    meldung.value = `${mail} per E-Mail in den Postausgang gestellt, ${postIds.value.length} für den Postversand.`
      + (entfallen ? ` ${entfallen} entfielen (inzwischen bezahlt).` : '');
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

async function druck(ids: string[]) {
  try {
    herunterladen(await api.mahnDruck(ids), 'Mahnungen-Postversand.pdf');
  } catch (e) {
    fehler.value = (e as Error).message === 'Nicht gefunden.' ? 'Keine Mahnungen für den Postversand.' : (e as Error).message;
  }
}

async function pdfLaden(m: MahnDetail) {
  herunterladen(await api.mahnPdf(m.id), `${MAHNSTUFE[m.stufe]}-${m.inhalt.mitgliedsnummer}.pdf`);
}

function versandText(z: MahnZeile) {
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
      <button v-if="postIds.length" class="btn small" type="button" style="margin-left: .5rem" @click="druck(postIds)">
        Druckdatei für Postversand ({{ postIds.length }})
      </button>
    </div>

    <div v-if="darf" class="card" style="margin-bottom: 1rem">
      <h2 style="margin-top: 0">Mahnlauf</h2>
      <p class="small muted" style="margin-top: 0">
        Sucht überfällige, offene Forderungen (Fälligkeit plus Karenz verstrichen) und schlägt je Mitglied die nächste Stufe vor:
        Zahlungserinnerung → 1. Mahnung → 2. Mahnung, mit Mindestabstand zwischen den Stufen. Forderungen aus noch nicht versendeten
        Rechnungsentwürfen werden nicht gemahnt. Einzelne Mahnungen lassen sich auch am Mitglied oder an der Forderung erzeugen.
      </p>
      <div class="row">
        <button class="btn secondary" type="button" :disabled="laeuft" @click="mahnlauf(false)">Vorschau</button>
        <button v-if="vorschau && vorschau.length" class="btn" type="button" :disabled="laeuft" @click="mahnlauf(true)">{{ vorschau.length }} Mahnvorschläge erzeugen</button>
        <span v-if="vorschau && !vorschau.length" class="muted small">Derzeit nichts zu mahnen.</span>
      </div>
      <div v-if="vorschau && vorschau.length" class="table-wrap" style="margin-top: .75rem; max-height: 22rem; overflow: auto">
        <table>
          <thead><tr><th>Mitglied</th><th>Stufe</th><th class="zahl">Posten</th><th class="zahl">offen</th><th class="zahl">Gebühr</th></tr></thead>
          <tbody>
            <tr v-for="v in vorschau" :key="v.mitgliedId">
              <td><RouterLink :to="`/mitglieder/${v.mitgliedId}?tab=beitraege`">{{ v.name }}</RouterLink> <span class="small muted">{{ v.mitgliedsnummer }}</span></td>
              <td><span class="tag" :class="v.stufe >= 2 ? 'bad' : 'warn'">{{ MAHNSTUFE[v.stufe] }}</span></td>
              <td class="zahl">{{ v.positionen }}</td>
              <td class="zahl">{{ fmtEuro(v.offen) }}</td>
              <td class="zahl">{{ v.gebuehr ? fmtEuro(v.gebuehr) : '' }}</td>
            </tr>
          </tbody>
          <tfoot><tr><th colspan="3">gesamt</th><th class="zahl" colspan="2">{{ fmtEuro(vorschauSumme) }}</th></tr></tfoot>
        </table>
      </div>
    </div>

    <nav class="tabs">
      <button v-for="t in STATUS_TABS" :key="t.key" type="button" :class="{ aktiv: filter.status === t.key }" @click="filter.status = t.key">
        {{ t.text }}<span class="zahl">{{ anzahl(t.key) }}</span>
      </button>
    </nav>
    <div class="row" style="margin-bottom: .75rem">
      <input v-model="filter.suche" placeholder="Name oder Nummer" style="max-width: 16rem" />
      <span class="spacer"></span>
      <button v-if="darf && filter.status === 'Geprueft' && anzahl('Geprueft')" class="btn" type="button" :disabled="laeuft" @click="versenden('geprueft')">
        Alle {{ anzahl('Geprueft') }} geprüften versenden
      </button>
      <button v-if="filter.status === 'Versendet'" class="btn secondary small" type="button" @click="druck([])">Sammeldruck Postversand (30 Tage)</button>
    </div>
    <div v-if="fortschritt" class="alert info">{{ fortschritt }}</div>

    <div class="pruefung" :class="{ 'mit-vorschau': aktuell }">
      <div>
        <div class="table-wrap">
          <table>
            <thead>
              <tr>
                <th v-if="darf && filter.status !== 'Versendet'" style="width: 2rem"><input type="checkbox" :checked="alleGewaehlt" @change="alleUmschalten" /></th>
                <th>Mitglied</th><th>Stufe</th><th class="zahl">Posten</th><th class="zahl">Betrag</th>
                <th v-if="filter.status === 'Versendet'">Frist</th><th>Versand</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="z in zeilen" :key="z.id" class="klickbar" :class="{ gewaehlt: aktuell?.id === z.id }" @click="oeffnen(z.id)">
                <td v-if="darf && filter.status !== 'Versendet'" @click.stop><input type="checkbox" :checked="auswahl.has(z.id)" @change="umschalten(z.id)" /></td>
                <td><strong>{{ z.name }}</strong> <span class="small muted">{{ z.mitgliedsnummer }}</span></td>
                <td><span class="tag" :class="z.stufe >= 2 ? 'bad' : 'warn'">{{ MAHNSTUFE[z.stufe] }}</span></td>
                <td class="zahl">{{ z.positionen }}</td>
                <td class="zahl">{{ fmtEuro(z.betrag) }}</td>
                <td v-if="filter.status === 'Versendet'" class="small">{{ z.frist ? fmtTag(z.frist) : '' }}</td>
                <td class="small" style="white-space: nowrap">
                  {{ versandText(z) }}
                  <span v-if="z.mailStatus === 'Wartend'" class="tag warn">wartet</span>
                  <span v-else-if="z.mailStatus === 'Gesendet'" class="tag ok">gesendet</span>
                  <span v-else-if="z.mailStatus === 'Fehler'" class="tag bad">Fehler</span>
                </td>
              </tr>
              <tr v-if="zeilen.length === 0"><td colspan="7" class="muted">Keine Mahnungen.</td></tr>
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
          <button v-if="filter.status === 'Vorschlag'" class="btn secondary small" type="button" @click="pruefen(gewaehlt.map((z) => z.id), true)">Als geprüft markieren</button>
          <button v-if="filter.status === 'Geprueft'" class="btn secondary small" type="button" @click="pruefen(gewaehlt.map((z) => z.id), false)">Zurück auf Vorschlag</button>
          <button class="btn small" type="button" :disabled="laeuft" @click="versenden(gewaehlt.map((z) => z.id))">Ausgewählte versenden</button>
        </div>
      </div>

      <div v-if="aktuell" class="card vorschau">
        <div class="row" style="justify-content: space-between">
          <div>
            <strong>{{ aktuell.inhalt.name }}</strong>
            <span class="small muted"> · {{ MAHNSTUFE[aktuell.stufe] }} · {{ aktuell.versandweg === 'Mail' ? `✉ ${aktuell.inhalt.email}` : '🖨 Post (keine Mailadresse)' }}</span>
          </div>
          <button class="btn secondary small" type="button" @click="schliessen">✕</button>
        </div>
        <div class="small muted" style="margin: .3rem 0">
          {{ aktuell.inhalt.positionen.length }} Posten · offen {{ fmtEuro(aktuell.inhalt.offen) }}
          <template v-if="aktuell.inhalt.gebuehr"> + Gebühr {{ fmtEuro(aktuell.inhalt.gebuehr) }}</template>
          · zu zahlen <strong>{{ fmtEuro(aktuell.inhalt.summe) }}</strong> bis {{ fmtTag(aktuell.inhalt.frist) }}
          <template v-if="aktuell.geprueftVon"> · geprüft von {{ aktuell.geprueftVon }}</template>
          <template v-if="aktuell.versendetAm"> · versendet {{ fmtDatum(aktuell.versendetAm) }}</template>
          · <RouterLink :to="`/mitglieder/${aktuell.mitgliedId}?tab=beitraege`">Mitglied</RouterLink>
        </div>
        <div v-if="aktuell.mailFehler" class="alert error small">Mail: {{ aktuell.mailFehler }}</div>
        <div class="row" style="margin-bottom: .5rem">
          <template v-if="darf && aktuell.status === 'Vorschlag'">
            <button class="btn small" type="button" @click="pruefen([aktuell.id], true, true)">✓ Geprüft &amp; weiter</button>
            <button class="btn danger small" type="button" @click="loeschen(aktuell)">Verwerfen</button>
          </template>
          <template v-if="darf && aktuell.status === 'Geprueft'">
            <button class="btn secondary small" type="button" @click="pruefen([aktuell.id], false)">Zurück auf Vorschlag</button>
            <button class="btn small" type="button" :disabled="laeuft" @click="versenden([aktuell.id])">Jetzt versenden</button>
          </template>
          <button class="btn secondary small" type="button" @click="pdfLaden(aktuell)">PDF herunterladen</button>
        </div>
        <iframe v-if="pdfUrl" :src="pdfUrl" title="Mahnung"></iframe>
      </div>
    </div>
  </div>
</template>
