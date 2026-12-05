<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import { api, herunterladen } from '@/api/client';
import type { MeineRechnung, Soll } from '@/api/types';
import MitgliedAbrechnen from '@/components/MitgliedAbrechnen.vue';
import { useAuthStore } from '@/stores/auth';
import { fmtEuro, fmtTag, QUELLE_TEXT, STATUS_KLASSE, STATUS_TEXT } from '@/format';

/** Forderungen und Zahlungen eines Mitglieds, je Jahr gruppiert. */
const props = defineProps<{ mitgliedId: string | 'ich'; mitgliedsnummer?: number }>();
const auth = useAuthStore();
const liste = ref<Soll[]>([]);
const rechnungen = ref<MeineRechnung[]>([]);
const fehler = ref('');

const jahre = computed(() => {
  const m = new Map<number, Soll[]>();
  for (const s of liste.value) m.set(s.jahr, [...(m.get(s.jahr) ?? []), s]);
  return [...m.entries()].map(([jahr, posten]) => ({
    jahr,
    posten,
    soll: posten.filter((p) => p.status !== 'Storniert').reduce((a, p) => a + p.betrag, 0),
    bezahlt: posten.reduce((a, p) => a + p.bezahlt, 0),
  }));
});
const offen = computed(() => liste.value.filter((s) => s.status !== 'Storniert').reduce((a, s) => a + s.betrag - s.bezahlt, 0));

const echteId = computed(() => (props.mitgliedId === 'ich' ? auth.konto?.mitgliedId ?? '' : props.mitgliedId));

async function laden() {
  fehler.value = '';
  try {
    liste.value = await api.beitraegeMitglied(props.mitgliedId);
    const id = props.mitgliedId === 'ich' ? auth.konto?.mitgliedId : props.mitgliedId;
    rechnungen.value = id ? await api.rechnungenMitglied(id).catch(() => []) : [];
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

watch(() => props.mitgliedId, laden, { immediate: true });

async function pdf(r: MeineRechnung) {
  try {
    herunterladen(await api.rechnungPdf(r.id), `Rechnung-${r.nummer}.pdf`);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}
</script>

<template>
  <div>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div class="kennzahlen">
      <div class="kennzahl"><div class="wert" :class="offen > 0 ? 'bad' : 'ok'">{{ fmtEuro(offen) }}</div><div class="name">offen gesamt</div></div>
    </div>
    <MitgliedAbrechnen v-if="auth.hat('beitraege.bearbeiten') && echteId" :mitglied-id="echteId" :mitgliedsnummer="mitgliedsnummer" @geaendert="laden" />
    <div v-if="rechnungen.length" class="card" style="margin-bottom: 1rem">
      <h3 style="margin-top: 0">Rechnungen</h3>
      <div class="row" v-for="r in rechnungen" :key="r.id" style="margin-bottom: .3rem">
        <span>{{ r.art === 'Liegeplatz' ? 'Liegeplatzrechnung' : 'Beitragsrechnung' }} {{ r.jahr }} · Nr. {{ r.nummer }} · {{ fmtTag(r.datum) }} · {{ fmtEuro(r.betrag) }} <span class="small muted">({{ r.versandweg === 'Post' ? 'per Post' : 'per E-Mail' }})</span></span>
        <button class="btn secondary small" type="button" @click="pdf(r)">PDF</button>
      </div>
    </div>
    <p v-if="liste.length === 0" class="muted">Keine Forderungen.</p>
    <div v-for="j in jahre" :key="j.jahr" style="margin-bottom: 1rem">
      <h3 style="margin: .5rem 0">{{ j.jahr }} <span class="small muted">· {{ fmtEuro(j.bezahlt) }} von {{ fmtEuro(j.soll) }} bezahlt</span></h3>
      <div class="table-wrap">
        <table>
          <thead><tr><th>Zweck</th><th>fällig</th><th class="zahl">Betrag</th><th class="zahl">bezahlt</th><th>Status</th><th>Zahlungen</th></tr></thead>
          <tbody>
            <tr v-for="s in j.posten" :key="s.id" :style="s.status === 'Storniert' ? 'text-decoration: line-through; opacity: .6' : ''">
              <td>{{ s.zweck }}</td>
              <td>{{ fmtTag(s.faellig) }}</td>
              <td class="zahl">{{ fmtEuro(s.betrag) }}</td>
              <td class="zahl">{{ fmtEuro(s.bezahlt) }}</td>
              <td><span class="tag" :class="STATUS_KLASSE[s.status]">{{ STATUS_TEXT[s.status] }}</span></td>
              <td class="small">
                <div v-for="z in s.zahlungen" :key="z.id">{{ fmtTag(z.datum) }} · {{ fmtEuro(z.betrag) }} · {{ QUELLE_TEXT[z.quelle] }}</div>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>
  </div>
</template>
