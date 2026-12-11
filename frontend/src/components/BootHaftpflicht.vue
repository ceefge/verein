<script setup lang="ts">
import { reactive, ref, watch } from 'vue';
import { api, ApiError } from '@/api/client';
import type { BootHaftpflicht, HaftpflichtNachweis } from '@/api/types';
import { bildVerkleinern } from '@/bild';
import { fmtTag, HAFTPFLICHT_STAND, heuteIso } from '@/format';

/**
 * Haftpflicht eines Bootes: Eigner laden die Police als Foto/Scan hoch; wer „versicherung.pruefen“ hat, verifiziert sie
 * mit Gültigkeit oder lehnt ab. Unsichtbar für alle anderen (die API antwortet dann 404).
 */
const props = defineProps<{ bootId: string }>();
const emit = defineEmits<{ geaendert: [] }>();
const daten = ref<BootHaftpflicht | null>(null);
const fehler = ref('');
const meldung = ref('');
const laeuft = ref(false);
const alte = ref(false);
const form = reactive({ offen: false, versicherer: '', policennummer: '', gueltigBis: '', datei: null as File | null });
const pruefung = reactive({ offen: false, gueltigBis: '', bemerkung: '' });
const fmt = new Intl.DateTimeFormat('de-DE', { dateStyle: 'short', timeStyle: 'short' });

async function laden() {
  fehler.value = '';
  try {
    daten.value = await api.bootHaftpflicht(props.bootId);
  } catch (e) {
    daten.value = null;
    if (!(e instanceof ApiError && e.status === 404)) fehler.value = (e as Error).message;
  }
}
watch(() => props.bootId, laden, { immediate: true });

function hochladenOeffnen() {
  const a = daten.value?.aktuell;
  Object.assign(form, { offen: true, versicherer: a?.versicherer ?? '', policennummer: a?.policennummer ?? '', gueltigBis: '', datei: null });
}

function dateiGewaehlt(e: Event) {
  form.datei = (e.target as HTMLInputElement).files?.[0] ?? null;
}

async function alsBase64(datei: File): Promise<{ daten: string; name: string }> {
  if (datei.type.startsWith('image/')) {
    // Fotos verkleinern (lesbar bleibt die Police bei 1600 px) und dabei Metadaten wie GPS entfernen.
    const v = await bildVerkleinern(datei);
    return { daten: v.daten.replace(/^data:[^,]+,/, ''), name: datei.name.replace(/\.\w+$/, '') + '.jpg' };
  }
  const bytes = new Uint8Array(await datei.arrayBuffer());
  let s = '';
  for (let i = 0; i < bytes.length; i += 0x8000) s += String.fromCharCode(...bytes.subarray(i, i + 0x8000));
  return { daten: btoa(s), name: datei.name };
}

async function hochladen() {
  if (!form.datei) return;
  fehler.value = '';
  meldung.value = '';
  laeuft.value = true;
  try {
    const d = await alsBase64(form.datei);
    await api.haftpflichtHochladen(props.bootId, {
      versicherer: form.versicherer, policennummer: form.policennummer, gueltigBis: form.gueltigBis || null, daten: d.daten, dateiname: d.name,
    });
    form.offen = false;
    meldung.value = 'Police hochgeladen – sie wird jetzt geprüft.';
    await laden();
    emit('geaendert');
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

async function ansehen(n: HaftpflichtNachweis) {
  // Fenster sofort öffnen (sonst blockt der Popup-Schutz), Inhalt nach dem Laden setzen.
  const fenster = window.open('', '_blank');
  try {
    const b = await api.haftpflichtDatei(n.id);
    const url = URL.createObjectURL(b);
    if (fenster) fenster.location.href = url;
    else window.location.href = url;
    setTimeout(() => URL.revokeObjectURL(url), 60_000);
  } catch (e) {
    fenster?.close();
    fehler.value = (e as Error).message;
  }
}

function pruefungOeffnen() {
  const a = daten.value!.aktuell!;
  Object.assign(pruefung, { offen: true, gueltigBis: a.gueltigBis ?? '', bemerkung: '' });
}

async function pruefen(verifiziert: boolean) {
  const a = daten.value!.aktuell!;
  fehler.value = '';
  meldung.value = '';
  laeuft.value = true;
  try {
    await api.haftpflichtPruefen(a.id, { verifiziert, gueltigBis: pruefung.gueltigBis || null, bemerkung: pruefung.bemerkung });
    pruefung.offen = false;
    meldung.value = verifiziert ? 'Haftpflicht verifiziert.' : 'Nachweis abgelehnt.';
    await laden();
    emit('geaendert');
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

async function loeschen(n: HaftpflichtNachweis) {
  if (!window.confirm('Diesen Nachweis entfernen?')) return;
  try {
    await api.haftpflichtLoeschen(n.id);
    await laden();
    emit('geaendert');
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

const statusText = (n: HaftpflichtNachweis) =>
  n.status === 'Verifiziert' ? `verifiziert bis ${fmtTag(n.gueltigBis!)}` : n.status === 'Abgelehnt' ? 'abgelehnt' : 'ungeprüft';
</script>

<template>
  <section v-if="daten || fehler" class="card">
    <div class="row" style="justify-content: space-between">
      <h3 style="margin: 0">Haftpflicht
        <span v-if="daten" class="tag" :class="HAFTPFLICHT_STAND[daten.stand]?.klasse" style="vertical-align: middle">
          {{ daten.stand === 'Gueltig' ? `gültig bis ${fmtTag(daten.aktuell!.gueltigBis!)}` : HAFTPFLICHT_STAND[daten.stand]?.text }}</span>
      </h3>
      <button v-if="daten?.darfHochladen && !form.offen" type="button" class="btn small secondary" @click="hochladenOeffnen">
        {{ daten.aktuell ? 'Neue Police hochladen' : 'Police hochladen' }}</button>
    </div>
    <div v-if="fehler" class="alert error" style="margin-top: .5rem">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok" style="margin-top: .5rem">{{ meldung }}</div>

    <template v-if="daten">
      <form v-if="form.offen" class="einschub" @submit.prevent="hochladen">
        <div class="field">
          <label for="hp-datei">Police als Foto oder Scan (JPEG, PNG oder PDF)</label>
          <input id="hp-datei" type="file" accept="image/*,application/pdf" required @change="dateiGewaehlt" />
        </div>
        <div class="fields">
          <div class="field"><label for="hp-vers">Versicherer</label><input id="hp-vers" v-model="form.versicherer" maxlength="100" /></div>
          <div class="field"><label for="hp-nr">Policennummer</label><input id="hp-nr" v-model="form.policennummer" maxlength="50" /></div>
          <div class="field"><label for="hp-bis">Gültig bis (laut Police)</label><input id="hp-bis" v-model="form.gueltigBis" type="date" :min="heuteIso()" /></div>
        </div>
        <div class="row">
          <button class="btn small" type="submit" :disabled="!form.datei || laeuft">{{ laeuft ? 'Lädt hoch …' : 'Hochladen' }}</button>
          <button class="btn secondary small" type="button" @click="form.offen = false">Abbrechen</button>
        </div>
      </form>

      <p v-if="!daten.aktuell && !form.offen" class="muted" style="margin-bottom: 0">
        Noch kein Nachweis. {{ daten.darfHochladen ? 'Bitte ein Foto oder einen Scan der Police hochladen.' : '' }}</p>
      <template v-else-if="daten.aktuell">
        <dl class="daten">
          <dt>Versicherer</dt><dd>{{ daten.aktuell.versicherer || '–' }}<template v-if="daten.aktuell.policennummer"> · Nr. {{ daten.aktuell.policennummer }}</template></dd>
          <dt>Police</dt>
          <dd><button v-if="daten.aktuell.hatDatei" type="button" class="link" @click="ansehen(daten.aktuell)">
            {{ daten.aktuell.mimeTyp === 'application/pdf' ? 'PDF ansehen' : 'Foto ansehen' }}</button>
            <span class="small muted"> hochgeladen{{ daten.aktuell.hochgeladenVon ? ` von ${daten.aktuell.hochgeladenVon}` : '' }}, {{ fmt.format(new Date(daten.aktuell.hochgeladenAm)) }}</span></dd>
          <dt>Prüfung</dt>
          <dd>
            <template v-if="daten.aktuell.status === 'Offen'">noch nicht geprüft<template v-if="daten.aktuell.gueltigBis">
              <span class="small muted"> (laut Eigner gültig bis {{ fmtTag(daten.aktuell.gueltigBis) }})</span></template></template>
            <template v-else>{{ statusText(daten.aktuell) }} – {{ daten.aktuell.geprueftVon }}, {{ fmt.format(new Date(daten.aktuell.geprueftAm!)) }}</template>
            <div v-if="daten.aktuell.bemerkung" class="small">{{ daten.aktuell.bemerkung }}</div>
          </dd>
        </dl>
        <div v-if="daten.darfPruefen && !pruefung.offen" class="row">
          <button type="button" class="btn small" @click="pruefungOeffnen">{{ daten.aktuell.status === 'Offen' ? 'Prüfen' : 'Prüfung ändern' }}</button>
          <button type="button" class="link small" @click="loeschen(daten.aktuell)">entfernen</button>
        </div>
        <button v-else-if="daten.aktuell.status === 'Offen' && !daten.darfPruefen" type="button" class="link small" @click="loeschen(daten.aktuell)">
          zurückziehen</button>
        <div v-if="pruefung.offen" class="einschub">
          <div class="fields">
            <div class="field"><label for="pr-bis">Gültig bis</label><input id="pr-bis" v-model="pruefung.gueltigBis" type="date" /></div>
            <div class="field"><label for="pr-bem">Bemerkung (bei Ablehnung Pflicht)</label>
              <input id="pr-bem" v-model="pruefung.bemerkung" maxlength="300" placeholder="z. B. unleserlich, anderes Boot" /></div>
          </div>
          <div class="row">
            <button class="btn small" type="button" :disabled="!pruefung.gueltigBis || laeuft" @click="pruefen(true)">Verifiziert</button>
            <button class="btn danger small" type="button" :disabled="!pruefung.bemerkung.trim() || laeuft" @click="pruefen(false)">Ablehnen</button>
            <button class="btn secondary small" type="button" @click="pruefung.offen = false">Abbrechen</button>
          </div>
        </div>
      </template>

      <template v-if="daten.frueher.length">
        <button class="link small" type="button" style="margin-top: .5rem" @click="alte = !alte">
          {{ alte ? 'Frühere ausblenden' : `Frühere Nachweise (${daten.frueher.length})` }}</button>
        <ul v-if="alte" class="small" style="margin: .3rem 0 0">
          <li v-for="n in daten.frueher" :key="n.id">
            {{ fmtTag(n.hochgeladenAm.slice(0, 10)) }} · {{ n.versicherer || 'ohne Angabe' }} · {{ statusText(n) }}
            <button v-if="n.hatDatei" type="button" class="link" @click="ansehen(n)">ansehen</button>
          </li>
        </ul>
      </template>
    </template>
  </section>
</template>
