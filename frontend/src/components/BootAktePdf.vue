<script setup lang="ts">
import { reactive, ref } from 'vue';
import { api, herunterladen } from '@/api/client';

/** Bootsakte als PDF mit wählbaren Teilen; „Haftpflicht“ nur für Eigner und Prüfer (sonst lässt die API sie weg). */
const props = defineProps<{ bootId: string; name: string }>();
const offen = ref(false);
const laeuft = ref(false);
const fehler = ref('');
const haftpflichtSichtbar = ref(false);
const teile = reactive({ stammdaten: true, beschreibung: true, historie: true, bilder: true, haftpflicht: true });

async function oeffnen() {
  offen.value = !offen.value;
  if (offen.value) haftpflichtSichtbar.value = await api.bootHaftpflicht(props.bootId).then(() => true, () => false);
}

async function erstellen() {
  fehler.value = '';
  laeuft.value = true;
  try {
    const liste = Object.entries(teile).filter(([k, an]) => an && (k !== 'haftpflicht' || haftpflichtSichtbar.value)).map(([k]) => k);
    herunterladen(await api.bootAktePdf(props.bootId, liste), `Bootsakte ${props.name}.pdf`);
    offen.value = false;
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}
</script>

<template>
  <span class="akte">
    <button type="button" class="btn small secondary" :aria-expanded="offen" @click="oeffnen">PDF</button>
    <div v-if="offen" class="card akte-panel">
      <strong>Bootsakte als PDF</strong>
      <label class="check"><input v-model="teile.stammdaten" type="checkbox" /> Stammdaten</label>
      <label class="check"><input v-model="teile.beschreibung" type="checkbox" /> Beschreibung und Anhänge (Liste)</label>
      <label class="check"><input v-model="teile.historie" type="checkbox" /> Historie</label>
      <label class="check"><input v-model="teile.bilder" type="checkbox" /> Bilder</label>
      <label v-if="haftpflichtSichtbar" class="check"><input v-model="teile.haftpflicht" type="checkbox" /> Haftpflicht mit aktueller Police</label>
      <div v-if="fehler" class="alert error">{{ fehler }}</div>
      <div class="row" style="margin-top: .4rem">
        <button type="button" class="btn small" :disabled="laeuft || !Object.values(teile).some(Boolean)" @click="erstellen">
          {{ laeuft ? 'Wird erstellt …' : 'PDF erstellen' }}</button>
        <button type="button" class="btn secondary small" @click="offen = false">Abbrechen</button>
      </div>
    </div>
  </span>
</template>

<style scoped>
.akte { position: relative; display: inline-block; }
.akte-panel { position: absolute; right: 0; top: calc(100% + .3rem); z-index: 20; width: 16rem; margin: 0; text-align: left; }
.akte-panel .check { display: block; margin: .3rem 0; }
</style>
