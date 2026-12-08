<script setup lang="ts">
import { computed } from 'vue';
import { vorschauUrl } from '@/portraits';

/** Kleines Vorschaubild (Hauptbild) eines Bootes, sonst ein neutrales Platzhalterfeld. */
const props = withDefaults(defineProps<{ bildId: string | null; groesse?: number }>(), { groesse: 44 });
const url = computed(() => vorschauUrl(props.bildId));
</script>

<template>
  <span class="bootbild" :style="{ width: `${groesse}px`, height: `${groesse}px` }" aria-hidden="true">
    <img v-if="url" :src="url" alt="" />
    <span v-else>⛵</span>
  </span>
</template>

<style scoped>
.bootbild { display: inline-flex; align-items: center; justify-content: center; flex: none; border-radius: 6px; overflow: hidden;
  background: #e6edf4; color: #9aabbd; font-size: 1.1rem; vertical-align: middle; }
.bootbild img { width: 100%; height: 100%; object-fit: cover; }
</style>
