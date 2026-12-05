<script setup lang="ts">
import { markRaw, onMounted, onUnmounted, ref } from 'vue';
import { useRouter } from 'vue-router';
import FullCalendar from '@fullcalendar/vue3';
import dayGridPlugin from '@fullcalendar/daygrid';
import timeGridPlugin from '@fullcalendar/timegrid';
import listPlugin from '@fullcalendar/list';
import interactionPlugin from '@fullcalendar/interaction';
import luxonPlugin from '@fullcalendar/luxon3';
import deLocale from '@fullcalendar/core/locales/de';
import type { CalendarOptions, EventInput, EventSourceFuncArg } from '@fullcalendar/core';
import { api } from '@/api/client';
import { kategorieFarbe, KATEGORIE_FARBEN } from '@/format';
import { useAuthStore } from '@/stores/auth';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';

const auth = useAuthStore();
const router = useRouter();
const fehler = ref('');
const nurMeine = ref(false);
const kalender = ref<InstanceType<typeof FullCalendar> | null>(null);

// Auf dem Handy die Liste zuerst (Architektur, Abschnitt 9).
const mobil = window.matchMedia('(max-width: 640px)');

// Reaktiven Zustand nur bei echter Änderung schreiben: jedes Neurendern lässt FullCalendar sonst neu laden (Schleife).
function setzeFehler(text: string) {
  if (fehler.value !== text) fehler.value = text;
}

async function laden(arg: EventSourceFuncArg): Promise<EventInput[]> {
  try {
    const termine = await api.termine(arg.start, arg.end);
    const liste: EventInput[] = termine
      .filter((t) => !nurMeine.value || t.meinStatus)
      .map((t) => ({
        id: t.id,
        title: t.titel + (t.teilnehmerlimit ? ` (${t.angemeldet}/${t.teilnehmerlimit})` : ''),
        start: t.beginn,
        end: t.ende,
        allDay: t.ganztags,
        backgroundColor: kategorieFarbe(t.kategorie),
        borderColor: kategorieFarbe(t.kategorie),
        classNames: [t.abgesagt ? 'termin-abgesagt' : '', t.meinStatus ? 'termin-mein' : ''].filter(Boolean),
      }));
    setzeFehler('');
    return liste;
  } catch (e) {
    setzeFehler((e as Error).message);
    return [];
  }
}

const options: CalendarOptions = markRaw({
  plugins: [dayGridPlugin, timeGridPlugin, listPlugin, interactionPlugin, luxonPlugin],
  locale: deLocale,
  // Vereinszeit unabhängig von der Zeitzone des Geräts (Luxon-Plugin).
  timeZone: 'Europe/Berlin',
  initialView: mobil.matches ? 'listMonth' : 'dayGridMonth',
  headerToolbar: { left: 'prev,next today', center: 'title', right: 'dayGridMonth,timeGridWeek,listMonth' },
  buttonText: { listMonth: 'Liste' },
  height: 'auto',
  firstDay: 1,
  nowIndicator: true,
  eventTimeFormat: { hour: '2-digit', minute: '2-digit' },
  events: laden,
  eventClick: (info) => {
    info.jsEvent.preventDefault();
    void router.push(`/termine/${info.event.id}`);
  },
});

function neuLaden() {
  kalender.value?.getApi().refetchEvents();
}

const aufWechsel = (e: MediaQueryListEvent) => kalender.value?.getApi().changeView(e.matches ? 'listMonth' : 'dayGridMonth');
onMounted(() => mobil.addEventListener('change', aufWechsel));
onUnmounted(() => mobil.removeEventListener('change', aufWechsel));
</script>

<template>
  <div class="container">
    <div class="row" style="margin-bottom: .75rem">
      <h1 style="margin: 0; border: 0">Termine<SeitenKnoepfe /></h1>
      <span class="spacer"></span>
      <label class="check"><input v-model="nurMeine" type="checkbox" @change="neuLaden" /> nur meine Anmeldungen</label>
      <RouterLink v-if="auth.hat('events.bearbeiten')" to="/termine/neu" class="btn">Neuer Termin</RouterLink>
    </div>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div class="card">
      <FullCalendar ref="kalender" :options="options" />
    </div>
    <p class="small muted">
      <span v-for="(farbe, name) in KATEGORIE_FARBEN" :key="name" style="margin-right: 1rem">
        <span class="dot" :style="{ background: farbe }"></span>{{ name }}
      </span>
    </p>
  </div>
</template>
