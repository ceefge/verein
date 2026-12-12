<script setup lang="ts">
import { computed, reactive, ref } from 'vue';
import { useRouter } from 'vue-router';
import { api } from '@/api/client';
import BootFormular from '@/components/BootFormular.vue';
import { useAuthStore } from '@/stores/auth';

/**
 * [+] Boot anlegen (zugeklappt): jedes Mitglied legt ein vereinsfremdes Boot an (Charter, Mitfahrt) und ist dessen Verwalter;
 * mit „Boote bearbeiten“ auch Vereins- und Mitgliedsboote. Ein- und Aussteigen danach auf der Seite des Bootes.
 */
const emit = defineEmits<{ angelegt: [name: string] }>();
const auth = useAuthStore();
const router = useRouter();
const darf = computed(() => auth.hat('boote.bearbeiten'));

const offen = ref(false);
const art = ref<'fremd' | 'verein' | 'mitglied'>('fremd');
const fehler = ref('');
const neu = reactive({ name: '', typ: '', fremdEigner: '', liegeort: '', laenge: null as number | null, ichSelbst: false, laeuft: false });

async function fremdAnlegen() {
  fehler.value = '';
  neu.laeuft = true;
  try {
    const r = await api.fremdbootAnlegen({ name: neu.name, typ: neu.typ, fremdEigner: neu.fremdEigner, liegeort: neu.liegeort, laenge: neu.laenge || null, ichSelbst: neu.ichSelbst });
    await router.push(`/boote/${r.id}`);
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    neu.laeuft = false;
  }
}

function gespeichert(name: string) {
  offen.value = false;
  emit('angelegt', name);
}
</script>

<template>
  <section class="card anlegen">
    <button type="button" class="kopf" :aria-expanded="offen" @click="offen = !offen">
      <span class="plus">{{ offen ? '−' : '+' }}</span> <strong>Boot anlegen</strong>
      <span class="small muted">Charter, Mitfahrt{{ darf ? ', Vereins- oder Mitgliedsboot' : '' }}</span>
    </button>
    <template v-if="offen">
      <div v-if="darf" class="row" style="gap: 1rem; margin: .6rem 0">
        <label class="check"><input v-model="art" type="radio" value="fremd" /> Charter / vereinsfremd</label>
        <label class="check"><input v-model="art" type="radio" value="verein" /> Vereinsboot</label>
        <label class="check"><input v-model="art" type="radio" value="mitglied" /> Boot eines Mitglieds</label>
      </div>
      <form v-if="art === 'fremd'" class="einschub" @submit.prevent="fremdAnlegen">
        <p class="small muted" style="margin-top: 0">Vereinsfremdes Boot – gechartert oder zum Mitsegeln. Du wirst sein Verwalter; einsteigen und Logbuch
          schreiben geht danach auf der Seite des Bootes. Bitte vorher in der Liste suchen, ob es das Boot schon gibt.</p>
        <div v-if="fehler" class="alert error">{{ fehler }}</div>
        <div class="fields">
          <div class="field"><label for="fb-name">Name des Bootes</label><input id="fb-name" v-model="neu.name" required maxlength="100" /></div>
          <div class="field"><label for="fb-typ">Typ</label><input id="fb-typ" v-model="neu.typ" maxlength="100" placeholder="z. B. Bavaria 37" /></div>
          <div class="field"><label for="fb-eigner">Eigner / Vercharterer</label>
            <label v-if="auth.konto?.mitgliedId" class="check" style="margin-bottom: .3rem"><input v-model="neu.ichSelbst" type="checkbox" /> ich selbst
              <span class="small muted">– mein eigenes Boot, z. B. nie im Vereinshafen</span></label>
            <input v-if="!neu.ichSelbst" id="fb-eigner" v-model="neu.fremdEigner" maxlength="100" placeholder="z. B. Yachtcharter Müller" /></div>
          <div class="field"><label for="fb-ort">Heimathafen</label><input id="fb-ort" v-model="neu.liegeort" maxlength="200" placeholder="z. B. Heiligenhafen" /></div>
          <div class="field"><label for="fb-l">Länge (m, optional)</label><input id="fb-l" v-model.number="neu.laenge" type="number" step="0.01" min="0" max="1000" /></div>
        </div>
        <div class="row">
          <button class="btn small" type="submit" :disabled="!neu.name.trim() || neu.laeuft">Anlegen</button>
          <button class="btn secondary small" type="button" @click="offen = false">Abbrechen</button>
        </div>
      </form>
      <BootFormular v-else :key="art" :vereinsboot="art === 'verein'" @gespeichert="gespeichert" @abbrechen="offen = false" />
    </template>
  </section>
</template>

<style scoped>
.anlegen { padding-top: .6rem; padding-bottom: .6rem; }
.kopf { display: flex; gap: .5rem; align-items: center; background: none; border: 0; padding: 0; font: inherit; color: inherit; cursor: pointer; width: 100%; text-align: left; }
.kopf strong { white-space: nowrap; }
.plus { flex: none; display: inline-flex; width: 1.5rem; height: 1.5rem; align-items: center; justify-content: center; border: 1px solid var(--line); border-radius: 6px; font-weight: bold; }
</style>
