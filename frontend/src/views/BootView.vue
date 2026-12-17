<script setup lang="ts">
import { computed, reactive, ref, watch } from 'vue';
import { useRouter } from 'vue-router';
import { api } from '@/api/client';
import type { BootEingabe, BootKurz, BootDetail, BootsmannRolle, MitgliedListe, Person, Schaden, SchadenStatus } from '@/api/types';
import BootFormular from '@/components/BootFormular.vue';
import BootHistorieDialog from '@/components/BootHistorieDialog.vue';
import BootKnopf from '@/components/BootKnopf.vue';
import BordKarte from '@/components/BordKarte.vue';
import BootPolare from '@/components/BootPolare.vue';
import BootFahrten from '@/components/BootFahrten.vue';
import BootReservierungen from '@/components/BootReservierungen.vue';
import MitgliedSuche from '@/components/MitgliedSuche.vue';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';
import BilderGalerie from '@/components/BilderGalerie.vue';
import BootHaftpflicht from '@/components/BootHaftpflicht.vue';
import BootBeschreibung from '@/components/BootBeschreibung.vue';
import BootAktePdf from '@/components/BootAktePdf.vue';
import AenderungsHistorie from '@/components/AenderungsHistorie.vue';
import { AIS_TRACKING, BOOTSART, fmtTag, fmtZahl, heuteIso, SCHADEN_STATUS } from '@/format';
import { useAuthStore } from '@/stores/auth';

/** Ein Boot: Stammdaten, Eigner bzw. Bootsleute (Vereinsboot), Schadensmeldungen; Historie und Kommentare über [K]. */
const props = defineProps<{ id: string }>();
const auth = useAuthStore();
const router = useRouter();
const daten = ref<BootDetail | null>(null);
/** Grundansicht, wenn die Details nicht freigegeben sind (kein Eigner, Bootsmann oder „Boote lesen“). */
const kurz = ref<BootKurz | null>(null);
const fehler = ref('');
const meldung = ref('');
const bearbeiten = ref(false);
const historieOffen = ref(false);
const heute = heuteIso();
const fmt = new Intl.DateTimeFormat('de-DE', { dateStyle: 'short', timeStyle: 'short' });

const boot = computed(() => daten.value?.boot ?? null);
const k = computed(() => boot.value?.kennung ?? { eni: '', mmsi: '', rufzeichen: '', atis: '', segelnummer: '', baujahr: null, werft: '', masthoehe: null, gasanlage: false, gaspruefungBis: null, yardstick: null, yardstickQuelle: '' });
const aktiv = (b: { von: string; bis: string | null }) => b.von <= heute && (!b.bis || b.bis >= heute);
const zurueck = computed(() => (auth.modulAktiv('boote') ? '/boote' : '/profil?tab=hafen'));

async function laden() {
  fehler.value = '';
  try {
    daten.value = await api.boot(props.id);
    kurz.value = null;
  } catch (e) {
    daten.value = null;
    try {
      kurz.value = await api.bootKurz(props.id);
    } catch {
      kurz.value = null;
      fehler.value = (e as Error).message;
    }
  }
}

watch(() => props.id, laden, { immediate: true });

async function ausfuehren(aktion: () => Promise<unknown>, text: string) {
  fehler.value = '';
  meldung.value = '';
  try {
    await aktion();
    meldung.value = text;
    await laden();
    return true;
  } catch (e) {
    fehler.value = (e as Error).message;
    return false;
  }
}

async function gespeichert(name: string) {
  bearbeiten.value = false;
  meldung.value = `Boot „${name}“ gespeichert.`;
  await laden();
}

// ---------- Einweisungen (Vereinsboot): Eingewiesene sind Mitverwalter; Einweiser und Datum werden festgehalten ----------
const einweisung = reactive({ offen: false, suche: '', treffer: [] as Person[], person: null as Person | null,
  einweiserSuche: '', einweiserTreffer: [] as Person[], einweiser: null as Person | null, datum: heute });
let einweisungTimer: ReturnType<typeof setTimeout> | undefined;
watch(() => [einweisung.suche, einweisung.einweiserSuche], ([s, w]) => {
  clearTimeout(einweisungTimer);
  einweisungTimer = setTimeout(async () => {
    einweisung.treffer = (s ?? '').trim().length < 2 ? [] : await api.personen(s!).catch(() => []);
    einweisung.einweiserTreffer = (w ?? '').trim().length < 2 ? [] : await api.personen(w!).catch(() => []);
  }, 200);
});
const eingewiesene = computed(() => (daten.value?.bootsleute ?? []).filter((b) => b.rolle === 'Eingewiesen'));
const bootsleuteOhneEingewiesene = computed(() => (daten.value?.bootsleute ?? []).filter((b) => b.rolle !== 'Eingewiesen'));

function einweisungOeffnen() {
  Object.assign(einweisung, { offen: true, suche: '', treffer: [], person: null, einweiserSuche: '', einweiserTreffer: [], einweiser: null, datum: heute });
}

async function einweisungEintragen() {
  const p = einweisung.person;
  if (!p) return;
  if (await ausfuehren(() => api.einweisungEintragen(props.id, p.kontoId, einweisung.einweiser?.kontoId ?? null, einweisung.datum),
    `${p.name} ist als eingewiesen eingetragen.`)) einweisung.offen = false;
}

// ---------- Bootsleute ----------
const neuLeute = reactive({ offen: false, mitglied: null as MitgliedListe | null, rolle: 'Bootsmann' as BootsmannRolle, von: heute });
const beendenId = ref<string | null>(null);
const beendenBis = ref(heute);

async function bootsmannAnlegen() {
  const m = neuLeute.mitglied;
  if (!m) return;
  if (await ausfuehren(() => api.bootsmannAnlegen(props.id, m.id, neuLeute.rolle, neuLeute.von), `${m.vorname} ${m.nachname} eingetragen.`)) {
    Object.assign(neuLeute, { offen: false, mitglied: null, rolle: 'Bootsmann', von: heute });
  }
}

// ---------- Bootsverwalter (privates Boot): der Eigner trägt Mitglieder mit Zugang ein ----------
const neuVerwalter = reactive({ offen: false, suche: '', treffer: [] as Person[], person: null as Person | null, rolle: 'Verwalter' as BootsmannRolle });
let verwalterTimer: ReturnType<typeof setTimeout> | undefined;
watch(() => neuVerwalter.suche, (s) => {
  clearTimeout(verwalterTimer);
  verwalterTimer = setTimeout(async () => {
    neuVerwalter.treffer = s.trim().length < 2 ? [] : (await api.personen(s).catch(() => [])).filter((p) => p.kontoId !== auth.konto?.id);
  }, 200);
});

async function verwalterAnlegen() {
  const p = neuVerwalter.person;
  if (!p) return;
  const rolle = boot.value?.fremdboot ? 'Verwalter' : neuVerwalter.rolle;
  if (await ausfuehren(() => api.bootsverwalterAnlegen(props.id, p.kontoId, heute, rolle),
    `${p.name} ist jetzt ${rolle === 'Miteigentuemer' ? 'Miteigentümer' : 'Bootsverwalter'}.`)) {
    Object.assign(neuVerwalter, { offen: false, suche: '', treffer: [], person: null, rolle: 'Verwalter' });
  }
}

/** Bootsverwalter ↔ Miteigentümer (privates Boot). */
function rolleUmstellen(b: { id: string; name: string; rolle: BootsmannRolle }) {
  const neu: BootsmannRolle = b.rolle === 'Miteigentuemer' ? 'Verwalter' : 'Miteigentuemer';
  return ausfuehren(() => api.bootsmannRolle(props.id, b.id, neu), `${b.name} ist jetzt ${neu === 'Miteigentuemer' ? 'Miteigentümer' : 'Bootsverwalter'}.`);
}

async function bootsmannBeenden(id: string) {
  if (await ausfuehren(() => api.bootsmannBeenden(props.id, id, beendenBis.value), 'Zuordnung beendet.')) beendenId.value = null;
}

/** Maße; bei Fremdbooten dürfen Werte fehlen (0 = nicht angegeben). */
function masse(b: { laenge: number; breite: number; tiefgang: number; fremdboot: boolean }) {
  const m = (v: number) => (v ? fmtZahl(v, 'm') : '–');
  return `${m(b.laenge)} × ${m(b.breite)}, Tiefgang ${m(b.tiefgang)}`;
}


// ---------- Schäden ----------
// Gasprüfung direkt auf der Seite eintragen (sonst über „Bearbeiten“).
const gasEdit = reactive({ offen: false, bis: '', laeuft: false });
function gasOeffnen() {
  gasEdit.bis = k.value.gaspruefungBis ?? '';
  gasEdit.offen = true;
}
async function gasSpeichern() {
  if (!boot.value) return;
  gasEdit.laeuft = true;
  try {
    await api.bootAendern(boot.value.id, { ...boot.value, kennung: { ...k.value, gaspruefungBis: gasEdit.bis || null } } as BootEingabe);
    gasEdit.offen = false;
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    gasEdit.laeuft = false;
  }
}

const neuSchaden = reactive({ offen: false, titel: '', beschreibung: '' });
const statusForm = reactive<{ id: string | null; status: SchadenStatus; bemerkung: string }>({ id: null, status: 'InArbeit', bemerkung: '' });
const zeigeErledigte = ref(false);
const schaeden = computed(() => (daten.value?.schaeden ?? []).filter((s) => zeigeErledigte.value || s.status !== 'Erledigt'));
const erledigte = computed(() => (daten.value?.schaeden ?? []).filter((s) => s.status === 'Erledigt').length);

async function schadenMelden() {
  if (await ausfuehren(() => api.schadenMelden(props.id, neuSchaden.titel, neuSchaden.beschreibung), 'Schaden gemeldet.')) {
    Object.assign(neuSchaden, { offen: false, titel: '', beschreibung: '' });
  }
}

function statusOeffnen(s: Schaden) {
  Object.assign(statusForm, { id: s.id, status: s.status === 'Offen' ? 'InArbeit' : s.status === 'InArbeit' ? 'Erledigt' : 'Offen', bemerkung: '' });
}

async function statusSpeichern(s: Schaden) {
  if (await ausfuehren(() => api.schadenStatus(props.id, s.id, statusForm.status, statusForm.bemerkung, s.version), 'Schaden aktualisiert.')) {
    statusForm.id = null;
  }
}
</script>

<template>
  <div class="container medium">
    <p class="small"><RouterLink :to="zurueck">← zurück</RouterLink></p>
    <h1 v-if="boot">
      {{ boot.name }}
      <span v-if="boot.vereinsboot" class="tag" style="vertical-align: middle">Vereinsboot</span>
      <span v-if="boot.fremdboot" class="tag" style="vertical-align: middle">vereinsfremd</span>
      <BootKnopf :boot-id="boot.id" :name="boot.name" :anzahl="boot.notizen" style="margin-left: .5rem" />
      <AenderungsHistorie v-if="auth.hat('boote.lesen')" typ="Boot" :id="boot.id" :titel="boot.name" style="margin-left: .5rem; vertical-align: middle" />
      <SeitenKnoepfe ohne-k />
    </h1>
    <h1 v-else-if="kurz">{{ kurz.name }}<span v-if="kurz.vereinsboot" class="tag" style="vertical-align: middle; margin-left: .4rem">Vereinsboot</span><SeitenKnoepfe ohne-k /></h1>
    <h1 v-else>Boot<SeitenKnoepfe ohne-k /></h1>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>

    <template v-if="daten && boot">
      <!-- Stammdaten -->
      <BootFormular v-if="bearbeiten" :boot="boot" @gespeichert="gespeichert" @abbrechen="bearbeiten = false" />
      <section v-else class="card">
        <div class="row" style="justify-content: space-between">
          <h3 style="margin: 0">Bootsdaten</h3>
          <span class="row" style="gap: .4rem">
            <BootAktePdf :boot-id="boot.id" :name="boot.name" />
            <button v-if="daten.darfBearbeiten" type="button" class="btn small secondary" @click="bearbeiten = true">Bearbeiten</button>
          </span>
        </div>
        <dl class="daten">
          <dt>Bootstyp</dt><dd>{{ BOOTSART[boot.art]?.text ?? '–' }}<span v-if="boot.kiel" class="small muted"> (sollte nicht trockenfallen)</span></dd>
          <dt>Typ</dt><dd>{{ boot.typ || '–' }}</dd>
          <dt>Maße</dt><dd v-if="boot.fremdboot && !boot.laenge" class="muted">nicht angegeben</dd><dd v-else>{{ masse(boot) }}</dd>
          <dt>Gewicht</dt><dd>{{ boot.gewichtKg ? fmtZahl(boot.gewichtKg, 'kg') : '–' }}</dd>
          <dt>Kennzeichen</dt><dd>{{ boot.kennzeichen || '–' }}</dd>
          <dt>{{ boot.fremdboot ? 'Eigner / Vercharterer' : 'Eigner' }}</dt>
          <dd>
            <template v-if="boot.vereinsboot">Verein</template>
            <template v-else-if="boot.fremdboot">{{ boot.fremdEigner || '–' }}</template>
            <RouterLink v-else-if="boot.eignerId && auth.hat('mitglieder.lesen')" :to="`/mitglieder/${boot.eignerId}?tab=hafen`">{{ boot.eigner }}</RouterLink>
            <template v-else>{{ boot.eigner }}</template>
          </dd>
          <template v-if="!boot.fremdboot"><dt>Platz</dt></template>
          <dd v-if="!boot.fremdboot"><span v-for="p in boot.plaetze" :key="p" class="tag">{{ p }}</span><span v-if="!boot.plaetze.length" class="muted">kein Vereinsplatz</span></dd>
          <template v-if="boot.liegeort"><dt>Liegeort</dt><dd>{{ boot.liegeort }}</dd></template>
          <dt>AIS</dt>
          <dd>{{ boot.ais ? 'vorhanden' : 'nicht vorhanden' }}</dd>
          <dt>Position im Verein</dt>
          <dd>{{ AIS_TRACKING[boot.aisTracking]?.text }} <span class="small muted">({{ AIS_TRACKING[boot.aisTracking]?.hinweis }})</span></dd>
          <template v-if="k.segelnummer"><dt>Segelnummer</dt><dd>{{ k.segelnummer }}</dd></template>
          <template v-if="k.eni || k.mmsi || k.rufzeichen || k.atis"><dt>Kennung</dt>
            <dd><span v-if="k.eni">ENI {{ k.eni }}</span><span v-if="k.mmsi"><template v-if="k.eni"> · </template>MMSI {{ k.mmsi }}</span>
              <span v-if="k.rufzeichen"><template v-if="k.eni || k.mmsi"> · </template>Rufzeichen {{ k.rufzeichen }}</span>
              <span v-if="k.atis"><template v-if="k.eni || k.mmsi || k.rufzeichen"> · </template>ATIS {{ k.atis }}</span></dd></template>
          <template v-if="k.baujahr || k.werft"><dt>Bau</dt><dd>{{ [k.werft, k.baujahr].filter(Boolean).join(', ') }}</dd></template>
          <template v-if="k.masthoehe"><dt>Masthöhe</dt><dd>{{ fmtZahl(k.masthoehe, 'm') }} über Wasser</dd></template>
          <template v-if="k.yardstick"><dt>Yardstick</dt><dd>{{ k.yardstick }}<span v-if="k.yardstickQuelle" class="small muted"> ({{ k.yardstickQuelle }})</span></dd></template>
          <dt>Gasanlage</dt>
          <dd v-if="k.gasanlage">ja · Prüfung <template v-if="k.gaspruefungBis">gültig bis {{ fmtTag(k.gaspruefungBis) }}
            <span v-if="k.gaspruefungBis < heute" class="tag bad">fällig</span></template><span v-else class="tag warn">nicht eingetragen</span>
            <button v-if="daten.darfBearbeiten && !gasEdit.offen" type="button" class="link small" @click="gasOeffnen">ändern</button>
            <form v-if="gasEdit.offen" class="row" style="gap: .4rem; margin-top: .3rem" @submit.prevent="gasSpeichern">
              <input v-model="gasEdit.bis" type="date" aria-label="Gasprüfung gültig bis" />
              <button class="btn small" type="submit" :disabled="gasEdit.laeuft">Speichern</button>
              <button class="btn small secondary" type="button" @click="gasEdit.offen = false">Abbrechen</button>
            </form></dd>
          <dd v-else class="muted">keine</dd>
        </dl>
        <p v-if="daten.darfBearbeiten && !daten.darfVerwalten && !boot.fremdboot" class="small muted" style="margin-bottom: 0">
          Du kannst die Bootsdaten pflegen; Eigner und Liegeplatz vergibt der Hafenwart.
        </p>
      </section>
      <BootHaftpflicht v-if="!boot.fremdboot" :boot-id="boot.id" :lieger="boot.plaetze.length > 0" />
      <BootBeschreibung :boot-id="boot.id" />
      <BilderGalerie typ="Boot" :objekt-id="boot.id" :titel="`Bilder von ${boot.name}`"
        :hinweis="boot.vereinsboot ? 'Bilder pflegen die Bootsleute, Vorstand und Geschäftsstelle.' : boot.fremdboot ? 'Bilder laden die Verwalter und wer an Bord ist hoch. Ortsdaten im Foto werden beim Hochladen entfernt.' : 'Bilder laden der Eigner und die Bootsverwalter hoch. Ortsdaten im Foto werden beim Hochladen entfernt.'" />

      <BordKarte :boot-id="boot.id" :boot-name="boot.name" @geaendert="laden" />
      <BootFahrten :boot-id="boot.id" />
      <BootReservierungen v-if="boot.reservierbar" :boot-id="boot.id" :vereinsboot="boot.vereinsboot" />
      <BootPolare :boot-id="boot.id" />

      <!-- Bootsverwalter (privates Boot, Fremdboot) -->
      <section v-if="!boot.vereinsboot && (boot.fremdboot || daten.darfBootsleute || daten.bootsleute.length)" class="card">
        <div class="row" style="justify-content: space-between">
          <h3 style="margin: 0">Bootsverwalter</h3>
          <button v-if="daten.darfBootsleute && !neuVerwalter.offen" type="button" class="btn small secondary"
            @click="neuVerwalter.offen = true">Verwalter eintragen</button>
        </div>
        <p v-if="boot.fremdboot" class="small muted">Vereinsfremdes Boot (Charter, Mitfahrt). Verwalter und wer gerade an Bord ist pflegen Bootsdaten
          und Bilder und tragen weitere Verwalter ein. Boot und Logbuch bleiben für den nächsten Törn.</p>
        <p v-else class="small muted">Bootsverwalter haben für dieses Boot dieselben Rechte wie der Eigner: Bootsdaten, Bilder, Haftpflicht, Schäden, Bootsakte.
          Eintragen und beenden können der Eigner und die Miteigentümer.</p>
        <form v-if="neuVerwalter.offen" class="einschub" @submit.prevent="verwalterAnlegen">
          <div class="field">
            <label for="bv-suche">Mitglied (mit Zugang zur App)</label>
            <div v-if="neuVerwalter.person" class="row"><strong>{{ neuVerwalter.person.name }}</strong>
              <button class="link small" type="button" @click="neuVerwalter.person = null">ändern</button></div>
            <template v-else>
              <input id="bv-suche" v-model="neuVerwalter.suche" placeholder="Name eingeben …" autocomplete="off" />
              <ul v-if="neuVerwalter.treffer.length" class="liste small">
                <li v-for="p in neuVerwalter.treffer" :key="p.kontoId">
                  <button class="link" type="button" @click="neuVerwalter.person = p">{{ p.name }}</button></li>
              </ul>
            </template>
          </div>
          <div v-if="!boot.fremdboot" class="field">
            <label for="bv-rolle">Rolle</label>
            <select id="bv-rolle" v-model="neuVerwalter.rolle" style="width: auto">
              <option value="Verwalter">Bootsverwalter</option>
              <option value="Miteigentuemer">Miteigentümer (darf auch Verwalter eintragen)</option>
            </select>
          </div>
          <div class="row">
            <button class="btn small" type="submit" :disabled="!neuVerwalter.person">Eintragen</button>
            <button class="btn secondary small" type="button" @click="neuVerwalter.offen = false">Abbrechen</button>
          </div>
        </form>
        <p v-if="!daten.bootsleute.length" class="muted" style="margin-bottom: 0">Noch keine Bootsverwalter eingetragen.</p>
        <ul v-else class="liste">
          <li v-for="b in daten.bootsleute" :key="b.id" :style="aktiv(b) ? '' : 'color: var(--muted)'">
            <div class="row">
              <strong>{{ b.name }}</strong>
              <span v-if="b.rolle === 'Miteigentuemer'" class="tag">Miteigentümer</span>
              <span class="small muted">ab {{ fmtTag(b.von) }}<template v-if="b.bis"> bis {{ fmtTag(b.bis) }}</template></span>
              <span class="spacer"></span>
              <button v-if="!boot.fremdboot && daten.darfBootsleute && (!b.bis || b.bis >= heute) && beendenId !== b.id" class="link small" type="button"
                @click="rolleUmstellen(b)">{{ b.rolle === 'Miteigentuemer' ? 'nur Verwalter' : 'zum Miteigentümer' }}</button>
              <button v-if="daten.darfBootsleute && (!b.bis || b.bis >= heute) && beendenId !== b.id" class="link small" type="button"
                @click="beendenId = b.id; beendenBis = heute < b.von ? b.von : heute">beenden</button>
            </div>
            <form v-if="beendenId === b.id" class="row" @submit.prevent="bootsmannBeenden(b.id)">
              <label :for="`bv-bis-${b.id}`" style="margin: 0">letzter Tag</label>
              <input :id="`bv-bis-${b.id}`" v-model="beendenBis" type="date" style="width: auto" required />
              <button class="btn small" type="submit">Beenden</button>
              <button class="btn secondary small" type="button" @click="beendenId = null">Abbrechen</button>
            </form>
          </li>
        </ul>
      </section>

      <!-- Bootsleute -->
      <section v-if="boot.vereinsboot" class="card">
        <div class="row" style="justify-content: space-between">
          <h3 style="margin: 0">Bootsleute</h3>
          <span class="row" style="gap: .4rem">
            <button v-if="daten.darfEinweisen && !einweisung.offen" type="button" class="btn small secondary" @click="einweisungOeffnen">Einweisung eintragen</button>
            <button v-if="daten.darfBootsleute && !neuLeute.offen" type="button" class="btn small" @click="neuLeute.offen = true">Bootsmann eintragen</button>
          </span>
        </div>
        <form v-if="einweisung.offen" class="einschub" @submit.prevent="einweisungEintragen">
          <div class="field">
            <label for="ew-suche">Eingewiesen wurde</label>
            <div v-if="einweisung.person" class="row"><strong>{{ einweisung.person.name }}</strong>
              <button class="link small" type="button" @click="einweisung.person = null">ändern</button></div>
            <template v-else>
              <input id="ew-suche" v-model="einweisung.suche" placeholder="Name eingeben …" autocomplete="off" />
              <ul v-if="einweisung.treffer.length" class="liste small">
                <li v-for="p in einweisung.treffer" :key="p.kontoId"><button class="link" type="button" @click="einweisung.person = p">{{ p.name }}</button></li>
              </ul>
            </template>
          </div>
          <div class="fields">
            <div class="field">
              <label for="ew-einweiser">Eingewiesen durch</label>
              <div v-if="!einweisung.einweiser && !einweisung.einweiserSuche" class="row"><span>mich ({{ auth.konto?.name }})</span>
                <button class="link small" type="button" @click="einweisung.einweiserSuche = ' '">andere Person</button></div>
              <div v-else-if="einweisung.einweiser" class="row"><strong>{{ einweisung.einweiser.name }}</strong>
                <button class="link small" type="button" @click="einweisung.einweiser = null; einweisung.einweiserSuche = ''">ändern</button></div>
              <template v-else>
                <input id="ew-einweiser" v-model="einweisung.einweiserSuche" placeholder="Name eingeben …" autocomplete="off" />
                <ul v-if="einweisung.einweiserTreffer.length" class="liste small">
                  <li v-for="p in einweisung.einweiserTreffer" :key="p.kontoId">
                    <button class="link" type="button" @click="einweisung.einweiser = p">{{ p.name }}</button></li>
                </ul>
              </template>
            </div>
            <div class="field"><label for="ew-datum">am</label><input id="ew-datum" v-model="einweisung.datum" type="date" :max="heute" required /></div>
          </div>
          <div class="row">
            <button class="btn small" type="submit" :disabled="!einweisung.person">Eintragen</button>
            <button class="btn secondary small" type="button" @click="einweisung.offen = false">Abbrechen</button>
          </div>
        </form>
        <form v-if="neuLeute.offen" class="einschub" @submit.prevent="bootsmannAnlegen">
          <div class="field">
            <label>Mitglied</label>
            <div v-if="neuLeute.mitglied" class="row"><strong>{{ neuLeute.mitglied.vorname }} {{ neuLeute.mitglied.nachname }}</strong>
              <button class="link small" type="button" @click="neuLeute.mitglied = null">ändern</button></div>
            <MitgliedSuche v-else :ausschliessen="daten.bootsleute.filter((b) => !b.bis).map((b) => b.mitgliedId)" @waehlen="(m) => (neuLeute.mitglied = m)" />
          </div>
          <div class="fields">
            <div class="field">
              <label for="bm-rolle">Rolle</label>
              <select id="bm-rolle" v-model="neuLeute.rolle"><option value="Bootsmann">Bootsmann</option><option value="Stellvertreter">Stellvertretung</option></select>
            </div>
            <div class="field"><label for="bm-von">ab</label><input id="bm-von" v-model="neuLeute.von" type="date" required /></div>
          </div>
          <div class="row">
            <button class="btn small" type="submit" :disabled="!neuLeute.mitglied">Eintragen</button>
            <button class="btn secondary small" type="button" @click="neuLeute.offen = false">Abbrechen</button>
          </div>
        </form>
        <p v-if="!bootsleuteOhneEingewiesene.length" class="muted">Noch keine Bootsleute eingetragen.</p>
        <div v-else class="table-wrap">
          <table>
            <thead><tr><th>Name</th><th>Rolle</th><th>Kontakt</th><th>Zeitraum</th><th v-if="daten.darfBootsleute"></th></tr></thead>
            <tbody>
              <template v-for="b in bootsleuteOhneEingewiesene" :key="b.id">
                <tr :style="aktiv(b) ? '' : 'color: var(--muted)'">
                  <td>
                    <RouterLink v-if="auth.hat('mitglieder.lesen')" :to="`/mitglieder/${b.mitgliedId}?tab=hafen`">{{ b.name }}</RouterLink>
                    <template v-else>{{ b.name }}</template>
                  </td>
                  <td>{{ b.rolle === 'Bootsmann' ? 'Bootsmann' : b.rolle === 'Verwalter' ? 'Bootsverwalter' : 'Stellvertretung' }}</td>
                  <td class="small">
                    <a v-if="b.telefon" :href="`tel:${b.telefon}`">{{ b.telefon }}</a>
                    <template v-if="b.telefon && b.email"> · </template>
                    <a v-if="b.email" :href="`mailto:${b.email}`">{{ b.email }}</a>
                  </td>
                  <td>ab {{ fmtTag(b.von) }}<template v-if="b.bis"> bis {{ fmtTag(b.bis) }}</template></td>
                  <td v-if="daten.darfBootsleute" class="zahl">
                    <button v-if="!b.bis || b.bis >= heute" class="link small" type="button" @click="beendenId = b.id; beendenBis = heute < b.von ? b.von : heute">beenden</button>
                  </td>
                </tr>
                <tr v-if="beendenId === b.id">
                  <td colspan="5">
                    <form class="row" @submit.prevent="bootsmannBeenden(b.id)">
                      <label for="bm-bis" style="margin: 0">letzter Tag</label>
                      <input id="bm-bis" v-model="beendenBis" type="date" style="width: auto" required />
                      <button class="btn small" type="submit">Beenden</button>
                      <button class="btn secondary small" type="button" @click="beendenId = null">Abbrechen</button>
                    </form>
                  </td>
                </tr>
              </template>
            </tbody>
          </table>
        </div>
        <h4 style="margin: 1rem 0 .3rem">Eingewiesen <span class="small muted" style="font-weight: normal">– Mitverwalter des Bootes</span></h4>
        <p v-if="!eingewiesene.length" class="small muted" style="margin: 0">Noch niemand eingewiesen.</p>
        <ul v-else class="liste">
          <li v-for="b in eingewiesene" :key="b.id" :style="aktiv(b) ? '' : 'color: var(--muted)'">
            <div class="row">
              <strong>{{ b.name }}</strong>
              <span class="small muted">eingewiesen am {{ fmtTag(b.von) }}<template v-if="b.einweiser"> durch {{ b.einweiser }}</template><template v-if="b.bis"> · bis {{ fmtTag(b.bis) }}</template></span>
              <span class="spacer"></span>
              <button v-if="(daten.darfBootsleute || daten.darfEinweisen) && (!b.bis || b.bis >= heute) && beendenId !== b.id" class="link small" type="button"
                @click="beendenId = b.id; beendenBis = heute < b.von ? b.von : heute">beenden</button>
            </div>
            <form v-if="beendenId === b.id" class="row" @submit.prevent="bootsmannBeenden(b.id)">
              <label :for="`ew-bis-${b.id}`" style="margin: 0">letzter Tag</label>
              <input :id="`ew-bis-${b.id}`" v-model="beendenBis" type="date" style="width: auto" required />
              <button class="btn small" type="submit">Beenden</button>
              <button class="btn secondary small" type="button" @click="beendenId = null">Abbrechen</button>
            </form>
          </li>
        </ul>
        <p class="small muted" style="margin-bottom: 0">Eingewiesene haben am Boot dieselben Rechte wie die Bootsleute (Bootsdaten, Logbuch, Ein- und Aussteigen,
          Mitfahrer eintragen). Einweisungen tragen Bootsmann, Stellvertretung und der Hafenwart ein.</p>
      </section>

      <!-- Schäden -->
      <section class="card">
        <div class="row" style="justify-content: space-between">
          <h3 style="margin: 0">Schadensmeldungen</h3>
          <div class="row">
            <label v-if="erledigte" class="check small"><input v-model="zeigeErledigte" type="checkbox" /> erledigte zeigen ({{ erledigte }})</label>
            <button v-if="!neuSchaden.offen" type="button" class="btn small" @click="neuSchaden.offen = true">Schaden melden</button>
          </div>
        </div>
        <form v-if="neuSchaden.offen" class="einschub" @submit.prevent="schadenMelden">
          <div class="field"><label for="sch-t">Was ist kaputt?</label><input id="sch-t" v-model="neuSchaden.titel" required maxlength="200" placeholder="z. B. Fockschot gerissen" /></div>
          <div class="field"><label for="sch-b">Beschreibung (optional)</label><textarea id="sch-b" v-model="neuSchaden.beschreibung" rows="3" maxlength="2000" placeholder="Wo, wie groß, ist das Boot noch nutzbar?"></textarea></div>
          <div class="row">
            <button class="btn small" type="submit" :disabled="!neuSchaden.titel.trim()">Melden</button>
            <button class="btn secondary small" type="button" @click="neuSchaden.offen = false">Abbrechen</button>
          </div>
        </form>
        <p v-if="!schaeden.length" class="muted">{{ erledigte ? 'Keine offenen Schäden.' : 'Keine Schäden gemeldet.' }}</p>
        <ul v-else class="schaeden">
          <li v-for="s in schaeden" :key="s.id">
            <div class="row" style="align-items: baseline">
              <span class="tag" :class="SCHADEN_STATUS[s.status]?.klasse">{{ SCHADEN_STATUS[s.status]?.text }}</span>
              <strong>{{ s.titel }}</strong>
              <span class="spacer"></span>
              <button v-if="daten.darfBearbeiten && statusForm.id !== s.id" class="link small" type="button" @click="statusOeffnen(s)">Status ändern</button>
            </div>
            <p v-if="s.beschreibung" class="small" style="margin: .2rem 0; white-space: pre-wrap">{{ s.beschreibung }}</p>
            <div class="small muted">gemeldet {{ fmt.format(new Date(s.gemeldetAm)) }}<template v-if="s.gemeldetVon"> von {{ s.gemeldetVon }}</template>
              <template v-if="s.erledigtAm"> · erledigt {{ fmt.format(new Date(s.erledigtAm)) }}</template></div>
            <form v-if="statusForm.id === s.id" class="row einschub" @submit.prevent="statusSpeichern(s)">
              <select v-model="statusForm.status" style="width: auto" aria-label="Neuer Status">
                <option value="Offen">offen</option><option value="InArbeit">in Arbeit</option><option value="Erledigt">erledigt</option>
              </select>
              <input v-model="statusForm.bemerkung" maxlength="1000" placeholder="Bemerkung, z. B. Ersatzteil bestellt" style="flex: 1; min-width: 12rem" />
              <button class="btn small" type="submit">Speichern</button>
              <button class="btn secondary small" type="button" @click="statusForm.id = null">Abbrechen</button>
            </form>
          </li>
        </ul>
      </section>

      <section class="card">
        <div class="row" style="justify-content: space-between">
          <h3 style="margin: 0">Historie</h3>
          <button type="button" class="btn small secondary" @click="historieOffen = true">Historie &amp; Kommentare</button>
        </div>
        <p class="small muted" style="margin-bottom: 0">
          Jede Änderung an Bootsdaten, Platz, Bootsleuten und Schäden wird automatisch eingetragen. Freie Einträge (Kommentare) kann jeder schreiben,
          der das Boot sieht – auch über das [K] oben.
        </p>
      </section>
      <BootHistorieDialog v-if="historieOffen" :boot-id="boot.id" :titel="boot.name" @schliessen="historieOffen = false; laden()" />
    </template>
    <template v-else-if="kurz">
      <section class="card">
        <dl class="daten">
          <dt>Länge</dt><dd>{{ fmtZahl(kurz.laenge, 'm') }}</dd>
          <dt>Eigner</dt><dd>{{ kurz.eigner }}</dd>
        </dl>
      </section>
      <BootBeschreibung :boot-id="kurz.id" />
      <BordKarte :boot-id="kurz.id" :boot-name="kurz.name" @geaendert="laden" />
      <BootFahrten :boot-id="kurz.id" />
      <BootReservierungen v-if="kurz.reservierbar" :boot-id="kurz.id" :vereinsboot="kurz.vereinsboot" />
      <BootPolare :boot-id="kurz.id" />
      <!-- Vereinsboot: jedes Mitglied kann einen Schaden melden -->
      <section v-if="kurz.vereinsboot" class="card">
        <div class="row" style="justify-content: space-between">
          <h3 style="margin: 0">Schaden melden</h3>
          <button v-if="!neuSchaden.offen" type="button" class="btn small" @click="neuSchaden.offen = true">Schaden melden</button>
        </div>
        <p class="small muted">Etwas kaputt am Vereinsboot? Die Bootsleute und der Hafenwart sehen deine Meldung am Boot und kümmern sich darum.</p>
        <form v-if="neuSchaden.offen" class="einschub" @submit.prevent="schadenMelden">
          <div class="field"><label for="sch-kt">Was ist kaputt?</label><input id="sch-kt" v-model="neuSchaden.titel" required maxlength="200" placeholder="z. B. Fockschot gerissen" /></div>
          <div class="field"><label for="sch-kb">Beschreibung (optional)</label><textarea id="sch-kb" v-model="neuSchaden.beschreibung" rows="3" maxlength="2000" placeholder="Wo, wie groß, ist das Boot noch nutzbar?"></textarea></div>
          <div class="row">
            <button class="btn small" type="submit" :disabled="!neuSchaden.titel.trim()">Melden</button>
            <button class="btn secondary small" type="button" @click="neuSchaden.offen = false">Abbrechen</button>
          </div>
        </form>
      </section>
      <BilderGalerie typ="Boot" :objekt-id="kurz.id" :titel="`Bilder von ${kurz.name}`" />
    </template>
    <p v-else-if="!fehler" class="muted">Lade …</p>
    <p v-else><button type="button" class="btn secondary small" @click="router.push(zurueck)">Zurück</button></p>
  </div>
</template>

<style scoped>
section.card { margin-bottom: 1rem; }
.daten { display: grid; grid-template-columns: max-content 1fr; gap: .3rem 1rem; margin: .75rem 0 .5rem; }
.daten dt { color: var(--muted); }
.daten dd { margin: 0; }
.einschub { margin: .75rem 0; padding: .75rem; border: 1px solid var(--line); border-radius: 8px; }
.schaeden { list-style: none; margin: .5rem 0 0; padding: 0; }
.schaeden li { border-top: 1px solid var(--line); padding: .5rem 0; }
</style>
