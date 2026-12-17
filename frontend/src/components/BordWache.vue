<script setup lang="ts">
import { onMounted, onUnmounted, ref } from 'vue';
import { alarmAus, ankerAufheben, ankerSetzen, aufzeichnungBeenden, aufzeichnungStarten, dienstStand, inApp, type BordDienstStand } from '@/app/bord';
import { fmtZeitstempel } from '@/format';

/**
 * An Bord in der Android-App: Strecke aufzeichnen (Handy-GPS, auch mit ausgeschaltetem Bildschirm, ohne Netz zwischengespeichert)
 * und Ankerwache (Alarm, wenn das Boot den Kreis um den Ankerplatz verlässt). Im Browser nur ein Hinweis auf die App.
 */
const props = defineProps<{ bootId: string; bootName: string }>();

const SPEICHER_RADIUS = 'verein.anker.radius';
const stand = ref<BordDienstStand | null>(null);
const fehler = ref('');
const laeuft = ref(false);
const ankerForm = ref(false);
const radius = ref(Number(localStorage.getItem(SPEICHER_RADIUS)) || 40);

let timer: ReturnType<typeof setInterval> | undefined;
async function aktualisieren() {
  stand.value = await dienstStand().catch(() => null);
}
onMounted(() => {
  if (!inApp) return;
  void aktualisieren();
  timer = setInterval(aktualisieren, 3000);
});
onUnmounted(() => clearInterval(timer));

const zeichnetAuf = () => !!stand.value?.aufzeichnung && stand.value.bootId === props.bootId;

async function tun(f: () => Promise<unknown>) {
  fehler.value = '';
  laeuft.value = true;
  try {
    await f();
    await aktualisieren();
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

const starten = () => tun(() => aufzeichnungStarten(props.bootId, props.bootName));
const beenden = () => tun(aufzeichnungBeenden);
function ankerHier() {
  localStorage.setItem(SPEICHER_RADIUS, String(radius.value));
  ankerForm.value = false;
  void tun(() => ankerSetzen(radius.value));
}
function radiusAendern() {
  const s = stand.value;
  localStorage.setItem(SPEICHER_RADIUS, String(radius.value));
  ankerForm.value = false;
  void tun(() => ankerSetzen(radius.value, s?.ankerBreite, s?.ankerLaenge));
}
const aufheben = () => tun(ankerAufheben);
const stumm = () => tun(alarmAus);
const m = (x?: number) => (x == null ? '–' : `${Math.round(x)} m`);
</script>

<template>
  <p v-if="!inApp" class="small muted wache-hinweis">📡 Strecke aufzeichnen und ⚓ Ankerwache gibt es in der Android-App (Hilfe → „App auf dem Handy“).</p>
  <div v-else class="wache">
    <div v-if="stand?.alarm" class="alert error row" style="justify-content: space-between">
      <strong>⚓ Anker slippt! {{ m(stand.abstand) }} vom Ankerplatz</strong>
      <button type="button" class="btn small" @click="stumm">Alarm aus</button>
    </div>

    <div class="row zeile">
      <template v-if="zeichnetAuf()">
        <span>📡 <strong>Strecke wird aufgezeichnet</strong>
          <span class="small muted">
            <template v-if="stand?.wartend"> · {{ stand.wartend }} Punkte warten<template v-if="stand.fehler"> ({{ stand.fehler }})</template></template>
            <template v-if="stand?.gesendet"> · gesendet {{ fmtZeitstempel(stand.gesendet) }}</template>
          </span></span>
        <span class="spacer"></span>
        <button type="button" class="btn small secondary" :disabled="laeuft" @click="beenden">Aufzeichnung beenden</button>
      </template>
      <template v-else>
        <span class="small muted">📡 Strecke dieses Bootes aufzeichnen – auch mit gesperrtem Handy; endet beim Aussteigen.</span>
        <span class="spacer"></span>
        <button type="button" class="btn small" :disabled="laeuft" @click="starten">Aufzeichnen</button>
      </template>
    </div>

    <div class="row zeile">
      <template v-if="stand?.anker">
        <span>⚓ <strong>Ankerwache {{ m(stand.radius) }}</strong>
          <span class="small muted">
            <template v-if="stand.ankerBreite == null"> · warte auf genaue Position …</template>
            <template v-else> · Abstand {{ m(stand.abstand) }}<template v-if="stand.genauigkeit != null"> (±{{ Math.round(stand.genauigkeit) }} m)</template></template>
          </span></span>
        <span class="spacer"></span>
        <button type="button" class="link small" @click="radius = stand.radius; ankerForm = !ankerForm">Radius</button>
        <button type="button" class="btn small secondary" :disabled="laeuft" @click="aufheben">Ankerwache aus</button>
      </template>
      <template v-else>
        <span class="small muted">⚓ Ankerwache: Alarm, wenn das Boot den Kreis um den Ankerplatz verlässt.</span>
        <span class="spacer"></span>
        <button type="button" class="btn small" :disabled="laeuft" @click="ankerForm = !ankerForm">Ankerwache</button>
      </template>
    </div>
    <form v-if="ankerForm" class="row small einschub" style="gap: .5rem" @submit.prevent="stand?.anker ? radiusAendern() : ankerHier()">
      <label for="bw-radius" style="margin: 0">Radius</label>
      <input id="bw-radius" v-model.number="radius" type="number" min="10" max="500" step="5" style="width: 5.5rem" /> m
      <button class="btn small" type="submit" :disabled="laeuft || !(radius >= 10)">{{ stand?.anker ? 'Übernehmen' : 'Anker hier setzen' }}</button>
      <span class="muted" style="flex-basis: 100%">Ankerplatz = aktuelle Position. Radius etwa Kettenlänge plus Bootslänge; bei schlechtem GPS lieber etwas größer.</span>
    </form>
    <div v-if="fehler" class="alert error small">{{ fehler }}</div>
  </div>
</template>

<style scoped>
.wache { border-top: 1px solid var(--line); margin-top: .6rem; padding-top: .5rem; }
.zeile { gap: .5rem; align-items: center; margin: .25rem 0; }
.einschub { margin: .3rem 0 .4rem; }
.wache-hinweis { margin: .5rem 0 0; }
</style>
