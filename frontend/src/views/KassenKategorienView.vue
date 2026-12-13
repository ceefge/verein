<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue';
import { api } from '@/api/client';
import type { KassenArt, KassenKategorie } from '@/api/types';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';

/**
 * Verwaltung → Kassenbuch-Kategorien: je Einnahme/Ausgabe anlegen, umbenennen, sortieren, deaktivieren; löschen nur,
 * solange keine Buchung sie verwendet. „Anfangsbestand“ ist fest.
 */
const liste = ref<KassenKategorie[]>([]);
const fehler = ref('');
const meldung = ref('');
const neu = reactive<Record<KassenArt, string>>({ Einnahme: '', Ausgabe: '' });
const bearbeiten = reactive({ id: '', name: '' });
const ARTEN: { art: KassenArt; titel: string }[] = [{ art: 'Einnahme', titel: 'Einnahmen' }, { art: 'Ausgabe', titel: 'Ausgaben' }];

const jeArt = computed(() => (art: KassenArt) => liste.value.filter((k) => k.art === art));

async function laden() {
  try {
    liste.value = await api.kassenKategorien();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function ausfuehren(aktion: () => Promise<unknown>, text: string) {
  fehler.value = '';
  meldung.value = '';
  try {
    await aktion();
    meldung.value = text;
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function anlegen(art: KassenArt) {
  const name = neu[art].trim();
  if (!name) return;
  await ausfuehren(() => api.kassenKategorieAnlegen(art, name), `Kategorie „${name}“ angelegt.`);
  if (!fehler.value) neu[art] = '';
}

function umbenennenStarten(k: KassenKategorie) {
  Object.assign(bearbeiten, { id: k.id, name: k.name });
}

async function umbenennen(k: KassenKategorie) {
  const name = bearbeiten.name.trim();
  if (!name || name === k.name) {
    bearbeiten.id = '';
    return;
  }
  await ausfuehren(() => api.kassenKategorieAendern(k.id, { name }), `„${k.name}“ heißt jetzt „${name}“ – auch an bisherigen Buchungen.`);
  if (!fehler.value) bearbeiten.id = '';
}

function position(k: KassenKategorie): { i: number; n: number } {
  const reihe = jeArt.value(k.art).filter((x) => !x.system);
  return { i: reihe.findIndex((x) => x.id === k.id), n: reihe.length };
}

/** Mit dem Nachbarn tauschen (nur nicht-System-Kategorien derselben Art). */
async function verschieben(k: KassenKategorie, richtung: -1 | 1) {
  const reihe = jeArt.value(k.art).filter((x) => !x.system);
  const i = reihe.findIndex((x) => x.id === k.id);
  const anderer = reihe[i + richtung];
  if (!anderer) return;
  // Reihenfolge neu durchzählen, damit gleiche Werte nicht hängen bleiben.
  const neuReihe = [...reihe];
  neuReihe[i] = anderer;
  neuReihe[i + richtung] = k;
  await ausfuehren(async () => {
    for (const [n, x] of neuReihe.entries()) {
      if (x.reihenfolge !== n + 1) await api.kassenKategorieAendern(x.id, { reihenfolge: n + 1 });
    }
  }, 'Reihenfolge gespeichert.');
}

async function aktivSchalten(k: KassenKategorie) {
  await ausfuehren(() => api.kassenKategorieAendern(k.id, { aktiv: !k.aktiv }),
    k.aktiv ? `„${k.name}“ deaktiviert – wird für neue Buchungen nicht mehr angeboten.` : `„${k.name}“ ist wieder aktiv.`);
}

async function loeschen(k: KassenKategorie) {
  if (!confirm(`Kategorie „${k.name}“ löschen?`)) return;
  await ausfuehren(() => api.kassenKategorieLoeschen(k.id), `Kategorie „${k.name}“ gelöscht.`);
}

onMounted(laden);
</script>

<template>
  <div class="container">
    <h1>Kassenbuch-Kategorien<SeitenKnoepfe /></h1>
    <p class="small muted" style="margin-top: 0">
      <RouterLink to="/verwaltung">Verwaltung</RouterLink> · <RouterLink to="/kassenbuch">zum Kassenbuch</RouterLink>
    </p>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>
    <p class="small muted">Im Buchungsformular erscheinen nur die aktiven Kategorien der gewählten Art. Benutzte Kategorien lassen sich nicht löschen,
      nur deaktivieren – an alten Buchungen bleiben sie sichtbar. Umbenennen wirkt auch auf bisherige Buchungen (das Änderungsprotokoll hält den alten Namen fest).</p>

    <section v-for="a in ARTEN" :key="a.art" class="card">
      <h2 style="margin-top: 0">{{ a.titel }}</h2>
      <ul class="kategorien">
        <li v-for="k in jeArt(a.art)" :key="k.id" :class="{ inaktiv: !k.aktiv }">
          <template v-if="bearbeiten.id === k.id">
            <form class="row zeile" @submit.prevent="umbenennen(k)">
              <input v-model="bearbeiten.name" maxlength="60" required :aria-label="`Neuer Name für ${k.name}`" />
              <button class="btn small" type="submit">Speichern</button>
              <button class="btn secondary small" type="button" @click="bearbeiten.id = ''">Abbrechen</button>
            </form>
          </template>
          <template v-else>
            <span class="name">
              {{ k.name }}
              <span v-if="k.system" class="tag">fest</span>
              <span v-if="!k.aktiv" class="tag warn">inaktiv</span>
              <span class="small muted">{{ k.buchungen === 1 ? '1 Buchung' : `${k.buchungen} Buchungen` }}</span>
            </span>
            <span v-if="!k.system" class="aktionen">
              <button type="button" class="btn secondary small" :disabled="position(k).i === 0" aria-label="nach oben"
                @click="verschieben(k, -1)">↑</button>
              <button type="button" class="btn secondary small" :disabled="position(k).i === position(k).n - 1" aria-label="nach unten" @click="verschieben(k, 1)">↓</button>
              <button type="button" class="btn secondary small" @click="umbenennenStarten(k)">Umbenennen</button>
              <button type="button" class="btn secondary small" @click="aktivSchalten(k)">{{ k.aktiv ? 'Deaktivieren' : 'Aktivieren' }}</button>
              <button v-if="k.buchungen === 0" type="button" class="btn secondary small" @click="loeschen(k)">Löschen</button>
            </span>
          </template>
        </li>
      </ul>
      <form class="row" @submit.prevent="anlegen(a.art)">
        <input v-model="neu[a.art]" maxlength="60" :placeholder="a.art === 'Einnahme' ? 'z. B. Hafenfest' : 'z. B. Porto'" :aria-label="`Neue Kategorie (${a.titel})`"
          style="flex: 1; min-width: 10rem" />
        <button class="btn small" type="submit" :disabled="!neu[a.art].trim()">Hinzufügen</button>
      </form>
    </section>
  </div>
</template>

<style scoped>
.kategorien { list-style: none; margin: 0 0 .75rem; padding: 0; }
.kategorien li { display: flex; flex-wrap: wrap; align-items: center; gap: .4rem .75rem; padding: .45rem 0; border-bottom: 1px solid var(--line); }
.kategorien li.inaktiv .name { color: var(--muted); }
.name { flex: 1; min-width: 10rem; overflow-wrap: anywhere; }
.aktionen { display: flex; flex-wrap: wrap; gap: .3rem; }
.zeile { flex: 1; }
.zeile input { flex: 1; min-width: 8rem; }
</style>
