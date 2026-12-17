<script setup lang="ts">
import { onUnmounted, reactive, ref, watch } from 'vue';
import { api, herunterladen } from '@/api/client';
import type { AusblendGrund, ChatAnhang } from '@/api/types';
import { AUSBLEND_GRUENDE } from '@/format';
import FotoAnsicht from './FotoAnsicht.vue';

/**
 * Anhänge einer Chatnachricht: Fotos als Vorschaubild (Klick öffnet groß mit Zoom), PDF zum Ansehen, alle anderen Dokumente zum
 * Herunterladen. Inhalte werden mit Anmeldung geladen und als Objekt-URL gezeigt.
 */
const props = defineProps<{ anhaenge: ChatAnhang[]; moderator?: boolean }>();
const emit = defineEmits<{ geaendert: [] }>();
const grundWahl = reactive(new Map<string, AusblendGrund | ''>());

/** Moderator: Anhang ausblenden (mit Grund) bzw. wieder einblenden. */
async function ausblenden(a: ChatAnhang, grund: AusblendGrund | null) {
  try {
    await api.anhangAusblenden(a.id, grund);
    grundWahl.delete(a.id);
    emit('geaendert');
  } catch {
    fehler.add(a.id);
  }
}
const fotos = reactive(new Map<string, string>());
const gross = ref<ChatAnhang | null>(null);
const fehler = reactive(new Set<string>());

const istFoto = (a: ChatAnhang) => a.mimeTyp.startsWith('image/');
const groesse = (b: number) => (b >= 1_000_000 ? `${(b / 1_000_000).toLocaleString('de-DE', { maximumFractionDigits: 1 })} MB` : `${Math.max(1, Math.round(b / 1000))} KB`);

watch(() => props.anhaenge, (liste) => {
  for (const a of liste) {
    if (istFoto(a) && !fotos.has(a.id) && a.mimeTyp) {
      fotos.set(a.id, '');
      api.chatAnhang(a.id).then((b) => fotos.set(a.id, URL.createObjectURL(b))).catch(() => fehler.add(a.id));
    }
  }
}, { immediate: true });

onUnmounted(() => fotos.forEach((u) => u && URL.revokeObjectURL(u)));

async function oeffnen(a: ChatAnhang) {
  if (istFoto(a) && fotos.get(a.id)) {
    gross.value = a;
    return;
  }
  if (a.mimeTyp === 'application/pdf') {
    const fenster = window.open('', '_blank');
    try {
      const url = URL.createObjectURL(await api.chatAnhang(a.id));
      if (fenster) fenster.location.href = url;
      else window.location.href = url;
    } catch {
      fenster?.close();
      fehler.add(a.id);
    }
    return;
  }
  try {
    herunterladen(await api.chatAnhang(a.id), a.dateiname);
  } catch {
    fehler.add(a.id);
  }
}
</script>

<template>
  <div class="anhaenge">
    <template v-for="a in anhaenge" :key="a.id">
      <span v-if="a.ausgeblendet && !a.mimeTyp" class="small muted ausgeblendet">🚫 Anhang von der Moderation ausgeblendet</span>
      <button v-else-if="istFoto(a) && fotos.get(a.id)" type="button" class="foto" :title="`${a.dateiname} – groß ansehen`" @click.stop="oeffnen(a)">
        <img :src="fotos.get(a.id)" :alt="a.dateiname" />
      </button>
      <button v-else type="button" class="link small datei" :title="a.mimeTyp === 'application/pdf' ? 'Ansehen' : 'Herunterladen'" @click.stop="oeffnen(a)">
        📎 {{ a.dateiname }} <span class="muted">({{ groesse(a.groesse) }})</span><span v-if="fehler.has(a.id)" class="muted"> – nicht verfügbar</span>
      </button>
      <span v-if="a.mimeTyp && (a.ausgeblendet || moderator)" class="small mod">
        <span v-if="a.ausgeblendet" class="tag bad" :title="AUSBLEND_GRUENDE[a.grund ?? ''] ?? ''">ausgeblendet</span>
        <template v-if="moderator">
          <button v-if="a.ausgeblendet" type="button" class="link" @click.stop="ausblenden(a, null)">einblenden</button>
          <template v-else-if="grundWahl.has(a.id)">
            <select :value="grundWahl.get(a.id)" aria-label="Grund" @change="ausblenden(a, ($event.target as HTMLSelectElement).value as AusblendGrund)">
              <option value="" disabled>Grund …</option>
              <option v-for="(t, k) in AUSBLEND_GRUENDE" :key="k" :value="k">{{ t }}</option>
            </select>
            <button type="button" class="link" @click.stop="grundWahl.delete(a.id)">abbrechen</button>
          </template>
          <button v-else type="button" class="link" title="Anhang ausblenden (Verstoß gegen die Nutzungsbedingungen)" @click.stop="grundWahl.set(a.id, '')">ausblenden</button>
        </template>
      </span>
    </template>
    <FotoAnsicht v-if="gross && fotos.get(gross.id)" :url="fotos.get(gross.id)!" :alt="gross.dateiname" @schliessen="gross = null">
      <span class="small">{{ gross.dateiname }}</span>
    </FotoAnsicht>
  </div>
</template>

<style scoped>
.anhaenge { display: flex; flex-wrap: wrap; gap: .4rem; margin-top: .3rem; align-items: flex-start; }
.foto { padding: 0; border: 1px solid var(--line); border-radius: 6px; background: transparent; cursor: zoom-in; line-height: 0; }
.foto img { max-width: 220px; max-height: 180px; border-radius: 6px; object-fit: cover; }
.datei { text-align: left; overflow-wrap: anywhere; }
.mod { display: inline-flex; gap: .3rem; align-items: center; }
.mod select { width: auto; font-size: .8rem; padding: .1rem .2rem; }
.ausgeblendet { font-style: italic; }
</style>
