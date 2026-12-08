<script setup lang="ts">
import { computed, ref } from 'vue';
import { api } from '@/api/client';
import type { ProtokollEintrag } from '@/api/types';
import { PROTOKOLL_ART, fmtZeitstempel } from '@/format';
import { useAuthStore } from '@/stores/auth';

/**
 * Knopf „Änderungshistorie“ mit Dialog: alle Protokolleinträge zu einem Objekt, einschließlich zugeordneter Objekte
 * (z. B. Gruppenzugehörigkeit beim Mitglied, Belegungen beim Platz). Mit <c>eigene</c> die eigene Historie unter
 * „Meine Daten“ (Bearbeiter ohne Namen).
 */
const props = defineProps<{ typ?: string; id?: string; titel?: string; eigene?: boolean; knopf?: string }>();

const auth = useAuthStore();
const offen = ref(false);
const eintraege = ref<ProtokollEintrag[] | null>(null);
const fehler = ref('');
const nurAenderungen = ref(false);

async function oeffnen() {
  offen.value = true;
  eintraege.value = null;
  fehler.value = '';
  try {
    eintraege.value = props.eigene ? await api.protokollEigene() : await api.protokollObjekt(props.typ!, props.id!);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

const ANMELDUNG = new Set(['Anmeldung', 'AnmeldungFehlgeschlagen', 'AnmeldungAbgewiesen', 'Abmeldung']);
const sichtbar = computed(() => (eintraege.value ?? []).filter((e) => !nurAenderungen.value || !ANMELDUNG.has(e.art)));
const hatAnmeldungen = computed(() => (eintraege.value ?? []).some((e) => ANMELDUNG.has(e.art)));

/** Eintrag gehört zu einem zugeordneten Objekt, nicht zum Objekt selbst → Objektname zeigen. */
function fremd(e: ProtokollEintrag) {
  return props.eigene ? e.objektTyp !== 'Konto' && e.objektTyp !== 'Mitglied' : !(e.objektTyp === props.typ && e.objektId === props.id);
}
</script>

<template>
  <button type="button" class="btn secondary small" title="Wer hat wann was geändert" @click="oeffnen">{{ knopf ?? 'Änderungshistorie' }}</button>
  <Teleport v-if="offen" to="body">
    <div class="dlg-hinten" @click.self="offen = false" @keydown.esc="offen = false">
      <div class="card dlg" role="dialog" aria-modal="true" aria-labelledby="ah-titel">
        <div class="row" style="align-items: flex-start">
          <h2 id="ah-titel" style="margin: 0; flex: 1">{{ eigene ? 'Meine Änderungshistorie' : `Änderungshistorie${titel ? ': ' + titel : ''}` }}</h2>
          <button type="button" class="btn secondary small" aria-label="Schließen" title="Schließen (Esc)" @click="offen = false">✕</button>
        </div>
        <p class="small muted" style="margin: .3rem 0 .6rem">
          <template v-if="eigene">
            Änderungen an Ihren Mitglieds- und Kontodaten sowie Ihre Anmeldungen. Bearbeiter erscheinen mit ihrer Funktion.
            Unbekannte Anmeldeversuche? Bitte Kennwort ändern lassen und den Vorstand informieren.
          </template>
          <template v-else>Automatisch protokolliert, neueste zuerst.</template>
        </p>
        <div class="row" style="margin-bottom: .4rem">
          <label v-if="hatAnmeldungen" class="check small"><input v-model="nurAenderungen" type="checkbox" /> ohne Anmeldungen</label>
          <span class="spacer"></span>
          <RouterLink v-if="!eigene && auth.hat('system.protokoll') && id" class="small" :to="{ path: '/verwaltung/protokoll', query: { objektId: id, zeitraum: 'alle' } }"
            @click="offen = false">Im Protokoll öffnen</RouterLink>
        </div>
        <div v-if="fehler" class="alert error">{{ fehler }}</div>
        <p v-else-if="!eintraege" class="muted">Lade …</p>
        <p v-else-if="!sichtbar.length" class="small muted">Noch keine Einträge. Protokolliert wird seit Einführung des Änderungsprotokolls.</p>
        <ul v-else class="ah-liste">
          <li v-for="e in sichtbar" :key="e.id">
            <div class="ah-kopf">
              <span class="tag" :style="{ background: PROTOKOLL_ART[e.art]?.farbe, color: '#fff' }">{{ PROTOKOLL_ART[e.art]?.text ?? e.art }}</span>
              <span class="muted">{{ fmtZeitstempel(e.zeit) }}</span>
              <strong>{{ e.kontoName }}</strong>
              <span v-if="fremd(e)" class="muted">· {{ e.objektName }}</span>
              <span v-if="e.ip" class="muted small">· IP {{ e.ip }}</span>
            </div>
            <table v-if="e.aenderungen.length" class="ah-felder">
              <tbody>
                <tr v-for="(a, i) in e.aenderungen" :key="i">
                  <th>{{ a.feld }}</th>
                  <td v-if="e.art === 'Geaendert'"><span class="alt">{{ a.alt ?? '–' }}</span> → {{ a.neu ?? '–' }}</td>
                  <td v-else>{{ (e.art === 'Geloescht' ? a.alt : a.neu) ?? '–' }}</td>
                </tr>
              </tbody>
            </table>
            <p v-else class="ah-text">{{ e.text }}</p>
          </li>
        </ul>
      </div>
    </div>
  </Teleport>
</template>

<style scoped>
.dlg-hinten { position: fixed; inset: 0; z-index: 1000; display: flex; align-items: center; justify-content: center; padding: 16px; background: rgba(0, 0, 0, .45); }
.dlg { width: min(760px, 100%); max-height: calc(100vh - 32px); overflow-y: auto; text-align: left; font-size: 1rem; font-weight: normal; }
.ah-liste { list-style: none; margin: 0; padding: 0; }
.ah-liste li { border-top: 1px solid var(--line); padding: .45rem .3rem; }
.ah-kopf { display: flex; gap: .5rem; align-items: baseline; flex-wrap: wrap; font-size: .85rem; }
.ah-text { margin: .2rem 0 0; font-size: .9rem; overflow-wrap: anywhere; }
.ah-felder { width: auto; margin-top: .25rem; font-size: .88rem; background: none; }
.ah-felder th { text-align: left; font-weight: 600; padding: .1rem .8rem .1rem 0; vertical-align: top; white-space: nowrap; border: 0; background: none; }
.ah-felder td { padding: .1rem 0; border: 0; overflow-wrap: anywhere; white-space: pre-wrap; }
.alt { color: var(--muted); text-decoration: line-through; }
</style>
