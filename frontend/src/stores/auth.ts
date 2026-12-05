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

  async function ladeModule() {
    module.value = isLoggedIn.value ? await api.module() : [];
  }

  async function login(email: string, password: string) {
    setSession(await api.login(email, password));
    await ladeModule();
  }

  async function logout() {
    const token = session.value?.refreshToken;
    setSession(null);
    module.value = [];
    if (token) await api.logout(token).catch(() => {});
  }

  return { session, konto, isLoggedIn, module, hat, modulAktiv, ladeModule, login, logout };
});
