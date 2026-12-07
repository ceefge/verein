<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { api, herunterladen } from '@/api/client';
import type { Einsatz, KontoZeile, ZettelKurz } from '@/api/types';
import DiensteListe from '@/components/DiensteListe.vue';
import MitgliedStunden from '@/components/MitgliedStunden.vue';
import { fmtEuro, fmtRelativ, fmtTag, fmtZahl } from '@/format';
import { useAuthStore } from '@/stores/auth';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';

const auth = useAuthStore();
const route = useRoute();
const router = useRouter();
const pruefer = computed(() => auth.hat('arbeitsstunden.bestaetigen'));
// Stundenzettel zentral eingeben: Geschäftsstelle, Vorstand, Admin.
const zettelRecht = computed(() => auth.hat('arbeitsstunden.stundenzettel'));
const uebersicht = computed(() => pruefer.value || zettelRecht.value);
// Wer einlädt, prüft die Stunden zu seinen Arbeitsdiensten.
const einlader = computed(() => pruefer.value || auth.hat('arbeitsdienst.einladen'));
const fehler = ref('');
const meldung = ref('');

const tab = computed({
  get: () => {
    const t = route.query.tab as string;
    if (uebersicht.value && t === 'uebersicht') return t;
    if (zettelRecht.value && t === 'zettel') return t;
    // Ohne eigene Mitgliedschaft (z. B. Geschäftsstelle) direkt zu den Stundenzetteln.
    if (!t && zettelRecht.value && !auth.konto?.mitgliedId) return 'zettel';
    if (einlader.value && t === 'pruefen') return t;
    if (t === 'mein' && auth.konto?.mitgliedId) return t;
    return 'dienste';
  },
  set: (t: string) => void router.replace({ query: { tab: t } }),
});

// ---------- Zu prüfen ----------
const offen = ref<Einsatz[]>([]);
const ablehnen = reactive({ id: '', grund: '' });

async function ladeOffen() {
  if (!einlader.value) return;
  offen.value = await api.stundenOffen().catch(() => []);
}

async function pruefen(e: Einsatz, ok: boolean) {
  fehler.value = '';
  try {
    await api.stundenPruefen(e.id, ok, ok ? '' : ablehnen.grund);
    meldung.value = `${fmtZahl(e.stunden)} Std. von ${e.name} ${ok ? 'bestätigt' : 'abgelehnt'}.`;
    ablehnen.id = '';
    ablehnen.grund = '';
    await ladeOffen();
  } catch (err) {
    fehler.value = (err as Error).message;
  }
}

async function alleBestaetigen() {
  for (const e of [...offen.value]) {
    await api.stundenPruefen(e.id, true, '').catch(() => {});
  }
  meldung.value = 'Alle bestätigt.';
  await ladeOffen();
}

// ---------- Übersicht ----------
const jahr = ref(new Date().getFullYear());
const suche = ref('');
const nurFehl = ref(false);
const konten = ref<KontoZeile[]>([]);
const summe = computed(() => ({
  soll: konten.value.reduce((a, k) => a + k.soll, 0),
  ist: konten.value.reduce((a, k) => a + Math.min(k.bestaetigt, k.soll || k.bestaetigt), 0),
  fehl: konten.value.reduce((a, k) => a + k.fehlstunden, 0),
  ersatz: konten.value.reduce((a, k) => a + k.ersatzbetrag, 0),
  erfuellt: konten.value.filter((k) => k.soll > 0 && k.fehlstunden === 0).length,
  pflichtig: konten.value.filter((k) => k.soll > 0).length,
}));
let timer: ReturnType<typeof setTimeout> | undefined;

async function ladeKonten() {
  if (!uebersicht.value) return;
  try {
    konten.value = await api.stundenKonten(jahr.value, suche.value, nurFehl.value);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

// ---------- Stundenzettel ----------
const zettelJahr = ref(new Date().getFullYear());
const zettel = ref<ZettelKurz[]>([]);
const zettelSumme = computed(() => zettel.value.reduce((a, z) => a + z.stunden, 0));

async function ladeZettel() {
  if (!zettelRecht.value) return;
  try {
    zettel.value = await api.zettelListe(zettelJahr.value);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function zettelPdf() {
  try {
    herunterladen(await api.zettelListePdf(zettelJahr.value), `Stundenzettel-${zettelJahr.value}.pdf`);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

watch(zettelJahr, ladeZettel);
watch([jahr, nurFehl], ladeKonten);
watch(suche, () => {
  clearTimeout(timer);
  timer = setTimeout(ladeKonten, 250);
});

onMounted(() => Promise.all([ladeOffen(), ladeKonten(), ladeZettel()]));
</script>

<template>
  <div class="container">
    <h1>Arbeitsstunden<SeitenKnoepfe /></h1>
    <nav class="tabs">
      <button type="button" :class="{ aktiv: tab === 'dienste' }" @click="tab = 'dienste'">Arbeitsdienste</button>
      <button v-if="auth.konto?.mitgliedId" type="button" :class="{ aktiv: tab === 'mein' }" @click="tab = 'mein'">Meine Stunden</button>
      <button v-if="einlader" type="button" :class="{ aktiv: tab === 'pruefen' }" @click="tab = 'pruefen'">Zu prüfen<span class="zahl">{{ offen.length }}</span></button>
      <button v-if="zettelRecht" type="button" :class="{ aktiv: tab === 'zettel' }" @click="tab = 'zettel'">Stundenzettel</button>
      <button v-if="uebersicht" type="button" :class="{ aktiv: tab === 'uebersicht' }" @click="tab = 'uebersicht'">Übersicht</button>
    </nav>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>

    <DiensteListe v-if="tab === 'dienste'" />
    <MitgliedStunden v-if="tab === 'mein'" mitglied-id="ich" />

    <template v-if="tab === 'pruefen'">
      <div class="row" style="margin-bottom: .75rem">
        <p class="small muted" style="margin: 0">
          Eingereichte Stunden{{ pruefer ? '' : ' zu deinen Arbeitsdiensten' }}. Erst bestätigte Stunden zählen fürs Jahreskonto.
        </p>
        <span class="spacer"></span>
        <button v-if="offen.length > 1" class="btn secondary small" type="button" @click="alleBestaetigen">Alle bestätigen</button>
      </div>
      <div class="table-wrap">
        <table>
          <thead><tr><th>Datum</th><th>Mitglied</th><th>Tätigkeit</th><th class="zahl">Stunden</th><th></th></tr></thead>
          <tbody>
            <template v-for="e in offen" :key="e.id">
              <tr>
                <td>{{ fmtTag(e.datum) }}</td>
                <td><RouterLink :to="`/mitglieder/${e.mitgliedId}?tab=stunden`">{{ e.name }}</RouterLink></td>
                <td>{{ e.taetigkeit }}<div v-if="e.termin" class="small"><RouterLink :to="`/arbeitsstunden/dienst/${e.terminId}`">{{ e.termin }}</RouterLink></div></td>
                <td class="zahl">{{ fmtZahl(e.stunden) }}<div v-if="e.geplant && e.stunden > e.geplant" class="tag warn small" :title="`geplant: ${fmtZahl(e.geplant)} Std.`">+{{ fmtZahl(e.stunden - e.geplant) }} über Plan</div></td>
                <td class="zahl" style="white-space: nowrap">
                  <button class="btn small" type="button" @click="pruefen(e, true)">Bestätigen</button>
                  <button class="btn secondary small" type="button" style="margin-left: .3rem" @click="ablehnen.id = e.id">Ablehnen</button>
                </td>
              </tr>
              <tr v-if="ablehnen.id === e.id">
                <td colspan="5">
                  <form class="row" @submit.prevent="pruefen(e, false)">
                    <input v-model="ablehnen.grund" placeholder="Begründung (sieht das Mitglied)" required style="max-width: 28rem" />
                    <button class="btn danger small" type="submit">Ablehnen</button>
                    <button class="btn secondary small" type="button" @click="ablehnen.id = ''">Abbrechen</button>
                  </form>
                </td>
              </tr>
            </template>
            <tr v-if="offen.length === 0"><td colspan="5" class="muted">Nichts zu prüfen.</td></tr>
          </tbody>
        </table>
      </div>
    </template>

    <template v-if="tab === 'zettel'">
      <div class="row" style="margin-bottom: .75rem">
        <RouterLink class="btn" to="/arbeitsstunden/zettel/neu">+ Stundenzettel eingeben</RouterLink>
        <select v-model.number="zettelJahr" style="width: auto">
          <option v-for="j in [0, 1, 2].map((d) => new Date().getFullYear() - d)" :key="j" :value="j">{{ j }}</option>
        </select>
        <span class="small muted">{{ zettel.length }} Zettel · {{ fmtZahl(zettelSumme) }} Stunden</span>
        <span class="spacer"></span>
        <button type="button" class="btn secondary small" :disabled="zettel.length === 0" @click="zettelPdf">Liste {{ zettelJahr }} (PDF)</button>
      </div>
      <p class="small muted" style="margin-top: 0">
        Papier-Stundenzettel (z. B. Listen vom Arbeitsdienst) zentral abtippen. Die Stunden gelten damit als bestätigt und stehen im Jahreskonto der Mitglieder.
      </p>
      <div class="table-wrap">
        <table>
          <thead><tr><th>Datum</th><th>Bezeichnung</th><th class="zahl">Mitglieder</th><th class="zahl">Stunden</th><th>Eingegeben</th></tr></thead>
          <tbody>
            <tr v-for="z in zettel" :key="z.id" class="klickbar" @click="router.push(`/arbeitsstunden/zettel/${z.id}`)">
              <td>{{ fmtTag(z.datum) }}</td>
              <td>{{ z.bezeichnung }}<div v-if="z.termin && z.termin !== z.bezeichnung" class="small muted">Arbeitsdienst: {{ z.termin }}</div></td>
              <td class="zahl">{{ z.zeilen }}</td>
              <td class="zahl">{{ fmtZahl(z.stunden) }}</td>
              <td class="small">{{ z.erfasstVon ?? '' }} · {{ fmtRelativ(z.erfasstAm) }}</td>
            </tr>
            <tr v-if="zettel.length === 0"><td colspan="5" class="muted">Noch keine Stundenzettel {{ zettelJahr }}.</td></tr>
          </tbody>
        </table>
      </div>
    </template>

    <template v-if="tab === 'uebersicht'">
      <div class="row" style="margin-bottom: .75rem">
        <select v-model.number="jahr" style="width: auto">
          <option v-for="j in [0, 1, 2].map((d) => new Date().getFullYear() - d)" :key="j" :value="j">{{ j }}</option>
        </select>
        <input v-model="suche" placeholder="Name oder Nummer" style="max-width: 18rem" />
        <label class="check"><input v-model="nurFehl" type="checkbox" /> nur mit Fehlstunden</label>
      </div>
      <div class="kennzahlen">
        <div class="kennzahl"><div class="wert">{{ summe.erfuellt }} / {{ summe.pflichtig }}</div><div class="name">Soll erfüllt</div></div>
        <div class="kennzahl"><div class="wert">{{ fmtZahl(summe.ist) }} / {{ fmtZahl(summe.soll) }}</div><div class="name">Stunden (auf Soll angerechnet)</div></div>
        <div class="kennzahl"><div class="wert bad">{{ fmtZahl(summe.fehl) }}</div><div class="name">Fehlstunden</div></div>
        <div class="kennzahl"><div class="wert bad">{{ fmtEuro(summe.ersatz) }}</div><div class="name">Ersatz (Beitragslauf {{ jahr + 1 }})</div></div>
      </div>
      <div class="table-wrap">
        <table>
          <thead><tr><th>Nr.</th><th>Mitglied</th><th>Beitragsgruppe</th><th class="zahl">Soll</th><th class="zahl">bestätigt</th><th class="zahl">zu prüfen</th>
            <th class="zahl">fehlt</th><th class="zahl">Ersatz</th></tr></thead>
          <tbody>
            <tr v-for="k in konten" :key="k.mitgliedId" class="klickbar" @click="router.push(`/mitglieder/${k.mitgliedId}?tab=stunden`)">
              <td>{{ k.mitgliedsnummer }}</td>
              <td>{{ k.name }}</td>
              <td class="small">{{ k.beitragsgruppe }}</td>
              <td class="zahl">{{ fmtZahl(k.soll) }}</td>
              <td class="zahl">{{ fmtZahl(k.bestaetigt) }}</td>
              <td class="zahl">{{ k.offen ? fmtZahl(k.offen) : '' }}</td>
              <td class="zahl"><span v-if="k.fehlstunden" class="tag bad">{{ fmtZahl(k.fehlstunden) }}</span><span v-else-if="k.soll" class="tag ok">✓</span></td>
              <td class="zahl">{{ k.ersatzbetrag ? fmtEuro(k.ersatzbetrag) : '' }}</td>
            </tr>
            <tr v-if="konten.length === 0"><td colspan="8" class="muted">Keine Einträge.</td></tr>
          </tbody>
        </table>
      </div>
    </template>
  </div>
</template>
