<script setup lang="ts">
import { onMounted, reactive, ref, watch } from 'vue';
import { api } from '@/api/client';
import type { BordStand, Person } from '@/api/types';
import { fmtZeitstempel } from '@/format';
import { kartenLink, positionText, standortBestimmen, type Standort } from '@/exif';
import { nachgesendet, oderVormerken } from '@/offline/warteschlange';
import { nachAussteigen } from '@/app/bord';
import BordWache from '@/components/BordWache.vue';

/**
 * An Bord: wer gerade auf dem Boot ist. Jedes Mitglied steigt selbst ein und aus (Zeitpunkt änderbar, [P] Position) –
 * außer der Verwalter hat es beschränkt; Verwalter tragen Mitfahrer ein (Mitglied oder Gast) und beenden die Fahrt
 * („Fahrt Ende“: alle von Bord). Steigt ein Fahrer aus, während noch andere an Bord sind, wird gefragt, ob die Fahrt endet.
 */
const props = defineProps<{ bootId: string; bootName?: string }>();
const emit = defineEmits<{ geaendert: [] }>();

const stand = ref<BordStand | null>(null);
const fehler = ref('');
const laeuft = ref(false);
const vorgemerktHinweis = ref('');

/** Offene Aktion: selbst ein-/aussteigen, Mitfahrer von Bord bringen oder Mitfahrer eintragen. */
const aktion = reactive({
  art: null as null | 'ein' | 'aus' | 'mitfahrer' | 'ende',
  mitfahrtId: null as string | null,
  name: '',
  zeit: '',
  position: null as Standort | null,
  positionLaedt: false,
  suche: '',
  treffer: [] as Person[],
  person: null as Person | null,
  gast: '',
});

function lokal(d: Date) {
  const p = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())}T${p(d.getHours())}:${p(d.getMinutes())}`;
}
const jetztLokal = () => lokal(new Date());

async function laden() {
  try {
    stand.value = await api.bord(props.bootId);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}
onMounted(laden);
watch(nachgesendet, () => {
  vorgemerktHinweis.value = '';
  void laden();
});

function oeffnen(art: 'ein' | 'aus' | 'mitfahrer' | 'ende', mitfahrtId: string | null = null, name = '') {
  fehler.value = '';
  Object.assign(aktion, { art, mitfahrtId, name, zeit: '', position: null, suche: '', treffer: [], person: null, gast: '' });
}

async function positionUmschalten() {
  if (aktion.position) {
    aktion.position = null;
    return;
  }
  aktion.positionLaedt = true;
  try {
    aktion.position = await standortBestimmen();
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    aktion.positionLaedt = false;
  }
}

let timer: ReturnType<typeof setTimeout> | undefined;
watch(() => aktion.suche, (s) => {
  clearTimeout(timer);
  timer = setTimeout(async () => {
    aktion.treffer = s.trim().length < 2 ? [] : await api.personen(s).catch(() => []);
  }, 200);
});

/** Ich (als Fahrer) steige aus, und es sind noch andere an Bord: Fahrt Ende anbieten. */
const andereAnBord = () => !!stand.value && stand.value.darfEintragen && stand.value.anBord.some((m) => m.id !== stand.value?.ich);

async function ausfuehren(alle = false) {
  if (alle) aktion.art = 'ende';
  const s = { zeit: aktion.zeit ? new Date(aktion.zeit).toISOString() : null, breite: aktion.position?.breite ?? null, laenge: aktion.position?.laenge ?? null };
  fehler.value = '';
  laeuft.value = true;
  try {
    // Ohne Netz wartet die Meldung auf dem Gerät (mit dem Zeitpunkt jetzt) und geht raus, sobald die Verbindung wieder da ist.
    const bord = (titel: string, pfad: string, d: Record<string, unknown>) =>
      oderVormerken<BordStand>(`An Bord: ${titel}`, 'POST', `/api/boote/${props.bootId}/bord${pfad}`, d);
    let neu: BordStand | null = null;
    if (aktion.art === 'ein') neu = await bord('Einsteigen', '/einsteigen', s);
    else if (aktion.art === 'ende') neu = await bord('Fahrt Ende', '/ende', s);
    else if (aktion.art === 'aus' && aktion.mitfahrtId) {
      neu = await bord(aktion.name === 'dich' ? 'Aussteigen' : `${aktion.name} von Bord`, `/${aktion.mitfahrtId}/aussteigen`, s);
    } else if (aktion.art === 'mitfahrer') {
      const name = aktion.person?.name ?? aktion.gast.trim();
      neu = await bord(`${name} eingetragen`, '', { ...s, kontoId: aktion.person?.kontoId ?? null, gast: aktion.person ? null : aktion.gast.trim() });
    }
    if (neu) stand.value = neu;
    if (neu && !neu.ich) void nachAussteigen(props.bootId);
    vorgemerktHinweis.value = neu ? '' : 'Keine Verbindung: auf diesem Gerät gespeichert – wird gesendet, sobald wieder Netz da ist.';
    aktion.art = null;
    emit('geaendert');
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

</script>

<template>
  <section v-if="stand && (stand.modus !== 'Aus' || stand.anBord.length)" class="card">
    <div class="row" style="justify-content: space-between">
      <h3 style="margin: 0">An Bord</h3>
      <span class="row" style="gap: .4rem">
        <button v-if="stand.darfSelbst && !stand.ich && !stand.woandersAnBord && aktion.art !== 'ein'" type="button" class="btn small" @click="oeffnen('ein')">Einsteigen</button>
        <button v-if="stand.ich && aktion.art !== 'aus'" type="button" class="btn small secondary" @click="oeffnen('aus', stand.ich, 'dich')">Aussteigen</button>
        <button v-if="stand.darfEintragen && stand.modus !== 'Aus' && aktion.art !== 'mitfahrer'" type="button" class="btn small secondary" @click="oeffnen('mitfahrer')">Mitfahrer eintragen</button>
        <button v-if="stand.darfEintragen && stand.anBord.length && !aktion.art" type="button" class="btn small secondary"
          title="Alle steigen aus" @click="oeffnen('ende')">Fahrt Ende</button>
      </span>
    </div>
    <p v-if="stand.woandersAnBord" class="small muted">Du bist gerade an Bord von „{{ stand.woandersAnBord }}“ – dort zuerst aussteigen.</p>
    <p v-else-if="stand.modus === 'Aus'" class="small muted">Ein- und Aussteigen wird für dieses Boot nicht mehr angeboten – bitte nur noch aussteigen.</p>
    <p v-else-if="stand.nurVerwalter && !stand.darfEintragen" class="small muted">Bei diesem Boot tragen die Bootsverwalter ein, wer an Bord ist.</p>

    <form v-if="aktion.art" class="einschub" @submit.prevent="ausfuehren()">
      <template v-if="aktion.art === 'mitfahrer'">
        <div class="field">
          <label for="bk-suche">Mitglied (mit Zugang zur App)</label>
          <div v-if="aktion.person" class="row"><strong>{{ aktion.person.name }}</strong>
            <button class="link small" type="button" @click="aktion.person = null">ändern</button></div>
          <template v-else>
            <input id="bk-suche" v-model="aktion.suche" placeholder="Name eingeben …" autocomplete="off" />
            <ul v-if="aktion.treffer.length" class="liste small">
              <li v-for="p in aktion.treffer" :key="p.kontoId"><button class="link" type="button" @click="aktion.person = p">{{ p.name }}</button></li>
            </ul>
          </template>
        </div>
        <div v-if="!aktion.person" class="field">
          <label for="bk-gast">… oder Gast (Name)</label>
          <input id="bk-gast" v-model="aktion.gast" maxlength="100" placeholder="z. B. Hans Meier" />
        </div>
      </template>
      <p v-else-if="aktion.art === 'ende'" class="small" style="margin: 0 0 .4rem">
        Fahrt Ende – alle steigen aus: {{ stand.anBord.map((m) => m.name).join(', ') }}</p>
      <p v-else class="small" style="margin: 0 0 .4rem">
        {{ aktion.art === 'ein' ? 'Einsteigen' : aktion.name === 'dich' ? 'Aussteigen' : `${aktion.name} von Bord` }}</p>
      <p v-if="aktion.art === 'aus' && aktion.name === 'dich' && andereAnBord()" class="alert" style="margin: 0 0 .4rem">
        Es sind noch andere an Bord. Endet die Fahrt? Dann steigen alle aus.</p>
      <div class="row small" style="gap: .5rem">
        <label for="bk-zeit" style="margin: 0">Zeitpunkt</label>
        <input id="bk-zeit" v-model="aktion.zeit" type="datetime-local" :max="jetztLokal()" style="width: auto" />
        <span v-if="!aktion.zeit" class="muted">leer = jetzt</span>
        <button type="button" class="umschalter" :class="{ an: aktion.position }" :aria-pressed="!!aktion.position" :disabled="aktion.positionLaedt"
          title="[P] Eigene Position (GPS) mit eintragen" @click="positionUmschalten">{{ aktion.positionLaedt ? '[P] …' : '[P] 📍' }}</button>
        <a v-if="aktion.position" :href="kartenLink(aktion.position.breite, aktion.position.laenge)" target="_blank" rel="noopener" class="muted">
          {{ positionText(aktion.position.breite, aktion.position.laenge) }}</a>
      </div>
      <div class="row" style="margin-top: .5rem">
        <button v-if="aktion.art === 'aus' && aktion.name === 'dich' && andereAnBord()" class="btn small" type="button" :disabled="laeuft"
          @click="ausfuehren(true)">Fahrt Ende – alle von Bord</button>
        <button class="btn small" :class="{ secondary: aktion.art === 'aus' && aktion.name === 'dich' && andereAnBord() }" type="submit"
          :disabled="laeuft || (aktion.art === 'mitfahrer' && !aktion.person && !aktion.gast.trim())">
          {{ aktion.art === 'ein' ? 'Einsteigen' : aktion.art === 'ende' ? 'Fahrt Ende – alle von Bord' : aktion.art === 'aus' ? (aktion.name === 'dich' && andereAnBord() ? 'Nur ich von Bord' : 'Von Bord') : 'Eintragen' }}</button>
        <button class="btn secondary small" type="button" @click="aktion.art = null">Abbrechen</button>
      </div>
    </form>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="vorgemerktHinweis" class="alert small">⏳ {{ vorgemerktHinweis }}</div>

    <p v-if="!stand.anBord.length" class="muted" style="margin-bottom: 0">Niemand an Bord.</p>
    <ul v-else class="liste">
      <li v-for="m in stand.anBord" :key="m.id" class="row">
        <strong>{{ m.name }}</strong><span v-if="m.gast" class="tag">Gast</span><span v-if="m.id === stand.ich" class="tag">du</span>
        <span class="small muted">seit {{ fmtZeitstempel(m.ein) }}</span>
        <a v-if="m.breite !== null && m.laenge !== null" :href="kartenLink(m.breite, m.laenge)" target="_blank" rel="noopener" class="small">📍 {{ positionText(m.breite, m.laenge) }}</a>
        <span class="spacer"></span>
        <button v-if="m.id !== stand.ich && stand.darfEintragen" class="link small" type="button" @click="oeffnen('aus', m.id, m.name)">von Bord</button>
      </li>
    </ul>
    <p class="small muted" style="margin-bottom: 0">Ein- und Aussteigen steht im Logbuch des Bootes.</p>
    <BordWache v-if="stand.ich" :boot-id="bootId" :boot-name="bootName ?? ''" />
  </section>
</template>

<style scoped>
.umschalter { border: 1px solid var(--line); background: transparent; color: inherit; border-radius: 999px; padding: .1rem .55rem; cursor: pointer; font: inherit; }
.umschalter.an { background: var(--navy); border-color: var(--navy); color: #fff; }
</style>
