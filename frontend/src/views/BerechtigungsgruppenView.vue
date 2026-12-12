<script setup lang="ts">
import { computed, reactive, ref } from 'vue';
import { api } from '@/api/client';
import type { RolleInfo } from '@/api/types';
import AenderungsHistorie from '@/components/AenderungsHistorie.vue';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';
import { RECHT_BEREICHE, RECHT_TEXT, rechtText } from '@/rechte';
import { useAuthStore } from '@/stores/auth';

/**
 * Berechtigungsgruppen (Rollen): anlegen, umbenennen, Rechte ändern, löschen (nur, wenn kein Benutzer sie hat).
 * „Admin“ ist geschützt und hat immer alle Rechte. Änderungen wirken sofort für alle Benutzer der Gruppe.
 */
const auth = useAuthStore();
const rollen = ref<RolleInfo[]>([]);
const fehler = ref('');
const meldung = ref('');

// Rechte, die keinem Bereich zugeordnet sind (sollte nicht vorkommen), landen unter „Weitere“.
const bereiche = computed(() => {
  const zugeordnet = new Set(RECHT_BEREICHE.flatMap((b) => b.rechte));
  const rest = Object.keys(RECHT_TEXT).filter((r) => !zugeordnet.has(r));
  return rest.length ? [...RECHT_BEREICHE, { titel: 'Weitere', rechte: rest }] : RECHT_BEREICHE;
});

const form = reactive<{ offen: boolean; id: string | null; name: string; rechte: string[]; version: number; geschuetzt: boolean }>({
  offen: false, id: null, name: '', rechte: [], version: 0, geschuetzt: false,
});

async function laden() {
  try {
    rollen.value = await api.benutzerRollen();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}
void laden();

function neu() {
  Object.assign(form, { offen: true, id: null, name: '', rechte: [], version: 0, geschuetzt: false });
  meldung.value = '';
  fehler.value = '';
}

function bearbeiten(r: RolleInfo) {
  Object.assign(form, { offen: true, id: r.id, name: r.name, rechte: [...r.rechte], version: r.version, geschuetzt: r.geschuetzt });
  meldung.value = '';
  fehler.value = '';
}

const hat = (recht: string) => form.rechte.includes(recht);
function umschalten(recht: string) {
  form.rechte = hat(recht) ? form.rechte.filter((x) => x !== recht) : [...form.rechte, recht];
}
const alleImBereich = (rechte: string[]) => rechte.every(hat);
function bereichUmschalten(rechte: string[]) {
  form.rechte = alleImBereich(rechte) ? form.rechte.filter((x) => !rechte.includes(x)) : [...new Set([...form.rechte, ...rechte])];
}

async function speichern() {
  fehler.value = '';
  meldung.value = '';
  const daten = { name: form.name, rechte: form.rechte, version: form.version };
  try {
    if (form.id) await api.rolleAendern(form.id, daten);
    else await api.rolleAnlegen(daten);
    meldung.value = `Berechtigungsgruppe „${form.name.trim()}“ gespeichert.`;
    form.offen = false;
    await laden();
    // Eigene Rechte (Menü) sofort auffrischen, falls die eigene Gruppe geändert wurde.
    await auth.ladeModule().catch(() => undefined);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function loeschen(r: RolleInfo) {
  if (!window.confirm(`Berechtigungsgruppe „${r.name}“ löschen?`)) return;
  fehler.value = '';
  meldung.value = '';
  try {
    await api.rolleLoeschen(r.id);
    meldung.value = `Berechtigungsgruppe „${r.name}“ gelöscht.`;
    if (form.id === r.id) form.offen = false;
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

function zusammenfassung(r: RolleInfo) {
  if (r.geschuetzt) return 'Alle Rechte (immer, auch neue)';
  return r.rechte.length ? r.rechte.map(rechtText).join(' · ') : 'Grundrechte (Kalender, Chat, eigenes Profil)';
}
</script>

<template>
  <div class="container">
    <div class="row" style="margin-bottom: .75rem">
      <h1 style="margin: 0; border: 0">Berechtigungsgruppen<SeitenKnoepfe /></h1>
      <span class="spacer"></span>
      <button class="btn" type="button" @click="neu">Neue Gruppe</button>
    </div>
    <p class="small muted">Eine Berechtigungsgruppe bündelt Rechte. Benutzer bekommen Gruppen unter
      <RouterLink to="/verwaltung/benutzer">Benutzer</RouterLink> zugewiesen; ihre Rechte ergeben sich aus allen ihren Gruppen.
      Änderungen gelten sofort. „Admin“ hat immer alle Rechte und ist geschützt.</p>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>

    <form v-if="form.offen" class="card" style="margin-bottom: 1rem" @submit.prevent="speichern">
      <h3 style="margin-top: 0">{{ form.id ? `Gruppe „${form.name}“ bearbeiten` : 'Neue Berechtigungsgruppe' }}</h3>
      <div v-if="form.geschuetzt" class="alert info">Die Gruppe „Admin“ hat immer alle Rechte – auch solche, die später dazukommen.
        Sie kann weder umbenannt noch geändert oder gelöscht werden.</div>
      <div class="field">
        <label for="rn">Name</label>
        <input id="rn" v-model="form.name" maxlength="100" required :disabled="form.geschuetzt" />
      </div>
      <div class="rechte-raster">
        <fieldset v-for="b in bereiche" :key="b.titel" class="bereich" :disabled="form.geschuetzt">
          <legend>
            <label class="check"><input type="checkbox" :checked="alleImBereich(b.rechte)" :aria-label="`Alle Rechte im Bereich ${b.titel}`"
              @change="bereichUmschalten(b.rechte)" /> <strong>{{ b.titel }}</strong></label>
          </legend>
          <label v-for="r in b.rechte" :key="r" class="check recht">
            <input type="checkbox" :checked="hat(r)" @change="umschalten(r)" /> {{ rechtText(r) }}
          </label>
        </fieldset>
      </div>
      <div class="row" style="margin-top: .75rem">
        <button v-if="!form.geschuetzt" class="btn small" type="submit">{{ form.id ? 'Speichern' : 'Anlegen' }}</button>
        <button class="btn secondary small" type="button" @click="form.offen = false">{{ form.geschuetzt ? 'Schließen' : 'Abbrechen' }}</button>
        <span class="spacer"></span>
        <AenderungsHistorie v-if="form.id" typ="Rolle" :id="form.id" :titel="form.name" />
      </div>
    </form>

    <div class="table-wrap">
      <table>
        <thead><tr><th>Gruppe</th><th>Benutzer</th><th>Rechte</th><th></th></tr></thead>
        <tbody>
          <tr v-for="r in rollen" :key="r.id" class="klickbar" :class="{ gewaehlt: form.offen && form.id === r.id }" @click="bearbeiten(r)">
            <td><strong>{{ r.name }}</strong> <span v-if="r.geschuetzt" class="tag">geschützt</span></td>
            <td>{{ r.benutzer }}</td>
            <td class="small muted">{{ zusammenfassung(r) }}</td>
            <td style="text-align: right; white-space: nowrap">
              <button v-if="!r.geschuetzt" type="button" class="link small" :disabled="r.benutzer > 0"
                :title="r.benutzer > 0 ? `Noch ${r.benutzer} Benutzer – erst die Zuweisungen entfernen` : 'Gruppe löschen'"
                @click.stop="loeschen(r)">löschen</button>
            </td>
          </tr>
          <tr v-if="rollen.length === 0"><td colspan="4" class="muted">Noch keine Berechtigungsgruppen.</td></tr>
        </tbody>
      </table>
    </div>
  </div>
</template>

<style scoped>
.rechte-raster { display: grid; grid-template-columns: repeat(auto-fill, minmax(16rem, 1fr)); gap: .75rem; }
.bereich { border: 1px solid var(--line); border-radius: 8px; padding: .4rem .75rem .6rem; margin: 0; min-width: 0; }
.bereich legend { padding: 0 .25rem; }
.recht { display: flex; align-items: flex-start; gap: .4rem; margin: .3rem 0; line-height: 1.3; }
.recht input { margin-top: .15rem; flex: none; }
@media (max-width: 640px) {
  .rechte-raster { grid-template-columns: 1fr; }
  .recht { padding: .2rem 0; }
}
</style>
