/* Service Worker der Vereinsverwaltung: App ohne Netz starten und den zuletzt geladenen Stand zeigen.
 *
 * - App-Hülle (index.html, gehashte Bundles, Symbole) liegt nach dem ersten Aufruf auf dem Gerät; beim Bauen setzt
 *   vite.config.ts die Liste der Dateien und den Stand des Builds ein.
 * - Kartendaten mit Stand in der Adresse (Kacheln, Flächen, Seezeichen, OpenSeaMap) ändern sich nie: erst aus dem Speicher.
 * - Übrige GET-Abrufe der API: erst das Netz (mit Zeitlimit), bei Fehler der zuletzt gespeicherte Stand. Die Antwort trägt
 *   dann x-verein-offline (Zeitpunkt des Stands), daran erkennt die App, dass sie Altes zeigt.
 * - Anmeldung, Verwaltung, Finanzen, Protokoll und Dateien (PDF/CSV) werden nie gespeichert. Beim Abmelden löscht die App
 *   den Datenspeicher (verein-daten); die Karte bleibt.
 * Schreibende Abrufe gehen immer ans Netz; was ohne Netz nicht ankommt, hält die App selbst in ihrer Warteschlange.
 */
const STAND = '__STAND__';
const DATEIEN = __DATEIEN__;
const HUELLE = `verein-huelle-${STAND}`;
const KARTE = 'verein-karte';
const DATEN = 'verein-daten';
const BASIS = new URL(self.registration.scope).pathname; // z. B. „/verein/“
const NETZ_ZEITLIMIT = 8000;
const KARTE_MAX = 6000;

self.addEventListener('install', (e) => {
  e.waitUntil((async () => {
    const c = await caches.open(HUELLE);
    // Einzeln, damit eine fehlende Datei nicht die ganze Installation verhindert.
    await Promise.all(DATEIEN.map((d) => c.add(new Request(BASIS + d, { cache: 'reload' })).catch(() => undefined)));
    await self.skipWaiting();
  })());
});

self.addEventListener('activate', (e) => {
  e.waitUntil((async () => {
    for (const k of await caches.keys()) if (k.startsWith('verein-huelle-') && k !== HUELLE) await caches.delete(k);
    await self.clients.claim();
  })());
});

self.addEventListener('message', (e) => {
  if (e.data?.typ === 'abgemeldet') e.waitUntil(caches.delete(DATEN));
});

/** Kartendaten, deren Adresse den Stand enthält (oder die nie veralten): zuerst aus dem Speicher. */
function istKarte(p) {
  return /\/api\/tiden\/karte\/(openseamap|kachel|flaechen|seezeichen\/\d)/.test(p)
    || (/\/api\/tiden\/karte\/(seen|fluesse)/.test(p));
}

/** Nie speichern: Anmeldung, Echtzeit, Verwaltung, Finanzen, Protokoll, KI, Dateien zum Herunterladen. */
function nieSpeichern(p) {
  return /\/api\/(auth|verwaltung|protokoll|beitraege|kassenbuch|lastschrift|ki|assistent|training)(\/|$)/.test(p)
    || /\.(pdf|csv|zip|apk)$/i.test(p) || p.startsWith(BASIS + 'hubs/');
}

self.addEventListener('fetch', (e) => {
  const req = e.request;
  if (req.method !== 'GET') return;
  const url = new URL(req.url);
  if (url.origin !== self.location.origin || !url.pathname.startsWith(BASIS)) return;
  const p = url.pathname;

  if (p.startsWith(BASIS + 'api/')) {
    if (nieSpeichern(p)) return;
    e.respondWith(istKarte(p) ? speicherZuerst(req, KARTE) : netzZuerst(req));
    return;
  }
  if (p.startsWith(BASIS + 'hubs/')) return;
  if (req.mode === 'navigate') {
    e.respondWith(seite(req));
    return;
  }
  e.respondWith(huelle(req));
});

/** Seitenaufruf: Netz, ohne Netz die gespeicherte index.html (die App leitet selbst weiter). */
async function seite(req) {
  try {
    return await mitZeitlimit(fetch(req));
  } catch {
    const c = await caches.open(HUELLE);
    return (await c.match(BASIS + 'index.html')) ?? Response.error();
  }
}

/** Bundles und Symbole: aus der Hülle, sonst Netz. */
async function huelle(req) {
  const treffer = await caches.match(req, { ignoreSearch: true });
  return treffer ?? fetch(req);
}

async function speicherZuerst(req, name) {
  const c = await caches.open(name);
  const treffer = await c.match(req);
  if (treffer) return treffer;
  const res = await fetch(req);
  if (res.ok) {
    await c.put(req, res.clone());
    if (Math.random() < 0.02) void kuerzen(c, KARTE_MAX);
  }
  return res;
}

async function kuerzen(c, max) {
  const keys = await c.keys();
  for (let i = 0; i < keys.length - max; i++) await c.delete(keys[i]);
}

/**
 * Erst das Netz. Ohne Netz – oder wenn es länger als NETZ_ZEITLIMIT dauert und ein gespeicherter Stand da ist – der gespeicherte
 * Stand mit x-verein-offline. Ohne gespeicherten Stand wird auf das (langsame) Netz gewartet.
 */
async function netzZuerst(req) {
  const c = await caches.open(DATEN);
  const netz = fetch(req).then(async (res) => {
    // Nur echte Daten merken: 200 als JSON oder Bild (Fotos im Logbuch/Chat).
    const typ = res.headers.get('content-type') ?? '';
    if (res.status === 200 && (typ.includes('json') || typ.startsWith('image/'))) {
      const kopie = res.clone();
      const h = new Headers(kopie.headers);
      h.set('x-verein-gespeichert', new Date().toISOString());
      await c.put(req, new Response(await kopie.blob(), { status: 200, headers: h }));
    }
    return res;
  });
  netz.catch(() => undefined); // Spätere Fehler nach dem Zeitlimit nicht als unbehandelt melden.
  const gespeichert = async () => {
    const treffer = await c.match(req);
    if (!treffer) return null;
    const h = new Headers(treffer.headers);
    h.set('x-verein-offline', treffer.headers.get('x-verein-gespeichert') ?? '');
    return new Response(await treffer.blob(), { status: 200, headers: h });
  };
  let zeitlimit;
  const langsam = new Promise((ok) => (zeitlimit = setTimeout(() => ok('langsam'), NETZ_ZEITLIMIT)));
  try {
    const erstes = await Promise.race([netz, langsam]);
    if (erstes !== 'langsam') return erstes;
    return (await gespeichert()) ?? (await netz);
  } catch (err) {
    return (await gespeichert()) ?? Promise.reject(err);
  } finally {
    clearTimeout(zeitlimit);
  }
}

function mitZeitlimit(p) {
  return new Promise((ok, fehler) => {
    const t = setTimeout(() => fehler(new Error('Zeitlimit')), NETZ_ZEITLIMIT);
    p.then((r) => { clearTimeout(t); ok(r); }, (e) => { clearTimeout(t); fehler(e); });
  });
}
