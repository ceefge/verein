<script setup lang="ts">
import { computed, onMounted, ref } from 'vue';
import { api } from '@/api/client';
import { inZwischenablage, zugangsText } from '@/zugang';

/**
 * Nach „Anlegen“ bzw. „Neues Kennwort“: Kennwort anzeigen und die Zugangsdaten weitergeben – per Mail (Postausgang)
 * oder als Text in die Zwischenablage (z. B. für WhatsApp). Das Kennwort gilt nur für die nächste Anmeldung.
 */
const props = defineProps<{ kontoId: string; name: string; email: string; kennwort: string; vereinsname: string; zurueckgesetzt: boolean }>();

const mailEingerichtet = ref<boolean | null>(null);
const meldung = ref('');
const fehler = ref('');
const laeuft = ref(false);
const kopiert = ref(false);
const gesendet = ref(false);

const text = computed(() => zugangsText({ name: props.name, email: props.email, kennwort: props.kennwort,
  vereinsname: props.vereinsname, zurueckgesetzt: props.zurueckgesetzt }));

onMounted(async () => {
  mailEingerichtet.value = await api.benutzerMailversand().then((r) => r.eingerichtet).catch(() => null);
});

async function kopieren() {
  fehler.value = '';
  kopiert.value = await inZwischenablage(text.value);
  if (!kopiert.value) fehler.value = 'Kopieren ging nicht – bitte den Text unten markieren und kopieren.';
  else setTimeout(() => (kopiert.value = false), 2500);
}

async function senden() {
  fehler.value = '';
  meldung.value = '';
  laeuft.value = true;
  try {
    await api.benutzerZugangSenden(props.kontoId, props.kennwort, props.zurueckgesetzt);
    gesendet.value = true;
    meldung.value = mailEingerichtet.value === false
      ? `Mail an ${props.email} liegt im Postausgang – es ist aber noch kein Mailserver eingerichtet, sie wird nicht zugestellt.`
      : `Mail an ${props.email} ist im Postausgang und geht in den nächsten Minuten raus.`;
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}
</script>

<template>
  <div class="alert ok zugang">
    <strong>{{ zurueckgesetzt ? 'Neues Kennwort' : 'Kennwort' }} für {{ name }} ({{ email }}):</strong>
    <code class="kw">{{ kennwort }}</code>
    <div class="small">Wird nur jetzt angezeigt und gilt nur für die nächste Anmeldung – danach legt {{ name.split(' ')[0] }} ein eigenes Kennwort fest.</div>
    <div class="row" style="margin-top: .5rem; gap: .5rem; flex-wrap: wrap">
      <button type="button" class="btn small" :disabled="laeuft || gesendet" @click="senden">{{ gesendet ? 'Mail eingereiht ✓' : 'Per Mail senden' }}</button>
      <button type="button" class="btn secondary small" @click="kopieren">{{ kopiert ? 'Kopiert ✓' : 'In Zwischenablage kopieren' }}</button>
    </div>
    <div v-if="mailEingerichtet === false && !gesendet" class="small muted" style="margin-top: .3rem">
      Hinweis: Es ist noch kein Mailserver eingerichtet (Verwaltung → Mail-Versand) – Mails werden derzeit nicht zugestellt.
    </div>
    <div v-if="meldung" class="small" style="margin-top: .3rem">{{ meldung }}</div>
    <div v-if="fehler" class="alert error small" style="margin: .4rem 0 0">{{ fehler }}</div>
    <details style="margin-top: .4rem">
      <summary class="small">Text ansehen (z. B. für WhatsApp)</summary>
      <pre class="small zugang-text">{{ text }}</pre>
    </details>
  </div>
</template>

<style scoped>
.kw { font-size: 1.1rem; margin: 0 .5rem; }
.zugang-text { white-space: pre-wrap; background: #fff; padding: .5rem; border-radius: 6px; margin: .3rem 0 0; user-select: all; }
</style>
