<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import { api, herunterladen } from '@/api/client';
import type { EntwurfKurz, MahnungKurz, MeineRechnung, Soll } from '@/api/types';
import BelegAktionen from '@/components/BelegAktionen.vue';
import MitgliedAbrechnen from '@/components/MitgliedAbrechnen.vue';
import { useAuthStore } from '@/stores/auth';
import { fmtEuro, fmtTag, MAHN_STATUS, MAHNSTUFE, QUELLE_TEXT, RECHNUNG_STATUS, STATUS_KLASSE, STATUS_TEXT } from '@/format';

/** Forderungen und Zahlungen eines Mitglieds, je Jahr gruppiert. */
const props = defineProps<{ mitgliedId: string | 'ich'; mitgliedsnummer?: number }>();
const auth = useAuthStore();
const liste = ref<Soll[]>([]);
const rechnungen = ref<MeineRechnung[]>([]);
const entwuerfe = ref<EntwurfKurz[]>([]);
const mahnungen = ref<MahnungKurz[]>([]);
const fehler = ref('');
const meldung = ref('');
const laeuft = ref(false);
const kasse = computed(() => auth.hat('beitraege.bearbeiten') && props.mitgliedId !== 'ich');
const lesen = computed(() => auth.hat('beitraege.lesen') && props.mitgliedId !== 'ich');

const jahre = computed(() => {
  const m = new Map<number, Soll[]>();
  for (const s of liste.value) m.set(s.jahr, [...(m.get(s.jahr) ?? []), s]);
  return [...m.entries()].map(([jahr, posten]) => ({
    jahr,
    posten,
    soll: posten.filter((p) => p.status !== 'Storniert').reduce((a, p) => a + p.betrag, 0),
    bezahlt: posten.reduce((a, p) => a + p.bezahlt, 0),
  }));
});
const offen = computed(() => liste.value.filter((s) => s.status !== 'Storniert').reduce((a, s) => a + s.betrag - s.bezahlt, 0));

const echteId = computed(() => (props.mitgliedId === 'ich' ? auth.konto?.mitgliedId ?? '' : props.mitgliedId));

async function laden() {
  fehler.value = '';
  try {
    liste.value = await api.beitraegeMitglied(props.mitgliedId);
    const id = props.mitgliedId === 'ich' ? auth.konto?.mitgliedId : props.mitgliedId;
    rechnungen.value = id ? await api.rechnungenMitglied(id).catch(() => []) : [];
    mahnungen.value = id ? await api.mahnungenMitglied(id).catch(() => []) : [];
    entwuerfe.value = id && lesen.value ? await api.rechnungEntwuerfeMitglied(id).catch(() => []) : [];
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

watch(() => props.mitgliedId, laden, { immediate: true });

/** Rechnung bzw. Mahnung einzeln: erzeugen, prüfen, versenden – ohne den Umweg über die Listen. */
async function schritt(fn: () => Promise<unknown>, text: string) {
  laeuft.value = true;
  fehler.value = '';
  meldung.value = '';
  try {
    await fn();
    meldung.value = text;
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

function versendenFrage(was: string) {
  return window.confirm(`${was} jetzt versenden? Inhalt und Datum werden festgeschrieben (Mail, ohne Mailadresse Postversand).`);
}

async function rechnungVersenden(e: EntwurfKurz) {
  if (!versendenFrage(`${e.art === 'Liegeplatz' ? 'Liegeplatzrechnung' : 'Beitragsrechnung'} ${e.jahr}`)) return;
  await schritt(async () => {
    const r = await api.rechnungenVersenden({ ids: [e.id] });
    if (r.post.length) herunterladen(await api.rechnungenDruck({ ids: r.post }), 'Rechnung-Postversand.pdf');
  }, 'Rechnung versendet.');
}

async function mahnungVersenden(m: MahnungKurz) {
  if (!versendenFrage(MAHNSTUFE[m.stufe] ?? 'Mahnung')) return;
  await schritt(async () => {
    const r = await api.mahnVersenden({ ids: [m.id] });
    if (r.post.length) herunterladen(await api.mahnDruck(r.post), 'Mahnung-Postversand.pdf');
    if (r.entfallen) throw new Error('Die Mahnung entfiel – alle Posten sind inzwischen bezahlt.');
  }, `${MAHNSTUFE[m.stufe]} versendet.`);
}

async function zeigen(blob: Promise<Blob>) {
  try {
    window.open(URL.createObjectURL(await blob), '_blank');
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function pdf(r: MeineRechnung) {
  try {
    herunterladen(await api.rechnungPdf(r.id), `Rechnung-${r.nummer}.pdf`);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}
</script>

<template>
  <div>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>
    <div class="kennzahlen">
      <div class="kennzahl"><div class="wert" :class="offen > 0 ? 'bad' : 'ok'">{{ fmtEuro(offen) }}</div><div class="name">offen gesamt</div></div>
    </div>
    <MitgliedAbrechnen v-if="auth.hat('beitraege.bearbeiten') && echteId" :mitglied-id="echteId" :mitgliedsnummer="mitgliedsnummer" @geaendert="laden" />
    <div v-if="lesen" class="card" style="margin-bottom: 1rem">
      <div class="row" style="justify-content: space-between">
        <h3 style="margin: 0">Rechnungen &amp; Mahnungen</h3>
        <div v-if="kasse" class="row">
          <button class="btn secondary small" type="button" :disabled="laeuft"
            @click="schritt(() => api.rechnungFuer({ mitgliedId: echteId }), 'Rechnungsentwurf erzeugt – bitte prüfen und versenden.')">Rechnung erzeugen</button>
          <button class="btn secondary small" type="button" :disabled="laeuft"
            @click="schritt(() => api.mahnErzeugen({ mitgliedId: echteId }), 'Mahnvorschlag erzeugt – bitte prüfen und versenden.')">Mahnung erzeugen</button>
        </div>
      </div>
      <p class="small muted" style="margin: .3rem 0 .6rem">
        „Rechnung erzeugen“ nimmt alle offenen, noch nicht abgerechneten Forderungen auf; „Mahnung erzeugen“ alle überfälligen Posten (nächste Mahnstufe).
        Einzelne Forderungen unten in der Tabelle.
      </p>
      <div v-for="e in entwuerfe" :key="e.id" class="row" style="margin-bottom: .3rem">
        <span>{{ e.art === 'Liegeplatz' ? 'Liegeplatzrechnung' : 'Beitragsrechnung' }} {{ e.jahr }} · <span class="tag warn">{{ RECHNUNG_STATUS[e.status] }}</span>
          · {{ e.positionen }} Pos. · {{ fmtEuro(e.offen) }}</span>
        <button class="btn secondary small" type="button" @click="zeigen(api.rechnungPdf(e.id))">Ansehen</button>
        <template v-if="kasse">
          <button v-if="e.status === 'Entwurf'" class="btn secondary small" type="button" :disabled="laeuft" @click="schritt(() => api.rechnungenPruefen([e.id], true), 'Als geprüft markiert.')">✓ Geprüft</button>
          <button v-else class="btn secondary small" type="button" :disabled="laeuft" @click="schritt(() => api.rechnungenPruefen([e.id], false), 'Zurück auf Entwurf.')">Zurück auf Entwurf</button>
          <button v-if="e.status === 'Geprueft'" class="btn small" type="button" :disabled="laeuft" @click="rechnungVersenden(e)">Versenden</button>
        </template>
      </div>
      <div v-for="m in mahnungen.filter((x) => x.status !== 'Versendet')" :key="m.id" class="row" style="margin-bottom: .3rem">
        <span>{{ MAHNSTUFE[m.stufe] }} · <span class="tag warn">{{ MAHN_STATUS[m.status] }}</span> · {{ m.positionen }} Posten</span>
        <button class="btn secondary small" type="button" @click="zeigen(api.mahnPdf(m.id))">Ansehen</button>
        <template v-if="kasse">
          <button v-if="m.status === 'Vorschlag'" class="btn secondary small" type="button" :disabled="laeuft" @click="schritt(() => api.mahnPruefen([m.id], true), 'Als geprüft markiert.')">✓ Geprüft</button>
          <button v-else class="btn secondary small" type="button" :disabled="laeuft" @click="schritt(() => api.mahnPruefen([m.id], false), 'Zurück auf Vorschlag.')">Zurück auf Vorschlag</button>
          <button v-if="m.status === 'Geprueft'" class="btn small" type="button" :disabled="laeuft" @click="mahnungVersenden(m)">Versenden</button>
          <button v-if="m.status === 'Vorschlag'" class="btn secondary small" type="button" :disabled="laeuft" @click="schritt(() => api.mahnLoeschen(m.id), 'Mahnvorschlag verworfen.')">Verwerfen</button>
        </template>
      </div>
      <p v-if="!entwuerfe.length && !mahnungen.some((x) => x.status !== 'Versendet')" class="small muted" style="margin: 0">Keine offenen Entwürfe oder Mahnvorschläge.</p>
    </div>
    <div v-if="mahnungen.some((x) => x.status === 'Versendet')" class="card" style="margin-bottom: 1rem">
      <h3 style="margin-top: 0">Mahnungen</h3>
      <div v-for="m in mahnungen.filter((x) => x.status === 'Versendet')" :key="m.id" class="row" style="margin-bottom: .3rem">
        <span>{{ MAHNSTUFE[m.stufe] }} · {{ fmtTag(m.datum) }} · {{ fmtEuro(m.betrag) }} · Frist {{ fmtTag(m.frist) }}
          <span class="small muted">({{ m.versandweg === 'Post' ? 'per Post' : 'per E-Mail' }})</span></span>
        <button class="btn secondary small" type="button" @click="zeigen(api.mahnPdf(m.id))">PDF</button>
      </div>
    </div>
    <div v-if="rechnungen.length" class="card" style="margin-bottom: 1rem">
      <h3 style="margin-top: 0">Rechnungen</h3>
      <div class="row" v-for="r in rechnungen" :key="r.id" style="margin-bottom: .3rem">
        <span>{{ r.art === 'Liegeplatz' ? 'Liegeplatzrechnung' : 'Beitragsrechnung' }} {{ r.jahr }} · Nr. {{ r.nummer }} · {{ fmtTag(r.datum) }} · {{ fmtEuro(r.betrag) }} <span class="small muted">({{ r.versandweg === 'Post' ? 'per Post' : 'per E-Mail' }})</span></span>
        <button class="btn secondary small" type="button" @click="pdf(r)">PDF</button>
      </div>
    </div>
    <p v-if="liste.length === 0" class="muted">Keine Forderungen.</p>
    <div v-for="j in jahre" :key="j.jahr" style="margin-bottom: 1rem">
      <h3 style="margin: .5rem 0">{{ j.jahr }} <span class="small muted">· {{ fmtEuro(j.bezahlt) }} von {{ fmtEuro(j.soll) }} bezahlt</span></h3>
      <div class="table-wrap">
        <table>
          <thead><tr><th>Zweck</th><th>fällig</th><th class="zahl">Betrag</th><th class="zahl">bezahlt</th><th>Status</th><th>Zahlungen</th><th v-if="lesen">Rechnung / Mahnung</th></tr></thead>
          <tbody>
            <tr v-for="s in j.posten" :key="s.id" :style="s.status === 'Storniert' ? 'text-decoration: line-through; opacity: .6' : ''">
              <td>{{ s.zweck }}</td>
              <td>{{ fmtTag(s.faellig) }}</td>
              <td class="zahl">{{ fmtEuro(s.betrag) }}</td>
              <td class="zahl">{{ fmtEuro(s.bezahlt) }}</td>
              <td><span class="tag" :class="STATUS_KLASSE[s.status]">{{ STATUS_TEXT[s.status] }}</span></td>
              <td class="small">
                <div v-for="z in s.zahlungen" :key="z.id">{{ fmtTag(z.datum) }} · {{ fmtEuro(z.betrag) }} · {{ QUELLE_TEXT[z.quelle] }}</div>
              </td>
              <td v-if="lesen"><BelegAktionen :soll="s" :kompakt="!kasse" @geaendert="(t) => { meldung = t; void laden(); }" /></td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>
  </div>
</template>
