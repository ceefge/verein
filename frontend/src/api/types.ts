export interface Konto {
  id: string;
  email: string;
  name: string;
  mitgliedId: string | null;
  rechte: string[];
}

export interface Session {
  accessToken: string;
  refreshToken: string;
  accessExpiresAt: string;
  konto: Konto;
}

export interface Modul {
  key: string;
  name: string;
  aktiv: boolean;
  alwaysOn: boolean;
  dependsOn: string[];
}

export interface Gruppe {
  id: string;
  name: string;
  beschreibung: string;
  anzahl: number;
}

export interface Seite<T> {
  eintraege: T[];
  gesamt: number;
  seiteNr: number;
  groesse: number;
}

export interface MitgliedListe {
  id: string;
  mitgliedsnummer: number;
  vorname: string;
  nachname: string;
  ort: string;
  email: string;
  eintritt: string;
  austritt: string | null;
  hatKonto: boolean;
  gruppen: string[];
}

export interface Mitglied {
  id: string;
  mitgliedsnummer: number;
  vorname: string;
  nachname: string;
  geburtsdatum: string | null;
  strasse: string;
  plz: string;
  ort: string;
  email: string;
  telefon: string;
  eintritt: string;
  austritt: string | null;
  hatKonto: boolean;
  gruppenIds: string[];
  version: number;
  darfBearbeiten: boolean;
}

export type MitgliedEingabe = Omit<Mitglied, 'id' | 'mitgliedsnummer' | 'hatKonto' | 'darfBearbeiten'>;

export type AnmeldeStatus = 'Angemeldet' | 'Warteliste';
export type Sichtbarkeit = 'Mitglieder' | 'Gruppe';

export interface TerminListe {
  id: string;
  titel: string;
  beginn: string;
  ende: string;
  ganztags: boolean;
  ort: string;
  kategorie: string;
  abgesagt: boolean;
  anmeldungMoeglich: boolean;
  angemeldet: number;
  teilnehmerlimit: number | null;
  meinStatus: AnmeldeStatus | null;
  serie: boolean;
}

export interface Teilnehmer {
  kontoId: string;
  name: string;
  status: AnmeldeStatus;
  kommentar: string;
  zeitpunkt: string;
}

export interface Termin {
  id: string;
  titel: string;
  beschreibung: string;
  ort: string;
  beginn: string;
  ende: string;
  ganztags: boolean;
  kategorie: string;
  sichtbarkeit: Sichtbarkeit;
  gruppeId: string | null;
  gruppeName: string | null;
  anmeldungMoeglich: boolean;
  teilnehmerlimit: number | null;
  anmeldeschluss: string | null;
  serieId: string | null;
  abgesagt: boolean;
  version: number;
  teilnehmer: Teilnehmer[];
  meinStatus: AnmeldeStatus | null;
  darfBearbeiten: boolean;
  anmeldeHinweis: string | null;
}

export interface TerminEingabe {
  titel: string;
  beschreibung: string;
  ort: string;
  beginn: string;
  ende: string;
  ganztags: boolean;
  kategorie: string;
  sichtbarkeit: Sichtbarkeit;
  gruppeId: string | null;
  anmeldungMoeglich: boolean;
  teilnehmerlimit: number | null;
  anmeldeschluss: string | null;
  abgesagt: boolean;
  version: number;
  serie: { intervallWochen: number; bis: string } | null;
}

export type KanalArt = 'Verein' | 'Gruppe' | 'Event' | 'Direkt';

export interface Kanal {
  id: string;
  art: KanalArt;
  name: string;
  bezugId: string | null;
  ungelesen: number;
  letzteNachricht: string | null;
  letzterAutor: string | null;
  letzteZeit: string | null;
}

export interface Nachricht {
  id: string;
  kanalId: string;
  kontoId: string;
  autor: string;
  text: string;
  erstellt: string;
  geloescht: boolean;
}

export interface Person {
  kontoId: string;
  name: string;
}
