<script setup lang="ts">
import { computed, reactive, ref, watch } from 'vue';
import { api } from '@/api/client';
import { sepaApi, type MandatText } from '@/api/sepa';
import type { Lastschriftmandat, LastschriftUebersicht, MandatArt } from '@/api/types';
import { belegVorbereiten } from '@/bild';
import { fmtEuro, fmtTag, fmtZeitstempel, heuteIso, ZAHLWEG_TEXT } from '@/format';

/**
 * Zahlungsweise und SEPA-Lastschriftmandat eines Mitglieds: aktives Mandat (IBAN nur maskiert, volle IBAN auf „anzeigen“ – protokolliert),
 * Verlauf, Mandat erfassen/ändern/widerrufen, Lastschrift aktivieren/deaktivieren, Scan des unterschriebenen Mandats, Rücklastschriften.
 * Pflegen mit „Beiträge bearbeiten“. Das Mitglied selbst (Profil) kann online ein neues Mandat erteilen (Status „zu prüfen“, der Kassenwart
 * bestätigt oder lehnt ab) und die Lastschrift widerrufen.
 */
const props = defineProps<{ mitgliedId: string; eigene?: boolean }>();
const u = ref<LastschriftUebersicht | null>(null);
const fehler = ref('');
const meldung = ref('');
const laeuft = ref(false);
const modus = ref<'' | 'neu' | 'aendern' | 'widerruf' | 'selbst'>('');
const ibanVoll = ref<Record<string, string>>({});
const verlaufOffen = ref(false);

const aktiv = computed(() => u.value?.mandate.find((m) => m.status === 'Aktiv') ?? null);
/** Online vom Mitglied erteilt, vom Kassenwart noch nicht bestätigt. */
const offen = computed(() => u.value?.mandate.find((m) => m.status === 'ZuPruefen') ?? null);
const verlauf = computed(() => u.value?.mandate.filter((m) => m.status !== 'Aktiv' && m.status !== 'ZuPruefen') ?? []);
const darf = computed(() => !!u.value?.darfBearbeiten && !props.eigene);
const lastschrift = computed(() => u.value?.zahlungsweise === 'Lastschrift');

const neu = reactive({ mandatsreferenz: '', unterschrieben: heuteIso(), kontoinhaber: '', iban: '', bic: '', art: 'Wiederkehrend' as MandatArt, lastschriftAktivieren: true });
const aendern = reactive({ unterschrieben: '', kontoinhaber: '', bic: '', art: 'Wiederkehrend' as MandatArt, version: 0 });
const widerruf = reactive({ datum: heuteIso(), notiz: '' });

async function laden() {
  fehler.value = '';
  try {
    u.value = await api.lastschrift(props.mitgliedId);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}
watch(() => props.mitgliedId, () => { modus.value = ''; ibanVoll.value = {}; void laden(); }, { immediate: true });

async function ausfuehren(fn: () => Promise<LastschriftUebersicht>, text: string) {
  laeuft.value = true;
  fehler.value = '';
  meldung.value = '';
  try {
    u.value = await fn();
    meldung.value = text;
    modus.value = '';
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

function neuOeffnen() {
  Object.assign(neu, {
    mandatsreferenz: u.value?.referenzVorschlag ?? '', unterschrieben: heuteIso(), kontoinhaber: u.value?.kontoinhaber ?? '', iban: '', bic: '',
    art: 'Wiederkehrend', lastschriftAktivieren: true,
  });
  modus.value = 'neu';
}

function aendernOeffnen(m: Lastschriftmandat) {
  Object.assign(aendern, { unterschrieben: m.unterschrieben, kontoinhaber: m.kontoinhaber, bic: m.bic, art: m.art, version: m.version });
  modus.value = 'aendern';
}

/** IBAN beim Tippen in Vierergruppen zeigen. */
function ibanFormatieren() {
  neu.iban = neu.iban.toUpperCase().replace(/[^A-Z0-9]/g, '').replace(/(.{4})(?=.)/g, '$1 ');
}

async function anlegen() {
  const ersetzen = !!aktiv.value;
  if (ersetzen && !window.confirm(`Es gibt bereits das aktive Mandat ${aktiv.value!.mandatsreferenz}. Das neue Mandat ersetzt es – das bisherige wird widerrufen. Fortfahren?`)) return;
  await ausfuehren(() => api.mandatAnlegen(props.mitgliedId, { ...neu, ersetzen }), 'Mandat erfasst.');
}

async function zahlungsweise(an: boolean) {
  await ausfuehren(() => api.zahlungsweise(props.mitgliedId, an ? 'Lastschrift' : 'Ueberweisung'),
    an ? 'Lastschrift aktiviert – neue Rechnungen werden per Lastschrift eingezogen.' : 'Zahlungsweise: Überweisung.');
}

async function ibanZeigen(m: Lastschriftmandat) {
  if (ibanVoll.value[m.id]) {
    const rest = { ...ibanVoll.value };
    delete rest[m.id];
    ibanVoll.value = rest;
    return;
  }
  if (!window.confirm('Die vollständige IBAN anzeigen? Das wird im Protokoll vermerkt.')) return;
  try {
    const r = await api.mandatIban(m.id);
    ibanVoll.value = { ...ibanVoll.value, [m.id]: r.iban };
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function scanHochladen(m: Lastschriftmandat, ev: Event) {
  const input = ev.target as HTMLInputElement;
  const datei = input.files?.[0];
  input.value = '';
  if (!datei) return;
  try {
    const vorbereitet = await belegVorbereiten(datei);
    await ausfuehren(() => api.mandatScanHochladen(m.id, vorbereitet), 'Scan gespeichert.');
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function scanAnsehen(m: Lastschriftmandat) {
  // Fenster sofort öffnen (sonst blockt der Popup-Schutz), Inhalt nach dem Laden setzen.
  const fenster = window.open('', '_blank');
  fehler.value = '';
  try {
    const url = URL.createObjectURL(await api.mandatScan(m.id));
    if (fenster) fenster.location.href = url;
    else window.location.href = url;
    setTimeout(() => URL.revokeObjectURL(url), 60_000);
  } catch (e) {
    fenster?.close();
    fehler.value = (e as Error).message;
  }
}

// ---------- Selbstpflege durch das Mitglied ----------
const mandatText = ref<MandatText | null>(null);
const selbst = reactive({ kontoinhaber: '', iban: '', bic: '', zustimmung: false });
const ablehnGrund = ref('');
const ablehnenOffen = ref(false);

async function erteilenOeffnen() {
  fehler.value = '';
  try {
    mandatText.value = await sepaApi.mandatText();
    Object.assign(selbst, { kontoinhaber: mandatText.value.kontoinhaber, iban: '', bic: '', zustimmung: false });
    modus.value = 'selbst';
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

function selbstIbanFormatieren() {
  selbst.iban = selbst.iban.toUpperCase().replace(/[^A-Z0-9]/g, '').replace(/(.{4})(?=.)/g, '$1 ');
}

async function erteilen() {
  await ausfuehren(() => sepaApi.mandatErteilen({ ...selbst }),
    'Danke! Das Mandat ist eingegangen und wird vom Kassenwart geprüft. Bis dahin gilt die bisherige Bankverbindung.');
}

async function selbstWiderrufen() {
  if (!window.confirm('Die Lastschrift wirklich widerrufen? Künftige Rechnungen zahlst du dann per Überweisung. Bereits angekündigte Einzüge können noch erfolgen.')) return;
  await ausfuehren(() => sepaApi.lastschriftWiderrufen(), 'Lastschrift widerrufen – künftige Rechnungen bitte überweisen.');
}

async function bestaetigen(m: Lastschriftmandat) {
  if (!window.confirm(`Online-Mandat ${m.mandatsreferenz} bestätigen?${aktiv.value ? ` Das bisherige Mandat ${aktiv.value.mandatsreferenz} wird dabei widerrufen.` : ''}`)) return;
  await ausfuehren(() => sepaApi.mandatBestaetigen(m.id), 'Mandat bestätigt – das Mitglied wird per Mail informiert.');
}

async function ablehnen(m: Lastschriftmandat) {
  if (!ablehnGrund.value.trim()) return;
  await ausfuehren(() => sepaApi.mandatAblehnen(m.id, ablehnGrund.value.trim()), 'Mandat abgelehnt – das Mitglied wird per Mail informiert.');
  ablehnenOffen.value = false;
  ablehnGrund.value = '';
}

function zustand(m: Lastschriftmandat): { text: string; klasse: string } {
  if (m.status === 'ZuPruefen') return { text: 'wird geprüft', klasse: 'warn' };
  if (m.status === 'Abgelehnt') return { text: 'nicht übernommen', klasse: 'bad' };
  if (m.status === 'Widerrufen') return { text: `widerrufen${m.widerrufenAm ? ` am ${fmtTag(m.widerrufenAm)}` : ''}`, klasse: '' };
  if (m.abgelaufen) return { text: 'verfallen', klasse: 'bad' };
  if (m.verbraucht) return { text: 'genutzt (einmalig)', klasse: '' };
  return { text: 'aktiv', klasse: 'ok' };
}
</script>

<template>
  <div class="card lastschrift">
    <div class="kopf">
      <h3 style="margin: 0">Zahlungsweise &amp; Lastschriftmandat</h3>
      <span v-if="u" class="tag" :class="lastschrift ? 'ok' : ''">{{ ZAHLWEG_TEXT[u.zahlungsweise] }}</span>
    </div>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>
    <template v-if="u">
      <p class="small muted" style="margin: .3rem 0 .6rem">
        <template v-if="lastschrift">Rechnungen werden per SEPA-Lastschrift eingezogen; die Rechnung kündigt Betrag und Einzugstag vorab an.</template>
        <template v-else>Rechnungen werden per Überweisung bezahlt.</template>
        Gläubiger-ID des Vereins: <strong>{{ u.glaeubigerId || '–' }}</strong>
        <span v-if="u.glaeubigerIdFehler" class="tag bad" :title="u.glaeubigerIdFehler">ungültig</span>
      </p>
      <div v-if="u.glaeubigerIdFehler && darf" class="alert warn small">{{ u.glaeubigerIdFehler }} Sie wird unter
        <RouterLink to="/verwaltung/bankverbindung">Verwaltung → Bankverbindung &amp; SEPA</RouterLink> gepflegt; ohne sie lässt sich Lastschrift nicht aktivieren.</div>
      <div v-else-if="u.testGlaeubigerId && darf" class="alert warn small">
        Eingetragen ist die Test-Gläubiger-ID der Bundesbank – echte Banken lehnen Lastschriften damit ab.
        <RouterLink to="/verwaltung/bankverbindung">Eigene Gläubiger-ID eintragen</RouterLink>
      </div>
      <div v-if="u.rueckgabeWarnung && !props.eigene" class="alert warn small">
        {{ u.rueckgaben?.length }} Rücklastschriften in den letzten 12 Monaten – die Lastschrift für dieses Mitglied überdenken.
      </div>
      <ul v-if="u.rueckgaben?.length && !props.eigene" class="small rueckgaben">
        <li v-for="r in u.rueckgaben" :key="r.endToEndId + r.datum">Rücklastschrift {{ fmtTag(r.datum) }} · Rechnung {{ r.endToEndId }} · {{ fmtEuro(r.betrag) }} · {{ r.grund }} – {{ r.grundText }}</li>
      </ul>

      <div v-if="offen" class="mandat offen">
        <div class="kopf">
          <strong>{{ props.eigene ? 'Deine neue Bankverbindung' : 'Online erteiltes Mandat' }} {{ offen.mandatsreferenz }}</strong>
          <span class="tag warn">wird geprüft</span>
        </div>
        <p class="small" style="margin: .3rem 0">
          {{ offen.kontoinhaber }} · {{ offen.ibanMaskiert }}{{ offen.bic ? ` · ${offen.bic}` : '' }}
          · erteilt {{ offen.onlineErteiltAm ? fmtZeitstempel(offen.onlineErteiltAm) : fmtTag(offen.unterschrieben) }}
        </p>
        <p v-if="props.eigene" class="small muted" style="margin: 0">Der Kassenwart prüft die Angaben; bis dahin gilt die bisherige Bankverbindung. Du bekommst eine Mail.</p>
        <div v-else-if="darf" class="row knoepfe">
          <template v-if="ablehnenOffen">
            <input v-model="ablehnGrund" placeholder="Grund (geht an das Mitglied)" maxlength="500" />
            <button class="btn danger small" type="button" :disabled="laeuft || !ablehnGrund.trim()" @click="ablehnen(offen)">Ablehnen</button>
            <button class="btn secondary small" type="button" @click="ablehnenOffen = false">Abbrechen</button>
          </template>
          <template v-else>
            <button class="btn small" type="button" :disabled="laeuft" @click="bestaetigen(offen)">Bestätigen</button>
            <button class="btn secondary small" type="button" :disabled="laeuft" @click="ablehnenOffen = true">Ablehnen…</button>
          </template>
        </div>
      </div>

      <div v-if="aktiv" class="mandat">
        <div class="kopf">
          <strong>Mandat {{ aktiv.mandatsreferenz }}</strong>
          <span class="tag" :class="zustand(aktiv).klasse">{{ zustand(aktiv).text }}</span>
        </div>
        <div v-if="aktiv.abgelaufen" class="alert error small">
          Das Mandat ist verfallen: 36 Monate ohne Lastschrift (seit {{ fmtTag(aktiv.verfaelltAm) }}). Bitte ein neues Mandat einholen.
        </div>
        <div v-else-if="aktiv.verfallNah" class="alert warn small">
          Ohne weitere Lastschrift verfällt das Mandat am {{ fmtTag(aktiv.verfaelltAm) }} (SEPA: 36 Monate ohne Einzug).
        </div>
        <dl class="angaben">
          <div><dt>IBAN</dt><dd class="iban">{{ ibanVoll[aktiv.id] ?? aktiv.ibanMaskiert }}
            <button v-if="darf" type="button" class="link small" @click="ibanZeigen(aktiv)">{{ ibanVoll[aktiv.id] ? 'verbergen' : 'anzeigen' }}</button></dd></div>
          <div><dt>Kontoinhaber</dt><dd>{{ aktiv.kontoinhaber }}</dd></div>
          <div v-if="aktiv.bic"><dt>BIC</dt><dd>{{ aktiv.bic }}</dd></div>
          <div><dt>Unterschrieben am</dt><dd>{{ fmtTag(aktiv.unterschrieben) }}</dd></div>
          <div><dt>Art</dt><dd>{{ aktiv.art === 'Einmalig' ? 'einmalig' : 'wiederkehrend' }}</dd></div>
          <div><dt>Genutzt</dt><dd>{{ aktiv.ersteNutzung ? `${fmtTag(aktiv.ersteNutzung)} – ${fmtTag(aktiv.letzteNutzung!)}` : 'noch nicht' }}</dd></div>
          <div v-if="!props.eigene"><dt>Scan</dt><dd>
            <button v-if="aktiv.hatScan" type="button" class="link small" @click="scanAnsehen(aktiv)">{{ aktiv.scanDateiname ?? 'ansehen' }}</button>
            <span v-else class="muted small">keiner</span>
            <label v-if="darf" class="link small upload">{{ aktiv.hatScan ? 'ersetzen' : 'hochladen' }}
              <input type="file" accept="application/pdf,image/jpeg,image/png,image/heic,image/*" :disabled="laeuft" @change="scanHochladen(aktiv, $event)" />
            </label>
          </dd></div>
        </dl>
      </div>
      <p v-else class="small muted">Kein aktives SEPA-Lastschriftmandat hinterlegt.</p>

      <div v-if="darf && !modus" class="row knoepfe">
        <button v-if="aktiv && !lastschrift" type="button" class="btn small" :disabled="laeuft || !aktiv.nutzbar || !!u.glaeubigerIdFehler"
          :title="!aktiv.nutzbar ? 'Das Mandat ist nicht nutzbar' : ''" @click="zahlungsweise(true)">Lastschrift aktivieren</button>
        <button v-if="lastschrift" type="button" class="btn secondary small" :disabled="laeuft" @click="zahlungsweise(false)">Lastschrift deaktivieren</button>
        <button type="button" class="btn secondary small" :disabled="laeuft" @click="neuOeffnen">{{ aktiv ? 'Neues Mandat erfassen' : 'Mandat erfassen' }}</button>
        <button v-if="aktiv" type="button" class="btn secondary small" :disabled="laeuft" @click="aendernOeffnen(aktiv)">Bearbeiten</button>
        <button v-if="aktiv" type="button" class="btn danger small" :disabled="laeuft" @click="widerruf.datum = heuteIso(); widerruf.notiz = ''; modus = 'widerruf'">Widerrufen</button>
      </div>
      <div v-else-if="props.eigene && u.darfSelbst && !modus" class="row knoepfe">
        <button type="button" class="btn small" :disabled="laeuft" @click="erteilenOeffnen">{{ aktiv ? 'Bankverbindung ändern' : 'Lastschrift erteilen' }}</button>
        <button v-if="aktiv || offen" type="button" class="btn danger small" :disabled="laeuft" @click="selbstWiderrufen">Lastschrift widerrufen</button>
      </div>
      <p v-else-if="props.eigene && !modus" class="small muted">Änderungen an Zahlungsweise oder Bankverbindung bitte über den Kassenwart.</p>

      <form v-if="modus === 'selbst' && mandatText" class="formular" @submit.prevent="erteilen">
        <h4>SEPA-Lastschriftmandat erteilen</h4>
        <div v-if="mandatText.hindernis" class="alert warn small">{{ mandatText.hindernis }}</div>
        <div class="fields">
          <div class="field"><label for="ms-kto">Kontoinhaber</label><input id="ms-kto" v-model="selbst.kontoinhaber" maxlength="70" required /></div>
          <div class="field breit"><label for="ms-iban">IBAN</label><input id="ms-iban" v-model="selbst.iban" autocomplete="off" spellcheck="false"
            placeholder="DE00 0000 0000 0000 0000 00" required @blur="selbstIbanFormatieren" /></div>
          <div class="field"><label for="ms-bic">BIC (optional)</label><input id="ms-bic" v-model.trim="selbst.bic" maxlength="11" autocomplete="off" /></div>
        </div>
        <div class="mandattext small">
          <p><strong>Zahlungsempfänger:</strong> {{ mandatText.glaeubiger }} · <strong>Gläubiger-ID:</strong> {{ mandatText.glaeubigerId }}
            · <strong>Mandatsreferenz:</strong> {{ mandatText.mandatsreferenz }}</p>
          <p style="white-space: pre-line">{{ mandatText.text }}</p>
        </div>
        <label class="check"><input v-model="selbst.zustimmung" type="checkbox" required /> Ich erteile dieses SEPA-Lastschriftmandat für das angegebene Konto.</label>
        <p class="small muted">Gespeichert werden Zeitpunkt, IP-Adresse und der Mandatstext. Die IBAN wird geprüft und verschlüsselt abgelegt. Der Kassenwart bestätigt das Mandat; bis dahin gilt die bisherige Bankverbindung.</p>
        <div class="row">
          <button class="btn small" type="submit" :disabled="laeuft || !selbst.zustimmung || !!mandatText.hindernis">Mandat erteilen</button>
          <button class="btn secondary small" type="button" @click="modus = ''">Abbrechen</button>
        </div>
      </form>

      <form v-if="modus === 'neu'" class="formular" @submit.prevent="anlegen">
        <h4>{{ aktiv ? 'Neues Mandat (ersetzt das bisherige)' : 'SEPA-Lastschriftmandat erfassen' }}</h4>
        <div class="fields">
          <div class="field"><label for="ml-ref">Mandatsreferenz</label><input id="ml-ref" v-model.trim="neu.mandatsreferenz" maxlength="35" required /></div>
          <div class="field"><label for="ml-dat">Datum der Unterschrift</label><input id="ml-dat" v-model="neu.unterschrieben" type="date" :max="heuteIso()" required /></div>
          <div class="field"><label for="ml-art">Art</label>
            <select id="ml-art" v-model="neu.art"><option value="Wiederkehrend">wiederkehrend</option><option value="Einmalig">einmalig</option></select></div>
        </div>
        <div class="fields">
          <div class="field"><label for="ml-kto">Kontoinhaber</label><input id="ml-kto" v-model="neu.kontoinhaber" maxlength="70" required /></div>
          <div class="field breit"><label for="ml-iban">IBAN</label><input id="ml-iban" v-model="neu.iban" autocomplete="off" inputmode="text" spellcheck="false"
            placeholder="DE00 0000 0000 0000 0000 00" required @blur="ibanFormatieren" /></div>
          <div class="field"><label for="ml-bic">BIC (optional)</label><input id="ml-bic" v-model.trim="neu.bic" maxlength="11" autocomplete="off" /></div>
        </div>
        <label class="check"><input v-model="neu.lastschriftAktivieren" type="checkbox" :disabled="!!u.glaeubigerIdFehler" /> Lastschrift als Zahlungsweise aktivieren</label>
        <p class="small muted">Die IBAN wird geprüft (Prüfsumme) und verschlüsselt gespeichert; angezeigt wird sie nur maskiert. Den Scan des unterschriebenen Mandats kannst du danach hochladen.</p>
        <div class="row">
          <button class="btn small" type="submit" :disabled="laeuft">Mandat speichern</button>
          <button class="btn secondary small" type="button" @click="modus = ''">Abbrechen</button>
        </div>
      </form>

      <form v-if="modus === 'aendern' && aktiv" class="formular" @submit.prevent="ausfuehren(() => api.mandatAendern(aktiv!.id, aendern), 'Mandat geändert.')">
        <h4>Mandat {{ aktiv.mandatsreferenz }} bearbeiten</h4>
        <div class="fields">
          <div class="field"><label for="ma-kto">Kontoinhaber</label><input id="ma-kto" v-model="aendern.kontoinhaber" maxlength="70" required /></div>
          <div class="field"><label for="ma-bic">BIC (optional)</label><input id="ma-bic" v-model.trim="aendern.bic" maxlength="11" /></div>
          <div class="field"><label for="ma-dat">Datum der Unterschrift</label><input id="ma-dat" v-model="aendern.unterschrieben" type="date" :max="heuteIso()" required /></div>
          <div class="field"><label for="ma-art">Art</label>
            <select id="ma-art" v-model="aendern.art"><option value="Wiederkehrend">wiederkehrend</option><option value="Einmalig">einmalig</option></select></div>
        </div>
        <p class="small muted">Eine neue IBAN braucht ein neues Mandat („Neues Mandat erfassen“).</p>
        <div class="row">
          <button class="btn small" type="submit" :disabled="laeuft">Speichern</button>
          <button class="btn secondary small" type="button" @click="modus = ''">Abbrechen</button>
        </div>
      </form>

      <form v-if="modus === 'widerruf' && aktiv" class="formular"
        @submit.prevent="ausfuehren(() => api.mandatWiderrufen(aktiv!.id, widerruf.datum, widerruf.notiz), 'Mandat widerrufen – Zahlungsweise ist Überweisung.')">
        <h4>Mandat {{ aktiv.mandatsreferenz }} widerrufen</h4>
        <div class="fields">
          <div class="field"><label for="mw-dat">Widerrufen am</label><input id="mw-dat" v-model="widerruf.datum" type="date" :min="aktiv.unterschrieben" :max="heuteIso()" required /></div>
          <div class="field breit"><label for="mw-not">Notiz</label><input id="mw-not" v-model="widerruf.notiz" maxlength="500" placeholder="z. B. per Mail vom Mitglied" /></div>
        </div>
        <p class="small muted">Danach zahlt das Mitglied per Überweisung; unversendete Rechnungsentwürfe werden umgestellt.</p>
        <div class="row">
          <button class="btn danger small" type="submit" :disabled="laeuft">Widerrufen</button>
          <button class="btn secondary small" type="button" @click="modus = ''">Abbrechen</button>
        </div>
      </form>

      <div v-if="verlauf.length" class="verlauf">
        <button type="button" class="link small" @click="verlaufOffen = !verlaufOffen">{{ verlaufOffen ? '▾' : '▸' }} Frühere Mandate ({{ verlauf.length }})</button>
        <ul v-if="verlaufOffen">
          <li v-for="m in verlauf" :key="m.id" class="small">
            <strong>{{ m.mandatsreferenz }}</strong> · {{ m.ibanMaskiert }} · unterschrieben {{ fmtTag(m.unterschrieben) }}
            · <span class="tag" :class="zustand(m).klasse">{{ zustand(m).text }}</span>
            <template v-if="m.quelle === 'Online'"> · online erteilt</template>
            <template v-if="m.widerrufNotiz"> · {{ m.widerrufNotiz }}</template>
            <template v-if="m.ablehnungsgrund"> · {{ m.ablehnungsgrund }}</template>
            <button v-if="m.hatScan" type="button" class="link small" @click="scanAnsehen(m)">Scan</button>
          </li>
        </ul>
      </div>
    </template>
  </div>
</template>

<style scoped>
.lastschrift { margin-bottom: 1rem; overflow-wrap: anywhere; }
.kopf { display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: .4rem; }
.mandat { border: 1px solid var(--line, #dde3ea); border-radius: 8px; padding: .6rem .75rem; margin: .4rem 0 .6rem; }
.angaben { display: grid; grid-template-columns: repeat(auto-fit, minmax(11rem, 1fr)); gap: .4rem 1rem; margin: .5rem 0 0; }
.angaben dt { font-size: .75rem; color: var(--muted, #667); }
.angaben dd { margin: 0; }
.iban { font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace; font-size: .9rem; }
.knoepfe { flex-wrap: wrap; gap: .4rem; }
.formular { border-top: 1px solid var(--line, #dde3ea); margin-top: .75rem; padding-top: .5rem; }
.formular h4 { margin: .2rem 0 .5rem; }
.upload { position: relative; margin-left: .5rem; cursor: pointer; }
.upload input { position: absolute; inset: 0; opacity: 0; width: 100%; cursor: pointer; }
.mandat.offen { border-color: var(--warn, #d9a400); }
.mandattext { background: var(--bg-soft, #f6f8fa); border-radius: 6px; padding: .4rem .7rem; margin: .5rem 0; max-height: 16rem; overflow: auto; }
.rueckgaben { padding-left: 1.1rem; margin: .2rem 0 .6rem; }
.verlauf ul { padding-left: 1.1rem; margin: .4rem 0 0; }
.verlauf li { margin-bottom: .25rem; }
</style>
