<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { api, BASIS } from '@/api/client';
import type { AssistentAntwort, AssistentKontext, AssistentNachricht, AssistentStatus } from '@/api/types';
import { hilfeAbschnitt } from '@/hilfe/inhalt';
import { markdownZuHtml } from '@/markdown';

/**
 * KI-Assistent: schwebender Knopf auf jeder Seite (nur mit Recht „ki.nutzen“, siehe App.vue) und ein Chatfenster, auf dem
 * Handy bildschirmfüllend. Mit jeder Frage gehen der Verlauf und die aktuelle Seite (Pfad, Titel, angezeigter Datensatz)
 * mit; gespeichert wird das Gespräch nur hier im Browserfenster, bis zum Neuladen oder „Neues Gespräch“.
 * Auf dem Desktop lässt sich das Fenster an der Kopfzeile verschieben und an Rändern und Ecken in der Größe ändern;
 * Lage und Größe merkt sich der Browser (Doppelklick auf die Kopfzeile stellt den Standard wieder her).
 */
const route = useRoute();
const router = useRouter();
const offen = ref(false);
const status = ref<AssistentStatus | null>(null);
const verlauf = ref<(AssistentNachricht & { quellen?: AssistentAntwort['quellen'] })[]>([]);
const eingabe = ref('');
const laeuft = ref(false);
const fehler = ref('');
const liste = ref<HTMLElement | null>(null);
const feld = ref<HTMLTextAreaElement | null>(null);

/** Seiten mit einem Datensatz in der Adresse: Routenname → Art (der Server liest ihn mit den Rechten des Benutzers). */
const DATENSATZ: Record<string, string> = { mitglied: 'mitglied', boot: 'boot', termin: 'termin', platz: 'platz' };

function kontext(): AssistentKontext {
  const seite = (route.meta.seite as string | undefined) ?? null;
  const ueberschrift = document.querySelector('main h1')?.firstChild?.textContent?.trim();
  const name = typeof route.name === 'string' ? route.name : '';
  const id = typeof route.params.id === 'string' ? route.params.id : null;
  return {
    pfad: route.path,
    titel: ueberschrift || hilfeAbschnitt(seite ?? undefined)?.titel || document.title,
    seite,
    art: DATENSATZ[name] && id ? DATENSATZ[name] : null,
    id: DATENSATZ[name] ? id : null,
  };
}

async function oeffnen() {
  offen.value = true;
  fehler.value = '';
  try {
    status.value = await api.assistentStatus();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
  await nextTick();
  feld.value?.focus();
}

async function senden() {
  const text = eingabe.value.trim();
  if (!text || laeuft.value) return;
  fehler.value = '';
  verlauf.value.push({ rolle: 'user', text });
  eingabe.value = '';
  laeuft.value = true;
  await runter();
  try {
    const a = await api.assistentFrage(verlauf.value.map(({ rolle, text: t }) => ({ rolle, text: t })), kontext());
    verlauf.value.push({ rolle: 'assistant', text: a.text, quellen: a.quellen });
    if (status.value) status.value = { ...status.value, anfragenHeute: a.anfragenHeute, tagesLimit: a.tagesLimit };
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
    await runter();
  }
}

function neu() {
  verlauf.value = [];
  fehler.value = '';
}

async function runter() {
  await nextTick();
  liste.value?.scrollTo({ top: liste.value.scrollHeight });
}

/** Antwort als sicheres Markdown; App-Pfade wie /hilfe#… oder /verwaltung/mail werden zu Links in der App. */
function html(text: string): string {
  return markdownZuHtml(text).replace(/(^|[\s(>„"])(\/(?:hilfe|verwaltung|mitglieder|boote|termine|hafen|arbeitsstunden|beitraege|chat|profil|schluessel|tiden)[a-z0-9\-/#]*)/g,
    (_, vor: string, pfad: string) => `${vor}<a href="${BASIS}${pfad.slice(1)}" data-intern="${pfad}">${pfad}</a>`);
}

function klick(e: MouseEvent) {
  const a = (e.target as HTMLElement).closest('a[data-intern]');
  if (!a) return;
  e.preventDefault();
  void router.push(a.getAttribute('data-intern') ?? '/');
}

function taste(e: KeyboardEvent) {
  if (e.key === 'Enter' && !e.shiftKey) {
    e.preventDefault();
    void senden();
  }
}

/** Lage und Größe des Fensters (Desktop); null = Standard unten rechts. */
type Rahmen = { x: number; y: number; b: number; h: number };
const SPEICHER = 'verein.ki.fenster';
const MIN_B = 300;
const MIN_H = 320;
const rahmen = ref<Rahmen | null>(gespeicherterRahmen());
const fenster = ref<HTMLElement | null>(null);

function gespeicherterRahmen(): Rahmen | null {
  try {
    const r = JSON.parse(localStorage.getItem(SPEICHER) ?? 'null') as Rahmen | null;
    return r && [r.x, r.y, r.b, r.h].every(Number.isFinite) ? r : null;
  } catch {
    return null;
  }
}

/** Hält das Fenster ganz im sichtbaren Bereich und nicht kleiner als das Minimum. */
function begrenzt(r: Rahmen): Rahmen {
  const vw = window.innerWidth;
  const vh = window.innerHeight;
  const b = Math.min(Math.max(r.b, MIN_B), vw - 16);
  const h = Math.min(Math.max(r.h, MIN_H), vh - 16);
  return { b, h, x: Math.min(Math.max(r.x, 8), vw - b - 8), y: Math.min(Math.max(r.y, 8), vh - h - 8) };
}

const stil = computed(() => rahmen.value
  ? { left: `${rahmen.value.x}px`, top: `${rahmen.value.y}px`, width: `${rahmen.value.b}px`, height: `${rahmen.value.h}px`, right: 'auto', bottom: 'auto' }
  : undefined);

const mobil = () => window.matchMedia('(max-width: 640px)').matches;

/** Ziehen an der Kopfzeile (art = 'ziehen') oder an einem Rand/einer Ecke (n, s, o, w und Kombinationen). */
function greifen(e: PointerEvent, art: string) {
  if (mobil() || e.button !== 0 || !fenster.value) return;
  if (art === 'ziehen' && (e.target as HTMLElement).closest('button, a')) return;
  e.preventDefault();
  const r0 = fenster.value.getBoundingClientRect();
  const start = { x: r0.left, y: r0.top, b: r0.width, h: r0.height };
  const px = e.clientX;
  const py = e.clientY;
  const ziel = e.currentTarget as HTMLElement;
  ziel.setPointerCapture(e.pointerId);
  const bewegen = (m: PointerEvent) => {
    const dx = m.clientX - px;
    const dy = m.clientY - py;
    const r = { ...start };
    if (art === 'ziehen') {
      r.x += dx;
      r.y += dy;
    } else {
      if (art.includes('o')) r.b = start.b + dx;
      if (art.includes('s')) r.h = start.h + dy;
      if (art.includes('w')) {
        r.b = Math.max(MIN_B, start.b - dx);
        r.x = start.x + start.b - r.b;
      }
      if (art.includes('n')) {
        r.h = Math.max(MIN_H, start.h - dy);
        r.y = start.y + start.h - r.h;
      }
    }
    rahmen.value = begrenzt(r);
  };
  const loslassen = () => {
    ziel.removeEventListener('pointermove', bewegen);
    ziel.removeEventListener('pointerup', loslassen);
    ziel.removeEventListener('pointercancel', loslassen);
    if (rahmen.value) localStorage.setItem(SPEICHER, JSON.stringify(rahmen.value));
  };
  ziel.addEventListener('pointermove', bewegen);
  ziel.addEventListener('pointerup', loslassen);
  ziel.addEventListener('pointercancel', loslassen);
}

function standard() {
  rahmen.value = null;
  localStorage.removeItem(SPEICHER);
}

function fensterGeaendert() {
  if (rahmen.value) rahmen.value = begrenzt(rahmen.value);
}
onMounted(() => window.addEventListener('resize', fensterGeaendert));
onBeforeUnmount(() => window.removeEventListener('resize', fensterGeaendert));

const GRIFFE = ['n', 's', 'o', 'w', 'no', 'nw', 'so', 'sw'];

/** Hinweis zum Datenschutz: beim ersten Mal offen, danach eingeklappt (der Browser merkt sich die Wahl). */
const HINWEIS = 'verein.ki.hinweis';
const hinweisOffen = ref(localStorage.getItem(HINWEIS) !== 'zu');
watch(hinweisOffen, (o) => localStorage.setItem(HINWEIS, o ? 'auf' : 'zu'));

const rest = computed(() => status.value && status.value.tagesLimit > 0 ? Math.max(0, status.value.tagesLimit - status.value.anfragenHeute) : null);
watch(offen, (o) => document.body.classList.toggle('ki-offen', o));
</script>

<template>
  <button v-if="!offen" type="button" class="ki-knopf" title="KI-Assistent fragen" aria-label="KI-Assistent öffnen" @click="oeffnen">
    <span aria-hidden="true">✦</span> Fragen
  </button>
  <section v-else ref="fenster" class="ki-fenster" :style="stil" role="dialog" aria-label="KI-Assistent" @keydown.esc="offen = false">
    <span v-for="g in GRIFFE" :key="g" class="ki-griff" :class="`ki-griff-${g}`" aria-hidden="true" @pointerdown="greifen($event, g)"></span>
    <header class="ki-kopf" title="Verschieben: ziehen · Standardgröße: Doppelklick" @pointerdown="greifen($event, 'ziehen')" @dblclick="standard">
      <strong>KI-Assistent</strong>
      <span class="small" style="flex: 1">{{ status?.verfuegbar ? `${status.anbieter}` : '' }}</span>
      <button v-if="verlauf.length" type="button" class="link small" @click="neu">Neues Gespräch</button>
      <button type="button" class="ki-zu" aria-label="Schließen" title="Schließen (Esc)" @click="offen = false">✕</button>
    </header>
    <details class="ki-hinweis small" :open="hinweisOffen" @toggle="hinweisOffen = ($event.target as HTMLDetailsElement).open">
      <summary>Datenschutz-Hinweis: Fragen gehen an {{ status?.anbieter || 'den KI-Anbieter' }}</summary>
      Deine Fragen und die Daten, die für die Antwort nötig sind (aktuelle Seite, gelesene Datensätze), gehen an den eingestellten
      KI-Anbieter{{ status?.anbieter ? ` (${status.anbieter})` : '' }}. Der Assistent liest nur, was du ohnehin sehen darfst, und ändert nichts.
      Das Gespräch wird nicht gespeichert. Antworten können Fehler enthalten.
    </details>
    <div ref="liste" class="ki-liste" @click="klick">
      <div v-if="status && !status.verfuegbar" class="alert error small">{{ status.grund }} Bitte wende dich an die Verwaltung.</div>
      <p v-else-if="!verlauf.length" class="muted small">
        Frag mich etwas zur Vereinsverwaltung, z. B. „Wie melde ich einen Schaden an meinem Boot?“, „Wie viele Arbeitsstunden fehlen mir noch?“
        oder „Was kann ich auf dieser Seite tun?“.
      </p>
      <div v-for="(n, i) in verlauf" :key="i" class="ki-nachricht" :class="n.rolle">
        <div v-if="n.rolle === 'user'" class="ki-text">{{ n.text }}</div>
        <!-- eslint-disable-next-line vue/no-v-html -- markdownZuHtml maskiert jedes HTML -->
        <div v-else class="ki-text" v-html="html(n.text)"></div>
        <div v-if="n.quellen?.length" class="small ki-quellen">
          Hilfe:
          <RouterLink v-for="q in n.quellen" :key="q.id" :to="q.link">{{ q.titel }}</RouterLink>
        </div>
      </div>
      <p v-if="laeuft" class="muted small">Einen Moment …</p>
      <div v-if="fehler" class="alert error small">{{ fehler }}</div>
    </div>
    <form class="ki-eingabe" @submit.prevent="senden">
      <textarea ref="feld" v-model="eingabe" rows="2" maxlength="2000" placeholder="Deine Frage …" :disabled="!status?.verfuegbar || laeuft" @keydown="taste"></textarea>
      <button class="btn" type="submit" :disabled="!eingabe.trim() || laeuft || !status?.verfuegbar">Senden</button>
    </form>
    <p v-if="rest !== null" class="small muted" style="margin: 0 .75rem .5rem">Heute noch {{ rest }} von {{ status?.tagesLimit }} Fragen.</p>
  </section>
</template>

<style scoped>
.ki-knopf {
  position: fixed; right: 1rem; bottom: 1rem; z-index: 900; border: 0; border-radius: 999px; padding: .65rem 1rem;
  background: var(--navy); color: #fff; font: 600 .95rem/1 inherit; box-shadow: 0 4px 14px rgba(0, 0, 0, .25); cursor: pointer;
}
.ki-knopf:hover, .ki-knopf:focus-visible { filter: brightness(1.25); }
.ki-fenster {
  position: fixed; right: 1rem; bottom: 1rem; z-index: 950; width: min(420px, calc(100vw - 2rem)); height: min(640px, calc(100vh - 2rem));
  display: flex; flex-direction: column; background: var(--card, #fff); border: 1px solid var(--navy); border-radius: 10px;
  box-shadow: 0 8px 28px rgba(0, 0, 0, .3); overflow: hidden;
}
.ki-kopf { display: flex; align-items: center; gap: .5rem; padding: .55rem .75rem; background: var(--navy); color: #fff; cursor: move; user-select: none; touch-action: none; }
.ki-griff { position: absolute; z-index: 2; touch-action: none; }
.ki-griff-n, .ki-griff-s { left: 10px; right: 10px; height: 6px; cursor: ns-resize; }
.ki-griff-o, .ki-griff-w { top: 10px; bottom: 10px; width: 6px; cursor: ew-resize; }
.ki-griff-n { top: 0; }
.ki-griff-s { bottom: 0; }
.ki-griff-o { right: 0; }
.ki-griff-w { left: 0; }
.ki-griff-no, .ki-griff-nw, .ki-griff-so, .ki-griff-sw { width: 12px; height: 12px; }
.ki-griff-no { top: 0; right: 0; cursor: nesw-resize; }
.ki-griff-sw { bottom: 0; left: 0; cursor: nesw-resize; }
.ki-griff-nw { top: 0; left: 0; cursor: nwse-resize; }
.ki-griff-so { bottom: 0; right: 0; cursor: nwse-resize; }
.ki-kopf .link { color: #fff; }
.ki-zu { border: 0; background: transparent; color: #fff; font-size: 1.1rem; cursor: pointer; padding: 0 .25rem; }
.ki-hinweis { margin: 0; padding: .35rem .75rem; background: var(--sky); color: var(--navy); }
.ki-hinweis summary { cursor: pointer; font-weight: 600; }
.ki-hinweis[open] summary { margin-bottom: .25rem; }
.ki-liste { flex: 1; overflow-y: auto; padding: .75rem; display: flex; flex-direction: column; gap: .6rem; }
.ki-nachricht { max-width: 92%; }
.ki-nachricht.user { align-self: flex-end; }
.ki-nachricht.user .ki-text { background: var(--navy); color: #fff; border-radius: 10px 10px 2px 10px; padding: .45rem .7rem; white-space: pre-wrap; }
.ki-nachricht.assistant .ki-text { background: var(--sky); border-radius: 10px 10px 10px 2px; padding: .45rem .7rem; }
.ki-nachricht.assistant .ki-text :deep(p) { margin: .25rem 0; }
.ki-nachricht.assistant .ki-text :deep(ul), .ki-nachricht.assistant .ki-text :deep(ol) { margin: .25rem 0; padding-left: 1.2rem; }
.ki-quellen { margin-top: .2rem; display: flex; flex-wrap: wrap; gap: .4rem; }
.ki-eingabe { display: flex; gap: .5rem; padding: .6rem .75rem; border-top: 1px solid var(--line, #ddd); align-items: flex-end; }
.ki-eingabe textarea { flex: 1; resize: none; }
@media (max-width: 640px) {
  .ki-fenster { inset: 0 !important; width: 100% !important; height: 100% !important; border-radius: 0; border: 0; }
  .ki-griff { display: none; }
  .ki-kopf { cursor: default; }
  .ki-knopf { right: .75rem; bottom: .75rem; }
}
</style>
