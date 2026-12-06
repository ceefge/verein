<script setup lang="ts">
import { computed, ref } from 'vue';
import { api } from '@/api/client';
import type { Beleg, Herkunft, SollStatus } from '@/api/types';
import { heuteIso, MAHNSTUFE } from '@/format';

/**
 * Rechnung und Mahnung zu einer Forderung: Stand anzeigen, Rechnung bzw. Mahnung einzeln erzeugen und zur Prüfung
 * öffnen (geprüft und versendet wird in der Prüfansicht unter Beiträge → Rechnungen bzw. Mahnungen).
 */
const props = defineProps<{ soll: { id: string; status: SollStatus; faellig: string; herkunft: Herkunft; beleg: Beleg | null }; kompakt?: boolean }>();
const emit = defineEmits<{ geaendert: [text: string] }>();
const fehler = ref('');
const laeuft = ref(false);

const b = computed(() => props.soll.beleg);
const offen = computed(() => props.soll.status === 'Offen' || props.soll.status === 'Teilbezahlt');
const faellig = computed(() => b.value?.rechnungFaellig ?? props.soll.faellig);
// Gemahnt wird, was überfällig ist und nicht in einem unversendeten Rechnungsentwurf steckt (wie im Mahnlauf).
const mahnbar = computed(() => offen.value && props.soll.herkunft !== 'Mahngebuehr' && !b.value?.mahnungOffenId && (!b.value?.rechnungId || b.value.rechnungStatus === 'Versendet')
  && (b.value?.mahnstufe ? !!b.value.mahnfrist && b.value.mahnfrist < heuteIso() && b.value.mahnstufe < 3 : faellig.value < heuteIso()));
const rechenbar = computed(() => offen.value && props.soll.herkunft !== 'Mahngebuehr' && !b.value?.rechnungId);
const rechnungLink = computed(() => b.value?.rechnungId
  ? { path: '/beitraege/rechnungen', query: { id: b.value.rechnungId, art: ['Liegeplatz', 'Winterlager'].includes(props.soll.herkunft) ? 'Liegeplatz' : undefined } }
  : null);

async function rechnung() {
  laeuft.value = true;
  fehler.value = '';
  try {
    const r = await api.rechnungFuer({ sollIds: [props.soll.id] });
    emit('geaendert', r.neu ? 'Rechnungsentwurf erzeugt – bitte prüfen und versenden.' : 'Forderung in den vorhandenen Rechnungsentwurf aufgenommen – bitte erneut prüfen.');
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

async function mahnung() {
  laeuft.value = true;
  fehler.value = '';
  try {
    const r = await api.mahnErzeugen({ sollIds: [props.soll.id] });
    emit('geaendert', `${MAHNSTUFE[r.stufe]} als Vorschlag erzeugt – bitte prüfen und versenden.`);
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}
</script>

<template>
  <span class="beleg">
    <template v-if="b?.rechnungId">
      <RouterLink :to="rechnungLink!" class="small" @click.stop>
        {{ b.rechnungStatus === 'Versendet' ? `Rechnung ${b.rechnungNummer}` : b.rechnungStatus === 'Geprueft' ? 'Rechnung geprüft' : 'Rechnungsentwurf' }}
      </RouterLink>
    </template>
    <span v-if="b?.mahnstufe" class="tag" :class="b.mahnstufe >= 2 ? 'bad' : 'warn'" :title="b.mahnfrist ? `Frist ${b.mahnfrist}` : ''">{{ MAHNSTUFE[b.mahnstufe] }}</span>
    <RouterLink v-if="b?.mahnungOffenId" :to="{ path: '/beitraege/mahnungen', query: { id: b.mahnungOffenId } }" class="tag warn" @click.stop>
      Mahnung {{ b.mahnungOffenStatus === 'Geprueft' ? 'geprüft' : 'Vorschlag' }} →
    </RouterLink>
    <template v-if="!kompakt">
      <button v-if="rechenbar" class="btn secondary small" type="button" :disabled="laeuft" @click.stop="rechnung">Rechnung erzeugen</button>
      <button v-if="mahnbar" class="btn secondary small" type="button" :disabled="laeuft" @click.stop="mahnung">Mahnung erzeugen</button>
    </template>
    <span v-if="fehler" class="small" style="color: var(--bad)">{{ fehler }}</span>
  </span>
</template>

<style scoped>
.beleg { display: inline-flex; gap: .35rem; align-items: center; flex-wrap: wrap; }
</style>
