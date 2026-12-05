import { reactive } from 'vue';
import { api } from '@/api/client';

/** Anzahl Kommentare je Thema für das [K]-Symbol; viele Anfragen werden gebündelt. */
export const kommentarAnzahl = reactive<Record<string, number>>({});

const offen = new Set<string>();
let timer: ReturnType<typeof setTimeout> | null = null;

async function abholen() {
  timer = null;
  const themen = [...offen];
  offen.clear();
  for (let i = 0; i < themen.length; i += 100) {
    const teil = themen.slice(i, i + 100);
    try {
      const n = await api.kommentarAnzahl(teil);
      for (const t of teil) kommentarAnzahl[t] = n[t] ?? 0;
    } catch {
      /* ohne Zähler bleibt das Symbol neutral */
    }
  }
}

export function anzahlAnfordern(thema: string, neu = false): void {
  if (!neu && thema in kommentarAnzahl) return;
  offen.add(thema);
  timer ??= setTimeout(() => void abholen(), 30);
}

export function anzahlSetzen(thema: string, n: number): void {
  kommentarAnzahl[thema] = n;
}

/** Thema eines Menüpunkts. */
export const seitenThema = (seite: string) => `seite:${seite}`;
