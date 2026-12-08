<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { api, herunterladen } from '@/api/client';
import type { Anmeldesperre, ProtokollEinstellungen, ProtokollEintrag, ProtokollFilter, ProtokollTyp } from '@/api/types';
import { PROTOKOLL_ART, fmtZeitstempel, fromLocalInput, objektPfad, toLocalInput } from '@/format';
import { useAuthStore } from '@/stores/auth';

/**
 * Verwaltung → Protokoll (docs/PROTOKOLL.md 6.1): alle Änderungen und Anmeldungen mit Filter nach Zeitraum
 * (Standard letzte 24 h), Objekt, Benutzer, Aktion und Freitext; dazu aktive Sperren und Einstellungen.
 * Die Filter stehen in der URL.
 */
const route = useRoute();
const router = useRouter();
const auth = useAuthStore();

type Reiter = 'protokoll' | 'sperren' | 'einstellungen';
const reiter = ref<Reiter>((route.query.reiter as Reiter) || 'protokoll');

const ZEITRAEUME = [
  { wert: '24h', text: 'Letzte 24 Stunden' },
  { wert: 'heute', text: 'Heute' },
  { wert: '7', text: 'Letzte 7 Tage' },
  { wert: '30', text: 'Letzte 30 Tage' },
  { wert: 'alle', text: 'Gesamter Zeitraum' },
  { wert: 'frei', text: 'Von – bis …' },
];
const ARTEN = [
  { wert: '', text: 'Alle Aktionen' },
  { wert: 'Angelegt,Geaendert,Geloescht', text: 'Datenänderungen' },
  { wert: 'Angelegt', text: '– angelegt' },
  { wert: 'Geaendert', text: '– geändert' },
  { wert: 'Geloescht', text: '– gelöscht' },
  { wert: 'Anmeldung,AnmeldungFehlgeschlagen,AnmeldungAbgewiesen,Abmeldung', text: 'An- und Abmeldungen' },
  { wert: 'AnmeldungFehlgeschlagen,AnmeldungAbgewiesen', text: '– Fehlversuche' },
  { wert: 'Sicherheit', text: 'Sicherheit (Sperren)' },
  { wert: 'Export', text: 'Exporte' },
  { wert: 'System', text: 'System' },
];

const q1 = (k: string) => (typeof route.query[k] === 'string' ? (route.query[k] as string) : '');
const zeitraum = ref(q1('zeitraum') || (route.query.von ? 'frei' : '24h'));
const von = ref(q1('von') ? toLocalInput(q1('von')) : '');
const bis = ref(q1('bis') ? toLocalInput(q1('bis')) : '');
const typ = ref(q1('typ'));
const konto = ref(q1('konto'));
const art = ref(q1('art'));
const suche = ref(q1('q'));
const objektId = ref(q1('objektId'));

const typen = ref<ProtokollTyp[]>([]);
const konten = ref<{ id: string; name: string }[]>([]);
const eintraege = ref<ProtokollEintrag[]>([]);
const weitere = ref(false);
const zeigeVon = ref('');
const zeigeBis = ref('');
const laedt = ref(false);
const fehler = ref('');
const offen = ref(new Set<string>());

function filter(): ProtokollFilter {
  const jetzt = new Date();
  let v: string | null = null;
  let b: string | null = null;
  switch (zeitraum.value) {
    case 'heute': {
      const d = new Date(jetzt);
      d.setHours(0, 0, 0, 0);
      v = d.toISOString();
      break;
    }
    case '7': v = new Date(jetzt.getTime() - 7 * 864e5).toISOString(); break;
    case '30': v = new Date(jetzt.getTime() - 30 * 864e5).toISOString(); break;
    case 'alle': v = '2000-01-01T00:00:00Z'; break;
    case 'frei':
      v = von.value ? fromLocalInput(von.value) : null;
      b = bis.value ? fromLocalInput(bis.value) : null;
      break;
    default: break;
  }
  return {
    von: v, bis: b, typ: typ.value ? [typ.value] : [], objektId: objektId.value || null,
    kontoId: konto.value && konto.value !== 'system' ? konto.value : null, system: konto.value === 'system',
    art: art.value ? art.value.split(',') : [], q: suche.value.trim() || null,
  };
}

function urlSetzen() {
  const query: Record<string, string> = {};
  if (reiter.value !== 'protokoll') query.reiter = reiter.value;
  if (zeitraum.value !== '24h') query.zeitraum = zeitraum.value;
  if (zeitraum.value === 'frei' && von.value) query.von = fromLocalInput(von.value);
  if (zeitraum.value === 'frei' && bis.value) query.bis = fromLocalInput(bis.value);
  if (typ.value) query.typ = typ.value;
  if (konto.value) query.konto = konto.value;
  if (art.value) query.art = art.value;
  if (suche.value.trim()) query.q = suche.value.trim();
  if (objektId.value) query.objektId = objektId.value;
  void router.replace({ query });
}

async function laden(anhaengen = false) {
  laedt.value = true;
  fehler.value = '';
  try {
    const s = await api.protokoll({ ...filter(), limit: 100, ab: anhaengen ? eintraege.value.length : 0 });
    eintraege.value = anhaengen ? [...eintraege.value, ...s.eintraege] : s.eintraege;
    weitere.value = s.weitere;
    zeigeVon.value = s.von;
    zeigeBis.value = s.bis;
    if (!anhaengen) offen.value = new Set();
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laedt.value = false;
  }
}

let verzoegerung: ReturnType<typeof setTimeout> | undefined;
watch([zeitraum, von, bis, typ, konto, art, objektId], () => {
  urlSetzen();
  void laden();
});
watch(suche, () => {
  clearTimeout(verzoegerung);
  verzoegerung = setTimeout(() => {
    urlSetzen();
    void laden();
  }, 300);
});
watch(reiter, (r) => {
  urlSetzen();
  if (r === 'sperren') void sperrenLaden();
  if (r === 'einstellungen') void einstellungenLaden();
});

/** Einträge eines Vorgangs mit mehr als 3 Elementen zusammenfassen (z. B. Mahnlauf, Serienänderung). */
interface Zeile { art: 'eintrag'; e: ProtokollEintrag }
interface Gruppe { art: 'gruppe'; id: string; e: ProtokollEintrag; alle: ProtokollEintrag[]; typen: string }
const zeilen = computed<(Zeile | Gruppe)[]>(() => {
  const erg: (Zeile | Gruppe)[] = [];
  const liste = eintraege.value;
  let i = 0;
  while (i < liste.length) {
    let j = i;
    while (j + 1 < liste.length && liste[j + 1]!.vorgangId === liste[i]!.vorgangId && liste[j + 1]!.art !== 'Anmeldung') j++;
    const block = liste.slice(i, j + 1);
    if (block.length > 3) {
      const namen = [...new Set(block.map((b) => typName(b.objektTyp)))];
      erg.push({ art: 'gruppe', id: block[0]!.vorgangId, e: block[0]!, alle: block, typen: namen.join(', ') });
    } else {
      block.forEach((e) => erg.push({ art: 'eintrag', e }));
    }
    i = j + 1;
  }
  return erg;
});

function typName(t: string) {
  return typen.value.find((x) => x.typ === t)?.name ?? t;
}

function umschalten(id: string) {
  const s = new Set(offen.value);
  if (s.has(id)) s.delete(id);
  else s.add(id);
  offen.value = s;
}

const objektFilterName = computed(() => {
  if (!objektId.value) return '';
  const e = eintraege.value.find((x) => x.objektId === objektId.value);
  return e ? e.objektName : objektId.value.slice(0, 8);
});

async function csv() {
  try {
    herunterladen(await api.protokollCsv(filter()), `Protokoll-${new Date().toISOString().slice(0, 10)}.csv`);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

function zuruecksetzen() {
  zeitraum.value = '24h';
  von.value = '';
  bis.value = '';
  typ.value = '';
  konto.value = '';
  art.value = '';
  suche.value = '';
  objektId.value = '';
}

// ---- Sperren ----
const sperren = ref<Anmeldesperre[] | null>(null);
const sperrenFehler = ref('');
async function sperrenLaden() {
  sperrenFehler.value = '';
  try {
    sperren.value = await api.sperren();
  } catch (e) {
    sperrenFehler.value = (e as Error).message;
  }
}
async function aufheben(s: Anmeldesperre) {
  if (!window.confirm(`Sperre für ${s.bezeichnung} aufheben?`)) return;
  try {
    await api.sperreAufheben(s.id);
    await sperrenLaden();
  } catch (e) {
    sperrenFehler.value = (e as Error).message;
  }
}

// ---- Einstellungen ----
const einst = ref<ProtokollEinstellungen | null>(null);
const ausnahmen = ref('');
const einstMeldung = ref('');
const einstFehler = ref('');
async function einstellungenLaden() {
  einstFehler.value = '';
  try {
    einst.value = await api.protokollEinstellungen();
    ausnahmen.value = einst.value.ausnahmeIps.join('\n');
  } catch (e) {
    einstFehler.value = (e as Error).message;
  }
}
async function einstellungenSpeichern() {
  if (!einst.value) return;
  einstFehler.value = '';
  einstMeldung.value = '';
  try {
    einst.value = await api.protokollEinstellungenSpeichern({
      ...einst.value, ausnahmeIps: ausnahmen.value.split(/[\s,;]+/).map((x) => x.trim()).filter(Boolean),
    });
    ausnahmen.value = einst.value.ausnahmeIps.join('\n');
    einstMeldung.value = 'Gespeichert.';
  } catch (e) {
    einstFehler.value = (e as Error).message;
  }
}

onMounted(async () => {
  void laden();
  try {
    [typen.value, konten.value] = await Promise.all([api.protokollTypen(), api.protokollKonten()]);
  } catch { /* Filterlisten optional */ }
  if (reiter.value === 'sperren') void sperrenLaden();
  if (reiter.value === 'einstellungen') void einstellungenLaden();
  else if (auth.hat('system.benutzer')) void sperrenLaden();
});
</script>

<template>
  <div class="container wide">
    <h1>Protokoll</h1>
    <nav class="tabs">
      <button type="button" :class="{ aktiv: reiter === 'protokoll' }" @click="reiter = 'protokoll'">Protokoll</button>
      <button type="button" :class="{ aktiv: reiter === 'sperren' }" @click="reiter = 'sperren'">
        Sperren<span v-if="sperren?.length" class="zahl">{{ sperren.length }}</span>
      </button>
      <button type="button" :class="{ aktiv: reiter === 'einstellungen' }" @click="reiter = 'einstellungen'">Einstellungen</button>
    </nav>

    <template v-if="reiter === 'protokoll'">
      <div class="card filter">
        <div class="filter-raster">
          <div>
            <label for="p-zeit">Zeitraum</label>
            <select id="p-zeit" v-model="zeitraum">
              <option v-for="z in ZEITRAEUME" :key="z.wert" :value="z.wert">{{ z.text }}</option>
            </select>
          </div>
          <template v-if="zeitraum === 'frei'">
            <div><label for="p-von">von</label><input id="p-von" v-model.lazy="von" type="datetime-local" /></div>
            <div><label for="p-bis">bis</label><input id="p-bis" v-model.lazy="bis" type="datetime-local" /></div>
          </template>
          <div>
            <label for="p-typ">Objekt</label>
            <select id="p-typ" v-model="typ">
              <option value="">Alle Objekte</option>
              <option v-for="t in typen" :key="t.typ" :value="t.typ">{{ t.name }}</option>
            </select>
          </div>
          <div>
            <label for="p-konto">Benutzer</label>
            <select id="p-konto" v-model="konto">
              <option value="">Alle Benutzer</option>
              <option value="system">System / ohne Anmeldung</option>
              <option v-for="k in konten" :key="k.id" :value="k.id">{{ k.name }}</option>
            </select>
          </div>
          <div>
            <label for="p-art">Aktion</label>
            <select id="p-art" v-model="art">
              <option v-for="a in ARTEN" :key="a.wert" :value="a.wert">{{ a.text }}</option>
            </select>
          </div>
          <div class="filter-suche">
            <label for="p-q">Suche</label>
            <input id="p-q" v-model="suche" type="search" placeholder="Name, Wert, E-Mail, IP …" />
          </div>
        </div>
        <div class="row small" style="margin-top: .5rem">
          <span v-if="objektId" class="tag">Objekt: {{ objektFilterName }} <button type="button" class="link" title="Objektfilter entfernen" @click="objektId = ''">✕</button></span>
          <span v-if="zeigeVon" class="muted">{{ fmtZeitstempel(zeigeVon) }} – {{ fmtZeitstempel(zeigeBis) }}</span>
          <span class="spacer"></span>
          <button type="button" class="link" @click="zuruecksetzen">Filter zurücksetzen</button>
          <button type="button" class="btn secondary small" :disabled="!eintraege.length" @click="csv">CSV</button>
        </div>
      </div>

      <div v-if="fehler" class="alert error">{{ fehler }}</div>
      <p v-if="laedt && !eintraege.length" class="muted">Lade …</p>
      <p v-else-if="!eintraege.length" class="muted">Keine Einträge für diese Filter.</p>
      <div v-else class="table-wrap">
        <table class="protokoll">
          <thead>
            <tr><th>Zeit</th><th>Benutzer</th><th>Aktion</th><th>Objekt</th><th>Änderung</th></tr>
          </thead>
          <tbody>
            <template v-for="z in zeilen" :key="z.art === 'gruppe' ? 'g' + z.id : z.e.id">
              <tr v-if="z.art === 'gruppe'" class="klickbar vorgang" @click="umschalten('g' + z.id)">
                <td class="nowrap">{{ fmtZeitstempel(z.e.zeit) }}</td>
                <td>{{ z.e.kontoName }}</td>
                <td><span class="tag" style="background: #5f6b7a; color: #fff">Vorgang</span></td>
                <td>{{ z.alle.length }} Einträge · {{ z.typen }}</td>
                <td class="muted">{{ offen.has('g' + z.id) ? '▾ zuklappen' : '▸ aufklappen' }}</td>
              </tr>
              <template v-for="e in (z.art === 'gruppe' ? (offen.has('g' + z.id) ? z.alle : []) : [z.e])" :key="e.id">
                <tr class="klickbar" :class="{ eingerueckt: z.art === 'gruppe', geloescht: e.art === 'Geloescht' }" @click="umschalten(e.id)">
                  <td class="nowrap">{{ fmtZeitstempel(e.zeit) }}</td>
                  <td>{{ e.kontoName }}</td>
                  <td><span class="tag" :style="{ background: PROTOKOLL_ART[e.art]?.farbe, color: '#fff' }">{{ PROTOKOLL_ART[e.art]?.text ?? e.art }}</span></td>
                  <td><span class="muted small">{{ typName(e.objektTyp) }}</span><br /><span class="objekt">{{ e.objektName }}</span></td>
                  <td class="aenderung">{{ e.text }}</td>
                </tr>
                <tr v-if="offen.has(e.id)" class="details">
                  <td colspan="5">
                    <table v-if="e.aenderungen.length" class="kompakt small">
                      <thead><tr><th>Feld</th><th>alt</th><th>neu</th></tr></thead>
                      <tbody>
                        <tr v-for="(a, i) in e.aenderungen" :key="i"><th>{{ a.feld }}</th><td>{{ a.alt ?? '–' }}</td><td>{{ a.neu ?? '–' }}</td></tr>
                      </tbody>
                    </table>
                    <div class="row small" style="margin-top: .3rem">
                      <span v-if="e.ip" class="muted">IP {{ e.ip }}</span>
                      <RouterLink v-if="objektPfad(e.objektTyp, e.objektId) && e.art !== 'Geloescht'" :to="objektPfad(e.objektTyp, e.objektId)!">Zum Objekt</RouterLink>
                      <RouterLink v-else-if="objektPfad(e.bezugTyp, e.bezugId)" :to="objektPfad(e.bezugTyp, e.bezugId)!">Zum übergeordneten Objekt</RouterLink>
                      <button v-if="e.objektId" type="button" class="link" @click.stop="objektId = e.objektId!">Nur dieses Objekt</button>
                      <button v-if="e.kontoId" type="button" class="link" @click.stop="konto = e.kontoId!">Nur dieser Benutzer</button>
                    </div>
                  </td>
                </tr>
              </template>
            </template>
          </tbody>
        </table>
      </div>
      <div v-if="weitere" class="row" style="justify-content: center; margin-top: .8rem">
        <button type="button" class="btn secondary" :disabled="laedt" @click="laden(true)">Weitere laden</button>
      </div>
    </template>

    <template v-else-if="reiter === 'sperren'">
      <p class="muted">
        Vorübergehende Sperren nach Fehlversuchen bei der Anmeldung. Abgelaufene Sperren verschwinden von selbst.
        Jede Sperre und jedes Aufheben steht im Protokoll; bei jeder neuen Sperre geht ein Hinweis in den Chat-Kanal „Sicherheit“.
      </p>
      <div v-if="sperrenFehler" class="alert error">{{ sperrenFehler }}</div>
      <p v-if="!sperren" class="muted">Lade …</p>
      <p v-else-if="!sperren.length" class="alert ok">Zurzeit ist nichts gesperrt.</p>
      <div v-else class="table-wrap">
        <table>
          <thead><tr><th>Art</th><th>Konto / IP</th><th>Grund</th><th>seit</th><th>bis</th><th></th></tr></thead>
          <tbody>
            <tr v-for="s in sperren" :key="s.id">
              <td>{{ s.art === 'Ip' ? 'IP-Adresse' : 'Konto' }}</td>
              <td><strong>{{ s.bezeichnung }}</strong></td>
              <td>{{ s.grund }}</td>
              <td class="nowrap">{{ fmtZeitstempel(s.erstellt) }}</td>
              <td class="nowrap">{{ fmtZeitstempel(s.bis) }}</td>
              <td><button v-if="auth.hat('system.benutzer')" type="button" class="btn secondary small" @click="aufheben(s)">Aufheben</button></td>
            </tr>
          </tbody>
        </table>
      </div>
    </template>

    <template v-else>
      <div v-if="einstFehler" class="alert error">{{ einstFehler }}</div>
      <div v-if="einstMeldung" class="alert ok">{{ einstMeldung }}</div>
      <p v-if="!einst" class="muted">Lade …</p>
      <form v-else class="einst" @submit.prevent="einstellungenSpeichern">
        <fieldset class="card">
          <legend>Aufbewahrung</legend>
          <p class="small muted">Ältere Einträge löscht das System einmal täglich. Die Fristen erscheinen automatisch in der Datenschutzerklärung.</p>
          <div class="einst-raster">
            <label>Anmeldungen und Sicherheit (Tage)<input v-model.number="einst.fristAnmeldungenTage" type="number" min="7" max="3650" /></label>
            <label>Datenänderungen (Tage)<input v-model.number="einst.fristAenderungenTage" type="number" min="30" max="10950" /></label>
            <label>Finanzdaten (Jahre, mind. 10)<input v-model.number="einst.fristFinanzenJahre" type="number" min="10" max="30" /></label>
          </div>
        </fieldset>
        <fieldset class="card">
          <legend>Anmeldeschutz</legend>
          <div class="einst-raster">
            <label>Falsche Kennwörter bis zur Kontosperre<input v-model.number="einst.schwelleKennwort" type="number" min="2" max="50" /></label>
            <label>Unbekannte Benutzernamen bis zur IP-Sperre<input v-model.number="einst.schwelleBenutzer" type="number" min="2" max="50" /></label>
            <label>Zeitfenster für die Zählung (Minuten)<input v-model.number="einst.fensterMinuten" type="number" min="5" max="1440" /></label>
            <label>Dauer der Kontosperre (Minuten)<input v-model.number="einst.sperreKontoMinuten" type="number" min="1" max="1440" /></label>
            <label>Dauer der IP-Sperre (Minuten)<input v-model.number="einst.sperreIpMinuten" type="number" min="1" max="1440" /></label>
          </div>
          <label for="p-ausnahmen" style="margin-top: .6rem">Ausnahme-IPs (nie sperren, z. B. Vereinsheim) – eine je Zeile</label>
          <textarea id="p-ausnahmen" v-model="ausnahmen" rows="3"></textarea>
          <label class="check" style="margin-top: .6rem"><input v-model="einst.hinweisChat" type="checkbox" /> Bei jeder Sperre Hinweis an die Benutzer-Admins im Chat-Kanal „Sicherheit“ (und per Mail je nach deren Chat-Einstellung)</label>
        </fieldset>
        <button type="submit" class="btn">Speichern</button>
      </form>
    </template>
  </div>
</template>

<style scoped>
.filter { padding: .8rem 1rem; }
.filter-raster { display: grid; grid-template-columns: repeat(auto-fill, minmax(190px, 1fr)); gap: .6rem; }
.filter-raster label { font-size: .85rem; }
.filter-raster select, .filter-raster input { width: 100%; }
.filter-suche { grid-column: span 2; }
@media (max-width: 600px) { .filter-suche { grid-column: auto; } }
.protokoll td { vertical-align: top; font-size: .9rem; }
.protokoll .objekt { font-weight: 600; }
.protokoll .aenderung { overflow-wrap: anywhere; max-width: 36rem; }
.klickbar { cursor: pointer; }
.klickbar:hover { background: var(--sky); }
.eingerueckt td:first-child { padding-left: 1.4rem; }
.vorgang { background: #f4f6f9; }
.geloescht .objekt { text-decoration: line-through; }
.details td { background: #fafbfc; }
.nowrap { white-space: nowrap; }
.einst fieldset { border: 1px solid var(--line); margin-bottom: 1rem; }
.einst legend { font-weight: 700; padding: 0 .3rem; }
.einst-raster { display: grid; grid-template-columns: repeat(auto-fill, minmax(240px, 1fr)); gap: .6rem 1rem; }
.einst-raster label { display: flex; flex-direction: column; font-size: .9rem; gap: .2rem; }
.einst textarea { width: 100%; max-width: 30rem; }
</style>
