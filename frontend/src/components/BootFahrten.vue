<script setup lang="ts">
import { computed, reactive, ref, watch } from 'vue';
import { useRouter } from 'vue-router';
import { ApiError, json } from '@/api/client';

/**
 * Fahrten eines Bootes (in der App aufgezeichnet, Einsteigen bis Aussteigen) für einen Zeitraum: Strecke, Fahrzeit, Schnitt,
 * Höchstfahrt, wer an Bord war, und die Summe. Tippen auf eine Fahrt zeigt ihre Strecke auf der Karte. Wer was sieht, sagt der Server
 * (Position im Verein: privat → Eigner, Verwalter und wer dabei war; öffentlich → alle).
 */
const props = defineProps<{ bootId: string }>();
const router = useRouter();

interface Fahrt {
  id: string; ein: string; aus: string | null; start: string; ende: string; meter: number; sekunden: number;
  schnittKn: number | null; maxKn: number | null; anBord: string[]; aufgezeichnet: string;
}
interface Antwort { von: string; bis: string; fahrten: Fahrt[]; meter: number; sekunden: number; alle: boolean }

type Vorgabe = 'woche' | 'monat' | 'saison' | 'jahr' | 'frei';
const tagIso = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;

/** Saison: 1. April bis 31. Oktober; vor April die vom Vorjahr. */
function bereich(v: Vorgabe): { von: string; bis: string } {
  const heute = new Date();
  const j = heute.getFullYear();
  switch (v) {
    case 'woche': return { von: tagIso(new Date(Date.now() - 6 * 86_400_000)), bis: tagIso(heute) };
    case 'monat': return { von: tagIso(new Date(j, heute.getMonth(), 1)), bis: tagIso(heute) };
    case 'saison': {
      const s = heute.getMonth() < 3 ? j - 1 : j;
      return { von: `${s}-04-01`, bis: `${s}-10-31` };
    }
    default: return { von: `${j}-01-01`, bis: tagIso(heute) };
  }
}

const vorgabe = ref<Vorgabe>('jahr');
const zeitraum = reactive(bereich('jahr'));
const daten = ref<Antwort | null>(null);
const fehler = ref('');
const sichtbar = ref(true);
/** Ohne volle Sicht (nur eigene Mitfahrten) erscheint der Abschnitt erst, wenn es überhaupt eine Fahrt gab. */
const jeFahrten = ref(false);

function vorgabeWaehlen(v: Vorgabe) {
  vorgabe.value = v;
  if (v !== 'frei') Object.assign(zeitraum, bereich(v));
}

async function laden() {
  if (!zeitraum.von || !zeitraum.bis) return;
  fehler.value = '';
  try {
    daten.value = await json<Antwort>('GET', `/api/boote/${props.bootId}/fahrten?von=${zeitraum.von}&bis=${zeitraum.bis}`);
    if (daten.value.fahrten.length) jeFahrten.value = true;
  } catch (e) {
    // Kein Zugriff: Abschnitt ausblenden.
    if (e instanceof ApiError && e.status === 404) sichtbar.value = false;
    else fehler.value = (e as Error).message;
  }
}
watch(() => [props.bootId, zeitraum.von, zeitraum.bis], laden, { immediate: true });

const sm = (m: number) => (m / 1852).toLocaleString('de-DE', { minimumFractionDigits: 1, maximumFractionDigits: 1 });
const knText = (k: number | null) => (k == null ? '–' : k.toLocaleString('de-DE', { minimumFractionDigits: 1, maximumFractionDigits: 1 }));
const dauer = (s: number) => `${Math.floor(s / 3600)}:${String(Math.floor(s / 60) % 60).padStart(2, '0')}`;
const tag = (iso: string) => new Date(iso).toLocaleDateString('de-DE', { weekday: 'short', day: '2-digit', month: '2-digit', year: '2-digit' });
const uhr = (iso: string) => new Date(iso).toLocaleTimeString('de-DE', { hour: '2-digit', minute: '2-digit' });
const schnitt = computed(() => (daten.value && daten.value.sekunden >= 60 ? daten.value.meter / daten.value.sekunden * 1.943844 : null));

function karte(f: Fahrt) {
  void router.push({ path: '/karte', query: { fahrt: f.id } });
}
</script>

<template>
  <section v-if="sichtbar && (!daten || daten.alle || jeFahrten)" class="card">
    <h3 style="margin: 0">Fahrten</h3>
    <div class="row zeitwahl small">
      <span class="vorgaben" role="group" aria-label="Zeitraum">
        <button v-for="[k, t] in ([['woche', '7 Tage'], ['monat', 'Monat'], ['saison', 'Saison'], ['jahr', 'Jahr']] as const)" :key="k" type="button"
          class="btn small" :class="{ secondary: vorgabe !== k }" :aria-pressed="vorgabe === k" @click="vorgabeWaehlen(k)">{{ t }}</button>
      </span>
      <label>von <input v-model="zeitraum.von" type="date" @change="vorgabe = 'frei'" /></label>
      <label>bis <input v-model="zeitraum.bis" type="date" @change="vorgabe = 'frei'" /></label>
    </div>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <template v-else-if="daten">
      <p v-if="!daten.fahrten.length" class="small muted">
        Keine aufgezeichneten Fahrten in diesem Zeitraum. Aufgezeichnet wird in der Android-App: an Bord „📡 Aufzeichnen“
        (dafür muss am Boot „Position im Verein“ auf privat oder öffentlich stehen).
      </p>
      <template v-else>
        <p class="summe">
          <strong>{{ sm(daten.meter) }} sm</strong> in {{ daten.fahrten.length }} Fahrt{{ daten.fahrten.length === 1 ? '' : 'en' }}
          · Fahrzeit {{ dauer(daten.sekunden) }} h<template v-if="schnitt != null"> · Ø {{ knText(schnitt) }} kn</template>
        </p>
        <div class="tabelle-rahmen">
          <table class="small">
            <thead>
              <tr><th>Tag</th><th>Zeit</th><th class="zahl">sm</th><th class="zahl">Fahrzeit</th><th class="zahl">Ø kn</th><th class="zahl">max kn</th><th>An Bord</th></tr>
            </thead>
            <tbody>
              <tr v-for="f in daten.fahrten" :key="f.id" class="fahrt" title="Strecke auf der Karte zeigen" @click="karte(f)">
                <td><button type="button" class="link" @click.stop="karte(f)">🗺 {{ tag(f.ein) }}</button></td>
                <td>{{ uhr(f.ein) }}–{{ f.aus ? uhr(f.aus) : 'läuft' }}</td>
                <td class="zahl"><strong>{{ sm(f.meter) }}</strong></td>
                <td class="zahl">{{ dauer(f.sekunden) }}</td>
                <td class="zahl">{{ knText(f.schnittKn) }}</td>
                <td class="zahl">{{ knText(f.maxKn) }}</td>
                <td :title="`aufgezeichnet von ${f.aufgezeichnet}`">{{ f.anBord.join(', ') }}</td>
              </tr>
            </tbody>
          </table>
        </div>
        <p class="small muted" style="margin: .3rem 0 0">Tippe auf eine Fahrt, um ihre Strecke auf der Karte zu sehen.</p>
        <p v-if="!daten.alle" class="small muted" style="margin-bottom: 0">Du siehst die Fahrten, bei denen du an Bord warst.</p>
      </template>
    </template>
    <p v-else class="small muted">Lade …</p>
  </section>
</template>

<style scoped>
.zeitwahl { flex-wrap: wrap; gap: .4rem .8rem; align-items: center; margin: .5rem 0; }
.vorgaben { display: inline-flex; gap: .3rem; flex-wrap: wrap; }
.zeitwahl input { width: auto; padding: .15rem .3rem; }
.summe { margin: .3rem 0 .5rem; }
.tabelle-rahmen { overflow-x: auto; }
table { width: 100%; border-collapse: collapse; }
th, td { padding: .25rem .4rem; text-align: left; border-bottom: 1px solid var(--line); white-space: nowrap; }
td:nth-child(7) { white-space: normal; min-width: 8rem; }
.zahl { text-align: right; }
tr.fahrt { cursor: pointer; }
tr.fahrt:hover td { background: var(--bg-soft, rgba(0, 0, 0, .04)); }
td .link { white-space: nowrap; padding: 0; }
</style>
