<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import { api } from '@/api/client';
import type { BenutzerZeile, RolleInfo, RolleZuordnung } from '@/api/types';
import { fmtRelativ } from '@/format';
import { useAuthStore } from '@/stores/auth';
import ZugangWeitergeben from '@/components/ZugangWeitergeben.vue';

/**
 * Benutzerkonto direkt am Mitglied: „ist Benutzer“ anhaken, Berechtigungsgruppen wählen, sperren, Kennwort neu.
 * Nutzt dieselbe Schnittstelle wie Verwaltung → Benutzer.
 */
const props = defineProps<{ mitgliedId: string; name: string; email: string }>();
const emit = defineEmits<{ geaendert: [] }>();
const auth = useAuthStore();
const konto = ref<BenutzerZeile | null>(null);
const rollen = ref<RolleInfo[]>([]);
const aktiv = ref(false);
const auswahl = ref<RolleZuordnung[]>([]);
const gesperrt = ref(false);
const email = ref('');
const fehler = ref('');
const meldung = ref('');
const kennwort = ref<{ id: string; email: string; kennwort: string; vereinsname: string; zurueckgesetzt: boolean } | null>(null);
const laeuft = ref(false);
const selbst = computed(() => !!konto.value && konto.value.id === auth.konto?.id);
const geaendert = computed(() => {
  if (!konto.value) return aktiv.value;
  const a = [...auswahl.value].map((r) => `${r.rolleId}|${r.gueltigBis ?? ''}`).sort().join();
  const b = konto.value.rollen.map((r) => `${r.rolleId}|${r.gueltigBis ?? ''}`).sort().join();
  return a !== b || gesperrt.value !== konto.value.gesperrt || email.value !== konto.value.email;
});

async function laden() {
  fehler.value = '';
  try {
    const [liste, r] = await Promise.all([api.benutzer(), api.benutzerRollen()]);
    rollen.value = r;
    konto.value = liste.find((b) => b.mitglied?.id === props.mitgliedId) ?? null;
    aktiv.value = !!konto.value;
    auswahl.value = konto.value ? konto.value.rollen.map((x) => ({ ...x })) : [];
    if (!konto.value) {
      const standard = r.find((x) => x.name === 'Mitglied');
      if (standard) auswahl.value = [{ rolleId: standard.id, gueltigBis: null }];
    }
    gesperrt.value = konto.value?.gesperrt ?? false;
    email.value = konto.value?.email ?? props.email;
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}
watch(() => props.mitgliedId, laden, { immediate: true });

const hat = (id: string) => auswahl.value.some((r) => r.rolleId === id);
function umschalten(id: string) {
  auswahl.value = hat(id) ? auswahl.value.filter((r) => r.rolleId !== id) : [...auswahl.value, { rolleId: id, gueltigBis: null }];
}

async function speichern() {
  laeuft.value = true;
  fehler.value = '';
  meldung.value = '';
  kennwort.value = null;
  const daten = { email: email.value, name: konto.value?.name ?? props.name, mitgliedId: props.mitgliedId, gesperrt: gesperrt.value,
    rollen: auswahl.value.map((r) => ({ rolleId: r.rolleId, gueltigBis: r.gueltigBis || null })) };
  try {
    if (konto.value) {
      await api.benutzerAendern(konto.value.id, daten);
      meldung.value = 'Benutzerkonto gespeichert.';
    } else {
      const r = await api.benutzerAnlegen(daten);
      kennwort.value = { id: r.id, email: email.value.trim().toLowerCase(), kennwort: r.kennwort, vereinsname: r.vereinsname, zurueckgesetzt: false };
      meldung.value = `${props.name} ist jetzt Benutzer.`;
    }
    await laden();
    emit('geaendert');
  } catch (e) {
    fehler.value = (e as Error).message;
  } finally {
    laeuft.value = false;
  }
}

async function neuesKennwort() {
  if (!konto.value || !window.confirm(`Neues Kennwort für ${props.name} erzeugen? Das alte gilt dann nicht mehr.`)) return;
  try {
    const r = await api.benutzerKennwort(konto.value.id);
    kennwort.value = { id: r.id, email: konto.value.email, kennwort: r.kennwort, vereinsname: r.vereinsname, zurueckgesetzt: true };
    meldung.value = 'Neues Kennwort erzeugt.';
  } catch (e) {
    fehler.value = (e as Error).message;
  }
}
</script>

<template>
  <div class="card" style="margin-top: 1rem">
    <div class="row" style="justify-content: space-between">
      <h3 style="margin: 0">Benutzerkonto</h3>
      <span v-if="konto" class="tag" :class="konto.gesperrt ? 'bad' : 'ok'">{{ konto.gesperrt ? 'gesperrt' : 'aktiv' }}</span>
    </div>
    <div v-if="fehler" class="alert error">{{ fehler }}</div>
    <div v-if="meldung && !kennwort" class="alert ok">{{ meldung }}</div>
    <ZugangWeitergeben v-if="kennwort" :key="kennwort.kennwort" :konto-id="kennwort.id" :name="konto?.name ?? name" :email="kennwort.email"
      :kennwort="kennwort.kennwort" :vereinsname="kennwort.vereinsname" :zurueckgesetzt="kennwort.zurueckgesetzt" />
    <label class="check" style="margin: .5rem 0">
      <input v-model="aktiv" type="checkbox" :disabled="!!konto" /> <strong>ist Benutzer</strong> (kann sich anmelden)
    </label>
    <p v-if="konto" class="small muted" style="margin-top: 0">Angemeldet als {{ konto.email }} · zuletzt aktiv {{ konto.zuletztAktiv ? fmtRelativ(konto.zuletztAktiv) : 'nie' }}.
      Zum Entfernen sperren oder unter <RouterLink to="/verwaltung/benutzer">Verwaltung → Benutzer</RouterLink>.</p>
    <template v-if="aktiv">
      <div class="field" style="max-width: 24rem"><label for="mbe">E-Mail (Anmeldung)</label><input id="mbe" v-model="email" type="email" required /></div>
      <label class="small muted">Berechtigungsgruppen</label>
      <div class="rollen-wahl">
        <label v-for="r in rollen" :key="r.id" class="check" :title="r.rechte.join(', ') || 'Grundrechte'">
          <input type="checkbox" :checked="hat(r.id)" @change="umschalten(r.id)" /> {{ r.name }}
          <input v-if="hat(r.id)" v-model="auswahl.find((x) => x.rolleId === r.id)!.gueltigBis" type="date" class="bis" :aria-label="`${r.name} gültig bis`" title="gültig bis (optional)" />
        </label>
      </div>
      <label v-if="konto" class="check" style="margin-top: .5rem"><input v-model="gesperrt" type="checkbox" :disabled="selbst" /> gesperrt</label>
      <div class="row" style="margin-top: .75rem">
        <button type="button" class="btn small" :disabled="laeuft || !geaendert || !email" @click="speichern">{{ konto ? 'Speichern' : 'Benutzer anlegen & Kennwort erzeugen' }}</button>
        <span class="spacer"></span>
        <button v-if="konto" type="button" class="btn secondary small" @click="neuesKennwort">Neues Kennwort</button>
      </div>
    </template>
  </div>
</template>

<style scoped>
.rollen-wahl { display: flex; flex-wrap: wrap; gap: .4rem 1.2rem; margin-top: .3rem; }
.rollen-wahl .bis { width: auto; padding: .1rem .3rem; font-size: .8rem; margin-left: .3rem; }
</style>
