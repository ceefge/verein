<script setup lang="ts">
import { computed, onMounted } from 'vue';
import { portraitsLaden, portraitUrl } from '@/portraits';

/** Rundes Portrait (falls freigegeben), sonst Initialen. */
const props = withDefaults(defineProps<{ name: string; kontoId?: string | null; mitgliedId?: string | null; groesse?: number }>(), {
  kontoId: null, mitgliedId: null, groesse: 28,
});
onMounted(() => void portraitsLaden());
const url = computed(() => portraitUrl({ kontoId: props.kontoId, mitgliedId: props.mitgliedId }));
const initialen = computed(() => props.name.split(/[\s,]+/).filter(Boolean).map((t) => t[0]).slice(0, 2).join('').toUpperCase());
</script>

<template>
  <span class="portrait" :style="{ width: `${groesse}px`, height: `${groesse}px`, fontSize: `${groesse * 0.4}px` }" aria-hidden="true">
    <img v-if="url" :src="url" alt="" />
    <template v-else>{{ initialen }}</template>
  </span>
</template>

<style scoped>
.portrait { display: inline-flex; align-items: center; justify-content: center; flex: none; border-radius: 50%; overflow: hidden;
  background: #dfe6ee; color: var(--navy); font-weight: 600; vertical-align: middle; }
.portrait img { width: 100%; height: 100%; object-fit: cover; }
</style>
