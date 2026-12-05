<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import { api } from '@/api/client';
import type { Abrechnung, AbrechnungFilter, Anlage, LaufErgebnis } from '@/api/types';
import { fmtEuro, HERKUNFT_TEXT } from '@/format';
import { useAuthStore } from '@/stores/auth';

/**
 * Einzelabrechnung für ein Mitglied: Mitgliedsbeitrag (inkl. Zusatzbeträge) und Liegeplatz/Winterlager je Boot.
 * Legt Forderungen an und erzeugt gleich den Rechnungsentwurf; geprüft und versendet wird wie gewohnt unter Beiträge.
 */
const props = defineProps<{ mitgliedId: string; mitgliedsnummer?: number }>();
const emit = defineEmits<{ geaendert: [] }>();
const auth = useAuthStore();
const hafen = computed(() => auth.modulAktiv('hafen'));
const jetzt = new Date().getFullYear();
const jahr = ref(new Date().getMonth() >= 9 ? jetzt + 1 : jetzt);
const beitrag = ref<LaufErgebnis | null>(null);
const plaetze = ref<Record<Anlage, Abrechnung | null>>({ Hafen: null, Winterlager: null });
const fehler = ref('');
const meldung = ref<{ text: string; art: 'Beitrag' | 'Liegeplatz' } | null>(null);
const laeuft = ref(false);

const offeneZeilen = computed(() => (['Hafen', 'Winterlager'] as Anlage[])
  .flatMap((a) => (plaetze.value[a]?.zeilen ?? []).map((z) => ({ ...z, anlage: a }))));

async function laden() {
  fehler.value = '';
  try {
    const [b, h, w] = await Promise.all([
      api.beitragEinzel(jahr.value, props.mitgliedId, false),
      hafen.value ? api.hafenAbrechnung(jahr.value, 'Hafen', { mitgliedId: props.mitgliedId }) : null,
      hafen.value ? api.hafenAbrechnung(jahr.value, 'Winterlager', { mitgliedId: props.mitgliedId }) : null,
    ]);
    beitrag.value = b.lauf;
    plaetze.value = { Hafen: h, Winterlager: w };
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

watch(() => [props.mitgliedId, jahr.value], () => { meldung.value = null; void laden(); }, { immediate: true });

async function beitragAbrechnen() {
  laeuft.value = true;
  fehler.value = '';
  try {
    const r = await api.beitragEinzel(jahr.value, props.mitgliedId, true);
    meldung.value = { art: 'Beitrag', text: `${r.lauf.anzahl} Forderung(en) über ${fmtEuro(r.lauf.betrag)} angelegt, Rechnungsentwurf ${r.entwuerfe?.neu ? 'erzeugt' : 'ergänzt'}.` };
    emit('geaendert');
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

async function platzAbrechnen(anlage: Anlage, filter: AbrechnungFilter, text: string) {
  laeuft.value = true;
  fehler.value = '';
  try {
    const r = await api.hafenAbrechnen(jahr.value, anlage, { mitgliedId: props.mitgliedId, ...filter });
    meldung.value = { art: 'Liegeplatz', text: `${text}: ${r.forderungen} Forderung(en) angelegt, Liegeplatzrechnung als Entwurf bereit.` };
    emit('geaendert');
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}
</script>

<template>
  <div class="card" style="margin-bottom: 1rem">
    <div class="row" style="justify-content: space-between">
      <h3 style="margin: 0">Einzeln abrechnen</h3>
      <select v-model.number="jahr" style="width: auto" aria-label="Jahr">
        <option v-for="j in [jetzt + 1, jetzt, jetzt - 1]" :key="j" :value="j">{{ j }}</option>
      </select>
    </div>
    <p class="small muted">Legt die Forderungen nur für dieses Mitglied an und erzeugt den Rechnungsentwurf. Bereits Berechnetes wird nicht doppelt berechnet.</p>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">
      {{ meldung.text }}
      <RouterLink :to="{ path: '/beitraege/rechnungen', query: { art: meldung.art, jahr, suche: mitgliedsnummer } }">Rechnung prüfen &amp; versenden →</RouterLink>
    </div>

    <div class="table-wrap">
      <table>
        <tbody>
          <tr>
            <td><strong>Mitgliedsbeitrag {{ jahr }}</strong>
              <div v-if="beitrag?.anzahl" class="small muted">
                {{ beitrag.jeHerkunft.map((h) => `${HERKUNFT_TEXT[h.herkunft]} ${fmtEuro(h.betrag)}`).join(' · ') }}
              </div>
            </td>
            <td class="zahl">{{ beitrag?.anzahl ? fmtEuro(beitrag.betrag) : '' }}</td>
            <td class="zahl" style="width: 11rem">
              <button v-if="beitrag?.anzahl" type="button" class="btn small" :disabled="laeuft" @click="beitragAbrechnen">Beitrag abrechnen</button>
              <span v-else class="tag ok">{{ beitrag && beitrag.uebersprungen ? 'bereits berechnet' : 'nichts zu berechnen' }}</span>
            </td>
          </tr>
          <tr v-for="z in offeneZeilen" :key="z.belegungId">
            <td><strong>{{ z.anlage === 'Hafen' ? 'Liegeplatz' : 'Winterlager' }} {{ z.bereich }} {{ z.platz }}</strong> – „{{ z.boot }}“
              <div class="small muted">{{ z.laenge.toLocaleString('de-DE') }} m · {{ z.stufe }}</div></td>
            <td class="zahl">{{ fmtEuro(z.berechnet?.betrag ?? z.betrag) }}</td>
            <td class="zahl">
              <button v-if="!z.berechnet" type="button" class="btn small" :disabled="laeuft"
                @click="platzAbrechnen(z.anlage, { belegungId: z.belegungId }, `„${z.boot}“`)">Boot abrechnen</button>
              <span v-else class="tag ok">{{ z.berechnet.rechnungStatus === 'Versendet' ? `Rechnung ${z.berechnet.rechnung}` : 'berechnet' }}</span>
            </td>
          </tr>
          <tr v-if="hafen && offeneZeilen.length === 0"><td colspan="3" class="small muted">Keine Saisonbelegung (Liegeplatz/Winterlager) für {{ jahr }}.</td></tr>
        </tbody>
      </table>
    </div>
  </div>
</template>
