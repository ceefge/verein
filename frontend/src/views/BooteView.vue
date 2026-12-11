<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { api, herunterladen } from '@/api/client';
import type { Boot, BootKurz } from '@/api/types';
import BootBild from '@/components/BootBild.vue';
import BootFormular from '@/components/BootFormular.vue';
import BootKnopf from '@/components/BootKnopf.vue';
import FremdbootListe from '@/components/FremdbootListe.vue';
import { fmtZahl } from '@/format';
import { useAuthStore } from '@/stores/auth';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';

/**
 * Alle Boote der Mitglieder und des Vereins – auch die, die nicht auf einem Vereinsplatz liegen (eigene Marina, Trailer,
 * zu Hause). Plätze und Belegung bleiben unter „Hafen“.
 */
const auth = useAuthStore();
const route = useRoute();
const router = useRouter();
const darf = computed(() => auth.hat('boote.bearbeiten'));
/** Alle Bootsdaten nur mit „Boote lesen“; sonst Grundansicht (Name, Länge, Eigner, Bild). */
const voll = computed(() => auth.hat('boote.lesen'));
const kurzListe = ref<BootKurz[]>([]);
const fehler = ref('');
const meldung = ref('');

const bootSuche = ref('');
const boote = ref<Boot[]>([]);
const bootSortierung = ref<'eigner' | 'boot'>('eigner');
/** Liegeort: alle, mit Vereinsplatz (Hafen, Halle, Außenbereich) oder ohne (liegt woanders). */
const liegt = ref<'alle' | 'verein' | 'woanders'>((route.query.liegt as 'verein' | 'woanders') ?? 'alle');
watch(liegt, (l) => void router.replace({ query: { ...route.query, liegt: l === 'alle' ? undefined : l } }));
const nurVerein = ref(false);
const deVergleich = new Intl.Collator('de').compare;
/** Sortiert nach Eigner (gruppiert) oder Bootsname; „ersterDesEigners“ für die Gruppenanzeige. */
const bootListe = computed(() => {
  const liste = boote.value.filter((b) => (liegt.value === 'alle' || (liegt.value === 'verein') === (b.plaetze.length > 0)) && (!nurVerein.value || b.vereinsboot));
  const nachname = (n: string) => n.split(' ').slice(-1)[0] ?? n;
  liste.sort((a, b) => bootSortierung.value === 'boot'
    ? deVergleich(a.name, b.name)
    : deVergleich(nachname(a.eigner), nachname(b.eigner)) || deVergleich(a.eigner, b.eigner) || deVergleich(a.name, b.name));
  return liste.map((b, i) => ({ ...b, ersterDesEigners: bootSortierung.value === 'boot' || i === 0 || liste[i - 1]!.eignerId !== b.eignerId,
    anzahlDesEigners: liste.filter((x) => x.eignerId === b.eignerId).length }));
});
const eignerAnzahl = computed(() => new Set(boote.value.filter((b) => b.eignerId).map((b) => b.eignerId)).size);
const ohnePlatz = computed(() => boote.value.filter((b) => b.plaetze.length === 0).length);
const vereinsboote = computed(() => boote.value.filter((b) => b.vereinsboot).length);

async function bootslistePdf() {
  try {
    herunterladen(await api.bootslistePdf(bootSortierung.value), 'Bootsliste.pdf');
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}
const bootForm = reactive<{ offen: boolean; id: string | null; boot: Boot | null }>({ offen: false, id: null, boot: null });
let bootTimer: ReturnType<typeof setTimeout> | undefined;

async function ladeBoote() {
  try {
    if (voll.value) boote.value = await api.boote(bootSuche.value);
    else kurzListe.value = await api.booteUebersicht(bootSuche.value);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

watch(bootSuche, () => {
  clearTimeout(bootTimer);
  bootTimer = setTimeout(ladeBoote, 250);
});

function bootBearbeiten(b: Boot | null) {
  Object.assign(bootForm, { offen: true, id: b?.id ?? null, boot: b });
}

async function bootGespeichert(name: string) {
  fehler.value = '';
  meldung.value = `Boot „${name}“ gespeichert.`;
  bootForm.offen = false;
  await ladeBoote();
}

onMounted(ladeBoote);
</script>

<template>
  <div class="container">
    <h1>Boote<SeitenKnoepfe /></h1>
    <p v-if="auth.hat('versicherung.pruefen')" class="small" style="margin-top: -.5rem">
      <RouterLink to="/boote/haftpflicht">Haftpflicht der Lieger prüfen und erinnern →</RouterLink></p>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>
    <FremdbootListe />
    <template v-if="voll">
    <div class="row" style="margin-bottom: .75rem">
      <input v-model="bootSuche" placeholder="Boot, Typ oder Eigner suchen" style="max-width: 20rem" />
      <select v-model="bootSortierung" style="width: auto" aria-label="Sortierung">
        <option value="eigner">nach Eigner</option><option value="boot">nach Bootsname</option>
      </select>
      <select v-model="liegt" style="width: auto" aria-label="Liegeort">
        <option value="alle">alle Liegeorte</option>
        <option value="verein">mit Vereinsplatz</option>
        <option value="woanders">ohne Vereinsplatz</option>
      </select>
      <label class="check"><input v-model="nurVerein" type="checkbox" /> nur Vereinsboote</label>
      <span class="small muted">{{ boote.length }} Boote · {{ eignerAnzahl }} Eigner · {{ vereinsboote }} Vereinsboote · {{ ohnePlatz }} ohne Vereinsplatz</span>
      <span class="spacer"></span>
      <button type="button" class="btn secondary small" @click="bootslistePdf">Bootsliste (PDF)</button>
      <button v-if="darf" type="button" class="btn small" @click="bootBearbeiten(null)">Neues Boot</button>
    </div>
    <BootFormular v-if="bootForm.offen" :key="bootForm.id ?? 'neu'" :boot="bootForm.boot"
      @gespeichert="bootGespeichert" @abbrechen="bootForm.offen = false" />
    <div class="table-wrap">
      <table>
        <thead>
          <tr v-if="bootSortierung === 'eigner'"><th>Eigner</th><th>Boot</th><th>Typ</th><th class="zahl">L × B × T (m)</th><th>Liegt</th><th title="Historie &amp; Kommentare">K</th></tr>
          <tr v-else><th>Boot</th><th>Typ</th><th class="zahl">L × B × T (m)</th><th>Eigner</th><th>Liegt</th><th title="Historie &amp; Kommentare">K</th></tr>
        </thead>
        <tbody>
          <tr v-for="b in bootListe" :key="b.id" class="klickbar" :class="{ 'gruppe-start': bootSortierung === 'eigner' && b.ersterDesEigners }"
            title="Boot öffnen" @click="router.push(`/boote/${b.id}`)">
            <td v-if="bootSortierung === 'eigner'">
              <template v-if="b.ersterDesEigners">
                <RouterLink v-if="b.eignerId" :to="`/mitglieder/${b.eignerId}?tab=hafen`" @click.stop><strong>{{ b.eigner }}</strong></RouterLink>
                <strong v-else>Verein</strong>
                <div v-if="b.anzahlDesEigners > 1" class="small muted">{{ b.anzahlDesEigners }} Boote</div>
              </template>
            </td>
            <td><BootBild :bild-id="b.hauptbildId" :groesse="34" style="margin-right: .45rem" /><strong>{{ b.name }}</strong><span v-if="b.vereinsboot" class="tag" style="margin-left: .3rem">Vereinsboot</span>
              <span v-if="b.offeneSchaeden" class="tag bad" style="margin-left: .3rem" :title="`${b.offeneSchaeden} offene Schadensmeldung(en)`">⚠ {{ b.offeneSchaeden }} Schaden</span>
              <div v-if="b.kennzeichen" class="small muted">{{ b.kennzeichen }}</div>
              <div v-if="b.vereinsboot && b.bootsleute.length" class="small muted">Bootsleute: {{ b.bootsleute.join(', ') }}</div></td>
            <td>{{ b.typ }}<span v-if="!b.kiel" class="tag" style="margin-left: .3rem">ohne Kiel</span></td>
            <td class="zahl">{{ fmtZahl(b.laenge) }} × {{ fmtZahl(b.breite) }} × {{ fmtZahl(b.tiefgang) }}</td>
            <td v-if="bootSortierung === 'boot'">
              <RouterLink v-if="b.eignerId" :to="`/mitglieder/${b.eignerId}?tab=hafen`" @click.stop>{{ b.eigner }}</RouterLink><template v-else>Verein</template></td>
            <td><span v-for="p in b.plaetze" :key="p" class="tag">{{ p }}</span><template v-if="b.plaetze.length === 0"><span v-if="b.liegeort" class="small">{{ b.liegeort }}</span><span v-else class="small muted">kein Vereinsplatz</span></template>
              <div v-else-if="b.liegeort" class="small muted">{{ b.liegeort }}</div></td>
            <td @click.stop><BootKnopf :boot-id="b.id" :name="b.name" :anzahl="b.notizen" /></td>
          </tr>
          <tr v-if="bootListe.length === 0"><td colspan="6" class="muted">Keine Boote gefunden.</td></tr>
        </tbody>
      </table>
    </div>
    </template>

    <!-- Grundansicht für alle Mitglieder -->
    <template v-else>
      <div class="row" style="margin-bottom: .75rem">
        <input v-model="bootSuche" placeholder="Boot oder Eigner suchen" style="max-width: 20rem" />
        <span class="small muted">{{ kurzListe.length }} Boote</span>
      </div>
      <div class="table-wrap">
        <table>
          <thead><tr><th></th><th>Boot</th><th class="zahl">Länge (m)</th><th>Eigner</th></tr></thead>
          <tbody>
            <tr v-for="b in kurzListe" :key="b.id" class="klickbar" title="Boot öffnen" @click="router.push(`/boote/${b.id}`)">
              <td style="width: 1%"><BootBild :bild-id="b.hauptbildId" /></td>
              <td><strong>{{ b.name }}</strong><span v-if="b.vereinsboot" class="tag" style="margin-left: .3rem">Vereinsboot</span></td>
              <td class="zahl">{{ fmtZahl(b.laenge) }}</td>
              <td>{{ b.eigner }}</td>
            </tr>
            <tr v-if="kurzListe.length === 0"><td colspan="4" class="muted">Keine Boote gefunden.</td></tr>
          </tbody>
        </table>
      </div>
    </template>
  </div>
</template>
