<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from 'vue';
import { api } from '@/api/client';
import type { Abrechnung, Anlage, Tarif, Tarifstufe } from '@/api/types';
import { fmtEuro, fmtTag, fmtZahl } from '@/format';
import { useAuthStore } from '@/stores/auth';

/**
 * Liegeplatzabrechnung: Gebührenordnung nach Bootslänge pflegen, Vorschau je Saisonbelegung, dann Forderungen und
 * Rechnungsentwürfe anlegen. Prüfen und Versand wie bei den Beitragsrechnungen (Beiträge → Liegeplatzrechnungen).
 */
const auth = useAuthStore();
const darfAbrechnen = computed(() => auth.hat('beitraege.bearbeiten'));
const darfTarif = computed(() => auth.hat('beitraege.bearbeiten') || auth.hat('hafen.bearbeiten'));
const heute = new Date();
// Ab Oktober wird meist schon die kommende Saison abgerechnet.
const auswahl = reactive({ jahr: heute.getMonth() >= 9 ? heute.getFullYear() + 1 : heute.getFullYear(), anlage: 'Hafen' as Anlage });
const tarif = ref<Tarif | null>(null);
const daten = ref<Abrechnung | null>(null);
const fehler = ref('');
const meldung = ref('');
const laeuft = ref(false);
const nurOffen = ref(false);
const bearbeiten = ref(false);
const stufen = ref<Tarifstufe[]>([]);

const aktuelleStufen = computed(() => (auswahl.anlage === 'Hafen' ? tarif.value?.hafen : tarif.value?.winterlager) ?? []);
const zeilen = computed(() => (daten.value?.zeilen ?? []).filter((z) => !nurOffen.value || !z.berechnet));

function stufeText(s: Tarifstufe, i: number, liste: Tarifstufe[]) {
  const bereich = s.bisLaenge != null ? `bis ${fmtZahl(s.bisLaenge)} m` : i > 0 ? `über ${fmtZahl(liste[i - 1]!.bisLaenge ?? 0)} m` : 'alle Längen';
  const preis = s.pauschale === 0 ? `${fmtEuro(s.jeMeter)} je m` : s.jeMeter === 0 ? `${fmtEuro(s.pauschale)} pauschal` : `${fmtEuro(s.pauschale)} + ${fmtEuro(s.jeMeter)} je m`;
  return { bereich, preis };
}

async function laden() {
  fehler.value = '';
  try {
    [tarif.value, daten.value] = await Promise.all([api.hafenTarif(), api.hafenAbrechnung(auswahl.jahr, auswahl.anlage)]);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

watch(() => [auswahl.jahr, auswahl.anlage], () => { bearbeiten.value = false; meldung.value = ''; void laden(); });
onMounted(laden);

function tarifBearbeiten() {
  stufen.value = aktuelleStufen.value.map((s) => ({ ...s }));
  if (stufen.value.length === 0) stufen.value = [{ bisLaenge: null, pauschale: 0, jeMeter: 40 }];
  bearbeiten.value = true;
}

function stufeEinfuegen() {
  const letzte = stufen.value[stufen.value.length - 1]!;
  const davor = stufen.value[stufen.value.length - 2]?.bisLaenge ?? 6;
  stufen.value.splice(stufen.value.length - 1, 0, { bisLaenge: davor + 2, pauschale: letzte.pauschale, jeMeter: letzte.jeMeter });
}

async function tarifSpeichern() {
  fehler.value = '';
  try {
    const liste = stufen.value.map((s, i) => ({
      bisLaenge: i === stufen.value.length - 1 ? null : Number(s.bisLaenge), pauschale: Number(s.pauschale) || 0, jeMeter: Number(s.jeMeter) || 0,
    }));
    await api.hafenTarifSpeichern(auswahl.anlage, liste);
    bearbeiten.value = false;
    meldung.value = 'Gebührenordnung gespeichert. Bereits angelegte Forderungen bleiben unverändert.';
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function abrechnen() {
  if (!daten.value || daten.value.offen === 0) return;
  const text = `${daten.value.offen} Belegungen über zusammen ${fmtEuro(daten.value.offenSumme)} abrechnen? `
    + 'Es werden Forderungen angelegt und Rechnungsentwürfe erzeugt; versendet wird erst nach der Prüfung.';
  if (!window.confirm(text)) return;
  laeuft.value = true;
  fehler.value = '';
  try {
    const r = await api.hafenAbrechnen(auswahl.jahr, auswahl.anlage);
    meldung.value = `${r.forderungen} Forderungen angelegt, ${r.entwuerfe.neu} Rechnungsentwürfe erzeugt`
      + `${r.entwuerfe.ergaenzt ? `, ${r.entwuerfe.ergaenzt} ergänzt` : ''}.`;
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

async function einzelnAbrechnen(z: Abrechnung['zeilen'][number]) {
  laeuft.value = true;
  fehler.value = '';
  try {
    const r = await api.hafenAbrechnen(auswahl.jahr, auswahl.anlage, { belegungId: z.belegungId });
    meldung.value = `„${z.boot}“ (${z.eigner}): ${r.forderungen} Forderung angelegt, Rechnungsentwurf ${r.entwuerfe.neu ? 'erzeugt' : 'ergänzt'}.`;
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

/** Rechnung (auch Entwurf) als PDF in einem neuen Fenster zeigen. */
async function rechnungAnsehen(id: string) {
  // Fenster sofort öffnen (sonst blockt der Popup-Schutz), Inhalt nach dem Laden setzen.
  const fenster = window.open('', '_blank');
  fehler.value = '';
  try {
    const url = URL.createObjectURL(await api.rechnungPdf(id));
    if (fenster) fenster.location.href = url;
    else window.location.href = url;
    setTimeout(() => URL.revokeObjectURL(url), 60_000);
  } catch (e) {
    fenster?.close();
    fehler.value = (e as Error).message;
  }
}

function rechnungText(z: Abrechnung['zeilen'][number]) {
  const b = z.berechnet!;
  if (!b.rechnungStatus) return 'Forderung, ohne Rechnung';
  return b.rechnungStatus === 'Versendet' ? `Rechnung ${b.rechnung}` : b.rechnungStatus === 'Geprueft' ? 'Entwurf geprüft' : 'Entwurf';
}
</script>

<template>
  <div>
    <div class="row" style="margin-bottom: .75rem">
      <button type="button" class="btn small" :class="{ secondary: auswahl.anlage !== 'Hafen' }" @click="auswahl.anlage = 'Hafen'">Liegeplatz</button>
      <button type="button" class="btn small" :class="{ secondary: auswahl.anlage !== 'Winterlager' }" @click="auswahl.anlage = 'Winterlager'">Winterlager</button>
      <label for="aj" class="small" style="margin-left: 1rem">{{ auswahl.anlage === 'Hafen' ? 'Saison' : 'Winter ab' }}</label>
      <select id="aj" v-model.number="auswahl.jahr" style="width: auto">
        <option v-for="j in [heute.getFullYear() + 1, heute.getFullYear(), heute.getFullYear() - 1]" :key="j" :value="j">{{ j }}</option>
      </select>
      <span class="spacer"></span>
      <RouterLink :to="{ path: '/beitraege/rechnungen', query: { art: 'Liegeplatz', jahr: auswahl.jahr } }" class="btn secondary small">
        Liegeplatzrechnungen prüfen &amp; versenden →
      </RouterLink>
    </div>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>

    <div class="card" style="margin-bottom: 1rem">
      <div class="row" style="justify-content: space-between">
        <h2 style="margin: 0">Gebührenordnung {{ auswahl.anlage === 'Hafen' ? 'Liegeplatz (je Saison)' : 'Winterlager (je Winter)' }}</h2>
        <button v-if="darfTarif && !bearbeiten" type="button" class="btn secondary small" @click="tarifBearbeiten">Bearbeiten</button>
      </div>
      <p class="small muted">Gebühr nach Bootslänge: Pauschale + Länge × Satz je Meter der passenden Stufe.
        <template v-if="tarif?.standard"> Noch keine eigene Gebührenordnung – es gilt der Meterpreis aus der Konfiguration.</template></p>
      <table v-if="!bearbeiten" class="kompakt">
        <tbody>
          <tr v-for="(s, i) in aktuelleStufen" :key="i">
            <td>{{ stufeText(s, i, aktuelleStufen).bereich }}</td><td class="zahl"><strong>{{ stufeText(s, i, aktuelleStufen).preis }}</strong></td>
          </tr>
        </tbody>
      </table>
      <form v-else @submit.prevent="tarifSpeichern">
        <div class="table-wrap">
          <table>
            <thead><tr><th>Bootslänge bis (m)</th><th class="zahl">Pauschale (€)</th><th class="zahl">je Meter (€)</th><th></th></tr></thead>
            <tbody>
              <tr v-for="(s, i) in stufen" :key="i">
                <td>
                  <input v-if="i < stufen.length - 1" v-model.number="s.bisLaenge" type="number" step="0.5" min="0.5" required style="width: 7rem" />
                  <span v-else class="muted small">darüber (ohne Grenze)</span>
                </td>
                <td class="zahl"><input v-model.number="s.pauschale" type="number" step="0.01" min="0" style="width: 7rem" /></td>
                <td class="zahl"><input v-model.number="s.jeMeter" type="number" step="0.01" min="0" style="width: 7rem" /></td>
                <td class="zahl"><button v-if="stufen.length > 1 && i < stufen.length - 1" type="button" class="link small" @click="stufen.splice(i, 1)">entfernen</button></td>
              </tr>
            </tbody>
          </table>
        </div>
        <div class="row" style="margin-top: .6rem">
          <button type="button" class="btn secondary small" @click="stufeEinfuegen">Stufe einfügen</button>
          <span class="spacer"></span>
          <button type="button" class="btn secondary small" @click="bearbeiten = false">Abbrechen</button>
          <button type="submit" class="btn small">Speichern</button>
        </div>
      </form>
    </div>

    <template v-if="daten">
      <div class="kennzahlen">
        <div class="kennzahl"><div class="wert">{{ daten.zeilen.length }}</div><div class="name">Saisonbelegungen</div></div>
        <div class="kennzahl"><div class="wert">{{ fmtEuro(daten.summe) }}</div><div class="name">Gebühren gesamt</div></div>
        <div class="kennzahl"><div class="wert" :class="{ bad: daten.offen }">{{ daten.offen }}</div><div class="name">noch nicht abgerechnet</div></div>
        <div class="kennzahl"><div class="wert">{{ fmtEuro(daten.offenSumme) }}</div><div class="name">davon offen</div></div>
      </div>
      <div class="row" style="margin-bottom: .6rem">
        <label class="check"><input v-model="nurOffen" type="checkbox" /> nur noch nicht abgerechnete</label>
        <span class="spacer"></span>
        <button v-if="darfAbrechnen" type="button" class="btn" :disabled="laeuft || daten.offen === 0" @click="abrechnen">
          {{ daten.offen ? `${daten.offen} abrechnen (${fmtEuro(daten.offenSumme)})` : 'Alles abgerechnet' }}
        </button>
      </div>
      <div class="table-wrap">
        <table>
          <thead>
            <tr><th>Platz</th><th>Boot</th><th class="zahl">Länge</th><th>Eigner</th><th>Belegung</th><th>Stufe</th><th class="zahl">Gebühr</th><th>Stand</th></tr>
          </thead>
          <tbody>
            <tr v-for="z in zeilen" :key="z.belegungId">
              <td>{{ z.bereich }} {{ z.platz }}</td>
              <td><strong>{{ z.boot }}</strong></td>
              <td class="zahl">{{ fmtZahl(z.laenge) }} m</td>
              <td><RouterLink :to="`/mitglieder/${z.eignerId}?tab=hafen`">{{ z.eigner }}</RouterLink> <span class="small muted">{{ z.mitgliedsnummer }}</span></td>
              <td class="small">ab {{ fmtTag(z.von) }}<template v-if="z.bis"> bis {{ fmtTag(z.bis) }}</template></td>
              <td class="small">{{ z.stufe }}</td>
              <td class="zahl">
                {{ fmtEuro(z.berechnet?.betrag ?? z.betrag) }}
                <div v-if="z.berechnet && z.berechnet.betrag !== z.betrag" class="small muted" title="Nach aktueller Gebührenordnung">jetzt {{ fmtEuro(z.betrag) }}</div>
              </td>
              <td>
                <button v-if="z.berechnet?.rechnungId" type="button" class="tag ok tag-knopf" :title="`${rechnungText(z)} als PDF ansehen`"
                  @click="rechnungAnsehen(z.berechnet.rechnungId)">{{ rechnungText(z) }}</button>
                <span v-else-if="z.berechnet" class="tag ok">{{ rechnungText(z) }}</span>
                <template v-else>
                  <span class="tag warn">offen</span>
                  <button v-if="darfAbrechnen" type="button" class="link small" style="margin-left: .4rem" :disabled="laeuft"
                    title="Nur dieses Boot abrechnen" @click="einzelnAbrechnen(z)">abrechnen</button>
                </template>
              </td>
            </tr>
            <tr v-if="zeilen.length === 0"><td colspan="8" class="muted">Keine Saisonbelegungen für {{ auswahl.jahr }}.</td></tr>
          </tbody>
        </table>
      </div>
      <p class="small muted">Abgerechnet werden Saisonbelegungen: Liegeplatz, wenn sie die Saison berühren; Winterlager, wenn der Winter im gewählten Jahr beginnt.
        Gast- und Vertretungsbelegungen werden nicht berechnet. Bereits angelegte Forderungen werden nicht doppelt berechnet.</p>
    </template>
  </div>
</template>

<style scoped>
.tag-knopf { border: 0; cursor: pointer; font-family: inherit; line-height: inherit; text-decoration: underline; }
</style>
