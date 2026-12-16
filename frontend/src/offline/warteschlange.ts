import { ref } from 'vue';
import { ApiError, getSession, json, NetzFehler, subscribeSession } from '@/api/client';

/**
 * Warteschlange auf dem Gerät: Einträge, die ohne Netz nicht ankommen (Logbuch, An Bord), bleiben in IndexedDB und gehen
 * in der Reihenfolge der Eingabe raus, sobald der Server wieder erreichbar ist – beim Start, wenn das Netz zurückkommt,
 * beim Zurückholen der App und alle 30 Sekunden, solange etwas wartet. Je Konto: nach einem Kontowechsel bleiben die
 * Einträge des anderen liegen, bis es sich wieder anmeldet.
 *
 * Abgelehnte Einträge (z. B. „schon an Bord“) bleiben mit der Meldung stehen, bis der Benutzer sie verwirft.
 */
export interface Vorgemerkt {
  id: string;
  kontoId: string;
  titel: string;
  methode: 'POST' | 'PUT';
  pfad: string;
  daten: Record<string, unknown>;
  /** Zeitpunkt der Eingabe (ISO). */
  erstellt: string;
  fehler: string | null;
}

const DB = 'verein-offline';
const STORE = 'ausgang';

/** Wartende Einträge des angemeldeten Kontos (älteste zuerst). */
export const vorgemerkt = ref<Vorgemerkt[]>([]);
/** Zählt erfolgreich nachgesendete Einträge – offene Ansichten laden daraufhin neu. */
export const nachgesendet = ref(0);
export const sendetGerade = ref(false);

let db: Promise<IDBDatabase> | null = null;
function oeffnen(): Promise<IDBDatabase> {
  db ??= new Promise((ok, fehler) => {
    const r = indexedDB.open(DB, 1);
    r.onupgradeneeded = () => r.result.createObjectStore(STORE, { keyPath: 'id' });
    r.onsuccess = () => ok(r.result);
    r.onerror = () => fehler(r.error);
  });
  return db;
}

async function vorgang<T>(modus: IDBTransactionMode, f: (s: IDBObjectStore) => IDBRequest<T>): Promise<T> {
  const d = await oeffnen();
  return new Promise((ok, fehler) => {
    const t = d.transaction(STORE, modus);
    const r = f(t.objectStore(STORE));
    t.oncomplete = () => ok(r.result);
    t.onerror = () => fehler(t.error);
    t.onabort = () => fehler(t.error);
  });
}

async function aktualisieren() {
  const konto = getSession()?.konto.id;
  if (!konto || typeof indexedDB === 'undefined') {
    vorgemerkt.value = [];
    return;
  }
  const alle = await vorgang<Vorgemerkt[]>('readonly', (s) => s.getAll() as IDBRequest<Vorgemerkt[]>);
  vorgemerkt.value = alle.filter((e) => e.kontoId === konto).sort((a, b) => a.erstellt.localeCompare(b.erstellt));
}

export function neueId(): string {
  const c = globalThis.crypto as Crypto & { randomUUID?: () => string };
  if (c.randomUUID) return c.randomUUID();
  const h = [...c.getRandomValues(new Uint8Array(16))].map((b) => b.toString(16).padStart(2, '0')).join('');
  return `${h.slice(0, 8)}-${h.slice(8, 12)}-4${h.slice(13, 16)}-a${h.slice(17, 20)}-${h.slice(20, 32)}`;
}

/** Eintrag merken. Ein Feld „zeit“ ohne Wert bekommt den Zeitpunkt der Eingabe, sonst zählte später der des Sendens. */
async function vormerken(titel: string, methode: 'POST' | 'PUT', pfad: string, daten: Record<string, unknown>) {
  const konto = getSession()?.konto.id;
  if (!konto) throw new NetzFehler();
  const erstellt = new Date().toISOString();
  const d = 'zeit' in daten && !daten.zeit ? { ...daten, zeit: erstellt } : daten;
  await vorgang('readwrite', (s) => s.put({ id: neueId(), kontoId: konto, titel, methode, pfad, daten: d, erstellt, fehler: null } satisfies Vorgemerkt));
  await aktualisieren();
}

/**
 * Senden oder – ohne Verbindung – vormerken. Liefert die Antwort des Servers oder null, wenn der Eintrag auf dem Gerät wartet.
 * Wartet schon etwas, wird erst das gesendet, damit die Reihenfolge stimmt (z. B. Einsteigen vor Aussteigen).
 */
export async function oderVormerken<T>(titel: string, methode: 'POST' | 'PUT', pfad: string, daten: Record<string, unknown>): Promise<T | null> {
  if (vorgemerkt.value.some((e) => !e.fehler)) {
    await senden();
    if (vorgemerkt.value.some((e) => !e.fehler)) {
      await vormerken(titel, methode, pfad, daten);
      return null;
    }
  }
  try {
    return await json<T>(methode, pfad, daten);
  } catch (e) {
    if (!(e instanceof NetzFehler)) throw e;
    await vormerken(titel, methode, pfad, daten);
    return null;
  }
}

/** Wartende Einträge der Reihe nach senden; bricht ab, sobald der Server nicht erreichbar ist. */
export async function senden(): Promise<void> {
  if (sendetGerade.value || !getSession()) return;
  sendetGerade.value = true;
  try {
    await aktualisieren();
    for (const e of vorgemerkt.value) {
      if (e.fehler) continue;
      try {
        await json<unknown>(e.methode, e.pfad, e.daten);
        await vorgang('readwrite', (s) => s.delete(e.id));
        nachgesendet.value++;
      } catch (err) {
        // Kein Netz, Server gestört, nicht (mehr) angemeldet: später noch einmal, Reihenfolge wahren.
        if (err instanceof NetzFehler || !(err instanceof ApiError) || err.status >= 500 || err.status === 401 || err.status === 408 || err.status === 429) break;
        await vorgang('readwrite', (s) => s.put({ ...e, fehler: err.message } satisfies Vorgemerkt));
      }
    }
  } finally {
    await aktualisieren().catch(() => undefined);
    sendetGerade.value = false;
  }
}

export async function verwerfen(id: string) {
  await vorgang('readwrite', (s) => s.delete(id));
  await aktualisieren();
}

let gestartet = false;
/** Einmal beim Start: Liste laden und bei Gelegenheit senden. */
export function warteschlangeStarten() {
  if (gestartet || typeof indexedDB === 'undefined') return;
  gestartet = true;
  const versuchen = () => void senden().catch(() => undefined);
  void aktualisieren().then(versuchen, () => undefined);
  subscribeSession(() => void aktualisieren().then(versuchen, () => undefined));
  window.addEventListener('online', versuchen);
  document.addEventListener('visibilitychange', () => {
    if (document.visibilityState === 'visible') versuchen();
  });
  setInterval(() => {
    if (vorgemerkt.value.some((e) => !e.fehler)) versuchen();
  }, 30_000);
}
