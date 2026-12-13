import { defineStore } from 'pinia';
import { computed, ref } from 'vue';
import { HubConnection, HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr';
import { accessToken, api, url } from '@/api/client';
import type { ChatReaktion, Kanal, Nachricht } from '@/api/types';

/** Hub-Ereignis: neue Reaktionen einer Nachricht. */
export interface ReaktionEreignis { id: string; kanalId: string; reaktionen: ChatReaktion[] }

/**
 * Kanalliste mit Ungelesen-Zählern und die SignalR-Verbindung. Neue Nachrichten kommen per Hub; fällt die
 * Verbindung aus, lädt die Ansicht per REST nach (Architektur 4.5).
 */
export const useChatStore = defineStore('chat', () => {
  const kanaele = ref<Kanal[]>([]);
  const aktiverKanal = ref<string | null>(null);
  const verbunden = ref(false);
  /** Ausgeblendete Einträge (Kanal-Ids, „kommentare“, „logbuch“, „orte“) – am Konto gespeichert, zählen nicht zum Ungelesen-Zähler. */
  const ausgeblendet = ref<string[]>([]);
  const ungelesen = computed(() => kanaele.value.reduce((s, k) => s + (ausgeblendet.value.includes(k.id) ? 0 : k.ungelesen), 0));

  type Handler = (n: Nachricht) => void;
  const nachrichtHandler = new Set<Handler>();
  const loeschHandler = new Set<(x: { id: string; kanalId: string }) => void>();
  /** Nachricht ausgeblendet/eingeblendet oder Anhang entfernt: Ansicht lädt den Kanal neu. */
  const aenderHandler = new Set<(x: { id: string; kanalId: string }) => void>();
  const reaktionHandler = new Set<(x: ReaktionEreignis) => void>();
  let hub: HubConnection | null = null;

  async function ladeKanaele() {
    const [liste, aus] = await Promise.all([api.kanaele(), api.chatAusgeblendet().catch(() => ausgeblendet.value)]);
    kanaele.value = liste;
    // Früher nur im Browser gemerkt: „[K] im Chat zeigen“ aus → einmalig ans Konto übernehmen.
    if (localStorage.getItem('verein.chat.kommentare') === '0' && !aus.includes('kommentare')) {
      ausgeblendet.value = await api.chatAusgeblendetSpeichern([...aus, 'kommentare']).catch(() => [...aus, 'kommentare']);
    } else {
      ausgeblendet.value = aus;
    }
    localStorage.removeItem('verein.chat.kommentare');
  }

  async function sichtbarSetzen(id: string, sichtbar: boolean) {
    const neu = sichtbar ? ausgeblendet.value.filter((x) => x !== id) : [...new Set([...ausgeblendet.value, id])];
    ausgeblendet.value = neu;
    ausgeblendet.value = await api.chatAusgeblendetSpeichern(neu);
  }

  function onNachricht(h: Handler) {
    nachrichtHandler.add(h);
    return () => nachrichtHandler.delete(h);
  }

  function onGeloescht(h: (x: { id: string; kanalId: string }) => void) {
    loeschHandler.add(h);
    return () => loeschHandler.delete(h);
  }

  function onGeaendert(h: (x: { id: string; kanalId: string }) => void) {
    aenderHandler.add(h);
    return () => aenderHandler.delete(h);
  }

  function onReaktion(h: (x: ReaktionEreignis) => void) {
    reaktionHandler.add(h);
    return () => reaktionHandler.delete(h);
  }

  async function verbinden(eigeneKontoId: string) {
    if (hub && hub.state !== HubConnectionState.Disconnected) return;
    hub = new HubConnectionBuilder()
      .withUrl(url('/hubs/chat'), { accessTokenFactory: () => accessToken() })
      .withAutomaticReconnect()
      .configureLogging(LogLevel.Warning)
      .build();

    hub.on('nachricht', (n: Nachricht) => {
      const k = kanaele.value.find((x) => x.id === n.kanalId);
      if (!k) {
        void ladeKanaele();
      } else {
        k.letzteNachricht = n.text;
        k.letzterAutor = n.autor;
        k.letzteZeit = n.erstellt;
        if (n.kontoId !== eigeneKontoId && aktiverKanal.value !== n.kanalId) k.ungelesen++;
      }
      nachrichtHandler.forEach((h) => h(n));
    });
    hub.on('geloescht', (x: { id: string; kanalId: string }) => loeschHandler.forEach((h) => h(x)));
    hub.on('geaendert', (x: { id: string; kanalId: string }) => aenderHandler.forEach((h) => h(x)));
    hub.on('reaktion', (x: ReaktionEreignis) => reaktionHandler.forEach((h) => h(x)));
    // Kanal inaktiv gesetzt oder gelöscht.
    hub.on('kanal', () => void ladeKanaele());
    hub.onreconnected(() => {
      verbunden.value = true;
      void ladeKanaele();
    });
    hub.onreconnecting(() => (verbunden.value = false));
    hub.onclose(() => (verbunden.value = false));

    try {
      await hub.start();
      verbunden.value = true;
    } catch {
      verbunden.value = false;
    }
  }

  async function trennen() {
    await hub?.stop();
    hub = null;
    kanaele.value = [];
    ausgeblendet.value = [];
    verbunden.value = false;
  }

  function alsGelesen(kanalId: string, nachrichtId: string) {
    const k = kanaele.value.find((x) => x.id === kanalId);
    if (k) k.ungelesen = 0;
    void api.gelesen(kanalId, nachrichtId).catch(() => {});
  }

  return { kanaele, aktiverKanal, verbunden, ausgeblendet, ungelesen, ladeKanaele, sichtbarSetzen, onNachricht, onGeloescht, onGeaendert, onReaktion, verbinden, trennen, alsGelesen };
});
