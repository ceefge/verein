/**
 * Liest aus einem JPEG die Aufnahmezeit und die GPS-Position (EXIF), bevor das Bild beim Verkleinern ohne Metadaten neu kodiert wird.
 * Für Boots-Logbuch und Chat, wo der Benutzer die Angaben ausdrücklich übernimmt. Andere Formate (PNG, HEIC, WebP) liefern nichts.
 */
export interface FotoDaten {
  /** ISO-Zeitpunkt mit Zeitzone, wenn bekannt (GPS-Zeit ist UTC; sonst EXIF-Offset bzw. Zeitzone des Browsers). */
  aufnahme: string | null;
  breite: number | null;
  laenge: number | null;
  /**
   * GPS-Block vorhanden, aber genullt: Android entfernt so die Position, wenn eine App (auch der Browser über die Fotoauswahl)
   * das Bild ohne Berechtigung „Medien-Standort“ bekommt. Das Original im Handy hat den Ort noch.
   */
  ortEntfernt?: boolean;
}

const LEER: FotoDaten = { aufnahme: null, breite: null, laenge: null };

export async function fotoDatenLesen(datei: File): Promise<FotoDaten> {
  try {
    const puffer = await datei.slice(0, 256 * 1024).arrayBuffer();
    return lesen(new DataView(puffer));
  } catch {
    return LEER;
  }
}

function lesen(v: DataView): FotoDaten {
  if (v.byteLength < 4 || v.getUint16(0) !== 0xffd8) return LEER;
  let p = 2;
  while (p + 4 <= v.byteLength) {
    const marker = v.getUint16(p);
    const laenge = v.getUint16(p + 2);
    // APP1 mit "Exif\0\0"
    if (marker === 0xffe1 && p + 10 <= v.byteLength && v.getUint32(p + 4) === 0x45786966 && v.getUint16(p + 8) === 0) {
      return tiff(v, p + 10);
    }
    if ((marker & 0xff00) !== 0xff00 || marker === 0xffda) break;
    p += 2 + laenge;
  }
  return LEER;
}

function tiff(v: DataView, start: number): FotoDaten {
  const le = v.getUint16(start) === 0x4949;
  const u16 = (o: number) => v.getUint16(start + o, le);
  const u32 = (o: number) => v.getUint32(start + o, le);
  const rational = (o: number) => { const n = u32(o); const d = u32(o + 4); return d ? n / d : 0; };
  const ascii = (o: number, n: number) => {
    let s = '';
    for (let i = 0; i < n; i++) { const c = v.getUint8(start + o + i); if (!c) break; s += String.fromCharCode(c); }
    return s;
  };

  /** Einträge eines IFD als Map Tag → { Typ, Anzahl, Wert-Offset } */
  function ifd(o: number) {
    const m = new Map<number, { typ: number; n: number; wert: number }>();
    const anzahl = u16(o);
    for (let i = 0; i < anzahl; i++) {
      const e = o + 2 + i * 12;
      const typ = u16(e + 2);
      const n = u32(e + 4);
      const groesse = ({ 1: 1, 2: 1, 3: 2, 4: 4, 5: 8, 7: 1, 9: 4, 10: 8 } as Record<number, number>)[typ] ?? 1;
      m.set(u16(e), { typ, n, wert: groesse * n > 4 ? u32(e + 8) : e + 8 });
    }
    return m;
  }

  const ifd0 = ifd(u32(4));
  let zeit: string | null = null;
  let offset = '';
  const exifZeiger = ifd0.get(0x8769);
  if (exifZeiger) {
    const exif = ifd(u32(exifZeiger.wert));
    const dto = exif.get(0x9003) ?? ifd0.get(0x0132);
    if (dto) zeit = ascii(dto.wert, dto.n);
    const off = exif.get(0x9011);
    if (off) offset = ascii(off.wert, off.n);
  }

  let breite: number | null = null;
  let laenge: number | null = null;
  let gpsZeit: string | null = null;
  let ortEntfernt = false;
  const gpsZeiger = ifd0.get(0x8825);
  if (gpsZeiger) {
    const gps = ifd(u32(gpsZeiger.wert));
    const grad = (t: number) => { const e = gps.get(t); return e && e.n >= 3 ? rational(e.wert) + rational(e.wert + 8) / 60 + rational(e.wert + 16) / 3600 : null; };
    const ref = (t: number) => { const e = gps.get(t); return e ? ascii(e.wert, Math.min(e.n, 2)) : ''; };
    const b = grad(2);
    const l = grad(4);
    if (b !== null && l !== null && (b !== 0 || l !== 0)) {
      breite = ref(1) === 'S' ? -b : b;
      laenge = ref(3) === 'W' ? -l : l;
    } else if (b === 0 && l === 0) {
      ortEntfernt = true;
    }
    const datum = gps.get(29);
    const uhr = gps.get(7);
    if (datum && uhr && uhr.n >= 3) {
      const d = ascii(datum.wert, datum.n).replace(/:/g, '-');
      const h = Math.floor(rational(uhr.wert));
      const m = Math.floor(rational(uhr.wert + 8));
      const s = Math.floor(rational(uhr.wert + 16));
      if (/^\d{4}-\d{2}-\d{2}$/.test(d)) gpsZeit = `${d}T${String(h).padStart(2, '0')}:${String(m).padStart(2, '0')}:${String(s).padStart(2, '0')}Z`;
    }
  }

  return { aufnahme: aufnahmeIso(zeit, offset, gpsZeit), breite, laenge, ortEntfernt };
}

/** EXIF-Zeit „2026:12:11 14:32:05“ → ISO mit Offset; ohne Offset als Ortszeit des Browsers. GPS-Zeit (UTC) nur als Ersatz. */
function aufnahmeIso(exif: string | null, offset: string, gps: string | null): string | null {
  const m = exif?.match(/^(\d{4}):(\d{2}):(\d{2}) (\d{2}):(\d{2}):(\d{2})/);
  if (m) {
    const lokal = `${m[1]}-${m[2]}-${m[3]}T${m[4]}:${m[5]}:${m[6]}`;
    if (/^[+-]\d{2}:\d{2}$/.test(offset)) return new Date(lokal + offset).toISOString();
    const d = new Date(lokal);
    if (!Number.isNaN(d.getTime())) return d.toISOString();
  }
  return gps && !Number.isNaN(new Date(gps).getTime()) ? new Date(gps).toISOString() : null;
}

/** 53,5402° N → „53°32,41′ N“ (nautische Schreibweise). */
export function positionText(breite: number, laenge: number): string {
  const teil = (w: number, plus: string, minus: string) => {
    const a = Math.abs(w);
    const g = Math.floor(a);
    const min = ((a - g) * 60).toFixed(2).replace('.', ',');
    return `${g}°${min}′ ${w >= 0 ? plus : minus}`;
  };
  return `${teil(breite, 'N', 'S')} ${teil(laenge, 'E', 'W')}`;
}

export interface Standort { breite: number; laenge: number; genauigkeit: number }

/** Aktuelle Position des Geräts (GPS); wirft eine verständliche Meldung, wenn es nicht geht. */
export function standortBestimmen(): Promise<Standort> {
  return new Promise((ok, fehler) => {
    if (!window.isSecureContext || !navigator.geolocation) {
      fehler(new Error('Die Position lässt sich nur über eine sichere Verbindung (https) abfragen.'));
      return;
    }
    navigator.geolocation.getCurrentPosition(
      (p) => ok({ breite: p.coords.latitude, laenge: p.coords.longitude, genauigkeit: Math.round(p.coords.accuracy) }),
      (e) => fehler(new Error(e.code === e.PERMISSION_DENIED
        ? 'Standort nicht erlaubt – in den Browser-Einstellungen für diese Seite freigeben.'
        : 'Position konnte nicht bestimmt werden (kein GPS-Empfang?).')),
      { enableHighAccuracy: true, timeout: 20000, maximumAge: 60000 });
  });
}

export function kartenLink(breite: number, laenge: number): string {
  return `https://www.openstreetmap.org/?mlat=${breite.toFixed(5)}&mlon=${laenge.toFixed(5)}#map=14/${breite.toFixed(5)}/${laenge.toFixed(5)}`;
}
