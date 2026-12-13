<script setup lang="ts">
import { computed, onMounted, onUnmounted, reactive, ref } from 'vue';
import { useRouter } from 'vue-router';
import { api } from '@/api/client';
import type { ChatOrt, KartenDaten, KartenStation, KartenStatus, KartenWetter, Seezeichen, TidenEreignis } from '@/api/types';
import { useAuthStore } from '@/stores/auth';
import { alterTage, buendeln, deckkraft, type Kasten, ueberlappt } from '@/karte/karte';
import SeeKarte from '@/components/SeeKarte.vue';
import TidenMini from '@/components/TidenMini.vue';
import WetterSymbol from '@/components/WetterSymbol.vue';

/**
 * Karte im Tidenkalender: Seekarte „Revier Nordsee/Ostsee“ mit allen Häfen (Punkt und Name; wenn Platz ist, dazu Wetter jetzt,
 * Wind und der Wasserstand der nächsten 24 Stunden – für den gewählten Hafen immer) und den Chat-Nachrichten mit Ortsangabe der
 * letzten 21 Tage (schwarzer Kreis mit Anzahl, verblasst mit dem Alter der neuesten Nachricht). Seezeichen auf Wunsch.
 */
const props = defineProps<{ hafen: string }>();
const emit = defineEmits<{ waehlen: [id: string, ansicht: 'tabelle' | 'verlauf'] }>();
const router = useRouter();
const auth = useAuthStore();

const status = ref<KartenStatus | null>(null);
const daten = ref<KartenDaten | null>(null);
const wetter = ref(new Map<string, KartenWetter>());
const orte = ref<ChatOrt[]>([]);
const seezeichen = ref<Seezeichen[]>([]);
const seezeichenHinweis = ref('');
const fehler = ref('');
const karte = ref<InstanceType<typeof SeeKarte> | null>(null);

const SPEICHER_SZ = 'verein.tiden.karte.seezeichen';
const SPEICHER_CHAT = 'verein.tiden.karte.chat';
const zeigeSeezeichen = ref(localStorage.getItem(SPEICHER_SZ) === '1');
const chatAn = computed(() => auth.modulAktiv('chat'));
const zeigeChat = ref(localStorage.getItem(SPEICHER_CHAT) !== '0');

type Auswahl = { art: 'station'; id: string } | { art: 'chat'; ids: string[] } | null;
const auswahl = ref<Auswahl>(null);

const stationen = computed(() => daten.value?.stationen ?? []);
const station = computed(() => (auswahl.value?.art === 'station' ? stationen.value.find((s) => s.id === (auswahl.value as { id: string }).id) ?? null : null));
const chatAuswahl = computed(() => {
  const a = auswahl.value;
  if (a?.art !== 'chat') return [];
  return orte.value.filter((o) => a.ids.includes(o.id));
});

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
  if (zeigeSeezeichen.value) void seezeichenLaden();
}

let szTimer: ReturnType<typeof setTimeout> | undefined;
async function seezeichenLaden() {
  try {
    const a = await api.tidenSeezeichen();
    seezeichen.value = a.liste;
    seezeichenHinweis.value = a.laedt ? 'Seezeichen werden geladen …' : a.fehler ?? (a.bereit ? '' : 'Seezeichen sind noch nicht verfügbar.');
    if (a.laedt && zeigeSeezeichen.value) szTimer = setTimeout(seezeichenLaden, 5000);
  } catch {
    seezeichenHinweis.value = 'Seezeichen sind gerade nicht verfügbar.';
  }
}

function seezeichenUmschalten() {
  zeigeSeezeichen.value = !zeigeSeezeichen.value;
  localStorage.setItem(SPEICHER_SZ, zeigeSeezeichen.value ? '1' : '0');
  if (zeigeSeezeichen.value && !seezeichen.value.length) void seezeichenLaden();
}
function chatUmschalten() {
  zeigeChat.value = !zeigeChat.value;
  localStorage.setItem(SPEICHER_CHAT, zeigeChat.value ? '1' : '0');
  if (auswahl.value?.art === 'chat') auswahl.value = null;
}

onMounted(laden);
onUnmounted(() => {
  clearTimeout(timer);
  clearTimeout(szTimer);
  bilder.forEach((u) => u && URL.revokeObjectURL(u));
});

// ---------- Anordnung auf der Karte ----------
type Projektion = (breite: number, laenge: number) => { x: number; y: number };
interface StationMarke { s: KartenStation; x: number; y: number; stufe: 'details' | 'name' | 'punkt'; hervor: boolean }
interface ChatMarke { x: number; y: number; ids: string[]; anzahl: number; deckkraft: number; neueste: ChatOrt }
interface SzMarke { x: number; y: number; z: Seezeichen }

const DETAILS = { w: 104, h: 46 };

/**
 * Was wo steht: zuerst die Chat-Punkte, dann der gewählte und der eigene Hafen (immer mit Einzelheiten), dann die übrigen Häfen
 * in Katalogreihenfolge – mit Einzelheiten, wenn der Kasten nichts überdeckt, sonst nur mit Namen, sonst nur als Punkt.
 */
function anordnen(p: Projektion, zoom: number, w: number, h: number) {
  const belegt: Kasten[] = [];
  const imBild = (x: number, y: number, r = 40) => x > -r && y > -r && x < w + r && y < h + r;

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
  const lagen = reihe.map((s) => ({ s, ...p(s.breite, s.laenge) })).filter((q) => imBild(q.x, q.y, 120));
  const punkte = lagen.map((q) => ({ id: q.s.id, k: { x0: q.x - 6, y0: q.y - 6, x1: q.x + 6, y1: q.y + 6 } }));
  const frei = (k: Kasten, id: string) => !belegt.some((b) => ueberlappt(b, k)) && !punkte.some((q) => q.id !== id && ueberlappt(q.k, k));
  for (const { s, x, y } of lagen) {
    const hervor = s.id === gewaehlt || s.id === props.hafen;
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
    marken.push({ s, x, y, stufe, hervor });
  }

  const sz: SzMarke[] = [];
  if (zeigeSeezeichen.value && zoom >= 6.5) {
    for (const z of seezeichen.value) {
      if (z.art === 'tonne' && zoom < 8) continue;
      const q = p(z.breite, z.laenge);
      if (imBild(q.x, q.y, 10)) sz.push({ ...q, z });
    }
  }
  return { chat, marken: marken.reverse(), sz };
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

/** Wasserstand jetzt (zwischen zwei Rasterwerten), steigend oder fallend, nächstes HW und NW. */
function lage(s: KartenStation) {
  const schritt = s.schrittMinuten * 60_000;
  const f = (Date.now() - Date.parse(s.start)) / schritt;
  const i = Math.max(0, Math.min(s.cm.length - 2, Math.floor(f)));
  const a = s.cm[i];
  const b = s.cm[i + 1];
  const cm = a != null && b != null ? a + (b - a) * Math.min(1, Math.max(0, f - i)) : a ?? null;
  const jetzt = Date.now();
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

function stationWaehlen(s: KartenStation) {
  if (karte.value?.warGezogen()) return;
  auswahl.value = { art: 'station', id: s.id };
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

const SZ_TITEL: Record<string, string> = { leuchtturm: 'Leuchtturm', feuer: 'Leuchtfeuer', feuerschiff: 'Feuerschiff', tonne: 'Ansteuerungstonne' };
</script>

<template>
  <div class="tiden-karte">
    <div class="leiste small">
      <label class="schalter"><input type="checkbox" :checked="zeigeSeezeichen" @change="seezeichenUmschalten" /> Seezeichen</label>
      <label v-if="chatAn" class="schalter"><input type="checkbox" :checked="zeigeChat" @change="chatUmschalten" /> Chat-Nachrichten mit Ort</label>
      <span v-if="zeigeSeezeichen && seezeichenHinweis" class="muted">{{ seezeichenHinweis }}</span>
    </div>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="status" class="karte-rahmen">
      <SeeKarte ref="karte" :status="status" @leerklick="auswahl = null">
        <template #default="{ projizieren, zoom, breite, hoehe }">
          <template v-for="a in [anordnen(projizieren, zoom, breite, hoehe)]" :key="'a'">
            <span v-for="m in a.sz" :key="`sz${m.z.breite},${m.z.laenge}`" class="sz" :class="m.z.art" data-karte-marke
              :style="{ left: `${m.x}px`, top: `${m.y}px` }" :title="`${SZ_TITEL[m.z.art]}${m.z.name ? ` ${m.z.name}` : ''}${m.z.kennung ? ` – ${m.z.kennung}` : ''}`">
              <svg v-if="m.z.art === 'tonne'" viewBox="0 0 10 10" width="9" height="9"><circle cx="5" cy="5" r="4" /><path d="M5 1v8" /></svg>
              <svg v-else viewBox="0 0 12 12" width="12" height="12"><path d="M6 .5 7.5 4.5 11.5 4.6 8.4 7.1 9.5 11.2 6 8.9 2.5 11.2 3.6 7.1.5 4.6 4.5 4.5z" /></svg>
            </span>

            <button v-for="m in a.marken" :key="m.s.id" type="button" class="station" :class="[m.stufe, { hervor: m.hervor, gewaehlt: station?.id === m.s.id }]"
              data-karte-marke :style="{ left: `${m.x}px`, top: `${m.y}px` }" :title="m.s.name" @click="stationWaehlen(m.s)">
              <span class="punkt" aria-hidden="true"></span>
              <span v-if="m.stufe !== 'punkt'" class="name">{{ m.s.name }}</span>
              <span v-if="m.stufe === 'details'" class="details">
                <template v-if="wetter.get(m.s.id)">
                  <WetterSymbol :symbol="wetter.get(m.s.id)!.symbol" :titel="wetter.get(m.s.id)!.beschreibung" groesse="18" />
                  <span v-if="wetter.get(m.s.id)!.windBft != null" class="wind" :title="`Wind ${wetter.get(m.s.id)!.richtung ?? ''} ${wetter.get(m.s.id)!.windBft} Bft`">
                    <span v-if="wetter.get(m.s.id)!.richtungGrad != null" class="pfeil" aria-hidden="true"
                      :style="{ transform: `rotate(${wetter.get(m.s.id)!.richtungGrad! + 180}deg)` }">↑</span>{{ wetter.get(m.s.id)!.windBft }}
                  </span>
                </template>
                <TidenMini :station="m.s" :breite="52" :hoehe="18" />
              </span>
            </button>

            <button v-for="c in a.chat" :key="c.ids[0]" type="button" class="chat-punkt" data-karte-marke
              :style="{ left: `${c.x}px`, top: `${c.y}px`, opacity: c.deckkraft }"
              :title="c.anzahl === 1 ? `${c.neueste.autor} (${c.neueste.kanal}), ${wann(c.neueste.zeit)}` : `${c.anzahl} Chat-Nachrichten, neueste ${wann(c.neueste.zeit)}`"
              @click="chatWaehlen(c)">{{ c.anzahl }}</button>
          </template>

          <div v-if="station" class="fenster" data-karte-marke data-karte-scroll>
            <button type="button" class="link schliessen" aria-label="Schließen" @click="auswahl = null">×</button>
            <h3>{{ station.name }}</h3>
            <p class="small muted kopf">{{ station.revier }} · Höhen über {{ station.bezug }}</p>
            <template v-for="l in [lage(station)]" :key="'l'">
              <p class="small zeile">
                <strong>Jetzt {{ meter(l.cm) }} m</strong><template v-if="l.trend">, {{ l.trend }} {{ l.trend === 'steigend' ? '↗' : '↘' }}</template>
              </p>
              <p class="small zeile"><span class="art HW">HW</span> {{ ereignisText(l.hw) }} &nbsp; <span class="art NW">NW</span> {{ ereignisText(l.nw) }}</p>
            </template>
            <TidenMini :station="station" :breite="240" :hoehe="70" achse />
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
      <div v-if="!status.bereit" class="vorbereitung" role="status">
        <strong>Karte wird vorbereitet …</strong>
        <span v-if="status.fehler" class="small">{{ status.fehler }}</span>
        <span v-else-if="status.phase" class="small">{{ status.phase }}</span>
        <span v-else class="small muted">Der Server lädt die Küstenlinien einmalig von OpenStreetMap und baut daraus die Karte.</span>
      </div>
    </div>
    <p v-else-if="!fehler" class="muted">Lade …</p>
    <p class="small muted hinweis">
      Punkte: Häfen mit Tidenauskunft – mit Wetter jetzt (DWD), Wind (Pfeil in Zugrichtung, Beaufort) und Wasserstand der nächsten
      24 Stunden, wenn Platz ist; ein Klick zeigt die Einzelheiten.<template v-if="chatAn && zeigeChat"> Schwarze Kreise: Chat-Nachrichten
      mit Ortsangabe aus Kanälen, die du lesen darfst – die Zahl nennt, wie viele dort zusammenliegen; je älter die neueste, desto
      blasser (heute kräftig, nach drei Wochen verschwunden).</template>
    </p>
  </div>
</template>

<style scoped>
.leiste { display: flex; flex-wrap: wrap; gap: .3rem 1rem; align-items: center; margin-bottom: .4rem; }
.schalter { display: inline-flex; align-items: center; gap: .3rem; cursor: pointer; }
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
.sz { position: absolute; transform: translate(-50%, -50%); pointer-events: auto; line-height: 0; }
.sz svg path { fill: #f6b40e; stroke: #7a5a00; stroke-width: .7; }
.sz.tonne svg circle { fill: #e53935; stroke: #fff; stroke-width: 1; }
.sz.tonne svg path { stroke: #fff; stroke-width: 1.6; fill: none; }
.fenster {
  position: absolute; left: .5rem; bottom: 1.4rem; width: min(22rem, calc(100% - 1rem)); max-height: calc(100% - 2rem); overflow: auto;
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
</style>
