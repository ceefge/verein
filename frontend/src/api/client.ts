import type {
  Gruppe, Kanal, Konto, Mitglied, MitgliedEingabe, MitgliedListe, Modul, Nachricht, Person, Seite, Session, Termin,
  TerminEingabe, TerminListe,
} from './types';

/** Fehler der API mit Meldung für den Nutzer (ProblemDetails: detail bzw. erste Validierungsmeldung). */
export class ApiError extends Error {
  constructor(public status: number, message: string) {
    super(message);
  }
}

const STORAGE_KEY = 'verein.session';
type Listener = (s: Session | null) => void;
const listeners = new Set<Listener>();

let session: Session | null = (() => {
  try {
    const raw = localStorage.getItem(STORAGE_KEY);
    return raw ? (JSON.parse(raw) as Session) : null;
  } catch {
    return null;
  }
})();

export function getSession(): Session | null {
  return session;
}

export function setSession(s: Session | null) {
  session = s;
  if (s) localStorage.setItem(STORAGE_KEY, JSON.stringify(s));
  else localStorage.removeItem(STORAGE_KEY);
  listeners.forEach((l) => l(s));
}

export function subscribeSession(l: Listener): () => void {
  listeners.add(l);
  return () => listeners.delete(l);
}

/** Gültiges Zugriffs-Token (für SignalR); erneuert bei Bedarf. */
export async function accessToken(): Promise<string> {
  if (session && new Date(session.accessExpiresAt).getTime() - Date.now() < 60_000) await refresh();
  return session?.accessToken ?? '';
}

let refreshing: Promise<boolean> | null = null;

async function refresh(): Promise<boolean> {
  if (!session) return false;
  refreshing ??= (async () => {
    try {
      const res = await fetch('/api/auth/refresh', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ refreshToken: session?.refreshToken }),
      });
      if (!res.ok) {
        setSession(null);
        return false;
      }
      setSession((await res.json()) as Session);
      return true;
    } finally {
      refreshing = null;
    }
  })();
  return refreshing;
}

async function raw(method: string, path: string, body?: unknown, retry = true): Promise<Response> {
  const headers: Record<string, string> = {};
  if (body !== undefined) headers['Content-Type'] = 'application/json';
  if (session) headers.Authorization = `Bearer ${session.accessToken}`;
  const res = await fetch(path, { method, headers, body: body === undefined ? undefined : JSON.stringify(body) });
  if (res.status === 401 && retry && session) {
    if (await refresh()) return raw(method, path, body, false);
  }
  return res;
}

async function json<T>(method: string, path: string, body?: unknown): Promise<T> {
  const res = await raw(method, path, body);
  if (!res.ok) {
    let message = res.status === 403 ? 'Dafür fehlt die Berechtigung.' : `Fehler ${res.status}`;
    try {
      const p = await res.json();
      const first = p.errors ? (Object.values(p.errors)[0] as string[] | undefined)?.[0] : undefined;
      message = first ?? p.detail ?? message;
    } catch { /* kein JSON */ }
    throw new ApiError(res.status, message);
  }
  return (res.status === 204 ? undefined : await res.json()) as T;
}

function qs(params: Record<string, string | number | undefined | null>): string {
  const s = new URLSearchParams();
  for (const [k, v] of Object.entries(params)) if (v !== undefined && v !== null && v !== '') s.set(k, String(v));
  const q = s.toString();
  return q ? `?${q}` : '';
}

export const api = {
  login: (email: string, password: string) => json<Session>('POST', '/api/auth/login', { email, password }),
  logout: (refreshToken: string) => json<void>('POST', '/api/auth/logout', { refreshToken }),
  ich: () => json<Konto>('GET', '/api/auth/ich'),

  module: () => json<Modul[]>('GET', '/api/module'),
  modulSchalten: (key: string, aktiv: boolean) => json<void>('PUT', `/api/module/${key}`, { aktiv }),

  gruppen: () => json<Gruppe[]>('GET', '/api/mitglieder/gruppen'),
  mitglieder: (p: { suche?: string; gruppe?: string; status?: string; seite?: number; groesse?: number }) =>
    json<Seite<MitgliedListe>>('GET', `/api/mitglieder${qs(p)}`),
  mitglied: (id: string) => json<Mitglied>('GET', `/api/mitglieder/${id}`),
  mitgliedAnlegen: (m: MitgliedEingabe) => json<{ id: string }>('POST', '/api/mitglieder', m),
  mitgliedAendern: (id: string, m: MitgliedEingabe) => json<void>('PUT', `/api/mitglieder/${id}`, m),

  termine: (von: Date, bis: Date) =>
    json<TerminListe[]>('GET', `/api/events${qs({ von: von.toISOString(), bis: bis.toISOString() })}`),
  termin: (id: string) => json<Termin>('GET', `/api/events/${id}`),
  terminAnlegen: (t: TerminEingabe) => json<{ id: string; anzahl: number }>('POST', '/api/events', t),
  terminAendern: (id: string, t: TerminEingabe) => json<void>('PUT', `/api/events/${id}`, t),
  terminLoeschen: (id: string, folgende: boolean) => json<{ anzahl: number }>('DELETE', `/api/events/${id}${qs({ folgende: folgende ? 'true' : null })}`),
  anmelden: (id: string, kommentar: string) => json<{ status: string }>('POST', `/api/events/${id}/anmeldung`, { kommentar }),
  abmelden: (id: string) => json<void>('DELETE', `/api/events/${id}/anmeldung`),

  kanaele: () => json<Kanal[]>('GET', '/api/chat/kanaele'),
  nachrichten: (kanalId: string, vor?: string) => json<Nachricht[]>('GET', `/api/chat/kanaele/${kanalId}/nachrichten${qs({ vor })}`),
  senden: (kanalId: string, text: string) => json<Nachricht>('POST', `/api/chat/kanaele/${kanalId}/nachrichten`, { text }),
  gelesen: (kanalId: string, nachrichtId: string) => json<void>('POST', `/api/chat/kanaele/${kanalId}/gelesen`, { nachrichtId }),
  nachrichtLoeschen: (id: string) => json<void>('DELETE', `/api/chat/nachrichten/${id}`),
  kanalMitglieder: (kanalId: string) => json<Person[]>('GET', `/api/chat/kanaele/${kanalId}/mitglieder`),
  personen: (suche: string) => json<Person[]>('GET', `/api/chat/personen${qs({ suche })}`),
  direkt: (kontoId: string) => json<{ id: string }>('POST', '/api/chat/direkt', { kontoId }),
  terminKanal: (terminId: string) => json<{ id: string }>('POST', `/api/chat/termin/${terminId}`),
};
