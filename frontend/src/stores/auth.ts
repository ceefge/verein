import { defineStore } from 'pinia';
import { computed, ref } from 'vue';
import { api, getSession, setSession, subscribeSession } from '@/api/client';
import type { Modul, Session } from '@/api/types';

export const useAuthStore = defineStore('auth', () => {
  const session = ref<Session | null>(getSession());
  subscribeSession((s) => (session.value = s));

  const konto = computed(() => session.value?.konto ?? null);
  const isLoggedIn = computed(() => session.value !== null);
  const module = ref<Modul[]>([]);

  function hat(recht: string): boolean {
    return konto.value?.rechte.includes(recht) ?? false;
  }

  function modulAktiv(key: string): boolean {
    return module.value.some((m) => m.key === key && m.aktiv);
  }

  /** Module laden und Konto/Rechte auffrischen – Rechte können sich seit der Anmeldung geändert haben. */
  async function ladeModule() {
    if (!isLoggedIn.value) {
      module.value = [];
      return;
    }
    const [m, k] = await Promise.all([api.module(), api.ich().catch(() => null)]);
    module.value = m;
    if (k && session.value) setSession({ ...session.value, konto: k });
  }

  async function login(email: string, password: string) {
    setSession(await api.login(email, password));
    // Mit Startkennwort ist bis zum Festlegen eines eigenen alles außer der Anmeldung gesperrt.
    if (!konto.value?.mussKennwortAendern) await ladeModule();
  }

  /** Eigenes Kennwort festgelegt: Pflicht aufheben und Module laden. */
  async function kennwortGeaendert() {
    if (session.value) setSession({ ...session.value, konto: { ...session.value.konto, mussKennwortAendern: false } });
    await ladeModule();
  }

  async function logout() {
    const token = session.value?.refreshToken;
    setSession(null);
    module.value = [];
    if (token) await api.logout(token).catch(() => {});
  }

  return { session, konto, isLoggedIn, module, hat, modulAktiv, ladeModule, login, kennwortGeaendert, logout };
});
