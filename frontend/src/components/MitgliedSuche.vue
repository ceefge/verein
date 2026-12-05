<script setup lang="ts">
import { ref, watch } from 'vue';
import { api } from '@/api/client';
import type { MitgliedListe } from '@/api/types';

/** Suchfeld mit Trefferliste (Name oder Mitgliedsnummer); meldet die Auswahl per „waehlen“. */
const props = defineProps<{ platzhalter?: string; ausschliessen?: string[] }>();
const emit = defineEmits<{ waehlen: [m: MitgliedListe] }>();

const suche = ref('');
const treffer = ref<MitgliedListe[]>([]);
const offen = ref(false);
let timer: ReturnType<typeof setTimeout> | undefined;

watch(suche, (s) => {
  clearTimeout(timer);
  if (s.trim().length < 2) {
    treffer.value = [];
    return;
  }
  timer = setTimeout(async () => {
    const seite = await api.mitglieder({ suche: s, groesse: 10, status: 'alle' }).catch(() => null);
    treffer.value = (seite?.eintraege ?? []).filter((m) => !props.ausschliessen?.includes(m.id));
    offen.value = true;
  }, 200);
});

function waehlen(m: MitgliedListe) {
  emit('waehlen', m);
  suche.value = '';
  treffer.value = [];
  offen.value = false;
}
</script>

<template>
  <div class="suche">
    <input v-model="suche" :placeholder="platzhalter ?? 'Mitglied suchen (Name oder Nummer)'" @focus="offen = true"
      @keydown.esc="offen = false" @keydown.enter.prevent="treffer[0] && waehlen(treffer[0])" />
    <ul v-if="offen && treffer.length" class="suche-liste">
      <li v-for="m in treffer" :key="m.id" @mousedown.prevent="waehlen(m)">
        <strong>{{ m.nachname }}</strong>, {{ m.vorname }} <span class="muted small">Nr. {{ m.mitgliedsnummer }} · {{ m.ort }}</span>
        <span v-if="m.austritt" class="tag bad">ausgetreten</span>
      </li>
    </ul>
  </div>
</template>
