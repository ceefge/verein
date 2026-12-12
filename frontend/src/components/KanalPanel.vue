<script setup lang="ts">
import { onMounted, ref, watch } from 'vue';
import { api } from '@/api/client';
import type { KanalInfo, Person } from '@/api/types';
import { useAuthStore } from '@/stores/auth';
import { fmtDatum } from '@/format';

/**
 * Mitglieder und Moderation eines Kanals. Moderatoren (🛡) benennen weitere Moderatoren; in eigenen Kanälen pflegen sie die
 * Mitglieder und den Namen. Moderator und Administration setzen den Kanal inaktiv; nur die Administration löscht ihn.
 */
const props = defineProps<{ kanalId: string }>();
const emit = defineEmits<{ geaendert: []; verlassen: [] }>();
const auth = useAuthStore();

const info = ref<KanalInfo | null>(null);
const fehler = ref('');
const laeuft = ref(false);
const suche = ref('');
const treffer = ref<Person[]>([]);
const neuerName = ref('');

async function laden() {
  try {
    info.value = await api.kanalInfo(props.kanalId);
    neuerName.value = info.value.name;
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}
onMounted(laden);
watch(() => props.kanalId, laden);

async function tun(f: () => Promise<unknown>, danach: 'laden' | 'verlassen' = 'laden') {
  fehler.value = '';
  laeuft.value = true;
  try {
    await f();
    if (danach === 'verlassen') emit('verlassen');
    else {
      await laden();
      emit('geaendert');
    }
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

let timer: ReturnType<typeof setTimeout> | undefined;
watch(suche, (s) => {
  clearTimeout(timer);
  timer = setTimeout(async () => {
    const ids = new Set(info.value?.mitglieder.map((m) => m.kontoId));
    treffer.value = s.trim() ? (await api.personen(s).catch(() => [])).filter((p) => !ids.has(p.kontoId)) : [];
  }, 200);
});

const ich = () => auth.konto?.id;
const verlassen = () => window.confirm('Kanal verlassen? Bist du das letzte Mitglied, wird der Kanal mit allen Nachrichten gelöscht.')
  && tun(() => api.kanalMitgliedEntfernen(props.kanalId, ich()!), 'verlassen');
const loeschen = () => window.confirm(`Kanal „${info.value?.name}“ mit allen Nachrichten und Anhängen endgültig löschen? Das lässt sich nicht rückgängig machen.`)
  && tun(() => api.kanalLoeschen(props.kanalId), 'verlassen');
</script>

<template>
  <section v-if="info" class="kanal-panel small">
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div class="row" style="flex-wrap: wrap; gap: .4rem">
      <strong>Mitglieder ({{ info.mitglieder.length }})</strong>
      <span v-if="info.inaktiv" class="tag bad">inaktiv</span>
      <span v-if="info.moderator" class="tag ok" title="Du moderierst diesen Kanal">🛡 du moderierst</span>
    </div>
    <p v-if="info.inaktivAb" class="alert warn" style="margin: .3rem 0">⏳ Seit Langem keine Beiträge: Der Kanal wird am
      <strong>{{ fmtDatum(info.inaktivAb) }}</strong> automatisch inaktiv, wenn bis dahin niemand schreibt.</p>
    <ul class="leute">
      <li v-for="m in info.mitglieder" :key="m.kontoId">
        <span>{{ m.name }}<span v-if="m.moderator" title="Moderator"> 🛡</span><span v-if="m.kontoId === ich()" class="muted"> (du)</span></span>
        <template v-if="info.moderator && info.art !== 'Direkt'">
          <button v-if="!m.moderator" type="button" class="link" :disabled="laeuft" @click="tun(() => api.kanalModerator(kanalId, m.kontoId, true))">zum Moderator</button>
          <button v-else type="button" class="link" :disabled="laeuft" @click="tun(() => api.kanalModerator(kanalId, m.kontoId, false))">Moderator entziehen</button>
          <button v-if="info.mitgliederPflegen && m.kontoId !== ich()" type="button" class="link" :disabled="laeuft"
            @click="tun(() => api.kanalMitgliedEntfernen(kanalId, m.kontoId))">entfernen</button>
        </template>
      </li>
    </ul>
    <p v-if="info.art !== 'Eigener' && info.art !== 'Direkt'" class="muted" style="margin: .2rem 0">
      Mitglieder ergeben sich aus {{ info.art === 'Gruppe' ? 'der Gruppe' : info.art === 'Event' ? 'den Anmeldungen zum Termin' : 'dem Verein' }}.
      Moderieren: eingetragene Moderatoren und wer „Chat moderieren“ hat.
    </p>
    <template v-if="info.mitgliederPflegen">
      <div class="field" style="margin: .4rem 0">
        <input v-model="suche" placeholder="Mitglied hinzufügen – Name suchen …" aria-label="Mitglied hinzufügen" />
        <ul v-if="treffer.length" class="leute">
          <li v-for="p in treffer" :key="p.kontoId">
            <button type="button" class="link" :disabled="laeuft" @click="tun(() => api.kanalMitgliedHinzu(kanalId, p.kontoId)); suche = ''">+ {{ p.name }}</button>
          </li>
        </ul>
      </div>
      <form class="row" style="gap: .3rem" @submit.prevent="tun(() => api.kanalUmbenennen(kanalId, neuerName))">
        <input v-model="neuerName" maxlength="80" aria-label="Kanalname" style="flex: 1" />
        <button class="btn small secondary" type="submit" :disabled="laeuft || !neuerName.trim() || neuerName === info.name">Umbenennen</button>
      </form>
    </template>
    <div class="row aktionen">
      <button v-if="info.art === 'Eigener'" type="button" class="btn small secondary" :disabled="laeuft" @click="verlassen">Kanal verlassen</button>
      <button v-if="(info.moderator || info.admin) && info.art !== 'Verein' && info.art !== 'System'" type="button" class="btn small secondary"
        :disabled="laeuft" @click="tun(() => api.kanalInaktiv(kanalId, !info!.inaktiv))">
        {{ info.inaktiv ? 'Wieder aktivieren' : 'Inaktiv setzen' }}</button>
      <button v-if="info.admin && info.art !== 'Verein' && info.art !== 'System'" type="button" class="btn small danger" :disabled="laeuft"
        @click="loeschen">Kanal löschen</button>
    </div>
  </section>
</template>

<style scoped>
.kanal-panel { border: 1px solid var(--line); border-radius: 8px; padding: .5rem .7rem; margin: .3rem 0 .5rem; }
.leute { list-style: none; padding: 0; margin: .3rem 0; display: flex; flex-direction: column; gap: .15rem; }
.leute li { display: flex; gap: .6rem; align-items: baseline; flex-wrap: wrap; }
.aktionen { gap: .4rem; flex-wrap: wrap; margin-top: .4rem; }
</style>
