<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import { api } from '@/api/client';
import type { Rechtstext, RechtstextArt } from '@/api/types';
import { markdownZuHtml } from '@/markdown';
import { fmtDatum } from '@/format';

/** Impressum, Datenschutzerklärung bzw. Nutzungsbedingungen – öffentlich, auch ohne Anmeldung (docs/PROTOKOLL.md 7.1). */
const props = defineProps<{ art: RechtstextArt }>();
const text = ref<Rechtstext | null>(null);
const fehler = ref('');

watch(() => props.art, async (art) => {
  text.value = null;
  fehler.value = '';
  try {
    text.value = await api.rechtstext(art);
    document.title = `${text.value.titel} – Vereinsverwaltung`;
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}, { immediate: true });

const html = computed(() => (text.value ? markdownZuHtml(text.value.text) : ''));
</script>

<template>
  <div class="container medium">
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <p v-else-if="!text" class="muted">Lade …</p>
    <article v-else class="card rechtstext">
      <!-- eslint-disable-next-line vue/no-v-html -- markdownZuHtml maskiert jedes HTML -->
      <div v-html="html"></div>
      <p v-if="text.stand" class="small muted">Stand: {{ fmtDatum(text.stand) }}</p>
    </article>
    <p class="small">
      <template v-for="z in ([['impressum', 'Impressum'], ['datenschutz', 'Datenschutzerklärung'], ['nutzungsbedingungen', 'Nutzungsbedingungen']] as const).filter((x) => x[0] !== art)" :key="z[0]">
        <RouterLink :to="`/${z[0]}`">{{ z[1] }}</RouterLink> ·
      </template>
      <RouterLink to="/">Zur Vereinsverwaltung</RouterLink>
    </p>
  </div>
</template>

<style scoped>
.rechtstext :deep(h2) { margin-top: 0; }
.rechtstext :deep(h3) { margin: 1.2rem 0 .4rem; font-size: 1.1rem; }
.rechtstext :deep(ul), .rechtstext :deep(ol) { padding-left: 1.3rem; }
.rechtstext :deep(li) { margin: .2rem 0; }
</style>
