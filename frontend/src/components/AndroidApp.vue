<script setup lang="ts">
import { ref, watch } from 'vue';

/**
 * „Android-App“: Download der APK (vom eigenen Server, ohne Play Store) mit QR-Code für den Wechsel vom PC aufs Handy.
 * In der App selbst ausgeblendet. Auf Android-Geräten aufgeklappt, sonst zu.
 */
const inApp = !!(window as { Capacitor?: { isNativePlatform?: () => boolean } }).Capacitor?.isNativePlatform?.();
const android = /android/i.test(navigator.userAgent);
const offen = ref(android);
const link = new URL(`${import.meta.env.BASE_URL}api/app/verein.apk`, window.location.origin).href;
const svg = ref('');

watch(offen, async (o) => {
  if (!o || svg.value || android) return;
  try {
    const qr = await import('qrcode');
    svg.value = await qr.toString(link, { type: 'svg', margin: 1, errorCorrectionLevel: 'M', color: { dark: '#012a3f', light: '#ffffff' } });
  } catch {
    // ohne QR-Code bleibt der Link
  }
}, { immediate: true });
</script>

<template>
  <details v-if="!inApp" class="card android-app" :open="offen" @toggle="offen = ($event.target as HTMLDetailsElement).open">
    <summary><strong>Android-App</strong></summary>
    <div class="inhalt">
      <!-- eslint-disable-next-line vue/no-v-html -- SVG aus der QR-Bibliothek, enthält nur Pfade -->
      <div v-if="svg" class="qr" role="img" :aria-label="`QR-Code: ${link}`" v-html="svg"></div>
      <div class="small">
        <p style="margin-top: 0">Die Vereinsverwaltung als App für Android-Handys: mit eigenem Symbol, Standort für Karte und
          Logbuch und Fotos mit Ortsangabe. Inhalt und Anmeldung sind dieselben wie hier.</p>
        <p v-if="!android" style="margin: .4rem 0">Mit der Handy-Kamera scannen oder den Link auf dem Handy öffnen.</p>
        <p style="margin: .4rem 0"><a class="btn small" :href="link" download="verein.apk">App herunterladen (APK)</a></p>
        <p class="muted" style="margin-bottom: 0">Nach dem Herunterladen die Datei öffnen und „Installation aus dieser
          Quelle“ erlauben (einmalig). Mehr unter Hilfe → „App auf dem Handy“. Für iPhone gibt es noch keine App – dort im
          Browser „Zum Home-Bildschirm“ wählen.</p>
      </div>
    </div>
  </details>
</template>

<style scoped>
.android-app { margin-bottom: 1rem; }
.android-app summary { cursor: pointer; }
.inhalt { display: flex; gap: 1rem; align-items: flex-start; margin-top: .6rem; flex-wrap: wrap; }
.inhalt .small { flex: 1; min-width: 14rem; }
.qr { width: 9rem; height: 9rem; flex: none; }
.qr :deep(svg) { width: 100%; height: 100%; }
</style>
