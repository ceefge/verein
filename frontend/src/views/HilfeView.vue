<script setup lang="ts">
import { computed, nextTick, onMounted, ref } from 'vue';
import { useRoute } from 'vue-router';
import { hilfe } from '@/hilfe/inhalt';
import { hilfeSuchen, markieren } from '@/hilfe/suche';
import HandyQr from '@/components/HandyQr.vue';
import AndroidApp from '@/components/AndroidApp.vue';

/** Gesamte Onlinehilfe mit Suche; Abschnitte je Menüpunkt (Anker = Seitenschlüssel). */
const route = useRoute();
const suche = ref('');
const treffer = computed(() => hilfeSuchen(hilfe, suche.value));
const anzahl = computed(() => treffer.value.reduce((n, s) => n + s.artikel.length, 0));
const sucht = computed(() => suche.value.trim().length >= 2);

onMounted(async () => {
  await nextTick();
  if (route.hash) document.getElementById(route.hash.slice(1))?.scrollIntoView();
});
</script>

<template>
  <div class="container medium">
    <div class="row" style="align-items: baseline; gap: .5rem">
      <h1 style="flex: 1">Hilfe</h1>
      <RouterLink to="/aenderungen" class="btn secondary small" title="Was wann neu in die Vereinsverwaltung kam">Änderungshistorie</RouterLink>
      <RouterLink to="/kommentare" class="btn secondary small">Alle Kommentare</RouterLink>
    </div>
    <HandyQr />
    <AndroidApp />
    <p class="muted">Antworten zu jedem Menüpunkt. Auf jeder Seite öffnet [?] neben der Überschrift die passende Hilfe, [K] die Kommentare.</p>
    <div class="card" style="position: sticky; top: .5rem; z-index: 1; margin-bottom: 1rem">
      <label for="h-suche">Hilfe durchsuchen</label>
      <input id="h-suche" v-model="suche" type="search" placeholder="z. B. Liegeplatz vergeben, Rechnung versenden, Kennwort …" autocomplete="off" />
      <p v-if="sucht" class="small muted" style="margin: .4rem 0 0" aria-live="polite">
        {{ anzahl === 0 ? 'Keine Treffer.' : anzahl === 1 ? '1 Treffer' : `${anzahl} Treffer` }}
      </p>
    </div>
    <nav v-if="!sucht" class="card small" aria-label="Inhalt" style="margin-bottom: 1rem">
      <strong>Inhalt</strong>
      <ul style="margin: .4rem 0 0; padding-left: 1.2rem">
        <li v-for="s in hilfe" :key="s.id"><a :href="`#${s.id}`">{{ s.titel }}</a>:
          <template v-for="(a, i) in s.artikel" :key="a.id"><a :href="`#${a.id}`">{{ a.titel }}</a><span v-if="i < s.artikel.length - 1"> · </span></template>
        </li>
      </ul>
    </nav>
    <section v-for="s in treffer" :id="s.id" :key="s.id">
      <h2>{{ s.titel }}</h2>
      <article v-for="a in s.artikel" :id="a.id" :key="a.id" class="card" style="margin-bottom: .75rem">
        <h3 style="margin-top: 0">
          <template v-for="(p, i) in markieren(a.titel, suche)" :key="i"><mark v-if="p.treffer">{{ p.text }}</mark><template v-else>{{ p.text }}</template></template>
        </h3>
        <p v-for="(t, j) in a.text" :key="j" style="margin: .4rem 0">
          <template v-for="(p, i) in markieren(t, suche)" :key="i"><mark v-if="p.treffer">{{ p.text }}</mark><template v-else>{{ p.text }}</template></template>
        </p>
      </article>
    </section>
  </div>
</template>
