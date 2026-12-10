<script setup lang="ts">
import { computed, reactive, ref, watch } from 'vue';
import { api } from '@/api/client';
import type { FreischaltungEingabe, MitgliedSchluessel, Tor, TorFreischaltung } from '@/api/types';
import FreischaltungFormular from '@/components/FreischaltungFormular.vue';
import { fmtTag, heuteIso } from '@/format';
import { useAuthStore } from '@/stores/auth';

/** Für welche Tore ein Mitglied freigeschaltet ist – je Tor einzeln freischalten bzw. beenden (mit schluessel.bearbeiten). */
const props = defineProps<{ mitgliedId: string | 'ich' }>();
const auth = useAuthStore();
const daten = ref<MitgliedSchluessel | null>(null);
const fehler = ref('');
const meldung = ref('');
const laeuft = ref(false);
const heute = heuteIso();
const darf = computed(() => auth.hat('schluessel.bearbeiten') && props.mitgliedId !== 'ich');
const offen = ref<string | null>(null);
const bearbeiten = ref<string | null>(null);
const beenden = reactive<{ id: string | null; bis: string }>({ id: null, bis: heute });
const alte = ref(false);

async function laden() {
  fehler.value = '';
  try {
    daten.value = await api.schluesselMitglied(props.mitgliedId);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

watch(() => props.mitgliedId, laden, { immediate: true });

const gueltig = (f: TorFreischaltung) => f.aktiv || f.von > heute;
/** Je Tor die laufende oder künftige Freischaltung. */
const zeilen = computed(() => {
  const d = daten.value;
  if (!d) return [];
  const tore: Tor[] = [...d.tore];
  // Freischaltungen für stillgelegte Tore trotzdem zeigen.
  for (const f of d.freischaltungen.filter(gueltig)) {
    if (!tore.some((t) => t.id === f.torId)) tore.push({ id: f.torId, name: f.tor, beschreibung: '', aktiv: false, reihenfolge: 9999, freigeschaltet: 0 });
  }
  return tore.map((t) => ({ tor: t, f: d.freischaltungen.find((f) => f.torId === t.id && gueltig(f)) ?? null }))
    .filter((z) => darf.value || z.f);
});
const vergangen = computed(() => (daten.value?.freischaltungen ?? []).filter((f) => !gueltig(f)));

async function ausfuehren(aktion: () => Promise<unknown>, text: string) {
  fehler.value = '';
  meldung.value = '';
  laeuft.value = true;
  try {
    await aktion();
    meldung.value = text;
    await laden();
    return true;
  } catch (e) {
    fehler.value = (e as Error).message;
    return false;
  } finally {
    laeuft.value = false;
  }
}

async function freischalten(t: Tor, e: FreischaltungEingabe) {
  if (await ausfuehren(() => api.freischalten(t.id, props.mitgliedId, e), `Für „${t.name}“ freigeschaltet.`)) offen.value = null;
}

async function aendern(f: TorFreischaltung, e: FreischaltungEingabe) {
  if (await ausfuehren(() => api.freischaltungAendern(f.id, e), 'Gespeichert.')) bearbeiten.value = null;
}

async function beendenSpeichern(f: TorFreischaltung) {
  if (await ausfuehren(() => api.freischaltungBeenden(f.id, beenden.bis), `Freischaltung für „${f.tor}“ beendet.`)) beenden.id = null;
}

function beendenOeffnen(f: TorFreischaltung) {
  Object.assign(beenden, { id: f.id, bis: heute < f.von ? f.von : heute });
  bearbeiten.value = null;
}
</script>

<template>
  <div>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>
    <template v-if="daten">
      <p v-if="zeilen.length === 0" class="muted">
        {{ props.mitgliedId === 'ich' ? 'Du bist für kein Tor freigeschaltet.' : daten.tore.length ? 'Für kein Tor freigeschaltet.' : 'Es sind noch keine Tore angelegt.' }}
      </p>
      <div v-else class="table-wrap">
        <table>
          <thead><tr><th>Tor</th><th>Freigeschaltet</th><th v-if="darf"></th></tr></thead>
          <tbody>
            <template v-for="z in zeilen" :key="z.tor.id">
              <tr :style="z.f ? '' : 'color: var(--muted)'">
                <td><strong>{{ z.tor.name }}</strong><span v-if="!z.tor.aktiv" class="tag" style="margin-left: .3rem">stillgelegt</span>
                  <div v-if="z.tor.beschreibung" class="small muted">{{ z.tor.beschreibung }}</div></td>
                <td class="small">
                  <template v-if="z.f">
                    <span class="tag" :class="z.f.aktiv ? 'ok' : ''">{{ z.f.aktiv ? 'ja' : 'künftig' }}</span>
                    ab {{ fmtTag(z.f.von) }}<template v-if="z.f.bis"> bis {{ fmtTag(z.f.bis) }}</template>
                    <div v-if="z.f.schluessel">Schlüssel/Chip <strong style="white-space: nowrap">{{ z.f.schluessel }}</strong></div>
                    <div v-if="z.f.bemerkung" class="muted">{{ z.f.bemerkung }}</div>
                  </template>
                  <template v-else>nein</template>
                </td>
                <td v-if="darf" class="small aktionen">
                  <template v-if="z.f">
                    <button class="link" type="button" @click="bearbeiten = bearbeiten === z.f.id ? null : z.f.id; beenden.id = null">korrigieren</button>
                    <button class="link" type="button" @click="beendenOeffnen(z.f)">beenden</button>
                  </template>
                  <button v-else-if="z.tor.aktiv" class="btn small" type="button" @click="offen = offen === z.tor.id ? null : z.tor.id">Freischalten</button>
                </td>
              </tr>
              <tr v-if="darf && !z.f && offen === z.tor.id">
                <td colspan="4"><FreischaltungFormular knopf="Freischalten" :laeuft="laeuft" @speichern="(e) => freischalten(z.tor, e)" @abbrechen="offen = null" /></td>
              </tr>
              <tr v-if="z.f && bearbeiten === z.f.id">
                <td colspan="4">
                  <FreischaltungFormular :wert="{ von: z.f.von, bis: z.f.bis, schluessel: z.f.schluessel, bemerkung: z.f.bemerkung }" knopf="Speichern"
                    :laeuft="laeuft" @speichern="(e) => aendern(z.f!, e)" @abbrechen="bearbeiten = null" />
                </td>
              </tr>
              <tr v-if="z.f && beenden.id === z.f.id">
                <td colspan="4">
                  <form class="row" @submit.prevent="beendenSpeichern(z.f!)">
                    <label :for="`ende-${z.f.id}`">Letzter Tag (Schlüssel zurück)</label>
                    <input :id="`ende-${z.f.id}`" v-model="beenden.bis" type="date" required style="width: auto" />
                    <button class="btn small" type="submit" :disabled="laeuft">Beenden</button>
                    <button class="btn secondary small" type="button" @click="beenden.id = null">Abbrechen</button>
                  </form>
                </td>
              </tr>
            </template>
          </tbody>
        </table>
      </div>
      <template v-if="vergangen.length">
        <button class="link small" type="button" style="margin-top: .75rem" @click="alte = !alte">
          {{ alte ? 'Frühere ausblenden' : `Frühere Freischaltungen (${vergangen.length})` }}</button>
        <ul v-if="alte" class="small muted" style="margin-top: .4rem">
          <li v-for="f in vergangen" :key="f.id">{{ f.tor }}: {{ fmtTag(f.von) }} – {{ fmtTag(f.bis) }}<template v-if="f.schluessel"> · {{ f.schluessel }}</template></li>
        </ul>
      </template>
    </template>
  </div>
</template>

<style scoped>
.aktionen button { display: block; margin: 0 0 .3rem; white-space: nowrap; }
</style>
