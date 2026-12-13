import { blob, json } from './client';
import type { LastschriftUebersicht } from './types';

// ---------- Bankverbindung & SEPA (Verwaltung) ----------

export interface BankWerte {
  kontoinhaber: string;
  iban: string;
  bic: string;
  bank: string;
  glaeubigerId: string;
  vorlaufTage: number;
  ruecklastschriftGebuehr: number;
}

export interface BankEinstellungen {
  /** „Verwaltung“ (gespeichert) oder „Konfiguration“ (Umgebung/appsettings). */
  quelle: 'Verwaltung' | 'Konfiguration';
  wirksam: BankWerte;
  konfiguration: BankWerte;
  vereinsname: string;
  glaeubigerIdFehler: string | null;
  testGlaeubigerIdAktiv: boolean;
  ibanFehler: string | null;
  mindestVorlaufTage: number;
  darfBearbeiten: boolean;
  geaendertVon: string | null;
  geaendertAm: string | null;
}

// ---------- Lastschriftläufe ----------

export type EinzugStatus = 'Erstellt' | 'Uebergeben' | 'Gebucht' | 'Storniert';
export type SequenzTyp = 'FRST' | 'RCUR' | 'OOFF';
export type PostenStatus = 'Offen' | 'Gebucht' | 'Zurueckgegeben';

export interface EinzugLauf {
  id: string;
  msgId: string;
  dateiname: string;
  erstellt: string;
  erstelltVon: string | null;
  bis: string;
  einzugsdatum: string;
  status: EinzugStatus;
  anzahl: number;
  summe: number;
  gebucht: number;
  zurueckgegeben: number;
  gebuchtAm: string | null;
  uebergebenAm: string | null;
  stornoGrund: string;
}

export interface EinzugPosten {
  id: string;
  rechnungId: string;
  endToEndId: string;
  mitgliedId: string;
  mitgliedsnummer: number;
  name: string;
  mandatsreferenz: string;
  ibanMaskiert: string;
  sequenz: SequenzTyp;
  einzugsdatum: string;
  betrag: number;
  status: PostenStatus;
  gebuchtAm: string | null;
  rueckgabeAm: string | null;
  rueckgabeGrund: string | null;
  rueckgabeText: string | null;
  rueckgabeGebuehr: number;
}

export interface EinzugSammler {
  sequenz: SequenzTyp;
  einzugsdatum: string;
  anzahl: number;
  summe: number;
}

export interface EinzugDetail {
  lauf: EinzugLauf;
  sammler: EinzugSammler[];
  posten: EinzugPosten[];
  glaeubigerName: string;
  glaeubigerId: string;
}

export interface EinzugVorschau {
  bis: string;
  fruehesterEinzug: string;
  zeilen: { rechnungId: string; nummer: string; mitgliedId: string; mitgliedsnummer: number; name: string; betrag: number; sequenz: SequenzTyp; faellig: string; einzugsdatum: string }[];
  sammler: EinzugSammler[];
  summe: number;
  hindernis: string | null;
  testGlaeubigerId: boolean;
}

/** Lastschrift einer Rechnung im Lastschriftlauf. */
export interface EinzugPostenKurz {
  postenId: string;
  einzugId: string;
  msgId: string;
  einzugStatus: EinzugStatus;
  status: PostenStatus;
  einzugsdatum: string;
  betrag: number;
  endToEndId: string;
  gebuchtAm: string | null;
  rueckgabeAm: string | null;
  rueckgabeGrund: string | null;
  rueckgabeText: string | null;
}

export interface RueckgabeGrund {
  code: string;
  text: string;
  mandatUngueltig: boolean;
}

export interface RuecklastschriftErgebnis {
  ok: boolean;
  fehler: string | null;
  anzahl: number;
  mandatUngueltig: boolean;
  gebuehrSollId: string | null;
  warnung: boolean;
}

// ---------- Selbstpflege durch Mitglieder ----------

export interface MandatText {
  mitgliedId: string;
  glaeubiger: string;
  glaeubigerId: string;
  hindernis: string | null;
  mandatsreferenz: string;
  text: string;
  kontoinhaber: string;
}

export interface MandatPruefZeile {
  mandatId: string;
  mitgliedId: string;
  mitgliedsnummer: number;
  name: string;
  mandatsreferenz: string;
  ibanMaskiert: string;
  kontoinhaber: string;
  onlineErteiltAm: string | null;
  aktivesMandat: string | null;
}

const L = '/api/beitraege/lastschrift';

export const EINZUG_STATUS_TEXT: Record<EinzugStatus, string> = {
  Erstellt: 'erstellt', Uebergeben: 'an Bank übergeben', Gebucht: 'gebucht', Storniert: 'storniert',
};

export const POSTEN_STATUS_TEXT: Record<PostenStatus, string> = { Offen: 'offen', Gebucht: 'gebucht', Zurueckgegeben: 'zurückgegeben' };

export const SEQUENZ_TEXT: Record<SequenzTyp, string> = { FRST: 'Erstlastschrift', RCUR: 'Folgelastschrift', OOFF: 'einmalig' };

export const sepaApi = {
  bankverbindung: () => json<BankEinstellungen>('GET', '/api/beitraege/bankverbindung'),
  bankverbindungSpeichern: (w: BankWerte) => json<BankEinstellungen>('PUT', '/api/beitraege/bankverbindung', w),
  bankverbindungZuruecksetzen: () => json<BankEinstellungen>('DELETE', '/api/beitraege/bankverbindung'),

  einzuege: () => json<EinzugLauf[]>('GET', `${L}/einzuege`),
  einzugVorschau: (bis: string) => json<EinzugVorschau>('GET', `${L}/einzuege/vorschau?bis=${encodeURIComponent(bis)}`),
  einzugErstellen: (bis: string) => json<EinzugDetail>('POST', `${L}/einzuege`, { bis }),
  einzug: (id: string) => json<EinzugDetail>('GET', `${L}/einzuege/${id}`),
  einzugXml: (id: string) => blob(`${L}/einzuege/${id}/xml`),
  einzugUebergeben: (id: string) => json<EinzugDetail>('POST', `${L}/einzuege/${id}/uebergeben`),
  einzugGebucht: (id: string, datum: string) => json<EinzugDetail>('POST', `${L}/einzuege/${id}/gebucht`, { datum }),
  einzugStornieren: (id: string, grund: string) => json<EinzugDetail>('POST', `${L}/einzuege/${id}/stornieren`, { grund }),
  rueckgabeGruende: () => json<RueckgabeGrund[]>('GET', `${L}/gruende`),
  ruecklastschrift: (r: { endToEndId: string; datum: string; grund: string; gebuehr: number; mailSenden: boolean }) =>
    json<RuecklastschriftErgebnis>('POST', `${L}/ruecklastschrift`, r),

  mandatText: () => json<MandatText>('GET', `${L}/ich`),
  mandatErteilen: (m: { kontoinhaber: string; iban: string; bic: string; zustimmung: boolean }) => json<LastschriftUebersicht>('POST', `${L}/ich/mandat`, m),
  lastschriftWiderrufen: () => json<LastschriftUebersicht>('POST', `${L}/ich/widerruf`),
  mandateZuPruefen: () => json<MandatPruefZeile[]>('GET', `${L}/zu-pruefen`),
  mandatBestaetigen: (id: string) => json<LastschriftUebersicht>('POST', `${L}/mandate/${id}/bestaetigen`),
  mandatAblehnen: (id: string, grund: string) => json<LastschriftUebersicht>('POST', `${L}/mandate/${id}/ablehnen`, { grund }),
};
