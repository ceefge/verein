<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue';
import { api, herunterladen } from '@/api/client';
import type { ChatAusgeblendet, ChatVerwaltungKanal } from '@/api/types';
import { AUSBLEND_GRUENDE, fmtDatum, fmtZeit } from '@/format';
import SeitenKnoepfe from '@/components/SeitenKnoepfe.vue';

/**
 * Chat verwalten (Administration): alle Kanäle mit Moderatoren – inaktiv setzen oder löschen; alles, was Moderatoren
 * ausgeblendet haben – wieder einblenden oder endgültig entfernen (z. B. weil gesetzlich vorgeschrieben); Speicherplatz.
 */
const reiter = ref<'ausgeblendet' | 'kanaele'>('ausgeblendet');
const kanaele = ref<ChatVerwaltungKanal[] | null>(null);
const ausgeblendet = ref<ChatAusgeblendet[] | null>(null);
const fehler = ref('');
const laeuft = ref(false);
const filter = ref('');
const ARTEN: Record<string, string> = { Verein: 'Verein', Gruppe: 'Gruppe', Event: 'Termin', Direkt: 'Direkt', System: 'System', Eigener: 'Kanal' };

const inaktivMonate = ref<number | null>(null);
const inaktivGespeichert = ref<number | null>(null);

async function laden() {
  try {
    const [k, a, e] = await Promise.all([api.chatVerwaltungKanaele(), api.chatAusgeblendetListe(), api.chatEinstellung()]);
    kanaele.value = k;
    ausgeblendet.value = a;
    inaktivMonate.value = inaktivGespeichert.value = e.chatInaktivMonate;
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}
onMounted(laden);

const gefiltert = computed(() => {
  const f = filter.value.trim().toLowerCase();
  return (kanaele.value ?? []).filter((k) => !f || k.name.toLowerCase().includes(f) || k.moderatoren.some((m) => m.toLowerCase().includes(f)));
});

async function tun(f: () => Promise<unknown>) {
  fehler.value = '';
  laeuft.value = true;
  try {
    await f();
    await laden();
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

const loeschen = (k: ChatVerwaltungKanal) =>
  window.confirm(`Kanal „${k.name}“ mit ${k.nachrichten} Nachrichten und allen Anhängen endgültig löschen? Das lässt sich nicht rückgängig machen.`)
  && tun(() => api.kanalLoeschen(k.id));

const entfernen = (a: ChatAusgeblendet) =>
  window.confirm(a.anhangId ? `Anhang „${a.dateiname}“ endgültig löschen?` : 'Beitrag endgültig entfernen? Text und Anhänge werden gelöscht; im Kanal steht „Von der Administration entfernt“.')
  && tun(() => (a.anhangId ? api.chatAnhangEntfernen(a.anhangId) : api.nachrichtLoeschen(a.nachrichtId)));

const einblenden = (a: ChatAusgeblendet) => tun(() => (a.anhangId ? api.anhangAusblenden(a.anhangId, null) : api.nachrichtAusblenden(a.nachrichtId, null)));

const vorschau = reactive(new Map<string, string>());
async function ansehen(a: ChatAusgeblendet) {
  if (!a.anhangId) return;
  const b = await api.chatAnhang(a.anhangId);
  if (a.mimeTyp?.startsWith('image/')) vorschau.set(a.anhangId, URL.createObjectURL(b));
  else herunterladen(b, a.dateiname ?? 'Anhang');
}
const groesse = (b: number) => (b >= 1_000_000 ? `${(b / 1_000_000).toLocaleString('de-DE', { maximumFractionDigits: 1 })} MB` : `${Math.max(1, Math.round(b / 1000))} KB`);
</script>

<template>
  <div class="container">
    <h1>Chat verwalten<SeitenKnoepfe /></h1>
    <div class="row reiter" role="tablist">
      <button type="button" role="tab" :aria-selected="reiter === 'ausgeblendet'" :class="{ an: reiter === 'ausgeblendet' }" @click="reiter = 'ausgeblendet'">
        Ausgeblendet <span v-if="ausgeblendet?.length" class="badge">{{ ausgeblendet.length }}</span></button>
      <button type="button" role="tab" :aria-selected="reiter === 'kanaele'" :class="{ an: reiter === 'kanaele' }" @click="reiter = 'kanaele'">Kanäle</button>
    </div>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>

    <section v-if="reiter === 'ausgeblendet'" class="card">
      <p class="small muted" style="margin-top: 0">Was Moderatoren ausgeblendet haben. Die anderen Mitglieder sehen es nicht mehr; Absender und
        Moderatoren schon. „Endgültig entfernen“ löscht den Inhalt (z. B. wenn gesetzlich vorgeschrieben); die Maßnahme steht ohne Inhalt im Protokoll.</p>
      <p v-if="!ausgeblendet" class="muted">Lade …</p>
      <p v-else-if="!ausgeblendet.length" class="muted">Nichts ausgeblendet.</p>
      <ul v-else class="liste-aus">
        <li v-for="a in ausgeblendet" :key="(a.anhangId ?? a.nachrichtId)">
          <div class="row small" style="flex-wrap: wrap; gap: .4rem">
            <span class="tag">{{ a.anhangId ? 'Anhang' : 'Beitrag' }}</span>
            <strong>{{ a.kanal }}</strong> · {{ a.autor }} · {{ fmtDatum(a.erstellt) }} {{ fmtZeit(a.erstellt) }}
            <span class="tag bad">{{ AUSBLEND_GRUENDE[a.grund ?? ''] ?? 'ohne Grund' }}</span>
            <span class="muted">ausgeblendet von {{ a.von }}, {{ fmtDatum(a.ausgeblendet) }}</span>
          </div>
          <p v-if="!a.anhangId || a.text" class="text">{{ a.text || '(ohne Text)' }}</p>
          <p v-if="a.anhangId" class="small">📎 {{ a.dateiname }} <span class="muted">({{ groesse(a.groesse) }})</span>
            <button type="button" class="link" @click="ansehen(a)">{{ a.mimeTyp?.startsWith('image/') ? 'ansehen' : 'herunterladen' }}</button></p>
          <img v-if="a.anhangId && vorschau.get(a.anhangId)" :src="vorschau.get(a.anhangId)" alt="Ausgeblendetes Bild" class="vorschau" />
          <div class="row" style="gap: .4rem">
            <button type="button" class="btn small secondary" :disabled="laeuft" @click="einblenden(a)">Wieder einblenden</button>
            <button type="button" class="btn small danger" :disabled="laeuft" @click="entfernen(a)">Endgültig entfernen</button>
          </div>
        </li>
      </ul>
    </section>

    <section v-else-if="reiter === 'kanaele'" class="card">
      <form class="row auto-inaktiv small" @submit.prevent="tun(() => api.chatEinstellungSpeichern(inaktivMonate ?? 0))">
        <label for="ch-inaktiv">Kanäle ohne Beiträge automatisch inaktiv setzen nach</label>
        <input id="ch-inaktiv" v-model.number="inaktivMonate" type="number" min="0" max="120" style="width: 5rem" />
        <span>Monaten (0 = nie)</span>
        <button class="btn small secondary" type="submit" :disabled="laeuft || inaktivMonate === inaktivGespeichert">Speichern</button>
        <span class="muted" style="flex-basis: 100%">Gilt für eigene, Gruppen- und Terminkanäle. Die Moderatoren bekommen einen Monat vorher
          (mindestens 14 Tage) einen Hinweis im Chat-Kanal „Hinweise“; schreibt bis dahin jemand, bleibt der Kanal aktiv.</span>
      </form>
      <div class="row" style="margin-bottom: .5rem">
        <input v-model="filter" placeholder="Kanal oder Moderator suchen …" aria-label="Kanäle filtern" style="max-width: 320px" />
        <span class="spacer"></span>
        <span class="small muted">{{ gefiltert.length }} Kanäle</span>
      </div>
      <table class="tabelle small">
        <thead><tr><th>Kanal</th><th>Art</th><th>Moderatoren</th><th class="zahl">Mitglieder</th><th class="zahl">Nachrichten</th><th>Zuletzt</th><th></th></tr></thead>
        <tbody>
          <tr v-for="k in gefiltert" :key="k.id" :class="{ inaktiv: k.inaktiv }">
            <td>{{ k.name }} <span v-if="k.inaktiv" class="tag bad">inaktiv</span></td>
            <td>{{ ARTEN[k.art] }}</td>
            <td>{{ k.art === 'Direkt' ? 'beide' : k.moderatoren.join(', ') || (k.art === 'Eigener' ? '–' : 'wer „Chat moderieren“ hat') }}</td>
            <td class="zahl">{{ k.mitglieder }}</td>
            <td class="zahl">{{ k.nachrichten }}</td>
            <td>{{ k.letzteZeit ? fmtDatum(k.letzteZeit) : '–' }}</td>
            <td class="aktionen">
              <template v-if="k.art !== 'Verein' && k.art !== 'System'">
                <button type="button" class="link" :disabled="laeuft" @click="tun(() => api.kanalInaktiv(k.id, !k.inaktiv))">{{ k.inaktiv ? 'aktivieren' : 'inaktiv setzen' }}</button>
                <button type="button" class="link gefahr" :disabled="laeuft" @click="loeschen(k)">löschen</button>
              </template>
            </td>
          </tr>
        </tbody>
      </table>
      <p class="small muted">Inhalte von Kanälen sieht hier niemand ein – nur Name, Moderatoren und Umfang. Inaktive Kanäle bleiben für ihre Mitglieder lesbar.</p>
    </section>

  </div>
</template>

<style scoped>
.auto-inaktiv { gap: .4rem; flex-wrap: wrap; align-items: center; margin-bottom: .8rem; padding-bottom: .6rem; border-bottom: 1px solid var(--line); }
.auto-inaktiv label { margin: 0; }
.reiter { gap: .3rem; margin-bottom: .6rem; flex-wrap: wrap; }
.reiter button { border: 1px solid var(--line); background: transparent; border-radius: 6px; padding: .3rem .7rem; cursor: pointer; }
.reiter button.an { background: var(--brand, #012a3f); color: #fff; }
.liste-aus { list-style: none; padding: 0; margin: 0; display: flex; flex-direction: column; gap: .8rem; }
.liste-aus li { border-bottom: 1px solid var(--line); padding-bottom: .6rem; }
.text { white-space: pre-wrap; margin: .3rem 0; }
.vorschau { max-width: 260px; max-height: 200px; border-radius: 6px; display: block; margin: .3rem 0; }
.zahl { text-align: right; }
.aktionen { white-space: nowrap; display: flex; gap: .6rem; }
.gefahr { color: var(--bad); }
tr.inaktiv td { color: var(--muted, #66707a); }
</style>
