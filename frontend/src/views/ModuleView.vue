<script setup lang="ts">
import { ref } from 'vue';
import { api } from '@/api/client';
import { useAuthStore } from '@/stores/auth';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';

const auth = useAuthStore();
const fehler = ref('');

async function schalten(key: string, aktiv: boolean) {
  fehler.value = '';
  try {
    await api.modulSchalten(key, aktiv);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
  await auth.ladeModule();
}
</script>

<template>
  <div class="container medium">
    <h1>Module<SeitenKnoepfe /></h1>
    <p class="muted">Abgeschaltete Module verschwinden aus dem Menü und ihre Schnittstellen antworten nicht mehr. Daten bleiben erhalten.</p>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div class="card">
      <ul class="liste">
        <li v-for="m in auth.module" :key="m.key" class="row">
          <div>
            <strong>{{ m.name }}</strong> <code class="small muted">{{ m.key }}</code>
            <div v-if="m.dependsOn.length" class="small muted">benötigt: {{ m.dependsOn.join(', ') }}</div>
          </div>
          <span class="spacer"></span>
          <span v-if="m.alwaysOn" class="tag">immer aktiv</span>
          <label v-else class="check">
            <input type="checkbox" :checked="m.aktiv" @change="schalten(m.key, ($event.target as HTMLInputElement).checked)" />
            aktiv
          </label>
        </li>
      </ul>
    </div>
  </div>
</template>
