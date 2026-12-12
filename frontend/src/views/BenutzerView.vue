<script setup lang="ts">
import { computed, reactive, ref } from 'vue';
import { api } from '@/api/client';
import type { BenutzerEingabe, BenutzerZeile, MitgliedListe, RolleInfo } from '@/api/types';
import MitgliedSuche from '@/components/MitgliedSuche.vue';
import AenderungsHistorie from '@/components/AenderungsHistorie.vue';
import { fmtRelativ, fmtTag, fmtZeit } from '@/format';
import { useAuthStore } from '@/stores/auth';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';

/** Benutzer (Anmeldekonten): Mitglied zuordnen, Berechtigungsgruppen zuweisen (optional befristet), sperren, Kennwort neu vergeben. */
const auth = useAuthStore();
const RECHT_TEXT: Record<string, string> = {
  'mitglieder.lesen': 'Mitglieder lesen', 'mitglieder.bearbeiten': 'Mitglieder bearbeiten', 'gruppen.bearbeiten': 'Gruppen bearbeiten',
  'events.bearbeiten': 'Termine bearbeiten', 'chat.moderieren': 'Chat moderieren', 'chat.verwalten': 'Chat verwalten (Kanäle löschen, Beiträge entfernen)', 'beitraege.lesen': 'Beiträge lesen',
  'beitraege.bearbeiten': 'Beiträge bearbeiten', 'arbeitsstunden.bestaetigen': 'Arbeitsstunden bestätigen',
  'arbeitsstunden.stundenzettel': 'Stundenzettel zentral eingeben',
  'arbeitsdienst.einladen': 'Arbeitsdienste einladen', 'hafen.lesen': 'Hafen lesen', 'hafen.bearbeiten': 'Hafen bearbeiten',
  'boote.lesen': 'Alle Bootsdaten sehen', 'boote.bearbeiten': 'Boote bearbeiten',
  'versicherung.pruefen': 'Haftpflicht-Nachweise prüfen, auswerten und erinnern',
  'schluessel.lesen': 'Tore und Schlüssel sehen', 'schluessel.bearbeiten': 'Schlüssel und Chips verwalten (ausgeben, programmieren)',
  'system.module': 'Module verwalten', 'system.mail': 'Postausgang', 'system.benutzer': 'Benutzer verwalten',
  'system.protokoll': 'Protokoll einsehen', 'system.ki': 'KI-Assistent einrichten (Anbieter, API-Schlüssel, Tageslimit)',
  'ki.nutzen': 'KI-Assistent benutzen', 'bilder.verwalten': 'Bilder von Vereinsbooten pflegen, unpassende Bilder entfernen',
};

const benutzer = ref<BenutzerZeile[]>([]);
const rollen = ref<RolleInfo[]>([]);
const fehler = ref('');
const meldung = ref('');
const kennwort = ref<{ name: string; email: string; kennwort: string } | null>(null);
const suche = ref('');
const filterRolle = ref('');
const nurGesperrt = ref(false);

const rolleName = (id: string) => rollen.value.find((r) => r.id === id)?.name ?? '?';
const gefiltert = computed(() => {
  const s = suche.value.trim().toLowerCase();
  return benutzer.value.filter((b) => (!s || `${b.name} ${b.email} ${b.mitglied?.mitgliedsnummer ?? ''}`.toLowerCase().includes(s))
    && (!filterRolle.value || b.rollen.some((r) => r.rolleId === filterRolle.value))
    && (!nurGesperrt.value || b.gesperrt || b.gesperrtBis));
});

// Formular: id null = neu
const form = reactive<BenutzerEingabe & { offen: boolean; id: string | null; mitgliedName: string }>({
  offen: false, id: null, mitgliedName: '', email: '', name: '', mitgliedId: null, rollen: [], gesperrt: false,
});
const zugeordnet = computed(() => new Set(benutzer.value.filter((b) => b.mitglied && b.id !== form.id).map((b) => b.mitglied!.id)));

async function laden() {
  try {
    [benutzer.value, rollen.value] = await Promise.all([api.benutzer(), api.benutzerRollen()]);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}
void laden();

/** Vorübergehende Sperre nach Fehlversuchen aufheben (Anmeldeschutz). */
async function sperreAufheben(b: BenutzerZeile) {
  if (!b.sperreId || !window.confirm(`Sperre für ${b.email} aufheben?`)) return;
  try {
    await api.sperreAufheben(b.sperreId);
    meldung.value = `Sperre für ${b.email} aufgehoben.`;
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

function neu() {
  const standard = rollen.value.find((r) => r.name === 'Mitglied');
  Object.assign(form, { offen: true, id: null, mitgliedName: '', email: '', name: '', mitgliedId: null, gesperrt: false,
    rollen: standard ? [{ rolleId: standard.id, gueltigBis: null }] : [] });
  kennwort.value = null;
}

function bearbeiten(b: BenutzerZeile) {
  Object.assign(form, { offen: true, id: b.id, mitgliedName: b.mitglied ? `${b.mitglied.name} (${b.mitglied.mitgliedsnummer})` : '',
    email: b.email, name: b.name, mitgliedId: b.mitglied?.id ?? null, gesperrt: b.gesperrt, rollen: b.rollen.map((r) => ({ ...r })) });
  kennwort.value = null;
}

function mitgliedWaehlen(m: MitgliedListe) {
  form.mitgliedId = m.id;
  form.mitgliedName = `${m.vorname} ${m.nachname} (${m.mitgliedsnummer})`;
  if (!form.name) form.name = `${m.vorname} ${m.nachname}`;
  if (!form.email) form.email = m.email;
}

function hatRolle(id: string) { return form.rollen.some((r) => r.rolleId === id); }
function rolleUmschalten(id: string) {
  form.rollen = hatRolle(id) ? form.rollen.filter((r) => r.rolleId !== id) : [...form.rollen, { rolleId: id, gueltigBis: null }];
}

async function speichern() {
  fehler.value = '';
  meldung.value = '';
  const daten: BenutzerEingabe = { email: form.email, name: form.name, mitgliedId: form.mitgliedId, gesperrt: form.gesperrt,
    rollen: form.rollen.map((r) => ({ rolleId: r.rolleId, gueltigBis: r.gueltigBis || null })) };
  try {
    if (form.id) {
      await api.benutzerAendern(form.id, daten);
      meldung.value = `Benutzer „${form.name || form.email}“ gespeichert.`;
    } else {
      const r = await api.benutzerAnlegen(daten);
      kennwort.value = { name: form.name || form.mitgliedName, email: form.email, kennwort: r.kennwort };
    }
    form.offen = false;
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function neuesKennwort() {
  if (!form.id || !window.confirm(`Neues Kennwort für „${form.name}“ erzeugen? Das alte gilt dann nicht mehr, laufende Sitzungen werden beendet.`)) return;
  try {
    const r = await api.benutzerKennwort(form.id);
    kennwort.value = { name: form.name, email: form.email, kennwort: r.kennwort };
    form.offen = false;
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function kopieren() {
  if (kennwort.value) await navigator.clipboard?.writeText(kennwort.value.kennwort).catch(() => undefined);
}
</script>

<template>
  <div class="container">
    <div class="row" style="margin-bottom: .75rem">
      <h1 style="margin: 0; border: 0">Benutzer<SeitenKnoepfe /></h1>
      <span class="spacer"></span>
      <button class="btn" type="button" @click="neu">Neuer Benutzer</button>
    </div>
    <p class="small muted">Ein Benutzer ist ein Anmeldekonto. Er wird einem Mitglied zugeordnet und bekommt Berechtigungsgruppen;
      die Rechte ergeben sich aus allen zugewiesenen Gruppen. Eine Befristung (z. B. Amtszeit) beendet die Gruppe automatisch.</p>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>
    <div v-if="kennwort" class="alert ok">
      <strong>Kennwort für {{ kennwort.name }} ({{ kennwort.email }}):</strong>
      <code style="font-size: 1.1rem; margin: 0 .5rem">{{ kennwort.kennwort }}</code>
      <button type="button" class="btn secondary small" @click="kopieren">Kopieren</button>
      <div class="small">Wird nur jetzt angezeigt. Bitte sicher weitergeben; das Mitglied sollte es nach der ersten Anmeldung ändern.</div>
    </div>

    <form v-if="form.offen" class="card" style="margin-bottom: 1rem" @submit.prevent="speichern">
      <h3 style="margin-top: 0">{{ form.id ? `Benutzer „${form.name}“ bearbeiten` : 'Neuer Benutzer' }}</h3>
      <div class="field">
        <label>Mitglied</label>
        <div v-if="form.mitgliedId" class="row"><strong>{{ form.mitgliedName }}</strong>
          <button class="link small" type="button" @click="form.mitgliedId = null; form.mitgliedName = ''">ändern / entfernen</button></div>
        <template v-else>
          <MitgliedSuche platzhalter="Mitglied suchen (Name oder Nummer)" :ausschliessen="[...zugeordnet]" @waehlen="mitgliedWaehlen" />
          <div class="small muted">Ohne Mitglied möglich (z. B. Steuerberater, externe Kasse).</div>
        </template>
      </div>
      <div class="fields">
        <div class="field"><label for="un">Anzeigename</label><input id="un" v-model="form.name" maxlength="200" placeholder="aus dem Mitglied" /></div>
        <div class="field"><label for="ue">E-Mail (Anmeldung)</label><input id="ue" v-model="form.email" type="email" maxlength="320" required /></div>
      </div>
      <div class="field">
        <label>Berechtigungsgruppen</label>
        <div class="table-wrap">
          <table>
            <tbody>
              <tr v-for="r in rollen" :key="r.id">
                <td style="width: 12rem"><label class="check"><input type="checkbox" :checked="hatRolle(r.id)" @change="rolleUmschalten(r.id)" /> <strong>{{ r.name }}</strong></label></td>
                <td class="small muted">{{ r.rechte.length ? r.rechte.map((x) => RECHT_TEXT[x] ?? x).join(' · ') : 'Grundrechte (Kalender, Chat, eigenes Profil)' }}</td>
                <td style="width: 12rem">
                  <template v-if="hatRolle(r.id)">
                    <label class="small muted" :for="`gb-${r.id}`">gültig bis</label>
                    <input :id="`gb-${r.id}`" v-model="form.rollen.find((x) => x.rolleId === r.id)!.gueltigBis" type="date" style="width: auto" />
                  </template>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>
      <label v-if="form.id" class="check" style="margin-bottom: .75rem"><input v-model="form.gesperrt" type="checkbox" :disabled="form.id === auth.konto?.id" />
        Gesperrt (keine Anmeldung möglich, laufende Sitzungen werden beendet)</label>
      <div class="row">
        <button class="btn small" type="submit">{{ form.id ? 'Speichern' : 'Anlegen & Kennwort erzeugen' }}</button>
        <button class="btn secondary small" type="button" @click="form.offen = false">Abbrechen</button>
        <span class="spacer"></span>
        <AenderungsHistorie v-if="form.id" typ="Konto" :id="form.id" :titel="form.name" />
        <button v-if="form.id" class="btn secondary small" type="button" @click="neuesKennwort">Neues Kennwort</button>
      </div>
    </form>

    <div class="row" style="margin-bottom: .6rem">
      <input v-model="suche" placeholder="Name, E-Mail oder Mitgliedsnummer" style="max-width: 20rem" />
      <select v-model="filterRolle" style="width: auto" aria-label="Berechtigungsgruppe">
        <option value="">alle Gruppen</option>
        <option v-for="r in rollen" :key="r.id" :value="r.id">{{ r.name }} ({{ r.benutzer }})</option>
      </select>
      <label class="check"><input v-model="nurGesperrt" type="checkbox" /> nur gesperrte</label>
      <span class="spacer"></span>
      <span class="small muted">{{ gefiltert.length }} von {{ benutzer.length }}</span>
    </div>
    <div class="table-wrap">
      <table>
        <thead><tr><th>Benutzer</th><th>Mitglied</th><th>Berechtigungsgruppen</th><th>zuletzt aktiv</th><th>Status</th></tr></thead>
        <tbody>
          <tr v-for="b in gefiltert" :key="b.id" class="klickbar" :class="{ gewaehlt: form.offen && form.id === b.id }" @click="bearbeiten(b)">
            <td><strong>{{ b.name }}</strong><div class="small muted">{{ b.email }}</div></td>
            <td>
              <RouterLink v-if="b.mitglied" :to="`/mitglieder/${b.mitglied.id}`" @click.stop>{{ b.mitglied.name }}</RouterLink>
              <span v-if="b.mitglied" class="small muted"> {{ b.mitglied.mitgliedsnummer }}</span>
              <span v-else class="small muted">– kein Mitglied –</span>
            </td>
            <td>
              <span v-for="r in b.rollen" :key="r.rolleId" class="tag" :title="r.gueltigBis ? `bis ${fmtTag(r.gueltigBis)}` : undefined">
                {{ rolleName(r.rolleId) }}<template v-if="r.gueltigBis"> · bis {{ fmtTag(r.gueltigBis) }}</template></span>
            </td>
            <td class="small">{{ b.zuletztAktiv ? fmtRelativ(b.zuletztAktiv) : 'nie' }}</td>
            <td>
              <span class="tag" :class="b.gesperrt ? 'bad' : 'ok'">{{ b.gesperrt ? 'gesperrt' : 'aktiv' }}</span>
              <template v-if="b.gesperrtBis && b.sperreId">
                <span class="tag warn" :title="'Nach Fehlversuchen vorübergehend gesperrt'">bis {{ fmtZeit(b.gesperrtBis) }}</span>
                <button type="button" class="link small" @click.stop="sperreAufheben(b)">aufheben</button>
              </template>
            </td>
          </tr>
          <tr v-if="gefiltert.length === 0"><td colspan="5" class="muted">Keine Benutzer gefunden.</td></tr>
        </tbody>
      </table>
    </div>
  </div>
</template>
