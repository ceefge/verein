<script setup lang="ts">
import { computed, onMounted, ref } from 'vue';
import { api } from '@/api/client';
import { markdownZuHtml } from '@/markdown';
import { fmtDatum } from '@/format';
import { useAuthStore } from '@/stores/auth';

/**
 * Beim ersten Anmelden und nach einer wesentlichen Änderung: Datenschutzerklärung zur Kenntnis nehmen (Information nach
 * Art. 13 DSGVO, keine Einwilligung). Freiwilliges – das Portrait in Mitgliederliste und Chat – ist eine echte Wahl.
 */
const auth = useAuthStore();
const text = ref('');
const gelesenAm = ref<string | null>(null);
const portrait = ref<boolean | null>(null);
const portraitVorher = ref<boolean | null>(null);
const fehler = ref('');
const laeuft = ref(false);

const html = computed(() => markdownZuHtml(text.value));

onMounted(async () => {
  try {
    const [t, e] = await Promise.all([api.rechtstext('datenschutz'), api.einstellungen()]);
    text.value = t.text;
    gelesenAm.value = e.datenschutzGelesenAm ?? null;
    const m = auth.konto?.mitgliedId;
    if (m) {
      portrait.value = portraitVorher.value = (await api.bilder('Mitglied', m)).zeigen ?? true;
    }
  } catch (e) {
    fehler.value = (e as Error).message;
  }
});

async function bestaetigen() {
  laeuft.value = true;
  fehler.value = '';
  try {
    const m = auth.konto?.mitgliedId;
    if (m && portrait.value !== null && portrait.value !== portraitVorher.value) await api.portraitZeigen(m, portrait.value);
    await api.datenschutzGelesen();
    await auth.ladeModule();
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}
</script>

<template>
  <Teleport to="body">
    <div class="dlg-hinten">
      <div class="card dlg" role="dialog" aria-modal="true" aria-labelledby="ds-titel">
        <h2 id="ds-titel" style="margin-top: 0">{{ gelesenAm ? 'Die Datenschutzerklärung wurde geändert' : 'Datenschutz' }}</h2>
        <p>
          Der Verein verarbeitet deine Daten, um die Mitgliedschaft durchzuführen – Mitgliederverwaltung, Beiträge, Hafen, Boote, Termine und Chat.
          Dafür ist <strong>keine Einwilligung</strong> nötig. Wir bitten dich nur, die Datenschutzerklärung zur Kenntnis zu nehmen.
          <template v-if="gelesenAm">Zuletzt hast du sie am {{ fmtDatum(gelesenAm) }} bestätigt.</template>
        </p>
        <div v-if="fehler" class="alert error">{{ fehler }}</div>
        <!-- eslint-disable-next-line vue/no-v-html -- markdownZuHtml maskiert jedes HTML -->
        <article class="ds-text" v-html="html"></article>
        <p class="small"><RouterLink to="/datenschutz" target="_blank">Datenschutzerklärung in eigenem Fenster öffnen ↗</RouterLink></p>

        <template v-if="portrait !== null">
          <h3>Freiwillig</h3>
          <label class="check">
            <input v-model="portrait" type="checkbox" />
            <span><strong>Mein Portraitfoto</strong> (falls ich eines hochlade) auch anderen Mitgliedern in Mitgliederliste und Chat zeigen.
              Ohne Haken sehen es nur Vorstand und Mitgliederverwaltung.</span>
          </label>
        </template>
        <p class="small muted">Weitere Einstellungen – Logbuch, Benachrichtigungen – und das Portrait findest du jederzeit in deinem Profil.</p>

        <div class="row">
          <button type="button" class="btn" :disabled="laeuft || !text" @click="bestaetigen">Zur Kenntnis genommen</button>
        </div>
      </div>
    </div>
  </Teleport>
</template>

<style scoped>
.dlg-hinten { position: fixed; inset: 0; z-index: 1000; display: flex; align-items: center; justify-content: center; padding: 16px; background: rgba(0, 0, 0, .45); }
.dlg { width: min(720px, 100%); max-height: calc(100vh - 32px); overflow-y: auto; text-align: left; }
.ds-text { max-height: 40vh; overflow-y: auto; border: 1px solid var(--border, #ddd); border-radius: 6px; padding: .5rem 1rem; font-size: .9rem; }
.ds-text :deep(h1) { font-size: 1.2rem; }
.ds-text :deep(h2) { font-size: 1.05rem; }
</style>
