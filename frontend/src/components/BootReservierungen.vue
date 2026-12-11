<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from 'vue';
import { api } from '@/api/client';
import type { ReservierungListe, TidenEreignis, TidenKalender, TidenRevier } from '@/api/types';
import { fmtDatum, fmtZeit, fmtZeitraum, fromLocalInput } from '@/format';
import { useAuthStore } from '@/stores/auth';

/**
 * Reservierungen eines reservierbaren Bootes. Vereinsboot: alle sehen die anstehenden, Bootsleute und Eingewiesene reservieren für sich,
 * Bootsmann/Stellvertretung/Boote-Bearbeiter auch für andere. Privat- und Fremdboot: Eigner und Mit-Verwalter reservieren für sich und
 * füreinander. Beim Anlegen stehen Hoch- und Niedrigwasser der Tage dabei.
 */
const props = defineProps<{ bootId: string; vereinsboot: boolean }>();
const auth = useAuthStore();

const stand = ref<ReservierungListe | null>(null);
const offen = ref(false);
const fehler = ref('');
const laeuft = ref(false);
const f = reactive({ von: '', bis: '', mitgliedId: '' as string, bemerkung: '' });

const tidenAn = computed(() => auth.modulAktiv('tiden'));
const hafen = ref('');
const reviere = ref<TidenRevier[]>([]);
const tide = ref<TidenKalender | null>(null);
const tideFehler = ref('');

async function laden() {
  try {
    stand.value = await api.reservierungen(props.bootId);
  } catch {
    stand.value = null; // nicht reservierbar oder kein Zugriff
  }
}
onMounted(laden);

function morgen(stunde: number) {
  const d = new Date();
  d.setDate(d.getDate() + 1);
  const p = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())}T${p(stunde)}:00`;
}

async function oeffnen() {
  const s = stand.value;
  const ichBerechtigt = s?.berechtigte.some((p) => p.mitgliedId === s.ich);
  const fuer = !s?.darfFuerAndere || ichBerechtigt ? s?.ich ?? '' : s.berechtigte[0]?.mitgliedId ?? '';
  Object.assign(f, { von: morgen(10), bis: morgen(18), mitgliedId: fuer, bemerkung: '' });
  fehler.value = '';
  offen.value = true;
  if (tidenAn.value && !hafen.value) {
    try {
      const [e, r] = await Promise.all([api.einstellungen(), api.tidenReviere()]);
      reviere.value = r;
      hafen.value = e.tidenHafen;
    } catch (e) {
      tideFehler.value = (e as Error).message;
    }
  }
}

/** Tage des Zeitraums (yyyy-mm-dd), höchstens 15. */
const tage = computed(() => {
  const a = f.von.slice(0, 10);
  const b = f.bis.slice(0, 10) || a;
  if (!/^\d{4}-\d{2}-\d{2}$/.test(a)) return [];
  const liste: string[] = [];
  const d = new Date(`${a}T12:00:00Z`);
  const ende = new Date(`${b < a ? a : b}T12:00:00Z`);
  while (d <= ende && liste.length < 15) {
    liste.push(d.toISOString().slice(0, 10));
    d.setUTCDate(d.getUTCDate() + 1);
  }
  return liste;
});

let tideLauf = 0;
watch([() => tage.value.join(','), hafen, offen], async () => {
  tide.value = null;
  tideFehler.value = '';
  if (!offen.value || !tidenAn.value || !hafen.value || tage.value.length === 0) return;
  const lauf = ++tideLauf;
  try {
    const t = tage.value;
    const k = await api.tidenKalender(hafen.value, t[0]!, t[t.length - 1]!);
    if (lauf === tideLauf) tide.value = k;
  } catch (e) {
    if (lauf === tideLauf) tideFehler.value = (e as Error).message;
  }
});

const tagKey = new Intl.DateTimeFormat('sv-SE', { timeZone: 'Europe/Berlin', year: 'numeric', month: '2-digit', day: '2-digit' });
const tidenTage = computed(() => {
  if (!tide.value) return [];
  const von = f.von ? new Date(fromLocalInput(f.von)).getTime() : 0;
  const bis = f.bis ? new Date(fromLocalInput(f.bis)).getTime() : 0;
  return tage.value.map((t) => ({
    tag: t,
    ereignisse: tide.value!.ereignisse.filter((e) => tagKey.format(new Date(e.zeit)) === t).map((e) => ({
      ...e, imZeitraum: new Date(e.zeit).getTime() >= von && new Date(e.zeit).getTime() <= bis,
    })),
  }));
});
const nurBerechnet = computed(() => tide.value?.ereignisse.some((e) => !e.amtlich) ?? false);

function meter(e: TidenEreignis) {
  return ((e.vorhersageCm ?? e.cm) / 100).toLocaleString('de-DE', { minimumFractionDigits: 1, maximumFractionDigits: 1 });
}

async function speichern() {
  laeuft.value = true;
  fehler.value = '';
  try {
    await api.reservieren(props.bootId, {
      von: fromLocalInput(f.von), bis: fromLocalInput(f.bis),
      mitgliedId: stand.value?.darfFuerAndere && f.mitgliedId ? f.mitgliedId : null, bemerkung: f.bemerkung,
    });
    offen.value = false;
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

async function loeschen(id: string, name: string, von: string) {
  if (!window.confirm(`Reservierung von ${name} am ${fmtDatum(von)} stornieren?`)) return;
  try {
    await api.reservierungLoeschen(props.bootId, id);
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

const jetzt = () => Date.now();
</script>

<template>
  <section v-if="stand" class="card">
    <div class="row" style="align-items: baseline">
      <h2 style="margin: 0; flex: 1">Reservierungen</h2>
      <button v-if="stand.darfReservieren && !offen" type="button" class="btn small" @click="oeffnen">Reservieren</button>
    </div>
    <div v-if="fehler && !offen" class="alert error">{{ fehler }}</div>

    <form v-if="offen" class="res-form" @submit.prevent="speichern">
      <div v-if="fehler" class="alert error">{{ fehler }}</div>
      <div class="res-zeilen">
        <div>
          <label for="res-von">Von</label>
          <input id="res-von" v-model="f.von" type="datetime-local" required />
        </div>
        <div>
          <label for="res-bis">Bis</label>
          <input id="res-bis" v-model="f.bis" type="datetime-local" :min="f.von" required />
        </div>
        <div v-if="stand.darfFuerAndere">
          <label for="res-fuer">Für</label>
          <select id="res-fuer" v-model="f.mitgliedId" required>
            <option v-for="p in stand.berechtigte" :key="p.mitgliedId" :value="p.mitgliedId">{{ p.name }}{{ p.mitgliedId === stand.ich ? ' (ich)' : '' }}</option>
          </select>
        </div>
      </div>
      <label for="res-bem">Bemerkung</label>
      <input id="res-bem" v-model="f.bemerkung" maxlength="200" placeholder="z. B. Ausbildungstörn, Regatta, Tagestour nach Brake" />

      <div v-if="tidenAn" class="res-tide">
        <div class="row" style="align-items: baseline; gap: .5rem">
          <strong>Hoch- und Niedrigwasser</strong>
          <select v-model="hafen" aria-label="Hafen" style="width: auto">
            <optgroup v-for="r in reviere" :key="r.name" :label="r.name">
              <option v-for="h in r.haefen" :key="h.id" :value="h.id">{{ h.name }}</option>
            </optgroup>
          </select>
        </div>
        <p v-if="tideFehler" class="small muted">Tiden nicht verfügbar: {{ tideFehler }}</p>
        <p v-else-if="!tide" class="small muted">Lade …</p>
        <table v-else class="kompakt small">
          <tbody>
            <tr v-for="t in tidenTage" :key="t.tag">
              <th>{{ fmtDatum(`${t.tag}T12:00:00Z`) }}</th>
              <td>
                <span v-for="e in t.ereignisse" :key="e.zeit" class="res-ereignis" :class="{ drin: e.imZeitraum }"
                  :title="e.amtlich ? 'BSH-Vorausberechnung' : 'eigene Berechnung'">
                  <strong>{{ e.art }}</strong> {{ fmtZeit(e.zeit) }} <span class="muted">{{ meter(e) }} m</span>
                </span>
                <span v-if="!t.ereignisse.length" class="muted">keine Angaben</span>
              </td>
            </tr>
          </tbody>
        </table>
        <p v-if="tide" class="small muted" style="margin-bottom: 0">
          Hervorgehoben: innerhalb der Reservierung. Höhen über {{ tide.bezug === 'SKN' ? 'Seekartennull' : 'Pegelnull' }}.
          <template v-if="nurBerechnet"> Teilweise eigene Berechnung, keine amtliche Vorhersage – Zeiten können um einige Minuten abweichen.</template>
          <template v-if="tide.langfristAb && tage[tage.length - 1]! >= tide.langfristAb"> Ab {{ fmtDatum(`${tide.langfristAb}T12:00:00Z`) }} Langfristberechnung mit größeren Abweichungen.</template>
        </p>
      </div>

      <div class="row" style="margin-top: .6rem">
        <button type="submit" class="btn" :disabled="laeuft">Reservieren</button>
        <button type="button" class="btn secondary" @click="offen = false">Abbrechen</button>
      </div>
    </form>

    <p v-if="!stand.reservierungen.length" class="muted small" style="margin-bottom: 0">Keine anstehenden Reservierungen.</p>
    <ul v-else class="res-liste">
      <li v-for="r in stand.reservierungen" :key="r.id">
        <span>
          <strong>{{ fmtZeitraum(r.von, r.bis, false) }}</strong>
          <span v-if="new Date(r.von).getTime() <= jetzt()" class="tag ok" style="margin-left: .3rem">läuft</span>
          <br />
          <span class="small">{{ r.name }}<template v-if="r.bemerkung"> – {{ r.bemerkung }}</template></span>
        </span>
        <button v-if="r.darfLoeschen" type="button" class="link small" @click="loeschen(r.id, r.name, r.von)">Stornieren</button>
      </li>
    </ul>
    <p v-if="!stand.darfReservieren" class="small muted" style="margin-bottom: 0">{{ vereinsboot ? 'Reservieren können Bootsleute und Eingewiesene des Bootes.' : 'Reservieren können der Eigner und die Mit-Verwalter des Bootes.' }}</p>
  </section>
</template>

<style scoped>
.res-form { border: 1px solid var(--border, #ddd); border-radius: 8px; padding: .8rem; margin: .6rem 0 1rem; }
.res-zeilen { display: flex; flex-wrap: wrap; gap: .6rem; }
.res-zeilen > div { flex: 1 1 12rem; }
.res-tide { margin-top: .8rem; }
.res-tide th { text-align: left; white-space: nowrap; padding-right: .6rem; font-weight: 600; }
.res-ereignis { display: inline-block; margin-right: .9rem; white-space: nowrap; opacity: .55; }
.res-ereignis.drin { opacity: 1; }
.res-liste { list-style: none; padding: 0; margin: .4rem 0 0; }
.res-liste li { display: flex; justify-content: space-between; align-items: center; gap: .6rem; padding: .45rem 0; border-top: 1px solid var(--border, #eee); }
.res-liste li:first-child { border-top: 0; }
</style>
