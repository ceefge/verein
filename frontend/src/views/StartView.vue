<script setup lang="ts">
import { computed, onMounted, ref } from 'vue';
import { api } from '@/api/client';
import type { MeinHafen, Soll, StundenkontoDetail, TerminListe } from '@/api/types';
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
const meinePlaetze = computed(() => hafen.value?.belegungen.filter((b) => b.von <= heute && (!b.bis || b.bis >= heute)) ?? []);

onMounted(async () => {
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
