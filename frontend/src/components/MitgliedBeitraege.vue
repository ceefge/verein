<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import { api } from '@/api/client';
import type { Soll } from '@/api/types';
import { fmtEuro, fmtTag, QUELLE_TEXT, STATUS_KLASSE, STATUS_TEXT } from '@/format';

/** Forderungen und Zahlungen eines Mitglieds, je Jahr gruppiert. */
const props = defineProps<{ mitgliedId: string | 'ich' }>();
const liste = ref<Soll[]>([]);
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

watch(() => props.mitgliedId, async () => {
  fehler.value = '';
  try {
    liste.value = await api.beitraegeMitglied(props.mitgliedId);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}, { immediate: true });
</script>

<template>
  <div>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div class="kennzahlen">
      <div class="kennzahl"><div class="wert" :class="offen > 0 ? 'bad' : 'ok'">{{ fmtEuro(offen) }}</div><div class="name">offen gesamt</div></div>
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
