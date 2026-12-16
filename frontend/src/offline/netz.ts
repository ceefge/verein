import { ref } from 'vue';

/**
 * Netzzustand für die Anzeige „Offline“: der Browser meldet die Verbindung (online/offline), der Service Worker kennzeichnet
 * Antworten aus dem Speicher (x-verein-offline: Zeitpunkt des gespeicherten Stands). offlineStand hält den ältesten Stand,
 * der gerade angezeigt wird; die erste echte Antwort aus dem Netz setzt ihn zurück.
 */
export const online = ref(typeof navigator === 'undefined' ? true : navigator.onLine);
export const offlineStand = ref<string | null>(null);

if (typeof window !== 'undefined') {
  window.addEventListener('online', () => (online.value = true));
  window.addEventListener('offline', () => (online.value = false));
}

/** Nach jeder Antwort der API: aus dem Speicher (Stand merken) oder frisch aus dem Netz (Hinweis aufheben). */
export function antwortGesehen(res: Response) {
  const stand = res.headers.get('x-verein-offline');
  if (stand === null) {
    offlineStand.value = null;
    online.value = true;
    return;
  }
  if (!offlineStand.value || (stand && stand < offlineStand.value)) offlineStand.value = stand || new Date(0).toISOString();
}

/** Service Worker anmelden (nur im Build; im Dev-Server stört er das Neuladen). */
export function serviceWorkerAnmelden() {
  if (!import.meta.env.PROD || !('serviceWorker' in navigator) || !window.isSecureContext) return;
  window.addEventListener('load', () => {
    navigator.serviceWorker.register(`${import.meta.env.BASE_URL}sw.js`, { scope: import.meta.env.BASE_URL }).catch(() => { /* ohne Offline */ });
  });
}

/** Persönliche Daten aus dem Speicher des Geräts löschen (Abmelden, anderes Konto). Die Karte bleibt. */
export function datenspeicherLeeren() {
  if (typeof caches !== 'undefined') void caches.delete('verein-daten').catch(() => undefined);
  navigator.serviceWorker?.controller?.postMessage({ typ: 'abgemeldet' });
  offlineStand.value = null;
}
