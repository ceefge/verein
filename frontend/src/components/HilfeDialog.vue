<script setup lang="ts">
import { hilfeAbschnitt } from '@/hilfe/inhalt';

/** [?]-Hilfe zu einem Menüpunkt; Link zur gesamten Hilfe mit Suche. */
const props = defineProps<{ seite: string }>();
const emit = defineEmits<{ schliessen: [] }>();
const abschnitt = hilfeAbschnitt(props.seite);
</script>

<template>
  <Teleport to="body">
    <div class="dlg-hinten" @click.self="emit('schliessen')" @keydown.esc="emit('schliessen')">
      <div class="card dlg" role="dialog" aria-modal="true" aria-labelledby="h-titel" tabindex="-1">
        <div class="row" style="align-items: flex-start">
          <h2 id="h-titel" style="margin: 0; flex: 1">Hilfe: {{ abschnitt?.titel ?? 'Seite' }}</h2>
          <button type="button" class="btn secondary small" aria-label="Schließen" title="Schließen (Esc)" @click="emit('schliessen')">✕</button>
        </div>
        <template v-if="abschnitt">
          <section v-for="a in abschnitt.artikel" :key="a.id">
            <h3>{{ a.titel }}</h3>
            <p v-for="(t, i) in a.text" :key="i" style="margin: .4rem 0">{{ t }}</p>
          </section>
        </template>
        <p v-else class="muted">Zu dieser Seite gibt es noch keine Hilfe.</p>
        <div class="row" style="margin-top: 1rem">
          <RouterLink :to="`/hilfe#${seite}`" class="btn secondary small" @click="emit('schliessen')">Gesamte Hilfe durchsuchen</RouterLink>
        </div>
      </div>
    </div>
  </Teleport>
</template>

<style scoped>
.dlg-hinten { position: fixed; inset: 0; z-index: 1000; display: flex; align-items: center; justify-content: center; padding: 16px; background: rgba(0, 0, 0, .45); }
.dlg { width: min(680px, 100%); max-height: calc(100vh - 32px); overflow-y: auto; text-align: left; font-size: 1rem; font-weight: normal; }
.dlg h3 { margin: 1rem 0 .2rem; }
</style>
