<script setup lang="ts">
import { computed, onMounted, ref } from 'vue';
import { api } from '@/api/client';
import type { Polardiagramm, PolareStand } from '@/api/types';

/**
 * Polardiagramm eines Bootes: Bootsgeschwindigkeit je wahrem Windwinkel (TWA) für jede wahre Windgeschwindigkeit (TWS) als
 * Halbkreis-Diagramm (Wind von oben), dazu die Tabelle. Bootsverwalter fügen die Tabelle ein oder laden eine Datei der
 * Navigationsprogramme (CSV/POL/TXT).
 */
const props = defineProps<{ bootId: string }>();

const stand = ref<PolareStand | null>(null);
const fehler = ref('');
const bearbeiten = ref(false);
const text = ref('');
const laeuft = ref(false);
const tabelle = ref(false);
const hervor = ref<number | null>(null);

onMounted(async () => {
  try {
    stand.value = await api.bootPolare(props.bootId);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
});

function oeffnen() {
  text.value = stand.value?.text ?? '';
  fehler.value = '';
  bearbeiten.value = true;
}

async function dateiLaden(e: Event) {
  const input = e.target as HTMLInputElement;
  const f = input.files?.[0];
  input.value = '';
  if (!f) return;
  if (f.size > 200_000) {
    fehler.value = 'Die Datei ist zu groß für eine Polartabelle.';
    return;
  }
  text.value = await f.text();
}

async function speichern(neu: string) {
  fehler.value = '';
  laeuft.value = true;
  try {
    stand.value = await api.bootPolareSpeichern(props.bootId, neu);
    bearbeiten.value = false;
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

function entfernen() {
  if (window.confirm('Polardiagramm entfernen?')) void speichern('');
}

// --- Diagramm -------------------------------------------------------------------------------------------------------
const B = 215;
const H = 360;
const CX = 24;
const CY = 180;
const R = 150;

const d = computed<Polardiagramm | null>(() => stand.value?.diagramm ?? null);

/** Größte Bootsgeschwindigkeit, aufgerundet auf einen glatten Ringabstand. */
const skala = computed(() => {
  const max = Math.max(1, ...(d.value?.zeilen.flatMap((z) => z.fahrt.filter((f): f is number => f != null)) ?? [1]));
  const schritt = max > 16 ? 4 : max > 8 ? 2 : 1;
  return { max: Math.ceil(max / schritt) * schritt, schritt };
});

function punkt(winkel: number, fahrt: number) {
  const r = (fahrt / skala.value.max) * R;
  const w = (winkel * Math.PI) / 180;
  return { x: CX + r * Math.sin(w), y: CY - r * Math.cos(w) };
}

const ringe = computed(() => {
  const erg: number[] = [];
  for (let v = skala.value.schritt; v <= skala.value.max; v += skala.value.schritt) erg.push(v);
  return erg;
});

function bogen(v: number) {
  const r = (v / skala.value.max) * R;
  return `M ${CX} ${CY - r} A ${r} ${r} 0 0 1 ${CX} ${CY + r}`;
}

const strahlen = [30, 60, 90, 120, 150].map((w) => ({ w, ...punkt(w, skala.value.max) }));

/** Sequentielle Farben (ein Farbton, hell → dunkel) nach Windstärke. */
function farbe(i: number, n: number) {
  const t = n <= 1 ? 1 : i / (n - 1);
  const hell = [148, 190, 222];
  const dunkel = [1, 42, 63];
  const c = hell.map((h, k) => Math.round(h + (dunkel[k]! - h) * t));
  return `rgb(${c[0]}, ${c[1]}, ${c[2]})`;
}

const kurven = computed(() => {
  const dd = d.value;
  if (!dd) return [];
  return dd.winde.map((tws, i) => {
    const pkt = dd.zeilen.flatMap((z) => (z.fahrt[i] != null ? [{ winkel: z.winkel, fahrt: z.fahrt[i]!, ...punkt(z.winkel, z.fahrt[i]!) }] : []));
    return { tws, farbe: farbe(i, dd.winde.length), pkt, pfad: pkt.map((p, k) => `${k ? 'L' : 'M'} ${p.x.toFixed(1)} ${p.y.toFixed(1)}`).join(' ') };
  });
});

const zahl = (v: number | null) => (v == null ? '–' : v.toLocaleString('de-DE', { maximumFractionDigits: 2 }));
</script>

<template>
  <section v-if="stand && (stand.diagramm || stand.darfAendern)" class="card">
    <div class="row" style="justify-content: space-between">
      <h3 style="margin: 0">Polardiagramm</h3>
      <span class="row" style="gap: .4rem">
        <button v-if="stand.diagramm && !bearbeiten" type="button" class="link small" @click="tabelle = !tabelle">{{ tabelle ? 'Diagramm' : 'Tabelle' }}</button>
        <button v-if="stand.darfAendern && !bearbeiten" type="button" class="btn small secondary" @click="oeffnen">
          {{ stand.diagramm ? 'Bearbeiten' : 'Polare eintragen' }}</button>
      </span>
    </div>

    <form v-if="bearbeiten" class="einschub" @submit.prevent="speichern(text)">
      <p class="small muted" style="margin-top: 0">
        Tabelle einfügen oder Datei laden (CSV/POL/TXT, z. B. aus Expedition, OpenCPN, qtVlm): erste Zeile die Windgeschwindigkeiten (kn),
        darunter je Windwinkel (Grad) eine Zeile mit den Bootsgeschwindigkeiten (kn). Trennzeichen Semikolon, Tabulator oder Leerzeichen.
      </p>
      <textarea v-model="text" rows="10" class="tabelle-text" spellcheck="false" aria-label="Polartabelle"
        placeholder="TWA/TWS;6;8;10;12&#10;52;4,8;5,6;6,1;6,4&#10;90;5,5;6,5;7,0;7,3&#10;150;4,2;5,3;6,2;6,9"></textarea>
      <div class="row" style="margin-top: .5rem">
        <label class="btn secondary small" style="margin: 0">Datei laden
          <input type="file" accept=".csv,.pol,.txt,.tsv,text/plain,text/csv" hidden @change="dateiLaden" /></label>
        <span class="spacer"></span>
        <button v-if="stand.diagramm" class="link small" type="button" :disabled="laeuft" @click="entfernen">Entfernen</button>
        <button class="btn small" type="submit" :disabled="laeuft || !text.trim()">Speichern</button>
        <button class="btn secondary small" type="button" @click="bearbeiten = false">Abbrechen</button>
      </div>
    </form>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>

    <template v-if="d && !bearbeiten">
      <div v-if="!tabelle" class="diagramm">
        <svg :viewBox="`0 0 ${B} ${H}`" role="img" :aria-label="`Polardiagramm: Bootsgeschwindigkeit je Windwinkel für ${d.winde.length} Windgeschwindigkeiten`">
          <g class="gitter">
            <path v-for="v in ringe" :key="v" :d="bogen(v)" />
            <line v-for="s in strahlen" :key="s.w" :x1="CX" :y1="CY" :x2="s.x" :y2="s.y" />
            <line :x1="CX" :y1="CY - R" :x2="CX" :y2="CY + R" />
          </g>
          <g class="beschriftung">
            <text v-for="v in ringe" :key="v" :x="CX + 3" :y="CY + (v / skala.max) * R - 3">{{ v }} kn</text>
            <text v-for="s in strahlen" :key="s.w" :x="CX + (s.x - CX) * 1.08" :y="CY + (s.y - CY) * 1.08 + 4" text-anchor="middle">{{ s.w }}°</text>
            <text :x="CX + 4" :y="CY - R - 8">↓ Wind</text>
          </g>
          <g v-for="(k, i) in kurven" :key="k.tws" :opacity="hervor === null || hervor === i ? 1 : .15">
            <path :d="k.pfad" fill="none" :stroke="k.farbe" stroke-width="2" stroke-linejoin="round" />
            <circle v-for="p in k.pkt" :key="p.winkel" :cx="p.x" :cy="p.y" r="7" fill="transparent" class="ziel">
              <title>TWS {{ zahl(k.tws) }} kn · TWA {{ zahl(p.winkel) }}°: {{ zahl(p.fahrt) }} kn</title>
            </circle>
          </g>
        </svg>
        <ul class="legende small" aria-label="Windgeschwindigkeiten">
          <li v-for="(k, i) in kurven" :key="k.tws" @mouseenter="hervor = i" @mouseleave="hervor = null" @focusin="hervor = i" @focusout="hervor = null">
            <span class="strich" :style="{ background: k.farbe }"></span>{{ zahl(k.tws) }} kn
          </li>
        </ul>
      </div>
      <div v-else class="tabelle-rahmen">
        <table class="small">
          <thead><tr><th scope="col">TWA \ TWS</th><th v-for="w in d.winde" :key="w" scope="col">{{ zahl(w) }} kn</th></tr></thead>
          <tbody>
            <tr v-for="z in d.zeilen" :key="z.winkel"><th scope="row">{{ zahl(z.winkel) }}°</th><td v-for="(f, i) in z.fahrt" :key="i">{{ zahl(f) }}</td></tr>
          </tbody>
        </table>
      </div>
      <p class="small muted" style="margin-bottom: 0">Bootsgeschwindigkeit (kn) über wahrem Windwinkel, je Kurve eine wahre Windgeschwindigkeit.</p>
    </template>
    <p v-else-if="!bearbeiten" class="small muted" style="margin-bottom: 0">Noch kein Polardiagramm eingetragen.</p>
  </section>
</template>

<style scoped>
.diagramm { display: flex; flex-wrap: wrap; gap: .5rem 1rem; align-items: flex-start; }
.diagramm svg { flex: 1 1 260px; max-width: 300px; height: auto; }
.gitter path, .gitter line { fill: none; stroke: var(--line, #d9dee4); stroke-width: 1; }
.beschriftung text { font-size: 10px; fill: var(--muted, #6b7480); }
.ziel { cursor: crosshair; }
.legende { list-style: none; padding: 0; margin: 0; display: flex; flex-direction: column; gap: .15rem; }
.legende li { display: flex; align-items: center; gap: .4rem; cursor: default; }
.strich { display: inline-block; width: 18px; height: 3px; border-radius: 2px; }
.tabelle-text { font-family: ui-monospace, Consolas, monospace; font-size: .85rem; width: 100%; }
.tabelle-rahmen { overflow-x: auto; }
.tabelle-rahmen table { border-collapse: collapse; }
.tabelle-rahmen th, .tabelle-rahmen td { padding: .15rem .45rem; text-align: right; border-bottom: 1px solid var(--line, #e3e7ec); white-space: nowrap; }
</style>
