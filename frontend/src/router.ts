import { createRouter, createWebHistory } from 'vue-router';
import { useAuthStore } from '@/stores/auth';

declare module 'vue-router' {
  interface RouteMeta {
    oeffentlich?: boolean;
    modul?: string;
    recht?: string;
  }
}

export const router = createRouter({
  history: createWebHistory(),
  routes: [
    { path: '/', name: 'start', component: () => import('@/views/StartView.vue') },
    { path: '/anmelden', name: 'login', component: () => import('@/views/LoginView.vue'), meta: { oeffentlich: true } },
    { path: '/termine', name: 'kalender', component: () => import('@/views/KalenderView.vue'), meta: { modul: 'events' } },
    { path: '/termine/neu', name: 'termin-neu', component: () => import('@/views/TerminFormView.vue'), meta: { modul: 'events', recht: 'events.bearbeiten' } },
    { path: '/termine/:id', name: 'termin', component: () => import('@/views/TerminView.vue'), meta: { modul: 'events' }, props: true },
    { path: '/termine/:id/bearbeiten', name: 'termin-bearbeiten', component: () => import('@/views/TerminFormView.vue'), meta: { modul: 'events', recht: 'events.bearbeiten' }, props: true },
    { path: '/mitglieder', name: 'mitglieder', component: () => import('@/views/MitgliederView.vue'), meta: { recht: 'mitglieder.lesen' } },
    { path: '/mitglieder/neu', name: 'mitglied-neu', component: () => import('@/views/MitgliedView.vue'), meta: { recht: 'mitglieder.bearbeiten' } },
    { path: '/mitglieder/:id', name: 'mitglied', component: () => import('@/views/MitgliedView.vue'), props: true },
    { path: '/profil', name: 'profil', component: () => import('@/views/MitgliedView.vue'), props: { ich: true } },
    { path: '/chat/:kanalId?', name: 'chat', component: () => import('@/views/ChatView.vue'), meta: { modul: 'chat' }, props: true },
    { path: '/verwaltung/module', name: 'module', component: () => import('@/views/ModuleView.vue'), meta: { recht: 'system.module' } },
    { path: '/:rest(.*)*', redirect: '/' },
  ],
});

router.beforeEach(async (to) => {
  const auth = useAuthStore();
  if (to.meta.oeffentlich) return true;
  if (!auth.isLoggedIn) return { name: 'login', query: { weiter: to.fullPath } };
  if (auth.module.length === 0) await auth.ladeModule().catch(() => {});
  if (to.meta.modul && !auth.modulAktiv(to.meta.modul)) return { name: 'start' };
  if (to.meta.recht && !auth.hat(to.meta.recht)) return { name: 'start' };
  return true;
});
