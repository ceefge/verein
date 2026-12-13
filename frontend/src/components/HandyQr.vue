<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import { useRoute } from 'vue-router';
import { useAuthStore } from '@/stores/auth';
import { anmeldeUrl } from '@/zugang';

/**
 * „Auf dem Handy öffnen“: QR-Code auf die Anmeldung mit vorbelegter E-Mail und dieser Seite als Ziel. Die Bibliothek
 * wird erst beim Aufklappen geladen (eigener Baustein, das Hauptpaket wächst nicht).
 */
const auth = useAuthStore();
const route = useRoute();
const offen = ref(!window.matchMedia('(max-width: 640px)').matches);
const svg = ref('');
const fehler = ref('');
const link = computed(() => anmeldeUrl(auth.konto?.email, route.path));

watch([offen, link], async ([o, l]) => {
  if (!o) return;
  try {
    const qr = await import('qrcode');
    svg.value = await qr.toString(l, { type: 'svg', margin: 1, errorCorrectionLevel: 'M', color: { dark: '#012a3f', light: '#ffffff' } });
  } catch {
    fehler.value = 'QR-Code konnte nicht erzeugt werden.';
  }
}, { immediate: true });
</script>

<template>
  <details class="card handy-qr" :open="offen" @toggle="offen = ($event.target as HTMLDetailsElement).open">
    <summary><strong>Auf dem Handy öffnen</strong></summary>
    <div class="inhalt">
      <!-- eslint-disable-next-line vue/no-v-html -- SVG aus der QR-Bibliothek, enthält nur Pfade -->
      <div v-if="svg" class="qr" role="img" :aria-label="`QR-Code: ${link}`" v-html="svg"></div>
      <div class="small">
        <p style="margin-top: 0">Mit der Handy-Kamera scannen: Die Anmeldung öffnet sich mit deiner E-Mail-Adresse
          <template v-if="!auth.konto">(falls angemeldet) </template>vorbelegt – den Benutzernamen kannst du im Anmeldeformular ändern.</p>
        <p class="muted" style="margin-bottom: 0; word-break: break-all">{{ link }}</p>
        <p v-if="fehler" class="alert error">{{ fehler }}</p>
      </div>
    </div>
  </details>
</template>

<style scoped>
.handy-qr { margin-bottom: 1rem; }
.handy-qr summary { cursor: pointer; }
.inhalt { display: flex; gap: 1rem; align-items: flex-start; margin-top: .6rem; flex-wrap: wrap; }
.qr { width: 9rem; height: 9rem; flex: none; }
.qr :deep(svg) { width: 100%; height: 100%; }
</style>
