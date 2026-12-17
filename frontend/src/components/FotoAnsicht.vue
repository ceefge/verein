<script setup lang="ts">
import { onBeforeUnmount, onMounted, reactive, ref, watch } from 'vue';

/**
 * Foto groß über der Seite: mit zwei Fingern (oder Mausrad) zoomen, gezoomt verschieben, Doppeltipp wechselt zwischen
 * 1× und 2,5×. Schließen per ✕, Tippen neben das Bild, Esc oder die Zurück-Taste von Browser bzw. Handy (dafür legt die
 * Ansicht einen Verlaufseintrag an). In der App ersetzt so kein Bild die ganze Seite.
 * Unter dem Bild ist Platz für Bildunterschrift und weitere Knöpfe (Slot).
 */
const props = defineProps<{ url: string; alt?: string }>();
const emit = defineEmits<{ schliessen: [] }>();

const MAX = 6;
const sicht = reactive({ s: 1, x: 0, y: 0 });
const flaeche = ref<HTMLElement | null>(null);
const zeiger = new Map<number, { x: number; y: number }>();
/** Die ersten beiden Finger (nur aufrufen, wenn zeiger.size >= 2). */
const zwei = () => [...zeiger.values()] as [{ x: number; y: number }, { x: number; y: number }];
let pinch: { abstand: number; s: number; mx: number; my: number; x: number; y: number } | null = null;
let zug: { px: number; py: number; x: number; y: number; bewegt: boolean } | null = null;
let letzterTipp = 0;

function zuruecksetzen() {
  sicht.s = 1;
  sicht.x = 0;
  sicht.y = 0;
}
watch(() => props.url, zuruecksetzen);

/** Auf Punkt (cx, cy) relativ zur Flächenmitte zoomen, sodass dieser Punkt stehen bleibt. */
function zoomen(neu: number, cx: number, cy: number) {
  neu = Math.min(MAX, Math.max(1, neu));
  const f = neu / sicht.s;
  sicht.x = cx - (cx - sicht.x) * f;
  sicht.y = cy - (cy - sicht.y) * f;
  sicht.s = neu;
  if (neu === 1) zuruecksetzen();
}

function mitte(e: { clientX: number; clientY: number }) {
  const r = flaeche.value!.getBoundingClientRect();
  return { x: e.clientX - r.left - r.width / 2, y: e.clientY - r.top - r.height / 2 };
}

function runter(e: PointerEvent) {
  (e.currentTarget as HTMLElement).setPointerCapture(e.pointerId);
  zeiger.set(e.pointerId, { x: e.clientX, y: e.clientY });
  if (zeiger.size === 2) {
    const [a, b] = zwei();
    const m = mitte({ clientX: (a.x + b.x) / 2, clientY: (a.y + b.y) / 2 });
    pinch = { abstand: Math.hypot(a.x - b.x, a.y - b.y) || 1, s: sicht.s, mx: m.x, my: m.y, x: sicht.x, y: sicht.y };
    zug = null;
  } else if (zeiger.size === 1) {
    zug = { px: e.clientX, py: e.clientY, x: sicht.x, y: sicht.y, bewegt: false };
  }
}

function bewegen(e: PointerEvent) {
  if (!zeiger.has(e.pointerId)) return;
  zeiger.set(e.pointerId, { x: e.clientX, y: e.clientY });
  if (pinch && zeiger.size >= 2) {
    const [a, b] = zwei();
    const neu = Math.min(MAX, Math.max(1, pinch.s * Math.hypot(a.x - b.x, a.y - b.y) / pinch.abstand));
    const m = mitte({ clientX: (a.x + b.x) / 2, clientY: (a.y + b.y) / 2 });
    const f = neu / pinch.s;
    sicht.s = neu;
    sicht.x = m.x - (pinch.mx - pinch.x) * f;
    sicht.y = m.y - (pinch.my - pinch.y) * f;
  } else if (zug) {
    const dx = e.clientX - zug.px;
    const dy = e.clientY - zug.py;
    if (Math.abs(dx) + Math.abs(dy) > 6) zug.bewegt = true;
    if (sicht.s > 1) {
      sicht.x = zug.x + dx;
      sicht.y = zug.y + dy;
    }
  }
}

function hoch(e: PointerEvent) {
  zeiger.delete(e.pointerId);
  if (zeiger.size < 2 && pinch) {
    pinch = null;
    if (sicht.s < 1.05) zuruecksetzen();
    const rest = [...zeiger.values()][0];
    zug = rest ? { px: rest.x, py: rest.y, x: sicht.x, y: sicht.y, bewegt: true } : null;
    return;
  }
  if (zug && !zug.bewegt && e.type === 'pointerup') {
    const jetzt = Date.now();
    if (jetzt - letzterTipp < 300) {
      const m = mitte(e);
      if (sicht.s > 1) zuruecksetzen();
      else zoomen(2.5, m.x, m.y);
      letzterTipp = 0;
    } else {
      letzterTipp = jetzt;
    }
  }
  zug = null;
}

function rad(e: WheelEvent) {
  const m = mitte(e);
  zoomen(sicht.s * (e.deltaY < 0 ? 1.2 : 1 / 1.2), m.x, m.y);
}

/** Tippen neben das Bild (ungezoomt) schließt. */
function nebenTippen(e: MouseEvent) {
  if (sicht.s === 1 && e.target === e.currentTarget) zu();
}

// Zurück-Taste schließt die Ansicht statt die Seite zu verlassen.
let ueberZurueck = false;
function zurueck() {
  ueberZurueck = true;
  emit('schliessen');
}
function zu() {
  emit('schliessen');
}
function taste(e: KeyboardEvent) {
  if (e.key !== 'Escape') return;
  e.stopPropagation(); // nicht auch den Dialog darunter schließen
  zu();
}

onMounted(() => {
  history.pushState({ ...(history.state ?? {}), fotoAnsicht: true }, '');
  window.addEventListener('popstate', zurueck);
  window.addEventListener('keydown', taste, true);
});
onBeforeUnmount(() => {
  window.removeEventListener('popstate', zurueck);
  window.removeEventListener('keydown', taste, true);
  if (!ueberZurueck && history.state?.fotoAnsicht) history.back();
});
</script>

<template>
  <Teleport to="body">
    <div class="fa-hinten" role="dialog" aria-modal="true" :aria-label="alt || 'Foto'">
      <div ref="flaeche" class="fa-flaeche" @click="nebenTippen" @wheel.prevent="rad">
        <img :src="url" :alt="alt || 'Foto'" draggable="false"
          :style="{ transform: `translate(${sicht.x}px, ${sicht.y}px) scale(${sicht.s})` }"
          @pointerdown="runter" @pointermove="bewegen" @pointerup="hoch" @pointercancel="hoch" />
      </div>
      <div class="fa-unten">
        <slot />
        <div class="fa-knoepfe">
          <slot name="knoepfe" />
          <button v-if="sicht.s > 1" type="button" class="btn secondary small" @click="zuruecksetzen">1:1</button>
          <button type="button" class="btn secondary small" aria-label="Schließen" @click="zu">✕ Schließen</button>
        </div>
      </div>
    </div>
  </Teleport>
</template>

<style scoped>
.fa-hinten { position: fixed; inset: 0; z-index: 1100; display: flex; flex-direction: column; background: rgba(0, 0, 0, .9);
  padding: env(safe-area-inset-top, 0) 0 env(safe-area-inset-bottom, 0); }
.fa-flaeche { flex: 1; min-height: 0; display: flex; align-items: center; justify-content: center; overflow: hidden; padding: 12px; }
.fa-flaeche img { max-width: 100%; max-height: 100%; object-fit: contain; border-radius: 4px; touch-action: none; user-select: none;
  transform-origin: center center; cursor: grab; will-change: transform; }
.fa-unten { flex: none; display: flex; flex-direction: column; align-items: center; gap: .4rem; padding: .5rem .8rem .8rem; color: #fff; }
.fa-knoepfe { display: flex; gap: .5rem; flex-wrap: wrap; justify-content: center; }
</style>
