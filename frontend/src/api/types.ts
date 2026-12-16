export interface Konto {
  id: string;
  email: string;
  name: string;
  mitgliedId: string | null;
  rechte: string[];
  /** Die (geänderte) Datenschutzerklärung ist noch nicht zur Kenntnis genommen. */
  datenschutzOffen?: boolean;
  /** Die (geänderten) Nutzungsbedingungen sind noch nicht angenommen – Voraussetzung zum Schreiben im Chat. */
  nutzungsbedingungenOffen?: boolean;
  /** Startkennwort bzw. vom Admin zurückgesetzt: erst ein eigenes Kennwort festlegen, vorher ist alles andere gesperrt. */
  mussKennwortAendern?: boolean;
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
  /** Zahlungsweise Lastschrift (aktives SEPA-Mandat). */
  lastschrift: boolean;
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
  beitragsgruppeId: string | null;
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
  /** Termine der Serie ab diesem (dieser und alle noch anstehenden); 0 = kein Serientermin. */
  serieAnstehend: number;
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
  /** Nur bei Serienterminen: nur dieser Termin oder die ganze Serie (dieser und alle anstehenden). */
  umfang?: 'Termin' | 'Serie';
}

export type KanalArt = 'Verein' | 'Gruppe' | 'Event' | 'Direkt' | 'System' | 'Eigener';

export interface Kanal {
  id: string;
  art: KanalArt;
  name: string;
  bezugId: string | null;
  ungelesen: number;
  letzteNachricht: string | null;
  letzterAutor: string | null;
  letzteZeit: string | null;
  /** Inaktiv: lesbar, aber keine neuen Nachrichten. */
  inaktiv: boolean;
  /** Ich moderiere den Kanal. */
  moderator: boolean;
}

/** Grund für das Ausblenden durch einen Moderator. */
export type AusblendGrund = 'Hassrede' | 'Rechtswidrig' | 'Urheberrecht' | 'MoralEthik';

export interface KanalMitgliedInfo { kontoId: string; name: string; moderator: boolean }

export interface KanalInfo {
  id: string;
  art: KanalArt;
  name: string;
  inaktiv: boolean;
  moderator: boolean;
  admin: boolean;
  /** Eigener Kanal und ich moderiere: Mitglieder hinzufügen/entfernen, umbenennen. */
  mitgliederPflegen: boolean;
  mitglieder: KanalMitgliedInfo[];
  /** Moderatoren wurden gewarnt: an diesem Tag wird der Kanal automatisch inaktiv, wenn niemand schreibt. */
  inaktivAb: string | null;
}

export interface ChatVerwaltungKanal {
  id: string; art: KanalArt; name: string; inaktiv: boolean; mitglieder: number; nachrichten: number; letzteZeit: string | null; moderatoren: string[];
}

export interface ChatAusgeblendet {
  nachrichtId: string; anhangId: string | null; kanalId: string; kanal: string; autor: string; erstellt: string; text: string;
  dateiname: string | null; mimeTyp: string | null; groesse: number; grund: AusblendGrund | null; ausgeblendet: string; von: string;
}

export interface Nachricht {
  id: string;
  kanalId: string;
  kontoId: string;
  autor: string;
  text: string;
  erstellt: string;
  geloescht: boolean;
  /** [B]: Boot, von dem aus geschrieben wurde. */
  bootId: string | null;
  bootName: string;
  /** [P]: Position des Schreibenden. */
  breite: number | null;
  laenge: number | null;
  /** Fotos und Dokumente (ohne Inhalt; der kommt über api.chatAnhang). */
  anhaenge: ChatAnhang[] | null;
  /** Aufnahmezeit aus einem angehängten Foto, wenn übernommen. */
  aufnahmeZeit: string | null;
  /** Von einem Moderator ausgeblendet (Inhalt sehen nur Absender, Moderatoren, Admin). */
  ausgeblendet: boolean;
  grund: AusblendGrund | null;
  /** Von der Administration entfernt. */
  adminEntfernt: boolean;
  /** Reaktionen (👍 …), je Symbol mit den Reagierenden. */
  reaktionen?: ChatReaktion[] | null;
}

export interface ChatReaktion { symbol: string; kontoIds: string[]; namen: string[] }

export interface ChatAnhang { id: string; dateiname: string; mimeTyp: string; groesse: number; ausgeblendet: boolean; grund: AusblendGrund | null }

/** Boot, für das ich Logbuch schreibe (Chat [B]); das zuletzt benutzte zuerst. */
export interface ZugeordnetesBoot { id: string; name: string; fremdboot: boolean; anBord: boolean; /** Ein- und Aussteigen nicht angeboten. */ bordAus: boolean }

export interface Person {
  kontoId: string;
  name: string;
}

// ---------- Gruppen, Historie ----------

export interface GruppeMitglied {
  id: string;
  mitgliedsnummer: number;
  vorname: string;
  nachname: string;
  ort: string;
  aktiv: boolean;
}

export interface GruppeDetail {
  id: string;
  name: string;
  beschreibung: string;
  termine: number;
  mitglieder: GruppeMitglied[];
}

export interface Beitragsgruppe {
  id: string;
  name: string;
  jahresbeitrag: number;
  sollstunden: number;
  stundensatz: number;
  aktiv: boolean;
  /** aktive Mitglieder heute (nur mit mitglieder.lesen, sonst 0) */
  mitglieder: number;
  /** alle zugeordneten, auch ausgetretene */
  gesamt: number;
}

export type BeitragsgruppeEingabe = Pick<Beitragsgruppe, 'name' | 'jahresbeitrag' | 'sollstunden' | 'stundensatz' | 'aktiv'>;

export interface BeitragsgruppeMitglied {
  id: string;
  mitgliedsnummer: number;
  name: string;
  ort: string | null;
  eintritt: string;
  austritt: string | null;
  aktiv: boolean;
}

export type EreignisArt =
  | 'Eintritt' | 'Austritt' | 'Aenderung' | 'GruppeBeigetreten' | 'GruppeVerlassen' | 'Notiz' | 'Kontakt'
  | 'Beitrag' | 'Zahlung' | 'Arbeitsstunden' | 'Liegeplatz' | 'Schluessel';

export interface Ereignis {
  id: string;
  datum: string;
  art: EreignisArt;
  text: string;
  von: string | null;
  erstellt: string;
}

// ---------- Schlüssel & Tore ----------

export interface Tor {
  id: string;
  name: string;
  beschreibung: string;
  aktiv: boolean;
  reihenfolge: number;
  /** Mitglieder, die das Tor heute öffnen können. */
  zugang: number;
  /** Schlüssel/Chips, die das Tor öffnen. */
  schliessmittel: number;
}

export interface TorEingabe {
  name: string;
  beschreibung: string;
  aktiv: boolean;
}

export interface TorKurz {
  id: string;
  name: string;
}

export type SchliessmittelArt = 'Schluessel' | 'Chip';
export type SchliessmittelStatus = 'Aktiv' | 'Verloren' | 'Ausgemustert';

export interface SchluesselAusgabe {
  id: string;
  mitgliedId: string;
  name: string;
  mitgliedsnummer: number;
  von: string;
  bis: string | null;
  bemerkung: string;
  /** Heute gültig. */
  aktiv: boolean;
  /** Mitglied ist ausgetreten (Schlüssel zurückholen). */
  ausgetreten: boolean;
}

/** Ein Schlüssel oder Chip; öffnet ein oder mehrere Tore. */
export interface Schliessmittel {
  id: string;
  nummer: string;
  art: SchliessmittelArt;
  bezeichnung: string;
  bemerkung: string;
  status: SchliessmittelStatus;
  tore: TorKurz[];
  /** Laufende bzw. nächste Ausgabe; null = im Bestand. */
  inhaber: SchluesselAusgabe | null;
}

export interface SchliessmittelEingabe {
  nummer: string;
  art: SchliessmittelArt;
  bezeichnung: string;
  bemerkung: string;
  status: SchliessmittelStatus;
  torIds: string[];
}

export interface SchliessmittelDetail {
  schliessmittel: Schliessmittel;
  ausgaben: SchluesselAusgabe[];
}

export interface TorZugang {
  schliessmittelId: string;
  nummer: string;
  art: SchliessmittelArt;
  bezeichnung: string;
  ausgabe: SchluesselAusgabe;
}

export interface TorDetail {
  tor: Tor;
  zugaenge: TorZugang[];
  imBestand: Schliessmittel[];
}

export interface MitgliedSchluessel {
  schliessmittel: Schliessmittel[];
  frueher: { schliessmittelId: string; nummer: string; art: SchliessmittelArt; von: string; bis: string | null }[];
  /** Tore, die das Mitglied heute öffnen kann. */
  zugang: TorKurz[];
}

export interface AusgabeEingabe {
  von: string;
  bis: string | null;
  bemerkung: string;
}

// ---------- Beiträge ----------

export type Herkunft = 'Beitrag' | 'Liegeplatz' | 'Winterlager' | 'Arbeitsdienst' | 'Sonstiges' | 'Mahngebuehr' | 'Ruecklastschrift';

/** Rechnung und Mahnstand einer Forderung. */
export interface Beleg {
  rechnungId: string | null;
  rechnungNummer: string | null;
  rechnungStatus: RechnungStatus | null;
  rechnungFaellig: string | null;
  mahnstufe: number;
  mahnfrist: string | null;
  mahnungOffenId: string | null;
  mahnungOffenStatus: MahnStatus | null;
  /** Zahlweg der Rechnung (Lastschrift → Zahlungseingang mit Quelle Lastschrift vorbelegen). */
  rechnungZahlweg: Zahlweg | null;
}
export type SollStatus = 'Offen' | 'Teilbezahlt' | 'Bezahlt' | 'Storniert';
export type Zahlungsquelle = 'Ueberweisung' | 'Lastschrift' | 'Bar';

// ---------- SEPA-Lastschrift ----------
export type Zahlweg = 'Ueberweisung' | 'Lastschrift';
export type MandatArt = 'Wiederkehrend' | 'Einmalig';
export type MandatStatus = 'Aktiv' | 'Widerrufen' | 'ZuPruefen' | 'Abgelehnt';

/** SEPA-Lastschriftmandat; die IBAN nur maskiert (volle IBAN gesondert, protokolliert). */
export interface Lastschriftmandat {
  id: string;
  mandatsreferenz: string;
  unterschrieben: string;
  kontoinhaber: string;
  ibanMaskiert: string;
  bic: string;
  art: MandatArt;
  status: MandatStatus;
  /** 36 Monate ohne Lastschrift (SEPA-Regel). */
  abgelaufen: boolean;
  /** Einmal-Mandat schon genutzt. */
  verbraucht: boolean;
  nutzbar: boolean;
  verfaelltAm: string;
  verfallNah: boolean;
  ersteNutzung: string | null;
  letzteNutzung: string | null;
  widerrufenAm: string | null;
  widerrufNotiz: string | null;
  hatScan: boolean;
  scanDateiname: string | null;
  erstellt: string;
  version: number;
  /** Papier (vom Kassenwart erfasst) oder vom Mitglied online erteilt. */
  quelle: 'Papier' | 'Online';
  onlineErteiltAm: string | null;
  ablehnungsgrund: string | null;
  /** Erster gebuchter Einzug – danach Folgelastschriften (RCUR). */
  ersterEinzug: string | null;
}

export interface LastschriftRueckgabe {
  datum: string;
  grund: string;
  grundText: string;
  endToEndId: string;
  betrag: number;
}

export interface LastschriftUebersicht {
  mitgliedId: string;
  zahlungsweise: Zahlweg;
  glaeubigerId: string;
  glaeubigerIdFehler: string | null;
  darfBearbeiten: boolean;
  referenzVorschlag: string | null;
  kontoinhaber: string;
  mandate: Lastschriftmandat[];
  /** Die Test-Gläubiger-ID der Bundesbank ist eingetragen (nicht für echte Einzüge). */
  testGlaeubigerId: boolean;
  /** Rücklastschriften der letzten 12 Monate. */
  rueckgaben: LastschriftRueckgabe[] | null;
  rueckgabeWarnung: boolean;
  /** Das eigene Mitglied: darf die Bankverbindung selbst ändern bzw. die Lastschrift widerrufen. */
  darfSelbst: boolean;
  glaeubiger: string;
}

export interface MandatEingabe {
  mandatsreferenz: string;
  unterschrieben: string;
  kontoinhaber: string;
  iban: string;
  bic: string;
  art: MandatArt;
  lastschriftAktivieren: boolean;
  ersetzen: boolean;
}

export interface SollListe {
  id: string;
  mitgliedId: string;
  mitgliedsnummer: number;
  name: string;
  jahr: number;
  herkunft: Herkunft;
  zweck: string;
  betrag: number;
  bezahlt: number;
  status: SollStatus;
  faellig: string;
  beleg: Beleg | null;
}

export interface SollSeite {
  eintraege: SollListe[];
  gesamt: number;
  summeSoll: number;
  summeBezahlt: number;
  seiteNr: number;
  groesse: number;
}

export interface ZahlungInfo {
  id: string;
  betrag: number;
  datum: string;
  quelle: Zahlungsquelle;
  bemerkung: string;
}

export interface Soll {
  id: string;
  jahr: number;
  herkunft: Herkunft;
  zweck: string;
  betrag: number;
  bezahlt: number;
  status: SollStatus;
  faellig: string;
  zahlungen: ZahlungInfo[];
  beleg: Beleg | null;
}

export interface LaufErgebnis {
  jahr: number;
  anzahl: number;
  betrag: number;
  uebersprungen: number;
  jeHerkunft: { herkunft: Herkunft; anzahl: number; betrag: number }[];
}

// ---------- Arbeitsstunden ----------

export type EinsatzStatus = 'Erfasst' | 'Bestaetigt' | 'Abgelehnt';

export interface Einsatz {
  id: string;
  mitgliedId: string;
  name: string;
  datum: string;
  stunden: number;
  taetigkeit: string;
  terminId: string | null;
  termin: string | null;
  status: EinsatzStatus;
  begruendung: string;
  darfLoeschen: boolean;
  /** Dauer des Arbeitsdienstes in Stunden (nur bei Einsätzen zu einem Dienst). */
  geplant?: number | null;
  /** Zentral von einem Stundenzettel übernommen. */
  stundenzettelId?: string | null;
}

export interface ZettelKurz {
  id: string;
  datum: string;
  bezeichnung: string;
  terminId: string | null;
  termin: string | null;
  zeilen: number;
  stunden: number;
  erfasstVon: string | null;
  erfasstAm: string;
}

export interface ZettelZeile {
  id: string;
  mitgliedId: string;
  mitgliedsnummer: number;
  name: string;
  datum: string;
  stunden: number;
  taetigkeit: string;
  status: EinsatzStatus;
}

export interface Zettel {
  id: string;
  datum: string;
  bezeichnung: string;
  terminId: string | null;
  termin: string | null;
  bemerkung: string;
  erfasstVon: string | null;
  erfasstAm: string;
  geaendertAm: string | null;
  zeilen: ZettelZeile[];
}

export interface ZettelEingabe {
  datum: string;
  bezeichnung: string;
  terminId: string | null;
  bemerkung: string;
  zeilen: { id: string | null; mitgliedId: string; stunden: number; taetigkeit: string; datum: string | null }[];
}

export interface Stundenkonto {
  soll: number;
  bestaetigt: number;
  offen: number;
  fehlstunden: number;
  ersatzbetrag: number;
}

export interface StundenkontoDetail {
  jahr: number;
  beitragsgruppe: string | null;
  konto: Stundenkonto;
  einsaetze: Einsatz[];
}

export interface KontoZeile extends Stundenkonto {
  mitgliedId: string;
  mitgliedsnummer: number;
  name: string;
  beitragsgruppe: string | null;
}

// ---------- Hafen ----------

export type Anlage = 'Hafen' | 'Winterlager';
export type Platzart = 'Ausleger' | 'Laengsseits' | 'Fingersteg' | 'Halle' | 'Freiflaeche';
export type BelegungsArt = 'Saison' | 'Gast' | 'Vertretung';
export type WarteStatus = 'Wartend' | 'Vergeben' | 'Zurueckgezogen';

export interface BelegungKurz {
  id: string;
  bootId: string;
  boot: string;
  laenge: number;
  eignerId: string | null;
  eigner: string;
  von: string;
  bis: string | null;
  art: BelegungsArt;
  uebergangen: string;
  breite: number;
}

export interface Platz {
  id: string;
  bereichId: string;
  nummer: string;
  platzart: Platzart;
  maxLaenge: number;
  maxBreite: number;
  wassertiefe: number | null;
  faelltTrocken: boolean;
  strom: boolean;
  wasser: boolean;
  gesperrt: boolean;
  bemerkung: string;
  belegung: BelegungKurz | null;
}

export interface Bereich {
  id: string;
  name: string;
  anlage: Anlage;
  plaetze: Platz[];
}

export interface BereichKurz {
  id: string;
  name: string;
  anlage: Anlage;
}

export interface PlatzDetail {
  platz: Platz;
  bereich: string;
  anlage: Anlage;
  version: number;
  belegungen: BelegungKurz[];
}

export interface PlatzEingabe {
  bereichId: string;
  nummer: string;
  platzart: Platzart;
  maxLaenge: number;
  maxBreite: number;
  wassertiefe: number | null;
  faelltTrocken: boolean;
  strom: boolean;
  wasser: boolean;
  gesperrt: boolean;
  bemerkung: string;
  version: number;
}

export interface Boot {
  id: string;
  name: string;
  typ: string;
  /** null bei Vereinsbooten (Eigner = „Verein“). */
  eignerId: string | null;
  eigner: string;
  laenge: number;
  breite: number;
  tiefgang: number;
  /** Abgeleitet aus dem Bootstyp: sollte nicht trockenfallen. */
  kiel: boolean;
  art: Bootsart;
  gewichtKg: number | null;
  kennzeichen: string;
  version: number;
  plaetze: string[];
  vereinsboot: boolean;
  /** Aktuelle Bootsleute, z. B. „Anna Meier“, „Jan Kock (Stv.)“. */
  bootsleute: string[];
  /** Anzahl freier Historieneinträge ([K]). */
  notizen: number;
  offeneSchaeden: number;
  /** Wo das Boot liegt, wenn nicht (nur) auf einem Vereinsplatz. */
  liegeort: string;
  hauptbildId: string | null;
  /** AIS-Transponder an Bord. */
  ais: boolean;
  /** Wer die AIS-Position sehen darf: niemand, Eigner und Bootsleute, alle Mitglieder. */
  aisTracking: AisTracking;
  kennung: BootKennung;
  /** Vereinsfremdes Boot (Charter, Mitfahrt): kein Mitgliedseigner, keine Vereinsplätze, Crew statt Eigner. */
  fremdboot: boolean;
  /** Nur Fremdboot: Eigner bzw. Vercharterer als Text. */
  fremdEigner: string;
  /** Ein- und Aussteigen: frei für alle, nur durch Verwalter (sie tragen Mitfahrer ein) oder nicht angeboten. */
  bord: BordModus;
  /** Boot kann reserviert werden (Vereinsboot: Bootsleute und Eingewiesene; sonst Eigner und Mit-Verwalter). */
  reservierbar: boolean;
}

export type BordModus = 'Alle' | 'NurVerwalter' | 'Aus';

export type Bootsart = 'SegelSchwert' | 'SegelKiel' | 'Katamaran' | 'Trimaran' | 'MotorGleiter' | 'MotorVerdraenger' | 'Hausboot' | 'Sonstiges';

/** Wer gerade an Bord ist. */
export interface Mitfahrer { id: string; name: string; gast: boolean; mitgliedId: string | null; ein: string; breite: number | null; laenge: number | null }

/** Stand „An Bord“ eines Bootes aus meiner Sicht. */
export interface BordStand {
  anBord: Mitfahrer[];
  /** Meine laufende Mitfahrt auf diesem Boot. */
  ich: string | null;
  /** Ich darf selbst ein- und aussteigen. */
  darfSelbst: boolean;
  /** Ich darf Mitfahrer eintragen (Verwalter). */
  darfEintragen: boolean;
  nurVerwalter: boolean;
  /** Name des Bootes, auf dem ich gerade (stattdessen) an Bord bin. */
  woandersAnBord: string | null;
  modus: BordModus;
}

/** Ein-/Aussteigen: Zeitpunkt (leer = jetzt) und optional Position. */
export interface Steigen { zeit?: string | null; breite?: number | null; laenge?: number | null }

/** Kennung, Funk und Bau eines Bootes. */
export interface BootKennung {
  eni: string;
  mmsi: string;
  rufzeichen: string;
  atis: string;
  segelnummer: string;
  baujahr: number | null;
  werft: string;
  masthoehe: number | null;
  /** Flüssiggasanlage an Bord; nur dann gilt die Gasprüfung. */
  gasanlage: boolean;
  gaspruefungBis: string | null;
  /** Yardstickzahl für Regatten und ihre Herkunft (z. B. „DSV 2026“). */
  yardstick: number | null;
  yardstickQuelle: string | null;
}

/** Polardiagramm: Bootsgeschwindigkeit (kn) je wahrem Windwinkel (Zeile) und wahrer Windgeschwindigkeit (Spalte); null = kein Wert. */
export interface Polardiagramm { winde: number[]; zeilen: { winkel: number; fahrt: (number | null)[] }[] }
export interface PolareStand { diagramm: Polardiagramm | null; text: string; darfAendern: boolean }

export type HaftpflichtStand = 'Keine' | 'Offen' | 'Abgelehnt' | 'Abgelaufen' | 'Gueltig';
export type VersicherungStatus = 'Offen' | 'Verifiziert' | 'Abgelehnt';

export interface HaftpflichtNachweis {
  id: string;
  versicherer: string;
  policennummer: string;
  gueltigBis: string | null;
  mimeTyp: string;
  dateiname: string;
  hatDatei: boolean;
  hochgeladenVon: string;
  hochgeladenAm: string;
  status: VersicherungStatus;
  geprueftVon: string | null;
  geprueftAm: string | null;
  bemerkung: string;
}

export interface BootHaftpflicht {
  stand: HaftpflichtStand;
  aktuell: HaftpflichtNachweis | null;
  frueher: HaftpflichtNachweis[];
  darfHochladen: boolean;
  darfPruefen: boolean;
}

export interface HaftpflichtZeile {
  bootId: string;
  boot: string;
  eignerId: string | null;
  eigner: string;
  hatKonto: boolean;
  hatMail: boolean;
  plaetze: string[];
  stand: HaftpflichtStand;
  gueltigBis: string | null;
  versicherer: string;
  letzteErinnerung: string | null;
}

export type AisTracking = 'Aus' | 'Privat' | 'Oeffentlich';

/** Was jedes Mitglied von einem Boot sieht. */
export interface BootKurz {
  id: string;
  name: string;
  laenge: number;
  eigner: string;
  vereinsboot: boolean;
  hauptbildId: string | null;
  fremdboot: boolean;
  reservierbar: boolean;
}

export type BootEingabe = Omit<Boot, 'id' | 'eigner' | 'plaetze' | 'bootsleute' | 'notizen' | 'offeneSchaeden' | 'hauptbildId' | 'fremdboot' | 'fremdEigner' | 'bord' | 'reservierbar'>
  & { fremdEigner?: string; bord?: BordModus; reservierbar?: boolean; eignerIchSelbst?: boolean };

export type BootsmannRolle = 'Bootsmann' | 'Stellvertreter' | 'Verwalter' | 'Miteigentuemer' | 'Eingewiesen';
export type SchadenStatus = 'Offen' | 'InArbeit' | 'Erledigt';
export type BootEreignisArt = 'Aenderung' | 'Liegeplatz' | 'Bootsleute' | 'Schaden' | 'Notiz' | 'Versicherung' | 'Logbuch' | 'Bord' | 'Reservierung';

export interface Bootsmann {
  id: string;
  mitgliedId: string;
  name: string;
  telefon: string;
  email: string;
  rolle: BootsmannRolle;
  /** Bei Eingewiesen: Tag der Einweisung. */
  von: string;
  bis: string | null;
  /** Nur Eingewiesen: wer eingewiesen hat. */
  einweiser: string;
}

export interface Schaden {
  id: string;
  titel: string;
  beschreibung: string;
  status: SchadenStatus;
  gemeldetVon: string;
  gemeldetAm: string;
  erledigtAm: string | null;
  version: number;
}

export interface BootDetail {
  boot: Boot;
  bootsleute: Bootsmann[];
  schaeden: Schaden[];
  darfBearbeiten: boolean;
  darfVerwalten: boolean;
  /** Bootsleute (Vereinsboot) bzw. Bootsverwalter (Privatboot) eintragen und beenden – Boote-Bearbeiter und der Eigner. */
  darfBootsleute: boolean;
  /** Vereinsboot: Einweisungen eintragen (Boote-Bearbeiter, Bootsmann, Stellvertretung). */
  darfEinweisen: boolean;
  /** Ich bin gerade an Bord. */
  ichAnBord: boolean;
}

export interface BootHistorieZeile {
  id: string;
  zeit: string;
  art: BootEreignisArt;
  text: string;
  autor: string;
  eigener: boolean;
  darfLoeschen: boolean;
  schadenId: string | null;
  /** Nur Logbuch: für alle sichtbar (sonst privat, nur der Verfasser sieht ihn). */
  oeffentlich: boolean;
  /** MIME-Typ des Anhangs (Foto/PDF) oder null. */
  anhang: string | null;
  /** Nur Logbuch: Aufnahmezeit und Position des Fotos (aus den Bilddaten übernommen). */
  aufnahmeZeit: string | null;
  breite: number | null;
  laenge: number | null;
  /** Nur Logbuch: ursprüngliche Eintragszeit, wenn der Verfasser den Zeitpunkt geändert hat. */
  eingetragen: string | null;
  /** Nur Logbuch: letzte nachträgliche Änderung. */
  bearbeitet: string | null;
}

export interface Befund {
  schwere: 'Warnung' | 'Fehler';
  text: string;
}

export interface Vorschlag {
  platzId: string;
  bereich: string;
  nummer: string;
  maxLaenge: number;
  maxBreite: number;
  warnungen: Befund[];
}

export interface Warteeintrag {
  id: string;
  rang: number;
  mitgliedId: string;
  mitgliedsnummer: number;
  name: string;
  anlage: Anlage;
  eingang: string;
  wunschLaenge: number | null;
  wunschBreite: number | null;
  wunschTiefgang: number | null;
  bemerkung: string;
  status: WarteStatus;
  boote: number;
}

export interface MeinHafen {
  boote: Boot[];
  belegungen: { id: string; bereich: string; anlage: Anlage; platz: string; boot: string; von: string; bis: string | null; art: BelegungsArt }[];
  warteliste: Warteeintrag[];
  /** Vereinsboote, die das Mitglied als Bootsmann betreut. */
  betreut: Boot[];
}

// ---------- Arbeitsdienste ----------
export type AnmeldeStatusT = 'Angemeldet' | 'Warteliste';

export interface DienstZeile {
  id: string;
  titel: string;
  beginn: string;
  ende: string;
  ort: string;
  einladender: string;
  angemeldet: number;
  teilnehmerlimit: number | null;
  meinStatus: AnmeldeStatusT | null;
  meineStunden: EinsatzStatus | null;
  zuPruefen: number;
  abgesagt: boolean;
  vorbei: boolean;
}

export interface EinsatzKurz {
  id: string;
  stunden: number;
  taetigkeit: string;
  status: EinsatzStatus;
  begruendung: string;
}

export interface DienstTeilnehmer {
  kontoId: string;
  name: string;
  mitgliedId: string | null;
  status: AnmeldeStatusT;
  kommentar: string;
  einsatz: EinsatzKurz | null;
}

export interface Dienst {
  id: string;
  titel: string;
  beschreibung: string;
  ort: string;
  beginn: string;
  ende: string;
  einladenderId: string;
  einladender: string;
  gruppe: string | null;
  teilnehmerlimit: number | null;
  anmeldeschluss: string | null;
  abgesagt: boolean;
  vorbei: boolean;
  dauer: number;
  darfPruefen: boolean;
  meinStatus: AnmeldeStatusT | null;
  meinEinsatz: EinsatzKurz | null;
  binMitglied: boolean;
  teilnehmer: DienstTeilnehmer[];
}

export interface DienstEinladung {
  titel: string;
  beschreibung: string;
  ort: string;
  beginn: string;
  ende: string;
  teilnehmerlimit: number | null;
  gruppeId: string | null;
  anmeldeschluss: string | null;
}

// ---------- Konto, Postausgang ----------
export type ChatMailModus = 'Keine' | 'Sofort' | 'Taeglich';
/** Wohin Chat-Benachrichtigungen gehen; Signal nur mit bestätigter Nummer. */
export type Benachrichtigungsweg = 'Mail' | 'Signal' | 'Beide';

export interface Einstellungen {
  chatMail: ChatMailModus;
  chatMailUhrzeit: string;
  email: string;
  termineMail: boolean;
  tidenStart: boolean;
  tidenHafen: string;
  tidenWarnungen: boolean;
  logbuchPrivat: boolean;
  datenschutzGelesenAm?: string | null;
  chatWeg: Benachrichtigungsweg;
  /** Signal ist in dieser Installation eingerichtet. */
  signalVerfuegbar: boolean;
  signalNummer: string;
  signalBestaetigt: boolean;
}

export interface TerminAntwortInfo {
  titel: string;
  beginn: string;
  ende: string;
  ganztags: boolean;
  ort: string;
  name: string;
  anmeldungMoeglich: boolean;
  abgesagt: boolean;
  vorbei: boolean;
  status: 'Angemeldet' | 'Warteliste' | null;
  terminId: string;
}

export type MailStatusT = 'Wartend' | 'Gesendet' | 'Fehler';

export interface MailZeile {
  id: string;
  an: string;
  anName: string;
  betreff: string;
  anlass: string;
  status: MailStatusT;
  versuche: number;
  fehler: string;
  erstellt: string;
  gesendet: string | null;
  anhaenge: number;
  kanal: 'Mail' | 'Signal';
}

export interface MailDetail {
  id: string;
  an: string;
  anName: string;
  betreff: string;
  text: string;
  anlass: string;
  status: MailStatusT;
  fehler: string;
  erstellt: string;
  gesendet: string | null;
  anhaenge: { id: string; dateiname: string; groesse: number }[];
  kanal: 'Mail' | 'Signal';
}

export interface MailWerte {
  host: string;
  port: number;
  startTls: boolean;
  benutzer: string;
  kennwortGesetzt: boolean;
  von: string;
  vonName: string;
  jeMinute: number;
}

/** SMTP-Einstellungen: „Verwaltung“ (gespeichert, gilt vor) oder „Konfiguration“ (Umgebung/appsettings). Das Kennwort kommt nie zurück. */
export interface MailEinstellungen {
  quelle: 'Verwaltung' | 'Konfiguration';
  wirksam: MailWerte;
  konfiguration: MailWerte;
  kennwortUnlesbar: boolean;
  ablage: string;
  geaendertVon: string | null;
  geaendertAm: string | null;
}

export interface MailEinstellungenEingabe {
  host: string;
  port: number;
  startTls: boolean;
  benutzer: string;
  kennwort: string;
  kennwortLoeschen: boolean;
  von: string;
  vonName: string;
  jeMinute: number;
}

export interface TestErgebnis {
  ok: boolean;
  meldung: string;
}

export interface KiAnbieterInfo {
  key: 'mistral' | 'openai' | 'anthropic';
  name: string;
  standardModell: string;
}

/** KI-Zugang (Verwaltung → KI-Assistent). Der API-Schlüssel kommt nie zurück. */
export interface TrainingEinstellungen {
  aktiv: boolean;
  url: string;
  geheimnisGesetzt: boolean;
  geheimnisUnlesbar: boolean;
  geaendertVon: string | null;
  geaendertAm: string | null;
}

export interface TrainingEinstellungenEingabe {
  aktiv: boolean;
  url: string;
  geheimnis: string;
  geheimnisLoeschen: boolean;
}

export interface KiEinstellungen {
  aktiv: boolean;
  anbieter: string;
  modell: string;
  wirksamesModell: string;
  schluesselGesetzt: boolean;
  schluesselUnlesbar: boolean;
  tagesLimit: number;
  anfragenHeute: number;
  anbieterliste: KiAnbieterInfo[];
  geaendertVon: string | null;
  geaendertAm: string | null;
}

export interface KiEinstellungenEingabe {
  aktiv: boolean;
  anbieter: string;
  modell: string;
  schluessel: string;
  schluesselLoeschen: boolean;
  tagesLimit: number;
}

export interface AssistentStatus {
  verfuegbar: boolean;
  grund: string | null;
  anbieter: string | null;
  modell: string | null;
  anfragenHeute: number;
  tagesLimit: number;
}

export interface AssistentNachricht {
  rolle: 'user' | 'assistant';
  text: string;
}

export interface AssistentKontext {
  pfad: string;
  titel: string;
  seite: string | null;
  art: string | null;
  id: string | null;
}

export interface AssistentAntwort {
  text: string;
  quellen: { id: string; titel: string; link: string }[];
  werkzeuge: string[];
  anfragenHeute: number;
  tagesLimit: number;
}

export interface MailSeite {
  gesamt: number;
  seite: number;
  seiten: number;
  eintraege: MailZeile[];
  zahlen: Record<string, number>;
}

// ---------- Rechnungen ----------
export type RechnungStatus = 'Entwurf' | 'Geprueft' | 'Versendet';
export type Versandweg = 'Mail' | 'Post';

export type RechnungArt = 'Beitrag' | 'Liegeplatz';

export interface RechnungZeile {
  id: string;
  nummer: string | null;
  jahr: number;
  art: RechnungArt;
  mitgliedId: string;
  mitgliedsnummer: number;
  name: string;
  email: string;
  status: RechnungStatus;
  versandweg: Versandweg;
  positionen: number;
  betrag: number;
  versendetAm: string | null;
  mailStatus: MailStatusT | null;
  zahlweg: Zahlweg;
}

export interface RechnungSeite {
  eintraege: RechnungZeile[];
  gesamt: number;
  seite: number;
  seiten: number;
  zahlen: Record<string, number>;
}

export interface RechnungDetail {
  id: string;
  nummer: string | null;
  jahr: number;
  art: RechnungArt;
  mitgliedId: string;
  status: RechnungStatus;
  versandweg: Versandweg;
  inhalt: {
    nummer: string | null; datum: string; faellig: string; mitgliedsnummer: number; name: string; strasse: string; plzOrt: string; email: string;
    positionen: { zweck: string; herkunft: Herkunft; betrag: number; bezahlt: number }[];
    zahlweg: Zahlweg;
    lastschrift: { mandatsreferenz: string; unterschrieben: string; ibanMaskiert: string; glaeubigerId: string; kontoinhaber: string } | null;
  };
  /** Gespeicherter Zahlweg (bis zum Versand je Rechnung änderbar). */
  zahlweg: Zahlweg;
  /** Lastschrift gewählt, aber kein nutzbares Mandat: Grund (Versand dann als Überweisung). */
  lastschriftHinweis: string | null;
  /** Lastschrift dieser Rechnung im Lastschriftlauf (falls vorhanden). */
  einzug: import('./sepa').EinzugPostenKurz | null;
  summe: number;
  bezahlt: number;
  offen: number;
  geprueftVon: string | null;
  geprueftAm: string | null;
  versendetAm: string | null;
  mailStatus: MailStatusT | null;
  mailFehler: string | null;
}

export interface EntwurfKurz {
  id: string;
  jahr: number;
  art: RechnungArt;
  status: RechnungStatus;
  positionen: number;
  offen: number;
}

export type MahnStatus = 'Vorschlag' | 'Geprueft' | 'Versendet';

export interface MahnVorschlag {
  mitgliedId: string;
  mitgliedsnummer: number;
  name: string;
  stufe: number;
  positionen: number;
  offen: number;
  gebuehr: number;
}

export interface MahnZeile {
  id: string;
  mitgliedId: string;
  mitgliedsnummer: number;
  name: string;
  stufe: number;
  status: MahnStatus;
  versandweg: Versandweg;
  positionen: number;
  betrag: number;
  datum: string | null;
  frist: string | null;
  mailStatus: MailStatusT | null;
}

export interface MahnSeite {
  eintraege: MahnZeile[];
  gesamt: number;
  seite: number;
  seiten: number;
  zahlen: Record<string, number>;
}

export interface MahnDetail {
  id: string;
  mitgliedId: string;
  stufe: number;
  status: MahnStatus;
  versandweg: Versandweg;
  inhalt: {
    stufe: number; datum: string; frist: string; mitgliedsnummer: number; name: string; strasse: string; plzOrt: string; email: string;
    positionen: { rechnung: string | null; rechnungsdatum: string | null; zweck: string; faellig: string; betrag: number; bezahlt: number }[];
    gebuehr: number; titel: string; offen: number; summe: number;
  };
  geprueftVon: string | null;
  geprueftAm: string | null;
  versendetAm: string | null;
  mailStatus: MailStatusT | null;
  mailFehler: string | null;
}

export interface MahnEinstellungen {
  karenzTage: number;
  abstandTage: number;
  fristTage: number;
  gebuehren: number[];
  texte: string[];
  standardTexte: string[];
  geaendertVon: string | null;
  geaendertAm: string | null;
}

export interface MahnungKurz {
  id: string;
  stufe: number;
  status: MahnStatus;
  datum: string | null;
  frist: string | null;
  betrag: number;
  versandweg: Versandweg | null;
  positionen: number;
}

export interface MeineRechnung {
  id: string;
  nummer: string;
  jahr: number;
  art: RechnungArt;
  datum: string | null;
  betrag: number;
  versandweg: Versandweg | null;
}

// ---------- Liegeplatzabrechnung ----------
export interface Tarifstufe {
  bisLaenge: number | null;
  pauschale: number;
  jeMeter: number;
}

export interface Tarif {
  hafen: Tarifstufe[];
  winterlager: Tarifstufe[];
  standard: boolean;
}

export interface AbrechnungZeile {
  belegungId: string;
  bereich: string;
  platz: string;
  bootId: string;
  boot: string;
  laenge: number;
  eignerId: string;
  mitgliedsnummer: number;
  eigner: string;
  von: string;
  bis: string | null;
  stufe: string;
  betrag: number;
  berechnet: { sollbuchungId: string; betrag: number; rechnung: string | null; rechnungStatus: RechnungStatus | null; rechnungId: string | null } | null;
}

export interface Abrechnung {
  jahr: number;
  anlage: Anlage;
  zeilen: AbrechnungZeile[];
  summe: number;
  offen: number;
  offenSumme: number;
}

// ---------- Einzelabrechnung ----------
export interface AbrechnungFilter { mitgliedId?: string; bootId?: string; belegungId?: string }

export interface EntwurfErgebnis { neu: number; ergaenzt: number; positionen: number }

// ---------- Benutzer ----------
export interface RolleZuordnung { rolleId: string; gueltigBis: string | null }

/** Berechtigungsgruppe; `geschuetzt` = Admin (hat immer alle Rechte, nicht änderbar). */
export interface RolleInfo { id: string; name: string; rechte: string[]; benutzer: number; version: number; geschuetzt: boolean }

export interface RolleEingabe { name: string; rechte: string[]; version: number }

export interface BenutzerZeile {
  id: string;
  email: string;
  name: string;
  gesperrt: boolean;
  erstelltAm: string;
  zuletztAktiv: string | null;
  mitglied: { id: string; mitgliedsnummer: number; name: string } | null;
  rollen: RolleZuordnung[];
  /** Vorübergehende Sperre nach Fehlversuchen (Anmeldeschutz). */
  gesperrtBis: string | null;
  sperreId: string | null;
}

export interface BenutzerEingabe {
  email: string;
  name: string;
  mitgliedId: string | null;
  rollen: RolleZuordnung[];
  gesperrt: boolean;
}

export interface KommentarEintrag {
  id: string;
  autor: string;
  eigener: boolean;
  darfLoeschen: boolean;
  text: string;
  erstelltAm: string;
  bearbeitetAm: string | null;
  antworten: KommentarEintrag[];
}

export interface KommentarThema {
  thema: string;
  gespraeche: KommentarEintrag[];
  anzahl: number;
}

export interface KommentarFeed {
  id: string;
  thema: string;
  autor: string;
  eigener: boolean;
  antwort: boolean;
  text: string;
  erstelltAm: string;
  bearbeitetAm: string | null;
  kontoId: string;
  /** Öffentlicher Logbucheintrag (thema „logbuch:{bootId}“): Bootsname und ggf. MIME-Typ des Anhangs. */
  boot: string | null;
  anhang: string | null;
  aufnahmeZeit: string | null;
  breite: number | null;
  laenge: number | null;
  /** Eintrag zu einem markierten Ort (thema „ort:{ortId}“): Name und Kategorie des Ortes, Sterne, erstes Foto, Anzahl Fotos. */
  ort?: string | null;
  kategorie?: string | null;
  sterne?: number | null;
  foto?: string | null;
  fotos?: number;
}

/** Änderungshistorie aus git (Hilfe → Änderungshistorie). */
export interface Aenderung {
  betreff: string;
  punkte: string[];
}

export interface AenderungsEintrag {
  hash: string;
  datum: string;
  pullRequest: number | null;
  titel: string;
  punkte: string[];
  aenderungen: Aenderung[];
}

export interface Aenderungshistorie {
  erzeugt: string | null;
  eintraege: AenderungsEintrag[];
}

// ---- Änderungsprotokoll (docs/PROTOKOLL.md) ----

export type ProtokollArt =
  | 'Angelegt' | 'Geaendert' | 'Geloescht'
  | 'Anmeldung' | 'AnmeldungFehlgeschlagen' | 'AnmeldungAbgewiesen' | 'Abmeldung' | 'Sicherheit'
  | 'Export' | 'System' | 'Datenabruf';

export interface FeldAenderung {
  feld: string;
  alt: string | null;
  neu: string | null;
}

export interface ProtokollEintrag {
  id: string;
  zeit: string;
  kontoId: string | null;
  kontoName: string;
  art: ProtokollArt;
  objektTyp: string;
  objektId: string | null;
  objektName: string;
  text: string;
  aenderungen: FeldAenderung[];
  ip: string | null;
  vorgangId: string;
  bezugTyp: string | null;
  bezugId: string | null;
}

export interface ProtokollSeite {
  eintraege: ProtokollEintrag[];
  weitere: boolean;
  von: string;
  bis: string;
}

export interface ProtokollFilter {
  von?: string | null;
  bis?: string | null;
  typ?: string[];
  objektId?: string | null;
  kontoId?: string | null;
  system?: boolean;
  art?: string[];
  q?: string | null;
  limit?: number;
  ab?: number;
}

export interface ProtokollTyp {
  typ: string;
  name: string;
}

export interface Anmeldesperre {
  id: string;
  art: 'Konto' | 'Ip';
  schluessel: string;
  bezeichnung: string;
  erstellt: string;
  bis: string;
  grund: string;
}

export interface ProtokollEinstellungen {
  fristAnmeldungenTage: number;
  fristAenderungenTage: number;
  fristFinanzenJahre: number;
  schwelleKennwort: number;
  schwelleBenutzer: number;
  fensterMinuten: number;
  sperreKontoMinuten: number;
  sperreIpMinuten: number;
  ausnahmeIps: string[];
  hinweisChat: boolean;
  geaendertAm: string | null;
}

export type RechtstextArt = 'impressum' | 'datenschutz' | 'nutzungsbedingungen';

export interface Rechtstext {
  art: RechtstextArt;
  titel: string;
  text: string;
  stand: string | null;
}

export interface RechtstextQuelle extends Rechtstext {
  muster: boolean;
  platzhalter: { name: string; wert: string }[];
  hinweise: string[];
  /** Datenschutz und Nutzungsbedingungen: Stand, den alle Konten bestätigen müssen, und wie viele das getan haben. */
  kenntnisnahmeAb?: string | null;
  bestaetigt?: number;
  konten?: number;
}

// ---- Speicherplatz ----

export type SpeicherArt = 'chat' | 'logbuch' | 'bild' | 'boot' | 'ort';

export interface SpeicherAnhang { art: SpeicherArt; id: string; dateiname: string; mimeTyp: string; groesse: number; datum: string; ort: string; ortId: string | null }

export interface SpeicherUebersicht { belegt: number; max: number; chat: number; logbuch: number; bilder: number; boot: number; anhaenge: SpeicherAnhang[] }

/** Datei zu einem Boot (Anhang wie Bedienungsanleitung). */
export interface BootDatei { id: string; dateiname: string; mimeTyp: string; groesse: number; oeffentlich: boolean; hochgeladen: string; von: string | null }

/** „Beschreibung des Boots“ (bereinigtes HTML, Bilder als img[data-datei]) und Anhänge – ohne Bootszugriff nur die öffentlichen Teile. */
export interface BootBeschreibung { html: string; oeffentlich: boolean; darfBearbeiten: boolean; anhaenge: BootDatei[] }

export interface SpeicherKonto { kontoId: string; name: string; email: string; belegt: number; maxMb: number | null; max: number }

export interface SpeicherVerwaltung { standardMb: number; konten: SpeicherKonto[] }

// ---- Bilder (Mitglied-Portrait, Boot) ----

export type BildObjekt = 'Mitglied' | 'Boot';

export interface BildInfo {
  id: string;
  hauptbild: boolean;
  unterschrift: string;
  breite: number;
  hoehe: number;
  von: string | null;
  am: string;
  darfAendern: boolean;
}

export interface BildListe {
  bilder: BildInfo[];
  darfHochladen: boolean;
  max: number;
  /** Nur Mitglied: Portrait auch in Mitgliederliste und Chat zeigen. */
  zeigen: boolean | null;
  darfZeigenAendern: boolean;
}

export interface Portrait {
  mitgliedId: string;
  kontoId: string | null;
  bildId: string;
}

/** Tidenkalender: Häfen je Revier. */
export interface TidenRevier {
  name: string;
  haefen: { id: string; name: string; kalender: boolean; bshStand: string | null; modellQuelle: string | null }[];
}

/** Amtliche Warnung des DWD (Gemeinde oder Küstengebiet, see). */
export interface Wetterwarnung {
  gebiet: string;
  ereignis: string;
  stufe: string;
  rang: number;
  text: string | null;
  hinweis: string | null;
  beginn: string | null;
  ende: string | null;
  see: boolean;
}

/** Startseite: nächste Hoch- und Niedrigwasser des gewählten Hafens, auf Wunsch mit Warnungen. */
export interface TidenStart {
  id: string;
  name: string;
  bezug: string;
  ereignisse: TidenEreignis[];
  bshText: string | null;
  bshTextPegel: string | null;
  warnungenAn: boolean;
  warnungen: Wetterwarnung[] | null;
  warnungenFehler: boolean;
  kueste: string;
}

export interface Reservierung {
  id: string;
  mitgliedId: string;
  name: string;
  von: string;
  bis: string;
  bemerkung: string;
  eigene: boolean;
  darfLoeschen: boolean;
}

/** Bootsreservierung im Vereinskalender. */
export interface KalenderReservierung {
  id: string;
  bootId: string;
  boot: string;
  mitgliedId: string;
  name: string;
  von: string;
  bis: string;
  bemerkung: string;
  eigene: boolean;
}

export interface ReservierungListe {
  reservierungen: Reservierung[];
  darfReservieren: boolean;
  /** Bootsmann, Stellvertretung, Boote-Bearbeiter: auch für andere berechtigte Mitglieder. */
  darfFuerAndere: boolean;
  ich: string | null;
  berechtigte: { mitgliedId: string; name: string }[];
}

export interface TidenEreignis {
  art: 'HW' | 'NW';
  zeit: string;
  /** cm über Seekartennull (bzw. Pegelnull, wenn SKN unbekannt). */
  cm: number;
  /** Amtliche Vorhersage mit Windeinfluss (nur die nächsten Tage). */
  vorhersageCm: number | null;
  /** true: BSH-Vorausberechnung, false: eigene Berechnung. */
  amtlich: boolean;
  /** Nur Näherung aus dem Mondlauf (Hafen ohne harmonisches Modell). */
  mond?: boolean;
}

export interface TidenKalender {
  id: string;
  name: string;
  revier: string;
  bezug: 'SKN' | 'PNP';
  mthwCm: number | null;
  mtnwCm: number | null;
  bshText: string | null;
  bshStand: string | null;
  modellQuelle: 'BSH' | 'PEGELONLINE' | null;
  modellStand: string | null;
  amtlichBis: string | null;
  ereignisse: TidenEreignis[];
  mond: TidenMond[];
  /** „BSH“ oder der BSH-Nachbarpegel, an dem die eigene Berechnung abgeglichen ist. */
  abgleichAn: string | null;
  /** Näherung aus dem Mondlauf: abgeglichen an so vielen Tagen BSH-Vorhersage (null: nicht verwendet). */
  mondTage: number | null;
  /** Ab diesem Tag langfristige Vorausberechnung (mit Hinweis). */
  langfristAb: string | null;
}

export interface TidenMond { phase: 'Neumond' | 'ErstesViertel' | 'Vollmond' | 'LetztesViertel'; zeit: string }

/** Ein Punkt des Tagesverlaufs (10-Minuten-Raster), Höhen in cm über SKN. */
export interface TidenPunkt {
  zeit: string;
  cm: number | null;
  /** true: Vorausberechnung des BSH, false: zwischen HW und NW interpoliert. */
  amtlich: boolean;
  vorhersageCm: number | null;
  messungCm: number | null;
}

/** Drei Stunden eines Tages aus der DWD-Vorhersage (Zeit = Beginn). */
export interface WetterAbschnitt {
  zeit: string;
  symbol: string;
  temp: number | null;
  regenMm: number | null;
  windBft: number | null;
  windKn: number | null;
  boeKn: number | null;
  richtung: string | null;
  richtungGrad: number | null;
}

/** Wetter eines Tages (DWD MOSMIX): Symbol, °C, mm/%, Wind tagsüber und stärkste Böe; Richtung = woher. */
export interface WetterTag {
  datum: string;
  symbol: string;
  beschreibung: string;
  tempMax: number | null;
  tempMin: number | null;
  regenMm: number | null;
  regenRisiko: number | null;
  windBft: number | null;
  windKn: number | null;
  boeBft: number | null;
  boeKn: number | null;
  richtung: string | null;
  richtungGrad: number | null;
  abschnitte: WetterAbschnitt[];
}

export interface TidenWetter {
  hafen: string;
  station: string;
  stationName: string | null;
  ausgabe: string | null;
  verfuegbar: boolean;
  tage: WetterTag[];
}

export interface TidenTag {
  id: string;
  name: string;
  revier: string;
  bezug: 'SKN' | 'PNP';
  datum: string;
  mthwCm: number | null;
  mtnwCm: number | null;
  sonnenAufgang: string | null;
  sonnenUntergang: string | null;
  punkte: TidenPunkt[];
  ereignisse: TidenEreignis[];
  mond: TidenMond[];
  bshText: string | null;
  bshStand: string | null;
  modellQuelle: 'BSH' | 'PEGELONLINE' | null;
  modellStand: string | null;
  amtlichBis: string | null;
  abgleichAn: string | null;
  /** Näherung aus dem Mondlauf: abgeglichen an so vielen Tagen BSH-Vorhersage (null: nicht verwendet). */
  mondTage: number | null;
  langfristAb: string | null;
}

// ---------- Kassenbuch ----------

export type KassenArt = 'Einnahme' | 'Ausgabe';
/** Kategorie je Einnahme/Ausgabe, in der Verwaltung pflegbar; „Anfangsbestand“ ist die feste Systemkategorie. */
export interface KassenKategorie {
  id: string;
  art: KassenArt;
  name: string;
  reihenfolge: number;
  aktiv: boolean;
  system: boolean;
  /** Zahl der Buchungen mit dieser Kategorie (dann nicht löschbar). */
  buchungen: number;
}

export interface Kassenbuchung {
  id: string;
  jahr: number;
  nummer: number;
  datum: string;
  art: KassenArt;
  betrag: number;
  kategorieId: string;
  /** Name der Kategorie */
  kategorie: string;
  text: string;
  belegNr: string;
  /** Kassenbestand nach dieser Buchung. */
  saldo: number;
  stornoVonId: string | null;
  stornoVon: string | null;
  storniertDurchId: string | null;
  storniertDurch: string | null;
  erfasstVon: string;
  erfasstAm: string;
  /** Liegt im festgeschriebenen Zeitraum. */
  festgeschrieben: boolean;
  /** Angehängte Beleg-Dateien (ohne Inhalt). */
  belege: KassenBeleg[];
}

export interface KassenBeleg {
  id: string;
  dateiname: string;
  mimeTyp: string;
  /** Bytes */
  groesse: number;
  sha256: string;
  hochgeladenVonId: string | null;
  hochgeladenVon: string;
  hochgeladenAm: string;
}

export interface Kassenzaehlung {
  id: string;
  datum: string;
  gezaehlt: number;
  buchbestand: number;
  differenz: number;
  bemerkung: string;
  erfasstVon: string;
  erfasstAm: string;
}

export interface Kassenbuch {
  jahr: number;
  monat: number | null;
  von: string;
  bis: string;
  vortrag: number;
  einnahmen: number;
  ausgaben: number;
  endbestand: number;
  /** Aktueller Kassenbestand (alle Buchungen). */
  bestand: number;
  anfangsbestandFehlt: boolean;
  jahre: number[];
  buchungen: Kassenbuchung[];
  zaehlungen: Kassenzaehlung[];
  /** Festgeschrieben bis einschließlich (null = nie). */
  festgeschriebenBis: string | null;
  /** Datum der frühesten Buchung überhaupt (Vorschlag für einen nachträglichen Anfangsbestand). */
  ersteBuchung: string | null;
  kategorien: KassenKategorie[];
}

export interface KassenbuchungEingabe {
  datum: string;
  art: KassenArt;
  betrag: number;
  kategorieId: string;
  text: string;
  belegNr: string;
}

/** Stand der Seekarte (Kacheln baut der Server aus den OSM-Wasserflächen). */
export interface KartenStatus {
  bereit: boolean;
  /** Stand der Kacheln (für die Adresse und den Browser-Cache). */
  version: string | null;
  minZoom: number;
  maxZoom: number;
  /** West, Süd, Ost, Nord in Grad. */
  gebiet: [number, number, number, number];
  laeuft: boolean;
  phase: string;
  fehler: string | null;
  erstellt: string | null;
  quelleStand: string | null;
  quelle: string | null;
}

/** Hafen auf der Karte: Lage, Wasserstand der nächsten 72 h ab start im Abstand schrittMinuten, HW/NW. */
export interface KartenStation {
  id: string;
  name: string;
  revier: string;
  breite: number;
  laenge: number;
  bezug: string;
  mthwCm: number | null;
  mtnwCm: number | null;
  start: string;
  schrittMinuten: number;
  cm: (number | null)[];
  ereignisse: TidenEreignis[];
}

export interface KartenDaten {
  stand: string;
  karte: KartenStatus;
  stationen: KartenStation[];
}

/** Wetter jetzt (Drei-Stunden-Abschnitt des DWD) mit Tageswerten für einen Hafen. */
export interface KartenWetter {
  id: string;
  station: string;
  stationName: string | null;
  zeit: string;
  symbol: string;
  beschreibung: string;
  temp: number | null;
  tempMax: number | null;
  tempMin: number | null;
  windBft: number | null;
  windKn: number | null;
  boeKn: number | null;
  richtung: string | null;
  richtungGrad: number | null;
}

/** Eine Kachel der Seekarte: Wasserringe und Küstenlinien in Kachelkoordinaten 0…4096; v = ganz Wasser. */
export interface KartenKachel {
  w?: number[][];
  k?: number[][];
  v?: number;
}

/**
 * Seezeichen aus OpenSeaMap: art leuchtturm | feuerschiff | feuer | tonne | bake; typ = seamark:type (z. B. buoy_lateral). Farben mit „;“
 * getrennt (oben nach unten bzw. links nach rechts), licht = Farbkürzel des Feuers (W, R, G, Y …), kennung z. B. „Fl(2) G 9s“.
 */
export interface Seezeichen {
  breite: number;
  laenge: number;
  art: 'leuchtturm' | 'feuerschiff' | 'feuer' | 'tonne' | 'bake';
  typ: string;
  name: string;
  kennung: string;
  kategorie?: string;
  form?: string;
  farben?: string;
  muster?: string;
  topp?: string;
  toppFarben?: string;
  licht?: string;
  wichtig: boolean;
}

/** Stand der Seezeichen; liste = nur die wichtigen, die übrigen je Kachel der Zoomstufe kachelZoom. */
/** Fluss oder Kanal als Linie: p = Breite/Länge abwechselnd, meter = gezeichnete Breite. */
/** Wasserlinie; k: kleiner Fluss bzw. Kanal ohne Angaben zur Schifffahrt (erst ab Zoom 9 gezeichnet). */
export interface KartenFluss { name: string; art: 'river' | 'canal'; meter: number; p: number[]; k?: boolean }

/** Vom Verein gepflegte Angaben zu einer Schleuse. */
export interface SchleuseVerein {
  ukw: string | null; telefon: string | null; zeiten: string | null; hinweis: string | null; quelle: string | null;
  geprueft: string | null; geaendert: string; von: string | null;
}

/** Schleuse aus OpenStreetMap (zeiten im Format opening_hours) mit den Angaben des Vereins. */
export interface KartenSchleuse {
  schluessel: string; name: string; gewaesser: string; breite: number; laenge: number; kammern: number;
  ukw: string | null; zeiten: string | null; telefon: string | null; web: string | null; verein: SchleuseVerein | null;
}

/** Marina aus OpenStreetMap. */
export interface KartenMarina { name: string; breite: number; laenge: number; liegeplaetze: string | null; ukw: string | null; telefon: string | null; web: string | null }

/** Binnenwasserfläche: Ringe mit Breite/Länge abwechselnd (Löcher gerade-ungerade). */
export interface KartenFlaeche { r: number[][] }

export interface KartenGewaesser {
  bereit: boolean; laedt: boolean; fehler: string | null; stand: string | null; fluesse: number; schleusen: KartenSchleuse[];
  marinas: KartenMarina[] | null; flaechenStand: string | null; kachelZoom: number; seenStand?: string | null;
}

export interface SchleuseVereinEingabe {
  schluessel: string; name: string; ukw: string | null; telefon: string | null; zeiten: string | null; hinweis: string | null;
  quelle: string | null; geprueft: string | null;
}

export interface SeezeichenAntwort {
  bereit: boolean;
  laedt: boolean;
  fehler: string | null;
  stand: string | null;
  kachelZoom: number;
  anzahl: number;
  liste: Seezeichen[];
}

/** Wind einer Stunde: Knoten, Beaufort, Richtung woher (Grad), Böen in Knoten. */
export interface WindWert {
  kn: number;
  bft: number;
  grad: number;
  boeKn: number | null;
  /** Nur bei der eigenen Mischung der Windmodelle: Streuung zwischen den Modellen und deren Anzahl. */
  streuungKn?: number | null;
  streuungGrad?: number | null;
  modelle?: number | null;
}

/** Windquelle zur Auswahl: Art (Stationen, Modellraster, eigene Mischung) und wie weit sie vorhersagt. */
export interface WindQuelle {
  id: string;
  name: string;
  anbieter: string;
  art: 'stationen' | 'modell' | 'eigene';
  raster: string;
  takt: string;
  prognose: string;
  vorhersageBis: string | null;
  hinweis: string | null;
}

export interface WindStation {
  id: string;
  name: string;
  breite: number;
  laenge: number;
  verfuegbar: boolean;
  /** Je Zeitschritt (stunden) ein Wert oder null. */
  werte: (WindWert | null)[];
}

/** Windpfeile: Zeitschritte in Stunden ab start (volle Stunde, UTC). */
export interface KartenWind {
  start: string;
  stunden: number[];
  ausgabe: string | null;
  stationen: WindStation[];
  /** Abruf läuft (Fortschritt in Prozent); nach kurzer Zeit erneut fragen. */
  laedt?: boolean;
  fortschritt?: number | null;
}

/** Strömung: Knoten und Richtung, wohin sie setzt. */
export interface StromWert {
  kn: number;
  grad: number;
}

export interface StromPunkt {
  breite: number;
  laenge: number;
  werte: (StromWert | null)[];
}

export interface KartenStroemung {
  aktiv: boolean;
  verfuegbar: boolean;
  quelle: string | null;
  hinweis: string | null;
  start: string;
  stunden: number[];
  stand: string | null;
  punkte: StromPunkt[];
  /** Abruf läuft (Fortschritt in Prozent); nach kurzer Zeit erneut fragen. */
  laedt?: boolean;
  fortschritt?: number | null;
}

/** Chat-Nachricht mit Ortsangabe (nur lesbare, höchstens 21 Tage alt). */
export interface ChatOrt {
  id: string;
  kanalId: string;
  kanal: string;
  art: string;
  breite: number;
  laenge: number;
  zeit: string;
  autor: string;
  text: string;
  bild: string | null;
  bootName: string;
}

// ---------- Markierte Orte (Karte im Tidenkalender) ----------

export type OrtKategorie = 'Hafen' | 'Marina' | 'Ankerplatz' | 'StrandBucht' | 'Gaststaette';

export interface OrtKurz {
  id: string;
  name: string;
  kategorie: OrtKategorie;
  breite: number;
  laenge: number;
  oeffentlich: boolean;
  eigener: boolean;
  autor: string;
  /** Mittel der neuesten Bewertung je Konto (0–5), null = noch keine. */
  schnitt: number | null;
  bewertungen: number;
  eintraege: number;
  erstellt: string;
  zuletzt: string;
}

export interface OrtEintrag {
  id: string;
  autor: string;
  eigener: boolean;
  darfLoeschen: boolean;
  text: string;
  sterne: number | null;
  boot: string | null;
  zeit: string;
  bearbeitet: string | null;
  fotos: string[];
}

export interface OrtDetail {
  ort: OrtKurz;
  eintraege: OrtEintrag[];
  darfAendern: boolean;
  darfLoeschen: boolean;
}

export interface OrtFotoEingabe { daten: string; dateiname: string }

export interface OrtEintragEingabe { text: string; sterne: number | null; bootId: string | null; fotos: OrtFotoEingabe[] }

export interface OrtEingabe { name: string; kategorie: OrtKategorie; breite: number; laenge: number; oeffentlich: boolean }

// ---------- Signal-Versand (Verwaltung) ----------
export interface SignalWerte {
  url: string;
  absender: string;
  jeMinute: number;
  /** Adresse und Absendernummer gesetzt. */
  aktiv: boolean;
}

/** Signal-Anbindung: „Verwaltung“ (gespeichert, gilt vor) oder „Konfiguration“ (Umgebung/appsettings). */
export interface SignalEinstellungen {
  quelle: 'Verwaltung' | 'Konfiguration';
  wirksam: SignalWerte;
  konfiguration: SignalWerte;
  geaendertVon: string | null;
  geaendertAm: string | null;
}

export interface SignalEinstellungenEingabe {
  url: string;
  absender: string;
  jeMinute: number;
}

export interface SignalTestErgebnis {
  ok: boolean;
  meldung: string;
  registriert?: boolean | null;
}
