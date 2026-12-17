<script setup lang="ts">
import { computed, onMounted, onUnmounted, reactive, ref, shallowReactive, shallowRef, watch } from 'vue';
import { useRouter } from 'vue-router';
import { api, json, url } from '@/api/client';
import type {
  ChatOrt, KartenDaten, KartenFlaeche, WindQuelle, WindWert, KartenFluss, KartenGewaesser, KartenMarina, KartenSchleuse, OrtKategorie, KartenStation, SchleuseVereinEingabe, KartenStatus, KartenStroemung, KartenWetter, KartenWind, OrtKurz, Seezeichen, TidenEreignis,
} from '@/api/types';
import { useAuthStore } from '@/stores/auth';
import { alterTage, buendeln, deckkraft, type Kasten, ueberlappt } from '@/karte/karte';
import {
  beschriftung, befeuert, entflechten, farbText, KACHELN_AB, kachelnImAusschnitt, kennungWorte, massstab, punktFarbe, rang as szRang, sichtbar, symbol,
  type Symbol as SzSymbol, titel, tooltip, toppText,
} from '@/karte/seezeichen';
import { bftStetig, knText, pfeilPfad, richtungNach, schrittText, STUNDEN, stromPfeil, wertZu, windFarbe, WINDFARBEN_VERLAUF, WINDPFEIL_FEST, windPfeil } from '@/karte/pfeile';
import { kategorieText, OHNE_BEWERTUNG, RAUTEN_FARBEN, rautenFarbe, schnittText } from '@/karte/orte';
import { type Einheit, kreis, meterProPixel, ringe, zahl } from '@/karte/distanz';
import { telLink, zeitenZeilen } from '@/karte/schleusen';
import OrtFenster from '@/components/OrtFenster.vue';
import SeeKarte from '@/components/SeeKarte.vue';
import TidenMini from '@/components/TidenMini.vue';
import AnalogUhr from '@/components/AnalogUhr.vue';
import WetterSymbol from '@/components/WetterSymbol.vue';
import { dienstStand, inApp, type BordDienstStand } from '@/app/bord';

/**
 * Karte im Tidenkalender: Seekarte „Revier Nordsee/Ostsee“ mit allen Häfen (Punkt und Name; wenn Platz ist, dazu Wetter jetzt,
 * Wind und der Wasserstand der nächsten 24 Stunden – für den oben gewählten Hafen immer, hervorgehoben) und den Chat-Nachrichten
 * mit Ortsangabe der letzten 21 Tage (schwarzer Kreis mit Anzahl, verblasst mit dem Alter der neuesten Nachricht). Auf Wunsch
 * Seezeichen (OpenSeaMap, je nach Zoom), Windpfeile (DWD MOSMIX) und Strömungspfeile mit Zeitwahl jetzt … +48 h. Ein Klick auf
 * einen Hafen wählt ihn auch oben aus (Ereignis hafen). Markierte Orte (privat oder für alle im Verein) stehen als Raute in der
 * Farbe ihrer Bewertung; Rechtsklick bzw. langes Halten auf die Karte legt einen neuen Ort an.
 */
/** ort: markierten Ort beim Öffnen zeigen (Id). */
/** <c>fahrt</c>: diese Fahrt (Mitfahrt-Id, aus der Fahrtenliste am Boot) zeigen und dorthin zoomen. */
const props = defineProps<{ hafen: string; ort?: string | null; fahrt?: string | null }>();
const emit = defineEmits<{ waehlen: [id: string, ansicht: 'tabelle' | 'verlauf']; hafen: [id: string] }>();
const router = useRouter();
/** Ort, der beim Öffnen gezeigt werden soll (aus dem Chat [O] oder „Meine Daten“: ?ort=…, von TidenView durchgereicht). */
let zielOrt = props.ort ?? null;
const auth = useAuthStore();

const status = ref<KartenStatus | null>(null);
const daten = ref<KartenDaten | null>(null);
const wetter = ref(new Map<string, KartenWetter>());
const orte = ref<ChatOrt[]>([]);
const seezeichen = ref<Seezeichen[]>([]);
const seezeichenHinweis = ref('');
const szStand = ref<string | null>(null);
/** Seezeichen je Kachel (Zoom 8), Schlüssel „Stand/x/y“. */
const szKacheln = shallowReactive(new Map<string, Seezeichen[]>());
const szLaufend = new Set<string>();
const wind = ref<KartenWind | null>(null);
const windHinweis = ref('');
const strom = ref<KartenStroemung | null>(null);
const stromHinweis = ref('');
const stromEingerichtet = ref(false);
/** Gewählter Zeitschritt der Pfeile (Index in stunden). */
const schritt = ref(0);
const menuOffen = ref(false);
/** Ausschnitt der Karte (von SeeKarte gemeldet), Welteinheiten. */
const sicht = ref<{ zoom: number; x0: number; y0: number; x1: number; y1: number } | null>(null);
const fehler = ref('');
const karte = ref<InstanceType<typeof SeeKarte> | null>(null);

const SPEICHER_SZ = 'verein.tiden.karte.seezeichen';
const SPEICHER_CHAT = 'verein.tiden.karte.chat';
const SPEICHER_WIND = 'verein.tiden.karte.wind';
const SPEICHER_STROM = 'verein.tiden.karte.stroemung';
/** Seezeichen: aus, als Symbole wie in der Seekarte oder als kleine Farbpunkte (gemerkt; '1' = Symbole aus früheren Ständen). */
type SzModus = 'aus' | 'symbole' | 'punkte';
const szGespeichert = localStorage.getItem(SPEICHER_SZ);
const szModus = ref<SzModus>(szGespeichert === '1' || szGespeichert === 'symbole' ? 'symbole' : szGespeichert === 'punkte' ? 'punkte' : 'aus');
const zeigeSeezeichen = computed(() => szModus.value !== 'aus');
const zeigeWind = ref(localStorage.getItem(SPEICHER_WIND) === '1');
const zeigeStrom = ref(localStorage.getItem(SPEICHER_STROM) === '1');
const chatAn = computed(() => auth.modulAktiv('chat'));
const zeigeChat = ref(localStorage.getItem(SPEICHER_CHAT) !== '0');
const SPEICHER_ORTE = 'verein.tiden.karte.orte';
const zeigeOrte = ref(localStorage.getItem(SPEICHER_ORTE) !== '0');
const ortListe = ref<OrtKurz[]>([]);

type Auswahl = { art: 'station'; id: string } | { art: 'chat'; ids: string[] } | { art: 'seezeichen'; z: Seezeichen }
  | { art: 'ort'; id: string } | { art: 'neu'; breite: number; laenge: number; name?: string; kategorie?: OrtKategorie }
  | { art: 'schleuse'; schluessel: string } | { art: 'marina'; m: KartenMarina } | null;
const auswahl = ref<Auswahl>(null);
/** Lage des gewählten bzw. neu markierten Ortes – Mitte für Distanzkreise. */
const kreisPunkt = computed(() => {
  const a = auswahl.value;
  if (a?.art === 'neu') return { breite: a.breite, laenge: a.laenge };
  if (a?.art === 'ort') return ortListe.value.find((o) => o.id === a.id) ?? null;
  return null;
});

const stationen = computed(() => daten.value?.stationen ?? []);
const station = computed(() => (auswahl.value?.art === 'station' ? stationen.value.find((s) => s.id === (auswahl.value as { id: string }).id) ?? null : null));
const szAuswahl = computed(() => (auswahl.value?.art === 'seezeichen' ? auswahl.value.z : null));
const chatAuswahl = computed(() => {
  const a = auswahl.value;
  if (a?.art !== 'chat') return [];
  return orte.value.filter((o) => a.ids.includes(o.id));
});
const ortAuswahl = computed(() => (auswahl.value?.art === 'ort' ? auswahl.value.id : null));
const neuAuswahl = computed(() => (auswahl.value?.art === 'neu'
  ? { breite: auswahl.value.breite, laenge: auswahl.value.laenge, name: auswahl.value.name, kategorie: auswahl.value.kategorie } : null));

let timer: ReturnType<typeof setTimeout> | undefined;
async function statusAbwarten() {
  try {
    const s = await api.tidenKarteStatus();
    status.value = s;
    if (!s.bereit) timer = setTimeout(statusAbwarten, s.laeuft ? 4000 : 15000);
  } catch {
    timer = setTimeout(statusAbwarten, 15000);
  }
}

async function laden() {
  try {
    daten.value = await api.tidenKarte();
    status.value = daten.value.karte;
    if (!status.value.bereit) timer = setTimeout(statusAbwarten, 3000);
  } catch (e) {
    fehler.value = (e as Error).message;
    return;
  }
  api.tidenKarteWetter()
    .then((w) => (wetter.value = new Map((w ?? []).map((x) => [x.id, x]))))
    .catch(() => { /* ohne Wetter: nur die Tiden */ });
  if (chatAn.value) api.chatOrte().then((o) => (orte.value = o)).catch(() => { /* ohne Chat-Punkte */ });
  void orteLaden();
  void gewaesserLaden();
  if (zeigeSeezeichen.value) void seezeichenLaden();
  if (zeigeWind.value) void windLaden();
  api.tidenKarteStroemung(true)
    .then((s) => {
      stromEingerichtet.value = s.aktiv;
      if (s.aktiv && zeigeStrom.value) void stromLaden();
    })
    .catch(() => { /* ohne Strömung */ });
}

async function orteLaden() {
  try {
    ortListe.value = await api.orte();
  } catch {
    return; /* ohne markierte Orte */
  }
  if (zielOrt) {
    const o = ortListe.value.find((x) => x.id === zielOrt);
    zielOrt = null;
    if (o) {
      if (!zeigeOrte.value) orteUmschalten();
      auswahl.value = { art: 'ort', id: o.id };
      if (karte.value) karte.value.zentrieren(o.breite, o.laenge, 10);
      else zentrierenSpaeter = o;
    }
  }
}
/** Ort zum Zentrieren, falls die Karte beim Laden der Orte noch nicht stand. */
let zentrierenSpaeter: OrtKurz | null = null;
watch(karte, (k) => {
  if (k && zentrierenSpaeter) {
    k.zentrieren(zentrierenSpaeter.breite, zentrierenSpaeter.laenge, 10);
    zentrierenSpaeter = null;
  }
});

function orteUmschalten() {
  zeigeOrte.value = !zeigeOrte.value;
  localStorage.setItem(SPEICHER_ORTE, zeigeOrte.value ? '1' : '0');
  if (!zeigeOrte.value && (auswahl.value?.art === 'ort' || auswahl.value?.art === 'neu')) auswahl.value = null;
}

/** Rechtsklick bzw. langes Halten auf die Karte: dort einen Ort markieren. */
// ---------- Flüsse, Kanäle und Schleusen ----------
const SPEICHER_SCHLEUSEN = 'verein.tiden.karte.schleusen';
const zeigeSchleusen = ref(localStorage.getItem(SPEICHER_SCHLEUSEN) !== '0');
const gewaesser = ref<KartenGewaesser | null>(null);
/** Linie mit Begrenzungsrechteck (Grad) für das Weglassen außerhalb des Ausschnitts. */
interface FlussLinie { name: string; meter: number; minPx: number; klein: boolean; b0: number; b1: number; l0: number; l1: number; p: number[] }
const fluesse = shallowRef<FlussLinie[]>([]);
let fluesseStand: string | null = null;
let gwTimer: ReturnType<typeof setTimeout> | undefined;

function linieVorbereiten(f: KartenFluss): FlussLinie {
  let b0 = 90, b1 = -90, l0 = 180, l1 = -180;
  for (let i = 0; i < f.p.length; i += 2) {
    b0 = Math.min(b0, f.p[i]!); b1 = Math.max(b1, f.p[i]!);
    l0 = Math.min(l0, f.p[i + 1]!); l1 = Math.max(l1, f.p[i + 1]!);
  }
  return { name: f.name, meter: f.meter, minPx: f.k ? 1 : f.meter >= 50 ? 2.2 : 1.4, klein: !!f.k, b0, b1, l0, l1, p: f.p };
}

async function gewaesserLaden() {
  try {
    const g = await api.tidenGewaesser();
    gewaesser.value = g;
    if (g.laedt) gwTimer = setTimeout(gewaesserLaden, 8000);
    flaechenNachladen();
    if (g.bereit && g.stand && g.stand !== fluesseStand) {
      fluesseStand = g.stand;
      fluesse.value = (await api.tidenFluesse(g.stand)).map(linieVorbereiten);
    }
  } catch { /* ohne Flüsse und Schleusen */ }
}

/** Binnenwasserflächen je Kachel (Zoom 8), ab FLAECHEN_AB geladen; Begrenzung in Grad zum Weglassen außerhalb des Ausschnitts. */
const FLAECHEN_AB = 10;
interface FlaecheVor { b0: number; b1: number; l0: number; l1: number; r: number[][] }
const flKacheln = shallowReactive(new Map<string, FlaecheVor[]>());
const flLaufend = new Set<string>();
function flaecheVorbereiten(f: KartenFlaeche): FlaecheVor {
  let b0 = 90, b1 = -90, l0 = 180, l1 = -180;
  for (const ring of f.r) for (let i = 0; i < ring.length; i += 2) {
    b0 = Math.min(b0, ring[i]!); b1 = Math.max(b1, ring[i]!); l0 = Math.min(l0, ring[i + 1]!); l1 = Math.max(l1, ring[i + 1]!);
  }
  return { b0, b1, l0, l1, r: f.r };
}
/** Befahrbare Binnenseen (IJsselmeer, Mälaren …): einmal geladen, auf allen Zoomstufen Wasser. */
const seen = shallowRef<FlaecheVor[]>([]);
let seenGeladen = '';
function seenLaden() {
  const stand = gewaesser.value?.seenStand;
  if (!stand || seenGeladen === stand) return;
  seenGeladen = stand;
  api.tidenSeen(stand).then((l) => { seen.value = l.map(flaecheVorbereiten); }).catch(() => { seenGeladen = ''; });
}
let flTimer: ReturnType<typeof setTimeout> | undefined;
function flaechenNachladen() {
  seenLaden();
  clearTimeout(flTimer);
  flTimer = setTimeout(() => {
    const v = sicht.value;
    const stand = gewaesser.value?.flaechenStand;
    if (!v || !stand || v.zoom < FLAECHEN_AB) return;
    for (const k of kachelnImAusschnitt(v.x0, v.y0, v.x1, v.y1)) {
      const key = `${stand}/${k.x}/${k.y}`;
      if (flKacheln.has(key) || flLaufend.has(key)) continue;
      flLaufend.add(key);
      api.tidenFlaechen(k.x, k.y, stand)
        .then((l) => flKacheln.set(key, l.map(flaecheVorbereiten)))
        .catch(() => { /* nächster Versuch beim nächsten Verschieben */ })
        .finally(() => flLaufend.delete(key));
    }
  }, 150);
}

/** Sichtbare Binnenwasserflächen als ein Pfad (gerade-ungerade), jede Fläche nur einmal, auch wenn sie in mehreren Kacheln liegt. */
function flaechenZeichnen(projizieren: (b: number, l: number) => { x: number; y: number }, zoom: number, breite: number, hoehe: number) {
  const stand = gewaesser.value?.flaechenStand;
  const gesehen = new Set<FlaecheVor>();
  let d = '';
  const listen: FlaecheVor[][] = [seen.value];
  if (zoom >= FLAECHEN_AB && stand) {
    for (const [key, liste] of flKacheln) if (key.startsWith(`${stand}/`)) listen.push(liste);
  }
  for (const liste of listen) {
    for (const f of liste) {
      if (gesehen.has(f)) continue;
      gesehen.add(f);
      const lo = projizieren(f.b1, f.l0);
      const ru = projizieren(f.b0, f.l1);
      if (ru.x < -10 || lo.x > breite + 10 || lo.y > hoehe + 10 || ru.y < -10 || (ru.x - lo.x < 1 && ru.y - lo.y < 1)) continue;
      for (const ring of f.r) {
        // Punkte, die kaum einen Pixel weiter liegen, weglassen (große Seen beim Herauszoomen).
        let px = NaN, py = NaN, n = 0;
        for (let i = 0; i < ring.length; i += 2) {
          const q = projizieren(ring[i]!, ring[i + 1]!);
          if (i && i < ring.length - 2 && Math.abs(q.x - px) < 0.8 && Math.abs(q.y - py) < 0.8) continue;
          d += `${n++ ? 'L' : 'M'}${q.x.toFixed(1)},${q.y.toFixed(1)}`;
          px = q.x; py = q.y;
        }
        d += 'Z';
      }
    }
  }
  return d;
}

// Marinas
const SPEICHER_MARINAS = 'verein.tiden.karte.marinas';
const zeigeMarinas = ref(localStorage.getItem(SPEICHER_MARINAS) !== '0');
function marinasUmschalten() {
  zeigeMarinas.value = !zeigeMarinas.value;
  localStorage.setItem(SPEICHER_MARINAS, zeigeMarinas.value ? '1' : '0');
  if (!zeigeMarinas.value && auswahl.value?.art === 'marina') auswahl.value = null;
}
/** Markierter Ort im Umkreis von 150 m einer Marina (z. B. aus „Als Ort markieren“) – dann steht dort die Raute, nicht der Anker. */
function ortBei(m: KartenMarina) {
  return ortListe.value.find((o) => Math.abs(o.breite - m.breite) < 0.0014
    && Math.abs(o.laenge - m.laenge) * Math.cos((m.breite * Math.PI) / 180) < 0.0014) ?? null;
}
/** Marinas ab Zoom 9, Namen ab Zoom 11; ohne die, an denen (sichtbar) ein markierter Ort liegt. */
function marinaMarken(projizieren: (b: number, l: number) => { x: number; y: number }, zoom: number, breite: number, hoehe: number) {
  if (!zeigeMarinas.value || zoom < 9 || !gewaesser.value?.marinas) return (zuletzt.marinas = []);
  return (zuletzt.marinas = gewaesser.value.marinas.flatMap((m) => {
    if (zeigeOrte.value && ortBei(m)) return [];
    const q = projizieren(m.breite, m.laenge);
    return q.x < -20 || q.y < -20 || q.x > breite + 20 || q.y > hoehe + 20 ? [] : [{ m, x: q.x, y: q.y, name: zoom >= 11 && m.name !== 'Marina' }];
  }));
}
const marina = computed(() => (auswahl.value?.art === 'marina' ? auswahl.value.m : null));
function marinaWaehlen(m: KartenMarina) {
  if (karte.value?.warGezogen()) return;
  auswahl.value = { art: 'marina', m };
}
function marinaAlsOrt(m: KartenMarina) {
  if (!zeigeOrte.value) orteUmschalten();
  auswahl.value = { art: 'neu', breite: m.breite, laenge: m.laenge, name: m.name === 'Marina' ? '' : m.name, kategorie: 'Marina' };
}

/** Ab diesem Zoom kommen kleine Flüsse und Kanäle ohne Angaben zur Schifffahrt dazu. */
const KLEINE_FLUESSE_AB = 10;
/** Beim Herauszoomen nur breite Wasserstraßen (geschätzte Breite in Metern), damit die Übersicht nicht zuläuft. */
function mindestBreite(zoom: number) {
  return zoom < 7 ? 120 : zoom < 8 ? 70 : zoom < 9 ? 40 : 0;
}
/** Flüsse als Wasserlinien: Breite in Metern, mindestens 1,4 bzw. 2,2 Bildpunkte (kleine 1), nur was im Ausschnitt liegt. */
function fluesseZeichnen(projizieren: (b: number, l: number) => { x: number; y: number }, zoom: number, breite: number, hoehe: number) {
  const linien: { d: string; w: number }[] = [];
  const min = mindestBreite(zoom);
  for (const f of fluesse.value) {
    if ((f.klein && (!zeigeKlein.value || zoom < KLEINE_FLUESSE_AB)) || f.meter < min) continue;
    const lo = projizieren(f.b1, f.l0);
    const ru = projizieren(f.b0, f.l1);
    if (ru.x < -30 || lo.x > breite + 30 || lo.y > hoehe + 30 || ru.y < -30) continue;
    let d = '';
    for (let i = 0; i < f.p.length; i += 2) {
      const q = projizieren(f.p[i]!, f.p[i + 1]!);
      d += `${i ? 'L' : 'M'}${q.x.toFixed(1)},${q.y.toFixed(1)}`;
    }
    linien.push({ d, w: Math.max(f.minPx, f.meter / meterProPixel((f.b0 + f.b1) / 2, zoom)) });
  }
  return linien;
}

function schleusenUmschalten() {
  zeigeSchleusen.value = !zeigeSchleusen.value;
  localStorage.setItem(SPEICHER_SCHLEUSEN, zeigeSchleusen.value ? '1' : '0');
  if (!zeigeSchleusen.value && auswahl.value?.art === 'schleuse') auswahl.value = null;
}

/** Schleusen ab Zoom 8, Namen ab Zoom 11. */
function schleusenMarken(projizieren: (b: number, l: number) => { x: number; y: number }, zoom: number, breite: number, hoehe: number) {
  if (!zeigeSchleusen.value || zoom < 8 || !gewaesser.value) return (zuletzt.schleusen = []);
  return (zuletzt.schleusen = gewaesser.value.schleusen.flatMap((s) => {
    const q = projizieren(s.breite, s.laenge);
    return q.x < -20 || q.y < -20 || q.x > breite + 20 || q.y > hoehe + 20 ? [] : [{ s, x: q.x, y: q.y, name: zoom >= 11 }];
  }));
}

const schleuse = computed<KartenSchleuse | null>(() => {
  const a = auswahl.value;
  return a?.art === 'schleuse' ? gewaesser.value?.schleusen.find((s) => s.schluessel === a.schluessel) ?? null : null;
});
function schleuseWaehlen(s: KartenSchleuse) {
  if (karte.value?.warGezogen()) return;
  pflege.value = null;
  auswahl.value = { art: 'schleuse', schluessel: s.schluessel };
}

/** Vereinsangaben pflegen (hafen.bearbeiten). */
const darfSchleusenPflegen = computed(() => auth.hat('hafen.bearbeiten'));
const pflege = ref<SchleuseVereinEingabe | null>(null);
const pflegeFehler = ref('');
function pflegeBeginnen(s: KartenSchleuse) {
  const v = s.verein;
  pflegeFehler.value = '';
  pflege.value = {
    schluessel: s.schluessel, name: s.name, ukw: v?.ukw ?? s.ukw, telefon: v?.telefon ?? s.telefon,
    zeiten: v?.zeiten ?? (zeitenZeilen(s.zeiten).join('\n') || null), hinweis: v?.hinweis ?? null, quelle: v?.quelle ?? null,
    geprueft: v?.geprueft ?? new Date().toISOString().slice(0, 10),
  };
}
async function pflegeSpeichern() {
  if (!pflege.value) return;
  try {
    await api.schleuseSpeichern({ ...pflege.value, geprueft: pflege.value.geprueft || null });
    pflege.value = null;
    await gewaesserLaden();
  } catch (e) {
    pflegeFehler.value = (e as Error).message;
  }
}
async function vereinsangabenEntfernen(s: KartenSchleuse) {
  try {
    await api.schleuseZuruecksetzen(s.schluessel);
    pflege.value = null;
    await gewaesserLaden();
  } catch (e) {
    pflegeFehler.value = (e as Error).message;
  }
}

// ---------- Tidenhäfen und OpenSeaMap ----------
const SPEICHER_HAEFEN = 'verein.tiden.karte.haefen';
const SPEICHER_OSM = 'verein.tiden.karte.openseamap';
/** Punkte der Häfen mit Tidenauskunft (mit Namen und Hoch-/Niedrigwasser). */
const zeigeHaefen = ref(localStorage.getItem(SPEICHER_HAEFEN) !== '0');
function haefenUmschalten() {
  zeigeHaefen.value = !zeigeHaefen.value;
  localStorage.setItem(SPEICHER_HAEFEN, zeigeHaefen.value ? '1' : '0');
  if (!zeigeHaefen.value && auswahl.value?.art === 'station') auswahl.value = null;
}
/** Komplette Seezeichen-Ebene von OpenSeaMap als Kacheln (über den eigenen Server, zwischengespeichert). */
const zeigeOsm = ref(localStorage.getItem(SPEICHER_OSM) === '1');
function osmUmschalten() {
  zeigeOsm.value = !zeigeOsm.value;
  localStorage.setItem(SPEICHER_OSM, zeigeOsm.value ? '1' : '0');
}
const OSM_MIN = 6;
const OSM_MAX = 16;
const MERCATOR_GRENZE = 85.0511287798;
/** OpenSeaMap-Kacheln im Ausschnitt: Zoomstufe gerundet, Lage aus der Projektion (Mercator ist in Kachelkoordinaten linear). */
function osmKacheln(projizieren: (b: number, l: number) => { x: number; y: number }, zoom: number, breite: number, hoehe: number) {
  if (!zeigeOsm.value || zoom < OSM_MIN - 0.5) return [];
  const tz = Math.min(OSM_MAX, Math.max(OSM_MIN, Math.round(zoom)));
  const n = 2 ** tz;
  const a = projizieren(MERCATOR_GRENZE, -180);
  const e = projizieren(-MERCATOR_GRENZE, 180);
  const w = (e.x - a.x) / n;
  const h = (e.y - a.y) / n;
  const kacheln: { key: string; src: string; x: number; y: number; w: number; h: number }[] = [];
  const x0 = Math.max(0, Math.floor(-a.x / w)), x1 = Math.min(n - 1, Math.floor((breite - a.x) / w));
  const y0 = Math.max(0, Math.floor(-a.y / h)), y1 = Math.min(n - 1, Math.floor((hoehe - a.y) / h));
  if ((x1 - x0 + 1) * (y1 - y0 + 1) > 120) return [];
  for (let ty = y0; ty <= y1; ty++) {
    for (let tx = x0; tx <= x1; tx++) {
      kacheln.push({ key: `${tz}/${tx}/${ty}`, src: url(`/api/tiden/karte/openseamap/${tz}/${tx}/${ty}`), x: a.x + tx * w, y: a.y + ty * h, w, h });
    }
  }
  return kacheln;
}

// ---------- Namen in der Karte ----------
/** Kleine Flüsse und Kanäle ohne Angaben zur Schifffahrt (Gräben, Stadtkanäle, Tiefs): nur auf Wunsch. */
const SPEICHER_KLEIN = 'verein.tiden.karte.kleingewaesser';
const zeigeKlein = ref(localStorage.getItem(SPEICHER_KLEIN) === '1');
function kleinUmschalten() {
  zeigeKlein.value = !zeigeKlein.value;
  localStorage.setItem(SPEICHER_KLEIN, zeigeKlein.value ? '1' : '0');
}
const SPEICHER_NAMEN = 'verein.tiden.karte.namen';
/** Namen aller Objekte (Häfen, Orte, Seezeichen, Schleusen, Marinas) an der Marke; aus: nur beim Zeigen bzw. im Fenster. */
const zeigeNamen = ref(localStorage.getItem(SPEICHER_NAMEN) !== '0');
function namenUmschalten() {
  zeigeNamen.value = !zeigeNamen.value;
  localStorage.setItem(SPEICHER_NAMEN, zeigeNamen.value ? '1' : '0');
}

// ---------- Maßstab und Distanzkreise ----------
/** Winddrehung bis zum gewählten Zeitpunkt als schattierte Kreissektoren am Windpfeil (hell = bald, schwarz = später). */
const SPEICHER_DREHUNG = 'verein.tiden.karte.winddrehung';
const zeigeDrehung = ref(localStorage.getItem(SPEICHER_DREHUNG) === '1');
function drehungUmschalten() {
  zeigeDrehung.value = !zeigeDrehung.value;
  localStorage.setItem(SPEICHER_DREHUNG, zeigeDrehung.value ? '1' : '0');
}
/** Windpfeile: Länge nach Windstärke (Vorgabe an) und Farbe nach Windstärke (Vorgabe aus). */
const SPEICHER_WINDLAENGE = 'verein.tiden.karte.windlaenge';
const SPEICHER_WINDFARBE = 'verein.tiden.karte.windfarbe';
const windLaengeNachBft = ref(localStorage.getItem(SPEICHER_WINDLAENGE) !== '0');
const windFarbeNachBft = ref(localStorage.getItem(SPEICHER_WINDFARBE) === '1');
function windLaengeUmschalten() {
  windLaengeNachBft.value = !windLaengeNachBft.value;
  localStorage.setItem(SPEICHER_WINDLAENGE, windLaengeNachBft.value ? '1' : '0');
}
function windFarbeUmschalten() {
  windFarbeNachBft.value = !windFarbeNachBft.value;
  localStorage.setItem(SPEICHER_WINDFARBE, windFarbeNachBft.value ? '1' : '0');
}
/** Analoge Uhr oben rechts: dargestellter Zeitpunkt. */
const SPEICHER_UHR = 'verein.tiden.karte.uhr';
const zeigeUhr = ref(localStorage.getItem(SPEICHER_UHR) === '1');
function uhrUmschalten() {
  zeigeUhr.value = !zeigeUhr.value;
  localStorage.setItem(SPEICHER_UHR, zeigeUhr.value ? '1' : '0');
}
const uhrZeit = computed(() => {
  const h = stunden.value[schritt.value] ?? 0;
  return h > 0 ? Date.parse(startZeit.value) + h * 3_600_000 : Date.now();
});

/**
 * Kreissektoren der Winddrehung: je Stunde von jetzt bis zum gewählten Schritt ein Sektor zwischen der Richtung zu Beginn und
 * am Ende der Stunde (kürzerer Weg), um den Mittelpunkt des Pfeils in Pfeilrichtung (wohin der Wind weht). Grau von hell
 * (bald) bis schwarz (zuletzt); später gezeichnete liegen oben, so bleibt bei Hin- und Herdrehen der Verlauf erkennbar.
 */
function drehSektoren(werte: readonly (WindWert | null)[], bis: number, x: number, y: number, radius: number) {
  const erg: { d: string; farbe: string }[] = [];
  if (bis < 1) return erg;
  const punkt = (a: number) => {
    const r = (a * Math.PI) / 180;
    return `${(x + Math.sin(r) * radius).toFixed(1)},${(y - Math.cos(r) * radius).toFixed(1)}`;
  };
  for (let i = 0; i < bis; i++) {
    const a = werte[i];
    const b = werte[i + 1];
    if (!a || !b) continue;
    const von = richtungNach(a.grad);
    const delta = ((richtungNach(b.grad) - von + 540) % 360) - 180;
    if (Math.abs(delta) < 1) continue;
    const t = bis === 1 ? 1 : i / (bis - 1);
    const grau = Math.round(225 * (1 - t));
    erg.push({
      d: `M${x.toFixed(1)},${y.toFixed(1)}L${punkt(von)}A${radius},${radius} 0 0 ${delta > 0 ? 1 : 0} ${punkt(von + delta)}Z`,
      farbe: `rgb(${grau},${grau},${grau})`,
    });
  }
  return erg;
}

const SPEICHER_MASSSTAB = 'verein.tiden.karte.massstab';
const SPEICHER_EINHEIT = 'verein.tiden.karte.einheit';
const zeigeMassstab = ref(localStorage.getItem(SPEICHER_MASSSTAB) !== '0');
function massstabUmschalten() {
  zeigeMassstab.value = !zeigeMassstab.value;
  localStorage.setItem(SPEICHER_MASSSTAB, zeigeMassstab.value ? '1' : '0');
}
/** Mitte der Distanzkreise (nicht gespeichert – gilt bis zum Entfernen oder Verlassen der Karte). */
const kreisMitte = ref<{ breite: number; laenge: number } | null>(null);
const kreisEinheit = ref<Einheit>(localStorage.getItem(SPEICHER_EINHEIT) === 'km' ? 'km' : 'sm');
watch(kreisEinheit, (e) => localStorage.setItem(SPEICHER_EINHEIT, e));
function kreiseSetzen(breite: number, laenge: number) {
  kreisMitte.value = { breite, laenge };
  auswahl.value = null;
}

/** Ringe um die Mitte als SVG-Pfade mit Beschriftung am Nordpunkt; Abstand je nach Zoom, bis an den Rand des Ausschnitts. */
function kreiseZeichnen(projizieren: (b: number, l: number) => { x: number; y: number }, zoom: number, breite: number, hoehe: number) {
  const m = kreisMitte.value;
  if (!m) return null;
  const mitte = projizieren(m.breite, m.laenge);
  const ecken = [[0, 0], [breite, 0], [0, hoehe], [breite, hoehe]].map(([x, y]) => Math.hypot(x! - mitte.x, y! - mitte.y));
  const reichweite = Math.max(...ecken);
  return {
    mitte,
    ringe: ringe(m.breite, zoom, kreisEinheit.value, reichweite).map((r) => {
      const pkt = kreis(m.breite, m.laenge, r.meter).map((g) => projizieren(g.breite, g.laenge));
      const d = `M${pkt.map((q) => `${q.x.toFixed(1)},${q.y.toFixed(1)}`).join('L')}Z`;
      return { d, text: `${zahl(r.wert)} ${kreisEinheit.value}`, lx: pkt[0]!.x, ly: pkt[0]!.y };
    }),
  };
}

function markieren(p: { breite: number; laenge: number }) {
  if (!zeigeOrte.value) orteUmschalten();
  auswahl.value = { art: 'neu', breite: p.breite, laenge: p.laenge };
}

function ortWaehlen(o: OrtKurz) {
  if (karte.value?.warGezogen()) return;
  auswahl.value = { art: 'ort', id: o.id };
}

async function ortGeaendert(id: string | null) {
  await orteLaden();
  if (id) auswahl.value = { art: 'ort', id };
}

let szTimer: ReturnType<typeof setTimeout> | undefined;
async function seezeichenLaden() {
  try {
    const a = await api.tidenSeezeichen();
    seezeichen.value = a.liste;
    if (a.stand !== szStand.value) szKacheln.clear();
    szStand.value = a.stand;
    seezeichenHinweis.value = a.laedt ? 'Seezeichen werden geladen …' : a.fehler ?? (a.bereit ? '' : 'Seezeichen sind noch nicht verfügbar.');
    if (a.laedt && zeigeSeezeichen.value) szTimer = setTimeout(seezeichenLaden, 5000);
    kachelnNachladen();
  } catch {
    seezeichenHinweis.value = 'Seezeichen sind gerade nicht verfügbar.';
  }
}

/** Tonnen und Baken der sichtbaren Kacheln holen (erst ab Zoom KACHELN_AB, jede Kachel einmal je Stand). */
let kachelTimer: ReturnType<typeof setTimeout> | undefined;
function kachelnNachladen() {
  clearTimeout(kachelTimer);
  kachelTimer = setTimeout(() => {
    const v = sicht.value;
    const stand = szStand.value;
    if (!zeigeSeezeichen.value || !v || !stand || v.zoom < KACHELN_AB) return;
    for (const k of kachelnImAusschnitt(v.x0, v.y0, v.x1, v.y1)) {
      const key = `${stand}/${k.x}/${k.y}`;
      if (szKacheln.has(key) || szLaufend.has(key)) continue;
      szLaufend.add(key);
      api.tidenSeezeichenKachel(k.x, k.y, stand)
        .then((l) => szKacheln.set(key, l.filter((z) => !z.wichtig)))
        .catch(() => { /* nächster Versuch beim nächsten Verschieben */ })
        .finally(() => szLaufend.delete(key));
    }
  }, 150);
}

function beiAnsicht(a: { zoom: number; x0: number; y0: number; x1: number; y1: number }) {
  sicht.value = { zoom: a.zoom, x0: a.x0, y0: a.y0, x1: a.x1, y1: a.y1 };
  nahe.value = null;
  kachelnNachladen();
  flaechenNachladen();
}

function seezeichenModus(m: SzModus) {
  szModus.value = m;
  localStorage.setItem(SPEICHER_SZ, m);
  if (zeigeSeezeichen.value && !szStand.value) void seezeichenLaden();
  else kachelnNachladen();
  if (!zeigeSeezeichen.value && auswahl.value?.art === 'seezeichen') auswahl.value = null;
}

// ---------- Windquellen: DWD-Stationen, Modellraster (über Open-Meteo) oder eigene Mischung ----------
const SPEICHER_WINDQUELLE = 'verein.tiden.karte.windquelle';
const STATIONEN = 'dwd_mosmix';
const windQuelle = ref(localStorage.getItem(SPEICHER_WINDQUELLE) || STATIONEN);
const windQuellen = ref<WindQuelle[]>([]);
const windQuelleInfo = computed(() => windQuellen.value.find((q) => q.id === windQuelle.value) ?? null);
/** Wind als Raster (Modell oder Mischung) statt an Stationen. */
const windRaster = computed(() => windQuelle.value !== STATIONEN);
async function windQuellenLaden() {
  try {
    windQuellen.value = await api.tidenWindQuellen();
  } catch {
    windQuellen.value = [];
  }
}
/** Kurzangabe in der Auswahl: wie weit die Quelle vorhersagt. */
function quelleKurz(q: WindQuelle) {
  if (q.art === 'stationen') return 'Stationen, bis +240 h';
  if (!q.vorhersageBis) return q.art === 'eigene' ? 'Mittel der Modelle' : q.raster;
  const h = Math.max(0, Math.round((new Date(q.vorhersageBis).getTime() - Date.now()) / 3_600_000));
  return `${q.raster.replace('Raster ', '')}, bis +${h} h`;
}
function windQuelleWaehlen(id: string) {
  windQuelle.value = id;
  localStorage.setItem(SPEICHER_WINDQUELLE, id);
  wind.value = null;
  void windLaden();
}
/** Ist die Mischung an diesem Punkt unsicher (Modelle weit auseinander)? */
function unsicher(w: WindWert | null | undefined) {
  return !!w && ((w.streuungKn ?? 0) >= 5 || (w.streuungGrad ?? 0) >= 35);
}

/** Fortschritt eines laufenden Abrufs auf dem Server (Prozent), solange noch keine Pfeile da sind. */
const windFortschritt = ref<number | null>(null);
const stromFortschritt = ref<number | null>(null);
/** Solange der Server noch lädt, alle zwei Sekunden nachfragen. */
const NACHFRAGEN_MS = 2000;

let windTimer: ReturnType<typeof setTimeout> | undefined;
async function windLaden() {
  if (!windQuellen.value.length) void windQuellenLaden();
  let nochmal = false;
  try {
    if (windRaster.value) {
      windHinweis.value = wind.value ? '' : 'Wind wird geladen …';
      const w = await api.tidenWindModell(windQuelle.value);
      nochmal = !!w.laedt;
      if (w.stationen.length || !wind.value?.stationen.length) wind.value = w;
      windFortschritt.value = w.laedt && !w.stationen.length ? w.fortschritt ?? 0 : null;
      windHinweis.value = wind.value?.stationen.length ? '' : w.laedt ? 'Wind wird geladen …' : 'Wind derzeit nicht verfügbar.';
      if (!w.laedt) void windQuellenLaden();
    } else {
      const w = await api.tidenKarteWind();
      wind.value = w ?? null;
      windHinweis.value = !w ? 'Wettervorhersage ist abgeschaltet.'
        : w.stationen.some((s) => s.verfuegbar) ? '' : 'Wind derzeit nicht verfügbar.';
    }
  } catch {
    windHinweis.value = 'Wind derzeit nicht verfügbar.';
    windFortschritt.value = null;
  }
  clearTimeout(windTimer);
  if (zeigeWind.value) windTimer = setTimeout(windLaden, nochmal ? NACHFRAGEN_MS : 30 * 60_000);
}

let stromTimer: ReturnType<typeof setTimeout> | undefined;
async function stromLaden() {
  stromHinweis.value = strom.value ? '' : 'Strömung wird geladen …';
  let nochmal = false;
  try {
    const s = await api.tidenKarteStroemung();
    nochmal = !!s.laedt;
    if (s.verfuegbar || !strom.value?.verfuegbar) strom.value = s;
    stromFortschritt.value = s.laedt && !s.verfuegbar ? s.fortschritt ?? 0 : null;
    stromHinweis.value = strom.value?.verfuegbar ? '' : s.hinweis ?? 'Strömung derzeit nicht verfügbar.';
  } catch {
    stromHinweis.value = 'Strömung derzeit nicht verfügbar.';
    stromFortschritt.value = null;
  }
  clearTimeout(stromTimer);
  if (zeigeStrom.value) stromTimer = setTimeout(stromLaden, nochmal ? NACHFRAGEN_MS : 30 * 60_000);
}

function windUmschalten() {
  zeigeWind.value = !zeigeWind.value;
  localStorage.setItem(SPEICHER_WIND, zeigeWind.value ? '1' : '0');
  if (zeigeWind.value) void windLaden();
  else clearTimeout(windTimer);
}
function stromUmschalten() {
  zeigeStrom.value = !zeigeStrom.value;
  localStorage.setItem(SPEICHER_STROM, zeigeStrom.value ? '1' : '0');
  if (zeigeStrom.value) void stromLaden();
  else clearTimeout(stromTimer);
}

/** Zeitschritte und Bezugszeit der Pfeile (vom Wind, sonst von der Strömung). */
const stunden = computed(() => wind.value?.stunden ?? strom.value?.stunden ?? STUNDEN);
const startZeit = computed(() => wind.value?.start ?? strom.value?.start ?? new Date().toISOString());
const zeitAn = computed(() => zeigeWind.value || (zeigeStrom.value && stromEingerichtet.value));
function schrittWechseln(d: number) {
  schritt.value = Math.max(0, Math.min(stunden.value.length - 1, schritt.value + d));
}
watch(stunden, (h) => { if (schritt.value >= h.length) schritt.value = 0; });

const ebenenAnzahl = computed(() => [zeigeSeezeichen.value, zeigeWind.value, zeigeStrom.value && stromEingerichtet.value, chatAn.value && zeigeChat.value,
  zeigeOrte.value]
  .filter(Boolean).length);

/** Quellenangaben unter der Karte für die eingeschalteten Ebenen. */
const quellen = computed(() => {
  const q: string[] = [];
  if (zeigeSeezeichen.value) q.push('Seezeichen: OpenSeaMap (ODbL)');
  if (zeigeOsm.value) q.push('Seekarten-Ebene: © OpenSeaMap-Mitwirkende (CC BY-SA 2.0)');
  if (zeigeWind.value && wind.value) q.push(windRaster.value ? 'Wind: Open-Meteo.com (Modelle von DWD, Météo-France, KNMI, DMI, ECMWF, NOAA), CC BY 4.0' : 'Wind: Deutscher Wetterdienst (DWD), MOSMIX');
  if (zeigeStrom.value && strom.value?.quelle) q.push(`Strömung: ${strom.value.quelle}`);
  return q;
});
function chatUmschalten() {
  zeigeChat.value = !zeigeChat.value;
  localStorage.setItem(SPEICHER_CHAT, zeigeChat.value ? '1' : '0');
  if (auswahl.value?.art === 'chat') auswahl.value = null;
}

// ---------- Eigene Position (GPS des Geräts) ----------
const SPEICHER_POSITION = 'verein.tiden.karte.position';
const zeigePosition = ref(localStorage.getItem(SPEICHER_POSITION) === '1');
const position = ref<{ breite: number; laenge: number; genauigkeit: number; kurs: number | null; zeit: number } | null>(null);
const positionHinweis = ref('');
/** Beim ersten Fix nach „Zu mir“ auf die Position springen. */
let positionZentrieren = false;
let positionWatch: number | null = null;

function positionVerfolgen() {
  if (positionWatch !== null) return;
  if (!window.isSecureContext || !navigator.geolocation) {
    positionHinweis.value = 'Die Position gibt es nur über eine sichere Verbindung (https).';
    return;
  }
  positionHinweis.value = 'Suche GPS …';
  positionWatch = navigator.geolocation.watchPosition((p) => {
    const kurs = p.coords.heading;
    position.value = { breite: p.coords.latitude, laenge: p.coords.longitude, genauigkeit: Math.round(p.coords.accuracy),
      kurs: kurs !== null && !Number.isNaN(kurs) && (p.coords.speed ?? 0) > 0.5 ? kurs : null, zeit: p.timestamp };
    positionHinweis.value = '';
    if (positionZentrieren) {
      positionZentrieren = false;
      karte.value?.zentrieren(p.coords.latitude, p.coords.longitude, 11);
    }
  }, (e) => {
    positionHinweis.value = e.code === e.PERMISSION_DENIED ? 'Standort nicht erlaubt – in den Einstellungen für diese Seite freigeben.'
      : 'Keine Position (kein GPS-Empfang?).';
  }, { enableHighAccuracy: true, maximumAge: 5000, timeout: 30000 });
}

function positionBeenden() {
  if (positionWatch !== null) navigator.geolocation.clearWatch(positionWatch);
  positionWatch = null;
  position.value = null;
  positionHinweis.value = '';
}

function positionUmschalten() {
  zeigePosition.value = !zeigePosition.value;
  localStorage.setItem(SPEICHER_POSITION, zeigePosition.value ? '1' : '0');
  if (zeigePosition.value) positionVerfolgen();
  else positionBeenden();
}

/** „Zu mir“: Position einschalten und hinspringen. */
function zuMir() {
  if (!zeigePosition.value) {
    zeigePosition.value = true;
    localStorage.setItem(SPEICHER_POSITION, '1');
  }
  if (position.value) karte.value?.zentrieren(position.value.breite, position.value.laenge, 11);
  else positionZentrieren = true;
  positionVerfolgen();
}

/** Lage des Positionspunkts und Radius des Genauigkeitskreises in Bildpunkten. */
function positionZeichnen(projizieren: (b: number, l: number) => { x: number; y: number }, zoom: number) {
  const p = position.value;
  if (!p) return null;
  const { x, y } = projizieren(p.breite, p.laenge);
  return { x, y, r: Math.min(2000, p.genauigkeit / meterProPixel(p.breite, zoom)), kurs: p.kurs };
}

onMounted(() => {
  if (zeigePosition.value) positionVerfolgen();
});

// ---------- Boote: Position und Strecke (Handy-GPS an Bord, später AIS) ----------
interface BootPosition {
  bootId: string; name: string; eigen: boolean; freigabe: string;
  letzte: { zeit: string; breite: number; laenge: number; kurs: number | null; fahrt: number | null; genauigkeit: number | null; quelle: string } | null;
  heuteMeter: number; gesamtMeter: number; /** Abschnitte aus [Breite, Länge, Zeit] bzw. mit Liegezeit [Breite, Länge, Zeit, Bis] (Unix-Sekunden). */ linie: number[][][]; anBord: string[]; streckeMeter: number;
}
type StreckeArt = 'keine' | 'heute' | 'gesamt' | 'zeitraum';
const SPEICHER_BOOTE = 'verein.tiden.karte.boote';
const SPEICHER_STRECKE = 'verein.tiden.karte.strecke';
const SPEICHER_ZEITRAUM = 'verein.tiden.karte.zeitraum';
/** aus | eigen (Boote, die ich verwalte oder auf denen ich bin) | alle (dazu die öffentlich freigegebenen) | Id eines Bootes. */
const bootAnzeige = ref(localStorage.getItem(SPEICHER_BOOTE) ?? 'aus');
const streckeAnzeige = ref<StreckeArt>((localStorage.getItem(SPEICHER_STRECKE) as StreckeArt | null) ?? 'heute');
const tagIso = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
const zeitraum = reactive((() => {
  const gespeichert = JSON.parse(localStorage.getItem(SPEICHER_ZEITRAUM) ?? 'null') as { von: string; bis: string } | null;
  return gespeichert ?? { von: tagIso(new Date(Date.now() - 6 * 86_400_000)), bis: tagIso(new Date()) };
})());
/** Gerade gezeigte einzelne Fahrt (aus der Fahrtenliste am Boot); hat Vorrang vor „Strecke“. */
const fahrtAnzeige = ref<string | null>(props.fahrt ?? null);
const bootPositionen = ref<BootPosition[]>([]);
const booteHinweis = ref('');
const booteAn = computed(() => auth.modulAktiv('boote'));
let booteTimer: ReturnType<typeof setTimeout> | undefined;
let fahrtEinpassen = !!props.fahrt;

async function booteLaden() {
  clearTimeout(booteTimer);
  if (!booteAn.value || (bootAnzeige.value === 'aus' && !fahrtAnzeige.value)) return;
  try {
    const q = fahrtAnzeige.value ? `?fahrt=${fahrtAnzeige.value}`
      : streckeAnzeige.value === 'keine' ? ''
      : streckeAnzeige.value === 'zeitraum' ? `?strecke=zeitraum&von=${zeitraum.von}&bis=${zeitraum.bis}`
      : `?strecke=${streckeAnzeige.value}`;
    bootPositionen.value = await json<BootPosition[]>('GET', `/api/boote/positionen${q}`);
    booteHinweis.value = bootPositionen.value.length ? '' : 'Noch keine Bootspositionen (an Bord in der App „Aufzeichnen“).';
    if (fahrtAnzeige.value && bootPositionen.value[0]) {
      bootAnzeige.value = bootPositionen.value[0].bootId;
      if (fahrtEinpassen) einpassenAufLinie(bootPositionen.value[0]);
    }
  } catch {
    booteHinweis.value = fahrtAnzeige.value ? 'Diese Fahrt ist nicht (mehr) sichtbar.' : 'Bootspositionen nicht geladen.';
  }
  booteTimer = setTimeout(booteLaden, 30_000);
}
/** Karte auf die Linie zoomen; wartet, bis die Karte steht. */
function einpassenAufLinie(b: BootPosition, versuch = 0) {
  const punkte = b.linie.flat();
  if (!punkte.length) {
    fahrtEinpassen = false;
    return;
  }
  const br = punkte.map((p) => p[0]!);
  const la = punkte.map((p) => p[1]!);
  if (karte.value?.bereichZeigen(Math.min(...br), Math.min(...la), Math.max(...br), Math.max(...la))) fahrtEinpassen = false;
  else if (versuch < 50) setTimeout(() => einpassenAufLinie(b, versuch + 1), 200);
}
function fahrtSchliessen() {
  fahrtAnzeige.value = null;
  bootAnzeige.value = localStorage.getItem(SPEICHER_BOOTE) ?? 'aus';
  if (bootAnzeige.value === 'aus') bootPositionen.value = [];
  void booteLaden();
}
function booteWaehlen(w: string) {
  fahrtAnzeige.value = null;
  bootAnzeige.value = w;
  localStorage.setItem(SPEICHER_BOOTE, w);
  if (w === 'aus') bootPositionen.value = [];
  void booteLaden();
}
function streckeWaehlen(w: StreckeArt) {
  fahrtAnzeige.value = null;
  streckeAnzeige.value = w;
  localStorage.setItem(SPEICHER_STRECKE, w);
  void booteLaden();
}
function zeitraumGeaendert() {
  if (!zeitraum.von || !zeitraum.bis) return;
  if (zeitraum.von > zeitraum.bis) [zeitraum.von, zeitraum.bis] = [zeitraum.bis, zeitraum.von];
  localStorage.setItem(SPEICHER_ZEITRAUM, JSON.stringify(zeitraum));
  void booteLaden();
}
const sichtbareBoote = computed(() => bootPositionen.value.filter((b) => fahrtAnzeige.value
  || bootAnzeige.value === 'alle' || (bootAnzeige.value === 'eigen' ? b.eigen : b.bootId === bootAnzeige.value)));
const sm = (m: number) => (m / 1852).toLocaleString('de-DE', { maximumFractionDigits: 1, minimumFractionDigits: 1 });
const fmtTagKurz = (iso: string) => new Date(`${iso}T12:00:00`).toLocaleDateString('de-DE', { day: '2-digit', month: '2-digit', year: '2-digit' });
/** Text zur gezeigten Strecke in der Liste unter der Karte. */
const streckeText = computed(() => fahrtAnzeige.value ? 'diese Fahrt'
  : streckeAnzeige.value === 'zeitraum' ? `${fmtTagKurz(zeitraum.von)}–${fmtTagKurz(zeitraum.bis)}` : null);
function vorWann(iso: string) {
  const min = Math.round((Date.now() - new Date(iso).getTime()) / 60000);
  if (min < 1) return 'gerade eben';
  if (min < 60) return `vor ${min} min`;
  if (min < 48 * 60) return `vor ${Math.round(min / 60)} h`;
  return `vor ${Math.round(min / 1440)} Tagen`;
}
const kn = (ms: number | null) => (ms == null ? '' : `${(ms * 1.94384).toLocaleString('de-DE', { maximumFractionDigits: 1 })} kn`);
function zuBoot(b: BootPosition) {
  if (b.linie.length && (fahrtAnzeige.value || streckeAnzeige.value === 'zeitraum')) einpassenAufLinie(b);
  else if (b.letzte) karte.value?.zentrieren(b.letzte.breite, b.letzte.laenge, 12);
}

// Ankerwache der App: Kreis um den Ankerplatz.
const anker = ref<BordDienstStand | null>(null);
let ankerTimer: ReturnType<typeof setInterval> | undefined;
async function ankerLaden() {
  const s = await dienstStand().catch(() => null);
  anker.value = s?.anker && s.ankerBreite != null ? s : null;
}

/** Angetippter Punkt der Strecke: Uhrzeit und Datum darüber (ca. = zwischen zwei Datenpunkten geschätzt; bis = Liegezeit). */
interface StreckenPunkt { breite: number; laenge: number; zeit: number; bis?: number; ca: boolean }
const streckenPunkt = ref<StreckenPunkt | null>(null);
const uhrzeit = (s: number) => new Date(s * 1000).toLocaleTimeString('de-DE', { hour: '2-digit', minute: '2-digit' });
/** Uhrzeit, bei Liegezeit (ab einer Minute) „von–bis“ mit Datum, falls über Mitternacht. */
function punktUhr(p: { zeit: number; bis?: number; ca?: boolean }) {
  const ca = p.ca ? 'ca. ' : '';
  if (p.bis == null || p.bis - p.zeit < 60) return ca + uhrzeit(p.zeit);
  const tagWechsel = new Date(p.zeit * 1000).toDateString() !== new Date(p.bis * 1000).toDateString();
  return `${uhrzeit(p.zeit)}–${tagWechsel ? `${new Date(p.bis * 1000).toLocaleDateString('de-DE', { day: '2-digit', month: '2-digit' })} ` : ''}${uhrzeit(p.bis)}`;
}
const punktTag = (s: number) => new Date(s * 1000).toLocaleDateString('de-DE', { weekday: 'short', day: '2-digit', month: '2-digit', year: 'numeric' });
/** Datenpunkte nur zeichnen, solange es nicht zu viele sind. */
const MAX_PUNKTE = 800;

function booteZeichnen(projizieren: (b: number, l: number) => { x: number; y: number }, zoom: number) {
  const linien: string[] = [];
  const punkte: { x: number; y: number; bis?: number }[] = [];
  zuletzt.strecken = [];
  const marken: { x: number; y: number; kurs: number | null; name: string; text: string; alt: boolean; eigen: boolean }[] = [];
  if (bootAnzeige.value !== 'aus' || fahrtAnzeige.value) {
    for (const b of sichtbareBoote.value) {
      for (const teil of b.linie) {
        const pr = teil.map(([br, la, t, bis]) => ({ ...projizieren(br!, la!), breite: br!, laenge: la!, zeit: t!, bis }));
        zuletzt.strecken.push(pr);
        linien.push(pr.map((p, i) => `${i ? 'L' : 'M'}${p.x.toFixed(1)},${p.y.toFixed(1)}`).join(''));
        punkte.push(...pr);
      }
      if (!b.letzte) continue;
      const p = projizieren(b.letzte.breite, b.letzte.laenge);
      const alt = Date.now() - new Date(b.letzte.zeit).getTime() > 30 * 60_000;
      const kurs = !alt && b.letzte.kurs != null && (b.letzte.fahrt ?? 0) > 0.5 ? b.letzte.kurs : null;
      marken.push({ x: p.x, y: p.y, kurs, name: b.name, text: [kn(alt ? null : b.letzte.fahrt), vorWann(b.letzte.zeit)].filter(Boolean).join(' · '), alt, eigen: b.eigen });
    }
  }
  let ank: { x: number; y: number; r: number } | null = null;
  if (anker.value?.ankerBreite != null && anker.value.ankerLaenge != null) {
    const p = projizieren(anker.value.ankerBreite, anker.value.ankerLaenge);
    ank = { ...p, r: anker.value.radius / meterProPixel(anker.value.ankerBreite, zoom) };
  }
  const sp = streckenPunkt.value ? { ...streckenPunkt.value, ...projizieren(streckenPunkt.value.breite, streckenPunkt.value.laenge) } : null;
  return { linien, punkte: punkte.length <= MAX_PUNKTE ? punkte : [], marken, anker: ank, sp };
}

onMounted(() => {
  void booteLaden();
  if (inApp) {
    void ankerLaden();
    ankerTimer = setInterval(ankerLaden, 5000);
  }
});


onMounted(laden);
onUnmounted(() => {
  positionBeenden();
  clearTimeout(booteTimer);
  clearInterval(ankerTimer);
  clearTimeout(timer);
  clearTimeout(szTimer);
  clearTimeout(gwTimer);
  clearTimeout(flTimer);
  clearTimeout(kachelTimer);
  clearTimeout(windTimer);
  clearTimeout(stromTimer);
  bilder.forEach((u) => u && URL.revokeObjectURL(u));
});

// ---------- Anordnung auf der Karte ----------
type Projektion = (breite: number, laenge: number) => { x: number; y: number };
interface StationMarke { s: KartenStation; x: number; y: number; stufe: 'details' | 'name' | 'punkt'; hervor: boolean; oben: boolean }
interface ChatMarke { x: number; y: number; ids: string[]; anzahl: number; deckkraft: number; neueste: ChatOrt }
interface SzMarke { x: number; y: number; rang: number; z: Seezeichen; sym: SzSymbol; s: number; name: boolean; kennung: boolean;
  /** Nur als Farbpunkt: Farbe und Radius. */
  farbe?: string; r?: number }
const PUNKT: SzSymbol = { teile: [], oben: 0 };
interface WindMarke { x: number; y: number; id: string; name: string; d: string; grad: number; bft: number | null; kn: number | null;
  boe: number | null; von: number | null; lx: number; ly: number; rang: number; w: WindWert | null; sektoren?: { d: string; farbe: string }[];
  farbe?: string }
interface StromMarke { x: number; y: number; rang: number; d: string; grad: number; kn: number; lx: number; ly: number }
interface OrtMarke { x: number; y: number; o: OrtKurz; farbe: string; name: boolean }

const symbole = new WeakMap<Seezeichen, SzSymbol>();
function symbolVon(z: Seezeichen) {
  let s = symbole.get(z);
  if (!s) symbole.set(z, (s = symbol(z)));
  return s;
}

/** Kandidaten der Seezeichen: die wichtigen, ab KACHELN_AB dazu die der sichtbaren Kacheln. */
function seezeichenKandidaten(zoom: number): Seezeichen[] {
  const v = sicht.value;
  const stand = szStand.value;
  if (zoom < KACHELN_AB || !v || !stand) return seezeichen.value;
  const erg = [...seezeichen.value];
  for (const k of kachelnImAusschnitt(v.x0, v.y0, v.x1, v.y1)) erg.push(...(szKacheln.get(`${stand}/${k.x}/${k.y}`) ?? []));
  return erg;
}

const DETAILS = { w: 104, h: 46 };

/**
 * Was wo steht: zuerst die Chat-Punkte, dann der gewählte und der eigene Hafen (immer mit Einzelheiten), dann die übrigen Häfen
 * in Katalogreihenfolge – mit Einzelheiten, wenn der Kasten nichts überdeckt, sonst nur mit Namen, sonst nur als Punkt.
 */
function anordnen(p: Projektion, zoom: number, w: number, h: number) {
  const belegt: Kasten[] = [];
  const imBild = (x: number, y: number, r = 40) => x > -r && y > -r && x < w + r && y < h + r;

  // Markierte Orte: Rauten in der Farbe der Bewertung, Namen ab Zoom 9, wenn Platz ist.
  const ortMarken: OrtMarke[] = [];
  if (zeigeOrte.value) {
    for (const o of ortListe.value) {
      const q = p(o.breite, o.laenge);
      if (!imBild(q.x, q.y, 20)) continue;
      const k: Kasten = { x0: q.x + 9, y0: q.y - 8, x1: q.x + 14 + o.name.length * 6.2, y1: q.y + 8 };
      const name = zoom >= 9 && !belegt.some((b) => ueberlappt(b, k));
      belegt.push({ x0: q.x - 9, y0: q.y - 9, x1: q.x + 9, y1: q.y + 9 });
      if (name) belegt.push(k);
      ortMarken.push({ ...q, o, farbe: rautenFarbe(o.schnitt), name });
    }
  }
  const neuMarke = auswahl.value?.art === 'neu' ? p(auswahl.value.breite, auswahl.value.laenge) : null;

  const chat: ChatMarke[] = [];
  if (chatAn.value && zeigeChat.value) {
    const punkte = orte.value
      .map((o) => ({ ...p(o.breite, o.laenge), o }))
      .filter((q) => imBild(q.x, q.y));
    for (const g of buendeln(punkte, 26)) {
      const neueste = g[0]!.o;
      const d = deckkraft(alterTage(neueste.zeit));
      if (d <= 0) continue;
      chat.push({ x: g[0]!.x, y: g[0]!.y, ids: g.map((q) => q.o.id), anzahl: g.length, deckkraft: d, neueste });
      belegt.push({ x0: g[0]!.x - 12, y0: g[0]!.y - 12, x1: g[0]!.x + 12, y1: g[0]!.y + 12 });
    }
  }

  const gewaehlt = auswahl.value?.art === 'station' ? auswahl.value.id : null;
  const reihe = [...stationen.value].sort((a, b) => rang(a) - rang(b));
  function rang(s: KartenStation) {
    return s.id === gewaehlt ? 0 : s.id === props.hafen ? 1 : 2;
  }
  const marken: StationMarke[] = [];
  // Alle Punkte sind gesetzt, bevor Namen und Einzelheiten Platz suchen – kein Name verdeckt einen anderen Hafen.
  const lagen = zeigeHaefen.value ? reihe.map((s) => ({ s, ...p(s.breite, s.laenge) })).filter((q) => imBild(q.x, q.y, 120)) : [];
  const punkte = lagen.map((q) => ({ id: q.s.id, k: { x0: q.x - 6, y0: q.y - 6, x1: q.x + 6, y1: q.y + 6 } }));
  const frei = (k: Kasten, id: string) => !belegt.some((b) => ueberlappt(b, k)) && !punkte.some((q) => q.id !== id && ueberlappt(q.k, k));
  for (const { s, x, y } of lagen) {
    const oben = s.id === props.hafen;
    const hervor = s.id === gewaehlt || oben;
    const details: Kasten = { x0: x + 6, y0: y - 8, x1: x + 8 + DETAILS.w, y1: y - 8 + DETAILS.h };
    const name: Kasten = { x0: x + 6, y0: y - 8, x1: x + 10 + s.name.length * 6.6, y1: y + 8 };
    let stufe: StationMarke['stufe'] = 'punkt';
    if (hervor || (zoom >= 6.5 && frei(details, s.id))) {
      stufe = 'details';
      belegt.push(details);
    } else if (frei(name, s.id)) {
      stufe = 'name';
      belegt.push(name);
    }
    marken.push({ s, x, y, stufe, hervor, oben });
  }

  const sz: SzMarke[] = [];
  if (zeigeSeezeichen.value && zoom >= 6.5) {
    const kandidaten: SzMarke[] = [];
    for (const z of seezeichenKandidaten(zoom)) {
      if (!sichtbar(z, zoom)) continue;
      const q = p(z.breite, z.laenge);
      if (!imBild(q.x, q.y, 20)) continue;
      const b = beschriftung(z, zoom);
      if (szModus.value === 'punkte') {
        kandidaten.push({ ...q, rang: szRang(z), z, sym: PUNKT, s: 1, name: false, kennung: false, farbe: punktFarbe(z), r: szRang(z) === 0 ? 4 : 2.8 });
      } else {
        kandidaten.push({ ...q, rang: szRang(z), z, sym: symbolVon(z), s: massstab(z, zoom), name: b.name, kennung: b.kennung });
      }
    }
    sz.push(...(szModus.value === 'punkte' ? entflechten(kandidaten, 4, 2500) : entflechten(kandidaten, zoom >= 12 ? 9 : 7, 900)));
  }

  const windMarken: WindMarke[] = [];
  if (zeigeWind.value && wind.value) {
    const raster = windRaster.value;
    const kandidaten: WindMarke[] = [];
    for (const st of wind.value.stationen) {
      const q = p(st.breite, st.laenge);
      if (!imBild(q.x, q.y, 40)) continue;
      const w = wertZu(st.werte, schritt.value);
      if (!w) {
        if (!raster) kandidaten.push({ ...q, id: st.id, name: st.name, d: '', grad: 0, bft: null, kn: null, boe: null, von: null, lx: q.x, ly: q.y, rang: 0, w: null });
        continue;
      }
      const g = windLaengeNachBft.value ? windPfeil(w.bft) : WINDPFEIL_FEST;
      const nach = richtungNach(w.grad);
      const r = (nach * Math.PI) / 180;
      // Beaufort am Ende des Pfeils (dort, wo der Wind herkommt).
      const abst = g.laenge / 2 + 8;
      kandidaten.push({ ...q, id: st.id, name: st.name, d: pfeilPfad(g.laenge, g.breite), grad: nach, bft: w.bft, kn: w.kn, boe: w.boeKn,
        von: w.grad, lx: q.x - Math.sin(r) * abst, ly: q.y + Math.cos(r) * abst, rang: -w.kn, w,
        sektoren: zeigeDrehung.value ? drehSektoren(st.werte, schritt.value, q.x, q.y, Math.max(22, g.laenge / 2 + 4)) : undefined,
        farbe: windFarbeNachBft.value ? windFarbe(bftStetig(w.kn)) : undefined });
    }
    // Raster: so ausdünnen, dass sich die Pfeile nicht berühren (Stationen bleiben alle).
    windMarken.push(...(raster ? entflechten(kandidaten, 58, 300) : kandidaten));
  }

  const stromMarken: StromMarke[] = [];
  if (zeigeStrom.value && strom.value?.verfuegbar) {
    const kandidaten: StromMarke[] = [];
    for (const pt of strom.value.punkte) {
      const w = wertZu(pt.werte, schritt.value);
      if (!w) continue;
      const q = p(pt.breite, pt.laenge);
      if (!imBild(q.x, q.y, 30)) continue;
      const g = stromPfeil(w.kn);
      const r = (w.grad * Math.PI) / 180;
      kandidaten.push({ ...q, rang: -w.kn, d: pfeilPfad(g.laenge, g.breite), grad: w.grad, kn: w.kn,
        lx: q.x + Math.cos(r) * 10, ly: q.y + Math.sin(r) * 10 + 3 });
    }
    stromMarken.push(...entflechten(kandidaten, 34, 400));
  }
  const erg = { chat, marken: marken.reverse(), sz, wind: windMarken, strom: stromMarken, stromLabel: zoom >= 8, orte: ortMarken, neu: neuMarke };
  zuletzt.a = erg;
  return erg;
}

// ---------- Anzeige ----------
const ZONE = 'Europe/Berlin';
function uhr(z: string) {
  return new Date(z).toLocaleTimeString('de-DE', { timeZone: ZONE, hour: '2-digit', minute: '2-digit' });
}
function wann(z: string) {
  const t = alterTage(z);
  const zeit = uhr(z);
  if (t === 0) return `heute ${zeit}`;
  if (t === 1) return `gestern ${zeit}`;
  return `${new Date(z).toLocaleDateString('de-DE', { timeZone: ZONE, day: '2-digit', month: '2-digit' })} ${zeit}`;
}
function meter(cm: number | null | undefined) {
  return cm == null ? '–' : (cm / 100).toLocaleString('de-DE', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
}

/** Gewählter Zeitpunkt der Pfeile (ms), wenn nicht „jetzt“ und Wind oder Strömung an: Tidenkurve und Wasserstand folgen ihm. */
const gewaehltMs = computed(() => {
  const h = stunden.value[schritt.value] ?? 0;
  return zeitAn.value && h > 0 ? Date.parse(startZeit.value) + h * 3_600_000 : null;
});

/** Wasserstand zum Zeitpunkt (Standard jetzt; zwischen zwei Rasterwerten), steigend oder fallend, nächstes HW und NW danach. */
function lage(s: KartenStation, zeitpunkt: number | null = null) {
  const schritt = s.schrittMinuten * 60_000;
  const jetzt = zeitpunkt ?? Date.now();
  const f = (jetzt - Date.parse(s.start)) / schritt;
  const i = Math.max(0, Math.min(s.cm.length - 2, Math.floor(f)));
  const a = s.cm[i];
  const b = s.cm[i + 1];
  const cm = a != null && b != null ? a + (b - a) * Math.min(1, Math.max(0, f - i)) : a ?? null;
  const kommend = s.ereignisse.filter((e) => Date.parse(e.zeit) > jetzt);
  const hw = kommend.find((e) => e.art === 'HW') ?? null;
  const nw = kommend.find((e) => e.art === 'NW') ?? null;
  const naechstes = kommend[0];
  const trend = naechstes ? (naechstes.art === 'HW' ? 'steigend' : 'fallend') : a != null && b != null ? (b >= a ? 'steigend' : 'fallend') : null;
  return { cm, trend, hw, nw };
}
function ereignisText(e: TidenEreignis | null) {
  if (!e) return '–';
  return `${uhr(e.zeit)} · ${e.mond ? '≈' : ''}${meter(e.cm)} m${e.amtlich || e.mond ? '' : '*'}`;
}

// ---------- Treffer mit Toleranz: nächstes Element zum Zeiger hervorheben, Klick bzw. Tipp daneben wählt es ----------
/** Zuletzt gezeichnete Marken (nicht reaktiv – nur zum Suchen beim Zeigen und Klicken). */
const zuletzt: {
  a: ReturnType<typeof anordnen> | null;
  schleusen: { s: KartenSchleuse; x: number; y: number; name: boolean }[];
  marinas: { m: KartenMarina; x: number; y: number; name: boolean }[];
  strecken: { x: number; y: number; breite: number; laenge: number; zeit: number; bis?: number }[][];
} = { a: null, schleusen: [], marinas: [], strecken: [] };
/** Toleranz in Bildpunkten: Maus und Finger. */
const TOLERANZ_MAUS = 18;
const TOLERANZ_FINGER = 32;
interface Treffer { schluessel: string; x: number; y: number; text: string; waehlen: () => void }

function naechster(x: number, y: number, toleranz: number): Treffer | null {
  let best: Treffer | null = null;
  let bestD = toleranz;
  const pruefen = (tx: number, ty: number, t: () => Treffer, abschlag = 0) => {
    const d = Math.hypot(tx - x, ty - y) + abschlag;
    if (d <= bestD) { bestD = d; best = t(); }
  };
  const a = zuletzt.a;
  if (a) {
    for (const m of a.marken) pruefen(m.x, m.y, () => ({ schluessel: `s${m.s.id}`, x: m.x, y: m.y, text: m.s.name, waehlen: () => stationWaehlen(m.s) }));
    for (const m of a.orte) pruefen(m.x, m.y, () => ({ schluessel: `o${m.o.id}`, x: m.x, y: m.y, text: `${m.o.name} · ${kategorieText(m.o.kategorie)}`, waehlen: () => ortWaehlen(m.o) }));
    for (const m of a.sz) pruefen(m.x, m.y, () => ({ schluessel: `z${m.z.breite},${m.z.laenge}`, x: m.x, y: m.y,
      text: `${titel(m.z)}${m.z.name ? ` „${m.z.name}“` : ''}${m.z.kennung ? ` · ${m.z.kennung}` : ''}`, waehlen: () => szWaehlen(m.z) }));
    for (const c of a.chat) pruefen(c.x, c.y, () => ({ schluessel: `c${c.ids[0]}`, x: c.x, y: c.y,
      text: c.anzahl === 1 ? `${c.neueste.autor}: ${c.neueste.text || '📍'}`.slice(0, 60) : `${c.anzahl} Chat-Nachrichten`, waehlen: () => chatWaehlen(c) }));
  }
  for (const m of zuletzt.schleusen) pruefen(m.x, m.y, () => ({ schluessel: `l${m.s.schluessel}`, x: m.x, y: m.y,
    text: `${m.s.name}${(m.s.verein?.ukw ?? m.s.ukw) ? ` · UKW ${m.s.verein?.ukw ?? m.s.ukw}` : ''}`, waehlen: () => schleuseWaehlen(m.s) }));
  for (const m of zuletzt.marinas) pruefen(m.x, m.y, () => ({ schluessel: `m${m.m.breite},${m.m.laenge}`, x: m.x, y: m.y, text: m.m.name, waehlen: () => marinaWaehlen(m.m) }));
  // Strecke der Boote: Datenpunkte genau, dazwischen auf der Linie geschätzt (etwas nachrangig, damit nahe Punkte gewinnen).
  const streckenTreffer = (q: { x: number; y: number; breite: number; laenge: number; zeit: number; bis?: number }, ca: boolean) => (): Treffer => {
    const sp: StreckenPunkt = { breite: q.breite, laenge: q.laenge, zeit: q.zeit, bis: q.bis, ca };
    return { schluessel: `p${q.breite},${q.laenge}`, x: q.x, y: q.y, text: `${punktUhr(sp)} · ${punktTag(q.zeit)}`,
      waehlen: () => { streckenPunkt.value = sp; } };
  };
  for (const teil of zuletzt.strecken) {
    teil.forEach((q, i) => {
      pruefen(q.x, q.y, streckenTreffer(q, false));
      const n = teil[i + 1];
      if (!n) return;
      const dx = n.x - q.x, dy = n.y - q.y, l2 = dx * dx + dy * dy;
      if (!l2) return;
      const t = Math.min(1, Math.max(0, ((x - q.x) * dx + (y - q.y) * dy) / l2));
      const z = (a: number, b: number) => a + (b - a) * t;
      pruefen(z(q.x, n.x), z(q.y, n.y), streckenTreffer({ x: z(q.x, n.x), y: z(q.y, n.y), breite: z(q.breite, n.breite),
        laenge: z(q.laenge, n.laenge), zeit: Math.round(z(q.bis ?? q.zeit, n.zeit)) }, true), 8);
    });
  }
  return best;
}

/** Hervorgehobenes Element unter bzw. nahe dem Mauszeiger. */
const nahe = ref<Treffer | null>(null);
function beiZeiger(p: { x: number; y: number } | null) {
  const t = p ? naechster(p.x, p.y, TOLERANZ_MAUS) : null;
  if (t?.schluessel !== nahe.value?.schluessel || (t && (t.x !== nahe.value?.x || t.y !== nahe.value?.y))) nahe.value = t;
}
/** Klick bzw. Tipp auf die freie Karte: liegt ein Element in der Nähe, wird es gewählt, sonst schließt sich das Fenster. */
function leerklick(p: { x: number; y: number; finger: boolean }) {
  const t = naechster(p.x, p.y, p.finger ? TOLERANZ_FINGER : TOLERANZ_MAUS);
  if (p.finger) nahe.value = null;
  streckenPunkt.value = null;
  if (t) t.waehlen();
  else auswahl.value = null;
}

function stationWaehlen(s: KartenStation) {
  if (karte.value?.warGezogen()) return;
  auswahl.value = { art: 'station', id: s.id };
  // Oben in der Auswahl übernehmen (Tabelle und Tagesverlauf zeigen dann diesen Hafen).
  emit('hafen', s.id);
}

function szWaehlen(z: Seezeichen) {
  if (karte.value?.warGezogen()) return;
  auswahl.value = { art: 'seezeichen', z };
}

/** Lage in Grad und Minuten, z. B. 54° 10,9′ N · 007° 53,0′ E. */
function lageText(breite: number, laenge: number) {
  const f = (v: number, stellen: number, nachPos: string, nachNeg: string) => {
    const a = Math.abs(v);
    let g = Math.floor(a);
    let m = Math.round((a - g) * 600) / 10;
    if (m >= 60) { g += 1; m = 0; }
    return `${String(g).padStart(stellen, '0')}° ${m.toLocaleString('de-DE', { minimumFractionDigits: 1, maximumFractionDigits: 1 })}′ ${v >= 0 ? nachPos : nachNeg}`;
  };
  return `${f(breite, 2, 'N', 'S')} · ${f(laenge, 3, 'E', 'W')}`;
}
const RICHTUNG = ['N', 'NO', 'O', 'SO', 'S', 'SW', 'W', 'NW'];
function himmel(grad: number) {
  return RICHTUNG[Math.round((((grad % 360) + 360) % 360) / 45) % 8];
}

function chatWaehlen(m: ChatMarke) {
  if (karte.value?.warGezogen()) return;
  if (m.anzahl === 1) {
    nachrichtOeffnen(m.neueste);
    return;
  }
  auswahl.value = { art: 'chat', ids: m.ids };
  for (const o of chatAuswahl.value) if (o.bild) bildLaden(o.bild);
}

function nachrichtOeffnen(o: ChatOrt) {
  void router.push({ path: `/chat/${o.kanalId}`, query: { nachricht: o.id } });
}

/** Vorschaubilder (mit Anmeldung geladen) für die Liste mehrerer Nachrichten. */
const bilder = reactive(new Map<string, string>());
function bildLaden(id: string) {
  if (bilder.has(id)) return;
  bilder.set(id, '');
  api.chatAnhang(id).then((b) => bilder.set(id, URL.createObjectURL(b))).catch(() => { /* ohne Vorschau */ });
}

</script>

<template>
  <div class="tiden-karte" :class="{ zeigt: !!nahe }">
    <div class="leiste small">
      <button type="button" class="btn secondary small ebenen-knopf" :aria-expanded="menuOffen" aria-controls="karte-ebenen"
        @click="menuOffen = !menuOffen">Ebenen{{ ebenenAnzahl ? ` (${ebenenAnzahl})` : '' }} ▾</button>
      <div id="karte-ebenen" class="ebenen" :class="{ offen: menuOffen }">
        <label class="schalter"><input type="checkbox" :checked="zeigeHaefen" @change="haefenUmschalten" /> Tidenhäfen</label>
        <label class="schalter">Seezeichen
          <select :value="szModus" aria-label="Anzeige der Seezeichen" @change="seezeichenModus(($event.target as HTMLSelectElement).value as SzModus)">
            <option value="aus">aus</option>
            <option value="symbole">Symbole</option>
            <option value="punkte">Farbpunkte</option>
          </select></label>
        <label class="schalter"><input type="checkbox" :checked="zeigeWind" @change="windUmschalten" /> Wind</label>
        <select v-if="zeigeWind" class="wind-quelle" :value="windQuelle" aria-label="Windquelle" title="Woher der Wind kommt und wie weit die Quelle vorhersagt"
          @change="windQuelleWaehlen(($event.target as HTMLSelectElement).value)">
          <option v-if="!windQuellen.length" :value="windQuelle">{{ windQuelle === STATIONEN ? 'DWD-Stationen' : windQuelle }}</option>
          <option v-for="q in windQuellen" :key="q.id" :value="q.id">{{ q.name }} ({{ quelleKurz(q) }})</option>
        </select>
        <label v-if="stromEingerichtet" class="schalter"><input type="checkbox" :checked="zeigeStrom" @change="stromUmschalten" /> Strömung</label>
        <label v-if="chatAn" class="schalter"><input type="checkbox" :checked="zeigeChat" @change="chatUmschalten" /> Chat-Nachrichten mit Ort</label>
        <label class="schalter"><input type="checkbox" :checked="zeigeOrte" @change="orteUmschalten" /> Markierte Orte</label>
        <label class="schalter"><input type="checkbox" :checked="zeigeSchleusen" @change="schleusenUmschalten" /> Schleusen</label>
        <label class="schalter"><input type="checkbox" :checked="zeigeMarinas" @change="marinasUmschalten" /> Marinas</label>
        <label class="schalter" title="Flüsse und Kanäle ohne Angaben zur Schifffahrt (meist nicht schiffbar), ab Zoom 10">
          <input type="checkbox" :checked="zeigeKlein" @change="kleinUmschalten" /> Kleine Gewässer</label>
        <label class="schalter"><input type="checkbox" :checked="zeigeNamen" @change="namenUmschalten" /> Namen</label>
        <label class="schalter"><input type="checkbox" :checked="zeigeOsm" @change="osmUmschalten" /> OpenSeaMap komplett</label>
        <label class="schalter"><input type="checkbox" :checked="zeigePosition" @change="positionUmschalten" /> Eigene Position (GPS)</label>
        <label v-if="booteAn" class="schalter">Boote
          <select :value="bootAnzeige" aria-label="Welche Boote" @change="booteWaehlen(($event.target as HTMLSelectElement).value)">
            <option value="aus">aus</option>
            <option value="eigen">eigenes Boot</option>
            <option v-for="b in bootPositionen.filter((x) => !x.eigen)" :key="b.bootId" :value="b.bootId">{{ b.name }}</option>
            <option v-if="bootAnzeige.length > 10 && !bootPositionen.some((x) => x.bootId === bootAnzeige)" :value="bootAnzeige">(gewähltes Boot)</option>
            <option value="alle">alle Boote</option>
          </select></label>
        <label v-if="booteAn && bootAnzeige !== 'aus'" class="schalter">Strecke
          <select :value="fahrtAnzeige ? '' : streckeAnzeige" aria-label="Zurückgelegte Strecke" @change="streckeWaehlen(($event.target as HTMLSelectElement).value as StreckeArt)">
            <option v-if="fahrtAnzeige" value="" disabled>einzelne Fahrt</option>
            <option value="keine">keine</option>
            <option value="heute">heute</option>
            <option value="zeitraum">Zeitraum …</option>
            <option value="gesamt">gesamt</option>
          </select></label>
        <span v-if="booteAn && bootAnzeige !== 'aus' && streckeAnzeige === 'zeitraum' && !fahrtAnzeige" class="schalter zeitraum">
          <input v-model="zeitraum.von" type="date" aria-label="Strecke von" @change="zeitraumGeaendert" />
          <span>bis</span>
          <input v-model="zeitraum.bis" type="date" aria-label="Strecke bis" @change="zeitraumGeaendert" /></span>
        <label class="schalter"><input type="checkbox" :checked="zeigeMassstab" @change="massstabUmschalten" /> Maßstab (km und sm)</label>
        <label class="schalter"><input type="checkbox" :checked="windLaengeNachBft" @change="windLaengeUmschalten" /> Windpfeil: Länge nach Windstärke</label>
        <label class="schalter"><input type="checkbox" :checked="windFarbeNachBft" @change="windFarbeUmschalten" /> Windpfeil: Farbe nach Windstärke</label>
        <label class="schalter" title="Schattierte Kreissektoren am Windpfeil: wie der Wind bis zum gewählten Zeitpunkt dreht (hell = bald, schwarz = später)">
          <input type="checkbox" :checked="zeigeDrehung" @change="drehungUmschalten" /> Winddrehung</label>
        <label class="schalter"><input type="checkbox" :checked="zeigeUhr" @change="uhrUmschalten" /> Uhr (dargestellter Zeitpunkt)</label>
      </div>
      <button type="button" class="btn secondary small" title="Eigene Position (GPS) zeigen und dorthin springen" @click="zuMir">📍 Zu mir</button>
      <span v-if="zeigePosition && positionHinweis" class="muted">{{ positionHinweis }}</span>
      <span v-if="zeitAn" class="zeitwahl">
        <button type="button" class="btn secondary small" :disabled="schritt <= 0" title="Früher" aria-label="Früher" @click="schrittWechseln(-1)">◀</button>
        <select v-model.number="schritt" aria-label="Zeitpunkt für Wind und Strömung">
          <option v-for="(h, i) in stunden" :key="h" :value="i">{{ schrittText(startZeit, h) }}</option>
        </select>
        <button type="button" class="btn secondary small" :disabled="schritt >= stunden.length - 1" title="Später" aria-label="Später"
          @click="schrittWechseln(1)">▶</button>
      </span>
      <span v-if="zeigeSeezeichen && seezeichenHinweis" class="muted">{{ seezeichenHinweis }}</span>
      <span v-if="zeigeWind && windHinweis" class="muted laden">{{ windHinweis }}<template v-if="windFortschritt != null">
        <progress max="100" :value="windFortschritt" aria-label="Fortschritt Wind" /> {{ windFortschritt }} %</template></span>
      <span v-if="zeigeStrom && stromEingerichtet && stromHinweis" class="muted laden">{{ stromHinweis }}<template v-if="stromFortschritt != null">
        <progress max="100" :value="stromFortschritt" aria-label="Fortschritt Strömung" /> {{ stromFortschritt }} %</template></span>
    </div>
    <div v-if="booteAn && (bootAnzeige !== 'aus' || fahrtAnzeige) && (sichtbareBoote.length || booteHinweis)" class="leiste small boote-leiste">
      <span v-if="booteHinweis" class="muted">{{ booteHinweis }}</span>
      <span v-else-if="!sichtbareBoote.length" class="muted">Keine Position für diese Auswahl.</span>
      <button v-for="b in sichtbareBoote" :key="b.bootId" type="button" class="link boot-eintrag" title="Auf der Karte zeigen" @click="zuBoot(b)">
        ⛵ <strong>{{ b.name }}</strong>
        <template v-if="b.letzte"> · {{ vorWann(b.letzte.zeit) }}</template>
        <template v-if="streckeText"> · {{ streckeText }} <strong>{{ sm(b.streckeMeter) }} sm</strong></template>
        · heute {{ sm(b.heuteMeter) }} sm · gesamt {{ sm(b.gesamtMeter) }} sm<template v-if="b.anBord.length"> · an Bord: {{ b.anBord.join(', ') }}</template>
      </button>
      <button v-if="fahrtAnzeige" type="button" class="btn secondary small" @click="fahrtSchliessen">Fahrt ausblenden</button>
    </div>
    <div v-if="kreisMitte" class="leiste small kreis-leiste">
      <span>◎ Distanzkreise um {{ lageText(kreisMitte.breite, kreisMitte.laenge) }}</span>
      <span class="einheit" role="group" aria-label="Einheit der Distanzkreise">
        <button v-for="e in (['sm', 'km'] as const)" :key="e" type="button" class="btn small" :class="{ secondary: kreisEinheit !== e }"
          :aria-pressed="kreisEinheit === e" @click="kreisEinheit = e">{{ e === 'sm' ? 'Seemeilen' : 'Kilometer' }}</button>
      </span>
      <button type="button" class="link small" @click="kreisMitte = null">entfernen</button>
    </div>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="status" class="karte-rahmen">
      <SeeKarte ref="karte" :status="status" :quellen="quellen" :massstab="zeigeMassstab" @leerklick="leerklick" @zeiger="beiZeiger" @ansicht="beiAnsicht" @markieren="markieren">
        <template #default="{ projizieren, zoom, breite, hoehe }">
          <template v-for="fl in [fluesseZeichnen(projizieren, zoom, breite, hoehe)]" :key="'fl'">
            <svg v-if="fl.length || seen.length" class="ebene" :width="breite" :height="hoehe" aria-hidden="true">
              <template v-for="fd in [flaechenZeichnen(projizieren, zoom, breite, hoehe)]" :key="'fd'">
                <!-- Erst alle Ränder, dann alles Wasser darüber: Linien in einer Fläche verschwinden im Wasser. -->
                <g class="fluesse">
                  <path v-if="fd" :d="fd" class="flaeche-ufer" />
                  <path v-for="(f, i) in fl" :key="`fr${i}`" :d="f.d" class="ufer" :stroke-width="f.w + 1.4" />
                </g>
                <g class="fluesse">
                  <path v-for="(f, i) in fl" :key="`fw${i}`" :d="f.d" class="wasser" :stroke-width="f.w" />
                  <path v-if="fd" :d="fd" class="flaeche" />
                </g>
              </template>
            </svg>
          </template>
          <!-- OpenSeaMap über Wasser und Flüssen, unter den eigenen Marken. -->
          <div v-if="zeigeOsm" class="ebene osm" aria-hidden="true">
            <img v-for="t in osmKacheln(projizieren, zoom, breite, hoehe)" :key="t.key" :src="t.src" alt="" loading="lazy" decoding="async"
              :style="{ left: `${t.x}px`, top: `${t.y}px`, width: `${t.w + 0.5}px`, height: `${t.h + 0.5}px` }"
              @error="($event.target as HTMLImageElement).style.visibility = 'hidden'" />
          </div>
          <template v-for="k in [kreiseZeichnen(projizieren, zoom, breite, hoehe)]" :key="'k'">
            <svg v-if="k" class="ebene" :width="breite" :height="hoehe" aria-hidden="true">
              <g class="kreise">
                <path v-for="(r, i) in k.ringe" :key="`r${i}`" :d="r.d" />
                <path :d="`M${k.mitte.x - 6},${k.mitte.y}h12M${k.mitte.x},${k.mitte.y - 6}v12`" class="kreuz" />
                <text v-for="(r, i) in k.ringe" :key="`t${i}`" :x="r.lx.toFixed(1)" :y="(r.ly - 3).toFixed(1)" text-anchor="middle">{{ r.text }}</text>
              </g>
            </svg>
          </template>
          <template v-for="pz in [zeigePosition ? positionZeichnen(projizieren, zoom) : null]" :key="'pos'">
            <svg v-if="pz" class="ebene" :width="breite" :height="hoehe" aria-hidden="true">
              <g class="meine-position" :transform="`translate(${pz.x.toFixed(1)} ${pz.y.toFixed(1)})`">
                <circle v-if="pz.r > 8" :r="pz.r.toFixed(1)" class="genauigkeit" />
                <path v-if="pz.kurs !== null" d="M0,-17 L5,-8 L-5,-8 Z" class="kurs" :transform="`rotate(${pz.kurs.toFixed(0)})`" />
                <circle r="7" class="punkt" />
              </g>
            </svg>
          </template>
          <template v-for="bz in [booteZeichnen(projizieren, zoom)]" :key="'boote'">
            <svg v-if="bz.linien.length || bz.marken.length || bz.anker" class="ebene" :width="breite" :height="hoehe" aria-hidden="true">
              <g v-if="bz.anker" class="anker-kreis" :transform="`translate(${bz.anker.x.toFixed(1)} ${bz.anker.y.toFixed(1)})`">
                <circle :r="Math.max(4, bz.anker.r).toFixed(1)" />
                <text y="5" text-anchor="middle">⚓</text>
              </g>
              <path v-for="(d, i) in bz.linien" :key="`bl${i}`" :d="d" class="boot-strecke" />
              <circle v-for="(q, i) in bz.punkte" :key="`bp${i}`" :cx="q.x.toFixed(1)" :cy="q.y.toFixed(1)" :r="q.bis ? 3.5 : 2.2"
                class="boot-punkt" :class="{ liegt: q.bis }" />
              <g v-for="(m, i) in bz.marken" :key="`bm${i}`" class="boot-marke" :class="{ alt: m.alt, eigen: m.eigen }"
                :transform="`translate(${m.x.toFixed(1)} ${m.y.toFixed(1)})`">
                <path v-if="m.kurs !== null" d="M0,-12 L7,9 L0,5 L-7,9 Z" :transform="`rotate(${m.kurs.toFixed(0)})`" />
                <circle v-else r="6" />
                <text x="11" y="-2">{{ m.name }}</text>
                <text x="11" y="11" class="klein">{{ m.text }}</text>
              </g>
            </svg>
            <template v-if="bz.sp">
              <span class="strecken-ring" :style="{ left: `${bz.sp.x}px`, top: `${bz.sp.y}px` }" aria-hidden="true"></span>
              <span class="strecken-zeit" :style="{ left: `${bz.sp.x}px`, top: `${bz.sp.y}px` }" role="status">
                <strong>{{ punktUhr(bz.sp) }}</strong><br />{{ punktTag(bz.sp.zeit) }}
              </span>
            </template>
          </template>
          <template v-for="a in [anordnen(projizieren, zoom, breite, hoehe)]" :key="'a'">
            <svg class="ebene" :width="breite" :height="hoehe" aria-hidden="true">
              <g v-for="(m, i) in a.strom" :key="`st${i}`" class="strom" :transform="`translate(${m.x.toFixed(1)} ${m.y.toFixed(1)})`">
                <path :d="m.d" :transform="`rotate(${m.grad})`" />
                <title>Strömung {{ knText(m.kn) }} kn nach {{ himmel(m.grad) }} ({{ m.grad }}°)</title>
              </g>
              <template v-if="a.stromLabel">
                <text v-for="(m, i) in a.strom" :key="`stt${i}`" class="strom-text" :x="m.lx.toFixed(1)" :y="m.ly.toFixed(1)">{{ knText(m.kn) }}</text>
              </template>
              <g v-for="m in a.sz" :key="`sz${m.z.breite},${m.z.laenge},${m.z.typ}`" class="sz" data-karte-marke
                :transform="`translate(${m.x.toFixed(1)} ${m.y.toFixed(1)}) scale(${m.s})`" @click="szWaehlen(m.z)">
                <title>{{ tooltip(m.z) }}</title>
                <template v-if="m.farbe">
                  <circle r="7" class="treffer" />
                  <circle :r="m.r" :fill="m.farbe" class="sz-punkt" />
                </template>
                <rect v-else x="-8" :y="m.sym.oben - 2" width="16" :height="-m.sym.oben + 5" class="treffer" />
                <path v-for="(t, j) in m.sym.teile" :key="j" :d="t.d" :fill="t.fill" :stroke="t.stroke" :stroke-width="t.sw"
                  :opacity="t.opacity" :transform="t.drehen ? `rotate(${t.drehen})` : undefined" />
                <text v-if="m.name && zeigeNamen" class="sz-name" x="8" :y="m.sym.oben / 2 + 1">{{ m.z.name }}</text>
                <text v-if="m.kennung && zeigeNamen" class="sz-kennung" x="8" :y="m.sym.oben / 2 + (m.name ? 11 : 1)">{{ m.z.kennung }}</text>
              </g>
              <g v-if="zeigeDrehung" class="wind-drehung" aria-hidden="true">
                <template v-for="m in a.wind" :key="`wd${m.id}`">
                  <path v-for="(s, j) in m.sektoren ?? []" :key="j" :d="s.d" :fill="s.farbe" />
                </template>
              </g>
              <g v-for="m in a.wind" :key="`w${m.id}`" class="wind-pfeil" :class="{ fehlt: m.bft == null, unsicher: unsicher(m.w) }">
                <template v-if="m.bft != null">
                  <path :d="m.d" :transform="`translate(${m.x.toFixed(1)} ${m.y.toFixed(1)}) rotate(${m.grad})`" :style="m.farbe ? { fill: m.farbe } : undefined" />
                  <circle :cx="m.lx.toFixed(1)" :cy="m.ly.toFixed(1)" r="7.5" class="wind-bft" />
                  <text :x="m.lx.toFixed(1)" :y="(m.ly + 3.5).toFixed(1)" class="wind-text" text-anchor="middle">{{ m.bft }}</text>
                  <title>Wind {{ windRaster ? (m.name ? `${m.name} (${windQuelleInfo?.name ?? ''})` : windQuelleInfo?.name ?? '') : m.name }}: aus {{ himmel(m.von!) }} ({{ m.von }}°), {{ m.bft }} Bft, {{ m.kn }} kn<template
                    v-if="m.boe != null">, Böen {{ m.boe }} kn</template><template v-if="m.w?.modelle"> – {{ m.w.modelle }} Modelle, Streuung ±{{
                    zahl(m.w.streuungKn ?? 0) }} kn und ±{{ m.w.streuungGrad }}°{{ unsicher(m.w) ? ' (unsicher)' : '' }}</template> – {{
                    schrittText(startZeit, stunden[schritt] ?? 0) }}</title>
                </template>
                <template v-else>
                  <circle :cx="m.x.toFixed(1)" :cy="m.y.toFixed(1)" r="5" class="wind-fehlt" />
                  <title>Wind {{ m.name }}: nicht verfügbar</title>
                </template>
              </g>
            </svg>

            <button v-for="m in a.marken" :key="m.s.id" type="button" class="station"
              :class="[m.stufe, { hervor: m.hervor, oben: m.oben, gewaehlt: station?.id === m.s.id }]" data-karte-marke
              :style="{ left: `${m.x}px`, top: `${m.y}px` }" :title="m.oben ? `${m.s.name} (oben ausgewählt)` : m.s.name"
              :aria-current="m.oben ? 'true' : undefined" @click="stationWaehlen(m.s)">
              <span class="punkt" aria-hidden="true"></span>
              <span v-if="m.stufe !== 'punkt' && (zeigeNamen || m.oben)" class="name">{{ m.s.name }}</span>
              <span v-if="m.stufe === 'details'" class="details">
                <template v-if="wetter.get(m.s.id)">
                  <WetterSymbol :symbol="wetter.get(m.s.id)!.symbol" :titel="wetter.get(m.s.id)!.beschreibung" groesse="18" />
                  <span v-if="wetter.get(m.s.id)!.windBft != null" class="wind" :title="`Wind ${wetter.get(m.s.id)!.richtung ?? ''} ${wetter.get(m.s.id)!.windBft} Bft`">
                    <span v-if="wetter.get(m.s.id)!.richtungGrad != null" class="pfeil" aria-hidden="true"
                      :style="{ transform: `rotate(${wetter.get(m.s.id)!.richtungGrad! + 180}deg)` }">↑</span>{{ wetter.get(m.s.id)!.windBft }}
                  </span>
                </template>
                <TidenMini :station="m.s" :breite="52" :hoehe="18" :ab="gewaehltMs" />
              </span>
            </button>

            <button v-for="m in a.orte" :key="`o${m.o.id}`" type="button" class="ort-marke" data-karte-marke
              :class="{ gewaehlt: ortAuswahl === m.o.id, privat: !m.o.oeffentlich }" :style="{ left: `${m.x}px`, top: `${m.y}px` }"
              :title="`${m.o.name} (${kategorieText(m.o.kategorie)}) – ${schnittText(m.o.schnitt, m.o.bewertungen)}${m.o.oeffentlich ? '' : ', privat'}`"
              @click="ortWaehlen(m.o)">
              <span class="raute" :style="{ background: m.farbe }" aria-hidden="true"></span>
              <span v-if="m.name && zeigeNamen" class="ort-name">{{ m.o.name }}</span>
            </button>
            <span v-if="a.neu" class="ort-marke neu" :style="{ left: `${a.neu.x}px`, top: `${a.neu.y}px` }" aria-hidden="true">
              <span class="raute"></span>
            </span>

            <button v-for="m in schleusenMarken(projizieren, zoom, breite, hoehe)" :key="`sl${m.s.schluessel}`" type="button" class="schleuse-marke"
              :class="{ gewaehlt: schleuse?.schluessel === m.s.schluessel }" data-karte-marke :style="{ left: `${m.x}px`, top: `${m.y}px` }"
              :title="`${m.s.name}${(m.s.verein?.ukw ?? m.s.ukw) ? ` – UKW ${m.s.verein?.ukw ?? m.s.ukw}` : ''}`" @click="schleuseWaehlen(m.s)">
              <span class="tor" aria-hidden="true"></span>
              <span v-if="m.name && zeigeNamen" class="schleuse-name">{{ m.s.name }}</span>
            </button>

            <button v-for="mm in marinaMarken(projizieren, zoom, breite, hoehe)" :key="`ma${mm.m.breite},${mm.m.laenge}`" type="button" class="marina-marke"
              :class="{ gewaehlt: marina === mm.m }" data-karte-marke :style="{ left: `${mm.x}px`, top: `${mm.y}px` }" :title="mm.m.name"
              @click="marinaWaehlen(mm.m)">
              <span class="anker" aria-hidden="true">⚓</span>
              <span v-if="mm.name && zeigeNamen" class="schleuse-name">{{ mm.m.name }}</span>
            </button>

            <button v-for="c in a.chat" :key="c.ids[0]" type="button" class="chat-punkt" data-karte-marke
              :style="{ left: `${c.x}px`, top: `${c.y}px`, opacity: c.deckkraft }"
              :title="c.anzahl === 1 ? `${c.neueste.autor} (${c.neueste.kanal}), ${wann(c.neueste.zeit)}` : `${c.anzahl} Chat-Nachrichten, neueste ${wann(c.neueste.zeit)}`"
              @click="chatWaehlen(c)">{{ c.anzahl }}</button>
          </template>

          <template v-if="nahe">
            <span class="nahe-ring" :style="{ left: `${nahe.x}px`, top: `${nahe.y}px` }" aria-hidden="true"></span>
            <span class="nahe-text" :style="{ left: `${nahe.x}px`, top: `${nahe.y}px` }" aria-hidden="true">{{ nahe.text }}</span>
          </template>

          <div v-if="station" class="fenster" data-karte-marke data-karte-scroll>
            <button type="button" class="link schliessen" aria-label="Schließen" @click="auswahl = null">×</button>
            <h3>{{ station.name }}</h3>
            <p class="small muted kopf">{{ station.revier }} · Höhen über {{ station.bezug }}</p>
            <template v-for="l in [lage(station, gewaehltMs)]" :key="'l'">
              <p class="small zeile">
                <strong>{{ gewaehltMs != null ? schrittText(startZeit, stunden[schritt] ?? 0) : 'Jetzt' }} {{ meter(l.cm) }} m</strong><template v-if="l.trend">, {{ l.trend }} {{ l.trend === 'steigend' ? '↗' : '↘' }}</template>
              </p>
              <p class="small zeile"><span class="art HW">HW</span> {{ ereignisText(l.hw) }} &nbsp; <span class="art NW">NW</span> {{ ereignisText(l.nw) }}</p>
            </template>
            <TidenMini :station="station" :breite="240" :hoehe="70" achse :ab="gewaehltMs" />
            <p v-if="wetter.get(station.id)" class="small zeile wetter">
              <WetterSymbol :symbol="wetter.get(station.id)!.symbol" :titel="wetter.get(station.id)!.beschreibung" groesse="22" />
              <span>{{ wetter.get(station.id)!.beschreibung }}<template v-if="wetter.get(station.id)!.temp != null">, {{ wetter.get(station.id)!.temp }} °C</template>
                <template v-if="wetter.get(station.id)!.windBft != null"> · Wind {{ wetter.get(station.id)!.richtung ?? '' }} {{ wetter.get(station.id)!.windBft }} Bft
                  ({{ wetter.get(station.id)!.windKn }} kn<template v-if="wetter.get(station.id)!.boeKn != null">, Böen {{ wetter.get(station.id)!.boeKn }} kn</template>)</template>
                <br /><span class="muted">DWD {{ wetter.get(station.id)!.stationName ?? wetter.get(station.id)!.station }}, ab {{ uhr(wetter.get(station.id)!.zeit) }} Uhr</span>
              </span>
            </p>
            <div class="row knoepfe">
              <button type="button" class="btn small" @click="emit('waehlen', station.id, 'tabelle')">Tabelle</button>
              <button type="button" class="btn small secondary" @click="emit('waehlen', station.id, 'verlauf')">Tagesverlauf</button>
              <button type="button" class="btn small secondary" title="Distanzkreise um diesen Hafen" @click="kreiseSetzen(station.breite, station.laenge)">◎ Distanzkreise</button>
            </div>
          </div>

          <div v-else-if="szAuswahl" class="fenster" data-karte-marke data-karte-scroll>
            <button type="button" class="link schliessen" aria-label="Schließen" @click="auswahl = null">×</button>
            <h3>{{ titel(szAuswahl) }}<template v-if="szAuswahl.name"> „{{ szAuswahl.name }}“</template></h3>
            <p class="small zeile">
              Kennung: <strong>{{ szAuswahl.kennung || (befeuert(szAuswahl) ? 'befeuert' : 'unbefeuert') }}</strong>
              <template v-if="szAuswahl.kennung && kennungWorte(szAuswahl.kennung)"><br /><span class="muted">{{ kennungWorte(szAuswahl.kennung) }}</span></template>
            </p>
            <p v-if="farbText(szAuswahl)" class="small zeile">Farbe: {{ farbText(szAuswahl) }}</p>
            <p v-if="toppText(szAuswahl)" class="small zeile">Toppzeichen: {{ toppText(szAuswahl) }}</p>
            <p class="small zeile muted">{{ lageText(szAuswahl.breite, szAuswahl.laenge) }}
              <button type="button" class="link small" @click="kreiseSetzen(szAuswahl.breite, szAuswahl.laenge)">◎ Distanzkreise</button></p>
            <p class="small muted kopf">Aus OpenSeaMap (OpenStreetMap), Stand {{ szStand ? new Date(szStand).toLocaleDateString('de-DE') : '–' }} – nicht zur Navigation.</p>
          </div>

          <div v-else-if="ortAuswahl || neuAuswahl" class="fenster ort" data-karte-marke data-karte-scroll>
            <button v-if="kreisPunkt" type="button" class="link small kreis-knopf" title="Distanzkreise um diesen Punkt"
              @click="kreiseSetzen(kreisPunkt.breite, kreisPunkt.laenge)">◎ Distanzkreise hier</button>
            <OrtFenster :ort-id="ortAuswahl" :neu="neuAuswahl" @schliessen="auswahl = null" @geaendert="ortGeaendert"
              @lage="(l) => { if (auswahl?.art === 'neu') auswahl = { ...auswahl, breite: l.breite, laenge: l.laenge } }" />
          </div>

          <div v-else-if="schleuse" class="fenster" data-karte-marke data-karte-scroll>
            <button type="button" class="link schliessen" aria-label="Schließen" @click="auswahl = null">×</button>
            <h3>{{ schleuse.name }}</h3>
            <p class="small muted kopf">{{ schleuse.gewaesser || 'Schleuse' }}<template v-if="schleuse.kammern > 1"> · {{ schleuse.kammern }} Kammern</template></p>
            <template v-if="!pflege">
              <p v-if="schleuse.verein?.ukw ?? schleuse.ukw" class="small zeile">UKW-Kanal <strong>{{ schleuse.verein?.ukw ?? schleuse.ukw }}</strong></p>
              <div v-if="schleuse.verein?.zeiten" class="small zeile">Betriebszeiten:<br /><span class="zeiten">{{ schleuse.verein.zeiten }}</span></div>
              <div v-else-if="schleuse.zeiten" class="small zeile">Betriebszeiten:<br /><span v-for="(z, i) in zeitenZeilen(schleuse.zeiten)" :key="i">{{ z }}<br /></span></div>
              <p v-if="schleuse.verein?.telefon ?? schleuse.telefon" class="small zeile">☎ <a :href="telLink((schleuse.verein?.telefon ?? schleuse.telefon)!)">{{ schleuse.verein?.telefon ?? schleuse.telefon }}</a></p>
              <p v-if="schleuse.verein?.hinweis" class="small zeile zeiten">{{ schleuse.verein.hinweis }}</p>
              <p v-if="schleuse.web" class="small zeile"><a :href="schleuse.web" target="_blank" rel="noopener">Website</a></p>
              <p v-if="!(schleuse.verein?.ukw ?? schleuse.ukw) && !schleuse.zeiten && !schleuse.verein?.zeiten && !(schleuse.verein?.telefon ?? schleuse.telefon)" class="small zeile muted">
                Keine Angaben zu Funk und Betriebszeiten.</p>
              <p class="small muted kopf">
                <template v-if="schleuse.verein">Angaben des Vereins<template v-if="schleuse.verein.geprueft">, geprüft am {{ new Date(schleuse.verein.geprueft).toLocaleDateString('de-DE') }}</template><template
                  v-if="schleuse.verein.quelle"> ({{ schleuse.verein.quelle }})</template><template v-if="schleuse.verein.von"> – {{ schleuse.verein.von }}</template>; sonst </template>aus
                OpenStreetMap – nicht zur Navigation. Sperrungen und aktuelle Zeiten:
                <a href="https://www.elwis.de" target="_blank" rel="noopener">ELWIS</a>.
              </p>
              <div class="row knoepfe">
                <button type="button" class="btn small secondary" @click="kreiseSetzen(schleuse.breite, schleuse.laenge)">◎ Distanzkreise</button>
                <button v-if="darfSchleusenPflegen" type="button" class="btn small secondary" @click="pflegeBeginnen(schleuse)">Angaben pflegen</button>
              </div>
            </template>
            <form v-else class="pflege small" @submit.prevent="pflegeSpeichern">
              <label>UKW-Kanal <input v-model="pflege.ukw" maxlength="60" /></label>
              <label>Telefon <input v-model="pflege.telefon" maxlength="60" /></label>
              <label>Betriebszeiten <textarea v-model="pflege.zeiten" rows="3" maxlength="500"></textarea></label>
              <label>Hinweis <textarea v-model="pflege.hinweis" rows="2" maxlength="1000"></textarea></label>
              <label>Quelle <input v-model="pflege.quelle" maxlength="300" placeholder="z. B. Bekanntmachung WSA" /></label>
              <label>Geprüft am <input v-model="pflege.geprueft" type="date" /></label>
              <div v-if="pflegeFehler" class="alert error">{{ pflegeFehler }}</div>
              <div class="row knoepfe">
                <button type="submit" class="btn small">Speichern</button>
                <button type="button" class="btn small secondary" @click="pflege = null">Abbrechen</button>
                <button v-if="schleuse.verein" type="button" class="link small" @click="vereinsangabenEntfernen(schleuse)">Vereinsangaben entfernen</button>
              </div>
            </form>
          </div>

          <div v-else-if="marina" class="fenster" data-karte-marke data-karte-scroll>
            <button type="button" class="link schliessen" aria-label="Schließen" @click="auswahl = null">×</button>
            <h3>{{ marina.name }}</h3>
            <p class="small muted kopf">Marina · {{ lageText(marina.breite, marina.laenge) }}</p>
            <p v-if="marina.liegeplaetze" class="small zeile">Liegeplätze: {{ marina.liegeplaetze }}</p>
            <p v-if="marina.ukw" class="small zeile">UKW-Kanal <strong>{{ marina.ukw }}</strong></p>
            <p v-if="marina.telefon" class="small zeile">☎ <a :href="telLink(marina.telefon)">{{ marina.telefon }}</a></p>
            <p v-if="marina.web" class="small zeile"><a :href="marina.web" target="_blank" rel="noopener">Website</a></p>
            <p class="small muted kopf">Aus OpenStreetMap – Angaben ohne Gewähr. Bewertungen und eigene Einträge: als Ort markieren.</p>
            <div class="row knoepfe">
              <button v-if="ortBei(marina)" type="button" class="btn small" @click="auswahl = { art: 'ort', id: ortBei(marina)!.id }">Markierten Ort öffnen</button>
              <button v-else type="button" class="btn small" @click="marinaAlsOrt(marina)">Als Ort markieren</button>
              <button type="button" class="btn small secondary" @click="kreiseSetzen(marina.breite, marina.laenge)">◎ Distanzkreise</button>
            </div>
          </div>

          <div v-else-if="chatAuswahl.length" class="fenster" data-karte-marke data-karte-scroll>
            <button type="button" class="link schliessen" aria-label="Schließen" @click="auswahl = null">×</button>
            <h3>{{ chatAuswahl.length }} Chat-Nachrichten</h3>
            <ul class="chat-liste">
              <li v-for="o in chatAuswahl" :key="o.id">
                <button type="button" class="link eintrag" @click="nachrichtOeffnen(o)">
                  <img v-if="o.bild && bilder.get(o.bild)" :src="bilder.get(o.bild)" alt="" class="vorschau" />
                  <span>
                    <strong>{{ o.autor }}</strong> <span class="muted">· {{ o.kanal }} · {{ wann(o.zeit) }}</span><br />
                    <span class="text">{{ o.text || (o.bild ? '📷 Foto' : '📍 Position') }}</span>
                  </span>
                </button>
              </li>
            </ul>
          </div>
        </template>
      </SeeKarte>
      <AnalogUhr v-if="zeigeUhr" class="karten-uhr" :zeit="uhrZeit" :jetzt="(stunden[schritt] ?? 0) === 0" />
      <div v-if="!status.bereit" class="vorbereitung" role="status">
        <strong>Karte wird vorbereitet …</strong>
        <span v-if="status.fehler" class="small">{{ status.fehler }}</span>
        <span v-else-if="status.phase" class="small">{{ status.phase }}</span>
        <span v-else class="small muted">Der Server lädt die Küstenlinien einmalig von OpenStreetMap und baut daraus die Karte.</span>
      </div>
    </div>
    <p v-else-if="!fehler" class="muted">Lade …</p>
    <div v-if="zeigeWind && wind || zeigeStrom && strom?.verfuegbar || zeigeSeezeichen || zeigeOrte && ortListe.length || zeigeSchleusen && gewaesser?.schleusen.length || zeigeMarinas && gewaesser?.marinas?.length" class="legende small">
      <div v-if="zeigeOrte && ortListe.length" class="eintrag-l rauten-legende">
        Orte:
        <span v-for="f in RAUTEN_FARBEN" :key="f.sterne" class="l-ort" :title="`${f.sterne} Sterne im Schnitt`">
          <span class="raute klein" :style="{ background: f.farbe }"></span>{{ f.sterne }}</span>
        <span class="l-ort" title="noch keine Bewertung"><span class="raute klein" :style="{ background: OHNE_BEWERTUNG }"></span>–</span>
      </div>
      <div v-if="zeigeWind && wind" class="eintrag-l">
        <svg width="26" height="14" aria-hidden="true"><path :d="pfeilPfad(22, 3)" transform="translate(13 7) rotate(90)" class="l-wind" /></svg>
        Wind ({{ windQuelleInfo?.name ?? 'DWD' }}): wohin er weht, Zahl = Bft<template v-if="windQuelle === 'mischung'">; blass gestrichelt =
          Modelle uneinig (Streuung ab 5 kn oder 35°)</template>
      </div>
      <div v-if="zeigeWind && wind && windFarbeNachBft" class="eintrag-l wind-farben">
        <span class="farbskala" :style="{ background: WINDFARBEN_VERLAUF }" aria-hidden="true"></span>
        <span class="skala-text">0</span><span class="skala-text">6 Bft gelb</span><span class="skala-text">12 Orkan rot</span>
      </div>
      <div v-if="zeigeWind && windQuelleInfo" class="eintrag-l wind-info">
        {{ windQuelleInfo.name }} · {{ windQuelleInfo.anbieter }} · {{ windQuelleInfo.raster }} · neu {{ windQuelleInfo.takt }} ·
        {{ windQuelleInfo.prognose }}<template v-if="windQuelleInfo.vorhersageBis"> (bis {{ new Date(windQuelleInfo.vorhersageBis).toLocaleString('de-DE',
          { weekday: 'short', day: 'numeric', month: 'numeric', hour: '2-digit', minute: '2-digit' }) }})</template>; angezeigt jetzt bis +48 h.<template
          v-if="windQuelleInfo.hinweis"> {{ windQuelleInfo.hinweis }}</template>
      </div>
      <div v-if="zeigeStrom && strom?.verfuegbar" class="eintrag-l">
        <svg width="26" height="14" aria-hidden="true"><path :d="pfeilPfad(20, 2.4)" transform="translate(13 7) rotate(90)" class="l-strom" /></svg>
        Strömung: wohin sie setzt, Länge = kn
      </div>
      <div v-if="zeigeMarinas && gewaesser?.marinas?.length" class="eintrag-l"><span class="anker klein" aria-hidden="true">⚓</span> Marina (ab Zoom 9)</div>
      <div v-if="zeigeSchleusen && gewaesser?.schleusen.length" class="eintrag-l"><span class="tor klein" aria-hidden="true"></span> Schleuse (ab Zoom 8): antippen für Funk und Betriebszeiten</div>
      <div v-if="zeigeSeezeichen" class="eintrag-l muted">Seezeichen<template v-if="szModus === 'punkte'"> als Farbpunkte (Farbe der Tonne bzw. des Feuers)</template>: antippen für Kennung<template v-if="(sicht?.zoom ?? 0) < KACHELN_AB">; Tonnen ab Zoom {{ KACHELN_AB }}</template></div>
      <div v-if="zeitAn" class="eintrag-l muted">{{ schrittText(startZeit, stunden[schritt] ?? 0) }}</div>
    </div>

    <p class="small muted hinweis">
      Punkte: Häfen mit Tidenauskunft – mit Wetter jetzt (DWD), Wind (Pfeil in Zugrichtung, Beaufort) und Wasserstand der nächsten
      24 Stunden, wenn Platz ist; ein Klick zeigt die Einzelheiten.<template v-if="chatAn && zeigeChat"> Schwarze Kreise: Chat-Nachrichten
      mit Ortsangabe aus Kanälen, die du lesen darfst – die Zahl nennt, wie viele dort zusammenliegen; je älter die neueste, desto
      blasser (heute kräftig, nach drei Wochen verschwunden).</template><template v-if="zeigeSeezeichen"> Seezeichen aus OpenSeaMap:
      zuerst Leuchttürme und Feuerschiffe, beim Hineinzoomen befeuerte Kardinal- und Ansteuerungstonnen, dann alle Tonnen und Baken.</template><template
        v-if="zeigeWind"> Windpfeile: je nach gewählter Quelle Vorhersage des DWD an seinen Stationen, ein Wettermodell als Raster über See oder die eigene Mischung aller Modelle; Pfeil in Zugrichtung, Länge und Zahl nach Beaufort.</template><template
        v-if="zeigeStrom && stromEingerichtet"> Strömungspfeile: wohin der Strom setzt, Länge nach Knoten – Modellvorhersage, nicht zur Navigation.</template><template
        v-if="zeigeOrte"> Rauten: markierte Orte (deine privaten und die für alle im Verein), Farbe nach der Bewertung im Schnitt.</template><template
        v-if="fluesse.length"> Flüsse und Kanäle aus OpenStreetMap als Linien, Breite geschätzt; beim Herauszoomen nur die breiten; kleine ohne Angaben zur Schifffahrt nur mit der Ebene „Kleine Gewässer“.</template><template
      v-if="zeigeMassstab"> Maßstab unten rechts: Kilometer und Seemeilen für die Breite der Kartenmitte.</template> Distanzkreise:
      Hafen, Seezeichen oder Ort antippen (bzw. Rechtsklick/langes Halten auf eine freie Stelle) und „◎ Distanzkreise“ wählen.
      <strong>Ort markieren:</strong> rechte Maustaste bzw. mit dem Finger lange auf die Stelle drücken.
    </p>
  </div>
</template>

<style scoped>
.leiste { position: relative; display: flex; flex-wrap: wrap; gap: .3rem 1rem; align-items: center; margin-bottom: .4rem; }
.ebenen { display: flex; flex-wrap: wrap; gap: .3rem 1rem; align-items: center; }
.ebenen-knopf { display: none; }
.schalter { display: inline-flex; align-items: center; gap: .3rem; cursor: pointer; }
.zeitwahl { display: inline-flex; align-items: center; gap: .3rem; }
.zeitwahl select { width: auto; min-width: 0; max-width: 13rem; padding: .2rem .35rem; color: var(--navy); }
@media (max-width: 700px) {
  .leiste { gap: .3rem .5rem; }
  .ebenen-knopf { display: inline-flex; }
  .ebenen { display: none; }
  .ebenen.offen {
    display: flex; flex-direction: column; align-items: flex-start; position: absolute; left: 0; top: calc(100% + .2rem); z-index: 5;
    background: #fff; border: 1px solid var(--line); border-radius: 8px; padding: .5rem .7rem; box-shadow: 0 2px 10px rgba(0, 0, 0, .18);
    gap: .55rem;
  }
  .zeitwahl select { max-width: 10.5rem; }
}
.karte-rahmen { position: relative; }
.vorbereitung {
  position: absolute; left: 50%; top: 1rem; transform: translateX(-50%); background: #fff; border: 1px solid var(--line);
  border-radius: 8px; padding: .5rem .8rem; display: flex; flex-direction: column; align-items: center; text-align: center;
  box-shadow: 0 2px 8px rgba(0, 0, 0, .12); max-width: 90%;
}
.station {
  position: absolute; display: flex; align-items: center; gap: .25rem; transform: translate(-5px, -50%); pointer-events: auto;
  border: 0; background: none; padding: 0; font: inherit; cursor: pointer; color: var(--navy); white-space: nowrap; text-align: left;
}
.station .punkt { width: 10px; height: 10px; border-radius: 50%; background: var(--navy); border: 2px solid #fff; box-shadow: 0 0 0 1px var(--navy); flex: none; }
.station.hervor .punkt { background: var(--red); box-shadow: 0 0 0 1px var(--red); }
/* Oben ausgewählter Hafen: größer, mit Hof, Name auf hellem Grund. */
.station.oben { transform: translate(-8px, -50%); z-index: 2; }
.station.oben .punkt { width: 16px; height: 16px; background: var(--red); border-width: 3px; box-shadow: 0 0 0 1px var(--red), 0 0 0 6px rgba(164, 35, 39, .28); }
.station.oben .name { color: var(--red); background: rgba(255, 255, 255, .92); border-radius: 4px; padding: 0 .25rem; text-shadow: none; box-shadow: 0 0 0 1px rgba(164, 35, 39, .35); }
.station.oben .details { left: 18px; border-color: var(--red); box-shadow: 0 1px 4px rgba(164, 35, 39, .25); }
.station .name { font-size: .72rem; font-weight: 700; text-shadow: 0 0 2px #fff, 0 0 2px #fff, 0 0 3px #fff; }
.station.details .name { max-width: 96px; overflow: hidden; text-overflow: ellipsis; }
/* Unter dem Namen, ohne die Zeile zu verschieben: der Punkt bleibt genau auf der Lage des Hafens. */
.station .details {
  position: absolute; left: 14px; top: 100%; display: flex; align-items: center; gap: .2rem; padding: 1px 3px; background: rgba(255, 255, 255, .85);
  border-radius: 4px; border: 1px solid var(--line); font-size: .72rem;
}
.station.gewaehlt .details { border-color: var(--red); }
.wind { display: inline-flex; align-items: center; font-weight: 700; font-variant-numeric: tabular-nums; }
.pfeil { display: inline-block; color: #2a6f9b; font-weight: 700; }
.chat-punkt {
  position: absolute; transform: translate(-50%, -50%); pointer-events: auto; min-width: 22px; height: 22px; padding: 0 5px;
  border-radius: 11px; border: 2px solid #fff; background: #000; color: #fff; font: inherit; font-size: .72rem; font-weight: 700;
  line-height: 18px; cursor: pointer; box-shadow: 0 1px 3px rgba(0, 0, 0, .3);
}
.ebene { position: absolute; left: 0; top: 0; overflow: visible; pointer-events: none; }
.meine-position .genauigkeit { fill: rgba(26, 115, 232, .12); stroke: rgba(26, 115, 232, .45); stroke-width: 1; }
.meine-position .punkt { fill: #1a73e8; stroke: #fff; stroke-width: 2.5; }
.meine-position .kurs { fill: #1a73e8; stroke: #fff; stroke-width: 1; }
.boot-strecke { fill: none; stroke: #c2185b; stroke-width: 3; stroke-linejoin: round; stroke-linecap: round; opacity: .85; }
.boot-punkt { fill: #fff; stroke: #c2185b; stroke-width: 1.3; }
.boot-punkt.liegt { fill: #c2185b; stroke: #fff; }
.strecken-ring {
  position: absolute; width: 14px; height: 14px; margin: -7px 0 0 -7px; border-radius: 50%; pointer-events: none; z-index: 4;
  background: #c2185b; border: 2px solid #fff; box-shadow: 0 0 0 1px #c2185b;
}
.strecken-zeit {
  position: absolute; transform: translate(-50%, calc(-100% - 12px)); pointer-events: none; z-index: 4; white-space: nowrap; text-align: center;
  background: #263238; color: #fff; font-size: .75rem; line-height: 1.25; padding: .2rem .5rem; border-radius: 4px; box-shadow: 0 1px 4px rgba(0, 0, 0, .3);
}
.strecken-zeit strong { font-size: .95rem; }
.boot-marke path, .boot-marke circle { fill: #c2185b; stroke: #fff; stroke-width: 1.5; }
.boot-marke.eigen path, .boot-marke.eigen circle { fill: #6a1b9a; }
.boot-marke.alt path, .boot-marke.alt circle { fill: #9e9e9e; }
.boot-marke text { font-size: 12px; font-weight: 600; fill: #1b1b1b; paint-order: stroke; stroke: #fff; stroke-width: 3px; }
.boot-marke text.klein { font-size: 10.5px; font-weight: 400; }
.anker-kreis circle { fill: rgba(255, 152, 0, .12); stroke: #ef6c00; stroke-width: 2; stroke-dasharray: 6 4; }
.anker-kreis text { font-size: 14px; }
.boote-leiste { flex-wrap: wrap; gap: .3rem .8rem; }
.zeitraum { display: inline-flex; gap: .3rem; align-items: center; }
.zeitraum input { width: auto; padding: .1rem .3rem; }
.boot-eintrag { text-align: left; }
.ebene.osm { width: 100%; height: 100%; overflow: hidden; }
.ebene.osm img { position: absolute; max-width: none; image-rendering: auto; }
.ort-marke {
  position: absolute; display: flex; align-items: center; gap: .3rem; transform: translate(-7px, -50%); pointer-events: auto; border: 0;
  background: none; padding: 0; font: inherit; cursor: pointer; white-space: nowrap; z-index: 1;
}
.raute { display: block; width: 12px; height: 12px; transform: rotate(45deg); border: 2px solid #fff; box-shadow: 0 0 0 1px rgba(0, 0, 0, .55), 0 1px 3px rgba(0, 0, 0, .3); flex: none; }
.ort-marke.privat .raute { border-style: dashed; border-color: #fff; }
.ort-marke.gewaehlt .raute { width: 16px; height: 16px; box-shadow: 0 0 0 2px var(--navy), 0 0 0 6px rgba(28, 54, 89, .25); }
.ort-marke.gewaehlt { transform: translate(-9px, -50%); z-index: 3; }
.ort-marke.neu { pointer-events: none; z-index: 3; }
.ort-marke.neu .raute { background: rgba(255, 255, 255, .7); border: 2px dashed var(--navy); box-shadow: none; animation: puls 1.2s ease-in-out infinite; }
@keyframes puls { 50% { transform: rotate(45deg) scale(1.35); } }
.ort-name { font-size: .72rem; font-weight: 700; color: #3a2a00; text-shadow: 0 0 2px #fff, 0 0 2px #fff, 0 0 3px #fff; }
.rauten-legende { flex-wrap: wrap; gap: .15rem .4rem; }
.l-ort { display: inline-flex; align-items: center; gap: .2rem; }
.raute.klein { width: 8px; height: 8px; border-width: 1px; box-shadow: 0 0 0 1px rgba(0, 0, 0, .45); }
.sz { pointer-events: auto; cursor: pointer; }
.sz .treffer { fill: transparent; stroke: none; }
.sz-punkt { stroke: #fff; stroke-width: 1; }
.sz-name, .sz-kennung { font-size: 10px; paint-order: stroke; stroke: #fff; stroke-width: 3px; stroke-linejoin: round; }
.sz-name { fill: var(--navy); font-weight: 700; }
.sz-kennung { fill: #a3176d; }
.wind-pfeil { pointer-events: auto; }
.wind-pfeil.unsicher path { fill-opacity: .45; stroke-dasharray: 3 2; }
.wind-pfeil.unsicher .wind-bft { opacity: .6; }
.wind-quelle { max-width: 15rem; font-size: .8rem; padding: .1rem .25rem; }
.wind-info { flex-basis: 100%; }
.wind-pfeil path { fill: #37474f; stroke: #fff; stroke-width: 1; stroke-linejoin: round; }
.wind-bft { fill: #fff; stroke: #37474f; stroke-width: 1.2; }
.wind-text { font-size: 10px; font-weight: 700; fill: #37474f; }
.wind-fehlt { fill: #fff; stroke: #9aa3ab; stroke-width: 1.5; stroke-dasharray: 2 2; }
.strom { pointer-events: auto; }
.strom path { fill: #00838f; stroke: #fff; stroke-width: .8; stroke-linejoin: round; opacity: .9; }
.strom-text { font-size: 9px; fill: #006064; font-weight: 600; paint-order: stroke; stroke: #fff; stroke-width: 2.5px; }
.legende { display: flex; flex-wrap: wrap; gap: .2rem 1rem; margin-top: .3rem; font-size: .75rem; line-height: 1.35; }
.eintrag-l { display: flex; align-items: center; gap: .3rem; }
.l-wind { fill: #37474f; }
.l-strom { fill: #00838f; }
.fluesse path { fill: none; stroke-linecap: round; stroke-linejoin: round; }
.fluesse .ufer { stroke: var(--karte-kueste, #6f93ab); }
.fluesse .wasser { stroke: var(--karte-wasser, #c9dfee); }
.fluesse .flaeche { fill: var(--karte-wasser, #c9dfee); fill-rule: evenodd; stroke: none; }
.fluesse .flaeche-ufer { fill: none; stroke: var(--karte-kueste, #6f93ab); stroke-width: 1.2; }
.marina-marke {
  position: absolute; display: flex; align-items: center; gap: .3rem; transform: translate(-8px, -50%); pointer-events: auto; border: 0;
  background: none; padding: 0; font: inherit; cursor: pointer; white-space: nowrap; z-index: 1;
}
.anker { display: grid; place-items: center; width: 16px; height: 16px; border-radius: 50%; background: #1565c0; color: #fff; font-size: 10px;
  line-height: 1; border: 2px solid #fff; box-shadow: 0 0 0 1px #1565c0; }
.marina-marke.gewaehlt .anker { box-shadow: 0 0 0 2px var(--navy), 0 0 0 6px rgba(28, 54, 89, .25); }
.schleuse-marke {
  position: absolute; display: flex; align-items: center; gap: .3rem; transform: translate(-7px, -50%); pointer-events: auto; border: 0;
  background: none; padding: 0; font: inherit; cursor: pointer; white-space: nowrap; z-index: 1;
}
.tor { display: block; width: 14px; height: 14px; border-radius: 3px; background: #37474f; border: 2px solid #fff; box-shadow: 0 0 0 1px #37474f;
  background-image: linear-gradient(#fff, #fff), linear-gradient(#fff, #fff); background-size: 8px 2px; background-repeat: no-repeat;
  background-position: center 2px, center 8px; }
.schleuse-marke.gewaehlt .tor { box-shadow: 0 0 0 2px var(--navy), 0 0 0 6px rgba(28, 54, 89, .25); }
.schleuse-name { font-size: .72rem; font-weight: 700; color: #263238; text-shadow: 0 0 2px #fff, 0 0 2px #fff, 0 0 3px #fff; }
.zeiten { white-space: pre-wrap; }
.pflege { display: flex; flex-direction: column; gap: .3rem; }
.pflege label { display: flex; flex-direction: column; gap: .1rem; }
.nahe-ring {
  position: absolute; width: 30px; height: 30px; margin: -15px 0 0 -15px; border-radius: 50%; pointer-events: none; z-index: 4;
  border: 2px solid var(--red, #a42327); box-shadow: 0 0 0 3px rgba(255, 255, 255, .8), 0 0 8px rgba(164, 35, 39, .45);
}
.nahe-text {
  position: absolute; transform: translate(-50%, calc(-100% - 20px)); pointer-events: none; z-index: 4; white-space: nowrap; max-width: 260px;
  overflow: hidden; text-overflow: ellipsis; background: #263238; color: #fff; font-size: .75rem; font-weight: 600; padding: .15rem .45rem;
  border-radius: 4px; box-shadow: 0 1px 4px rgba(0, 0, 0, .3);
}
.tiden-karte.zeigt :deep(.see-karte) { cursor: pointer; }
.kreise path { fill: none; stroke: #6a1b9a; stroke-width: 1.3; stroke-dasharray: 6 4; opacity: .85; }
.kreise .kreuz { stroke-dasharray: none; stroke-width: 2; }
.kreise text { font-size: 10px; font-weight: 700; fill: #6a1b9a; paint-order: stroke; stroke: #fff; stroke-width: 3px; stroke-linejoin: round; }
.kreis-leiste { margin-top: .3rem; }
.anker.klein { width: 12px; height: 12px; font-size: 8px; border-width: 1px; }
.tor.klein { width: 11px; height: 11px; background-size: 6px 2px; background-position: center 1px, center 5px; }
.kreis-leiste .einheit { display: inline-flex; gap: .2rem; }
.kreis-knopf { display: block; margin: 0 1.6rem .2rem 0; }
.fenster {
  position: absolute; left: .5rem; bottom: .5rem; width: min(22rem, calc(100% - 1rem)); max-height: calc(100% - 2rem); overflow: auto;
  background: #fff; border: 1px solid var(--line); border-radius: 8px; padding: .6rem .8rem; box-shadow: 0 2px 10px rgba(0, 0, 0, .18);
  pointer-events: auto; cursor: auto;
}
.fenster h3 { margin: 0 1.5rem .1rem 0; font-size: 1rem; }
.schliessen { position: absolute; right: .5rem; top: .3rem; font-size: 1.3rem; text-decoration: none; }
.kopf { margin: 0 0 .3rem; }
.zeile { margin: .2rem 0; font-variant-numeric: tabular-nums; }
.wetter { display: flex; gap: .4rem; align-items: flex-start; }
.art { display: inline-block; min-width: 1.9rem; font-size: .7rem; font-weight: 700; border-radius: 4px; text-align: center; padding: 0 .2rem; }
.art.HW { background: var(--navy); color: #fff; }
.art.NW { background: #dfe6eb; color: var(--navy); }
.knoepfe { margin-top: .4rem; gap: .4rem; }
.chat-liste { list-style: none; margin: .3rem 0 0; padding: 0; }
.chat-liste li + li { border-top: 1px solid var(--line); }
.eintrag { display: flex; gap: .5rem; align-items: flex-start; text-align: left; width: 100%; padding: .35rem 0; font: inherit; font-size: .85rem; color: inherit; text-decoration: none; }
.eintrag:hover .text { text-decoration: underline; }
.vorschau { width: 44px; height: 44px; object-fit: cover; border-radius: 4px; flex: none; }
.text { display: -webkit-box; -webkit-line-clamp: 2; line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden; }
.hinweis { margin-top: .4rem; }
.laden progress { width: 5rem; height: 0.5rem; vertical-align: middle; margin-left: 0.3rem; }
.wind-drehung path { fill-opacity: .55; stroke: rgba(0, 0, 0, .25); stroke-width: .5; }
.karten-uhr { position: absolute; top: .5rem; right: 3.4rem; z-index: 3; }
.farbskala { display: inline-block; width: 9rem; height: .6rem; border-radius: .3rem; border: 1px solid rgba(0, 0, 0, .2); }
.wind-farben .skala-text { font-size: .75rem; color: var(--muted); }
</style>
