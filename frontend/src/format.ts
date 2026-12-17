const ZONE = 'Europe/Berlin';

const datum = new Intl.DateTimeFormat('de-DE', { timeZone: ZONE, weekday: 'short', day: '2-digit', month: '2-digit', year: 'numeric' });
const zeit = new Intl.DateTimeFormat('de-DE', { timeZone: ZONE, hour: '2-digit', minute: '2-digit' });
const kurz = new Intl.DateTimeFormat('de-DE', { timeZone: ZONE, day: '2-digit', month: '2-digit' });

export function fmtDatum(iso: string): string {
  return datum.format(new Date(iso));
}

export function fmtZeit(iso: string): string {
  return zeit.format(new Date(iso));
}

/** „Mi., 09.12.2026, 18:00–20:30“ bzw. ganztägig nur das Datum. */
export function fmtZeitraum(beginn: string, ende: string, ganztags: boolean): string {
  if (ganztags) return fmtDatum(beginn);
  const gleicherTag = datum.format(new Date(beginn)) === datum.format(new Date(ende));
  return gleicherTag
    ? `${fmtDatum(beginn)}, ${fmtZeit(beginn)}–${fmtZeit(ende)}`
    : `${fmtDatum(beginn)} ${fmtZeit(beginn)} – ${fmtDatum(ende)} ${fmtZeit(ende)}`;
}

/** Für Chat-Listen: heute nur Uhrzeit, sonst Datum. */
export function fmtRelativ(iso: string): string {
  const d = new Date(iso);
  return kurz.format(d) === kurz.format(new Date()) ? zeit.format(d) : kurz.format(d);
}

/** ISO-Datum (yyyy-mm-dd) → „09.12.2026“. */
export function fmtTag(iso: string | null): string {
  if (!iso) return '';
  const [y, m, d] = iso.split('-');
  return `${d}.${m}.${y}`;
}

/** Wert für <input type="datetime-local"> in Vereinszeit. */
/**
 * Ende eines Termins, das nie vor dem Beginn liegt (Werte im Format von datetime-local).
 * Ganztags zählt nur das Datum: liegt der Endtag vor dem Starttag, endet der Termin am Starttag.
 */
export function endeNichtVorBeginn(beginn: string, ende: string, ganztags: boolean): string {
  if (ganztags) {
    return ende.slice(0, 10) < beginn.slice(0, 10) ? `${beginn.slice(0, 10)}T23:59` : ende;
  }
  return ende < beginn ? beginn : ende;
}

export function toLocalInput(iso: string): string {
  const parts = new Intl.DateTimeFormat('sv-SE', {
    timeZone: ZONE, year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit',
  }).format(new Date(iso));
  return parts.replace(' ', 'T');
}

/** <input type="datetime-local"> (Vereinszeit) → ISO mit korrektem Offset. */
export function fromLocalInput(value: string): string {
  // Offset der Vereinszeit zu diesem Zeitpunkt bestimmen (Sommer-/Winterzeit).
  const guess = new Date(`${value}:00Z`);
  const local = new Date(guess.toLocaleString('en-US', { timeZone: ZONE }));
  const utc = new Date(guess.toLocaleString('en-US', { timeZone: 'UTC' }));
  const offsetMin = Math.round((local.getTime() - utc.getTime()) / 60000);
  return new Date(guess.getTime() - offsetMin * 60000).toISOString();
}

export const KATEGORIE_FARBEN: Record<string, string> = {
  Regatta: '#a42327',
  Jugend: '#1f8a4c',
  Geselliges: '#b7791f',
  Arbeitsdienst: '#6b4f2a',
  Hafen: '#2b6cb0',
  Verein: '#012a3f',
};

export function kategorieFarbe(k: string): string {
  return KATEGORIE_FARBEN[k] ?? '#66707a';
}

const euro = new Intl.NumberFormat('de-DE', { style: 'currency', currency: 'EUR' });
const zahl = new Intl.NumberFormat('de-DE', { maximumFractionDigits: 2 });

export function fmtEuro(betrag: number): string {
  return euro.format(betrag);
}

export function fmtZahl(wert: number | null | undefined, einheit = ''): string {
  if (wert === null || wert === undefined) return '';
  return einheit ? `${zahl.format(wert)} ${einheit}` : zahl.format(wert);
}

/** Heutiges Datum in Vereinszeit als yyyy-mm-dd. */
export function heuteIso(): string {
  return new Intl.DateTimeFormat('sv-SE', { timeZone: ZONE }).format(new Date());
}

export const HERKUNFT_TEXT: Record<string, string> = {
  Beitrag: 'Beitrag', Liegeplatz: 'Liegeplatz', Winterlager: 'Winterlager', Arbeitsdienst: 'Arbeitsdienst', Sonstiges: 'Sonstiges', Mahngebuehr: 'Mahngebühr',
  Ruecklastschrift: 'Rücklastschriftgebühr',
};

export const STATUS_KLASSE: Record<string, string> = {
  Offen: 'bad', Teilbezahlt: 'warn', Bezahlt: 'ok', Storniert: '', Erfasst: 'warn', Bestaetigt: 'ok', Abgelehnt: 'bad',
};

export const STATUS_TEXT: Record<string, string> = {
  Offen: 'offen', Teilbezahlt: 'teilweise bezahlt', Bezahlt: 'bezahlt', Storniert: 'storniert',
  Erfasst: 'zu prüfen', Bestaetigt: 'bestätigt', Abgelehnt: 'abgelehnt',
  Wartend: 'wartend', Vergeben: 'vergeben', Zurueckgezogen: 'zurückgezogen',
};

export const QUELLE_TEXT: Record<string, string> = { Ueberweisung: 'Überweisung', Lastschrift: 'Lastschrift', Bar: 'bar' };
export const ZAHLWEG_TEXT: Record<string, string> = { Ueberweisung: 'Überweisung', Lastschrift: 'Lastschrift' };

export const PLATZART_TEXT: Record<string, string> = {
  Ausleger: 'Ausleger', Laengsseits: 'längsseits', Fingersteg: 'Fingersteg', Halle: 'Halle', Freiflaeche: 'Freifläche',
};

export const EREIGNIS: Record<string, { text: string; farbe: string }> = {
  Eintritt: { text: 'Eintritt', farbe: '#1f8a4c' },
  Austritt: { text: 'Austritt', farbe: '#c0392b' },
  Aenderung: { text: 'Änderung', farbe: '#66707a' },
  GruppeBeigetreten: { text: 'Gruppe', farbe: '#2b6cb0' },
  GruppeVerlassen: { text: 'Gruppe', farbe: '#2b6cb0' },
  Notiz: { text: 'Notiz', farbe: '#b7791f' },
  Kontakt: { text: 'Kontakt', farbe: '#b7791f' },
  Beitrag: { text: 'Forderung', farbe: '#a42327' },
  Zahlung: { text: 'Zahlung', farbe: '#1f8a4c' },
  Arbeitsstunden: { text: 'Arbeitsstunden', farbe: '#6b4f2a' },
  Liegeplatz: { text: 'Hafen', farbe: '#012a3f' },
  Schluessel: { text: 'Schlüssel', farbe: '#5b4a8b' },
};

export const SCHADEN_STATUS: Record<string, { text: string; klasse: string }> = {
  Offen: { text: 'offen', klasse: 'bad' }, InArbeit: { text: 'in Arbeit', klasse: 'warn' }, Erledigt: { text: 'erledigt', klasse: 'ok' },
};

export const BOOT_EREIGNIS: Record<string, { text: string; farbe: string }> = {
  Aenderung: { text: 'Änderung', farbe: '#66707a' },
  Liegeplatz: { text: 'Platz', farbe: '#012a3f' },
  Bootsleute: { text: 'Bootsleute', farbe: '#2b6cb0' },
  Schaden: { text: 'Schaden', farbe: '#a42327' },
  Notiz: { text: 'Kommentar', farbe: '#b7791f' },
  Versicherung: { text: 'Haftpflicht', farbe: '#4a5568' },
  Logbuch: { text: 'Logbuch', farbe: '#2f6f4f' },
  Bord: { text: 'An Bord', farbe: '#1d6f8a' },
  Reservierung: { text: 'Reservierung', farbe: '#6b46c1' },
};

/** Mahnstufen: 1 = Zahlungserinnerung, 2 = 1. Mahnung, 3 = 2. (letzte) Mahnung. */
export const MAHNSTUFE: Record<number, string> = { 1: 'Zahlungserinnerung', 2: '1. Mahnung', 3: '2. Mahnung' };

export const MAHN_STATUS: Record<string, string> = { Vorschlag: 'Vorschlag', Geprueft: 'geprüft', Versendet: 'versendet' };

export const RECHNUNG_STATUS: Record<string, string> = { Entwurf: 'Entwurf', Geprueft: 'geprüft', Versendet: 'versendet' };

const zeitstempel = new Intl.DateTimeFormat('de-DE', {
  timeZone: ZONE, day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit', second: '2-digit',
});

/** „08.12.2026, 14:03:12“ (Protokoll). */
export function fmtZeitstempel(iso: string): string {
  return zeitstempel.format(new Date(iso));
}

/** Aktionen im Änderungsprotokoll: Text und Farbe. */
export const PROTOKOLL_ART: Record<string, { text: string; farbe: string }> = {
  Angelegt: { text: 'Angelegt', farbe: '#2e7d32' },
  Geaendert: { text: 'Geändert', farbe: '#1d4e89' },
  Geloescht: { text: 'Gelöscht', farbe: '#b3261e' },
  Anmeldung: { text: 'Anmeldung', farbe: '#5f6b7a' },
  AnmeldungFehlgeschlagen: { text: 'Fehlversuch', farbe: '#c25e00' },
  AnmeldungAbgewiesen: { text: 'Abgewiesen', farbe: '#c25e00' },
  Abmeldung: { text: 'Abmeldung', farbe: '#5f6b7a' },
  Sicherheit: { text: 'Sicherheit', farbe: '#8e24aa' },
  Export: { text: 'Export', farbe: '#00796b' },
  System: { text: 'System', farbe: '#5f6b7a' },
  Datenabruf: { text: 'Datenabruf', farbe: '#2a6f9b' },
};

/** Detailseite zu einem protokollierten Objekt (falls es eine gibt). */
export function objektPfad(typ: string | null, id: string | null): string | null {
  if (!typ || !id) return null;
  switch (typ) {
    case 'Mitglied': return `/mitglieder/${id}`;
    case 'Boot': return `/boote/${id}`;
    case 'Platz': return `/hafen/platz/${id}`;
    case 'Termin': return `/termine/${id}`;
    case 'Stundenzettel': return `/arbeitsstunden/zettel/${id}`;
    case 'Gruppe': return `/verwaltung/gruppen/${id}`;
    case 'Beitragsgruppe': return `/verwaltung/beitragsgruppen/${id}`;
    case 'Konto': return '/verwaltung/benutzer';
    default: return null;
  }
}

/** „Chip C-126“ bzw. „Schlüssel ohne Nr.“ */
/** Stand des Haftpflicht-Nachweises eines Bootes. */
export const HAFTPFLICHT_STAND: Record<string, { text: string; klasse: string }> = {
  Keine: { text: 'kein Nachweis', klasse: 'bad' },
  Offen: { text: 'wartet auf Prüfung', klasse: 'warn' },
  Abgelehnt: { text: 'abgelehnt', klasse: 'bad' },
  Abgelaufen: { text: 'abgelaufen', klasse: 'bad' },
  Gueltig: { text: 'verifiziert', klasse: 'ok' },
};

/** AIS-Tracking-Freigabe eines Bootes. */
/** Bootstyp; „trocken“ = sollte nicht trockenfallen (*). */
export const BOOTSART: Record<string, { text: string; trocken: boolean }> = {
  SegelSchwert: { text: 'Segelboot mit einklappbarem Schwert', trocken: false },
  SegelKiel: { text: 'Segelboot mit Kiel', trocken: true },
  Katamaran: { text: 'Katamaran', trocken: false },
  Trimaran: { text: 'Trimaran', trocken: false },
  MotorGleiter: { text: 'Motorboot Gleiter', trocken: false },
  MotorVerdraenger: { text: 'Motorboot Verdränger', trocken: true },
  Hausboot: { text: 'Hausboot', trocken: false },
  Sonstiges: { text: 'sonstiges', trocken: false },
};

export const AIS_TRACKING: Record<string, { text: string; hinweis: string }> = {
  Aus: { text: 'aus', hinweis: 'keine Aufzeichnung, Position wird im Verein nicht gezeigt' },
  Privat: { text: 'privat', hinweis: 'sehen nur Eigner, Bootsverwalter, Bootsleute und wer an Bord ist' },
  Oeffentlich: { text: 'öffentlich', hinweis: 'sehen alle Mitglieder auf der Karte' },
};

export function schliessmittelName(s: { art: string; nummer: string }): string {
  return `${s.art === 'Chip' ? 'Chip' : 'Schlüssel'} ${s.nummer || 'ohne Nr.'}`;
}

export const SCHLIESSMITTEL_STATUS: Record<string, { text: string; klasse: string }> = {
  Aktiv: { text: 'aktiv', klasse: 'ok' }, Verloren: { text: 'verloren', klasse: 'bad' }, Ausgemustert: { text: 'ausgemustert', klasse: '' },
};

/** Gründe, aus denen Moderatoren Beiträge und Anhänge ausblenden (wie in den Nutzungsbedingungen). */
export const AUSBLEND_GRUENDE: Record<string, string> = {
  Hassrede: 'Hassrede, Beleidigung oder Hetze',
  Rechtswidrig: 'rechtswidriger Inhalt',
  Urheberrecht: 'Verletzung von Urheber- oder Bildrechten',
  MoralEthik: 'Verstoß gegen Moral und Ethik',
};
