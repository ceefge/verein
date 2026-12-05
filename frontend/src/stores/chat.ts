import { defineStore } from 'pinia';
import { computed, ref } from 'vue';
import { HubConnection, HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr';
import { accessToken, api, url } from '@/api/client';
import type { Kanal, Nachricht } from '@/api/types';

/**
 * Kanalliste mit Ungelesen-Zählern und die SignalR-Verbindung. Neue Nachrichten kommen per Hub; fällt die
 * Verbindung aus, lädt die Ansicht per REST nach (Architektur 4.5).
 */
export const useChatStore = defineStore('chat', () => {
  const kanaele = ref<Kanal[]>([]);
  const aktiverKanal = ref<string | null>(null);
  const verbunden = ref(false);
  const ungelesen = computed(() => kanaele.value.reduce((s, k) => s + k.ungelesen, 0));

  type Handler = (n: Nachricht) => void;
  const nachrichtHandler = new Set<Handler>();
  const loeschHandler = new Set<(x: { id: string; kanalId: string }) => void>();
  let hub: HubConnection | null = null;

  async function ladeKanaele() {
    kanaele.value = await api.kanaele();
  }

  function onNachricht(h: Handler) {
    nachrichtHandler.add(h);
    return () => nachrichtHandler.delete(h);
  }

  function onGeloescht(h: (x: { id: string; kanalId: string }) => void) {
    loeschHandler.add(h);
    return () => loeschHandler.delete(h);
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
    verbunden.value = false;
  }

  function alsGelesen(kanalId: string, nachrichtId: string) {
    const k = kanaele.value.find((x) => x.id === kanalId);
    if (k) k.ungelesen = 0;
    void api.gelesen(kanalId, nachrichtId).catch(() => {});
  }

  return { kanaele, aktiverKanal, verbunden, ungelesen, ladeKanaele, onNachricht, onGeloescht, verbinden, trennen, alsGelesen };
});
