<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue';
import { useRouter } from 'vue-router';
import { api } from '@/api/client';
import type { DienstZeile, Gruppe } from '@/api/types';
import { fmtZeitraum, heuteIso } from '@/format';
import { useAuthStore } from '@/stores/auth';

/** Arbeitsdienste: kommende zum Zusagen, vergangene zum Stunden-Einreichen; Funktionsträger laden ein. */
const auth = useAuthStore();
const router = useRouter();
const darfEinladen = computed(() => auth.hat('arbeitsdienst.einladen'));
const zeitraum = ref<'kommend' | 'vergangen'>('kommend');
const liste = ref<DienstZeile[]>([]);
const gruppen = ref<Gruppe[]>([]);
const fehler = ref('');
const formOffen = ref(false);
const laeuft = ref(false);

const naechsterSamstag = (() => {
  const d = new Date();
  d.setDate(d.getDate() + ((6 - d.getDay() + 7) % 7 || 7));
  return d.toISOString().slice(0, 10);
})();
const f = reactive({ titel: '', ort: '', beschreibung: '', datum: naechsterSamstag, von: '09:00', bis: '13:00', limit: null as number | null, gruppeId: '', schluss: '' });

async function laden() {
  fehler.value = '';
  try {
    liste.value = await api.dienste(zeitraum.value);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

function wechseln(z: 'kommend' | 'vergangen') {
  zeitraum.value = z;
  void laden();
}

async function einladen() {
  fehler.value = '';
  laeuft.value = true;
  try {
    const r = await api.dienstEinladen({
      titel: f.titel, ort: f.ort, beschreibung: f.beschreibung,
      beginn: new Date(`${f.datum}T${f.von}`).toISOString(), ende: new Date(`${f.datum}T${f.bis}`).toISOString(),
      teilnehmerlimit: f.limit || null, gruppeId: f.gruppeId || null,
      anmeldeschluss: f.schluss ? new Date(`${f.schluss}T23:59`).toISOString() : null,
    });
    // Formular sofort schließen und leeren: auch wenn der Seitenwechsel scheitert, kann es nicht erneut abgeschickt werden.
    formOffen.value = false;
    f.titel = '';
    f.beschreibung = '';
    const ziel = `/arbeitsstunden/dienst/${r.id}?neu=1`;
    await router.push(ziel).catch(() => window.location.assign(router.resolve(ziel).href));
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

function status(d: DienstZeile): { text: string; klasse: string } | null {
  if (d.abgesagt) return { text: 'abgesagt', klasse: 'bad' };
  if (d.meineStunden === 'Bestaetigt') return { text: 'Stunden bestätigt', klasse: 'ok' };
  if (d.meineStunden === 'Erfasst') return { text: 'Stunden eingereicht', klasse: 'warn' };
  if (d.meineStunden === 'Abgelehnt') return { text: 'Stunden zurückgewiesen', klasse: 'bad' };
  if (d.vorbei && d.meinStatus === 'Angemeldet') return { text: 'Stunden einreichen', klasse: 'warn' };
  if (d.meinStatus === 'Angemeldet') return { text: 'zugesagt', klasse: 'ok' };
  if (d.meinStatus === 'Warteliste') return { text: 'Warteliste', klasse: 'warn' };
  return null;
}

onMounted(async () => {
  await laden();
  if (darfEinladen.value) gruppen.value = await api.gruppen().catch(() => []);
});
</script>

<template>
  <div>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div class="row" style="margin-bottom: .75rem">
      <button type="button" class="btn small" :class="{ secondary: zeitraum !== 'kommend' }" @click="wechseln('kommend')">Kommende</button>
      <button type="button" class="btn small" :class="{ secondary: zeitraum !== 'vergangen' }" @click="wechseln('vergangen')">Vergangene</button>
      <span class="spacer"></span>
      <button v-if="darfEinladen && !formOffen" type="button" class="btn small" @click="formOffen = true">Zum Arbeitsdienst einladen</button>
    </div>

    <form v-if="formOffen" class="card" style="margin-bottom: 1rem" @submit.prevent="einladen">
      <h2 style="margin-top: 0">Einladung zum Arbeitsdienst</h2>
      <p class="small muted" style="margin-top: 0">
        Legt einen Kalendereintrag mit Zusage an und lädt im Chat ein (Vereinskanal bzw. Kanal der Gruppe). Du bestätigst danach die eingereichten Stunden.
      </p>
      <div class="fields">
        <div class="field"><label for="dt">Titel</label><input id="dt" v-model="f.titel" required maxlength="200" placeholder="z. B. Slipanlage reinigen" /></div>
        <div class="field"><label for="do">Ort</label><input id="do" v-model="f.ort" maxlength="200" placeholder="z. B. Steganlage" /></div>
      </div>
      <div class="fields">
        <div class="field"><label for="dd">Datum</label><input id="dd" v-model="f.datum" type="date" required :min="heuteIso()" /></div>
        <div class="field"><label for="dv">von</label><input id="dv" v-model="f.von" type="time" required /></div>
        <div class="field"><label for="db">bis</label><input id="db" v-model="f.bis" type="time" required /></div>
        <div class="field"><label for="dl">Helfer gesucht (optional)</label><input id="dl" v-model.number="f.limit" type="number" min="1" /></div>
      </div>
      <div class="fields">
        <div class="field">
          <label for="dg">Einladen</label>
          <select id="dg" v-model="f.gruppeId">
            <option value="">alle Mitglieder</option>
            <option v-for="g in gruppen" :key="g.id" :value="g.id">nur Gruppe {{ g.name }}</option>
          </select>
        </div>
        <div class="field"><label for="ds">Zusage bis (optional)</label><input id="ds" v-model="f.schluss" type="date" :max="f.datum" /></div>
      </div>
      <div class="field"><label for="dbe">Beschreibung</label><textarea id="dbe" v-model="f.beschreibung" rows="3" placeholder="Was ist zu tun, was mitbringen?"></textarea></div>
      <div class="row">
        <button class="btn" type="submit" :disabled="laeuft">Einladen</button>
        <button class="btn secondary" type="button" @click="formOffen = false">Abbrechen</button>
      </div>
    </form>

    <p v-if="liste.length === 0" class="muted">{{ zeitraum === 'kommend' ? 'Keine anstehenden Arbeitsdienste.' : 'Keine vergangenen Arbeitsdienste.' }}</p>
    <div class="dienste">
      <RouterLink v-for="d in liste" :key="d.id" :to="`/arbeitsstunden/dienst/${d.id}`" class="card dienst" :class="{ abgesagt: d.abgesagt }">
        <div class="row" style="justify-content: space-between; align-items: flex-start">
          <div>
            <strong>{{ d.titel }}</strong>
            <div class="small">{{ fmtZeitraum(d.beginn, d.ende, false) }}<template v-if="d.ort"> · {{ d.ort }}</template></div>
            <div class="small muted">eingeladen von {{ d.einladender }} · {{ d.angemeldet }}<template v-if="d.teilnehmerlimit"> / {{ d.teilnehmerlimit }}</template> zugesagt</div>
          </div>
          <div style="text-align: right">
            <span v-if="status(d)" class="tag" :class="status(d)!.klasse">{{ status(d)!.text }}</span>
            <div v-if="d.zuPruefen" class="small"><span class="tag warn">{{ d.zuPruefen }} zu prüfen</span></div>
          </div>
        </div>
      </RouterLink>
    </div>
  </div>
</template>
