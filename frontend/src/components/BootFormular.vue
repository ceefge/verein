<script setup lang="ts">
import { computed, reactive, ref } from 'vue';
import { api } from '@/api/client';
import type { Boot, BootEingabe } from '@/api/types';
import MitgliedSuche from '@/components/MitgliedSuche.vue';
import { AIS_TRACKING, BOOTSART } from '@/format';
import { useAuthStore } from '@/stores/auth';

/**
 * Boot anlegen oder bearbeiten. Mit „eigner“ ist der Eigner fest vorgegeben (z. B. im Mitglied unter „Boote & Plätze“),
 * sonst wird er über die Mitgliedersuche gewählt. Eigner und „Vereinsboot“ ändert nur, wer „Hafen bearbeiten“ hat;
 * Bootsleute pflegen die übrigen Bootsdaten.
 */
const props = defineProps<{ boot?: Boot | null; eigner?: { id: string; name: string }; vereinsboot?: boolean }>();
const emit = defineEmits<{ gespeichert: [name: string]; abbrechen: [] }>();
const auth = useAuthStore();
const verwalten = computed(() => auth.hat('boote.bearbeiten'));

const leer: BootEingabe = { name: '', typ: '', eignerId: null, vereinsboot: false, laenge: 8, breite: 2.8, tiefgang: 1.4, kiel: true, art: 'SegelKiel', gewichtKg: null, kennzeichen: '', liegeort: '', ais: false, aisTracking: 'Aus', version: 0,
  kennung: { eni: '', mmsi: '', rufzeichen: '', atis: '', segelnummer: '', baujahr: null, werft: '', masthoehe: null, gasanlage: false, gaspruefungBis: null, yardstick: null, yardstickQuelle: '' } };
const b = props.boot;
const form = reactive<BootEingabe>(b
  ? { name: b.name, typ: b.typ, eignerId: b.eignerId, vereinsboot: b.vereinsboot, laenge: b.laenge, breite: b.breite, tiefgang: b.tiefgang, kiel: b.kiel, art: b.art, gewichtKg: b.gewichtKg, kennzeichen: b.kennzeichen, liegeort: b.liegeort ?? '', ais: b.ais, aisTracking: b.aisTracking ?? 'Aus', version: b.version,
      kennung: { ...leer.kennung, ...(b.kennung ?? {}) }, fremdEigner: b.fremdEigner, bord: b.bord, reservierbar: b.reservierbar, eignerIchSelbst: false }
  : { ...leer, eignerId: props.eigner?.id ?? null, vereinsboot: props.vereinsboot ?? false });
const eignerName = ref(b?.eigner ?? props.eigner?.name ?? '');
const fehler = ref('');
const laeuft = ref(false);

async function speichern() {
  fehler.value = '';
  laeuft.value = true;
  try {
    const k = form.kennung;
    const leerNull = <T,>(v: T | '' | null) => (v === '' || v === null ? null : v);
    const kennung = { ...k, baujahr: leerNull(k.baujahr), masthoehe: leerNull(k.masthoehe), gaspruefungBis: leerNull(k.gaspruefungBis), yardstick: leerNull(k.yardstick) };
    const daten = { ...form, kennung, gewichtKg: form.gewichtKg || null, eignerId: form.vereinsboot ? null : form.eignerId };
    if (b) await api.bootAendern(b.id, daten);
    else await api.bootAnlegen(daten);
    emit('gespeichert', form.name);
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}
</script>

<template>
  <form class="card" style="margin-bottom: 1rem" @submit.prevent="speichern">
    <h3 style="margin-top: 0">{{ b ? `Boot „${b.name}“ bearbeiten` : 'Neues Boot' }}</h3>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <label v-if="verwalten && !eigner && !b?.fremdboot" class="check" style="margin-bottom: .5rem">
      <input v-model="form.vereinsboot" type="checkbox" /> Vereinsboot (gehört dem Verein, keine Liegeplatzrechnung, betreut von Bootsleuten)
    </label>
    <div v-if="b?.fremdboot" class="field">
      <label for="bfe">Eigner / Vercharterer</label>
      <label v-if="auth.konto?.mitgliedId" class="check" style="margin-bottom: .3rem">
        <input v-model="form.eignerIchSelbst" type="checkbox" /> ich selbst
        <span class="small muted">– wird zum Boot eines Mitglieds (dein Boot, auch wenn es nie im Vereinshafen liegt)</span>
      </label>
      <template v-if="!form.eignerIchSelbst">
        <input id="bfe" v-model="form.fremdEigner" maxlength="100" placeholder="z. B. Yachtcharter Müller, Heiligenhafen" />
        <p class="small muted" style="margin: .2rem 0 0">Vereinsfremdes Boot (Charter, Mitfahrt) – keine Vereinsplätze.</p>
      </template>
      <p v-else class="small muted" style="margin: .2rem 0 0">Beim Speichern wirst du Eigner. Bisherige Verwalter und die Crew bleiben
        eingetragen; einen Liegeort außerhalb des Vereins trägst du unten unter „Liegeort“ ein.</p>
    </div>
    <fieldset v-if="b" class="field bord">
      <legend>Ein- und Aussteigen</legend>
      <label class="check"><input v-model="form.bord" type="radio" name="bord" value="NurVerwalter" /> nur durch Verwalter
        <span class="small muted">– sie tragen ein, wer an Bord ist</span></label>
      <label class="check"><input v-model="form.bord" type="radio" name="bord" value="Alle" /> frei für alle
        <span class="small muted">– jedes Mitglied steigt selbst ein und aus</span></label>
      <label class="check"><input v-model="form.bord" type="radio" name="bord" value="Aus" /> nicht anbieten
        <span class="small muted">– keine Bordliste für dieses Boot</span></label>
    </fieldset>
    <label v-if="b" class="check" style="margin-bottom: .5rem">
      <input v-model="form.reservierbar" type="checkbox" /> Reservierbar
      <span class="small muted">– {{ form.vereinsboot ? 'Bootsleute und Eingewiesene reservieren das Boot für einen Zeitraum' : 'Eigner und Mit-Verwalter reservieren das Boot für einen Zeitraum' }}</span>
    </label>
    <div v-else class="field">
      <label>Eigner</label>
      <div v-if="form.vereinsboot" class="row"><strong>Verein</strong></div>
      <div v-else-if="form.eignerId" class="row"><strong>{{ eignerName }}</strong>
        <button v-if="!eigner && verwalten" class="link small" type="button" @click="form.eignerId = null">ändern</button></div>
      <MitgliedSuche v-else @waehlen="(m) => { form.eignerId = m.id; eignerName = `${m.vorname} ${m.nachname}`; }" />
    </div>
    <div class="fields">
      <div class="field"><label for="bn">Name</label><input id="bn" v-model="form.name" required maxlength="100" /></div>
      <div class="field"><label for="bt">Typ</label><input id="bt" v-model="form.typ" maxlength="100" placeholder="z. B. Hanse 315" /></div>
      <div class="field"><label for="bl">Länge (m)</label><input id="bl" v-model.number="form.laenge" type="number" step="0.01" :min="b?.fremdboot ? 0 : 1" max="1000" required /></div>
      <div class="field"><label for="bb">Breite (m)</label><input id="bb" v-model.number="form.breite" type="number" step="0.01" :min="b?.fremdboot ? 0 : 0.5" max="100" required /></div>
      <div class="field"><label for="btg">Tiefgang (m)</label><input id="btg" v-model.number="form.tiefgang" type="number" step="0.01" min="0" max="30" required /></div>
      <div class="field"><label for="bg">Gewicht (kg)</label><input id="bg" v-model.number="form.gewichtKg" type="number" min="0" /></div>
      <div class="field"><label for="bk">Kennzeichen</label><input id="bk" v-model="form.kennzeichen" maxlength="50" /></div>
    </div>
    <div class="field">
      <label for="blo">Liegeort (wenn nicht auf einem Vereinsplatz)</label>
      <input id="blo" v-model="form.liegeort" maxlength="200" placeholder="z. B. Marina Vegesack, Trailer zu Hause, Winterlager Werft Lemwerder" />
    </div>
    <div class="field">
      <label for="bart">Bootstyp</label>
      <select id="bart" v-model="form.art" @change="form.kiel = BOOTSART[form.art]?.trocken ?? false">
        <option v-for="(a, k) in BOOTSART" :key="k" :value="k">{{ a.text }}{{ a.trocken ? ' *' : '' }}</option>
      </select>
      <p class="small muted" style="margin: .2rem 0 0">* sollte nicht trockenfallen</p>
    </div>
    <label class="check" style="margin-bottom: .5rem"><input v-model="form.ais" type="checkbox" @change="!form.ais && (form.aisTracking = 'Aus')" /> AIS vorhanden</label>
    <fieldset v-if="form.ais" class="field ais">
      <legend>AIS-Tracking</legend>
      <label v-for="(v, k) in AIS_TRACKING" :key="k" class="check">
        <input v-model="form.aisTracking" type="radio" name="ais-tracking" :value="k" /> {{ v.text }} <span class="small muted">– {{ v.hinweis }}</span>
      </label>
    </fieldset>
    <h4 class="abschnitt">Kennung &amp; Funk</h4>
    <div class="fields">
      <div class="field"><label for="bsn">Segelnummer</label><input id="bsn" v-model="form.kennung.segelnummer" maxlength="20" placeholder="z. B. GER 1234" /></div>
      <div class="field"><label for="beni">ENI</label><input id="beni" v-model="form.kennung.eni" maxlength="9" inputmode="numeric" placeholder="8 Ziffern" /></div>
      <div class="field"><label for="bmmsi">MMSI</label><input id="bmmsi" v-model="form.kennung.mmsi" maxlength="11" inputmode="numeric" placeholder="9 Ziffern" /></div>
      <div class="field"><label for="bruf">Rufzeichen</label><input id="bruf" v-model="form.kennung.rufzeichen" maxlength="10" placeholder="z. B. DA1234" /></div>
      <div class="field"><label for="batis">ATIS</label><input id="batis" v-model="form.kennung.atis" maxlength="12" inputmode="numeric" placeholder="10 Ziffern (Binnenfunk)" /></div>
    </div>
    <h4 class="abschnitt">Bau &amp; Prüfungen</h4>
    <div class="fields">
      <div class="field"><label for="bbj">Baujahr</label><input id="bbj" v-model.number="form.kennung.baujahr" type="number" min="1850" max="2100" /></div>
      <div class="field"><label for="bwe">Werft</label><input id="bwe" v-model="form.kennung.werft" maxlength="100" /></div>
      <div class="field"><label for="bmh">Masthöhe über Wasser (m)</label><input id="bmh" v-model.number="form.kennung.masthoehe" type="number" step="0.01" min="0" max="150" /></div>
    </div>
    <label class="check" style="margin-bottom: .5rem"><input v-model="form.kennung.gasanlage" type="checkbox" /> Gasanlage (Flüssiggas) an Bord</label>
    <div v-if="form.kennung.gasanlage" class="fields">
      <div class="field"><label for="bgas">Gasprüfung (G 608) gültig bis</label><input id="bgas" v-model="form.kennung.gaspruefungBis" type="date" /></div>
    </div>
    <h4 class="abschnitt">Regatta</h4>
    <div class="fields">
      <div class="field"><label for="bys">Yardstickzahl</label><input id="bys" v-model.number="form.kennung.yardstick" type="number" min="30" max="250" step="1" placeholder="z. B. 101" /></div>
      <div class="field"><label for="bysq">Quelle</label><input id="bysq" v-model="form.kennung.yardstickQuelle" maxlength="50" placeholder="z. B. DSV-Liste 2026" /></div>
    </div>
    <p class="small muted" style="margin-top: -.3rem">Das Polardiagramm wird auf der Bootsseite unter „Polardiagramm“ gepflegt.</p>
    <div class="row">
      <button class="btn small" type="submit" :disabled="(!form.eignerId && !form.vereinsboot && !b?.fremdboot) || laeuft">Speichern</button>
      <button class="btn secondary small" type="button" @click="emit('abbrechen')">Abbrechen</button>
    </div>
  </form>
</template>

<style scoped>
.ais, .bord { border: 0; padding: 0; margin: 0 0 .75rem; }
.ais legend, .bord legend { font-weight: 600; margin-bottom: .2rem; }
.ais .check, .bord .check { display: block; margin: .15rem 0; }
.abschnitt { margin: .75rem 0 .25rem; font-size: .95rem; }
</style>
