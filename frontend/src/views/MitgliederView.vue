<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from 'vue';
import { useRouter } from 'vue-router';
import { api } from '@/api/client';
import type { Gruppe, MitgliedListe, Seite, Zahlweg } from '@/api/types';
import { fmtTag } from '@/format';
import { useAuthStore } from '@/stores/auth';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';
import PortraitKreis from '@/components/PortraitKreis.vue';

const auth = useAuthStore();
const router = useRouter();
const gruppen = ref<Gruppe[]>([]);
const seite = ref<Seite<MitgliedListe> | null>(null);
const fehler = ref('');
const filter = reactive({ suche: '', gruppe: '', status: 'aktiv', zahlweg: '' as Zahlweg | '', seite: 1 });
// Zahlungsweise (Lastschrift) nur, wo Beiträge aktiv sind und gelesen werden dürfen.
const zahlwegZeigen = computed(() => auth.modulAktiv('beitraege') && auth.hat('beitraege.lesen'));

let timer: ReturnType<typeof setTimeout> | undefined;

async function laden() {
  fehler.value = '';
  try {
    seite.value = await api.mitglieder({ ...filter, zahlweg: filter.zahlweg || undefined, groesse: 50 });
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}

// Suche verzögert, Filterwechsel sofort; jeweils zurück auf Seite 1.
watch(() => filter.suche, () => {
  clearTimeout(timer);
  timer = setTimeout(() => { filter.seite = 1; void laden(); }, 250);
});
watch(() => [filter.gruppe, filter.status, filter.zahlweg], () => { filter.seite = 1; void laden(); });

function blaettern(delta: number) {
  filter.seite += delta;
  void laden();
}

const seiten = () => (seite.value ? Math.max(1, Math.ceil(seite.value.gesamt / seite.value.groesse)) : 1);

onMounted(async () => {
  gruppen.value = await api.gruppen().catch(() => []);
  await laden();
});
</script>

<template>
  <div class="container">
    <div class="row" style="margin-bottom: .75rem">
      <h1 style="margin: 0; border: 0">Mitglieder<SeitenKnoepfe /></h1>
      <span class="spacer"></span>
      <RouterLink v-if="auth.hat('mitglieder.bearbeiten')" to="/mitglieder/neu" class="btn">Neues Mitglied</RouterLink>
    </div>
    <div class="card" style="margin-bottom: 1rem">
      <div class="fields">
        <div>
          <label for="suche">Suche</label>
          <input id="suche" v-model="filter.suche" placeholder="Name, Nummer, Ort, E-Mail" />
        </div>
        <div>
          <label for="gruppe">Gruppe</label>
          <select id="gruppe" v-model="filter.gruppe">
            <option value="">alle</option>
            <option v-for="g in gruppen" :key="g.id" :value="g.id">{{ g.name }} ({{ g.anzahl }})</option>
          </select>
        </div>
        <div>
          <label for="status">Status</label>
          <select id="status" v-model="filter.status">
            <option value="aktiv">aktiv</option>
            <option value="ausgetreten">ausgetreten</option>
            <option value="alle">alle</option>
          </select>
        </div>
        <div v-if="zahlwegZeigen">
          <label for="zahlweg">Zahlungsweise</label>
          <select id="zahlweg" v-model="filter.zahlweg">
            <option value="">alle</option>
            <option value="Lastschrift">Lastschrift</option>
            <option value="Ueberweisung">Überweisung</option>
          </select>
        </div>
      </div>
    </div>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <template v-if="seite">
      <p class="small muted">{{ seite.gesamt }} Treffer</p>
      <div class="table-wrap">
        <table>
          <thead>
            <tr><th>Nr.</th><th>Name</th><th>Ort</th><th>E-Mail</th><th>Eintritt</th><th>Gruppen</th><th>Konto</th></tr>
          </thead>
          <tbody>
            <tr v-for="m in seite.eintraege" :key="m.id" class="klickbar" @click="router.push(`/mitglieder/${m.id}`)">
              <td>{{ m.mitgliedsnummer }}</td>
              <td><PortraitKreis :name="`${m.vorname} ${m.nachname}`" :mitglied-id="m.id" :groesse="26" style="margin-right: .45rem" /><strong>{{ m.nachname }}</strong>, {{ m.vorname }}<span v-if="m.austritt" class="tag bad" style="margin-left: .3rem">ausgetreten</span><span v-if="zahlwegZeigen && m.lastschrift" class="tag ok" style="margin-left: .3rem" title="Zahlungsweise SEPA-Lastschrift">Lastschrift</span></td>
              <td>{{ m.ort }}</td>
              <td class="small">{{ m.email }}</td>
              <td>{{ fmtTag(m.eintritt) }}</td>
              <td><span v-for="g in m.gruppen" :key="g" class="tag">{{ g }}</span></td>
              <td>{{ m.hatKonto ? '✓' : '' }}</td>
            </tr>
          </tbody>
        </table>
      </div>
      <div class="row" style="margin-top: .75rem">
        <button class="btn secondary small" type="button" :disabled="filter.seite <= 1" @click="blaettern(-1)">← zurück</button>
        <span class="small">Seite {{ filter.seite }} von {{ seiten() }}</span>
        <button class="btn secondary small" type="button" :disabled="filter.seite >= seiten()" @click="blaettern(1)">weiter →</button>
      </div>
    </template>
  </div>
</template>
