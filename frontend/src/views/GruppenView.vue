<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue';
import { useRouter } from 'vue-router';
import { api } from '@/api/client';
import type { Gruppe } from '@/api/types';
import { useAuthStore } from '@/stores/auth';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';

const auth = useAuthStore();
const router = useRouter();
const gruppen = ref<Gruppe[]>([]);
const fehler = ref('');
const filter = ref('');
const neu = reactive({ name: '', beschreibung: '', offen: false });

const darf = computed(() => auth.hat('gruppen.bearbeiten'));
const gefiltert = computed(() => {
  const f = filter.value.trim().toLowerCase();
  return f ? gruppen.value.filter((g) => `${g.name} ${g.beschreibung}`.toLowerCase().includes(f)) : gruppen.value;
});

async function laden() {
  try {
    gruppen.value = await api.gruppen();
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

async function anlegen() {
  fehler.value = '';
  try {
    const r = await api.gruppeAnlegen(neu.name, neu.beschreibung);
    await router.push(`/verwaltung/gruppen/${r.id}`);
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

onMounted(laden);
</script>

<template>
  <div class="container medium">
    <div class="row" style="margin-bottom: .75rem">
      <h1 style="margin: 0; border: 0">Gruppen<SeitenKnoepfe /></h1>
      <span class="spacer"></span>
      <button v-if="darf" class="btn" type="button" @click="neu.offen = !neu.offen">Neue Gruppe</button>
    </div>
    <p class="small muted">
      Gruppen steuern, wer Termine sieht, bilden die Gruppenkanäle im Chat und dienen als Verteiler.
    </p>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <form v-if="neu.offen" class="card" style="margin-bottom: 1rem" @submit.prevent="anlegen">
      <div class="fields">
        <div class="field"><label for="gn">Name</label><input id="gn" v-model="neu.name" required maxlength="100" /></div>
        <div class="field"><label for="gb">Beschreibung</label><input id="gb" v-model="neu.beschreibung" /></div>
      </div>
      <button class="btn" type="submit">Anlegen</button>
    </form>
    <input v-model="filter" placeholder="Gruppen filtern" style="margin-bottom: .75rem" />
    <div class="table-wrap">
      <table>
        <thead><tr><th>Gruppe</th><th>Beschreibung</th><th class="zahl">Mitglieder (aktiv)</th></tr></thead>
        <tbody>
          <tr v-for="g in gefiltert" :key="g.id" class="klickbar" @click="router.push(`/verwaltung/gruppen/${g.id}`)">
            <td><strong>{{ g.name }}</strong></td>
            <td class="small">{{ g.beschreibung }}</td>
            <td class="zahl">{{ g.anzahl }}</td>
          </tr>
          <tr v-if="gefiltert.length === 0"><td colspan="3" class="muted">Keine Gruppen gefunden.</td></tr>
        </tbody>
      </table>
    </div>
  </div>
</template>
