<script setup lang="ts">
import { computed, onMounted, ref } from 'vue';
import { api } from '@/api/client';
import type { Aenderungshistorie, AenderungsEintrag } from '@/api/types';
import { fmtDatum } from '@/format';

/** Änderungshistorie: was wann neu in die Vereinsverwaltung kam (aus git, beim Ausliefern erzeugt). Für alle Angemeldeten, aus der Hilfe verlinkt. */
const historie = ref<Aenderungshistorie | null>(null);
const fehler = ref('');
const suche = ref('');

onMounted(async () => {
  try {
    historie.value = await api.aenderungen();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
});

const eintraege = computed(() => {
  const q = suche.value.trim().toLowerCase();
  const alle = historie.value?.eintraege ?? [];
  if (!q) return alle;
  return alle.filter((e) => [e.titel, ...e.punkte, ...e.aenderungen.flatMap((a) => [a.betreff, ...a.punkte])].some((t) => t.toLowerCase().includes(q)));
});

/** Nach Tag gruppiert (neueste zuerst, wie geliefert). */
const tage = computed(() => {
  const gruppen: { tag: string; eintraege: AenderungsEintrag[] }[] = [];
  for (const e of eintraege.value) {
    const tag = fmtDatum(e.datum);
    const letzte = gruppen[gruppen.length - 1];
    if (letzte && letzte.tag === tag) letzte.eintraege.push(e);
    else gruppen.push({ tag, eintraege: [e] });
  }
  return gruppen;
});

const stand = computed(() => {
  const e = historie.value?.erzeugt;
  if (!e) return '';
  const [zeit, , hash] = e.split(' ');
  const d = new Date(zeit ?? '');
  return Number.isNaN(d.getTime()) ? e : `${d.toLocaleString('de-DE', { dateStyle: 'medium', timeStyle: 'short' })}${hash ? ` (${hash})` : ''}`;
});
</script>

<template>
  <div class="container medium">
    <div class="row" style="align-items: baseline">
      <h1 style="flex: 1">Änderungshistorie</h1>
      <RouterLink to="/hilfe" class="btn secondary small">Zur Hilfe</RouterLink>
    </div>
    <p class="muted">
      Was wann neu in die Vereinsverwaltung kam – automatisch aus der Versionsverwaltung (git) beim Ausliefern erzeugt, neueste zuerst.
      <template v-if="stand"><br /><span class="small">Stand: {{ stand }}</span></template>
    </p>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <p v-else-if="!historie" class="muted">Lade …</p>
    <div v-else-if="!historie.eintraege.length" class="alert">
      Keine Änderungshistorie vorhanden. Sie wird beim Ausliefern mit <code>tools/changelog.sh</code> erzeugt.
    </div>
    <template v-else>
      <input v-model="suche" type="search" placeholder="Suchen, z. B. Mahnung, Stundenzettel, Termine …" aria-label="Änderungen durchsuchen" class="suche" />
      <p v-if="!eintraege.length" class="muted">Keine Änderung passt zur Suche.</p>
      <section v-for="g in tage" :key="g.tag" class="card tag-gruppe">
        <h2>{{ g.tag }}</h2>
        <article v-for="e in g.eintraege" :key="e.hash" class="eintrag">
          <h3>
            {{ e.titel }}
            <span class="muted small">{{ e.pullRequest ? `#${e.pullRequest}` : e.hash }}</span>
          </h3>
          <ul v-if="e.punkte.length">
            <li v-for="(p, i) in e.punkte" :key="i">{{ p }}</li>
          </ul>
          <div v-for="(a, i) in e.aenderungen" :key="i" class="commit">
            <strong v-if="e.aenderungen.length > 1 || a.betreff !== e.titel">{{ a.betreff }}</strong>
            <ul v-if="a.punkte.length">
              <li v-for="(p, j) in a.punkte" :key="j">{{ p }}</li>
            </ul>
          </div>
        </article>
      </section>
    </template>
  </div>
</template>

<style scoped>
.suche { margin: .5rem 0 1rem; }
.tag-gruppe h2 { margin-top: 0; font-size: 1.1rem; }
.eintrag + .eintrag { border-top: 1px solid var(--line); margin-top: .8rem; padding-top: .8rem; }
.eintrag h3 { margin: 0 0 .3rem; font-size: 1rem; overflow-wrap: anywhere; }
.eintrag ul { margin: .2rem 0 .4rem; padding-left: 1.2rem; }
.eintrag li { overflow-wrap: anywhere; }
.commit { margin-top: .3rem; }
</style>
