<script setup lang="ts">
import { computed, defineAsyncComponent, onMounted, ref, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { api, herunterladen } from '@/api/client';
import type { TidenEreignis, TidenKalender, TidenRevier, TidenTag, TidenWetter } from '@/api/types';
import { useAuthStore } from '@/stores/auth';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';
import TidenKurve from '@/components/TidenKurve.vue';
import WetterKurz from '@/components/WetterKurz.vue';
import WetterAbschnitte from '@/components/WetterAbschnitte.vue';
import { auswahlAusKarte, revierVonHafen } from '@/karte/auswahl';

/** Die Karte erst laden, wenn sie gebraucht wird (eigenes Bundle). */
const TidenKarte = defineAsyncComponent(() => import('@/components/TidenKarte.vue'));

/**
 * Tidenkalender: je Revier die wichtigen Häfen, je Tag Hoch- und Niedrigwasser mit Uhrzeit und Höhe über Seekartennull.
 * Die nächsten Tage stammen aus der amtlichen BSH-Vorhersage, danach rechnet die Vereinsverwaltung selbst (markiert).
 * Alternativ zeigt der Tagesverlauf den Wasserstand eines Tages als Kurve. Für die nächsten Tage steht dazu die Wettervorhersage
 * des DWD (MOSMIX) der nächstgelegenen Station; fehlt sie, bleiben die Tiden trotzdem sichtbar. Die Karte zeigt alle Häfen auf der
 * Seekarte „Revier Nordsee/Ostsee“ mit Wetter, Wind und Wasserstand der nächsten 24 Stunden sowie Chat-Nachrichten mit Ortsangabe.
 */
const route = useRoute();
const router = useRouter();
const auth = useAuthStore();

const SPEICHER = 'verein.tiden.hafen';
const SPEICHER_ANSICHT = 'verein.tiden.ansicht';
const TAGE_ZURUECK = 31;

const reviere = ref<TidenRevier[]>([]);
const revier = ref('');
const hafen = ref('');
const monat = ref(ersterDesMonats(new Date()));
const kalender = ref<TidenKalender | null>(null);
type Ansicht = 'tabelle' | 'verlauf' | 'karte';
const ANSICHTEN: Ansicht[] = ['tabelle', 'verlauf', 'karte'];
const ansichtWunsch = (route.query.ansicht as string) || localStorage.getItem(SPEICHER_ANSICHT) || '';
/** Markierter Ort, den die Karte beim Öffnen zeigt (aus Chat [O] bzw. „Meine Daten“); die Adresse wird gleich neu gesetzt. */
const zielOrt = typeof route.query.ort === 'string' ? route.query.ort : null;
const ansicht = ref<Ansicht>(ANSICHTEN.includes(ansichtWunsch as Ansicht) ? (ansichtWunsch as Ansicht) : 'tabelle');
const tag = ref(startTag());
const tagDaten = ref<TidenTag | null>(null);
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
/** Voraus bis Ende des nächsten Jahres; mehr als zwei Monate voraus mit Hinweis (langfristige Vorausberechnung). */
const grenzeBis = new Date(heute.getFullYear() + 1, 11, 31);

/** Angezeigter Zeitraum: der Monat, beschnitten auf das, was der Kalender liefern kann. */
const zeitraum = computed(() => {
  const von = new Date(Math.max(monat.value.getTime(), grenzeVon.getTime()));
  const ende = new Date(monat.value.getFullYear(), monat.value.getMonth() + 1, 0);
  const bis = new Date(Math.min(ende.getTime(), grenzeBis.getTime()));
  return { von, bis, ende };
});

const kannZurueck = computed(() => new Date(monat.value.getFullYear(), monat.value.getMonth(), 0) >= grenzeVon);
const kannVor = computed(() => new Date(monat.value.getFullYear(), monat.value.getMonth() + 1, 1) <= grenzeBis);

function monatWechseln(d: number) {
  monat.value = new Date(monat.value.getFullYear(), monat.value.getMonth() + d, 1);
}

/** Auswahlliste der Monate, die der Kalender liefern kann. */
const monate = computed(() => {
  const erg: { wert: string; text: string }[] = [];
  for (let d = ersterDesMonats(grenzeVon); d <= grenzeBis; d = new Date(d.getFullYear(), d.getMonth() + 1, 1))
    erg.push({ wert: iso(d).slice(0, 7), text: d.toLocaleDateString('de-DE', { month: 'long', year: 'numeric' }) });
  return erg;
});
const monatWert = computed(() => iso(monat.value).slice(0, 7));
function monatSetzen(wert: string) {
  const [j, m] = wert.split('-').map(Number);
  if (j && m) monat.value = new Date(j, m - 1, 1);
}

/** Direkte Wahl eines Tages im Kalender des Browsers, begrenzt auf den lieferbaren Zeitraum. */
function tagSetzen(wert: string) {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(wert)) return;
  const d = new Date(`${wert}T00:00:00`);
  if (d < grenzeVon || d > grenzeBis) return;
  tag.value = d;
}
const wochentag = computed(() => tag.value.toLocaleDateString('de-DE', { weekday: 'short' }));

function startTag() {
  const q = route.query.tag as string | undefined;
  const d = q && /^\d{4}-\d{2}-\d{2}$/.test(q) ? new Date(`${q}T00:00:00`) : new Date();
  d.setHours(0, 0, 0, 0);
  return d;
}

const kannTagZurueck = computed(() => tag.value.getTime() - 864e5 >= grenzeVon.getTime());
const kannTagVor = computed(() => tag.value.getTime() + 864e5 <= grenzeBis.getTime());
function tagWechseln(d: number) {
  tag.value = new Date(tag.value.getFullYear(), tag.value.getMonth(), tag.value.getDate() + d);
}
function tagOeffnen(d: Date) {
  tag.value = new Date(d);
  ansichtWaehlen('verlauf');
}
function ansichtWaehlen(a: Ansicht) {
  ansicht.value = a;
  localStorage.setItem(SPEICHER_ANSICHT, a);
  if (a === 'tabelle') monat.value = ersterDesMonats(tag.value);
}

/** Kopfangaben (Bezug, Mittelwerte, Quellen) aus der gerade gezeigten Ansicht (die Karte hat eigene Hinweise). */
const info = computed(() => (ansicht.value === 'karte' ? null : ansicht.value === 'verlauf' ? tagDaten.value : kalender.value));

/** Aus der Karte: Hafen wählen und in Tabelle oder Tagesverlauf wechseln. */
function ausKarte(id: string, a: 'tabelle' | 'verlauf') {
  const r = revierVonHafen(reviere.value, id);
  if (r) revier.value = r;
  hafenWaehlen(id);
  if (a === 'verlauf') tag.value = startTagHeute();
  ansichtWaehlen(a);
}

/** Klick auf einen Hafen der Karte: oben auswählen (wie in der Auswahlliste, mit Adresse und Gedächtnis), die Karte bleibt. */
function hafenAusKarte(id: string) {
  const neu = auswahlAusKarte(reviere.value, { revier: revier.value, hafen: hafen.value }, id);
  if (!neu) return;
  revier.value = neu.revier;
  hafenWaehlen(neu.hafen);
}

/** Angezeigter Tag bzw. Monat reicht in die langfristige Vorausberechnung (ab diesem Tag, sonst null). */
const langfrist = computed(() => {
  const ab = info.value?.langfristAb;
  if (!ab) return null;
  const bis = ansicht.value === 'verlauf' ? iso(tag.value) : iso(zeitraum.value.bis);
  if (bis < ab) return null;
  const von = ansicht.value === 'verlauf' ? iso(tag.value) : iso(zeitraum.value.von);
  return von >= ab ? 'ganz' : new Date(ab).toLocaleDateString('de-DE', { day: '2-digit', month: '2-digit' });
});

const jahre = [heute.getFullYear(), heute.getFullYear() + 1];
async function jahrPdf(j: number) {
  try {
    herunterladen(await api.tidenJahrPdf(hafen.value, j), `Tidenkalender-${kalender.value?.name ?? hafen.value}-${j}.pdf`);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}
const tagZusatz = computed(() => {
  const t = tagDaten.value;
  if (!t) return '';
  const teile: string[] = [];
  if (t.sonnenAufgang) teile.push(`Sonnenaufgang ${uhr(t.sonnenAufgang)}`);
  if (t.sonnenUntergang) teile.push(`Sonnenuntergang ${uhr(t.sonnenUntergang)}`);
  for (const m of t.mond) teile.push(`${MOND[m.phase]} ${uhr(m.zeit)}`);
  return teile.join(' · ');
});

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

/** Wettervorhersage des DWD für den gewählten Hafen; unabhängig von den Tiden geladen, Fehler stören den Kalender nicht. */
const wetter = ref<TidenWetter | null>(null);
const wetterFehlt = ref(false);
const wetterOffen = ref<string | null>(null);

async function wetterLaden() {
  const id = hafen.value;
  if (!id) return;
  try {
    const w = await api.tidenWetter(id);
    if (id !== hafen.value) return;
    wetter.value = w ?? null;
    wetterFehlt.value = !!w && !w.verfuegbar;
  } catch {
    if (id !== hafen.value) return;
    wetter.value = null;
    wetterFehlt.value = true;
  }
}

const wetterJeTag = computed(() => new Map((wetter.value?.tage ?? []).map((w) => [w.datum, w])));
const zeigeWetter = computed(() => tage.value.some((t) => wetterJeTag.value.has(t.schluessel)));
const spalten = computed(() => (zeigeWetter.value ? 7 : 6));
/** Angezeigter Monat bzw. Tag liegt in den nächsten Tagen – nur dann lohnt der Hinweis, dass das Wetter fehlt. */
const wetterErwartet = computed(() => {
  const von = tagVon(new Date());
  const bis = tagVon(new Date(Date.now() + 7 * 864e5));
  if (ansicht.value === 'verlauf') return iso(tag.value) >= von && iso(tag.value) <= bis;
  return tage.value.some((t) => t.schluessel >= von && t.schluessel <= bis);
});
function wetterUmschalten(schluessel: string) {
  wetterOffen.value = wetterOffen.value === schluessel ? null : schluessel;
}

const hatBerechnete = computed(() => info.value?.ereignisse.some((e) => !e.amtlich && !e.mond) ?? false);
const hatMond = computed(() => info.value?.ereignisse.some((e) => e.mond) ?? false);

async function laden() {
  if (!hafen.value || ansicht.value === 'karte') return;
  laedt.value = true;
  fehler.value = '';
  try {
    if (ansicht.value === 'verlauf') {
      tagDaten.value = await api.tidenTag(hafen.value, iso(tag.value));
    } else {
      const { von, bis } = zeitraum.value;
      kalender.value = await api.tidenKalender(hafen.value, iso(von), iso(bis));
    }
  } catch (e) {
    fehler.value = (e as Error).message;
    kalender.value = null;
    tagDaten.value = null;
  } finally {
    laedt.value = false;
  }
}

function adresseNachziehen() {
  const query: Record<string, string> = { hafen: hafen.value };
  if (ansicht.value === 'verlauf') {
    query.ansicht = 'verlauf';
    query.tag = iso(tag.value);
  } else if (ansicht.value === 'karte') {
    query.ansicht = 'karte';
  }
  void router.replace({ query });
}

function startTagHeute() {
  const d = new Date();
  d.setHours(0, 0, 0, 0);
  return d;
}

function hafenWaehlen(id: string) {
  hafen.value = id;
  localStorage.setItem(SPEICHER, id);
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

watch(hafen, () => {
  wetter.value = null;
  wetterFehlt.value = false;
  wetterOffen.value = null;
  void wetterLaden();
});

watch([hafen, monat, tag, ansicht], () => {
  adresseNachziehen();
  void laden();
});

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
    <h1>Tidenkalender &amp; Wetter<SeitenKnoepfe /></h1>

    <div v-if="reviere.length" class="auswahl">
      <select :value="revier" aria-label="Revier" @change="revierWaehlen(($event.target as HTMLSelectElement).value)">
        <option v-for="r in reviere" :key="r.name" :value="r.name">{{ r.name }}</option>
      </select>
      <select :value="hafen" aria-label="Hafen" @change="hafenWaehlen(($event.target as HTMLSelectElement).value)">
        <option v-for="h in haefenImRevier" :key="h.id" :value="h.id">{{ h.name }}</option>
      </select>
    </div>

    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>

    <div v-if="hafen" class="row kopf">
      <div class="umschalter" role="group" aria-label="Ansicht">
        <button type="button" :class="{ aktiv: ansicht === 'tabelle' }" :aria-pressed="ansicht === 'tabelle'" @click="ansichtWaehlen('tabelle')">Tabelle</button>
        <button type="button" :class="{ aktiv: ansicht === 'verlauf' }" :aria-pressed="ansicht === 'verlauf'" @click="ansichtWaehlen('verlauf')">Tagesverlauf</button>
        <button type="button" :class="{ aktiv: ansicht === 'karte' }" :aria-pressed="ansicht === 'karte'" @click="ansichtWaehlen('karte')">Karte</button>
      </div>
      <template v-if="ansicht === 'tabelle'">
        <span class="datumswahl">
          <button type="button" class="btn secondary small" :disabled="!kannZurueck" title="Vormonat" aria-label="Vormonat" @click="monatWechseln(-1)">◀</button>
          <select class="datum" :value="monatWert" aria-label="Monat" @change="monatSetzen(($event.target as HTMLSelectElement).value)">
            <option v-for="m in monate" :key="m.wert" :value="m.wert">{{ m.text }}</option>
          </select>
          <button type="button" class="btn secondary small" :disabled="!kannVor" title="Folgemonat" aria-label="Folgemonat" @click="monatWechseln(1)">▶</button>
          <button type="button" class="link" @click="monat = ersterDesMonats(new Date())">Heute</button>
        </span>
      </template>
      <template v-else-if="ansicht === 'verlauf'">
        <span class="datumswahl">
          <button type="button" class="btn secondary small" :disabled="!kannTagZurueck" title="Vortag" aria-label="Vortag" @click="tagWechseln(-1)">◀</button>
          <span class="wochentag" aria-hidden="true">{{ wochentag }}</span>
          <input type="date" class="datum" aria-label="Tag" :value="iso(tag)" :min="iso(grenzeVon)" :max="iso(grenzeBis)"
            @change="tagSetzen(($event.target as HTMLInputElement).value)" />
          <button type="button" class="btn secondary small" :disabled="!kannTagVor" title="Folgetag" aria-label="Folgetag" @click="tagWechseln(1)">▶</button>
          <button type="button" class="link" @click="tag = startTagHeute()">Heute</button>
        </span>
      </template>
      <span class="spacer"></span>
      <button v-if="ansicht === 'tabelle'" type="button" class="btn secondary small" title="Angezeigter Monat als PDF" @click="pdf">PDF</button>
      <template v-if="ansicht === 'tabelle'">
        <button v-for="j in jahre" :key="j" type="button" class="btn secondary small" :title="`Ganzes Jahr ${j} als PDF (eine Seite je Monat)`"
          @click="jahrPdf(j)">Jahr {{ j }}</button>
      </template>
      <button v-if="auth.hat('system.module')" type="button" class="link small" @click="aktualisieren">Jetzt aktualisieren</button>
    </div>
    <div v-if="langfrist" class="alert langfrist small">
      <strong>{{ langfrist === 'ganz' ? 'Langfristige Vorausberechnung' : `Ab ${langfrist} langfristige Vorausberechnung` }}:</strong>
      Mehr als zwei Monate voraus rechnet der Kalender mit dem Modell aus den Daten der letzten rund 30 Tage weiter. Jahreszeitliche Schwankungen
      des mittleren Wasserstands (an der Nordsee etwa ±15 cm) und die Veränderung der Springtiden im Jahresverlauf sind darin nicht enthalten –
      Abweichungen bis etwa 45 Minuten und 3 Dezimeter sind möglich, Wind und Oberwasser kommen hinzu. Zur Planung geeignet, nicht zur Navigation:
      kurz vorher die aktuelle Vorhersage prüfen.
    </div>

    <div v-if="info?.bshText" class="alert info small"><strong>Wasserstandsvorhersage des BSH:</strong> {{ info.bshText }}</div>

    <TidenKarte v-if="ansicht === 'karte' && hafen" :hafen="hafen" :ort="zielOrt" @waehlen="ausKarte" @hafen="hafenAusKarte" />

    <template v-if="ansicht === 'verlauf' && tagDaten">
      <div class="card verlauf">
        <TidenKurve :tag="tagDaten" />
        <p v-if="!tagDaten.punkte.some((p) => p.cm != null)" class="muted">Für diesen Tag liegen keine Daten vor.</p>
        <p class="small muted zusatz">
          <span v-for="e in tagDaten.ereignisse" :key="e.zeit" class="chip">
            <span class="art" :class="e.art">{{ e.art }}</span> {{ uhr(e.zeit) }} · {{ e.mond ? '≈' : '' }}{{ meter(e.cm) }} m{{ e.amtlich || e.mond ? '' : '*' }}
          </span>
        </p>
        <p v-if="tagZusatz" class="small muted zusatz">{{ tagZusatz }}</p>
        <div v-if="wetterJeTag.get(iso(tag))" class="wetter-tag">
          <WetterKurz :tag="wetterJeTag.get(iso(tag))!" />
          <WetterAbschnitte :abschnitte="wetterJeTag.get(iso(tag))!.abschnitte" />
        </div>
        <p v-else-if="wetterFehlt && wetterErwartet" class="small muted">Wettervorhersage derzeit nicht verfügbar.</p>
      </div>
    </template>

    <template v-if="ansicht === 'tabelle' && kalender">
      <p v-if="zeitraum.bis < zeitraum.ende" class="small muted">Der Kalender reicht bis {{ zeitraum.bis.toLocaleDateString('de-DE') }}.</p>

      <p v-if="laedt && !tage.length" class="muted">Lade …</p>
      <div v-else class="table-wrap card flach">
        <table class="tiden">
          <thead>
            <tr><th>Tag</th><th v-if="zeigeWetter" class="wetter-spalte">Wetter</th><th colspan="4">Hoch- und Niedrigwasser</th><th>Mond</th></tr>
          </thead>
          <tbody>
            <template v-for="t in tage" :key="t.schluessel">
            <tr :class="{ heute: t.heute, we: t.wochenende }">
              <td class="tag-zelle">
                <button type="button" class="link tag-link" title="Tagesverlauf anzeigen" @click="tagOeffnen(t.datum)">
                  {{ t.datum.toLocaleDateString('de-DE', { weekday: 'short', day: '2-digit', month: '2-digit' }) }}
                </button>
                <button v-if="wetterJeTag.get(t.schluessel)" type="button" class="wetter-knopf wetter-mobil"
                  :aria-expanded="wetterOffen === t.schluessel" @click="wetterUmschalten(t.schluessel)">
                  <WetterKurz :tag="wetterJeTag.get(t.schluessel)!" kompakt />
                </button>
              </td>
              <td v-if="zeigeWetter" class="wetter-spalte">
                <button v-if="wetterJeTag.get(t.schluessel)" type="button" class="wetter-knopf" title="Wetter im Tagesverlauf (3 Stunden)"
                  :aria-expanded="wetterOffen === t.schluessel" @click="wetterUmschalten(t.schluessel)">
                  <WetterKurz :tag="wetterJeTag.get(t.schluessel)!" />
                </button>
              </td>
              <td v-for="i in 4" :key="i" class="ereignis">
                <template v-if="t.ereignisse[i - 1]">
                  <span class="art" :class="t.ereignisse[i - 1]!.art">{{ t.ereignisse[i - 1]!.art }}</span>
                  <span class="zeit">{{ uhr(t.ereignisse[i - 1]!.zeit) }}</span>
                  <span class="hoehe" :class="{ berechnet: !t.ereignisse[i - 1]!.amtlich }">
                    <span v-if="t.ereignisse[i - 1]!.mond" title="grobe Näherung aus dem Mondlauf">≈</span>{{ meter(t.ereignisse[i - 1]!.cm) }} m<span
                      v-if="!t.ereignisse[i - 1]!.amtlich && !t.ereignisse[i - 1]!.mond" title="eigene Berechnung, nicht amtlich">*</span>
                  </span>
                  <span v-if="t.ereignisse[i - 1]!.vorhersageCm != null && t.ereignisse[i - 1]!.vorhersageCm !== t.ereignisse[i - 1]!.cm"
                    class="vorhersage" title="Amtliche Vorhersage mit Windeinfluss">
                    Vorhersage {{ meter(t.ereignisse[i - 1]!.vorhersageCm) }} m
                  </span>
                </template>
              </td>
              <td class="small muted">{{ t.mond ?? '' }}</td>
            </tr>
            <tr v-if="wetterOffen === t.schluessel && wetterJeTag.get(t.schluessel)" class="wetter-detail">
              <td :colspan="spalten">
                <span class="small muted">{{ wetterJeTag.get(t.schluessel)!.beschreibung }} – Wetter alle drei Stunden:</span>
                <WetterAbschnitte :abschnitte="wetterJeTag.get(t.schluessel)!.abschnitte" />
              </td>
            </tr>
            </template>
            <tr v-if="!tage.length"><td :colspan="spalten" class="muted">Für diesen Monat liegen keine Daten vor.</td></tr>
            <tr v-else-if="!kalender.ereignisse.length"><td :colspan="spalten" class="muted">Für diesen Hafen gibt es noch keine Daten – sie werden alle zwei Stunden abgerufen.</td></tr>
          </tbody>
        </table>
      </div>
      <p v-if="wetterFehlt && wetterErwartet" class="small muted">Wettervorhersage derzeit nicht verfügbar.</p>
    </template>

    <template v-if="info">
      <div class="small muted hinweis">
        <p>
          Höhen in m über {{ info.bezug === 'SKN' ? 'Seekartennull (SKN)' : 'Pegelnull' }}
          <template v-if="info.mthwCm != null && info.mtnwCm != null"> · mittleres Hochwasser {{ meter(info.mthwCm) }} m, Niedrigwasser {{ meter(info.mtnwCm) }} m</template>
          · Zeiten in gesetzlicher Zeit (MEZ/MESZ)
        </p>
        <p>
          <template v-if="info.amtlichBis">
            <strong>Ohne {{ hatMond && !hatBerechnete ? '≈' : '*' }}:</strong> astronomische Vorausberechnung des BSH (bis {{ stand(info.amtlichBis) }}), dazu – wo vorhanden – die amtliche
            Vorhersage mit Windeinfluss.
          </template>
          <template v-else>Das BSH führt für diesen Pegel keine eigene Vorhersage. </template>
          <template v-if="hatBerechnete || info.modellQuelle">
            <strong>Mit *:</strong> eigene Berechnung aus
            {{ info.modellQuelle === 'BSH' ? 'der gesammelten BSH-Vorausberechnung' : 'den Messwerten der letzten 31 Tage (PEGELONLINE)' }},
            am {{ info.abgleichAn ?? 'BSH' }} abgeglichen – nicht amtlich, meist 10–20 Minuten, zeitweise bis 40 Minuten und einige Dezimeter daneben; Wind
            verschiebt Zeiten und Höhen zusätzlich.
            <template v-if="ansicht === 'verlauf'">Die Kurve zwischen Hoch- und Niedrigwasser ist dort, wo das BSH keine Kurve liefert, interpoliert.</template>
          </template>
          <template v-else-if="!hatMond"> Für diesen Hafen gibt es noch keine eigene Berechnung; der Kalender zeigt nur die Tage der BSH-Vorhersage.</template>
          <template v-if="hatMond">
            <strong>Mit ≈:</strong> grobe Näherung aus dem Mondlauf, wie in alten Gezeitentafeln – Meridiandurchgang des Mondes plus Hafenzeit,
            dazu Spring- und Nipptide, Mondentfernung und Monddeklination; die Hafenkonstanten sind an
            {{ info.mondTage != null ? `${Math.round(info.mondTage)} Tagen` : 'den Tagen' }} BSH-Vorhersage abgeglichen. Meist auf 15 Minuten und
            15 cm genau, vereinzelt bis eine Stunde und einen halben Meter daneben; Wind nicht berücksichtigt.
          </template>
        </p>
        <p>
          Nicht zur Navigation – maßgeblich sind die Gezeitentafeln und Wasserstandsvorhersagen des
          <a href="https://wasserstand.bsh.de" target="_blank" rel="noopener">BSH</a>.
          Daten: © Bundesamt für Seeschifffahrt und Hydrographie (BSH),
          <a href="https://creativecommons.org/licenses/by/4.0/deed.de" target="_blank" rel="noopener">CC BY 4.0</a>, verändert;
          PEGELONLINE der WSV, DL-DE/Zero-2.0.<template v-if="info.bshStand"> Stand BSH {{ stand(info.bshStand) }}<template v-if="info.modellStand">,</template><template v-else>.</template></template><template
            v-if="info.modellStand"> Berechnung {{ stand(info.modellStand) }}.</template>
        </p>
        <p v-if="wetter?.verfuegbar && wetter.tage.length">
          Wetter: Quelle: <a href="https://www.dwd.de" target="_blank" rel="noopener">Deutscher Wetterdienst (DWD)</a>, MOSMIX-Stationsvorhersage
          {{ wetter.stationName ?? wetter.station }}<template v-if="wetter.ausgabe">, Stand {{ stand(wetter.ausgabe) }}</template>, verändert. Temperatur
          höchste/tiefste des Tages, Niederschlag Tagessumme (Wahrscheinlichkeit tagsüber), Wind tagsüber 6–21 Uhr gemittelt in Beaufort, Böen über den
          ganzen Tag in Knoten; der Pfeil zeigt, wohin der Wind weht, die Buchstaben, woher er kommt. Klick aufs Wetter zeigt die Werte alle drei Stunden.
        </p>
      </div>
    </template>
    <p v-else-if="!fehler && !reviere.length" class="muted">Lade …</p>
  </div>
</template>

<style scoped>
.auswahl { display: grid; grid-template-columns: minmax(0, 1fr) minmax(0, 1.4fr); gap: .5rem; max-width: 36rem; margin-bottom: .6rem; }
.auswahl select, .datum { padding: .35rem .5rem; color: var(--navy); }
.kopf { margin-bottom: .6rem; gap: .5rem .75rem; }
.datumswahl { display: inline-flex; align-items: center; gap: .4rem; }
.datum { width: auto; min-width: 0; font-variant-numeric: tabular-nums; }
.wochentag { color: var(--navy); font-weight: 600; min-width: 1.6rem; text-align: right; }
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
.langfrist { background: #fdf3e7; border: 1px solid #ecc999; color: inherit; margin: .6rem 0; }
.umschalter { display: inline-flex; border: 1px solid var(--line); border-radius: 6px; overflow: hidden; }
.umschalter button { border: 0; background: #fff; padding: .3rem .75rem; font: inherit; font-size: .9rem; color: var(--navy); cursor: pointer; }
.umschalter button + button { border-left: 1px solid var(--line); }
.umschalter button.aktiv { background: var(--navy); color: #fff; }
.tag-link { font: inherit; padding: 0; text-align: left; }
.verlauf { padding: .8rem 1rem; }
.zusatz { margin: .4rem 0 0; display: flex; flex-wrap: wrap; gap: .3rem .9rem; }
.chip { white-space: nowrap; font-variant-numeric: tabular-nums; }
.hinweis p { margin: .3rem 0; }
.wetter-spalte { white-space: nowrap; }
.wetter-knopf { border: 0; background: none; padding: 0; font: inherit; color: inherit; cursor: pointer; text-align: left; }
.wetter-knopf:hover :deep(.temp strong) { text-decoration: underline; }
.wetter-mobil { display: none; }
.wetter-detail td { background: #f8fafc; padding: .4rem .6rem .6rem; }
.wetter-tag { margin-top: .6rem; padding-top: .5rem; border-top: 1px solid var(--line); display: grid; gap: .4rem; }
@media (max-width: 700px) {
  .wetter-spalte { display: none; }
  .wetter-mobil { display: block; margin-top: .15rem; }
  .ereignis { white-space: normal; }
  .tiden td { padding: .3rem .3rem; font-size: .85rem; }
}
</style>
