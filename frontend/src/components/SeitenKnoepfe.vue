<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import { useRoute } from 'vue-router';
import KommentarDialog from '@/components/KommentarDialog.vue';
import HilfeDialog from '@/components/HilfeDialog.vue';
import { hilfeAbschnitt } from '@/hilfe/inhalt';
import { anzahlAnfordern, kommentarAnzahl, seitenThema } from '@/kommentare';

/**
 * [K] Kommentare und [?] Hilfe zum aktuellen Menüpunkt (wie im OnlineTraining). Der Menüpunkt kommt aus `meta.seite`
 * der Route, kann aber per Prop überschrieben werden. Gehört in die Seitenüberschrift. „ohneK“: nur [?] (Seite hat ein eigenes [K]).
 */
const props = defineProps<{ seite?: string; ohneK?: boolean }>();
const route = useRoute();
const seite = computed(() => props.seite ?? (route.meta.seite as string | undefined) ?? '');
const titel = computed(() => hilfeAbschnitt(seite.value)?.titel ?? seite.value);
const thema = computed(() => seitenThema(seite.value));
const anzahl = computed(() => kommentarAnzahl[thema.value] ?? 0);
const kOffen = ref(false);
const hOffen = ref(false);
watch(thema, (t) => { if (seite.value && !props.ohneK) anzahlAnfordern(t); }, { immediate: true });
</script>

<template>
  <span v-if="seite" class="seiten-knoepfe">
    <button v-if="!ohneK" type="button" class="sk" :class="{ voll: anzahl > 0 }" :title="anzahl ? `Kommentare (${anzahl})` : 'Kommentare'"
      :aria-label="`Kommentare zu ${titel}`" @click.stop="kOffen = true">K<span v-if="anzahl" class="sk-n">{{ anzahl }}</span></button>
    <button type="button" class="sk" title="Hilfe zu diesem Menüpunkt" :aria-label="`Hilfe zu ${titel}`" @click.stop="hOffen = true">?</button>
    <KommentarDialog v-if="kOffen" :thema="thema" :titel="titel" @schliessen="kOffen = false" />
    <HilfeDialog v-if="hOffen" :seite="seite" @schliessen="hOffen = false" />
  </span>
</template>

<style scoped>
.seiten-knoepfe { display: inline-flex; gap: .3rem; margin-left: .5rem; vertical-align: middle; }
.sk {
  display: inline-flex; align-items: center; gap: .15rem; min-width: 1.7rem; height: 1.7rem; padding: 0 .35rem;
  border: 1.5px solid var(--navy); border-radius: 6px; background: var(--card, #fff); color: var(--navy);
  font: 700 .8rem/1 inherit; cursor: pointer; justify-content: center;
}
.sk:hover, .sk:focus-visible { background: var(--sky); }
.sk.voll { background: var(--navy); color: #fff; }
.sk-n { font-size: .7rem; font-weight: 600; }
</style>
