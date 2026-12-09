<script setup lang="ts">
import { computed, onMounted, ref } from 'vue';
import { api } from '@/api/client';
import type { MeinHafen, Soll, StundenkontoDetail, TerminListe, TidenStart } from '@/api/types';
import { fmtEuro, fmtRelativ, fmtTag, fmtZahl, fmtZeitraum, heuteIso, kategorieFarbe } from '@/format';
import { useAuthStore } from '@/stores/auth';
import { useChatStore } from '@/stores/chat';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';

const auth = useAuthStore();
const chat = useChatStore();
const termine = ref<TerminListe[]>([]);
const fehler = ref('');

const meine = computed(() => termine.value.filter((t) => t.meinStatus));
const naechste = computed(() => termine.value.filter((t) => !t.abgesagt).slice(0, 8));
const ungeleseneKanaele = computed(() => chat.kanaele.filter((k) => k.ungelesen > 0));
const stunden = ref<StundenkontoDetail | null>(null);
const hafen = ref<MeinHafen | null>(null);
const beitraege = ref<Soll[]>([]);
const offenBetrag = computed(() => beitraege.value.filter((s) => s.status !== 'Storniert').reduce((a, s) => a + s.betrag - s.bezahlt, 0));
const heute = heuteIso();
const tiden = ref<TidenStart | null>(null);

/** Tiden und Warnungen in deutscher Zeit (Häfen liegen in Deutschland). */
const ZONE = 'Europe/Berlin';
const tagSchluessel = new Intl.DateTimeFormat('sv-SE', { timeZone: ZONE, year: 'numeric', month: '2-digit', day: '2-digit' });
function tidenUhr(z: string) {
  return new Date(z).toLocaleTimeString('de-DE', { timeZone: ZONE, hour: '2-digit', minute: '2-digit' });
}
function tidenTag(z: string) {
  const d = tagSchluessel.format(new Date(z));
  const h = new Date();
  if (d === tagSchluessel.format(h)) return 'heute';
  if (d === tagSchluessel.format(new Date(h.getTime() + 864e5))) return 'morgen';
  return new Date(z).toLocaleDateString('de-DE', { timeZone: ZONE, weekday: 'short' });
}
function tidenMeter(cm: number) {
  return (cm / 100).toLocaleString('de-DE', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
}
function warnZeit(w: { beginn: string | null; ende: string | null }) {
  const t = (z: string) => `${tidenTag(z)} ${tidenUhr(z)}`;
  if (w.beginn && new Date(w.beginn) > new Date()) return w.ende ? `${t(w.beginn)} bis ${t(w.ende)}` : `ab ${t(w.beginn)}`;
  return w.ende ? `bis ${t(w.ende)}` : '';
}
const warnOrte = computed(() => (tiden.value ? `${tiden.value.name} und ${tiden.value.kueste}` : ''));

const meinePlaetze = computed(() => hafen.value?.belegungen.filter((b) => b.von <= heute && (!b.bis || b.bis >= heute)) ?? []);

onMounted(async () => {
  if (auth.modulAktiv('tiden')) api.tidenStart().then((t) => { tiden.value = t ?? null; }).catch(() => { tiden.value = null; });
  // Eigene Daten der übrigen Module (nur mit verknüpftem Mitgliedsdatensatz).
  if (auth.konto?.mitgliedId) {
    if (auth.modulAktiv('arbeitsstunden')) stunden.value = await api.stunden('ich', new Date().getFullYear()).catch(() => null);
    if (auth.modulAktiv('hafen')) hafen.value = await api.hafenMitglied('ich').catch(() => null);
    if (auth.modulAktiv('beitraege')) beitraege.value = await api.beitraegeMitglied('ich').catch(() => []);
  }
  if (!auth.modulAktiv('events')) return;
  try {
    const von = new Date();
    termine.value = await api.termine(von, new Date(von.getTime() + 60 * 86400_000));
  } catch (e) {
    fehler.value = (e as Error).message;
  }
});
</script>

<template>
  <div class="container">
    <h1>Moin, {{ auth.konto?.name.split(' ')[0] }}!<SeitenKnoepfe /></h1>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <section v-if="tiden" class="card tiden-start" aria-labelledby="tiden-start-titel">
      <div class="tiden-kopf">
        <h2 id="tiden-start-titel">Tiden {{ tiden.name }}</h2>
        <RouterLink :to="`/tiden?hafen=${tiden.id}&ansicht=verlauf`" class="small">Tagesverlauf →</RouterLink>
      </div>
      <ul v-if="tiden.ereignisse.length" class="tiden-liste">
        <li v-for="e in tiden.ereignisse" :key="e.zeit">
          <span class="art" :class="e.art">{{ e.art }}</span>
          <span class="wann">{{ tidenTag(e.zeit) }} <strong>{{ tidenUhr(e.zeit) }}</strong></span>
          <span class="hoehe">{{ e.mond ? '≈' : '' }}{{ tidenMeter(e.vorhersageCm ?? e.cm) }} m{{ e.amtlich || e.mond ? '' : '*' }}</span>
        </li>
      </ul>
      <p v-else class="muted small">Für diesen Hafen liegen gerade keine Daten vor.</p>

      <template v-if="tiden.warnungenAn">
        <ul v-if="tiden.warnungen?.length" class="warnungen">
          <li v-for="(w, i) in tiden.warnungen" :key="i" :class="`stufe-${w.rang}`">
            <div><strong>{{ w.ereignis }}</strong> <span class="small">· {{ w.stufe }} · {{ w.gebiet }}</span></div>
            <div v-if="w.text" class="small">{{ w.text }}</div>
            <div v-if="warnZeit(w)" class="small muted">{{ warnZeit(w) }}</div>
          </li>
        </ul>
        <p v-else-if="tiden.warnungenFehler" class="small muted">Die Warnungen des Deutschen Wetterdienstes sind gerade nicht abrufbar.</p>
        <p v-else class="small muted">Keine Wetterwarnungen für {{ warnOrte }}.</p>
      </template>
      <p v-if="tiden.bshText" class="small muted bsh">
        <strong>Wasserstand (BSH<template v-if="tiden.bshTextPegel">, {{ tiden.bshTextPegel }}</template>):</strong> {{ tiden.bshText }}
      </p>
      <p class="small muted quelle">
        Höhen über {{ tiden.bezug === 'SKN' ? 'Seekartennull' : 'Pegelnull' }}, mit Windeinfluss, soweit das BSH ihn vorhersagt; * eigene Berechnung<template v-if="tiden.ereignisse.some((e) => e.mond)">, ≈ grobe Näherung aus dem Mondlauf</template>.
        Nicht zur Navigation.<template v-if="tiden.warnungenAn"> Warnungen: Deutscher Wetterdienst.</template>{{ ' ' }}
        <RouterLink to="/profil?tab=einstellungen">Anpassen</RouterLink>
      </p>
    </section>
    <div class="grid">
      <section v-if="auth.modulAktiv('events')" class="card">
        <h2 style="margin-top: 0">Meine Anmeldungen</h2>
        <p v-if="meine.length === 0" class="muted">Du bist zu keinem kommenden Termin angemeldet.</p>
        <ul class="liste">
          <li v-for="t in meine" :key="t.id">
            <RouterLink :to="`/termine/${t.id}`">{{ t.titel }}</RouterLink>
            <span v-if="t.meinStatus === 'Warteliste'" class="tag warn" style="margin-left: .4rem">Warteliste</span>
            <div class="small muted">{{ fmtZeitraum(t.beginn, t.ende, t.ganztags) }}</div>
          </li>
        </ul>
      </section>
      <section v-if="auth.modulAktiv('events')" class="card">
        <h2 style="margin-top: 0">Nächste Termine</h2>
        <ul class="liste">
          <li v-for="t in naechste" :key="t.id">
            <span class="dot" :style="{ background: kategorieFarbe(t.kategorie) }"></span>
            <RouterLink :to="`/termine/${t.id}`">{{ t.titel }}</RouterLink>
            <div class="small muted">{{ fmtZeitraum(t.beginn, t.ende, t.ganztags) }}<template v-if="t.ort"> · {{ t.ort }}</template></div>
          </li>
        </ul>
        <RouterLink to="/termine" class="small">Zum Kalender →</RouterLink>
      </section>
      <section v-if="stunden" class="card">
        <h2 style="margin-top: 0">Meine Arbeitsstunden {{ stunden.jahr }}</h2>
        <p style="margin: 0 0 .4rem"><strong>{{ fmtZahl(stunden.konto.bestaetigt) }}</strong> von {{ fmtZahl(stunden.konto.soll) }} Stunden bestätigt
          <template v-if="stunden.konto.offen"> · {{ fmtZahl(stunden.konto.offen) }} in Prüfung</template></p>
        <div class="balken"><span :style="{ width: `${stunden.konto.soll ? Math.min(100, stunden.konto.bestaetigt / stunden.konto.soll * 100) : 100}%` }"></span></div>
        <p v-if="stunden.konto.fehlstunden" class="small muted">Es fehlen noch {{ fmtZahl(stunden.konto.fehlstunden) }} Stunden.</p>
        <RouterLink to="/arbeitsstunden" class="small">Stunden erfassen →</RouterLink>
      </section>
      <section v-if="hafen && (hafen.boote.length || hafen.warteliste.length)" class="card">
        <h2 style="margin-top: 0">Mein Boot</h2>
        <ul class="liste">
          <li v-for="b in meinePlaetze" :key="b.id">
            <strong>{{ b.anlage === 'Hafen' ? 'Liegeplatz' : 'Winterlager' }} {{ b.bereich }} {{ b.platz }}</strong> – „{{ b.boot }}“
            <div class="small muted">{{ b.bis ? `bis ${fmtTag(b.bis)}` : 'unbefristet' }}</div>
          </li>
          <li v-for="w in hafen.warteliste.filter((x) => x.status === 'Wartend')" :key="w.id">
            Warteliste {{ w.anlage }}: <strong>Platz {{ w.rang }}</strong> <span class="small muted">seit {{ fmtTag(w.eingang) }}</span>
          </li>
        </ul>
        <RouterLink to="/profil?tab=hafen" class="small">Details →</RouterLink>
      </section>
      <section v-if="auth.modulAktiv('beitraege') && beitraege.length" class="card">
        <h2 style="margin-top: 0">Meine Beiträge</h2>
        <p v-if="offenBetrag > 0">Offen: <strong style="color: var(--bad)">{{ fmtEuro(offenBetrag) }}</strong></p>
        <p v-else class="muted">Alles bezahlt – danke!</p>
        <RouterLink to="/profil?tab=beitraege" class="small">Übersicht →</RouterLink>
      </section>
      <section v-if="auth.modulAktiv('chat')" class="card">
        <h2 style="margin-top: 0">Chat</h2>
        <p v-if="ungeleseneKanaele.length === 0" class="muted">Keine ungelesenen Nachrichten.</p>
        <ul class="liste">
          <li v-for="k in ungeleseneKanaele" :key="k.id">
            <RouterLink :to="`/chat/${k.id}`">{{ k.name }}</RouterLink> <span class="badge">{{ k.ungelesen }}</span>
            <div class="small muted">
              <template v-if="k.letzteZeit">{{ fmtRelativ(k.letzteZeit) }} · </template>{{ k.letzterAutor }}: {{ k.letzteNachricht }}
            </div>
          </li>
        </ul>
        <RouterLink to="/chat" class="small">Zum Chat →</RouterLink>
      </section>
    </div>
  </div>
</template>

<style scoped>
.tiden-start { margin-bottom: 1rem; }
.tiden-kopf { display: flex; align-items: baseline; justify-content: space-between; gap: .5rem; flex-wrap: wrap; }
.tiden-kopf h2 { margin: 0 0 .5rem; }
.tiden-liste { list-style: none; margin: 0; padding: 0; display: grid; gap: .35rem 1.2rem; grid-template-columns: repeat(auto-fill, minmax(11.5rem, 1fr)); }
.tiden-liste li { display: flex; align-items: baseline; gap: .45rem; font-variant-numeric: tabular-nums; white-space: nowrap; }
.art { display: inline-block; min-width: 1.9rem; font-size: .75rem; font-weight: 700; border-radius: 4px; text-align: center; padding: 0 .2rem; }
.art.HW { background: var(--navy); color: #fff; }
.art.NW { background: #dfe6eb; color: var(--navy); }
.wann { color: var(--navy); }
.hoehe { color: var(--muted); }
.warnungen { list-style: none; margin: .8rem 0 0; padding: 0; display: grid; gap: .4rem; }
.warnungen li { border-left: 5px solid #ffeb3b; background: #fffbe6; padding: .4rem .6rem; border-radius: 0 6px 6px 0; }
.warnungen li.stufe-2 { border-left-color: #fb8c00; background: #fff3e0; }
.warnungen li.stufe-3 { border-left-color: #e53935; background: #fdecea; }
.warnungen li.stufe-4 { border-left-color: #880e4f; background: #f8e1ec; }
.bsh { margin: .6rem 0 0; }
.quelle { margin: .6rem 0 0; }
</style>
