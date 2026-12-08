<script setup lang="ts">
import { computed, nextTick, onMounted, reactive, ref, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { api, herunterladen } from '@/api/client';
import type { Anlage, Bereich, BereichKurz, MitgliedListe, Platz, Platzart, Warteeintrag } from '@/api/types';
import HafenAbrechnung from '@/components/HafenAbrechnung.vue';
import HafenLageplan from '@/components/HafenLageplan.vue';
import MitgliedSuche from '@/components/MitgliedSuche.vue';
import { fmtTag, fmtZahl, heuteIso, PLATZART_TEXT } from '@/format';
import { useAuthStore } from '@/stores/auth';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';

const auth = useAuthStore();
const route = useRoute();
const router = useRouter();
const darf = computed(() => auth.hat('hafen.bearbeiten'));
const fehler = ref('');
const meldung = ref('');

const darfAbrechnung = computed(() => auth.hat('beitraege.lesen'));
/** Namen der Platzsuchenden: nur mit „Mitglieder lesen“ (Hafen lesen haben alle). */
const darfWarteliste = computed(() => auth.hat('mitglieder.lesen'));
const tab = computed({
  get: () => {
    const t = route.query.tab as string;
    if (t === 'abrechnung') return darfAbrechnung.value ? t : 'plaetze';
    if (t === 'warteliste') return darfWarteliste.value ? t : 'plaetze';
    return 'plaetze';
  },
  set: (t: string) => void router.replace({ query: { tab: t === 'plaetze' ? undefined : t } }),
});

// ---------- Plätze ----------
const anlage = ref<Anlage>('Hafen');
const ansicht = ref<'plan' | 'kacheln'>((localStorage.getItem('verein.hafen.ansicht') as 'plan' | 'kacheln') ?? 'plan');
watch(ansicht, (a) => localStorage.setItem('verein.hafen.ansicht', a));
const stichtag = ref(heuteIso());
const bereiche = ref<Bereich[]>([]);
const bereichListe = ref<BereichKurz[]>([]);
const alle = computed(() => bereiche.value.flatMap((b) => b.plaetze));
const zahlen = computed(() => ({
  gesamt: alle.value.length,
  belegt: alle.value.filter((p) => p.belegung).length,
  gesperrt: alle.value.filter((p) => p.gesperrt).length,
  frei: alle.value.filter((p) => !p.belegung && !p.gesperrt).length,
}));

async function ladePlaetze() {
  fehler.value = '';
  try {
    bereiche.value = await api.plaetze(anlage.value, stichtag.value);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

watch([anlage, stichtag], ladePlaetze);

function klasse(p: Platz) {
  return p.gesperrt ? 'gesperrt' : p.belegung ? 'belegt' : '';
}

function titel(p: Platz) {
  const teile = [`max. ${fmtZahl(p.maxLaenge)} × ${fmtZahl(p.maxBreite)} m`, PLATZART_TEXT[p.platzart]];
  if (p.wassertiefe !== null) teile.push(`Tiefe ${fmtZahl(p.wassertiefe)} m${p.faelltTrocken ? ', fällt trocken' : ''}`);
  if (p.strom) teile.push('Strom');
  if (p.wasser) teile.push('Wasser');
  if (p.bemerkung) teile.push(p.bemerkung);
  return teile.join(' · ');
}

const neuerPlatz = reactive({ offen: false, bereichId: '', nummer: '', platzart: 'Ausleger' as Platzart, maxLaenge: 10, maxBreite: 3.5, wassertiefe: 2 as number | null });

async function platzAnlegen() {
  fehler.value = '';
  try {
    const r = await api.platzAnlegen({
      bereichId: neuerPlatz.bereichId, nummer: neuerPlatz.nummer, platzart: neuerPlatz.platzart, maxLaenge: neuerPlatz.maxLaenge,
      maxBreite: neuerPlatz.maxBreite, wassertiefe: anlage.value === 'Hafen' ? neuerPlatz.wassertiefe : null, faelltTrocken: false,
      strom: false, wasser: false, gesperrt: false, bemerkung: '', version: 0,
    });
    await router.push(`/hafen/platz/${r.id}`);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

// ---------- Belegungsliste (PDF) ----------
const pdfInhalt = ref<'liste' | 'beides' | 'grafik'>((localStorage.getItem('verein.hafen.pdf') as 'liste' | 'beides' | 'grafik') ?? 'beides');
watch(pdfInhalt, (v) => localStorage.setItem('verein.hafen.pdf', v));
const pdfLaeuft = ref(false);
const exportPlan = ref(false);
const exportRef = ref<{ svgExport: () => string } | null>(null);

async function belegungPdf() {
  fehler.value = '';
  pdfLaeuft.value = true;
  try {
    let svg: string | null = null;
    if (pdfInhalt.value !== 'liste') {
      // Eigene, unsichtbare Lageplan-Instanz: funktioniert auch, wenn gerade die Liste angezeigt wird.
      exportPlan.value = true;
      await nextTick();
      svg = exportRef.value?.svgExport() ?? null;
    }
    const name = `Belegung-${anlage.value}-${stichtag.value}.pdf`;
    herunterladen(await api.belegungPdf(anlage.value, stichtag.value, pdfInhalt.value, svg), name);
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    exportPlan.value = false;
    pdfLaeuft.value = false;
  }
}

// ---------- Warteliste ----------
const warteAnlage = ref<Anlage>('Hafen');
const warteliste = ref<Warteeintrag[]>([]);
const warteForm = reactive({ offen: false, mitglied: null as MitgliedListe | null, eingang: heuteIso(), wunschLaenge: null as number | null,
  wunschBreite: null as number | null, wunschTiefgang: null as number | null, bemerkung: '' });

async function ladeWarteliste() {
  try {
    warteliste.value = await api.warteliste(warteAnlage.value);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

watch(warteAnlage, ladeWarteliste);

async function warteAnlegen() {
  if (!warteForm.mitglied) return;
  fehler.value = '';
  try {
    await api.warteAnlegen({ mitgliedId: warteForm.mitglied.id, anlage: warteAnlage.value, eingang: warteForm.eingang, wunschLaenge: warteForm.wunschLaenge,
      wunschBreite: warteForm.wunschBreite, wunschTiefgang: warteForm.wunschTiefgang, bemerkung: warteForm.bemerkung });
    warteForm.offen = false;
    warteForm.mitglied = null;
    await ladeWarteliste();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function zurueckziehen(w: Warteeintrag) {
  try {
    await api.warteStatus(w.id, 'Zurueckgezogen');
    meldung.value = `${w.name} von der Warteliste genommen.`;
    await ladeWarteliste();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

onMounted(async () => {
  bereichListe.value = await api.bereiche().catch(() => []);
  await Promise.all([ladePlaetze(), darfWarteliste.value ? ladeWarteliste() : Promise.resolve()]);
});
</script>

<template>
  <div class="container">
    <h1>Liegeplätze &amp; Hafen<SeitenKnoepfe /></h1>
    <nav class="tabs">
      <button type="button" :class="{ aktiv: tab === 'plaetze' }" @click="tab = 'plaetze'">Plätze</button>
      <button v-if="darfWarteliste" type="button" :class="{ aktiv: tab === 'warteliste' }" @click="tab = 'warteliste'">Warteliste<span class="zahl">{{ warteliste.length }}</span></button>
      <button v-if="darfAbrechnung" type="button" :class="{ aktiv: tab === 'abrechnung' }" @click="tab = 'abrechnung'">Abrechnung</button>
    </nav>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>

    <!-- Plätze -->
    <template v-if="tab === 'plaetze'">
      <div class="row" style="margin-bottom: .75rem">
        <button type="button" class="btn small" :class="{ secondary: anlage !== 'Hafen' }" @click="anlage = 'Hafen'">Hafen</button>
        <button type="button" class="btn small" :class="{ secondary: anlage !== 'Winterlager' }" @click="anlage = 'Winterlager'">Winterlager</button>
        <label for="st" style="margin: 0 0 0 1rem">Stichtag</label>
        <input id="st" v-model="stichtag" type="date" style="width: auto" />
        <span class="spacer"></span>
        <button v-if="darf" type="button" class="btn secondary small" @click="neuerPlatz.offen = !neuerPlatz.offen">Neuer Platz</button>
      </div>
      <form v-if="neuerPlatz.offen" class="card" style="margin-bottom: 1rem" @submit.prevent="platzAnlegen">
        <div class="fields">
          <div class="field">
            <label for="pb">Steg / Bereich</label>
            <select id="pb" v-model="neuerPlatz.bereichId" required>
              <option v-for="b in bereichListe.filter((x) => x.anlage === anlage)" :key="b.id" :value="b.id">{{ b.name }}</option>
            </select>
          </div>
          <div class="field"><label for="pn">Nummer</label><input id="pn" v-model="neuerPlatz.nummer" required maxlength="20" /></div>
          <div class="field">
            <label for="pa">Art</label>
            <select id="pa" v-model="neuerPlatz.platzart"><option v-for="(t, k) in PLATZART_TEXT" :key="k" :value="k">{{ t }}</option></select>
          </div>
          <div class="field"><label for="pl">max. Länge (m)</label><input id="pl" v-model.number="neuerPlatz.maxLaenge" type="number" step="0.1" min="1" required /></div>
          <div class="field"><label for="pbr">max. Breite (m)</label><input id="pbr" v-model.number="neuerPlatz.maxBreite" type="number" step="0.1" min="1" required /></div>
          <div v-if="anlage === 'Hafen'" class="field"><label for="pt">Wassertiefe MNW (m)</label><input id="pt" v-model.number="neuerPlatz.wassertiefe" type="number" step="0.1" /></div>
        </div>
        <button class="btn small" type="submit">Anlegen</button>
      </form>
      <div class="kennzahlen">
        <div class="kennzahl"><div class="wert">{{ zahlen.gesamt }}</div><div class="name">Plätze</div></div>
        <div class="kennzahl"><div class="wert">{{ zahlen.belegt }}</div><div class="name">belegt am {{ fmtTag(stichtag) }}</div></div>
        <div class="kennzahl"><div class="wert ok">{{ zahlen.frei }}</div><div class="name">frei</div></div>
        <div class="kennzahl"><div class="wert bad">{{ zahlen.gesperrt }}</div><div class="name">gesperrt</div></div>
      </div>
      <div v-if="ansicht === 'kacheln'" class="legende" style="margin-bottom: .75rem">
        <span style="--c: var(--ok)">frei</span><span style="--c: var(--navy)">belegt</span><span style="--c: var(--bad)">gesperrt</span>
        <span class="spacer"></span>
      </div>
      <div class="row" style="margin-bottom: .75rem">
        <button type="button" class="btn small" :class="{ secondary: ansicht !== 'plan' }" @click="ansicht = 'plan'">Lageplan</button>
        <button type="button" class="btn small" :class="{ secondary: ansicht !== 'kacheln' }" @click="ansicht = 'kacheln'">Liste</button>
        <span class="small muted">Klick auf einen Platz öffnet Belegung und Details.</span>
        <span class="spacer"></span>
        <select v-model="pdfInhalt" style="width: auto" aria-label="Inhalt der Belegungsliste">
          <option value="liste">nur Liste</option><option value="beides">Liste mit Lageplan</option><option value="grafik">nur Lageplan</option>
        </select>
        <button type="button" class="btn secondary small" :disabled="pdfLaeuft" @click="belegungPdf">Belegungsliste (PDF)</button>
      </div>
      <div v-if="exportPlan" aria-hidden="true" style="position: absolute; left: -20000px; top: 0; width: 1400px">
        <HafenLageplan ref="exportRef" :bereiche="bereiche" :anlage="anlage" />
      </div>
      <HafenLageplan v-if="ansicht === 'plan'" :bereiche="bereiche" :anlage="anlage" @waehlen="(id) => router.push(`/hafen/platz/${id}`)" />
      <section v-for="b in (ansicht === 'kacheln' ? bereiche : [])" :key="b.id" class="steg">
        <h3>{{ b.name }} <span class="small muted">· {{ b.plaetze.filter((p) => p.belegung).length }}/{{ b.plaetze.length }} belegt</span></h3>
        <p v-if="b.plaetze.length === 0" class="small muted">Keine Plätze.</p>
        <div class="plaetze">
          <button v-for="p in b.plaetze" :key="p.id" type="button" class="platz" :class="klasse(p)" :title="titel(p)" @click="router.push(`/hafen/platz/${p.id}`)">
            <div><span class="nr">{{ p.nummer }}</span> <span class="muted">{{ fmtZahl(p.maxLaenge) }} m</span></div>
            <template v-if="p.belegung">
              <div><strong>{{ p.belegung.boot }}</strong></div>
              <div class="muted">{{ p.belegung.eigner }}</div>
            </template>
            <div v-else-if="p.gesperrt" class="muted">gesperrt</div>
            <div v-else class="muted">frei</div>
          </button>
        </div>
      </section>
    </template>

    <!-- Warteliste -->
    <template v-if="tab === 'warteliste'">
      <div class="row" style="margin-bottom: .75rem">
        <button type="button" class="btn small" :class="{ secondary: warteAnlage !== 'Hafen' }" @click="warteAnlage = 'Hafen'">Liegeplatz</button>
        <button type="button" class="btn small" :class="{ secondary: warteAnlage !== 'Winterlager' }" @click="warteAnlage = 'Winterlager'">Winterlager</button>
        <span class="spacer"></span>
        <button v-if="darf" type="button" class="btn small" @click="warteForm.offen = !warteForm.offen">Eintrag hinzufügen</button>
      </div>
      <p class="small muted">Reihenfolge nach Eingangsdatum. Wird einem Mitglied ein Saisonplatz vergeben, ist sein Eintrag automatisch erledigt.</p>
      <form v-if="warteForm.offen" class="card" style="margin-bottom: 1rem" @submit.prevent="warteAnlegen">
        <div class="field">
          <label>Mitglied</label>
          <div v-if="warteForm.mitglied" class="row"><strong>{{ warteForm.mitglied.vorname }} {{ warteForm.mitglied.nachname }}</strong>
            <button class="link small" type="button" @click="warteForm.mitglied = null">ändern</button></div>
          <MitgliedSuche v-else @waehlen="(m) => (warteForm.mitglied = m)" />
        </div>
        <div class="fields">
          <div class="field"><label for="we">Eingang</label><input id="we" v-model="warteForm.eingang" type="date" required /></div>
          <div class="field"><label for="wl">Länge (m)</label><input id="wl" v-model.number="warteForm.wunschLaenge" type="number" step="0.1" /></div>
          <div class="field"><label for="wb">Breite (m)</label><input id="wb" v-model.number="warteForm.wunschBreite" type="number" step="0.1" /></div>
          <div class="field"><label for="wt">Tiefgang (m)</label><input id="wt" v-model.number="warteForm.wunschTiefgang" type="number" step="0.1" /></div>
        </div>
        <div class="field"><label for="wbm">Bemerkung</label><input id="wbm" v-model="warteForm.bemerkung" maxlength="500" /></div>
        <button class="btn small" type="submit" :disabled="!warteForm.mitglied">Aufnehmen</button>
      </form>
      <div class="table-wrap">
        <table>
          <thead><tr><th>Rang</th><th>Mitglied</th><th>seit</th><th class="zahl">Wunsch L × B × T</th><th>Boot</th><th>Bemerkung</th><th v-if="darf"></th></tr></thead>
          <tbody>
            <tr v-for="w in warteliste" :key="w.id">
              <td><strong>{{ w.rang }}</strong></td>
              <td><RouterLink :to="`/mitglieder/${w.mitgliedId}?tab=hafen`">{{ w.name }}</RouterLink> <span class="small muted">Nr. {{ w.mitgliedsnummer }}</span></td>
              <td>{{ fmtTag(w.eingang) }}</td>
              <td class="zahl">{{ fmtZahl(w.wunschLaenge) || '–' }} × {{ fmtZahl(w.wunschBreite) || '–' }} × {{ fmtZahl(w.wunschTiefgang) || '–' }}</td>
              <td>{{ w.boote > 0 ? 'vorhanden' : 'noch keins' }}</td>
              <td class="small">{{ w.bemerkung }}</td>
              <td v-if="darf" class="zahl"><button class="link small" type="button" @click="zurueckziehen(w)">zurückziehen</button></td>
            </tr>
            <tr v-if="warteliste.length === 0"><td :colspan="darf ? 7 : 6" class="muted">Niemand auf der Warteliste.</td></tr>
          </tbody>
        </table>
      </div>
    </template>
    <!-- Abrechnung -->
    <HafenAbrechnung v-if="tab === 'abrechnung'" />
  </div>
</template>
