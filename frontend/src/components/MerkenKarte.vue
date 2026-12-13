<script setup lang="ts">
import { computed, ref } from 'vue';
import { useAuthStore } from '@/stores/auth';
import { geraet, installAngebot, installieren, merkenErledigt, merkenOffen } from '@/installieren';

/**
 * Einmal nach dem ersten eigenen Kennwort: Hinweis, wie man die Vereinsverwaltung als Lesezeichen bzw. auf dem
 * Startbildschirm ablegt. Browser erlauben kein Lesezeichen per Skript – daher je Gerät der passende Weg.
 */
const auth = useAuthStore();
const offen = ref(!!auth.konto && merkenOffen(auth.konto.id));
const art = geraet();
const angebot = computed(() => installAngebot.value !== null);

function schliessen() {
  if (auth.konto) merkenErledigt(auth.konto.id);
  offen.value = false;
}

async function hinzufuegen() {
  if (await installieren()) schliessen();
}
</script>

<template>
  <section v-if="offen" class="card merken" aria-label="Vereinsverwaltung merken">
    <button type="button" class="link schliessen" aria-label="Hinweis schließen" title="Nicht mehr anzeigen" @click="schliessen">✕</button>
    <h3 style="margin-top: 0">Vereinsverwaltung merken</h3>
    <p class="small" style="margin: .2rem 0 .5rem">Damit du sie beim nächsten Mal schnell wiederfindest:</p>
    <button v-if="angebot" type="button" class="btn small" @click="hinzufuegen">Zum Startbildschirm hinzufügen</button>
    <p v-if="art === 'ios'" class="small" style="margin: .4rem 0 0">In Safari unten auf das <strong>Teilen-Symbol</strong> (Quadrat mit Pfeil) tippen
      → <strong>„Zum Home-Bildschirm“</strong>.</p>
    <p v-else-if="art === 'android'" class="small" style="margin: .4rem 0 0">
      <template v-if="!angebot">Im Browser-Menü (⋮) <strong>„Zum Startbildschirm hinzufügen“</strong> bzw. „App installieren“ wählen.</template>
      <template v-else>Alternativ im Browser-Menü (⋮) als Lesezeichen speichern.</template></p>
    <p v-else class="small" style="margin: .4rem 0 0">Mit <kbd>{{ art === 'mac' ? '⌘' : 'Strg' }}</kbd>+<kbd>D</kbd> als Lesezeichen speichern.</p>
    <button type="button" class="link small" style="margin-top: .4rem" @click="schliessen">Erledigt – nicht mehr anzeigen</button>
  </section>
</template>

<style scoped>
.merken { position: relative; border-left: 4px solid var(--navy); }
.schliessen { position: absolute; top: .5rem; right: .7rem; font-size: 1rem; }
kbd { border: 1px solid #bbb; border-radius: 4px; padding: 0 .3rem; font-size: .85em; background: #f6f6f6; }
</style>
