import { Capacitor, registerPlugin } from '@capacitor/core';
import { json } from '@/api/client';

/**
 * Android-App: Aufzeichnung der Strecke und Ankerwache laufen im Hintergrunddienst der App (auch mit ausgeschaltetem
 * Bildschirm). Im Browser gibt es beides nicht – dort bleibt nur die Position, solange die Karte offen ist.
 */
export const inApp = Capacitor.isNativePlatform() && Capacitor.getPlatform() === 'android';

export interface BordDienstStand {
  aufzeichnung: boolean;
  bootId: string;
  boot: string;
  anker: boolean;
  radius: number;
  ankerBreite?: number;
  ankerLaenge?: number;
  wartend?: number;
  alarm?: boolean;
  abstand?: number;
  fehler?: string;
  gesendet?: string;
  breite?: number;
  laenge?: number;
  genauigkeit?: number;
  zeit?: string;
}

interface BordPlugin {
  aufzeichnen(o: { url: string; schluessel: string; boot: string; bootId: string }): Promise<void>;
  aufzeichnungBeenden(): Promise<void>;
  ankerSetzen(o: { radius: number; breite?: number; laenge?: number }): Promise<void>;
  ankerAufheben(): Promise<void>;
  alarmAus(): Promise<void>;
  senden(): Promise<void>;
  stand(): Promise<BordDienstStand>;
}

const Bord = registerPlugin<BordPlugin>('Bord');

/** Aufzeichnung beginnen: Schlüssel für diese Mitfahrt vom Server holen, dann den Dienst starten. */
export async function aufzeichnungStarten(bootId: string, boot: string) {
  const s = await json<{ schluessel: string; pfad: string }>('POST', `/api/boote/${bootId}/position/start`, {});
  const url = new URL(import.meta.env.BASE_URL + s.pfad, window.location.origin).href;
  await Bord.aufzeichnen({ url, schluessel: s.schluessel, boot, bootId });
}

export const aufzeichnungBeenden = () => (inApp ? Bord.aufzeichnungBeenden() : Promise.resolve());
export const ankerSetzen = (radius: number, breite?: number, laenge?: number) => Bord.ankerSetzen({ radius, breite, laenge });
export const ankerAufheben = () => Bord.ankerAufheben();
export const alarmAus = () => Bord.alarmAus();
export const dienstStand = (): Promise<BordDienstStand | null> => (inApp ? Bord.stand() : Promise.resolve(null));

/** Nach dem Aussteigen: läuft die Aufzeichnung für dieses Boot, endet sie (der Server nähme ohnehin nichts mehr an). */
export async function nachAussteigen(bootId: string) {
  const s = await dienstStand().catch(() => null);
  if (s?.aufzeichnung && s.bootId === bootId) await aufzeichnungBeenden();
}
