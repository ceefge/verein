<script setup lang="ts">
import { onUnmounted, reactive, watch } from 'vue';
import { api, herunterladen } from '@/api/client';
import type { ChatAnhang } from '@/api/types';

/**
 * Anhänge einer Chatnachricht: Fotos als Vorschaubild (Klick öffnet groß), PDF zum Ansehen, alle anderen Dokumente zum
 * Herunterladen. Inhalte werden mit Anmeldung geladen und als Objekt-URL gezeigt.
 */
const props = defineProps<{ anhaenge: ChatAnhang[] }>();
const fotos = reactive(new Map<string, string>());
const fehler = reactive(new Set<string>());

const istFoto = (a: ChatAnhang) => a.mimeTyp.startsWith('image/');
const groesse = (b: number) => (b >= 1_000_000 ? `${(b / 1_000_000).toLocaleString('de-DE', { maximumFractionDigits: 1 })} MB` : `${Math.max(1, Math.round(b / 1000))} KB`);

watch(() => props.anhaenge, (liste) => {
  for (const a of liste) {
    if (istFoto(a) && !fotos.has(a.id)) {
      fotos.set(a.id, '');
      api.chatAnhang(a.id).then((b) => fotos.set(a.id, URL.createObjectURL(b))).catch(() => fehler.add(a.id));
    }
  }
}, { immediate: true });

onUnmounted(() => fotos.forEach((u) => u && URL.revokeObjectURL(u)));

async function oeffnen(a: ChatAnhang) {
  if (istFoto(a) && fotos.get(a.id)) {
    window.open(fotos.get(a.id), '_blank');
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
      <button v-if="istFoto(a) && fotos.get(a.id)" type="button" class="foto" :title="`${a.dateiname} – groß ansehen`" @click.stop="oeffnen(a)">
        <img :src="fotos.get(a.id)" :alt="a.dateiname" />
      </button>
      <button v-else type="button" class="link small datei" :title="a.mimeTyp === 'application/pdf' ? 'Ansehen' : 'Herunterladen'" @click.stop="oeffnen(a)">
        📎 {{ a.dateiname }} <span class="muted">({{ groesse(a.groesse) }})</span><span v-if="fehler.has(a.id)" class="muted"> – nicht verfügbar</span>
      </button>
    </template>
  </div>
</template>

<style scoped>
.anhaenge { display: flex; flex-wrap: wrap; gap: .4rem; margin-top: .3rem; align-items: flex-start; }
.foto { padding: 0; border: 1px solid var(--line); border-radius: 6px; background: transparent; cursor: zoom-in; line-height: 0; }
.foto img { max-width: 220px; max-height: 180px; border-radius: 6px; object-fit: cover; }
.datei { text-align: left; overflow-wrap: anywhere; }
</style>
