<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import { useRouter } from 'vue-router';
import { api } from '@/api/client';
import type { Termin } from '@/api/types';
import { fmtDatum, fmtZeit, fmtZeitraum, kategorieFarbe } from '@/format';
import { useAuthStore } from '@/stores/auth';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';
import AenderungsHistorie from '@/components/AenderungsHistorie.vue';

const props = defineProps<{ id: string }>();
const auth = useAuthStore();
const router = useRouter();
const termin = ref<Termin | null>(null);
const fehler = ref('');
const meldung = ref('');
const kommentar = ref('');
const laeuft = ref(false);

const angemeldet = computed(() => termin.value?.teilnehmer.filter((t) => t.status === 'Angemeldet') ?? []);
const warteliste = computed(() => termin.value?.teilnehmer.filter((t) => t.status === 'Warteliste') ?? []);

async function laden() {
  fehler.value = '';
  try {
    termin.value = await api.termin(props.id);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

watch(() => props.id, laden, { immediate: true });

async function aktion(fn: () => Promise<unknown>, ok: string) {
  laeuft.value = true;
  fehler.value = '';
  meldung.value = '';
  try {
    await fn();
    meldung.value = ok;
    kommentar.value = '';
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

async function anmelden() {
  laeuft.value = true;
  try {
    const r = await api.anmelden(props.id, kommentar.value);
    meldung.value = r.status === 'Warteliste' ? 'Du stehst auf der Warteliste.' : 'Du bist angemeldet.';
    kommentar.value = '';
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

async function zumChat() {
  try {
    const k = await api.terminKanal(props.id);
    await router.push(`/chat/${k.id}`);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function loeschen(folgende: boolean) {
  const frage = folgende ? 'Diesen und alle folgenden Termine der Serie löschen?' : 'Diesen Termin löschen?';
  if (!window.confirm(frage)) return;
  await aktion(() => api.terminLoeschen(props.id, folgende), '');
  if (!fehler.value) await router.push('/termine');
}
</script>

<template>
  <div class="container medium">
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>
    <template v-if="termin">
      <div class="card">
        <div class="row">
          <span class="tag" :style="{ background: kategorieFarbe(termin.kategorie), color: '#fff' }">{{ termin.kategorie || 'Termin' }}</span>
          <span v-if="termin.serieId" class="tag">Serientermin</span>
          <span v-if="termin.gruppeName" class="tag">nur {{ termin.gruppeName }}</span>
          <span v-if="termin.abgesagt" class="tag bad">abgesagt</span>
        </div>
        <h1 style="margin-top: .5rem">{{ termin.titel }}<SeitenKnoepfe /></h1>
        <p>
          <strong>{{ fmtZeitraum(termin.beginn, termin.ende, termin.ganztags) }}</strong>
          <template v-if="termin.ort"><br />{{ termin.ort }}</template>
        </p>
        <p v-if="termin.beschreibung" style="white-space: pre-line">{{ termin.beschreibung }}</p>

        <div class="row">
          <RouterLink v-if="termin.kategorie === 'Arbeitsdienst' && auth.modulAktiv('arbeitsstunden')" :to="`/arbeitsstunden/dienst/${termin.id}`" class="btn">
            Arbeitsdienst: Zusage &amp; Stunden
          </RouterLink>
          <button v-if="auth.modulAktiv('chat')" class="btn secondary" type="button" @click="zumChat">Chat zum Termin</button>
          <template v-if="termin.darfBearbeiten">
            <RouterLink :to="`/termine/${termin.id}/bearbeiten`" class="btn secondary">{{ termin.serieId ? 'Diesen Termin bearbeiten' : 'Bearbeiten' }}</RouterLink>
            <AenderungsHistorie typ="Termin" :id="termin.id" :titel="termin.titel" />
            <RouterLink v-if="termin.serieId" :to="{ path: `/termine/${termin.id}/bearbeiten`, query: { umfang: 'serie' } }" class="btn secondary">Serie bearbeiten</RouterLink>
            <button class="btn danger small" type="button" :disabled="laeuft" @click="loeschen(false)">Löschen</button>
            <button v-if="termin.serieId" class="btn danger small" type="button" :disabled="laeuft" @click="loeschen(true)">
              Folgende der Serie löschen
            </button>
          </template>
        </div>
      </div>

      <div v-if="termin.anmeldungMoeglich" class="card">
        <h2 style="margin-top: 0">Anmeldung</h2>
        <p class="muted small">
          {{ angemeldet.length }}<template v-if="termin.teilnehmerlimit"> von {{ termin.teilnehmerlimit }}</template> angemeldet
          <template v-if="warteliste.length">, {{ warteliste.length }} auf der Warteliste</template>
          <template v-if="termin.anmeldeschluss"> · Anmeldeschluss {{ fmtDatum(termin.anmeldeschluss) }}, {{ fmtZeit(termin.anmeldeschluss) }}</template>
        </p>
        <template v-if="termin.meinStatus">
          <p>
            <span class="tag" :class="termin.meinStatus === 'Angemeldet' ? 'ok' : 'warn'">
              {{ termin.meinStatus === 'Angemeldet' ? 'Du bist angemeldet' : 'Du stehst auf der Warteliste' }}
            </span>
          </p>
          <button class="btn secondary" type="button" :disabled="laeuft" @click="aktion(() => api.abmelden(termin!.id), 'Du bist abgemeldet.')">
            Abmelden
          </button>
        </template>
        <template v-else-if="termin.anmeldeHinweis && !termin.anmeldeHinweis.includes('Warteliste')">
          <div class="alert info">{{ termin.anmeldeHinweis }}</div>
        </template>
        <form v-else class="row" @submit.prevent="anmelden">
          <input v-model="kommentar" maxlength="500" placeholder="Kommentar (optional, z. B. „bringe Kuchen mit“)" style="flex: 1; min-width: 220px" />
          <button class="btn" type="submit" :disabled="laeuft">
            {{ termin.anmeldeHinweis ? 'Auf die Warteliste' : 'Anmelden' }}
          </button>
        </form>

        <h3>Teilnehmer</h3>
        <p v-if="termin.teilnehmer.length === 0" class="muted">Noch niemand angemeldet.</p>
        <ol class="small">
          <li v-for="t in angemeldet" :key="t.kontoId">{{ t.name }}<span v-if="t.kommentar" class="muted"> – {{ t.kommentar }}</span></li>
        </ol>
        <template v-if="warteliste.length">
          <h3>Warteliste</h3>
          <ol class="small">
            <li v-for="t in warteliste" :key="t.kontoId">{{ t.name }}</li>
          </ol>
        </template>
      </div>
    </template>
    <p><RouterLink to="/termine">← Zum Kalender</RouterLink></p>
  </div>
</template>
