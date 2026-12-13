<script setup lang="ts">
import { computed, reactive, ref, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { api } from '@/api/client';
import type { Beitragsgruppe, Gruppe, Mitglied, MitgliedEingabe } from '@/api/types';
import KontoEinstellungen from '@/components/KontoEinstellungen.vue';
import SpeicherUebersicht from '@/components/SpeicherUebersicht.vue';
import MitgliedBeitraege from '@/components/MitgliedBeitraege.vue';
import MitgliedBenutzer from '@/components/MitgliedBenutzer.vue';
import MitgliedLastschrift from '@/components/MitgliedLastschrift.vue';
import MitgliedHafen from '@/components/MitgliedHafen.vue';
import MitgliedSchluessel from '@/components/MitgliedSchluessel.vue';
import MitgliedHistorie from '@/components/MitgliedHistorie.vue';
import MitgliedStunden from '@/components/MitgliedStunden.vue';
import { fmtEuro } from '@/format';
import { useAuthStore } from '@/stores/auth';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';
import BilderGalerie from '@/components/BilderGalerie.vue';
import AenderungsHistorie from '@/components/AenderungsHistorie.vue';

const props = defineProps<{ id?: string; ich?: boolean }>();
const auth = useAuthStore();
const router = useRouter();
const route = useRoute();
const gruppen = ref<Gruppe[]>([]);
const beitragsgruppen = ref<Beitragsgruppe[]>([]);
const mitglied = ref<Mitglied | null>(null);
const fehler = ref('');
const meldung = ref('');
const laeuft = ref(false);

const neu = computed(() => !props.id && !props.ich);
const allesBearbeiten = computed(() => auth.hat('mitglieder.bearbeiten'));
const darfBearbeiten = computed(() => neu.value || (mitglied.value?.darfBearbeiten ?? false));

const leer = (): MitgliedEingabe => ({
  vorname: '', nachname: '', geburtsdatum: null, strasse: '', plz: '', ort: '', email: '', telefon: '',
  eintritt: new Date().toISOString().slice(0, 10), austritt: null, beitragsgruppeId: null, gruppenIds: [], version: 0,
});

// Reiter: was angezeigt wird, hängt von aktiven Modulen und Rechten ab. Die Historie ist intern (Vorstand).
const reiter = computed(() => {
  if (neu.value) return [];
  // Konto ohne Mitgliedsdatensatz (z. B. Admin): nur die Einstellungen.
  if (props.ich && !auth.konto?.mitgliedId) return [{ key: 'einstellungen', text: 'Einstellungen' }, { key: 'speicher', text: 'Speicherplatz' }];
  const r = [{ key: 'stammdaten', text: 'Stammdaten' }];
  if (!props.ich && auth.hat('mitglieder.lesen')) r.push({ key: 'historie', text: 'Historie' });
  if (auth.modulAktiv('beitraege') && (props.ich || auth.hat('beitraege.lesen'))) r.push({ key: 'beitraege', text: 'Beiträge' });
  if (auth.modulAktiv('arbeitsstunden')) r.push({ key: 'stunden', text: 'Arbeitsstunden' });
  if (auth.modulAktiv('hafen')) r.push({ key: 'hafen', text: 'Boote & Plätze' });
  if (auth.modulAktiv('schluessel') && (props.ich || auth.hat('schluessel.lesen'))) r.push({ key: 'schluessel', text: 'Schlüssel' });
  if (props.ich) r.push({ key: 'einstellungen', text: 'Einstellungen' }, { key: 'speicher', text: 'Speicherplatz' });
  return r;
});
const tab = computed({
  get: () => (typeof route.query.tab === 'string' && reiter.value.some((r) => r.key === route.query.tab) ? route.query.tab : reiter.value[0]?.key ?? 'stammdaten'),
  set: (t: string) => void router.replace({ query: { ...route.query, tab: t === 'stammdaten' ? undefined : t } }),
});
const mitgliedRef = computed<string>(() => (props.ich ? 'ich' : mitglied.value?.id ?? ''));
const f = reactive<MitgliedEingabe>(leer());

async function laden() {
  fehler.value = '';
  meldung.value = '';
  try {
    [gruppen.value, beitragsgruppen.value] = await Promise.all([api.gruppen(), api.beitragsgruppen()]);
    if (neu.value) {
      Object.assign(f, leer());
      mitglied.value = null;
      return;
    }
    const id = props.ich ? auth.konto?.mitgliedId : props.id;
    if (!id) {
      if (!props.ich) fehler.value = 'Mit diesem Konto ist kein Mitgliedsdatensatz verknüpft.';
      return;
    }
    const m = await api.mitglied(id);
    mitglied.value = m;
    Object.assign(f, {
      vorname: m.vorname, nachname: m.nachname, geburtsdatum: m.geburtsdatum, strasse: m.strasse, plz: m.plz, ort: m.ort,
      email: m.email, telefon: m.telefon, eintritt: m.eintritt, austritt: m.austritt, beitragsgruppeId: m.beitragsgruppeId,
      gruppenIds: [...m.gruppenIds], version: m.version,
    });
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

watch(() => [props.id, props.ich], laden, { immediate: true });

async function speichern() {
  fehler.value = '';
  meldung.value = '';
  laeuft.value = true;
  const daten = { ...f, geburtsdatum: f.geburtsdatum || null, austritt: f.austritt || null };
  try {
    if (neu.value) {
      const r = await api.mitgliedAnlegen(daten);
      await router.replace(`/mitglieder/${r.id}`);
    } else {
      await api.mitgliedAendern(mitglied.value!.id, daten);
      await laden();
      meldung.value = 'Gespeichert.';
    }
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

function gruppeUmschalten(id: string, an: boolean) {
  f.gruppenIds = an ? [...f.gruppenIds, id] : f.gruppenIds.filter((g) => g !== id);
}
</script>

<template>
  <div class="container medium">
    <h1>
      <template v-if="neu">Neues Mitglied</template>
      <template v-else-if="mitglied">{{ mitglied.vorname }} {{ mitglied.nachname }} <span class="muted small">Nr. {{ mitglied.mitgliedsnummer }}</span></template>
      <template v-else>Profil</template>
      <AenderungsHistorie v-if="props.ich" eigene knopf="Meine Änderungshistorie" style="margin-left: .5rem; vertical-align: middle" />
      <AenderungsHistorie v-else-if="mitglied && auth.hat('mitglieder.lesen')" typ="Mitglied" :id="mitglied.id"
        :titel="`${mitglied.vorname} ${mitglied.nachname}`" style="margin-left: .5rem; vertical-align: middle" />
    <SeitenKnoepfe /></h1>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>
    <nav v-if="reiter.length > 1 || props.ich" class="tabs">
      <button v-for="r in reiter" :key="r.key" type="button" :class="{ aktiv: tab === r.key }" @click="tab = r.key">{{ r.text }}</button>
    </nav>
    <KontoEinstellungen v-if="tab === 'einstellungen'" />
    <SpeicherUebersicht v-else-if="tab === 'speicher'" />
    <MitgliedHistorie v-else-if="tab === 'historie' && mitglied" :mitglied-id="mitglied.id" :darf-notiz="auth.hat('mitglieder.bearbeiten')" />
    <template v-else-if="tab === 'beitraege' && mitgliedRef">
      <MitgliedLastschrift v-if="mitglied" :mitglied-id="mitglied.id" :eigene="props.ich" />
      <MitgliedBeitraege :mitglied-id="mitgliedRef" :mitgliedsnummer="mitglied?.mitgliedsnummer" />
    </template>
    <MitgliedStunden v-else-if="tab === 'stunden' && mitgliedRef" :mitglied-id="mitgliedRef" />
    <MitgliedSchluessel v-else-if="tab === 'schluessel' && mitgliedRef" :mitglied-id="mitgliedRef" />
    <MitgliedHafen v-else-if="tab === 'hafen' && mitgliedRef" :mitglied-id="mitgliedRef"
      :eigner="mitglied ? { id: mitglied.id, name: `${mitglied.vorname} ${mitglied.nachname}` } : undefined" />
    <template v-else-if="neu || mitglied">
    <form class="card" @submit.prevent="speichern">
      <p v-if="!neu && !allesBearbeiten && darfBearbeiten" class="alert info small">
        Du kannst deine Kontaktdaten ändern. Name, Eintritt, Beitragsgruppe und Gruppen pflegt der Vorstand.
      </p>
      <fieldset :disabled="!darfBearbeiten" style="border: 0; padding: 0; margin: 0">
        <div class="fields">
          <div class="field"><label for="vn">Vorname</label><input id="vn" v-model="f.vorname" required :disabled="!neu && !allesBearbeiten" /></div>
          <div class="field"><label for="nn">Nachname</label><input id="nn" v-model="f.nachname" required :disabled="!neu && !allesBearbeiten" /></div>
          <div class="field"><label for="gb">Geburtsdatum</label><input id="gb" v-model="f.geburtsdatum" type="date" :disabled="!neu && !allesBearbeiten" /></div>
        </div>
        <div class="fields">
          <div class="field"><label for="str">Straße</label><input id="str" v-model="f.strasse" /></div>
          <div class="field"><label for="plz">PLZ</label><input id="plz" v-model="f.plz" /></div>
          <div class="field"><label for="ort">Ort</label><input id="ort" v-model="f.ort" /></div>
          <div class="field"><label for="mail">E-Mail</label><input id="mail" v-model="f.email" type="email" /></div>
          <div class="field"><label for="tel">Telefon</label><input id="tel" v-model="f.telefon" /></div>
        </div>
        <div class="fields">
          <div class="field"><label for="ein">Eintritt</label><input id="ein" v-model="f.eintritt" type="date" :disabled="!neu && !allesBearbeiten" /></div>
          <div class="field"><label for="aus">Austritt</label><input id="aus" v-model="f.austritt" type="date" :disabled="!neu && !allesBearbeiten" /></div>
          <div class="field">
            <label for="bg">Beitragsgruppe</label>
            <select id="bg" v-model="f.beitragsgruppeId" :disabled="!neu && !allesBearbeiten">
              <option :value="null">– keine –</option>
              <option v-for="b in beitragsgruppen.filter((x) => x.aktiv || x.id === mitglied?.beitragsgruppeId)" :key="b.id" :value="b.id">
                {{ b.name }}{{ b.aktiv ? '' : ' – inaktiv' }} ({{ fmtEuro(b.jahresbeitrag) }}<template v-if="b.sollstunden">, {{ b.sollstunden }} Std.</template>)
              </option>
            </select>
          </div>
        </div>
        <div class="field">
          <label>Gruppen</label>
          <div class="row">
            <label v-for="g in gruppen" :key="g.id" class="check">
              <input type="checkbox" :checked="f.gruppenIds.includes(g.id)" :disabled="!neu && !allesBearbeiten"
                @change="gruppeUmschalten(g.id, ($event.target as HTMLInputElement).checked)" />
              {{ g.name }}
            </label>
          </div>
        </div>
      </fieldset>
      <p v-if="mitglied" class="small muted">{{ mitglied.hatKonto ? 'Hat ein Konto für die Anmeldung.' : 'Ohne Konto (kann sich nicht anmelden).' }}</p>
      <div class="row">
        <button v-if="darfBearbeiten" class="btn" type="submit" :disabled="laeuft">Speichern</button>
        <RouterLink v-if="auth.hat('mitglieder.lesen')" to="/mitglieder" class="btn secondary">Zur Liste</RouterLink>
      </div>
    </form>
    <BilderGalerie v-if="mitglied && !neu" typ="Mitglied" :objekt-id="mitglied.id" :titel="props.ich ? 'Mein Portraitfoto' : 'Portraitfoto'"
      hinweis="Freiwillig und nicht öffentlich. Die Fotos sehen Berechtigte der Mitgliederverwaltung; das Hauptbild zusätzlich alle Mitglieder in Liste und Chat, solange du das unten nicht abschaltest. Ortsdaten im Foto werden beim Hochladen entfernt." />
    <MitgliedBenutzer v-if="mitglied && !neu && auth.hat('system.benutzer')" :mitglied-id="mitglied.id"
      :name="`${mitglied.vorname} ${mitglied.nachname}`" :email="mitglied.email" @geaendert="laden" />
    </template>
  </div>
</template>
