<script setup lang="ts">
import { computed, reactive, ref, watch } from 'vue';
import { useRouter } from 'vue-router';
import { api } from '@/api/client';
import type { Beitragsgruppe, BeitragsgruppeEingabe, BeitragsgruppeMitglied } from '@/api/types';
import { fmtEuro, fmtTag, fmtZahl } from '@/format';
import { useAuthStore } from '@/stores/auth';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';

/** Beitragsgruppen (Verwaltung): Liste, neue Gruppe, Bearbeiten/Inaktivsetzen und die zugeordneten Mitglieder einer Gruppe. */
const props = defineProps<{ id?: string }>();
const auth = useAuthStore();
const router = useRouter();
const darf = computed(() => auth.hat('mitglieder.bearbeiten') || auth.hat('beitraege.bearbeiten'));

const gruppen = ref<Beitragsgruppe[]>([]);
const fehler = ref('');
const meldung = ref('');
const zeigeInaktive = ref(false);
const neuOffen = ref(false);
const leer = (): BeitragsgruppeEingabe => ({ name: '', jahresbeitrag: 0, sollstunden: 0, stundensatz: 0, aktiv: true });
const neu = reactive(leer());

const gewaehlt = computed(() => gruppen.value.find((g) => g.id === props.id) ?? null);
const form = reactive(leer());
const mitglieder = ref<BeitragsgruppeMitglied[]>([]);
const alleMitglieder = ref(false);
const suche = ref('');
const sichtbar = computed(() => gruppen.value.filter((g) => g.aktiv || zeigeInaktive.value || g.id === props.id));
const gefiltert = computed(() => {
  const s = suche.value.trim().toLowerCase();
  return s ? mitglieder.value.filter((m) => `${m.name} ${m.mitgliedsnummer} ${m.ort ?? ''}`.toLowerCase().includes(s)) : mitglieder.value;
});
const summe = computed(() => (gewaehlt.value ? gewaehlt.value.mitglieder * gewaehlt.value.jahresbeitrag : 0));

async function laden() {
  try {
    gruppen.value = await api.beitragsgruppen();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function ladeMitglieder() {
  if (!props.id) return;
  try {
    mitglieder.value = await api.beitragsgruppeMitglieder(props.id, alleMitglieder.value);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

watch(() => props.id, async () => {
  meldung.value = '';
  if (gruppen.value.length === 0) await laden();
  const g = gewaehlt.value;
  if (g) Object.assign(form, { name: g.name, jahresbeitrag: g.jahresbeitrag, sollstunden: g.sollstunden, stundensatz: g.stundensatz, aktiv: g.aktiv });
  mitglieder.value = [];
  await ladeMitglieder();
}, { immediate: true });
watch(alleMitglieder, ladeMitglieder);

function zahlen(g: BeitragsgruppeEingabe): BeitragsgruppeEingabe {
  return { name: g.name.trim(), jahresbeitrag: Number(g.jahresbeitrag) || 0, sollstunden: Number(g.sollstunden) || 0, stundensatz: Number(g.stundensatz) || 0, aktiv: g.aktiv };
}

async function anlegen() {
  fehler.value = '';
  try {
    const r = await api.beitragsgruppeAnlegen(zahlen(neu));
    meldung.value = `Beitragsgruppe „${neu.name}“ angelegt.`;
    Object.assign(neu, leer());
    neuOffen.value = false;
    await laden();
    await router.push(`/verwaltung/beitragsgruppen/${r.id}`);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function speichern(aktiv = form.aktiv) {
  if (!props.id) return;
  fehler.value = '';
  try {
    await api.beitragsgruppeAendern(props.id, { ...zahlen(form), aktiv });
    form.aktiv = aktiv;
    meldung.value = aktiv === gewaehlt.value?.aktiv ? 'Gespeichert.' : aktiv ? 'Beitragsgruppe wieder aktiv.' : 'Beitragsgruppe inaktiv gesetzt.';
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

function inaktivSetzen() {
  const g = gewaehlt.value;
  if (!g) return;
  const hinweis = g.mitglieder
    ? `\n\n${g.mitglieder} aktive Mitglieder sind noch zugeordnet. Sie behalten die Gruppe (und den Beitrag), bis sie umgestellt werden.`
    : '';
  if (window.confirm(`„${g.name}“ inaktiv setzen? Sie kann dann keinem Mitglied mehr neu zugeordnet werden.${hinweis}`)) void speichern(false);
}
</script>

<template>
  <div class="container">
    <div class="row" style="margin-bottom: .75rem">
      <h1 style="margin: 0; border: 0">Beitragsgruppen<SeitenKnoepfe /></h1>
      <span class="spacer"></span>
      <button v-if="darf" class="btn" type="button" @click="neuOffen = !neuOffen">Neue Beitragsgruppe</button>
    </div>
    <p class="small muted">Die Beitragsgruppe bestimmt den Jahresbeitrag im Beitragslauf und die Sollstunden für Arbeitsdienste
      (nicht geleistete Stunden × Stundensatz). Inaktive Gruppen können nicht mehr neu zugeordnet werden.</p>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>

    <form v-if="neuOffen" class="card" style="margin-bottom: 1rem" @submit.prevent="anlegen">
      <h3 style="margin-top: 0">Neue Beitragsgruppe</h3>
      <div class="fields">
        <div class="field"><label for="nn">Name</label><input id="nn" v-model="neu.name" required maxlength="100" placeholder="z. B. Studierende" /></div>
        <div class="field"><label for="nb">Jahresbeitrag (€)</label><input id="nb" v-model.number="neu.jahresbeitrag" type="number" step="0.01" min="0" required /></div>
        <div class="field"><label for="ns">Sollstunden / Jahr</label><input id="ns" v-model.number="neu.sollstunden" type="number" step="0.5" min="0" /></div>
        <div class="field"><label for="nr">Ersatz je Fehlstunde (€)</label><input id="nr" v-model.number="neu.stundensatz" type="number" step="0.01" min="0" /></div>
      </div>
      <div class="row">
        <button class="btn small" type="submit">Anlegen</button>
        <button class="btn secondary small" type="button" @click="neuOffen = false">Abbrechen</button>
      </div>
    </form>

    <div class="row" style="margin-bottom: .5rem">
      <label class="check"><input v-model="zeigeInaktive" type="checkbox" /> inaktive anzeigen</label>
    </div>
    <div class="table-wrap" style="margin-bottom: 1.25rem">
      <table>
        <thead>
          <tr><th>Beitragsgruppe</th><th class="zahl">Jahresbeitrag</th><th class="zahl">Sollstunden</th><th class="zahl">je Fehlstunde</th>
            <th class="zahl">Mitglieder (aktiv)</th><th>Status</th></tr>
        </thead>
        <tbody>
          <tr v-for="g in sichtbar" :key="g.id" class="klickbar" :class="{ gewaehlt: g.id === id }" :style="g.aktiv ? '' : 'color: var(--muted)'"
            @click="router.push(`/verwaltung/beitragsgruppen/${g.id}`)">
            <td><strong>{{ g.name }}</strong></td>
            <td class="zahl">{{ fmtEuro(g.jahresbeitrag) }}</td>
            <td class="zahl">{{ g.sollstunden ? fmtZahl(g.sollstunden) : '–' }}</td>
            <td class="zahl">{{ g.stundensatz ? fmtEuro(g.stundensatz) : '–' }}</td>
            <td class="zahl">{{ g.mitglieder }}<span v-if="g.gesamt > g.mitglieder" class="small muted"> / {{ g.gesamt }}</span></td>
            <td><span class="tag" :class="g.aktiv ? 'ok' : ''">{{ g.aktiv ? 'aktiv' : 'inaktiv' }}</span></td>
          </tr>
          <tr v-if="sichtbar.length === 0"><td colspan="6" class="muted">Keine Beitragsgruppen.</td></tr>
        </tbody>
      </table>
    </div>

    <template v-if="gewaehlt">
      <div class="card" style="margin-bottom: 1rem">
        <div class="row" style="justify-content: space-between">
          <h2 style="margin: 0">{{ gewaehlt.name }} <span class="tag" :class="gewaehlt.aktiv ? 'ok' : ''">{{ gewaehlt.aktiv ? 'aktiv' : 'inaktiv' }}</span></h2>
          <RouterLink to="/verwaltung/beitragsgruppen" class="link small">schließen</RouterLink>
        </div>
        <p class="small muted">{{ gewaehlt.mitglieder }} aktive Mitglieder · Beitragsvolumen {{ fmtEuro(summe) }} im Jahr</p>
        <form v-if="darf" @submit.prevent="speichern()">
          <div class="fields">
            <div class="field"><label for="gn">Name</label><input id="gn" v-model="form.name" required maxlength="100" /></div>
            <div class="field"><label for="gb">Jahresbeitrag (€)</label><input id="gb" v-model.number="form.jahresbeitrag" type="number" step="0.01" min="0" required /></div>
            <div class="field"><label for="gs">Sollstunden / Jahr</label><input id="gs" v-model.number="form.sollstunden" type="number" step="0.5" min="0" /></div>
            <div class="field"><label for="gr">Ersatz je Fehlstunde (€)</label><input id="gr" v-model.number="form.stundensatz" type="number" step="0.01" min="0" /></div>
          </div>
          <p class="small muted">Geänderte Beträge gelten ab dem nächsten Beitragslauf; bereits angelegte Forderungen bleiben unverändert.</p>
          <div class="row">
            <button class="btn small" type="submit">Speichern</button>
            <span class="spacer"></span>
            <button v-if="gewaehlt.aktiv" class="btn secondary small" type="button" @click="inaktivSetzen">Inaktiv setzen</button>
            <button v-else class="btn secondary small" type="button" @click="speichern(true)">Wieder aktivieren</button>
          </div>
        </form>
      </div>

      <div class="row" style="margin-bottom: .5rem">
        <h3 style="margin: 0">Zugeordnete Mitglieder</h3>
        <span class="spacer"></span>
        <input v-model="suche" placeholder="Name, Nummer oder Ort" style="max-width: 16rem" />
        <label class="check"><input v-model="alleMitglieder" type="checkbox" /> auch ausgetretene</label>
      </div>
      <div class="table-wrap">
        <table>
          <thead><tr><th class="zahl">Nr.</th><th>Name</th><th>Ort</th><th>Eintritt</th><th>Austritt</th></tr></thead>
          <tbody>
            <tr v-for="m in gefiltert" :key="m.id" class="klickbar" :style="m.aktiv ? '' : 'color: var(--muted)'" @click="router.push(`/mitglieder/${m.id}`)">
              <td class="zahl">{{ m.mitgliedsnummer }}</td>
              <td><strong>{{ m.name }}</strong></td>
              <td>{{ m.ort }}</td>
              <td>{{ fmtTag(m.eintritt) }}</td>
              <td>{{ m.austritt ? fmtTag(m.austritt) : '' }}</td>
            </tr>
            <tr v-if="gefiltert.length === 0"><td colspan="5" class="muted">Keine Mitglieder zugeordnet.</td></tr>
          </tbody>
        </table>
      </div>
      <p class="small muted">{{ gefiltert.length }} Mitglieder. Umstellen auf eine andere Beitragsgruppe im jeweiligen Mitglied.</p>
    </template>
  </div>
</template>
