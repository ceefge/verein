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
