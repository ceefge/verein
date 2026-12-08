<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { api, herunterladen } from '@/api/client';
import type { TidenEreignis, TidenKalender, TidenRevier } from '@/api/types';
import { useAuthStore } from '@/stores/auth';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';

/**
 * Tidenkalender: je Revier die wichtigen Häfen, je Tag Hoch- und Niedrigwasser mit Uhrzeit und Höhe über Seekartennull.
 * Die nächsten Tage stammen aus der amtlichen BSH-Vorhersage, danach rechnet die Vereinsverwaltung selbst (markiert).
 */
const route = useRoute();
const router = useRouter();
const auth = useAuthStore();

const SPEICHER = 'verein.tiden.hafen';
const TAGE_ZURUECK = 31;
const TAGE_VORAUS = 120;

const reviere = ref<TidenRevier[]>([]);
const revier = ref('');
const hafen = ref('');
const monat = ref(ersterDesMonats(new Date()));
const kalender = ref<TidenKalender | null>(null);
const laedt = ref(false);
const fehler = ref('');
const meldung = ref('');

function ersterDesMonats(d: Date) {
  return new Date(d.getFullYear(), d.getMonth(), 1);
}

/** Häfen liegen in Deutschland: Tage und Uhrzeiten immer in deutscher Zeit, auch wenn das Gerät anders eingestellt ist. */
const ZONE = 'Europe/Berlin';
const tagFormat = new Intl.DateTimeFormat('sv-SE', { timeZone: ZONE, year: 'numeric', month: '2-digit', day: '2-digit' });
function tagVon(z: string | Date) {
  return tagFormat.format(typeof z === 'string' ? new Date(z) : z);
}

function iso(d: Date) {
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}

const heute = new Date();
heute.setHours(0, 0, 0, 0);
const grenzeVon = new Date(heute.getTime() - TAGE_ZURUECK * 864e5);
const grenzeBis = new Date(heute.getTime() + TAGE_VORAUS * 864e5);

/** Angezeigter Zeitraum: der Monat, beschnitten auf das, was der Kalender liefern kann. */
const zeitraum = computed(() => {
  const von = new Date(Math.max(monat.value.getTime(), grenzeVon.getTime()));
  const ende = new Date(monat.value.getFullYear(), monat.value.getMonth() + 1, 0);
  const bis = new Date(Math.min(ende.getTime(), grenzeBis.getTime()));
  return { von, bis, ende };
});

const monatText = computed(() => monat.value.toLocaleDateString('de-DE', { month: 'long', year: 'numeric' }));
const kannZurueck = computed(() => new Date(monat.value.getFullYear(), monat.value.getMonth(), 0) >= grenzeVon);
const kannVor = computed(() => new Date(monat.value.getFullYear(), monat.value.getMonth() + 1, 1) <= grenzeBis);

function monatWechseln(d: number) {
  monat.value = new Date(monat.value.getFullYear(), monat.value.getMonth() + d, 1);
}

const haefenImRevier = computed(() => reviere.value.find((r) => r.name === revier.value)?.haefen ?? []);

const MOND: Record<string, string> = { Neumond: '● Neumond', ErstesViertel: '◐ erstes Viertel', Vollmond: '○ Vollmond', LetztesViertel: '◑ letztes Viertel' };

interface Tag { datum: Date; schluessel: string; ereignisse: TidenEreignis[]; mond: string | null; heute: boolean; wochenende: boolean }
const tage = computed<Tag[]>(() => {
  const k = kalender.value;
  if (!k) return [];
  const { von, bis } = zeitraum.value;
  const erg: Tag[] = [];
  for (let d = new Date(von); d <= bis; d = new Date(d.getFullYear(), d.getMonth(), d.getDate() + 1)) {
    const s = iso(d);
    const mond = k.mond.find((m) => tagVon(m.zeit) === s);
    erg.push({
      datum: d, schluessel: s,
      ereignisse: k.ereignisse.filter((e) => tagVon(e.zeit) === s),
      mond: mond ? `${MOND[mond.phase]} ${uhr(mond.zeit)}` : null,
      heute: s === tagVon(new Date()), wochenende: d.getDay() === 0 || d.getDay() === 6,
    });
  }
  return erg;
});

function uhr(z: string) {
  return new Date(z).toLocaleTimeString('de-DE', { timeZone: ZONE, hour: '2-digit', minute: '2-digit' });
}

function meter(cm: number | null | undefined) {
  return cm == null ? '–' : (cm / 100).toLocaleString('de-DE', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
}

function stand(z: string | null) {
  return z ? new Date(z).toLocaleString('de-DE', { timeZone: ZONE, day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' }) : '–';
}

const hatBerechnete = computed(() => kalender.value?.ereignisse.some((e) => !e.amtlich) ?? false);

async function laden() {
  if (!hafen.value) return;
  laedt.value = true;
  fehler.value = '';
  try {
    const { von, bis } = zeitraum.value;
    kalender.value = await api.tidenKalender(hafen.value, iso(von), iso(bis));
  } catch (e) {
    fehler.value = (e as Error).message;
    kalender.value = null;
  } finally {
    laedt.value = false;
  }
}

function hafenWaehlen(id: string) {
  hafen.value = id;
  localStorage.setItem(SPEICHER, id);
  void router.replace({ query: { hafen: id } });
}

function revierWaehlen(name: string) {
  revier.value = name;
  const erster = haefenImRevier.value[0];
  if (erster && !haefenImRevier.value.some((h) => h.id === hafen.value)) hafenWaehlen(erster.id);
}

async function pdf() {
  try {
    const m = `${monat.value.getFullYear()}-${String(monat.value.getMonth() + 1).padStart(2, '0')}`;
    herunterladen(await api.tidenPdf(hafen.value, m), `Tidenkalender-${kalender.value?.name ?? hafen.value}-${m}.pdf`);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function aktualisieren() {
  meldung.value = 'Aktualisiere alle Häfen – das dauert ein bis zwei Minuten …';
  try {
    const r = await api.tidenAktualisieren();
    meldung.value = `${r.aktualisiert} Häfen ohne Fehler aktualisiert.`;
    await laden();
  } catch (e) {
    meldung.value = '';
    fehler.value = (e as Error).message;
  }
}

watch([hafen, monat], () => void laden());

onMounted(async () => {
  try {
    reviere.value = await api.tidenReviere();
  } catch (e) {
    fehler.value = (e as Error).message;
    return;
  }
  const alle = reviere.value.flatMap((r) => r.haefen.map((h) => ({ ...h, revier: r.name })));
  const wunsch = (route.query.hafen as string) || localStorage.getItem(SPEICHER) || '';
  const start = alle.find((h) => h.id === wunsch) ?? alle[0];
  if (start) {
    revier.value = start.revier;
    hafen.value = start.id;
  }
});
</script>

<template>
  <div class="container wide">
    <h1>Tidenkalender<SeitenKnoepfe /></h1>

    <nav class="tabs">
      <button v-for="r in reviere" :key="r.name" type="button" :class="{ aktiv: r.name === revier }" @click="revierWaehlen(r.name)">{{ r.name }}</button>
    </nav>
    <div class="haefen">
      <button v-for="h in haefenImRevier" :key="h.id" type="button" class="hafen" :class="{ aktiv: h.id === hafen }" @click="hafenWaehlen(h.id)">
        {{ h.name }}
      </button>
    </div>

    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>

    <template v-if="kalender">
      <div class="row kopf">
        <button type="button" class="btn secondary small" :disabled="!kannZurueck" title="Vormonat" @click="monatWechseln(-1)">◀</button>
        <strong class="monat">{{ monatText }}</strong>
        <button type="button" class="btn secondary small" :disabled="!kannVor" title="Folgemonat" @click="monatWechseln(1)">▶</button>
        <button type="button" class="link" @click="monat = ersterDesMonats(new Date())">Heute</button>
        <span class="spacer"></span>
        <button type="button" class="btn secondary small" @click="pdf">PDF</button>
        <button v-if="auth.hat('system.module')" type="button" class="link small" @click="aktualisieren">Jetzt aktualisieren</button>
      </div>

      <p class="small muted">
        Höhen in m über {{ kalender.bezug === 'SKN' ? 'Seekartennull (SKN)' : 'Pegelnull' }}
        <template v-if="kalender.mthwCm != null && kalender.mtnwCm != null"> · mittleres Hochwasser {{ meter(kalender.mthwCm) }} m, Niedrigwasser {{ meter(kalender.mtnwCm) }} m</template>
        · Zeiten in gesetzlicher Zeit (MEZ/MESZ)
      </p>
      <div v-if="kalender.bshText" class="alert info small"><strong>Wasserstandsvorhersage des BSH:</strong> {{ kalender.bshText }}</div>
      <p v-if="zeitraum.bis < zeitraum.ende" class="small muted">Der Kalender reicht bis {{ zeitraum.bis.toLocaleDateString('de-DE') }} ({{ TAGE_VORAUS }} Tage voraus).</p>

      <p v-if="laedt && !tage.length" class="muted">Lade …</p>
      <div v-else class="table-wrap card flach">
        <table class="tiden">
          <thead>
            <tr><th>Tag</th><th colspan="4">Hoch- und Niedrigwasser</th><th>Mond</th></tr>
          </thead>
          <tbody>
            <tr v-for="t in tage" :key="t.schluessel" :class="{ heute: t.heute, we: t.wochenende }">
              <td class="tag-zelle">{{ t.datum.toLocaleDateString('de-DE', { weekday: 'short', day: '2-digit', month: '2-digit' }) }}</td>
              <td v-for="i in 4" :key="i" class="ereignis">
                <template v-if="t.ereignisse[i - 1]">
                  <span class="art" :class="t.ereignisse[i - 1]!.art">{{ t.ereignisse[i - 1]!.art }}</span>
                  <span class="zeit">{{ uhr(t.ereignisse[i - 1]!.zeit) }}</span>
                  <span class="hoehe" :class="{ berechnet: !t.ereignisse[i - 1]!.amtlich }">
                    {{ meter(t.ereignisse[i - 1]!.cm) }} m<span v-if="!t.ereignisse[i - 1]!.amtlich" title="eigene Berechnung, nicht amtlich">*</span>
                  </span>
                  <span v-if="t.ereignisse[i - 1]!.vorhersageCm != null && t.ereignisse[i - 1]!.vorhersageCm !== t.ereignisse[i - 1]!.cm"
                    class="vorhersage" title="Amtliche Vorhersage mit Windeinfluss">
                    Vorhersage {{ meter(t.ereignisse[i - 1]!.vorhersageCm) }} m
                  </span>
                </template>
              </td>
              <td class="small muted">{{ t.mond ?? '' }}</td>
            </tr>
            <tr v-if="!tage.length"><td colspan="6" class="muted">Für diesen Monat liegen keine Daten vor.</td></tr>
            <tr v-else-if="!kalender.ereignisse.length"><td colspan="6" class="muted">Für diesen Hafen gibt es noch keine Daten – sie werden alle zwei Stunden abgerufen.</td></tr>
          </tbody>
        </table>
      </div>

      <div class="small muted hinweis">
        <p>
          <strong>Ohne *:</strong> astronomische Vorausberechnung des BSH (bis {{ stand(kalender.amtlichBis) }}), dazu – wo vorhanden – die amtliche
          Vorhersage mit Windeinfluss.
          <template v-if="hatBerechnete || kalender.modellQuelle">
            <strong>Mit *:</strong> eigene Berechnung aus
            {{ kalender.modellQuelle === 'BSH' ? 'der gesammelten BSH-Vorausberechnung' : 'den Messwerten der letzten 31 Tage (PEGELONLINE)' }},
            am BSH abgeglichen – nicht amtlich, Abweichungen von 10–20 Minuten und einigen Dezimetern sind möglich; Wind verschiebt Zeiten und
            Höhen zusätzlich.
          </template>
          <template v-else> Für diesen Hafen gibt es noch keine eigene Berechnung; der Kalender zeigt nur die Tage der BSH-Vorhersage.</template>
        </p>
        <p>
          Nicht zur Navigation – maßgeblich sind die Gezeitentafeln und Wasserstandsvorhersagen des
          <a href="https://wasserstand.bsh.de" target="_blank" rel="noopener">BSH</a>.
          Daten: © Bundesamt für Seeschifffahrt und Hydrographie (BSH),
          <a href="https://creativecommons.org/licenses/by/4.0/deed.de" target="_blank" rel="noopener">CC BY 4.0</a>, verändert;
          PEGELONLINE der WSV, DL-DE/Zero-2.0. Stand BSH {{ stand(kalender.bshStand) }}, Berechnung {{ stand(kalender.modellStand) }}.
        </p>
      </div>
    </template>
    <p v-else-if="!fehler && !reviere.length" class="muted">Lade …</p>
  </div>
</template>

<style scoped>
.haefen { display: flex; flex-wrap: wrap; gap: .4rem; margin-bottom: 1rem; }
.hafen { border: 1px solid var(--line); background: #fff; border-radius: 999px; padding: .3rem .8rem; font: inherit; font-size: .9rem; cursor: pointer; color: var(--navy); }
.hafen.aktiv { background: var(--navy); color: #fff; border-color: var(--navy); }
.kopf { margin-bottom: .4rem; }
.monat { min-width: 9.5rem; text-align: center; color: var(--navy); font-size: 1.1rem; }
.flach { padding: 0; }
.tiden { width: 100%; border-collapse: collapse; }
.tiden th { text-align: left; }
.tiden td { padding: .35rem .6rem; border-top: 1px solid var(--line); vertical-align: top; }
.tiden tr.we td { background: #f6f8fa; }
.tiden tr.heute td { background: var(--sky); font-weight: 600; }
.tag-zelle { white-space: nowrap; }
.ereignis { white-space: nowrap; }
.art { display: inline-block; min-width: 1.9rem; font-size: .75rem; font-weight: 700; border-radius: 4px; text-align: center; margin-right: .3rem; padding: 0 .2rem; }
.art.HW { background: var(--navy); color: #fff; }
.art.NW { background: #dfe6eb; color: var(--navy); }
.zeit { font-variant-numeric: tabular-nums; margin-right: .35rem; }
.hoehe { color: var(--muted); font-variant-numeric: tabular-nums; }
.hoehe.berechnet { font-style: italic; }
.vorhersage { display: block; font-size: .75rem; color: var(--red); }
.hinweis { margin-top: 1rem; }
.hinweis p { margin: .3rem 0; }
@media (max-width: 700px) {
  .ereignis { white-space: normal; }
  .tiden td { padding: .3rem .3rem; font-size: .85rem; }
}
</style>
