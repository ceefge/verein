/**
 * Bild im Browser verkleinern und als JPEG neu kodieren, bevor es hochgeladen wird: spart Speicher und Datenvolumen
 * und entfernt nebenbei alle Metadaten (EXIF, z. B. GPS-Position). Die Ausrichtung des Handyfotos wendet der Browser
 * beim Dekodieren selbst an (image-orientation: from-image).
 */
export interface Verkleinert {
  daten: string;
  vorschau: string;
  breite: number;
  hoehe: number;
}

async function laden(datei: File): Promise<ImageBitmap | HTMLImageElement> {
  if ('createImageBitmap' in window) {
    try {
      return await createImageBitmap(datei, { imageOrientation: 'from-image' });
    } catch { /* z. B. HEIC: unten mit <img> versuchen */ }
  }
  const url = URL.createObjectURL(datei);
  try {
    const img = new Image();
    img.src = url;
    await img.decode();
    return img;
  } finally {
    setTimeout(() => URL.revokeObjectURL(url), 1000);
  }
}

function zeichnen(quelle: ImageBitmap | HTMLImageElement, max: number, qualitaet: number, quadrat: boolean) {
  const w = 'naturalWidth' in quelle ? quelle.naturalWidth : quelle.width;
  const h = 'naturalHeight' in quelle ? quelle.naturalHeight : quelle.height;
  // Vorschau quadratisch aus der Mitte geschnitten, großes Bild im Seitenverhältnis.
  const sx = quadrat ? Math.max(0, (w - h) / 2) : 0;
  const sy = quadrat ? Math.max(0, (h - w) / 2) : 0;
  const sw = quadrat ? Math.min(w, h) : w;
  const sh = quadrat ? Math.min(w, h) : h;
  const f = Math.min(1, max / Math.max(sw, sh));
  const cw = Math.round(sw * f);
  const ch = Math.round(sh * f);
  const canvas = document.createElement('canvas');
  canvas.width = cw;
  canvas.height = ch;
  const ctx = canvas.getContext('2d')!;
  ctx.fillStyle = '#fff';
  ctx.fillRect(0, 0, cw, ch);
  ctx.imageSmoothingQuality = 'high';
  ctx.drawImage(quelle, sx, sy, sw, sh, 0, 0, cw, ch);
  return { url: canvas.toDataURL('image/jpeg', qualitaet), breite: cw, hoehe: ch };
}

export async function bildVerkleinern(datei: File): Promise<Verkleinert> {
  if (!datei.type.startsWith('image/')) throw new Error('Bitte eine Bilddatei wählen.');
  let quelle: ImageBitmap | HTMLImageElement;
  try {
    quelle = await laden(datei);
  } catch {
    throw new Error(`„${datei.name}“ kann der Browser nicht lesen. Bitte als JPEG oder PNG speichern.`);
  }
  let gross = zeichnen(quelle, 1600, 0.85, false);
  // Sehr detailreiche Bilder: Qualität senken, bis es unter ~2 MB bleibt.
  for (const q of [0.75, 0.65] as const) {
    if (gross.url.length * 0.75 < 2_300_000) break;
    gross = zeichnen(quelle, 1600, q, false);
  }
  const klein = zeichnen(quelle, 320, 0.8, true);
  if ('close' in quelle) quelle.close();
  return { daten: gross.url, vorschau: klein.url, breite: gross.breite, hoehe: gross.hoehe };
}

/** Foto (verkleinert, ohne Metadaten wie GPS) oder PDF (unverändert) als Base64 zum Hochladen. */
export async function dateiAlsBase64(datei: File): Promise<{ daten: string; name: string }> {
  if (datei.type.startsWith('image/')) {
    const v = await bildVerkleinern(datei);
    return { daten: v.daten.replace(/^data:[^,]+,/, ''), name: datei.name.replace(/\.\w+$/, '') + '.jpg' };
  }
  const bytes = new Uint8Array(await datei.arrayBuffer());
  let s = '';
  for (let i = 0; i < bytes.length; i += 0x8000) s += String.fromCharCode(...bytes.subarray(i, i + 0x8000));
  return { daten: btoa(s), name: datei.name };
}

/**
 * Beleg (Quittung, Rechnung) zum Hochladen vorbereiten: Fotos – auch HEIC vom iPhone, soweit der Browser sie lesen kann – werden
 * als JPEG neu kodiert (ohne Metadaten) und nur mäßig verkleinert, damit lange Kassenbons lesbar bleiben; PDF bleibt unverändert.
 */
export async function belegVorbereiten(datei: File): Promise<File> {
  const pdf = datei.type === 'application/pdf' || /\.pdf$/i.test(datei.name);
  if (pdf) return datei;
  if (!datei.type.startsWith('image/') && !/\.(heic|heif)$/i.test(datei.name)) {
    throw new Error(`„${datei.name}“: Bitte ein PDF oder ein Foto wählen.`);
  }
  let quelle: ImageBitmap | HTMLImageElement;
  try {
    quelle = await laden(datei);
  } catch {
    throw new Error(`„${datei.name}“ kann der Browser nicht lesen. Bitte als JPEG, PNG oder PDF speichern.`);
  }
  let bild = zeichnen(quelle, 3000, 0.85, false);
  for (const q of [0.75, 0.6] as const) {
    if (bild.url.length * 0.75 < 6_000_000) break;
    bild = zeichnen(quelle, 3000, q, false);
  }
  if ('close' in quelle) quelle.close();
  // Kein fetch(data:…): die Content-Security-Policy (connect-src 'self') blockt das („Failed to fetch“).
  const blob = dataUrlZuBlob(bild.url);
  return new File([blob], datei.name.replace(/\.\w+$/, '') + '.jpg', { type: 'image/jpeg' });
}

/** data:-URL (Base64) in einen Blob umwandeln, ohne Netzwerkzugriff. */
function dataUrlZuBlob(url: string): Blob {
  const komma = url.indexOf(',');
  const kopf = url.slice(0, komma);
  const daten = url.slice(komma + 1);
  const typ = /data:([^;]+)/.exec(kopf)?.[1] ?? 'application/octet-stream';
  const roh = atob(daten);
  const bytes = new Uint8Array(roh.length);
  for (let i = 0; i < roh.length; i++) bytes[i] = roh.charCodeAt(i);
  return new Blob([bytes], { type: typ });
}
