<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue';
import { useRouter } from 'vue-router';
import { api } from '@/api/client';
import type { Tor } from '@/api/types';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';
import { useAuthStore } from '@/stores/auth';

/** Tore mit Schließanlage; ein Klick öffnet das Tor mit allen freigeschalteten Mitgliedern. */
const auth = useAuthStore();
const router = useRouter();
const tore = ref<Tor[]>([]);
const fehler = ref('');
const meldung = ref('');
const darf = computed(() => auth.hat('schluessel.bearbeiten'));
const neu = reactive({ offen: false, name: '', beschreibung: '' });

async function laden() {
  try {
    tore.value = await api.tore();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function anlegen() {
  fehler.value = '';
  meldung.value = '';
  try {
    const t = await api.torSpeichern(null, { name: neu.name, beschreibung: neu.beschreibung, aktiv: true });
    Object.assign(neu, { offen: false, name: '', beschreibung: '' });
    meldung.value = `Tor „${t.name}“ angelegt.`;
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

onMounted(laden);
</script>

<template>
  <div class="container medium">
    <h1>Schlüssel &amp; Tore<SeitenKnoepfe /></h1>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung" class="alert ok">{{ meldung }}</div>
    <div class="row" style="margin-bottom: .75rem">
      <span class="small muted">Ein Tor öffnen, um Mitglieder freizuschalten. Einzelne Mitglieder schaltest du auch im Mitglied unter „Schlüssel“ frei.</span>
      <span class="spacer"></span>
      <button v-if="darf && !neu.offen" type="button" class="btn small" @click="neu.offen = true">Neues Tor</button>
    </div>
    <form v-if="neu.offen" class="einschub" @submit.prevent="anlegen">
      <div class="fields">
        <div class="field"><label for="tor-name">Name</label><input id="tor-name" v-model="neu.name" maxlength="100" required placeholder="z. B. Haupttor Hafen" /></div>
        <div class="field"><label for="tor-beschr">Beschreibung</label>
          <input id="tor-beschr" v-model="neu.beschreibung" maxlength="500" placeholder="Lage, Schlüssel/Chip/Code" /></div>
      </div>
      <div class="row">
        <button class="btn small" type="submit">Anlegen</button>
        <button class="btn secondary small" type="button" @click="neu.offen = false">Abbrechen</button>
      </div>
    </form>
    <div class="table-wrap">
      <table>
        <thead><tr><th>Tor</th><th>Beschreibung</th><th class="zahl">Freigeschaltet</th></tr></thead>
        <tbody>
          <tr v-for="t in tore" :key="t.id" class="klickbar" :style="t.aktiv ? '' : 'color: var(--muted)'" title="Tor öffnen"
            @click="router.push(`/schluessel/${t.id}`)">
            <td><strong>{{ t.name }}</strong><span v-if="!t.aktiv" class="tag" style="margin-left: .3rem">stillgelegt</span></td>
            <td class="small">{{ t.beschreibung }}</td>
            <td class="zahl">{{ t.freigeschaltet }}</td>
          </tr>
          <tr v-if="tore.length === 0"><td colspan="3" class="muted">Noch keine Tore angelegt.</td></tr>
        </tbody>
      </table>
    </div>
  </div>
</template>
