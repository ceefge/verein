<script setup lang="ts">
import { ref, watch } from 'vue';
import BootHistorieDialog from '@/components/BootHistorieDialog.vue';

/** [K] eines Bootes: öffnet Historie und Kommentare; die Zahl = Anzahl Kommentare (freie Einträge). */
const props = defineProps<{ bootId: string; name: string; anzahl: number }>();
const emit = defineEmits<{ anzahl: [n: number] }>();
const offen = ref(false);
const n = ref(props.anzahl);
watch(() => props.anzahl, (x) => (n.value = x));
</script>

<template>
  <span class="boot-k">
    <button type="button" class="sk" :class="{ voll: n > 0 }" :title="n ? `Historie & Kommentare (${n})` : 'Historie & Kommentare'"
      :aria-label="`Historie und Kommentare zu ${name}`" @click.stop="offen = true">K<span v-if="n" class="sk-n">{{ n }}</span></button>
    <BootHistorieDialog v-if="offen" :boot-id="bootId" :titel="name" @schliessen="offen = false" @anzahl="(x) => { n = x; emit('anzahl', x); }" />
  </span>
</template>

<style scoped>
.boot-k { display: inline-flex; vertical-align: middle; }
.sk {
  display: inline-flex; align-items: center; gap: .15rem; min-width: 1.7rem; height: 1.7rem; padding: 0 .35rem;
  border: 1.5px solid var(--navy); border-radius: 6px; background: var(--card, #fff); color: var(--navy);
  font: 700 .8rem/1 inherit; cursor: pointer; justify-content: center;
}
.sk:hover, .sk:focus-visible { background: var(--sky); }
.sk.voll { background: var(--navy); color: #fff; }
.sk-n { font-size: .7rem; font-weight: 600; }
</style>
