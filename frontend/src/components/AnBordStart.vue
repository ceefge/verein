<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue';
import { api } from '@/api/client';
import type { BordStand, Mitfahrer, ZugeordnetesBoot } from '@/api/types';
import { fmtZeitstempel } from '@/format';
import { kartenLink, positionText, standortBestimmen, type Standort } from '@/exif';
import { useAuthStore } from '@/stores/auth';
import { oderVormerken } from '@/offline/warteschlange';
import { nachAussteigen } from '@/app/bord';
import BordWache from '@/components/BordWache.vue';

/**
 * Übersicht ganz oben: Bin ich noch an Bord gemeldet, stehen Boot und Einstiegszeit hier, mit „Aussteigen“ – Zeitpunkt vorbelegt mit
 * jetzt (änderbar), [P] übernimmt die GPS-Position. Als Verwalter mit weiteren Leuten an Bord gibt es zusätzlich „Fahrt Ende“.
 */
const auth = useAuthStore();

interface MeineFahrt { boot: ZugeordnetesBoot; stand: BordStand; ich: Mitfahrer }
const fahrten = ref<MeineFahrt[]>([]);
const fehler = ref('');
const laeuft = ref(false);
const meldung = ref('');

const form = reactive({ bootId: null as string | null, zeit: '', vorgabe: '', position: null as Standort | null, positionLaedt: false });

function lokal(d: Date) {
  const p = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())}T${p(d.getHours())}:${p(d.getMinutes())}`;
}

async function laden() {
  if (!auth.modulAktiv('boote')) return;
  try {
    const boote = (await api.booteZugeordnet()).filter((b) => b.anBord);
    const liste: MeineFahrt[] = [];
    for (const boot of boote) {
      const stand = await api.bord(boot.id);
      const ich = stand.anBord.find((m) => m.id === stand.ich);
      if (ich) liste.push({ boot, stand, ich });
    }
    fahrten.value = liste;
  } catch {
    /* ohne Bootsdaten: nichts anzeigen */
  }
}
onMounted(laden);

function oeffnen(f: MeineFahrt) {
  fehler.value = '';
  meldung.value = '';
  const jetzt = lokal(new Date());
  Object.assign(form, { bootId: f.boot.id, zeit: jetzt, vorgabe: jetzt, position: null });
}

async function positionUmschalten() {
  if (form.position) {
    form.position = null;
    return;
  }
  fehler.value = '';
  form.positionLaedt = true;
  try {
    form.position = await standortBestimmen();
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    form.positionLaedt = false;
  }
}

/** Andere an Bord und ich darf eintragen (Verwalter): dann auch „Fahrt Ende“ anbieten. */
const andereAnBord = (f: MeineFahrt) => f.stand.darfEintragen && f.stand.anBord.some((m) => m.id !== f.stand.ich);

async function aussteigen(f: MeineFahrt, alle = false) {
  // Unveränderte Vorgabe = jetzt (genau zum Zeitpunkt des Klicks, nicht der Minute beim Öffnen).
  const zeit = !form.zeit || form.zeit === form.vorgabe ? null : new Date(form.zeit).toISOString();
  const s = { zeit, breite: form.position?.breite ?? null, laenge: form.position?.laenge ?? null };
  fehler.value = '';
  laeuft.value = true;
  try {
    // Ohne Netz: auf dem Gerät vormerken (Zeitpunkt jetzt), gesendet wird, sobald die Verbindung wieder da ist.
    const titel = alle ? `Fahrt Ende „${f.boot.name}“` : `Aussteigen „${f.boot.name}“`;
    const antwort = await oderVormerken<BordStand>(titel, 'POST', `/api/boote/${f.boot.id}/bord/${alle ? 'ende' : 'aussteigen'}`, s);
    form.bootId = null;
    meldung.value = !antwort ? `Keine Verbindung: ${titel} ist auf diesem Gerät gespeichert und wird gesendet, sobald wieder Netz da ist.`
      : alle ? `Fahrt der „${f.boot.name}“ beendet – alle von Bord.` : `Von Bord der „${f.boot.name}“ gegangen.`;
    if (!antwort) return;
    void nachAussteigen(f.boot.id);
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}
</script>

<template>
  <section v-if="fahrten.length || meldung" class="card an-bord" aria-label="An Bord">
    <div v-for="f in fahrten" :key="f.boot.id" class="fahrt">
      <div class="row kopf">
        <span class="symbol" aria-hidden="true">⛵</span>
        <span>
          Du bist an Bord der <RouterLink :to="`/boote/${f.boot.id}`"><strong>{{ f.boot.name }}</strong></RouterLink>
          <span class="muted"> · seit {{ fmtZeitstempel(f.ich.ein) }}</span>
          <template v-if="f.stand.anBord.length > 1"><br /><span class="small muted">mit {{ f.stand.anBord.filter((m) => m.id !== f.ich.id).map((m) => m.name).join(', ') }}</span></template>
        </span>
        <span class="spacer"></span>
        <button v-if="form.bootId !== f.boot.id" type="button" class="btn small" @click="oeffnen(f)">Aussteigen</button>
      </div>

      <form v-if="form.bootId === f.boot.id" class="einschub" @submit.prevent="aussteigen(f)">
        <p v-if="andereAnBord(f)" class="alert" style="margin: 0 0 .4rem">Es sind noch andere an Bord. Endet die Fahrt? Dann steigen alle aus.</p>
        <div class="row small" style="gap: .5rem">
          <label :for="`ab-zeit-${f.boot.id}`" style="margin: 0">Zeitpunkt</label>
          <input :id="`ab-zeit-${f.boot.id}`" v-model="form.zeit" type="datetime-local" :max="lokal(new Date())" style="width: auto" />
          <button v-if="form.zeit !== form.vorgabe" type="button" class="link small" @click="form.zeit = form.vorgabe = lokal(new Date())">jetzt</button>
          <button type="button" class="umschalter" :class="{ an: form.position }" :aria-pressed="!!form.position" :disabled="form.positionLaedt"
            title="[P] Eigene Position (GPS) mit eintragen" @click="positionUmschalten">{{ form.positionLaedt ? '[P] …' : '[P] 📍' }}</button>
          <a v-if="form.position" :href="kartenLink(form.position.breite, form.position.laenge)" target="_blank" rel="noopener" class="muted">
            {{ positionText(form.position.breite, form.position.laenge) }}</a>
          <span v-if="form.position" class="muted">±{{ form.position.genauigkeit }} m</span>
        </div>
        <div class="row" style="margin-top: .5rem; gap: .4rem">
          <button v-if="andereAnBord(f)" class="btn small" type="button" :disabled="laeuft" @click="aussteigen(f, true)">Fahrt Ende – alle von Bord</button>
          <button class="btn small" :class="{ secondary: andereAnBord(f) }" type="submit" :disabled="laeuft">
            {{ andereAnBord(f) ? 'Nur ich von Bord' : 'Von Bord' }}</button>
          <button class="btn secondary small" type="button" @click="form.bootId = null">Abbrechen</button>
        </div>
      </form>
      <BordWache :boot-id="f.boot.id" :boot-name="f.boot.name" />
    </div>
    <p v-if="meldung" class="small ok-text">{{ meldung }}</p>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
  </section>
</template>

<style scoped>
.an-bord { border-left: 4px solid var(--navy); }
.fahrt + .fahrt { border-top: 1px solid var(--line); margin-top: .6rem; padding-top: .6rem; }
.kopf { gap: .5rem; align-items: center; flex-wrap: nowrap; }
.symbol { font-size: 1.4rem; }
.einschub { margin-top: .5rem; }
.ok-text { color: var(--ok); margin: .3rem 0 0; }
.umschalter { border: 1px solid var(--line); background: transparent; color: inherit; border-radius: 999px; padding: .1rem .55rem; cursor: pointer; font: inherit; }
.umschalter.an { background: var(--navy); border-color: var(--navy); color: #fff; }
@media (max-width: 600px) { .kopf { flex-wrap: wrap; } }
</style>
