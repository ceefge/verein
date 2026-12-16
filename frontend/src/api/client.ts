import type {
  Aenderungshistorie,
  ChatOrt, ChatReaktion, KartenDaten, WindQuelle, KartenFlaeche, KartenFluss, KartenGewaesser, SchleuseVereinEingabe, KartenKachel, KartenStatus, KartenStroemung, KartenWetter, KartenWind, Seezeichen, SeezeichenAntwort,
  Zettel, ZettelEingabe, ZettelKurz, TerminAntwortInfo,
  AbrechnungFilter,
  BenutzerEingabe,
  BenutzerZeile,
  KommentarFeed,
  ZugeordnetesBoot,
  KommentarThema,
  EntwurfErgebnis,
  RolleEingabe,
  RolleInfo,
  BeitragsgruppeEingabe,
  BeitragsgruppeMitglied,
  Anlage, Befund, BelegungsArt, Beitragsgruppe, Boot, BootDetail, BootEingabe, BootHaftpflicht, HaftpflichtZeile, BootHistorieZeile, BootsmannRolle, SchadenStatus, BereichKurz, Bereich, Ereignis, Einsatz, Gruppe, GruppeDetail,
  Herkunft, Kanal, Konto, KontoZeile, LaufErgebnis, MeinHafen, Mitglied, MitgliedEingabe, MitgliedListe, Modul, Nachricht,
  Person, PlatzDetail, PlatzEingabe, Seite, Session, Soll, SollSeite, StundenkontoDetail, Termin, TerminEingabe, TerminListe,
  Vorschlag, Warteeintrag, WarteStatus, Zahlungsquelle, Dienst, DienstEinladung, DienstZeile, Einstellungen, MailDetail, MailSeite, MailEinstellungen, MailEinstellungenEingabe, TestErgebnis, SignalEinstellungen, SignalEinstellungenEingabe, SignalTestErgebnis, KiEinstellungen, KiEinstellungenEingabe, TrainingEinstellungen, TrainingEinstellungenEingabe, AssistentStatus, AssistentNachricht, AssistentKontext, AssistentAntwort,
  EntwurfKurz, MahnEinstellungen, MahnVorschlag, MahnSeite, MahnDetail, MahnungKurz, MahnStatus,
  MeineRechnung, RechnungDetail, RechnungSeite, RechnungArt, Tarif, Tarifstufe, Abrechnung,
  ProtokollEintrag, ProtokollSeite, ProtokollFilter, ProtokollTyp, Anmeldesperre, ProtokollEinstellungen,
  Rechtstext, RechtstextArt, RechtstextQuelle, BildObjekt, BildListe, Portrait, BootKurz, BordStand, Steigen, PolareStand, ReservierungListe, KalenderReservierung, KanalInfo, AusblendGrund, ChatVerwaltungKanal, ChatAusgeblendet, SpeicherUebersicht, SpeicherVerwaltung, BootBeschreibung, BootDatei, TidenRevier, TidenKalender, TidenTag, TidenStart, TidenWetter,
  Tor, TorEingabe, TorDetail, MitgliedSchluessel, Schliessmittel, SchliessmittelDetail, SchliessmittelEingabe, AusgabeEingabe,
  Kassenbuch, Kassenbuchung, KassenbuchungEingabe, Kassenzaehlung, KassenKategorie, KassenArt,
  LastschriftUebersicht, MandatArt, MandatEingabe, Zahlweg,
  OrtKurz, OrtDetail, OrtEingabe, OrtEintragEingabe,
} from './types';
import { antwortGesehen, datenspeicherLeeren } from '@/offline/netz';

/** Fehler der API mit Meldung für den Nutzer (ProblemDetails: detail bzw. erste Validierungsmeldung). */
export class ApiError extends Error {
  constructor(public status: number, message: string, public daten?: Record<string, unknown>) {
    super(message);
  }
}

/** Server nicht erreichbar (kein Netz, Zeitüberschreitung): Schreibendes kann in die Warteschlange (offline/warteschlange.ts). */
export class NetzFehler extends ApiError {
  constructor() {
    super(0, 'Keine Verbindung zum Server – bitte später noch einmal versuchen.');
  }
}

/** fetch, das bei fehlendem Netz NetzFehler wirft und Antworten aus dem Offline-Speicher meldet. */
async function holen(adresse: string, init: RequestInit): Promise<Response> {
  let res: Response;
  try {
    res = await fetch(adresse, init);
  } catch {
    throw new NetzFehler();
  }
  antwortGesehen(res);
  return res;
}

const STORAGE_KEY = 'verein.session';

/** Basispfad der App (Vite `base`, z. B. „/verein/“); API-Pfade im Code beginnen mit „/api“. */
export const BASIS = import.meta.env.BASE_URL;
export const url = (pfad: string) => BASIS + pfad.replace(/^\//, '');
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
  // Abgemeldet oder anderes Konto: gespeicherte Daten des bisherigen nicht mehr zeigen.
  if (!s || (session && session.konto.id !== s.konto.id)) datenspeicherLeeren();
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
      const res = await holen(url('/api/auth/refresh'), {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ refreshToken: session?.refreshToken }),
      });
      // Server gestört (z. B. 502 beim Neustart): angemeldet bleiben, später erneut versuchen.
      if (res.status >= 500) return false;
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
  const res = await holen(url(path), { method, headers, body: body === undefined ? undefined : JSON.stringify(body) });
  if (res.status === 401 && retry && session) {
    if (await refresh()) return raw(method, path, body, false);
  }
  return res;
}

export async function json<T>(method: string, path: string, body?: unknown): Promise<T> {
  const res = await raw(method, path, body);
  if (!res.ok) {
    let message = res.status === 403 ? 'Dafür fehlt die Berechtigung.' : `Fehler ${res.status}`;
    let daten: Record<string, unknown> | undefined;
    try {
      const p = await res.json();
      daten = p;
      const first = p.errors ? (Object.values(p.errors)[0] as string[] | undefined)?.[0] : undefined;
      message = first ?? p.detail ?? message;
    } catch { /* kein JSON */ }
    throw new ApiError(res.status, message, daten);
  }
  return (res.status === 204 ? undefined : await res.json()) as T;
}

/** Datei (z. B. PDF) mit Anmeldung laden – für Vorschau per Object-URL oder Download. */
export async function blob(path: string, body?: unknown): Promise<Blob> {
  const res = await raw(body === undefined ? 'GET' : 'POST', path, body);
  if (!res.ok) throw new ApiError(res.status, res.status === 404 ? 'Nicht gefunden.' : `Fehler ${res.status}`);
  return res.blob();
}

/** Dateien als multipart/form-data senden (z. B. Belege); Antwort wie bei json(). */
async function formular<T>(path: string, form: FormData, retry = true): Promise<T> {
  const headers: Record<string, string> = {};
  if (session) headers.Authorization = `Bearer ${session.accessToken}`;
  const res = await holen(url(path), { method: 'POST', headers, body: form });
  if (res.status === 401 && retry && session && await refresh()) return formular<T>(path, form, false);
  if (!res.ok) {
    let message = res.status === 413 ? 'Die Datei ist zu groß.' : res.status === 403 ? 'Dafür fehlt die Berechtigung.' : `Fehler ${res.status}`;
    try {
      const p = await res.json();
      message = (p.errors ? (Object.values(p.errors)[0] as string[] | undefined)?.[0] : undefined) ?? p.detail ?? message;
    } catch { /* kein JSON */ }
    throw new ApiError(res.status, message);
  }
  return (await res.json()) as T;
}

/** Blob als Datei speichern. */
export function herunterladen(b: Blob, dateiname: string) {
  const url = URL.createObjectURL(b);
  const a = document.createElement('a');
  a.href = url;
  a.download = dateiname;
  a.click();
  setTimeout(() => URL.revokeObjectURL(url), 10_000);
}

/** Query-String mit Mehrfachwerten (typ=a&typ=b). */
function qsListe(params: Record<string, string | number | boolean | string[] | undefined | null>): string {
  const s = new URLSearchParams();
  for (const [k, v] of Object.entries(params)) {
    if (Array.isArray(v)) v.forEach((x) => s.append(k, x));
    else if (v !== undefined && v !== null && v !== '' && v !== false) s.set(k, String(v));
  }
  const q = s.toString();
  return q ? `?${q}` : '';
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
  kennwortAendern: (altesKennwort: string, neuesKennwort: string) => json<void>('POST', '/api/auth/kennwort', { altesKennwort, neuesKennwort }),
  kennwortVergessen: (email: string) => json<{ meldung: string }>('POST', '/api/auth/kennwort-vergessen', { email }),
  kennwortNeu: (token: string, kennwort: string) => json<{ email: string }>('POST', '/api/auth/kennwort-neu', { token, kennwort }),

  module: () => json<Modul[]>('GET', '/api/module'),
  modulSchalten: (key: string, aktiv: boolean) => json<void>('PUT', `/api/module/${key}`, { aktiv }),

  gruppen: () => json<Gruppe[]>('GET', '/api/mitglieder/gruppen'),
  mitglieder: (p: { suche?: string; gruppe?: string; status?: string; zahlweg?: Zahlweg; seite?: number; groesse?: number }) =>
    json<Seite<MitgliedListe>>('GET', `/api/mitglieder${qs(p)}`),
  mitglied: (id: string) => json<Mitglied>('GET', `/api/mitglieder/${id}`),
  mitgliedAnlegen: (m: MitgliedEingabe) => json<{ id: string }>('POST', '/api/mitglieder', m),
  mitgliedAendern: (id: string, m: MitgliedEingabe) => json<void>('PUT', `/api/mitglieder/${id}`, m),

  termine: (von: Date, bis: Date) =>
    json<TerminListe[]>('GET', `/api/events${qs({ von: von.toISOString(), bis: bis.toISOString() })}`),
  termin: (id: string) => json<Termin>('GET', `/api/events/${id}`),
  kalenderPdf: (ansicht: 'Tag' | 'Woche' | 'Monat' | 'Jahr', datum: string, nurMeine: boolean, reservierungen = false, nurMeineReservierungen = false) =>
    blob(`/api/events/kalender.pdf${qs({ ansicht, datum, nurMeine: nurMeine ? 'true' : null, reservierungen: reservierungen ? 'true' : null,
      nurMeineReservierungen: reservierungen && nurMeineReservierungen ? 'true' : null })}`),
  terminAnlegen: (t: TerminEingabe) => json<{ id: string; anzahl: number }>('POST', '/api/events', t),
  terminAendern: (id: string, t: TerminEingabe) => json<void>('PUT', `/api/events/${id}`, t),
  terminLoeschen: (id: string, folgende: boolean) => json<{ anzahl: number }>('DELETE', `/api/events/${id}${qs({ folgende: folgende ? 'true' : null })}`),
  anmelden: (id: string, kommentar: string) => json<{ status: string }>('POST', `/api/events/${id}/anmeldung`, { kommentar }),
  abmelden: (id: string) => json<void>('DELETE', `/api/events/${id}/anmeldung`),

  kanaele: () => json<Kanal[]>('GET', '/api/chat/kanaele'),
  chatMischung: (kanaele: string[], vor?: string) => json<Nachricht[]>('GET', `/api/chat/mischung${qsListe({ kanaele, vor })}`),
  chatAusgeblendet: () => json<string[]>('GET', '/api/chat/ausgeblendet'),
  chatAusgeblendetSpeichern: (eintraege: string[]) => json<string[]>('PUT', '/api/chat/ausgeblendet', { eintraege }),
  nachrichten: (kanalId: string, vor?: string) => json<Nachricht[]>('GET', `/api/chat/kanaele/${kanalId}/nachrichten${qs({ vor })}`),
  senden: (kanalId: string, text: string, zusatz: {
    bootId?: string | null; breite?: number | null; laenge?: number | null; anhaenge?: { daten: string; dateiname: string }[];
    aufnahmeZeit?: string | null;
  } = {}) => json<Nachricht>('POST', `/api/chat/kanaele/${kanalId}/nachrichten`, { text, ...zusatz }),
  chatAnhang: (id: string) => blob(`/api/chat/anhaenge/${id}`),
  /** Reaktion setzen bzw. (gleiches Symbol nochmals) zurücknehmen; liefert die Reaktionen der Nachricht. */
  reagieren: (nachrichtId: string, symbol: string) => json<ChatReaktion[]>('POST', `/api/chat/nachrichten/${nachrichtId}/reaktion`, { symbol }),
  booteZugeordnet: () => json<ZugeordnetesBoot[]>('GET', '/api/boote/zugeordnet'),
  gelesen: (kanalId: string, nachrichtId: string) => json<void>('POST', `/api/chat/kanaele/${kanalId}/gelesen`, { nachrichtId }),
  nachrichtLoeschen: (id: string) => json<void>('DELETE', `/api/chat/nachrichten/${id}`),
  kanalMitglieder: (kanalId: string) => json<Person[]>('GET', `/api/chat/kanaele/${kanalId}/mitglieder`),
  kanalAnlegen: (name: string, mitglieder: string[]) => json<{ id: string }>('POST', '/api/chat/kanaele', { name, mitglieder }),
  kanalInfo: (kanalId: string) => json<KanalInfo>('GET', `/api/chat/kanaele/${kanalId}/info`),
  kanalMitgliedHinzu: (kanalId: string, kontoId: string) => json<void>('POST', `/api/chat/kanaele/${kanalId}/mitglieder`, { kontoId }),
  kanalMitgliedEntfernen: (kanalId: string, kontoId: string) => json<void>('DELETE', `/api/chat/kanaele/${kanalId}/mitglieder/${kontoId}`),
  kanalModerator: (kanalId: string, kontoId: string, moderator: boolean) =>
    json<void>('PUT', `/api/chat/kanaele/${kanalId}/moderatoren/${kontoId}`, { moderator }),
  kanalUmbenennen: (kanalId: string, name: string) => json<void>('PUT', `/api/chat/kanaele/${kanalId}/name`, { name }),
  kanalInaktiv: (kanalId: string, inaktiv: boolean) => json<void>('PUT', `/api/chat/kanaele/${kanalId}/inaktiv`, { inaktiv }),
  kanalLoeschen: (kanalId: string) => json<void>('DELETE', `/api/chat/kanaele/${kanalId}`),
  nachrichtAusblenden: (id: string, grund: AusblendGrund | null) =>
    grund ? json<void>('POST', `/api/chat/nachrichten/${id}/ausblenden`, { grund }) : json<void>('DELETE', `/api/chat/nachrichten/${id}/ausblenden`),
  anhangAusblenden: (id: string, grund: AusblendGrund | null) =>
    grund ? json<void>('POST', `/api/chat/anhaenge/${id}/ausblenden`, { grund }) : json<void>('DELETE', `/api/chat/anhaenge/${id}/ausblenden`),
  chatVerwaltungKanaele: () => json<ChatVerwaltungKanal[]>('GET', '/api/chat/verwaltung/kanaele'),
  chatAusgeblendetListe: () => json<ChatAusgeblendet[]>('GET', '/api/chat/verwaltung/ausgeblendet'),
  chatAnhangEntfernen: (id: string) => json<void>('DELETE', `/api/chat/verwaltung/anhaenge/${id}`),
  chatEinstellung: () => json<{ chatInaktivMonate: number }>('GET', '/api/chat/verwaltung/einstellung'),
  chatEinstellungSpeichern: (chatInaktivMonate: number) => json<void>('PUT', '/api/chat/verwaltung/einstellung', { chatInaktivMonate }),
  personen: (suche: string) => json<Person[]>('GET', `/api/chat/personen${qs({ suche })}`),
  direkt: (kontoId: string) => json<{ id: string }>('POST', '/api/chat/direkt', { kontoId }),
  terminKanal: (terminId: string) => json<{ id: string }>('POST', `/api/chat/termin/${terminId}`),

  // Gruppen, Historie
  gruppe: (id: string) => json<GruppeDetail>('GET', `/api/mitglieder/gruppen/${id}`),
  gruppeAnlegen: (name: string, beschreibung: string) => json<{ id: string }>('POST', '/api/mitglieder/gruppen', { name, beschreibung }),
  gruppeAendern: (id: string, name: string, beschreibung: string) => json<void>('PUT', `/api/mitglieder/gruppen/${id}`, { name, beschreibung }),
  gruppeLoeschen: (id: string) => json<void>('DELETE', `/api/mitglieder/gruppen/${id}`),
  gruppeZuordnen: (id: string, mitgliedIds: string[]) => json<{ anzahl: number }>('POST', `/api/mitglieder/gruppen/${id}/mitglieder`, { mitgliedIds }),
  gruppeEntfernen: (id: string, mitgliedId: string) => json<void>('DELETE', `/api/mitglieder/gruppen/${id}/mitglieder/${mitgliedId}`),
  beitragsgruppen: () => json<Beitragsgruppe[]>('GET', '/api/mitglieder/beitragsgruppen'),
  beitragsgruppeAnlegen: (g: BeitragsgruppeEingabe) => json<{ id: string }>('POST', '/api/mitglieder/beitragsgruppen', g),
  beitragsgruppeAendern: (id: string, g: BeitragsgruppeEingabe) => json<void>('PUT', `/api/mitglieder/beitragsgruppen/${id}`, g),
  beitragsgruppeMitglieder: (id: string, alle: boolean) =>
    json<BeitragsgruppeMitglied[]>('GET', `/api/mitglieder/beitragsgruppen/${id}/mitglieder${qs({ alle: alle ? 'true' : undefined })}`),
  historie: (id: string, art?: string) => json<Ereignis[]>('GET', `/api/mitglieder/${id}/historie${qs({ art })}`),
  notiz: (id: string, art: 'Notiz' | 'Kontakt', datum: string, text: string) => json<void>('POST', `/api/mitglieder/${id}/historie`, { art, datum, text }),

  // Beiträge
  beitraege: (p: { jahr?: number; status?: string; herkunft?: string; suche?: string; seite?: number; groesse?: number }) =>
    json<SollSeite>('GET', `/api/beitraege${qs(p)}`),
  beitraegeMitglied: (id: string | 'ich') => json<Soll[]>('GET', id === 'ich' ? '/api/beitraege/ich' : `/api/beitraege/mitglied/${id}`),
  beitragslauf: (jahr: number, speichern: boolean) => json<LaufErgebnis>('POST', '/api/beitraege/lauf', { jahr, speichern }),
  forderungAnlegen: (f: { mitgliedId: string; jahr: number; herkunft: Herkunft; zweck: string; betrag: number; faellig: string | null }) =>
    json<{ id: string }>('POST', '/api/beitraege', f),
  zahlung: (id: string, z: { betrag: number; datum: string; quelle: Zahlungsquelle; bemerkung: string }) => json<void>('POST', `/api/beitraege/${id}/zahlungen`, z),
  storno: (id: string, grund: string) => json<void>('POST', `/api/beitraege/${id}/storno`, { grund }),

  // Arbeitsstunden
  stunden: (id: string | 'ich', jahr: number) =>
    json<StundenkontoDetail>('GET', id === 'ich' ? `/api/arbeitsstunden/ich${qs({ jahr })}` : `/api/arbeitsstunden/mitglied/${id}${qs({ jahr })}`),
  stundenKonten: (jahr: number, suche: string, nurFehl: boolean) =>
    json<KontoZeile[]>('GET', `/api/arbeitsstunden/konten${qs({ jahr, suche, nurFehl: nurFehl ? 'true' : null })}`),
  stundenOffen: () => json<Einsatz[]>('GET', '/api/arbeitsstunden/offen'),
  stundenTermine: () => json<{ id: string; titel: string; beginn: string }[]>('GET', '/api/arbeitsstunden/termine'),
  stundenErfassen: (e: { mitgliedId?: string | null; datum: string; stunden: number; taetigkeit: string; terminId?: string | null }) =>
    json<{ id: string; status: string }>('POST', '/api/arbeitsstunden', e),
  stundenPruefen: (id: string, bestaetigt: boolean, begruendung: string) => json<void>('POST', `/api/arbeitsstunden/${id}/pruefen`, { bestaetigt, begruendung }),
  stundenLoeschen: (id: string) => json<void>('DELETE', `/api/arbeitsstunden/${id}`),
  zettelListe: (jahr: number) => json<ZettelKurz[]>('GET', `/api/arbeitsstunden/zettel${qs({ jahr })}`),
  zettel: (id: string) => json<Zettel>('GET', `/api/arbeitsstunden/zettel/${id}`),
  zettelAnlegen: (z: ZettelEingabe) => json<{ id: string; zeilen: number; stunden: number }>('POST', '/api/arbeitsstunden/zettel', z),
  zettelAendern: (id: string, z: ZettelEingabe) => json<Zettel>('PUT', `/api/arbeitsstunden/zettel/${id}`, z),
  zettelLoeschen: (id: string) => json<void>('DELETE', `/api/arbeitsstunden/zettel/${id}`),
  zettelListePdf: (jahr: number) => blob(`/api/arbeitsstunden/zettel/liste.pdf${qs({ jahr })}`),
  zettelPdf: (id: string) => blob(`/api/arbeitsstunden/zettel/${id}/pdf`),

  // Hafen
  bereiche: () => json<BereichKurz[]>('GET', '/api/hafen/bereiche'),
  plaetze: (anlage: Anlage, stichtag: string) => json<Bereich[]>('GET', `/api/hafen/plaetze${qs({ anlage, stichtag })}`),
  platz: (id: string) => json<PlatzDetail>('GET', `/api/hafen/plaetze/${id}`),
  platzAnlegen: (p: PlatzEingabe) => json<{ id: string }>('POST', '/api/hafen/plaetze', p),
  platzAendern: (id: string, p: PlatzEingabe) => json<void>('PUT', `/api/hafen/plaetze/${id}`, p),
  boote: (suche: string) => json<Boot[]>('GET', `/api/boote${qs({ suche })}`),
  booteUebersicht: (suche: string) => json<BootKurz[]>('GET', `/api/boote/uebersicht${qs({ suche })}`),
  bootKurz: (id: string) => json<BootKurz>('GET', `/api/boote/${id}/kurz`),
  bootAnlegen: (b: BootEingabe) => json<{ id: string }>('POST', '/api/boote', b),
  bootAendern: (id: string, b: BootEingabe) => json<void>('PUT', `/api/boote/${id}`, b),
  boot: (id: string) => json<BootDetail>('GET', `/api/boote/${id}`),
  bootAktePdf: (id: string, teile: string[]) => blob(`/api/boote/${id}/akte.pdf${qs({ teile: teile.join(',') })}`),
  bootHaftpflicht: (id: string) => json<BootHaftpflicht>('GET', `/api/boote/${id}/haftpflicht`),
  haftpflichtHochladen: (id: string, e: { versicherer: string; policennummer: string; gueltigBis: string | null; daten: string; dateiname: string }) =>
    json<{ id: string }>('POST', `/api/boote/${id}/haftpflicht`, e),
  haftpflichtDatei: (nid: string) => blob(`/api/boote/haftpflicht/${nid}/datei`),
  bootLogbuch: (id: string, e: { text: string; oeffentlich: boolean; daten: string | null; dateiname: string | null;
    aufnahmeZeit?: string | null; breite?: number | null; laenge?: number | null; zeit?: string | null; schaden?: boolean; schadenTitel?: string | null }) =>
    json<BootHistorieZeile[]>('POST', `/api/boote/${id}/logbuch`, e),
  bootLogbuchAendern: (id: string, eintragId: string, text: string, zeit: string | null) =>
    json<BootHistorieZeile[]>('PUT', `/api/boote/${id}/historie/${eintragId}`, { text, zeit }),
  bootLogbuchOeffentlich: (id: string, eintragId: string, oeffentlich: boolean) =>
    json<BootHistorieZeile[]>('PUT', `/api/boote/${id}/historie/${eintragId}/oeffentlich`, { oeffentlich }),
  bootLogbuchAnhang: (eintragId: string) => blob(`/api/boote/logbuch/${eintragId}/anhang`),
  haftpflichtPruefen: (nid: string, e: { verifiziert: boolean; gueltigBis: string | null; bemerkung: string }) =>
    json<void>('PUT', `/api/boote/haftpflicht/${nid}/pruefung`, e),
  haftpflichtLoeschen: (nid: string) => json<void>('DELETE', `/api/boote/haftpflicht/${nid}`),
  haftpflichtAuswertung: (anlage: string) => json<HaftpflichtZeile[]>('GET', `/api/boote/haftpflicht${qs({ anlage })}`),
  haftpflichtErinnern: (bootIds: string[], weg: 'chat' | 'mail', text: string) =>
    json<{ gesendet: number; uebersprungen: string[] }>('POST', '/api/boote/haftpflicht/erinnern', { bootIds, weg, text }),
  bootHistorie: (id: string) => json<BootHistorieZeile[]>('GET', `/api/boote/${id}/historie`),
  bootNotiz: (id: string, text: string) => json<BootHistorieZeile[]>('POST', `/api/boote/${id}/historie`, { text }),
  bootNotizLoeschen: (id: string, eintragId: string) => json<BootHistorieZeile[]>('DELETE', `/api/boote/${id}/historie/${eintragId}`),
  bootsmannAnlegen: (id: string, mitgliedId: string, rolle: BootsmannRolle, von: string) =>
    json<void>('POST', `/api/boote/${id}/bootsleute`, { mitgliedId, rolle, von }),
  bootsverwalterAnlegen: (id: string, kontoId: string, von: string, rolle: BootsmannRolle = 'Verwalter') =>
    json<void>('POST', `/api/boote/${id}/bootsleute`, { kontoId, rolle, von }),
  einweisungEintragen: (id: string, kontoId: string, einweiserKontoId: string | null, datum: string) =>
    json<void>('POST', `/api/boote/${id}/bootsleute`, { kontoId, rolle: 'Eingewiesen', von: datum, einweiserKontoId }),
  bootsmannRolle: (id: string, bootsmannId: string, rolle: BootsmannRolle) =>
    json<void>('PUT', `/api/boote/${id}/bootsleute/${bootsmannId}/rolle`, { rolle }),
  fremdbootAnlegen: (d: { name: string; typ: string; fremdEigner: string; liegeort: string; laenge: number | null; ichSelbst?: boolean }) =>
    json<{ id: string }>('POST', '/api/boote/fremd', d),
  bootPolare: (id: string) => json<PolareStand>('GET', `/api/boote/${id}/polare`),
  bootPolareSpeichern: (id: string, text: string) => json<PolareStand>('PUT', `/api/boote/${id}/polare`, { text }),
  bord: (id: string) => json<BordStand>('GET', `/api/boote/${id}/bord`),
  einsteigen: (id: string, s: Steigen = {}) => json<BordStand>('POST', `/api/boote/${id}/bord/einsteigen`, s),
  aussteigen: (id: string, s: Steigen = {}) => json<BordStand>('POST', `/api/boote/${id}/bord/aussteigen`, s),
  mitfahrerEintragen: (id: string, d: Steigen & { kontoId?: string | null; gast?: string | null }) => json<BordStand>('POST', `/api/boote/${id}/bord`, d),
  mitfahrerAussteigen: (id: string, mitfahrtId: string, s: Steigen = {}) => json<BordStand>('POST', `/api/boote/${id}/bord/${mitfahrtId}/aussteigen`, s),
  fahrtEnde: (id: string, s: Steigen = {}) => json<BordStand>('POST', `/api/boote/${id}/bord/ende`, s),
  bootsmannBeenden: (id: string, bootsmannId: string, bis: string) => json<void>('POST', `/api/boote/${id}/bootsleute/${bootsmannId}/beenden`, { bis }),
  schadenMelden: (id: string, titel: string, beschreibung: string) => json<{ id: string }>('POST', `/api/boote/${id}/schaeden`, { titel, beschreibung }),
  schadenStatus: (id: string, schadenId: string, status: SchadenStatus, bemerkung: string, version: number) =>
    json<void>('PUT', `/api/boote/${id}/schaeden/${schadenId}/status`, { status, bemerkung, version }),
  platzPruefen: (platzId: string, bootId: string, von: string, bis: string | null) =>
    json<Befund[]>('POST', '/api/hafen/pruefen', { platzId, bootId, von, bis }),
  vorschlaege: (bootId: string, von: string, bis: string | null, anlage: Anlage) =>
    json<Vorschlag[]>('GET', `/api/hafen/vorschlaege${qs({ bootId, von, bis, anlage })}`),
  belegen: (b: { platzId: string; bootId: string; von: string; bis: string | null; art: BelegungsArt; bemerkung: string; uebergehen: string }) =>
    json<{ id: string; befunde: Befund[] }>('POST', '/api/hafen/belegungen', b),
  belegungBeenden: (id: string, bis: string) => json<void>('POST', `/api/hafen/belegungen/${id}/beenden`, { bis }),
  warteliste: (anlage?: Anlage) => json<Warteeintrag[]>('GET', `/api/hafen/warteliste${qs({ anlage })}`),
  warteAnlegen: (w: { mitgliedId: string; anlage: Anlage; eingang: string | null; wunschLaenge: number | null; wunschBreite: number | null; wunschTiefgang: number | null; bemerkung: string }) =>
    json<{ id: string }>('POST', '/api/hafen/warteliste', w),
  warteStatus: (id: string, status: WarteStatus) => json<void>('PUT', `/api/hafen/warteliste/${id}/status`, { status }),
  // Arbeitsdienste
  dienste: (zeitraum: 'kommend' | 'vergangen') => json<DienstZeile[]>('GET', `/api/arbeitsstunden/dienste${qs({ zeitraum })}`),
  dienst: (id: string) => json<Dienst>('GET', `/api/arbeitsstunden/dienste/${id}`),
  dienstEinladen: (d: DienstEinladung) => json<{ id: string }>('POST', '/api/arbeitsstunden/dienste', d),
  dienstAbsagen: (id: string) => json<void>('POST', `/api/arbeitsstunden/dienste/${id}/absagen`),
  dienstStunden: (id: string, stunden: number, taetigkeit: string) =>
    json<{ id: string }>('POST', `/api/arbeitsstunden/dienste/${id}/stunden`, { stunden, taetigkeit }),
  dienstErfassen: (id: string, mitgliedId: string, stunden: number, taetigkeit: string) =>
    json<{ id: string }>('POST', `/api/arbeitsstunden/dienste/${id}/erfassen`, { mitgliedId, stunden, taetigkeit }),

  // Konto, Postausgang
  einstellungen: () => json<Einstellungen>('GET', '/api/konto/einstellungen'),
  einstellungenSpeichern: (e: Pick<Einstellungen, 'chatMail' | 'chatMailUhrzeit' | 'termineMail' | 'tidenStart' | 'tidenHafen' | 'tidenWarnungen' | 'logbuchPrivat' | 'chatWeg'>) =>
    json<void>('PUT', '/api/konto/einstellungen', e),
  signalCode: (nummer: string) => json<{ nummer: string }>('POST', '/api/konto/signal/code', { nummer }),
  signalBestaetigen: (code: string) => json<void>('POST', '/api/konto/signal/bestaetigen', { code }),
  signalEntfernen: () => json<void>('DELETE', '/api/konto/signal'),
  terminAntwortInfo: (t: string) => json<TerminAntwortInfo>('GET', `/api/events/antwort${qs({ t })}`),
  terminAntworten: (token: string, zusage: boolean) => json<{ status: string }>('POST', '/api/events/antwort', { token, zusage }),
  mails: (p: { status?: string; anlass?: string; kanal?: string; suche?: string; seite?: number }) => json<MailSeite>('GET', `/api/verwaltung/mails${qs(p)}`),
  mail: (id: string) => json<MailDetail>('GET', `/api/verwaltung/mails/${id}`),
  mailAnhang: (id: string, anhangId: string) => blob(`/api/verwaltung/mails/${id}/anhaenge/${anhangId}`),
  mailWiederholen: (id: string) => json<void>('POST', `/api/verwaltung/mails/${id}/wiederholen`),
  mailEinstellungen: () => json<MailEinstellungen>('GET', '/api/verwaltung/mail-einstellungen'),
  mailEinstellungenSpeichern: (e: MailEinstellungenEingabe) => json<MailEinstellungen>('PUT', '/api/verwaltung/mail-einstellungen', e),
  mailEinstellungenZuruecksetzen: () => json<MailEinstellungen>('DELETE', '/api/verwaltung/mail-einstellungen'),
  mailVerbindungTesten: (e: MailEinstellungenEingabe) => json<TestErgebnis>('POST', '/api/verwaltung/mail-einstellungen/test', e),
  mailTestmail: (e: MailEinstellungenEingabe) => json<TestErgebnis>('POST', '/api/verwaltung/mail-einstellungen/testmail', e),
  signalEinstellungen: () => json<SignalEinstellungen>('GET', '/api/verwaltung/signal-einstellungen'),
  signalEinstellungenSpeichern: (e: SignalEinstellungenEingabe) => json<SignalEinstellungen>('PUT', '/api/verwaltung/signal-einstellungen', e),
  signalEinstellungenZuruecksetzen: () => json<SignalEinstellungen>('DELETE', '/api/verwaltung/signal-einstellungen'),
  signalPruefen: (e: SignalEinstellungenEingabe) => json<SignalTestErgebnis>('POST', '/api/verwaltung/signal-einstellungen/test', e),
  signalRegistrieren: (e: SignalEinstellungenEingabe, captcha: string, sprachanruf: boolean) =>
    json<SignalTestErgebnis>('POST', '/api/verwaltung/signal-einstellungen/registrieren', { ...e, captcha, sprachanruf }),
  signalRegistrierungBestaetigen: (e: SignalEinstellungenEingabe, code: string) =>
    json<SignalTestErgebnis>('POST', '/api/verwaltung/signal-einstellungen/bestaetigen', { ...e, code }),
  signalTestnachricht: (e: SignalEinstellungenEingabe) => json<SignalTestErgebnis>('POST', '/api/verwaltung/signal-einstellungen/testnachricht', e),
  trainingEinstellungen: () => json<TrainingEinstellungen>('GET', '/api/verwaltung/training'),
  trainingEinstellungenSpeichern: (e: TrainingEinstellungenEingabe) => json<TrainingEinstellungen>('PUT', '/api/verwaltung/training', e),
  trainingStatus: () => json<{ aktiv: boolean }>('GET', '/api/training/status'),
  trainingAbsprung: () => json<{ url: string }>('POST', '/api/training/absprung'),
  kiEinstellungen: () => json<KiEinstellungen>('GET', '/api/verwaltung/ki'),
  kiEinstellungenSpeichern: (e: KiEinstellungenEingabe) => json<KiEinstellungen>('PUT', '/api/verwaltung/ki', e),
  kiVerbindungTesten: (e: KiEinstellungenEingabe) => json<TestErgebnis>('POST', '/api/verwaltung/ki/test', e),
  assistentStatus: () => json<AssistentStatus>('GET', '/api/assistent/status'),
  assistentFrage: (nachrichten: AssistentNachricht[], kontext: AssistentKontext) =>
    json<AssistentAntwort>('POST', '/api/assistent/frage', { nachrichten, kontext }),

  // Rechnungen
  rechnungen: (p: { art?: RechnungArt; status?: string; jahr?: number; suche?: string; seite?: number; zahlweg?: Zahlweg }) =>
    json<RechnungSeite>('GET', `/api/beitraege/rechnungen${qs(p)}`),
  rechnungZahlweg: (id: string, zahlweg: Zahlweg) => json<void>('PUT', `/api/beitraege/rechnungen/${id}/zahlweg`, { zahlweg }),
  rechnung: (id: string) => json<RechnungDetail>('GET', `/api/beitraege/rechnungen/${id}`),
  rechnungPdf: (id: string) => blob(`/api/beitraege/rechnungen/${id}/pdf`),
  rechnungLoeschen: (id: string) => json<void>('DELETE', `/api/beitraege/rechnungen/${id}`),
  rechnungsEntwuerfe: (jahr: number, art: RechnungArt) =>
    json<{ neu: number; ergaenzt: number; positionen: number }>('POST', '/api/beitraege/rechnungen/entwuerfe', { jahr, art }),
  rechnungenPruefen: (ids: string[], geprueft: boolean) => json<{ anzahl: number }>('POST', '/api/beitraege/rechnungen/pruefen', { ids, geprueft }),
  rechnungenVersenden: (p: { ids?: string[]; alleGeprueften?: boolean; max?: number }) =>
    json<{ perMail: number; perPost: number; entfallen: number; post: string[]; ohneMandat: number }>('POST', '/api/beitraege/rechnungen/versenden', p),
  // SEPA-Lastschrift: Zahlungsweise und Mandate je Mitglied
  lastschrift: (mitgliedId: string) => json<LastschriftUebersicht>('GET', `/api/beitraege/lastschrift/mitglied/${mitgliedId}`),
  mandatAnlegen: (mitgliedId: string, m: MandatEingabe) => json<LastschriftUebersicht>('POST', `/api/beitraege/lastschrift/mitglied/${mitgliedId}/mandate`, m),
  zahlungsweise: (mitgliedId: string, zahlungsweise: Zahlweg) =>
    json<LastschriftUebersicht>('PUT', `/api/beitraege/lastschrift/mitglied/${mitgliedId}/zahlungsweise`, { zahlungsweise }),
  mandatAendern: (id: string, m: { unterschrieben: string; kontoinhaber: string; bic: string; art: MandatArt; version: number }) =>
    json<LastschriftUebersicht>('PUT', `/api/beitraege/lastschrift/mandate/${id}`, m),
  mandatWiderrufen: (id: string, datum: string, notiz: string) =>
    json<LastschriftUebersicht>('POST', `/api/beitraege/lastschrift/mandate/${id}/widerruf`, { datum, notiz }),
  mandatIban: (id: string) => json<{ iban: string }>('GET', `/api/beitraege/lastschrift/mandate/${id}/iban`),
  mandatScanHochladen: (id: string, datei: File) => {
    const form = new FormData();
    form.append('datei', datei, datei.name);
    return formular<LastschriftUebersicht>(`/api/beitraege/lastschrift/mandate/${id}/scan`, form);
  },
  mandatScan: (id: string) => blob(`/api/beitraege/lastschrift/mandate/${id}/scan`),
  lastschriftEinzugCsv: (p: { von?: string; bis?: string }) => blob(`/api/beitraege/lastschrift/einzug.csv${qs(p)}`),
  rechnungenDruck: (p: { ids?: string[]; jahr?: number; art?: RechnungArt }) =>
    blob(`/api/beitraege/rechnungen/druck${p.ids?.length ? '?' + p.ids.map((i) => `ids=${i}`).join('&') : qs({ jahr: p.jahr, art: p.art })}`),
  // Liegeplatzabrechnung und Bootsliste
  hafenTarif: () => json<Tarif>('GET', '/api/hafen/tarif'),
  hafenTarifSpeichern: (anlage: Anlage, stufen: Tarifstufe[]) => json<void>('PUT', '/api/hafen/tarif', { anlage, stufen }),
  hafenAbrechnung: (jahr: number, anlage: Anlage, filter: AbrechnungFilter = {}) =>
    json<Abrechnung>('GET', `/api/hafen/abrechnung${qs({ jahr, anlage, mitgliedId: filter.mitgliedId, bootId: filter.bootId })}`),
  hafenAbrechnen: (jahr: number, anlage: Anlage, filter: AbrechnungFilter = {}) =>
    json<{ forderungen: number; entwuerfe: EntwurfErgebnis }>('POST', '/api/hafen/abrechnung', { jahr, anlage, ...filter }),
  beitragEinzel: (jahr: number, mitgliedId: string, speichern: boolean) =>
    json<{ lauf: LaufErgebnis; entwuerfe: EntwurfErgebnis | null }>('POST', '/api/beitraege/einzel', { jahr, mitgliedId, speichern }),
  benutzer: () => json<BenutzerZeile[]>('GET', '/api/verwaltung/benutzer'),
  benutzerRollen: () => json<RolleInfo[]>('GET', '/api/verwaltung/benutzer/rollen'),
  rolleAnlegen: (r: RolleEingabe) => json<RolleInfo>('POST', '/api/verwaltung/benutzer/rollen', r),
  rolleAendern: (id: string, r: RolleEingabe) => json<RolleInfo>('PUT', `/api/verwaltung/benutzer/rollen/${id}`, r),
  rolleLoeschen: (id: string) => json<void>('DELETE', `/api/verwaltung/benutzer/rollen/${id}`),
  benutzerAnlegen: (b: BenutzerEingabe) => json<{ id: string; kennwort: string; vereinsname: string }>('POST', '/api/verwaltung/benutzer', b),
  benutzerAendern: (id: string, b: BenutzerEingabe) => json<void>('PUT', `/api/verwaltung/benutzer/${id}`, b),
  benutzerKennwort: (id: string) => json<{ id: string; kennwort: string; vereinsname: string }>('POST', `/api/verwaltung/benutzer/${id}/kennwort`),
  benutzerZugangSenden: (id: string, kennwort: string, zurueckgesetzt: boolean) =>
    json<void>('POST', `/api/verwaltung/benutzer/${id}/zugang-senden`, { kennwort, zurueckgesetzt }),
  benutzerMailversand: () => json<{ eingerichtet: boolean }>('GET', '/api/verwaltung/benutzer/mailversand'),
  /** Leer (undefined), wenn die Anzeige auf der Startseite abgeschaltet ist. */
  kalenderReservierungen: (von: Date, bis: Date, nurMeine: boolean) =>
    json<KalenderReservierung[]>('GET', `/api/boote/reservierungen${qs({ von: von.toISOString(), bis: bis.toISOString(), nurMeine: nurMeine ? 'true' : null })}`),
  reservierungen: (bootId: string) => json<ReservierungListe>('GET', `/api/boote/${bootId}/reservierungen`),
  reservieren: (bootId: string, r: { von: string; bis: string; mitgliedId?: string | null; bemerkung?: string }) =>
    json<{ id: string }>('POST', `/api/boote/${bootId}/reservierungen`, r),
  reservierungLoeschen: (bootId: string, id: string) => json<void>('DELETE', `/api/boote/${bootId}/reservierungen/${id}`),
  tidenStart: () => json<TidenStart | undefined>('GET', '/api/tiden/start'),
  tidenReviere: () => json<TidenRevier[]>('GET', '/api/tiden'),
  tidenKalender: (id: string, von: string, bis: string) => json<TidenKalender>('GET', `/api/tiden/${encodeURIComponent(id)}${qs({ von, bis })}`),
  tidenTag: (id: string, datum: string) => json<TidenTag>('GET', `/api/tiden/${encodeURIComponent(id)}/tag${qs({ datum })}`),
  /** Wettervorhersage des DWD für den Hafen; undefined, wenn abgeschaltet. */
  tidenWetter: (id: string) => json<TidenWetter | undefined>('GET', `/api/tiden/${encodeURIComponent(id)}/wetter`),
  tidenPdf: (id: string, monat: string) => blob(`/api/tiden/${encodeURIComponent(id)}/kalender.pdf${qs({ monat })}`),
  tidenJahrPdf: (id: string, jahr: number) => blob(`/api/tiden/${encodeURIComponent(id)}/jahr.pdf${qs({ jahr: String(jahr) })}`),
  tidenAktualisieren: () => json<{ aktualisiert: number }>('POST', '/api/tiden/aktualisieren'),
  tidenKarte: () => json<KartenDaten>('GET', '/api/tiden/karte'),
  tidenKarteStatus: () => json<KartenStatus>('GET', '/api/tiden/karte/status'),
  tidenKarteWetter: () => json<KartenWetter[] | undefined>('GET', '/api/tiden/karte/wetter'),
  tidenKarteKachel: (z: number, x: number, y: number, version: string) =>
    json<KartenKachel>('GET', `/api/tiden/karte/kachel/${z}/${x}/${y}${qs({ v: version })}`),
  tidenSeezeichen: () => json<SeezeichenAntwort>('GET', '/api/tiden/karte/seezeichen'),
  tidenGewaesser: () => json<KartenGewaesser>('GET', '/api/tiden/karte/gewaesser'),
  tidenSeen: (stand: string) => json<KartenFlaeche[]>('GET', `/api/tiden/karte/seen?v=${encodeURIComponent(stand)}`),
  tidenFlaechen: (x: number, y: number, stand: string) => json<KartenFlaeche[]>('GET', `/api/tiden/karte/flaechen/${x}/${y}?v=${encodeURIComponent(stand)}`),
  tidenFluesse: (stand: string) => json<KartenFluss[]>('GET', `/api/tiden/karte/fluesse?v=${encodeURIComponent(stand)}`),
  schleuseSpeichern: (e: SchleuseVereinEingabe) => json<void>('PUT', '/api/tiden/karte/schleusen', e),
  schleuseZuruecksetzen: (schluessel: string) => json<void>('DELETE', `/api/tiden/karte/schleusen?schluessel=${encodeURIComponent(schluessel)}`),
  tidenSeezeichenKachel: (x: number, y: number, stand: string) =>
    json<Seezeichen[]>('GET', `/api/tiden/karte/seezeichen/${x}/${y}${qs({ v: stand })}`),
  tidenKarteWind: () => json<KartenWind | undefined>('GET', '/api/tiden/karte/wind'),
  tidenWindQuellen: () => json<WindQuelle[]>('GET', '/api/tiden/karte/wind/quellen'),
  tidenWindModell: (quelle: string) => json<KartenWind>('GET', `/api/tiden/karte/wind/modell/${encodeURIComponent(quelle)}`),
  tidenKarteStroemung: (pruefen = false) => json<KartenStroemung>('GET', `/api/tiden/karte/stroemung${pruefen ? '?pruefen=true' : ''}`),
  chatOrte: (tage?: number) => json<ChatOrt[]>('GET', `/api/chat/orte${qs({ tage })}`),
  // Markierte Orte der Karte (privat oder für alle im Verein), mit Einträgen wie im Chat.
  orte: () => json<OrtKurz[]>('GET', '/api/tiden/orte'),
  ort: (id: string) => json<OrtDetail>('GET', `/api/tiden/orte/${id}`),
  ortAnlegen: (o: OrtEingabe & Partial<OrtEintragEingabe>) => json<OrtDetail>('POST', '/api/tiden/orte', o),
  ortAendern: (id: string, o: OrtEingabe) => json<OrtDetail>('PUT', `/api/tiden/orte/${id}`, o),
  ortLoeschen: (id: string) => json<void>('DELETE', `/api/tiden/orte/${id}`),
  ortEintrag: (id: string, e: OrtEintragEingabe) => json<OrtDetail>('POST', `/api/tiden/orte/${id}/eintraege`, e),
  ortEintragAendern: (eid: string, text: string, sterne: number | null) => json<OrtDetail>('PUT', `/api/tiden/orte/eintraege/${eid}`, { text, sterne }),
  ortEintragLoeschen: (eid: string) => json<OrtDetail>('DELETE', `/api/tiden/orte/eintraege/${eid}`),
  ortFoto: (fid: string) => blob(`/api/tiden/orte/fotos/${fid}`),
  bootslistePdf: (sortierung: 'eigner' | 'boot') => blob(`/api/boote/liste.pdf${qs({ sortierung })}`),
  belegungPdf: (anlage: Anlage, stichtag: string, inhalt: 'liste' | 'beides' | 'grafik', svg: string | null) =>
    blob('/api/hafen/belegung.pdf', { anlage, stichtag, inhalt, svg }),
  rechnungFuer: (p: { mitgliedId?: string; sollIds?: string[] }) => json<{ neu: number; ergaenzt: number; ids: string[] }>('POST', '/api/beitraege/rechnungen/fuer', p),
  rechnungEntwuerfeMitglied: (id: string) => json<EntwurfKurz[]>('GET', `/api/beitraege/rechnungen/mitglied/${id}/entwuerfe`),
  mahnLauf: (speichern: boolean) => json<{ vorschlaege: MahnVorschlag[]; erzeugt: number }>('POST', '/api/beitraege/mahnungen/lauf', { speichern }),
  mahnErzeugen: (p: { mitgliedId?: string; sollIds?: string[] }) => json<{ anzahl: number; ids: string[]; stufe: number }>('POST', '/api/beitraege/mahnungen/erzeugen', p),
  mahnungen: (p: { status?: MahnStatus; suche?: string; seite?: number }) => json<MahnSeite>('GET', `/api/beitraege/mahnungen${qs(p)}`),
  mahnung: (id: string) => json<MahnDetail>('GET', `/api/beitraege/mahnungen/${id}`),
  mahnPdf: (id: string) => blob(`/api/beitraege/mahnungen/${id}/pdf`),
  mahnPruefen: (ids: string[], geprueft: boolean) => json<{ anzahl: number }>('POST', '/api/beitraege/mahnungen/pruefen', { ids, geprueft }),
  mahnVersenden: (p: { ids?: string[]; alleGeprueften?: boolean; max?: number }) =>
    json<{ perMail: number; perPost: number; entfallen: number; post: string[] }>('POST', '/api/beitraege/mahnungen/versenden', p),
  mahnLoeschen: (id: string) => json<void>('DELETE', `/api/beitraege/mahnungen/${id}`),
  mahnDruck: (ids: string[]) => blob(`/api/beitraege/mahnungen/druck${ids.length ? '?' + ids.map((i) => `ids=${i}`).join('&') : ''}`),
  mahnEinstellungen: () => json<MahnEinstellungen>('GET', '/api/beitraege/mahnungen/einstellungen'),
  mahnEinstellungenSpeichern: (e: { karenzTage: number; abstandTage: number; fristTage: number; gebuehren: number[]; texte: string[] }) =>
    json<MahnEinstellungen>('PUT', '/api/beitraege/mahnungen/einstellungen', e),
  mahnungenMitglied: (id: string) => json<MahnungKurz[]>('GET', `/api/beitraege/mahnungen/mitglied/${id}`),
  rechnungenMitglied: (id: string) => json<MeineRechnung[]>('GET', `/api/beitraege/rechnungen/mitglied/${id}`),
  aenderungen: () => json<Aenderungshistorie>('GET', '/api/aenderungen'),

  protokoll: (f: ProtokollFilter) => json<ProtokollSeite>('GET', `/api/protokoll${qsListe({ ...f })}`),
  protokollCsv: (f: ProtokollFilter) => blob(`/api/protokoll/export.csv${qsListe({ ...f, limit: undefined, ab: undefined })}`),
  protokollTypen: () => json<ProtokollTyp[]>('GET', '/api/protokoll/typen'),
  protokollKonten: () => json<{ id: string; name: string }[]>('GET', '/api/protokoll/konten'),
  protokollObjekt: (typ: string, id: string) => json<ProtokollEintrag[]>('GET', `/api/protokoll/objekt/${typ}/${id}`),
  protokollEigene: () => json<ProtokollEintrag[]>('GET', '/api/protokoll/eigene'),
  sperren: () => json<Anmeldesperre[]>('GET', '/api/protokoll/sperren'),
  sperreAufheben: (id: string) => json<void>('DELETE', `/api/protokoll/sperren/${id}`),
  protokollEinstellungen: () => json<ProtokollEinstellungen>('GET', '/api/protokoll/einstellungen'),
  protokollEinstellungenSpeichern: (e: ProtokollEinstellungen) => json<ProtokollEinstellungen>('PUT', '/api/protokoll/einstellungen', e),

  bilder: (typ: BildObjekt, id: string) => json<BildListe>('GET', `/api/bilder/${typ}/${id}`),
  bildDatei: (id: string, vorschau: boolean) => blob(`/api/bilder/${id}/datei${vorschau ? '?vorschau=true' : ''}`),
  bildHochladen: (typ: BildObjekt, id: string, b: { daten: string; vorschau: string; breite: number; hoehe: number; unterschrift: string; hauptbild: boolean }) =>
    json<{ id: string }>('POST', `/api/bilder/${typ}/${id}`, b),
  bildAendern: (id: string, b: { unterschrift?: string; hauptbild?: boolean }) => json<void>('PUT', `/api/bilder/${id}`, b),
  bildLoeschen: (id: string) => json<void>('DELETE', `/api/bilder/${id}`),
  bootBeschreibung: (id: string) => json<BootBeschreibung>('GET', `/api/boote/${id}/beschreibung`),
  bootBeschreibungSpeichern: (id: string, d: { html: string; oeffentlich: boolean }) => json<void>('PUT', `/api/boote/${id}/beschreibung`, d),
  bootDateiHochladen: (id: string, d: { daten: string; dateiname: string; art: 'Anhang' | 'Bild'; oeffentlich: boolean }) =>
    json<BootDatei>('POST', `/api/boote/${id}/dateien`, d),
  bootDatei: (id: string) => blob(`/api/boote/dateien/${id}`),
  bootDateiSichtbar: (id: string, oeffentlich: boolean) => json<void>('PUT', `/api/boote/dateien/${id}`, { oeffentlich }),
  bootDateiLoeschen: (id: string) => json<void>('DELETE', `/api/boote/dateien/${id}`),
  portraits: () => json<Portrait[]>('GET', '/api/bilder/portraits'),
  portraitZeigen: (mitgliedId: string, zeigen: boolean) => json<void>('PUT', `/api/bilder/Mitglied/${mitgliedId}/zeigen`, { zeigen }),

  rechtstext: (art: RechtstextArt) => json<Rechtstext>('GET', `/api/rechtliches/${art}`),
  rechtstextQuelle: (art: RechtstextArt) => json<RechtstextQuelle>('GET', `/api/rechtliches/${art}/quelle`),
  rechtstextSpeichern: (art: RechtstextArt, text: string, erneut = false) => json<void>('PUT', `/api/rechtliches/${art}`, { text, erneut }),
  datenschutzGelesen: () => json<void>('POST', '/api/konto/datenschutz'),
  nutzungsbedingungenAnnehmen: () => json<void>('POST', '/api/konto/nutzungsbedingungen'),
  speicher: () => json<SpeicherUebersicht>('GET', '/api/konto/speicher'),
  speicherLoeschen: (art: 'chat' | 'logbuch' | 'ort', id: string) => json<void>('DELETE', `/api/konto/speicher/${art}/${id}`),
  speicherVerwaltung: () => json<SpeicherVerwaltung>('GET', '/api/verwaltung/speicher'),
  speicherStandard: (mb: number) => json<void>('PUT', '/api/verwaltung/speicher/standard', { mb }),
  speicherKonto: (kontoId: string, mb: number | null) => json<void>('PUT', `/api/verwaltung/speicher/${kontoId}`, { mb }),
  kommentare: (thema: string) => json<KommentarThema>('GET', `/api/kommentare${qs({ thema })}`),
  kommentarAnzahl: (themen: string[]) =>
    json<Record<string, number>>('GET', `/api/kommentare/anzahl?${themen.map((t) => `themen=${encodeURIComponent(t)}`).join('&')}`),
  kommentareAlle: (anzahl?: number, quelle?: 'kommentare' | 'logbuch' | 'orte') => json<KommentarFeed[]>('GET', `/api/kommentare/alle${qs({ anzahl, quelle })}`),
  kommentarSchreiben: (thema: string, text: string, elternId?: string) => json<KommentarThema>('POST', '/api/kommentare', { thema, text, elternId: elternId ?? null }),
  kommentarAendern: (id: string, text: string) => json<KommentarThema>('PUT', `/api/kommentare/${id}`, { text }),
  kommentarLoeschen: (id: string) => json<KommentarThema>('DELETE', `/api/kommentare/${id}`),

  // Schlüssel & Tore
  tore: () => json<Tor[]>('GET', '/api/schluessel/tore'),
  tor: (id: string) => json<TorDetail>('GET', `/api/schluessel/tore/${id}`),
  torSpeichern: (id: string | null, t: TorEingabe) =>
    json<Tor>(id ? 'PUT' : 'POST', id ? `/api/schluessel/tore/${id}` : '/api/schluessel/tore', t),
  torLoeschen: (id: string) => json<void>('DELETE', `/api/schluessel/tore/${id}`),
  schluesselBestand: (f: { suche?: string; frei?: boolean; tor?: string } = {}) => {
    const q = new URLSearchParams();
    if (f.suche) q.set('suche', f.suche);
    if (f.frei) q.set('frei', 'true');
    if (f.tor) q.set('tor', f.tor);
    return json<Schliessmittel[]>('GET', `/api/schluessel/bestand?${q}`);
  },
  schliessmittel: (id: string) => json<SchliessmittelDetail>('GET', `/api/schluessel/bestand/${id}`),
  schliessmittelSpeichern: (id: string | null, e: SchliessmittelEingabe) =>
    json<Schliessmittel>(id ? 'PUT' : 'POST', id ? `/api/schluessel/bestand/${id}` : '/api/schluessel/bestand', e),
  schliessmittelLoeschen: (id: string) => json<void>('DELETE', `/api/schluessel/bestand/${id}`),
  schluesselAusgeben: (id: string, mitgliedId: string, e: AusgabeEingabe) =>
    json<void>('POST', `/api/schluessel/bestand/${id}/ausgeben`, { mitgliedId, ...e }),
  ausgabeAendern: (id: string, e: AusgabeEingabe) => json<void>('PUT', `/api/schluessel/ausgaben/${id}`, e),
  ausgabeZurueck: (id: string, bis: string) => json<void>('POST', `/api/schluessel/ausgaben/${id}/zurueck`, { bis }),
  ausgabeLoeschen: (id: string) => json<void>('DELETE', `/api/schluessel/ausgaben/${id}`),
  schluesselMitglied: (id: string | 'ich') =>
    json<MitgliedSchluessel>('GET', id === 'ich' ? '/api/schluessel/ich' : `/api/schluessel/mitglied/${id}`),
  hafenMitglied: (id: string | 'ich') => json<MeinHafen>('GET', id === 'ich' ? '/api/hafen/ich' : `/api/hafen/mitglied/${id}`),
  kassenbuch: (jahr: number, monat: number | null) => json<Kassenbuch>('GET', `/api/kassenbuch${qs({ jahr, monat })}`),
  kassenBuchen: (e: KassenbuchungEingabe) => json<Kassenbuchung>('POST', '/api/kassenbuch/buchungen', e),
  kassenStorno: (id: string, grund: string) => json<Kassenbuchung>('POST', `/api/kassenbuch/buchungen/${id}/storno`, { grund }),
  kassenZaehlen: (datum: string, gezaehlt: number, bemerkung: string) =>
    json<Kassenzaehlung>('POST', '/api/kassenbuch/zaehlungen', { datum, gezaehlt, bemerkung }),
  kassenbuchCsv: (jahr: number, monat: number | null) => blob(`/api/kassenbuch/export.csv${qs({ jahr, monat })}`),
  kassenbuchPdf: (jahr: number, monat: number | null) => blob(`/api/kassenbuch/export.pdf${qs({ jahr, monat })}`),
  kassenBelegHochladen: (id: string, datei: File) => {
    const form = new FormData();
    form.append('dateien', datei, datei.name);
    return formular<Kassenbuchung>(`/api/kassenbuch/buchungen/${id}/belege`, form);
  },
  kassenBeleg: (id: string, belegId: string) => blob(`/api/kassenbuch/buchungen/${id}/belege/${belegId}`),
  kassenBelegEntfernen: (id: string, belegId: string) => json<Kassenbuchung>('DELETE', `/api/kassenbuch/buchungen/${id}/belege/${belegId}`),
  kassenKategorien: () => json<KassenKategorie[]>('GET', '/api/kassenbuch/kategorien'),
  kassenKategorieAnlegen: (art: KassenArt, name: string) => json<KassenKategorie>('POST', '/api/kassenbuch/kategorien', { art, name }),
  kassenKategorieAendern: (id: string, k: { name?: string; aktiv?: boolean; reihenfolge?: number }) =>
    json<KassenKategorie>('PUT', `/api/kassenbuch/kategorien/${id}`, k),
  kassenKategorieLoeschen: (id: string) => json<void>('DELETE', `/api/kassenbuch/kategorien/${id}`),
  kassenFestschreiben: (bis: string) => json<{ festgeschriebenBis: string }>('POST', '/api/kassenbuch/festschreibung', { bis }),
};
