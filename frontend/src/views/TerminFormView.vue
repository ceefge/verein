<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { api } from '@/api/client';
import type { Gruppe, TerminEingabe } from '@/api/types';
import { endeNichtVorBeginn, fromLocalInput, KATEGORIE_FARBEN, toLocalInput } from '@/format';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';

const props = defineProps<{ id?: string }>();
const router = useRouter();
const route = useRoute();
const gruppen = ref<Gruppe[]>([]);
const fehler = ref('');
const laeuft = ref(false);
// Bearbeiten: Serientermin (Anzahl dieser + anstehende) bzw. einzelner Termin, der zur Serie werden kann.
const serieAnstehend = ref(0);
const istSerie = ref(false);
const geladen = ref(!props.id);
const umfang = ref<'Termin' | 'Serie'>(route.query.umfang === 'serie' ? 'Serie' : 'Termin');
const serieInfo = computed(() => serieAnstehend.value === 1 ? 'nur noch dieser Termin steht an' : `dieser und ${serieAnstehend.value - 1} weitere anstehende`);

// Formularwerte in Vereinszeit (datetime-local), beim Speichern in ISO umgerechnet.
const morgen = new Date(Date.now() + 86400_000);
morgen.setHours(18, 0, 0, 0);
const f = reactive({
  titel: '',
  beschreibung: '',
  ort: '',
  beginn: toLocalInput(morgen.toISOString()),
  ende: toLocalInput(new Date(morgen.getTime() + 2 * 3600_000).toISOString()),
  ganztags: false,
  kategorie: '',
  sichtbarkeit: 'Mitglieder' as TerminEingabe['sichtbarkeit'],
  gruppeId: null as string | null,
  anmeldungMoeglich: false,
  teilnehmerlimit: null as number | null,
  anmeldeschluss: '',
  abgesagt: false,
  version: 0,
  serie: false,
  intervallWochen: 1,
  serieBis: '',
});

// Das Ende liegt nie vor dem Beginn: sonst wird es auf den Beginn gesetzt. Beim Beginn sofort, beim Ende erst nach der
// Eingabe (change), damit halb getippte Werte nicht überschrieben werden.
function endeKorrigieren() {
  f.ende = endeNichtVorBeginn(f.beginn, f.ende, f.ganztags);
}
watch(() => [f.beginn, f.ganztags], endeKorrigieren);

onMounted(async () => {
  try {
    gruppen.value = await api.gruppen();
    if (props.id) {
      const t = await api.termin(props.id);
      Object.assign(f, {
        titel: t.titel, beschreibung: t.beschreibung, ort: t.ort, beginn: toLocalInput(t.beginn), ende: toLocalInput(t.ende),
        ganztags: t.ganztags, kategorie: t.kategorie, sichtbarkeit: t.sichtbarkeit, gruppeId: t.gruppeId,
        anmeldungMoeglich: t.anmeldungMoeglich, teilnehmerlimit: t.teilnehmerlimit,
        anmeldeschluss: t.anmeldeschluss ? toLocalInput(t.anmeldeschluss) : '', abgesagt: t.abgesagt, version: t.version,
      });
      istSerie.value = !!t.serieId;
      serieAnstehend.value = t.serieAnstehend;
      geladen.value = true;
    }
  } catch (e) {
    fehler.value = (e as Error).message;
  }
});

async function speichern() {
  fehler.value = '';
  laeuft.value = true;
  const eingabe: TerminEingabe = {
    titel: f.titel, beschreibung: f.beschreibung, ort: f.ort,
    beginn: fromLocalInput(f.ganztags ? `${f.beginn.slice(0, 10)}T00:00` : f.beginn),
    ende: fromLocalInput(f.ganztags ? `${f.ende.slice(0, 10)}T23:59` : f.ende),
    ganztags: f.ganztags, kategorie: f.kategorie, sichtbarkeit: f.sichtbarkeit,
    gruppeId: f.sichtbarkeit === 'Gruppe' ? f.gruppeId : null,
    anmeldungMoeglich: f.anmeldungMoeglich,
    teilnehmerlimit: f.anmeldungMoeglich && f.teilnehmerlimit ? Number(f.teilnehmerlimit) : null,
    anmeldeschluss: f.anmeldungMoeglich && f.anmeldeschluss ? fromLocalInput(f.anmeldeschluss) : null,
    abgesagt: f.abgesagt, version: f.version,
    serie: !istSerie.value && f.serie && f.serieBis ? { intervallWochen: Number(f.intervallWochen), bis: f.serieBis } : null,
    umfang: istSerie.value ? umfang.value : undefined,
  };
  try {
    if (props.id) {
      await api.terminAendern(props.id, eingabe);
      await router.push(`/termine/${props.id}`);
    } else {
      const r = await api.terminAnlegen(eingabe);
      await router.push(`/termine/${r.id}`);
    }
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}
</script>

<template>
  <div class="container medium">
    <h1>{{ props.id ? 'Termin bearbeiten' : 'Neuer Termin' }}<SeitenKnoepfe /></h1>
    <form class="card" @submit.prevent="speichern">
      <div class="field">
        <label for="titel">Titel</label>
        <input id="titel" v-model="f.titel" maxlength="200" required />
      </div>
      <div class="fields">
        <div class="field">
          <label for="kat">Kategorie</label>
          <select id="kat" v-model="f.kategorie">
            <option value="">–</option>
            <option v-for="(_, name) in KATEGORIE_FARBEN" :key="name" :value="name">{{ name }}</option>
          </select>
        </div>
        <div class="field">
          <label for="ort">Ort</label>
          <input id="ort" v-model="f.ort" maxlength="200" />
        </div>
      </div>
      <label class="check field"><input v-model="f.ganztags" type="checkbox" /> ganztägig</label>
      <div class="fields">
        <div class="field">
          <label for="beginn">Beginn</label>
          <input v-if="!f.ganztags" id="beginn" v-model="f.beginn" type="datetime-local" required />
          <input v-else id="beginn" :value="f.beginn.slice(0, 10)" type="date" required @input="f.beginn = ($event.target as HTMLInputElement).value + 'T00:00'" />
        </div>
        <div class="field">
          <label for="ende">Ende</label>
          <input v-if="!f.ganztags" id="ende" v-model="f.ende" type="datetime-local" required @change="endeKorrigieren" />
          <input v-else id="ende" :value="f.ende.slice(0, 10)" type="date" required @input="f.ende = ($event.target as HTMLInputElement).value + 'T23:59'" @change="endeKorrigieren" />
        </div>
      </div>
      <div class="field">
        <label for="beschr">Beschreibung</label>
        <textarea id="beschr" v-model="f.beschreibung" rows="4"></textarea>
      </div>

      <h2>Sichtbarkeit</h2>
      <div class="fields">
        <div class="field">
          <label for="sicht">Für wen?</label>
          <select id="sicht" v-model="f.sichtbarkeit">
            <option value="Mitglieder">Alle Mitglieder</option>
            <option value="Gruppe">Nur eine Gruppe</option>
          </select>
        </div>
        <div v-if="f.sichtbarkeit === 'Gruppe'" class="field">
          <label for="gruppe">Gruppe</label>
          <select id="gruppe" v-model="f.gruppeId" required>
            <option v-for="g in gruppen" :key="g.id" :value="g.id">{{ g.name }}</option>
          </select>
        </div>
      </div>

      <h2>Anmeldung</h2>
      <label class="check field"><input v-model="f.anmeldungMoeglich" type="checkbox" /> Teilnehmer melden sich an</label>
      <div v-if="f.anmeldungMoeglich" class="fields">
        <div class="field">
          <label for="limit">Teilnehmerlimit (leer = unbegrenzt)</label>
          <input id="limit" v-model.number="f.teilnehmerlimit" type="number" min="1" />
        </div>
        <div class="field">
          <label for="schluss">Anmeldeschluss (optional)</label>
          <input id="schluss" v-model="f.anmeldeschluss" type="datetime-local" />
        </div>
      </div>

      <template v-if="props.id && istSerie">
        <h2>Serientermin</h2>
        <fieldset class="field umfang">
          <legend class="small">Änderungen übernehmen für</legend>
          <label class="check"><input v-model="umfang" type="radio" value="Termin" /> nur diesen Termin</label>
          <label class="check"><input v-model="umfang" type="radio" value="Serie" /> die ganze Serie ({{ serieInfo }})</label>
        </fieldset>
        <p class="small muted">
          <template v-if="umfang === 'Serie'">
            Titel, Ort, Beschreibung, Sichtbarkeit und Anmeldung gelten für alle anstehenden Termine der Serie. Eine geänderte Zeit wird
            übertragen (z. B. eine Stunde später oder einen Tag früher), die Dauer und der Vorlauf des Anmeldeschlusses ebenso. Vergangene
            Termine bleiben unverändert, einzeln abgesagte bleiben abgesagt.
          </template>
          <template v-else>Nur dieser Termin wird geändert; er bleibt Teil der Serie.</template>
        </p>
      </template>

      <template v-if="geladen && !istSerie">
        <h2>Wiederholung</h2>
        <label class="check field"><input v-model="f.serie" type="checkbox" /> {{ props.id ? 'In Serientermin umwandeln (wöchentlich)' : 'Serientermin (wöchentlich)' }}</label>
        <div v-if="f.serie" class="fields">
          <div class="field">
            <label for="intervall">Alle … Wochen</label>
            <input id="intervall" v-model.number="f.intervallWochen" type="number" min="1" max="8" />
          </div>
          <div class="field">
            <label for="bis">Bis einschließlich</label>
            <input id="bis" v-model="f.serieBis" type="date" required />
          </div>
        </div>
        <p v-if="f.serie" class="small muted">
          <template v-if="props.id">Dieser Termin wird der erste der Serie; die weiteren werden mit denselben Angaben angelegt. </template>
          Die Termine werden einzeln angelegt (höchstens ein Jahr) und lassen sich danach einzeln oder als ganze Serie ändern.
        </p>
      </template>
      <label v-if="props.id" class="check field"><input v-model="f.abgesagt" type="checkbox" /> abgesagt</label>

      <div v-if="fehler" class="alert error">{{ fehler }}</div>
      <div class="row">
        <button class="btn" type="submit" :disabled="laeuft">{{ props.id && istSerie && umfang === 'Serie' ? `Für ${serieAnstehend} Termine speichern` : props.id && f.serie && f.serieBis ? 'Speichern und Serie anlegen' : 'Speichern' }}</button>
        <RouterLink :to="props.id ? `/termine/${props.id}` : '/termine'" class="btn secondary">Abbrechen</RouterLink>
      </div>
    </form>
  </div>
</template>

<style scoped>
.umfang { border: 0; padding: 0; margin: 0 0 .5rem; display: grid; gap: .3rem; }
.umfang legend { margin-bottom: .3rem; }
</style>
