import { ref } from 'vue';

/** Ereignis „App installieren“ von Chrome/Edge (nicht in den DOM-Typen enthalten). */
interface InstallPrompt extends Event {
  prompt(): Promise<void>;
  userChoice: Promise<{ outcome: 'accepted' | 'dismissed' }>;
}

/** Zurückgehaltenes Installations-Angebot; früh in main.ts abgefangen, damit es nicht verloren geht. */
export const installAngebot = ref<InstallPrompt | null>(null);

export function installAbfangen() {
  window.addEventListener('beforeinstallprompt', (e) => {
    e.preventDefault();
    installAngebot.value = e as InstallPrompt;
  });
  window.addEventListener('appinstalled', () => (installAngebot.value = null));
}

export async function installieren(): Promise<boolean> {
  const p = installAngebot.value;
  if (!p) return false;
  await p.prompt();
  const { outcome } = await p.userChoice;
  installAngebot.value = null;
  return outcome === 'accepted';
}

export type Geraet = 'ios' | 'android' | 'mac' | 'desktop';

export function geraet(): Geraet {
  const ua = navigator.userAgent;
  const plattform = (navigator as Navigator & { userAgentData?: { platform?: string } }).userAgentData?.platform ?? navigator.platform ?? '';
  if (/iPad|iPhone|iPod/.test(ua) || (plattform === 'MacIntel' && navigator.maxTouchPoints > 1)) return 'ios';
  if (/Android/i.test(ua)) return 'android';
  if (/Mac/i.test(plattform)) return 'mac';
  return 'desktop';
}

/** Karte „Vereinsverwaltung merken“ auf der Startseite: einmal je Konto nach dem ersten eigenen Kennwort. */
const schluessel = (kontoId: string) => `verein.merken.${kontoId}`;
export const merkenAnbieten = (kontoId: string) => {
  if (localStorage.getItem(schluessel(kontoId)) !== 'erledigt') localStorage.setItem(schluessel(kontoId), 'offen');
};
export const merkenOffen = (kontoId: string) => localStorage.getItem(schluessel(kontoId)) === 'offen';
export const merkenErledigt = (kontoId: string) => localStorage.setItem(schluessel(kontoId), 'erledigt');
