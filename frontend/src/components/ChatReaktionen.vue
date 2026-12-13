<script setup lang="ts">
import { ref } from 'vue';
import { api } from '@/api/client';
import type { Nachricht } from '@/api/types';
import { useAuthStore } from '@/stores/auth';

/** Reaktionen unter einer Chatnachricht: Symbole mit Anzahl (eigene hervorgehoben, Tippen schaltet um) und Auswahl weiterer Symbole. */
const props = defineProps<{ nachricht: Nachricht; aktiv: boolean }>();

/** Wie im Backend (NachrichtReaktion.Symbole). */
const SYMBOLE = ['👍', '❤️', '😂', '😮', '😢', '👏', '⛵', '⚓'];

const auth = useAuthStore();
const auswahl = ref(false);
const fehler = ref('');

function meine(kontoIds: string[]) {
  return !!auth.konto && kontoIds.includes(auth.konto.id);
}

async function umschalten(symbol: string) {
  auswahl.value = false;
  fehler.value = '';
  try {
    props.nachricht.reaktionen = await api.reagieren(props.nachricht.id, symbol);
  } catch (e) {
    fehler.value = e instanceof Error ? e.message : 'Reaktion fehlgeschlagen.';
  }
}
</script>

<template>
  <div v-if="nachricht.reaktionen?.length || aktiv" class="reaktionen small">
    <button v-for="r in nachricht.reaktionen ?? []" :key="r.symbol" type="button" class="reaktion" :class="{ meine: meine(r.kontoIds) }"
      :title="r.namen.join(', ')" :disabled="!aktiv" @click="umschalten(r.symbol)">{{ r.symbol }} {{ r.kontoIds.length }}</button>
    <span v-if="aktiv" class="wahl">
      <button type="button" class="reaktion plus" title="Reagieren" aria-label="Reagieren" @click="auswahl = !auswahl">☺+</button>
      <span v-if="auswahl" class="symbole" role="menu">
        <button v-for="s in SYMBOLE" :key="s" type="button" role="menuitem" @click="umschalten(s)">{{ s }}</button>
      </span>
    </span>
    <span v-if="fehler" class="bad">{{ fehler }}</span>
  </div>
</template>

<style scoped>
.reaktionen { display: flex; flex-wrap: wrap; gap: .25rem; align-items: center; margin-top: .3rem; }
.reaktion { border: 1px solid var(--line); background: #fff; border-radius: 999px; padding: 0 .45rem; line-height: 1.6; cursor: pointer; font-size: .85rem; }
.reaktion.meine { border-color: var(--navy, #1f3a5f); background: #e6eef8; font-weight: 600; }
.reaktion:disabled { cursor: default; }
.reaktion.plus { opacity: .55; }
.nachricht:not(:hover) .reaktion.plus:not(:focus) { opacity: .35; }
.wahl { position: relative; }
.symbole { position: absolute; bottom: 1.9rem; left: 0; z-index: 5; display: flex; gap: .1rem; background: #fff; border: 1px solid var(--line);
  border-radius: 999px; padding: .15rem .3rem; box-shadow: 0 2px 8px rgba(0, 0, 0, .15); }
.symbole button { border: 0; background: none; font-size: 1.25rem; cursor: pointer; padding: .1rem .2rem; border-radius: 6px; }
.symbole button:hover { background: var(--sky); transform: scale(1.15); }
</style>
