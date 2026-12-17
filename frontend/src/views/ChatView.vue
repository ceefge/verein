<script setup lang="ts">
import { inApp } from '@/app/bord';
import { computed, nextTick, onMounted, onUnmounted, ref, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { api } from '@/api/client';
import type { AusblendGrund, Kanal, KommentarFeed, Nachricht, Person, ZugeordnetesBoot } from '@/api/types';
import { AUSBLEND_GRUENDE, fmtDatum, fmtRelativ, fmtZeit } from '@/format';
import { useAuthStore } from '@/stores/auth';
import { useChatStore } from '@/stores/chat';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';
import PortraitKreis from '@/components/PortraitKreis.vue';
import KommentarDialog from '@/components/KommentarDialog.vue';
import ChatAnhaenge from '@/components/ChatAnhaenge.vue';
import ChatReaktionen from '@/components/ChatReaktionen.vue';
import KanalPanel from '@/components/KanalPanel.vue';
import { dateiAlsBase64 } from '@/bild';
import { hilfeAbschnitt } from '@/hilfe/inhalt';
import { fotoDatenLesen, kartenLink, positionText, standortBestimmen, type FotoDaten, type Standort } from '@/exif';

/**
 * Chat: Kanalliste mit den Pseudo-Kanälen [K] (Kommentare zu Menüpunkten), [L] (öffentliche Logbucheinträge der Boote) und
 * [O] (Einträge zu markierten Orten der Karte),
 * eingereiht nach letzter Aktivität. Jeder blendet Einträge über „Kanäle wählen“ ein oder aus (am Konto gespeichert);
 * „Alle gewählten“ zeigt alle eingeblendeten Kanäle zusammen in zeitlicher Folge.
 */
const props = defineProps<{ kanalId?: string }>();
const auth = useAuthStore();
const chat = useChatStore();
const router = useRouter();
const route = useRoute();

const nachrichten = ref<Nachricht[]>([]);
const text = ref('');
const fehler = ref('');
const aeltereVorhanden = ref(true);
const laedt = ref(false);
const verlauf = ref<HTMLElement | null>(null);
const zeigeMitglieder = ref(false);

const suche = ref('');
const treffer = ref<Person[]>([]);
const zeigeSuche = ref(false);

const kanal = computed(() => chat.kanaele.find((k) => k.id === props.kanalId) ?? null);
const ARTEN: Record<string, string> = { Verein: 'Verein', Gruppe: 'Gruppe', Event: 'Termin', Direkt: 'Direkt', System: 'System', Eigener: 'Kanal' };

// ---------- Kanal anlegen ----------
const neuerKanal = ref<{ name: string; suche: string; treffer: Person[]; leute: Person[] } | null>(null);
let neuTimer: ReturnType<typeof setTimeout> | undefined;
watch(() => neuerKanal.value?.suche, (s) => {
  clearTimeout(neuTimer);
  neuTimer = setTimeout(async () => {
    if (!neuerKanal.value) return;
    const gewaehlt = new Set(neuerKanal.value.leute.map((p) => p.kontoId));
    neuerKanal.value.treffer = s?.trim() ? (await api.personen(s).catch(() => [])).filter((p) => !gewaehlt.has(p.kontoId)) : [];
  }, 200);
});
async function kanalAnlegen() {
  const k = neuerKanal.value;
  if (!k?.name.trim()) return;
  try {
    const neu = await api.kanalAnlegen(k.name.trim(), k.leute.map((p) => p.kontoId));
    neuerKanal.value = null;
    await chat.ladeKanaele();
    await router.push(`/chat/${neu.id}`);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

// ---------- Nutzungsbedingungen ----------
const bedingungenOffen = computed(() => !!auth.konto?.nutzungsbedingungenOffen);
const bedingungenLaeuft = ref(false);
async function bedingungenAnnehmen() {
  bedingungenLaeuft.value = true;
  try {
    await api.nutzungsbedingungenAnnehmen();
    await auth.ladeModule();
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    bedingungenLaeuft.value = false;
  }
}

// ---------- Moderation ----------
const istModerator = computed(() => !!kanal.value?.moderator);
const istAdmin = computed(() => auth.hat('chat.verwalten'));
const ausblendWahl = ref<string | null>(null);
async function ausblenden(n: Nachricht, grund: AusblendGrund | null) {
  try {
    await api.nachrichtAusblenden(n.id, grund);
    ausblendWahl.value = null;
    await neuLaden();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}
/** Nach Moderation: aktuelle Seite neu holen, Scrollposition halten. */
async function neuLaden() {
  if (!props.kanalId || pseudoAnsicht.value || mischAnsicht.value) return;
  const el = verlauf.value;
  const oben = el?.scrollTop ?? 0;
  const neu = await api.nachrichten(props.kanalId).catch(() => null);
  if (!neu) return;
  // Ältere, schon geladene Nachrichten behalten.
  const erste = neu[0]?.id ?? '';
  nachrichten.value = [...nachrichten.value.filter((n) => n.id < erste), ...neu];
  await nextTick();
  if (el) el.scrollTop = oben;
}

// ---------- Pseudo-Kanäle [K], [L] und [O] ----------
const KOMMENTARE = 'kommentare';
const LOGBUCH = 'logbuch';
const ORTE = 'orte';
const ALLE = 'alle';
type Pseudo = typeof KOMMENTARE | typeof LOGBUCH | typeof ORTE;
/** [O] nur, wenn der Tidenkalender (mit der Karte) eingeschaltet ist. */
const PSEUDOS: Pseudo[] = auth.modulAktiv('tiden') ? [KOMMENTARE, LOGBUCH, ORTE] : [KOMMENTARE, LOGBUCH];
const PSEUDO: Record<Pseudo, { name: string; kurz: string; leer: string }> = {
  kommentare: { name: 'Kommentare', kurz: '[K]', leer: 'Kommentare zu den Menüpunkten' },
  logbuch: { name: 'Logbuch', kurz: '[L]', leer: 'Öffentliche Logbucheinträge der Boote' },
  orte: { name: 'Orte', kurz: '[O]', leer: 'Einträge zu markierten Orten der Karte' },
};
const istPseudo = (id: string | undefined): id is Pseudo => PSEUDOS.includes(id as Pseudo);
const sichtbar = (id: string) => !chat.ausgeblendet.includes(id);

/** Neueste Einträge je Pseudo-Kanal (für Vorschau, Einreihung und Ungelesen-Zähler), neueste zuerst. */
const neueste = ref<Record<Pseudo, KommentarFeed[]>>({ kommentare: [], logbuch: [], orte: [] });
const gesehenSeit = ref<Record<Pseudo, string>>({
  kommentare: localStorage.getItem('verein.chat.kommentare.gesehen') ?? '',
  logbuch: localStorage.getItem('verein.chat.logbuch.gesehen') ?? '',
  orte: localStorage.getItem('verein.chat.orte.gesehen') ?? '',
});
const pseudoUngelesen = (p: Pseudo) => neueste.value[p].filter((z) => !z.eigener && z.erstelltAm > gesehenSeit.value[p]).length;

async function vorschauLaden() {
  for (const p of PSEUDOS) {
    if (!sichtbar(p)) continue;
    neueste.value[p] = await api.kommentareAlle(50, p).catch(() => []);
    // Beim ersten Mal nicht alle alten als neu zählen.
    if (!gesehenSeit.value[p]) gesehenMarkieren(p);
  }
}

function gesehenMarkieren(p: Pseudo, zeit?: string) {
  const t = zeit ?? neueste.value[p][0]?.erstelltAm ?? new Date().toISOString();
  if (t > gesehenSeit.value[p]) {
    gesehenSeit.value[p] = t;
    localStorage.setItem(`verein.chat.${p}.gesehen`, t);
  }
}

// ---------- Kanalliste, Ein-/Ausblenden ----------
const waehlen = ref(false);
type ListenEintrag = { art: 'kanal'; id: string; kanal: Kanal } | { art: 'pseudo'; id: Pseudo };
/** Vereinskanal bleibt oben, danach nach letzter Aktivität; [K]/[L] nach ihrem neuesten Eintrag eingereiht. */
const kanalListe = computed<ListenEintrag[]>(() => {
  const liste: ListenEintrag[] = chat.kanaele.map((k) => ({ art: 'kanal', id: k.id, kanal: k }));
  for (const p of PSEUDOS) {
    const zeit = neueste.value[p][0]?.erstelltAm ?? '';
    let i = liste.findIndex((e) => e.art === 'kanal' && e.kanal.art !== 'Verein' && (e.kanal.letzteZeit ?? '') < zeit);
    if (i < 0) i = liste.length;
    liste.splice(i, 0, { art: 'pseudo', id: p });
  }
  return waehlen.value ? liste : liste.filter((e) => sichtbar(e.id));
});
const anzahlAusgeblendet = computed(() =>
  chat.ausgeblendet.filter((id) => istPseudo(id) || chat.kanaele.some((k) => k.id === id)).length);
const sichtbareKanaele = computed(() => chat.kanaele.filter((k) => sichtbar(k.id)));
const alleUngelesen = computed(() => sichtbareKanaele.value.reduce((s, k) => s + k.ungelesen, 0)
  + PSEUDOS.reduce((s, p) => s + (sichtbar(p) ? pseudoUngelesen(p) : 0), 0));

async function umschalten(id: string, an: boolean) {
  try {
    await chat.sichtbarSetzen(id, an);
    if (an && istPseudo(id)) await vorschauLaden();
    if (!an && id === props.kanalId && istPseudo(id)) await router.push('/chat');
    if (props.kanalId === ALLE) await mischungLaden();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

// ---------- Feed-Ansicht [K], [L] bzw. [O] ----------
const pseudoAnsicht = computed<Pseudo | null>(() => (istPseudo(props.kanalId) ? props.kanalId : null));
const feed = ref<KommentarFeed[]>([]);
const kommentarOffen = ref<{ thema: string; titel: string } | null>(null);
const kommentarTitel = (thema: string) => (thema.startsWith('seite:') ? hilfeAbschnitt(thema.slice(6))?.titel ?? thema : thema);
const istLogbuch = (z: KommentarFeed) => z.thema.startsWith('logbuch:');
const istOrt = (z: KommentarFeed) => z.thema.startsWith('ort:');
const herkunft = (z: KommentarFeed) => (istOrt(z) ? '[O]' : istLogbuch(z) ? '[L]' : '[K]');
const sterneText = (n: number) => '★'.repeat(n) + '☆'.repeat(5 - n);

function feedOeffnen(z: KommentarFeed) {
  if (istOrt(z)) {
    // Der Ort öffnet sich in der Karte des Tidenkalenders.
    void router.push({ path: '/karte', query: { ort: z.thema.slice(4) } });
    return;
  }
  if (istLogbuch(z)) {
    if (auth.hat('boote.lesen') || z.eigener) void router.push(`/boote/${z.thema.slice(8)}`);
    return;
  }
  kommentarOffen.value = { thema: z.thema, titel: kommentarTitel(z.thema) };
}

/** Fotos öffentlicher Logbucheinträge und erstes Foto eines Ort-Eintrags (Objekt-URLs, einmal je Eintrag geladen). */
const logbuchFotos = ref(new Map<string, string>());
function logbuchFotosLaden(zeilen: KommentarFeed[]) {
  for (const z of zeilen) {
    if (istOrt(z) && z.foto && !logbuchFotos.value.has(z.id)) {
      logbuchFotos.value.set(z.id, '');
      api.ortFoto(z.foto).then((b) => logbuchFotos.value.set(z.id, URL.createObjectURL(b))).catch(() => { /* ohne Foto */ });
      continue;
    }
    if (istLogbuch(z) && z.anhang?.startsWith('image/') && !logbuchFotos.value.has(z.id)) {
      logbuchFotos.value.set(z.id, '');
      api.bootLogbuchAnhang(z.id).then((b) => logbuchFotos.value.set(z.id, URL.createObjectURL(b))).catch(() => { /* ohne Foto */ });
    }
  }
}

async function logbuchPdf(z: KommentarFeed) {
  const fenster = window.open('', '_blank');
  try {
    const url = URL.createObjectURL(await api.bootLogbuchAnhang(z.id));
    if (fenster) fenster.location.href = url;
  } catch (e) {
    fenster?.close();
    fehler.value = (e as Error).message;
  }
}

async function feedLaden(runter = true) {
  const p = pseudoAnsicht.value;
  if (!p) return;
  try {
    feed.value = (await api.kommentareAlle(200, p)).slice().reverse();
    neueste.value[p] = feed.value.slice(-50).reverse();
    logbuchFotosLaden(feed.value);
    gesehenMarkieren(p);
    if (runter) await nachUnten();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

function feedNeuerTag(i: number): boolean {
  const a = feed.value[i - 1];
  const b = feed.value[i];
  return !!b && (!a || fmtDatum(a.erstelltAm) !== fmtDatum(b.erstelltAm));
}

// ---------- Mischsicht „Alle gewählten“ ----------
type MischEintrag = { art: 'n'; id: string; zeit: string; n: Nachricht } | { art: 'f'; id: string; zeit: string; f: KommentarFeed };
const mischAnsicht = computed(() => props.kanalId === ALLE);
const misch = ref<MischEintrag[]>([]);
const mischAeltere = ref(true);
const kanalName = (id: string) => chat.kanaele.find((k) => k.id === id)?.name ?? 'Kanal';

function mischSortieren(liste: MischEintrag[]) {
  return liste.sort((a, b) => (a.zeit < b.zeit ? -1 : a.zeit > b.zeit ? 1 : a.id < b.id ? -1 : 1));
}

async function mischungLaden() {
  try {
    const ids = sichtbareKanaele.value.map((k) => k.id);
    const [ns, ks, ls, os] = await Promise.all([
      ids.length ? api.chatMischung(ids) : Promise.resolve([] as Nachricht[]),
      sichtbar(KOMMENTARE) ? api.kommentareAlle(100, KOMMENTARE) : Promise.resolve([] as KommentarFeed[]),
      sichtbar(LOGBUCH) ? api.kommentareAlle(100, LOGBUCH) : Promise.resolve([] as KommentarFeed[]),
      sichtbar(ORTE) ? api.kommentareAlle(100, ORTE).catch(() => [] as KommentarFeed[]) : Promise.resolve([] as KommentarFeed[]),
    ]);
    mischAeltere.value = ns.length >= 100;
    // Kommentare/Logbuch nur so weit zurück wie die geladenen Nachrichten (ältere kommen beim Hochscrollen nicht nach).
    const grenze = mischAeltere.value ? ns[0]?.erstellt ?? '' : '';
    const feeds = [...ks, ...ls, ...os].filter((f) => f.erstelltAm >= grenze);
    misch.value = mischSortieren([
      ...ns.map((n): MischEintrag => ({ art: 'n', id: n.id, zeit: n.erstellt, n })),
      ...feeds.map((f): MischEintrag => ({ art: 'f', id: f.id, zeit: f.erstelltAm, f })),
    ]);
    if (ks.length) neueste.value.kommentare = ks.slice(0, 50);
    if (ls.length) neueste.value.logbuch = ls.slice(0, 50);
    if (os.length) neueste.value.orte = os.slice(0, 50);
    logbuchFotosLaden([...ls, ...os]);
    await nachUnten();
    mischGelesen();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function mischAeltereLaden() {
  const erste = misch.value.find((e) => e.art === 'n');
  if (!erste || laedt.value || !mischAeltere.value) return;
  laedt.value = true;
  const el = verlauf.value;
  const hoeheVorher = el?.scrollHeight ?? 0;
  try {
    const aeltere = await api.chatMischung(sichtbareKanaele.value.map((k) => k.id), erste.id);
    mischAeltere.value = aeltere.length >= 100;
    misch.value = mischSortieren([...aeltere.map((n): MischEintrag => ({ art: 'n', id: n.id, zeit: n.erstellt, n })), ...misch.value]);
    await nextTick();
    if (el) el.scrollTop = el.scrollHeight - hoeheVorher;
  } finally {
    laedt.value = false;
  }
}

/** Was die Mischsicht zeigt, gilt als gelesen: je Kanal bis zur letzten Nachricht, [K]/[L]/[O] bis zum neuesten Eintrag. */
function mischGelesen() {
  const letzte = new Map<string, string>();
  for (const e of misch.value) if (e.art === 'n') letzte.set(e.n.kanalId, e.n.id);
  for (const [kid, nid] of letzte) {
    if (chat.kanaele.find((k) => k.id === kid)?.ungelesen) chat.alsGelesen(kid, nid);
  }
  for (const p of PSEUDOS) if (sichtbar(p)) gesehenMarkieren(p);
}

function mischOeffnen(e: MischEintrag) {
  if (e.art === 'n') void router.push(`/chat/${e.n.kanalId}`);
  else feedOeffnen(e.f);
}

function mischNeuerTag(i: number): boolean {
  const a = misch.value[i - 1];
  const b = misch.value[i];
  return !!b && (!a || fmtDatum(a.zeit) !== fmtDatum(b.zeit));
}

// ---------- Kanal ----------
function amEnde(): boolean {
  const el = verlauf.value;
  return !el || el.scrollHeight - el.scrollTop - el.clientHeight < 80;
}

async function nachUnten() {
  await nextTick();
  if (verlauf.value) verlauf.value.scrollTop = verlauf.value.scrollHeight;
}

function gelesen() {
  const letzte = nachrichten.value.at(-1);
  if (props.kanalId && letzte) chat.alsGelesen(props.kanalId, letzte.id);
}

async function oeffnen() {
  chat.aktiverKanal = props.kanalId ?? null;
  nachrichten.value = [];
  feed.value = [];
  misch.value = [];
  zeigeMitglieder.value = false;
  fehler.value = '';
  if (!props.kanalId) return;
  if (pseudoAnsicht.value || mischAnsicht.value) {
    chat.aktiverKanal = null;
    if (mischAnsicht.value) await mischungLaden();
    else await feedLaden();
    return;
  }
  try {
    nachrichten.value = await api.nachrichten(props.kanalId);
    aeltereVorhanden.value = nachrichten.value.length >= 50;
    await nachUnten();
    gelesen();
    if (typeof route.query.nachricht === 'string') await zurNachricht(route.query.nachricht);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

/** Aus der Karte im Tidenkalender (/chat/<kanal>?nachricht=<id>): ältere Seiten nachladen, bis die Nachricht da ist, dann hinscrollen. */
const hervorgehoben = ref<string | null>(null);
async function zurNachricht(id: string) {
  for (let i = 0; i < 20 && !nachrichten.value.some((n) => n.id === id) && aeltereVorhanden.value; i++) await aeltereLaden();
  if (!nachrichten.value.some((n) => n.id === id)) return;
  hervorgehoben.value = id;
  await nextTick();
  document.getElementById(`n-${id}`)?.scrollIntoView({ block: 'center' });
  setTimeout(() => {
    if (hervorgehoben.value === id) hervorgehoben.value = null;
  }, 4000);
}
watch(() => route.query.nachricht, (id) => {
  // Nur im schon geöffneten Kanal; beim Kanalwechsel erledigt das oeffnen().
  if (typeof id === 'string' && nachrichten.value[0]?.kanalId === props.kanalId) void zurNachricht(id);
});

async function aeltereLaden() {
  const erste = nachrichten.value[0];
  if (!props.kanalId || !erste || laedt.value || !aeltereVorhanden.value) return;
  laedt.value = true;
  const el = verlauf.value;
  const hoeheVorher = el?.scrollHeight ?? 0;
  try {
    const aeltere = await api.nachrichten(props.kanalId, erste.id);
    aeltereVorhanden.value = aeltere.length >= 50;
    nachrichten.value = [...aeltere, ...nachrichten.value];
    await nextTick();
    if (el) el.scrollTop = el.scrollHeight - hoeheVorher;
  } finally {
    laedt.value = false;
  }
}

function beimScrollen() {
  if (!verlauf.value || verlauf.value.scrollTop >= 60) return;
  if (mischAnsicht.value) void mischAeltereLaden();
  else void aeltereLaden();
}

// ---------- [B] eigenes Boot, [P] eigene Position ----------
/** Boote, für die ich Logbuch schreibe; das zuletzt benutzte steht oben. */
const meineBoote = ref<ZugeordnetesBoot[]>([]);
const bootId = ref<string | null>(null);
const position = ref<Standort | null>(null);
const positionLaedt = ref(false);
const gewaehltesBoot = computed(() => meineBoote.value.find((b) => b.id === bootId.value) ?? null);

/** „an Bord“ am gewählten Boot: einsteigen (mit [P]-Position, falls gesetzt) bzw. aussteigen. */
async function bordUmschalten() {
  const b = gewaehltesBoot.value;
  if (!b) return;
  if (b.anBord && !window.confirm(`Von Bord der „${b.name}“ gehen?`)) return;
  fehler.value = '';
  const s = { breite: position.value?.breite ?? null, laenge: position.value?.laenge ?? null };
  try {
    if (b.anBord) await api.aussteigen(b.id, s);
    else await api.einsteigen(b.id, s);
    meineBoote.value = await api.booteZugeordnet();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

function bootUmschalten() {
  bootId.value = bootId.value ? null : meineBoote.value[0]?.id ?? null;
}

async function positionUmschalten() {
  if (position.value) {
    position.value = null;
    return;
  }
  fehler.value = '';
  positionLaedt.value = true;
  try {
    position.value = await standortBestimmen();
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    positionLaedt.value = false;
  }
}

/** Gewählte Fotos und Dokumente für die nächste Nachricht (Fotos werden beim Senden verkleinert, ohne GPS-Daten). */
const dateien = ref<File[]>([]);
const dateiWahl = ref<HTMLInputElement | null>(null);
const sendetDateien = ref(false);
const MAX_DATEI = 10_000_000;
const MAX_DATEIEN = 10;

// Aufnahmezeit und GPS aus den gewählten Fotos (EXIF, vor dem Verkleinern gelesen); beides einzeln übernehmbar.
const fotoInfo = ref(new Map<File, FotoDaten>());
const fotoZeitUebernehmen = ref(true);
const fotoPositionUebernehmen = ref(true);
/** Erstes gewähltes Foto mit Aufnahmezeit oder Position. */
const fotoQuelle = computed(() => {
  for (const f of dateien.value) {
    const d = fotoInfo.value.get(f);
    if (d && (d.aufnahme || (d.breite !== null && d.laenge !== null))) return { datei: f, daten: d };
  }
  return null;
});
/** Fotos ohne verwertbare Angaben – Hinweis, warum nichts angeboten wird. */
const fotosOhneDaten = computed(() => fotoQuelle.value ? [] : dateien.value.filter((f) => {
  const d = fotoInfo.value.get(f);
  return f.type.startsWith('image/') && d && !d.aufnahme && d.breite === null;
}));
const fotoPosition = computed(() => {
  const d = fotoQuelle.value?.daten;
  return fotoPositionUebernehmen.value && d && d.breite !== null && d.laenge !== null ? { breite: d.breite, laenge: d.laenge } : null;
});
/** Kein Foto mit Position, aber mindestens eines mit genulltem GPS-Block (Android hat den Ort entfernt). */
const ortEntfernt = computed(() => !fotoPosition.value && dateien.value.some((f) => fotoInfo.value.get(f)?.ortEntfernt));
const fotoZeit = computed(() => (fotoZeitUebernehmen.value ? fotoQuelle.value?.daten.aufnahme ?? null : null));

async function fotosPruefen(neu: File[]) {
  for (const f of neu.filter((x) => x.type.startsWith('image/'))) {
    const d = await fotoDatenLesen(f);
    fotoInfo.value = new Map(fotoInfo.value).set(f, d);
  }
}

function dateienGewaehlt(e: Event) {
  const input = e.target as HTMLInputElement;
  const neu = [...(input.files ?? [])];
  input.value = '';
  fehler.value = '';
  // Fotos werden verkleinert – nur Dokumente vorab auf die Größe prüfen.
  const zuGross = neu.filter((f) => !f.type.startsWith('image/') && f.size > MAX_DATEI);
  if (zuGross.length) fehler.value = `Zu groß (höchstens 10 MB): ${zuGross.map((f) => f.name).join(', ')}`;
  const quelleVorher = fotoQuelle.value;
  dateien.value = [...dateien.value, ...neu.filter((f) => !zuGross.includes(f))].slice(0, MAX_DATEIEN);
  void fotosPruefen(neu).then(() => {
    // Neues Foto mit Angaben: Übernahme wieder vorschlagen.
    if (!quelleVorher && fotoQuelle.value) {
      fotoZeitUebernehmen.value = true;
      fotoPositionUebernehmen.value = true;
    }
  });
}

const kannSenden = computed(() => (!!text.value.trim() || !!position.value || dateien.value.length > 0) && !sendetDateien.value);

async function senden() {
  const t = text.value.trim();
  if (!kannSenden.value || !props.kanalId) return;
  fehler.value = '';
  const boot = bootId.value;
  // Position aus dem Foto (wenn übernommen) geht der eigenen [P]-Position vor.
  const pos = fotoPosition.value ?? position.value;
  const aufnahmeZeit = fotoZeit.value;
  const gewaehlt = dateien.value;
  try {
    sendetDateien.value = gewaehlt.length > 0;
    const anhaenge = await Promise.all(gewaehlt.map(async (f) => {
      const d = await dateiAlsBase64(f);
      return { daten: d.daten, dateiname: d.name };
    }));
    text.value = '';
    dateien.value = [];
    const n = await api.senden(props.kanalId, t, { bootId: boot, breite: pos?.breite ?? null, laenge: pos?.laenge ?? null, anhaenge,
      aufnahmeZeit });
    fotoInfo.value = new Map();
    // Die eigene Nachricht kommt auch über den Hub; doppelte vermeiden.
    if (!nachrichten.value.some((x) => x.id === n.id)) nachrichten.value.push(n);
    // Position gilt für eine Nachricht; das Boot bleibt gewählt und rückt in der Auswahl nach oben.
    position.value = null;
    if (boot) meineBoote.value = [...meineBoote.value.filter((b) => b.id === boot), ...meineBoote.value.filter((b) => b.id !== boot)];
    await nachUnten();
  } catch (e) {
    text.value = t;
    dateien.value = gewaehlt;
    fehler.value = (e as Error).message;
  } finally {
    sendetDateien.value = false;
  }
}

function tastatur(e: KeyboardEvent) {
  if (e.key === 'Enter' && !e.shiftKey) {
    e.preventDefault();
    void senden();
  }
}

async function loeschen(n: Nachricht) {
  const fremd = n.kontoId !== auth.konto?.id;
  if (!window.confirm(fremd ? 'Beitrag endgültig entfernen (z. B. weil gesetzlich vorgeschrieben)? Text und Anhänge werden gelöscht; im Kanal steht „Von der Administration entfernt“.' : 'Nachricht löschen?')) return;
  await api.nachrichtLoeschen(n.id).catch((e) => (fehler.value = (e as Error).message));
}

let suchTimer: ReturnType<typeof setTimeout> | undefined;
watch(suche, (s) => {
  clearTimeout(suchTimer);
  suchTimer = setTimeout(async () => (treffer.value = await api.personen(s).catch(() => [])), 200);
});

async function direkt(p: Person) {
  const k = await api.direkt(p.kontoId);
  zeigeSuche.value = false;
  suche.value = '';
  await chat.ladeKanaele();
  await router.push(`/chat/${k.id}`);
}

// Neuer Tag im Verlauf → Datumszeile.
function neuerTag(i: number): boolean {
  const a = nachrichten.value[i - 1];
  const b = nachrichten.value[i];
  return !!b && (!a || fmtDatum(a.erstellt) !== fmtDatum(b.erstellt));
}

const abmelden: Array<() => void> = [];
onMounted(() => {
  abmelden.push(chat.onNachricht(async (n) => {
    if (mischAnsicht.value) {
      if (!sichtbar(n.kanalId) || misch.value.some((e) => e.id === n.id)) return;
      const unten = amEnde();
      misch.value.push({ art: 'n', id: n.id, zeit: n.erstellt, n });
      if (unten || n.kontoId === auth.konto?.id) await nachUnten();
      if (document.visibilityState === 'visible') chat.alsGelesen(n.kanalId, n.id);
      return;
    }
    if (n.kanalId !== props.kanalId || nachrichten.value.some((x) => x.id === n.id)) return;
    const unten = amEnde();
    nachrichten.value.push(n);
    if (unten || n.kontoId === auth.konto?.id) await nachUnten();
    if (document.visibilityState === 'visible') gelesen();
  }));
  abmelden.push(chat.onGeaendert((x) => {
    if (x.kanalId === props.kanalId) void neuLaden();
    else if (mischAnsicht.value) void mischungLaden();
  }));
  abmelden.push(chat.onReaktion((x) => {
    const n = nachrichten.value.find((m) => m.id === x.id)
      ?? misch.value.flatMap((e) => (e.art === 'n' && e.n.id === x.id ? [e.n] : []))[0];
    if (n) n.reaktionen = x.reaktionen;
  }));
  abmelden.push(chat.onGeloescht((x) => {
    const n = nachrichten.value.find((m) => m.id === x.id)
      ?? misch.value.flatMap((e) => (e.art === 'n' && e.n.id === x.id ? [e.n] : []))[0];
    if (n) {
      n.geloescht = true;
      n.text = '';
    }
  }));
  void chat.ladeKanaele().then(vorschauLaden);
  api.booteZugeordnet().then((b) => (meineBoote.value = b)).catch(() => { /* ohne Bootsmodul: kein [B] */ });
});
onUnmounted(() => {
  abmelden.forEach((f) => f());
  chat.aktiverKanal = null;
});

watch(() => props.kanalId, oeffnen, { immediate: true });
</script>

<template>
  <div class="container chat" :class="{ 'kanal-offen': !!kanalId }">
    <aside class="kanaele card">
      <div class="row" style="margin-bottom: .5rem">
        <h2 style="margin: 0">Chat<SeitenKnoepfe /></h2>
        <span class="spacer"></span>
        <button class="btn small secondary" type="button" title="Neuen Kanal anlegen – du moderierst ihn"
          @click="neuerKanal = neuerKanal ? null : { name: '', suche: '', treffer: [], leute: [] }">+ Kanal</button>
        <button class="btn small secondary" type="button" @click="zeigeSuche = !zeigeSuche">+ Direkt</button>
      </div>
      <form v-if="neuerKanal" class="neuer-kanal small" @submit.prevent="kanalAnlegen">
        <input v-model="neuerKanal.name" maxlength="80" placeholder="Name des Kanals" aria-label="Name des Kanals" required />
        <input v-model="neuerKanal.suche" placeholder="Mitglieder hinzufügen – Name suchen …" aria-label="Mitglieder suchen" />
        <ul v-if="neuerKanal.treffer.length" class="liste">
          <li v-for="p in neuerKanal.treffer" :key="p.kontoId">
            <button class="link" type="button" @click="neuerKanal.leute.push(p); neuerKanal.suche = ''">+ {{ p.name }}</button>
          </li>
        </ul>
        <div v-if="neuerKanal.leute.length" class="row" style="flex-wrap: wrap; gap: .25rem">
          <span v-for="(p, i) in neuerKanal.leute" :key="p.kontoId" class="tag">{{ p.name }}
            <button type="button" class="link" :aria-label="`${p.name} entfernen`" @click="neuerKanal.leute.splice(i, 1)">×</button></span>
        </div>
        <p class="muted" style="margin: .2rem 0">Du moderierst den Kanal und kannst weitere Moderatoren benennen. Es gelten die
          <RouterLink to="/nutzungsbedingungen">Nutzungsbedingungen</RouterLink>.</p>
        <p v-if="bedingungenOffen" class="small"><button type="button" class="link" :disabled="bedingungenLaeuft" @click="bedingungenAnnehmen">
          Nutzungsbedingungen annehmen</button> – nötig, bevor du einen Kanal anlegst.</p>
        <div class="row" style="gap: .3rem">
          <button class="btn small" type="submit" :disabled="!neuerKanal.name.trim() || bedingungenOffen">Anlegen</button>
          <button class="btn small secondary" type="button" @click="neuerKanal = null">Abbrechen</button>
        </div>
      </form>
      <div v-if="zeigeSuche" class="field">
        <input v-model="suche" placeholder="Person suchen …" autofocus />
        <ul class="liste small">
          <li v-for="p in treffer" :key="p.kontoId"><button class="link" type="button" @click="direkt(p)">{{ p.name }}</button></li>
        </ul>
      </div>
      <p v-if="!chat.verbunden" class="small muted">⚠ Keine Live-Verbindung – Nachrichten werden beim Öffnen geladen.</p>
      <div class="row waehlen-kopf">
        <button class="link small" type="button" :aria-pressed="waehlen" @click="waehlen = !waehlen">
          {{ waehlen ? 'Fertig' : 'Kanäle wählen' }}</button>
        <span v-if="!waehlen && anzahlAusgeblendet" class="small muted">{{ anzahlAusgeblendet }} ausgeblendet</span>
        <span v-if="waehlen" class="small muted">Häkchen = in Liste und „Alle gewählten“</span>
      </div>
      <ul class="liste">
        <li v-if="!waehlen" :class="{ aktiv: mischAnsicht }">
          <RouterLink :to="`/chat/${ALLE}`" class="kanal-link">
            <span class="row" style="gap: .4rem">
              <strong>Alle gewählten</strong>
              <span class="tag" style="margin: 0">Mischsicht</span>
              <span class="spacer"></span>
              <span v-if="alleUngelesen" class="badge">{{ alleUngelesen }}</span>
            </span>
            <span class="small muted vorschau">Alle eingeblendeten Kanäle in zeitlicher Folge</span>
          </RouterLink>
        </li>
        <li v-for="e in kanalListe" :key="e.id" :class="{ aktiv: e.id === kanalId, aus: !sichtbar(e.id) }">
          <div class="row eintrag">
            <input v-if="waehlen" type="checkbox" :checked="sichtbar(e.id)"
              :aria-label="`${e.art === 'kanal' ? e.kanal.name : PSEUDO[e.id].name} einblenden`"
              @change="umschalten(e.id, ($event.target as HTMLInputElement).checked)" />
            <RouterLink v-if="e.art === 'pseudo'" :to="`/chat/${e.id}`" class="kanal-link">
              <span class="row" style="gap: .4rem">
                <strong>{{ PSEUDO[e.id].name }}</strong>
                <span class="tag" style="margin: 0">{{ PSEUDO[e.id].kurz }}</span>
                <span class="spacer"></span>
                <span v-if="sichtbar(e.id) && pseudoUngelesen(e.id)" class="badge">{{ pseudoUngelesen(e.id) }}</span>
              </span>
              <span class="small muted vorschau">
                <template v-if="neueste[e.id][0]">{{ fmtRelativ(neueste[e.id][0]!.erstelltAm) }} · {{ neueste[e.id][0]!.autor }}:
                  {{ neueste[e.id][0]!.text || '📷 Foto' }}</template>
                <template v-else>{{ PSEUDO[e.id].leer }}</template>
              </span>
            </RouterLink>
            <RouterLink v-else :to="`/chat/${e.kanal.id}`" class="kanal-link">
              <span class="row" style="gap: .4rem">
                <strong>{{ e.kanal.name }}</strong>
                <span class="tag" style="margin: 0">{{ ARTEN[e.kanal.art] }}</span>
                <span v-if="e.kanal.inaktiv" class="tag bad" style="margin: 0">inaktiv</span>
                <span v-if="e.kanal.moderator && e.kanal.art !== 'Direkt'" title="Du moderierst diesen Kanal">🛡</span>
                <span class="spacer"></span>
                <span v-if="e.kanal.ungelesen && sichtbar(e.id)" class="badge">{{ e.kanal.ungelesen }}</span>
              </span>
              <span v-if="e.kanal.letzteNachricht" class="small muted vorschau">
                {{ e.kanal.letzteZeit ? fmtRelativ(e.kanal.letzteZeit) : '' }} · {{ e.kanal.letzterAutor }}: {{ e.kanal.letzteNachricht }}
              </span>
            </RouterLink>
          </div>
        </li>
      </ul>
    </aside>

    <section class="verlauf-box card">
      <template v-if="pseudoAnsicht">
        <header class="row verlauf-kopf">
          <RouterLink to="/chat" class="zurueck">←</RouterLink>
          <strong>{{ PSEUDO[pseudoAnsicht].name }}</strong> <span class="tag" style="margin: 0">{{ PSEUDO[pseudoAnsicht].kurz }}</span>
          <span class="spacer"></span>
          <button class="link small" type="button" @click="feedLaden()">aktualisieren</button>
        </header>
        <div ref="verlauf" class="verlauf">
          <p v-if="feed.length >= 200" class="small muted" style="text-align: center">Die letzten 200 Einträge</p>
          <template v-for="(z, i) in feed" :key="z.id">
            <div v-if="feedNeuerTag(i)" class="tag-trenner small muted">{{ fmtDatum(z.erstelltAm) }}</div>
            <div class="nachricht kommentar" :class="{ eigene: z.eigener }" role="button" tabindex="0"
              @click="feedOeffnen(z)" @keydown.enter="feedOeffnen(z)">
              <div class="kopf small">
                <PortraitKreis :name="z.autor" :konto-id="z.kontoId" :groesse="22" /> <strong>{{ z.autor }}</strong> <span class="muted">{{ fmtZeit(z.erstelltAm) }}</span>
              </div>
              <div v-if="istOrt(z)" class="small muted">zu „{{ z.ort }}“ ({{ z.kategorie }})<template v-if="z.boot"> · ⛵ {{ z.boot }}</template></div>
              <div v-else-if="istLogbuch(z)" class="small muted">im Logbuch „{{ z.boot }}“</div>
              <div v-else class="small muted">{{ z.antwort ? 'Antwort zu' : 'zu' }} „{{ kommentarTitel(z.thema) }}“</div>
              <div v-if="z.sterne !== null && z.sterne !== undefined" class="sterne" :title="`${z.sterne} von 5 Sternen`">{{ sterneText(z.sterne) }}</div>
              <div v-if="z.text" class="text">{{ z.text }}</div>
              <div v-if="z.aufnahmeZeit || z.breite !== null" class="small muted">
                <template v-if="z.aufnahmeZeit">📷 {{ fmtDatum(z.aufnahmeZeit) }} {{ fmtZeit(z.aufnahmeZeit) }} </template>
                <a v-if="z.breite !== null && z.laenge !== null" :href="kartenLink(z.breite, z.laenge)" target="_blank" rel="noopener"
                  @click.stop>📍 {{ positionText(z.breite, z.laenge) }}</a>
              </div>
              <img v-if="logbuchFotos.get(z.id)" :src="logbuchFotos.get(z.id)" class="logbuch-foto" :alt="istOrt(z) ? 'Foto zum Ort' : 'Foto zum Logbucheintrag'" />
              <div v-if="istOrt(z) && (z.fotos ?? 0) > 1" class="small muted">+ {{ (z.fotos ?? 0) - 1 }} weitere Fotos</div>
              <button v-else-if="z.anhang === 'application/pdf'" type="button" class="link small" @click.stop="logbuchPdf(z)">📎 PDF ansehen</button>
            </div>
          </template>
          <p v-if="feed.length === 0" class="muted" style="text-align: center">Noch keine Einträge.</p>
        </div>
        <div v-if="fehler" class="alert error">{{ fehler }}</div>
        <p class="small muted eingabe">
          <template v-if="pseudoAnsicht === 'kommentare'">Ein Klick auf einen Kommentar öffnet das Gespräch zum Beantworten.</template>
          <template v-else-if="pseudoAnsicht === 'orte'">Einträge zu markierten Orten (öffentliche und deine privaten). Ein Klick öffnet den Ort in
            der Karte des Tidenkalenders – dort schreibst du weitere Einträge.</template>
          <template v-else>Öffentliche Logbucheinträge der Boote. Ein Klick führt zum Boot, wenn du es sehen darfst.</template>
        </p>
      </template>
      <template v-else-if="mischAnsicht">
        <header class="row verlauf-kopf">
          <RouterLink to="/chat" class="zurueck">←</RouterLink>
          <strong>Alle gewählten</strong>
          <span class="spacer"></span>
          <button class="link small" type="button" @click="mischungLaden()">aktualisieren</button>
        </header>
        <div ref="verlauf" class="verlauf" @scroll="beimScrollen">
          <template v-for="(e, i) in misch" :key="e.id">
            <div v-if="mischNeuerTag(i)" class="tag-trenner small muted">{{ fmtDatum(e.zeit) }}</div>
            <div v-if="e.art === 'n'" class="nachricht kommentar" :class="{ eigene: e.n.kontoId === auth.konto?.id }" role="button" tabindex="0"
              :title="`${kanalName(e.n.kanalId)} öffnen`" @click="mischOeffnen(e)" @keydown.enter="mischOeffnen(e)">
              <div class="kopf small">
                <PortraitKreis :name="e.n.autor" :konto-id="e.n.kontoId" :groesse="22" /> <strong>{{ e.n.autor }}</strong>
                <span class="muted">{{ fmtZeit(e.n.erstellt) }}</span>
                <span class="tag herkunft">{{ kanalName(e.n.kanalId) }}</span>
              </div>
              <div v-if="e.n.geloescht" class="text muted"><em>Nachricht gelöscht</em></div>
              <template v-else>
                <div v-if="e.n.text" class="text">{{ e.n.text }}</div>
                <div v-if="e.n.bootName || e.n.breite !== null" class="small muted zusatz">
                  <template v-if="e.n.bootName">⛵ {{ e.n.bootName }}</template>
                  <a v-if="e.n.breite !== null && e.n.laenge !== null" :href="kartenLink(e.n.breite, e.n.laenge)" target="_blank" rel="noopener"
                    @click.stop>📍 {{ positionText(e.n.breite, e.n.laenge) }}</a>
                </div>
                <ChatAnhaenge v-if="e.n.anhaenge?.length" :anhaenge="e.n.anhaenge" />
              </template>
            </div>
            <div v-else class="nachricht kommentar" :class="{ eigene: e.f.eigener }" role="button" tabindex="0"
              @click="mischOeffnen(e)" @keydown.enter="mischOeffnen(e)">
              <div class="kopf small">
                <PortraitKreis :name="e.f.autor" :konto-id="e.f.kontoId" :groesse="22" /> <strong>{{ e.f.autor }}</strong>
                <span class="muted">{{ fmtZeit(e.f.erstelltAm) }}</span>
                <span class="tag herkunft">{{ herkunft(e.f) }}</span>
              </div>
              <div v-if="istOrt(e.f)" class="small muted">zu „{{ e.f.ort }}“ ({{ e.f.kategorie }})<template v-if="e.f.boot"> · ⛵ {{ e.f.boot }}</template></div>
              <div v-else-if="istLogbuch(e.f)" class="small muted">im Logbuch „{{ e.f.boot }}“</div>
              <div v-else class="small muted">{{ e.f.antwort ? 'Antwort zu' : 'zu' }} „{{ kommentarTitel(e.f.thema) }}“</div>
              <div v-if="e.f.sterne !== null && e.f.sterne !== undefined" class="sterne" :title="`${e.f.sterne} von 5 Sternen`">{{ sterneText(e.f.sterne) }}</div>
              <div v-if="e.f.text" class="text">{{ e.f.text }}</div>
              <div v-if="e.f.aufnahmeZeit || e.f.breite !== null" class="small muted">
                <template v-if="e.f.aufnahmeZeit">📷 {{ fmtDatum(e.f.aufnahmeZeit) }} {{ fmtZeit(e.f.aufnahmeZeit) }} </template>
                <a v-if="e.f.breite !== null && e.f.laenge !== null" :href="kartenLink(e.f.breite, e.f.laenge)" target="_blank" rel="noopener"
                  @click.stop>📍 {{ positionText(e.f.breite, e.f.laenge) }}</a>
              </div>
              <img v-if="logbuchFotos.get(e.f.id)" :src="logbuchFotos.get(e.f.id)" class="logbuch-foto" :alt="istOrt(e.f) ? 'Foto zum Ort' : 'Foto zum Logbucheintrag'" />
              <button v-else-if="e.f.anhang === 'application/pdf'" type="button" class="link small" @click.stop="logbuchPdf(e.f)">📎 PDF ansehen</button>
            </div>
          </template>
          <p v-if="misch.length === 0" class="muted" style="text-align: center">Nichts eingeblendet oder noch keine Nachrichten.</p>
        </div>
        <div v-if="fehler" class="alert error">{{ fehler }}</div>
        <p class="small muted eingabe">Zum Antworten auf einen Eintrag tippen – er öffnet seinen Kanal bzw. das Gespräch.
          Was hier erscheint, legst du mit „Kanäle wählen“ fest.</p>
      </template>
      <template v-else-if="kanal">
        <header class="row verlauf-kopf">
          <RouterLink to="/chat" class="zurueck">←</RouterLink>
          <strong>{{ kanal.name }}</strong>
          <span class="spacer"></span>
          <RouterLink v-if="kanal.art === 'Event' && kanal.bezugId" :to="`/termine/${kanal.bezugId}`" class="small">Zum Termin</RouterLink>
          <RouterLink v-if="kanal.art === 'System' && (auth.hat('system.protokoll') || auth.hat('system.benutzer'))" to="/verwaltung/sicherheit" class="small">Sperren unter Verwaltung → Sicherheit</RouterLink>
          <button class="link small" type="button" @click="zeigeMitglieder = !zeigeMitglieder">{{ istModerator ? '🛡 Mitglieder & Moderation' : 'Mitglieder' }}</button>
        </header>
        <KanalPanel v-if="zeigeMitglieder && kanalId" :kanal-id="kanalId" @geaendert="chat.ladeKanaele()"
          @verlassen="zeigeMitglieder = false; chat.ladeKanaele().then(() => router.push('/chat'))" />
        <div ref="verlauf" class="verlauf" @scroll="beimScrollen">
          <p v-if="!aeltereVorhanden && nachrichten.length" class="small muted" style="text-align: center">Anfang des Kanals</p>
          <template v-for="(n, i) in nachrichten" :key="n.id">
            <div v-if="neuerTag(i)" class="tag-trenner small muted">{{ fmtDatum(n.erstellt) }}</div>
            <div :id="`n-${n.id}`" class="nachricht" :class="{ eigene: n.kontoId === auth.konto?.id, hervor: hervorgehoben === n.id }">
              <div class="kopf small">
                <PortraitKreis :name="n.autor" :konto-id="n.kontoId" :groesse="22" /> <strong>{{ n.autor }}</strong> <span class="muted">{{ fmtZeit(n.erstellt) }}</span>
                <span v-if="n.ausgeblendet && !n.geloescht" class="tag bad" :title="AUSBLEND_GRUENDE[n.grund ?? ''] ?? ''">ausgeblendet</span>
                <span class="spacer"></span>
                <template v-if="!n.geloescht && istModerator">
                  <button v-if="n.ausgeblendet" class="link small" type="button" @click="ausblenden(n, null)">einblenden</button>
                  <select v-else-if="ausblendWahl === n.id" class="grund" aria-label="Grund für das Ausblenden" value=""
                    @change="ausblenden(n, ($event.target as HTMLSelectElement).value as AusblendGrund)" @blur="ausblendWahl = null">
                    <option value="" disabled>Grund …</option>
                    <option v-for="(t, k) in AUSBLEND_GRUENDE" :key="k" :value="k">{{ t }}</option>
                  </select>
                  <button v-else class="link small" type="button" title="Beitrag ausblenden (Verstoß gegen die Nutzungsbedingungen)"
                    @click="ausblendWahl = n.id">ausblenden</button>
                </template>
                <button v-if="!n.geloescht && (n.kontoId === auth.konto?.id || istAdmin)" class="link loeschen"
                  type="button" :title="n.kontoId === auth.konto?.id ? 'Löschen' : 'Endgültig entfernen (Administration)'" @click="loeschen(n)">×</button>
              </div>
              <div v-if="n.geloescht" class="text muted"><em>{{ n.adminEntfernt ? 'Von der Administration entfernt' : 'Nachricht gelöscht' }}</em></div>
              <div v-else-if="n.ausgeblendet && !n.text && !n.anhaenge?.length" class="text muted">
                <em>🚫 Von der Moderation ausgeblendet – {{ AUSBLEND_GRUENDE[n.grund ?? ''] ?? 'Verstoß gegen die Nutzungsbedingungen' }}</em></div>
              <template v-else>
                <p v-if="n.ausgeblendet" class="small muted" style="margin: 0"><em>Für andere ausgeblendet – {{ AUSBLEND_GRUENDE[n.grund ?? ''] }}</em></p>
                <div v-if="n.text" class="text">{{ n.text }}</div>
                <div v-if="n.bootName || n.breite !== null || n.aufnahmeZeit" class="small muted zusatz">
                  <template v-if="n.bootName">⛵ <RouterLink v-if="n.kontoId === auth.konto?.id && n.bootId" :to="`/boote/${n.bootId}`">{{ n.bootName }}</RouterLink>
                    <template v-else>{{ n.bootName }}</template></template>
                  <a v-if="n.breite !== null && n.laenge !== null" :href="kartenLink(n.breite, n.laenge)" target="_blank" rel="noopener">📍 {{ positionText(n.breite, n.laenge) }}</a>
                  <span v-if="n.aufnahmeZeit" title="Aufnahmezeit des Fotos">📷 {{ fmtDatum(n.aufnahmeZeit) }} {{ fmtZeit(n.aufnahmeZeit) }}</span>
                </div>
                <ChatAnhaenge v-if="n.anhaenge?.length" :anhaenge="n.anhaenge" :moderator="istModerator" @geaendert="neuLaden" />
                <ChatReaktionen :nachricht="n" :aktiv="!n.ausgeblendet && !kanal.inaktiv" />
              </template>
            </div>
          </template>
          <p v-if="nachrichten.length === 0" class="muted" style="text-align: center">Noch keine Nachrichten.</p>
        </div>
        <div v-if="fehler" class="alert error">{{ fehler }}</div>
        <p v-if="kanal.inaktiv" class="small muted eingabe">Dieser Kanal ist inaktiv – lesen geht weiter, neue Nachrichten nicht.</p>
        <div v-else-if="bedingungenOffen" class="alert info bedingungen">
          <p style="margin: 0 0 .4rem"><strong>Bevor du schreibst:</strong> Im Chat gelten die
            <RouterLink to="/nutzungsbedingungen" target="_blank">Nutzungsbedingungen ↗</RouterLink> – keine Hassrede, keine rechtswidrigen
            Inhalte in Text, Bild oder Ton, keine fremden Fotos oder Texte ohne Erlaubnis. Moderatoren können Beiträge ausblenden.</p>
          <button type="button" class="btn small" :disabled="bedingungenLaeuft" @click="bedingungenAnnehmen">Gelesen und angenommen</button>
        </div>
        <template v-else>
          <div class="zusatz-wahl row small">
            <button v-if="meineBoote.length" type="button" class="umschalter" :class="{ an: bootId }" :aria-pressed="!!bootId"
              title="[B] Eigenes Boot mitsenden – die Nachricht steht zusätzlich privat in dessen Logbuch" @click="bootUmschalten">[B] ⛵</button>
            <select v-if="bootId && meineBoote.length > 1" v-model="bootId" aria-label="Boot" class="boot-wahl">
              <option v-for="b in meineBoote" :key="b.id" :value="b.id">{{ b.name }}{{ b.fremdboot ? ' (vereinsfremd)' : '' }}</option>
            </select>
            <span v-else-if="gewaehltesBoot" class="muted">{{ gewaehltesBoot.name }}</span>
            <button v-if="gewaehltesBoot && !gewaehltesBoot.bordAus" type="button" class="umschalter" :class="{ an: gewaehltesBoot.anBord }" :aria-pressed="gewaehltesBoot.anBord"
              :title="gewaehltesBoot.anBord ? 'Du bist an Bord – Klick: aussteigen' : 'Klick: an Bord gehen (mit Position, wenn [P] an ist)'"
              @click="bordUmschalten">{{ gewaehltesBoot.anBord ? '✓ an Bord' : 'an Bord' }}</button>
            <button type="button" class="umschalter" :class="{ an: position }" :aria-pressed="!!position" :disabled="positionLaedt"
              title="[P] Eigene Position (GPS) mitsenden" @click="positionUmschalten">{{ positionLaedt ? '[P] …' : '[P] 📍' }}</button>
            <a v-if="position" :href="kartenLink(position.breite, position.laenge)" target="_blank" rel="noopener" class="muted">
              {{ positionText(position.breite, position.laenge) }}</a><span v-if="position" class="muted">±{{ position.genauigkeit }} m</span>
            <button type="button" class="umschalter" :class="{ an: dateien.length }" title="Fotos oder Dokumente anhängen" @click="dateiWahl?.click()">📎</button>
            <input ref="dateiWahl" type="file" multiple hidden
              accept="image/*,.pdf,.docx,.xlsx,.pptx,.odt,.ods,.odp,.txt,.csv,.gpx,.kml,.kmz,.zip" @change="dateienGewaehlt" />
            <span v-if="gewaehltesBoot" class="muted">→ auch privat ins Logbuch</span>
          </div>
          <div v-if="dateien.length" class="row small gewaehlt">
            <span v-for="(f, i) in dateien" :key="i" class="tag">📎 {{ f.name }}
              <button type="button" class="link" :title="`${f.name} entfernen`" @click="dateien.splice(i, 1)">×</button></span>
            <span v-if="sendetDateien" class="muted">wird hochgeladen …</span>
          </div>
          <div v-if="fotoQuelle" class="row small foto-daten">
            <span class="muted">Aus {{ fotoQuelle.datei.name }} übernehmen:</span>
            <label v-if="fotoQuelle.daten.aufnahme" class="check">
              <input v-model="fotoZeitUebernehmen" type="checkbox" /> 📷 Aufnahme {{ fmtDatum(fotoQuelle.daten.aufnahme) }} {{ fmtZeit(fotoQuelle.daten.aufnahme) }}
            </label>
            <label v-if="fotoQuelle.daten.breite !== null && fotoQuelle.daten.laenge !== null" class="check">
              <input v-model="fotoPositionUebernehmen" type="checkbox" /> 📍 Position {{ positionText(fotoQuelle.daten.breite, fotoQuelle.daten.laenge) }}
              <a :href="kartenLink(fotoQuelle.daten.breite, fotoQuelle.daten.laenge)" target="_blank" rel="noopener">Karte</a>
              <span v-if="position && fotoPositionUebernehmen" class="muted">(statt [P])</span>
            </label>
          </div>
          <p v-else-if="fotosOhneDaten.length && !ortEntfernt" class="small muted foto-daten">
            Im Foto stehen keine Aufnahmezeit und Position (oder das Handy hat sie beim Auswählen entfernt).
          </p>
          <p v-if="ortEntfernt" class="small muted foto-daten">
            📍 Die Position hat das Handy beim Auswählen aus dem Foto entfernt – im Original ist sie noch. Es kann helfen, das Foto über
            „Dateien“ bzw. „Eigene Dateien“ statt über die Galerie zu wählen; sonst [P] für den aktuellen Standort.<template v-if="inApp"> In der App: unter Einstellungen → Apps → Verein → Berechtigungen „Fotos“ auf „Alle zulassen“ stellen.</template>
          </p>
          <form class="eingabe" @submit.prevent="senden">
            <textarea v-model="text" rows="2" maxlength="4000" placeholder="Nachricht … (Enter sendet, Umschalt+Enter neue Zeile)" @keydown="tastatur"></textarea>
            <button class="btn" type="submit" :disabled="!kannSenden">Senden</button>
          </form>
        </template>
      </template>
      <p v-else class="muted">Wähle links einen Kanal.</p>
      <KommentarDialog v-if="kommentarOffen" :thema="kommentarOffen.thema" :titel="kommentarOffen.titel"
        @schliessen="kommentarOffen = null; mischAnsicht ? mischungLaden() : feedLaden(false)" />
    </section>
  </div>
</template>

<style scoped>
.chat { display: grid; grid-template-columns: 320px 1fr; gap: 1rem; height: calc(100vh - 90px); padding-bottom: 1rem; }
.kanaele { overflow-y: auto; }
.kanaele .card + .card { margin: 0; }
.waehlen-kopf { gap: .6rem; margin-bottom: .3rem; flex-wrap: wrap; }
.eintrag { gap: .4rem; flex-wrap: nowrap; align-items: center; }
.eintrag .kanal-link { flex: 1; min-width: 0; }
.liste > li.aus { opacity: .55; }
.kanal-link { display: block; text-decoration: none; color: inherit; padding: .1rem .25rem; border-radius: 6px; }
.liste > li.aktiv .kanal-link { background: var(--sky); }
.vorschau { display: block; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.bedingungen { margin: .4rem 0; }
.neuer-kanal { display: flex; flex-direction: column; gap: .35rem; margin-bottom: .6rem; }
.grund { width: auto; font-size: .8rem; padding: .1rem .2rem; }
.sterne { color: #e0a800; letter-spacing: .05em; }
.logbuch-foto { display: block; max-width: min(100%, 280px); max-height: 220px; border-radius: 6px; margin-top: .3rem; }
.herkunft { margin: 0 0 0 auto; font-size: .72rem; }
.verlauf-box { display: flex; flex-direction: column; min-height: 0; margin-top: 0 !important; }
.verlauf-kopf { border-bottom: 1px solid var(--line); padding-bottom: .5rem; }
.zurueck { display: none; text-decoration: none; font-size: 1.3rem; }
.verlauf { flex: 1; overflow-y: auto; padding: .75rem 0; min-height: 0; }
.nachricht { max-width: 75%; margin: .35rem 0; padding: .45rem .7rem; border-radius: 10px; background: var(--sky); }
.nachricht.eigene { margin-left: auto; background: #fdf3e1; }
.nachricht.kommentar { cursor: pointer; }
.nachricht.hervor { box-shadow: 0 0 0 2px var(--red); transition: box-shadow .4s; }
.nachricht.kommentar:hover { outline: 1px solid var(--line); }
.nachricht .text { white-space: pre-wrap; overflow-wrap: anywhere; }
.kopf { display: flex; gap: .4rem; align-items: baseline; }
.loeschen { margin-left: auto; text-decoration: none; color: var(--muted); visibility: hidden; }
.nachricht:hover .loeschen { visibility: visible; }
.tag-trenner { text-align: center; margin: .75rem 0 .25rem; }
.eingabe { display: flex; gap: .5rem; align-items: flex-end; border-top: 1px solid var(--line); padding-top: .6rem; }
.eingabe textarea { resize: vertical; }
.zusatz-wahl { gap: .4rem; padding-top: .4rem; border-top: 1px solid var(--line); flex-wrap: wrap; align-items: center; }
.zusatz-wahl + .eingabe { border-top: 0; padding-top: .3rem; }
.umschalter { border: 1px solid var(--line); background: transparent; color: inherit; border-radius: 999px; padding: .1rem .55rem; cursor: pointer; font: inherit; }
.umschalter.an { background: var(--navy); border-color: var(--navy); color: #fff; }
.gewaehlt { gap: .3rem; flex-wrap: wrap; margin: .2rem 0; }
.foto-daten { gap: .6rem; flex-wrap: wrap; margin: .2rem 0; }
.boot-wahl { width: auto; padding: .1rem .3rem; }
.zusatz { display: flex; gap: .6rem; flex-wrap: wrap; margin-top: .15rem; }
@media (max-width: 760px) {
  .chat { grid-template-columns: 1fr; height: calc(100vh - 80px); }
  .chat.kanal-offen .kanaele { display: none; }
  .chat:not(.kanal-offen) .verlauf-box { display: none; }
  .zurueck { display: inline; }
  .nachricht { max-width: 90%; }
  .loeschen { visibility: visible; }
}
</style>
