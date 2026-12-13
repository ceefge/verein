/**
 * Abgleich zwischen der Hafenauswahl oben im Tidenkalender und der Karte: Ein Klick auf einen Hafen der Karte wählt ihn oben aus
 * (Revier und Hafen), sofern er dort zur Auswahl steht.
 */
import type { TidenRevier } from '@/api/types';

/** Revier eines Hafens in der Auswahl; null, wenn der Hafen dort nicht vorkommt. */
export function revierVonHafen(reviere: readonly TidenRevier[], id: string): string | null {
  return reviere.find((r) => r.haefen.some((h) => h.id === id))?.name ?? null;
}

/** Neue Auswahl (Revier und Hafen) nach einem Klick auf der Karte; null, wenn sich nichts ändert oder der Hafen unbekannt ist. */
export function auswahlAusKarte(reviere: readonly TidenRevier[], aktuell: { revier: string; hafen: string }, id: string): { revier: string; hafen: string } | null {
  const revier = revierVonHafen(reviere, id);
  if (!revier || (revier === aktuell.revier && id === aktuell.hafen)) return null;
  return { revier, hafen: id };
}
