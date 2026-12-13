import { BASIS } from '@/api/client';

/** Öffentliche Adresse der App, wie der Benutzer sie gerade sieht (inkl. Basispfad, endet mit „/“). */
export function appUrl(): string {
  return `${window.location.origin}${BASIS}`;
}

/** Link auf die Anmeldung mit vorbelegter E-Mail (und optional Zielseite danach). */
export function anmeldeUrl(email?: string | null, weiter?: string): string {
  const q = new URLSearchParams();
  if (email) q.set('email', email);
  if (weiter && weiter !== '/') q.set('weiter', weiter);
  const s = q.toString();
  return `${appUrl()}anmelden${s ? `?${s}` : ''}`;
}

/**
 * Zugangsdaten als schlichter Text (WhatsApp, Mail). Gleicher Wortlaut wie die Mail vom Server
 * (backend/Verein.Api/Plattform/Benutzer.cs, ZugangsText).
 */
export function zugangsText(z: { name: string; email: string; kennwort: string; vereinsname: string; zurueckgesetzt: boolean }): string {
  const basis = appUrl();
  const einleitung = z.zurueckgesetzt
    ? `dein Kennwort für die Vereinsverwaltung von ${z.vereinsname} wurde zurückgesetzt.`
    : `für dich wurde ein Zugang zur Vereinsverwaltung von ${z.vereinsname} eingerichtet.`;
  return [
    `Hallo ${z.name},`,
    '',
    einleitung,
    '',
    'Zum Merken als Favorit/Lesezeichen:',
    basis,
    '',
    `${z.zurueckgesetzt ? 'Anmelden' : 'Erste Anmeldung'}:`,
    `${basis}anmelden?email=${encodeURIComponent(z.email)}`,
    '',
    `Benutzer: ${z.email}`,
    `Kennwort (nur für die nächste Anmeldung): ${z.kennwort}`,
    '',
    'Bei der Anmeldung legst du gleich ein eigenes, neues Kennwort fest.',
    '',
    'Viele Grüße',
    z.vereinsname,
  ].join('\n');
}

/** In die Zwischenablage; ohne sicheren Kontext (http) über ein verstecktes Textfeld. */
export async function inZwischenablage(text: string): Promise<boolean> {
  try {
    if (navigator.clipboard && window.isSecureContext) {
      await navigator.clipboard.writeText(text);
      return true;
    }
  } catch { /* Rückfall unten */ }
  const feld = document.createElement('textarea');
  feld.value = text;
  feld.setAttribute('readonly', '');
  feld.style.position = 'fixed';
  feld.style.opacity = '0';
  document.body.appendChild(feld);
  feld.select();
  let ok = false;
  try {
    ok = document.execCommand('copy');
  } catch {
    ok = false;
  }
  document.body.removeChild(feld);
  return ok;
}
