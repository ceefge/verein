import { reactive } from 'vue';
import { api } from '@/api/client';

/**
 * Freigegebene Portraits (Mitglied hat „in Liste und Chat zeigen“ an) für Mitgliederliste und Chat. Die Zuordnung wird
 * einmal geladen und nach 5 Minuten bzw. nach eigenen Änderungen erneuert; die Vorschaubilder werden je Bild einmal geholt.
 */
const zuordnung = reactive({ nachKonto: new Map<string, string>(), nachMitglied: new Map<string, string>() });
const urls = reactive(new Map<string, string>());
const laedt = new Set<string>();
let geladenUm = 0;
let laufend: Promise<void> | null = null;

export function portraitsLaden(erzwingen = false): Promise<void> {
  if (!erzwingen && (laufend || Date.now() - geladenUm < 5 * 60_000)) return laufend ?? Promise.resolve();
  laufend = api.portraits().then((liste) => {
    zuordnung.nachKonto = new Map(liste.filter((p) => p.kontoId).map((p) => [p.kontoId!, p.bildId]));
    zuordnung.nachMitglied = new Map(liste.map((p) => [p.mitgliedId, p.bildId]));
    geladenUm = Date.now();
  }).catch(() => { /* ohne Portraits weiter */ }).finally(() => { laufend = null; });
  return laufend;
}

/** Objekt-URL der Vorschau eines Bildes (z. B. Boot-Hauptbild) oder <c>null</c>, solange sie lädt. */
export function vorschauUrl(bild: string | null | undefined): string | null {
  if (!bild) return null;
  const url = urls.get(bild);
  if (url) return url;
  if (!laedt.has(bild)) {
    laedt.add(bild);
    api.bildDatei(bild, true).then((b) => urls.set(bild, URL.createObjectURL(b))).catch(() => { /* Platzhalter bleibt */ });
  }
  return null;
}

/** Objekt-URL der Vorschau oder <c>null</c> (kein freigegebenes Portrait bzw. noch nicht geladen). */
export function portraitUrl(o: { kontoId?: string | null; mitgliedId?: string | null }): string | null {
  return vorschauUrl((o.mitgliedId && zuordnung.nachMitglied.get(o.mitgliedId)) || (o.kontoId && zuordnung.nachKonto.get(o.kontoId)) || null);
}
