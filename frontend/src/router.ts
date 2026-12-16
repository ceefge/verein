import { createRouter, createWebHistory } from 'vue-router';
import { useAuthStore } from '@/stores/auth';

declare module 'vue-router' {
  interface RouteMeta {
    oeffentlich?: boolean;
    modul?: string;
    /** Erforderliches Recht; bei einer Liste genügt eines davon. */
    recht?: string | string[];
    /** Menüpunkt für [K] Kommentare und [?] Hilfe. */
    seite?: string;
  }
}

export const router = createRouter({
  history: createWebHistory(import.meta.env.BASE_URL),
  routes: [
    { path: '/', name: 'start', component: () => import('@/views/StartView.vue'), meta: { seite: 'start' } },
    { path: '/termin-antwort', name: 'termin-antwort', component: () => import('@/views/TerminAntwortView.vue'), meta: { oeffentlich: true } },
    { path: '/impressum', name: 'impressum', component: () => import('@/views/RechtlichesView.vue'), meta: { oeffentlich: true }, props: { art: 'impressum' } },
    { path: '/datenschutz', name: 'datenschutz', component: () => import('@/views/RechtlichesView.vue'), meta: { oeffentlich: true }, props: { art: 'datenschutz' } },
    { path: '/nutzungsbedingungen', name: 'nutzungsbedingungen', component: () => import('@/views/RechtlichesView.vue'), meta: { oeffentlich: true }, props: { art: 'nutzungsbedingungen' } },
    { path: '/anmelden', name: 'login', component: () => import('@/views/LoginView.vue'), meta: { oeffentlich: true } },
    { path: '/kennwort-neu', name: 'kennwort-neu', component: () => import('@/views/KennwortNeuView.vue'), meta: { oeffentlich: true } },
    { path: '/kennwort-festlegen', name: 'kennwort-festlegen', component: () => import('@/views/KennwortFestlegenView.vue') },
    { path: '/termine', name: 'kalender', component: () => import('@/views/KalenderView.vue'), meta: { seite: 'termine', modul: 'events' } },
    { path: '/termine/neu', name: 'termin-neu', component: () => import('@/views/TerminFormView.vue'), meta: { seite: 'termine', modul: 'events', recht: 'events.bearbeiten' } },
    { path: '/termine/:id', name: 'termin', component: () => import('@/views/TerminView.vue'), meta: { seite: 'termine', modul: 'events' }, props: true },
    { path: '/termine/:id/bearbeiten', name: 'termin-bearbeiten', component: () => import('@/views/TerminFormView.vue'), meta: { seite: 'termine', modul: 'events', recht: 'events.bearbeiten' }, props: true },
    { path: '/mitglieder', name: 'mitglieder', component: () => import('@/views/MitgliederView.vue'), meta: { seite: 'mitglieder', recht: 'mitglieder.lesen' } },
    { path: '/mitglieder/neu', name: 'mitglied-neu', component: () => import('@/views/MitgliedView.vue'), meta: { seite: 'mitglieder', recht: 'mitglieder.bearbeiten' } },
    { path: '/mitglieder/:id', name: 'mitglied', component: () => import('@/views/MitgliedView.vue'), meta: { seite: 'mitglieder' }, props: true },
    { path: '/gruppen/:id?', redirect: (to) => `/verwaltung/gruppen${to.params.id ? `/${to.params.id}` : ''}` },
    { path: '/hafen', name: 'hafen', component: () => import('@/views/HafenView.vue'), meta: { seite: 'hafen', modul: 'hafen', recht: 'hafen.lesen' } },
    { path: '/boote', name: 'boote', component: () => import('@/views/BooteView.vue'), meta: { seite: 'boote', modul: 'boote' } },
    { path: '/boote/haftpflicht', name: 'haftpflicht', component: () => import('@/views/HaftpflichtView.vue'), meta: { seite: 'boote', modul: 'boote', recht: 'versicherung.pruefen' } },
    { path: '/boote/:id', name: 'boot', component: () => import('@/views/BootView.vue'), meta: { seite: 'boote', modul: 'boote' }, props: true },
    // Alte Adressen (Links in Chat und E-Mails).
    // Die Karte war früher eine Ansicht im Tidenkalender (/tiden?ansicht=karte): solche Links führen auf den eigenen Menüpunkt.
    { path: '/tiden', name: 'tiden', component: () => import('@/views/TidenView.vue'), meta: { seite: 'tiden', modul: 'tiden' },
      beforeEnter: (to) => (to.query.ansicht === 'karte' ? { path: '/karte', query: { ...to.query, ansicht: undefined } } : true) },
    { path: '/karte', name: 'karte', component: () => import('@/views/KarteView.vue'), meta: { seite: 'karte', modul: 'tiden' } },
    { path: '/kassenbuch', name: 'kassenbuch', component: () => import('@/views/KassenbuchView.vue'), meta: { seite: 'kassenbuch', modul: 'kassenbuch', recht: 'kassenbuch.lesen' } },
    { path: '/schluessel', name: 'schluessel', component: () => import('@/views/SchluesselView.vue'), meta: { seite: 'schluessel', modul: 'schluessel', recht: 'schluessel.lesen' } },
    { path: '/schluessel/bestand/:id', name: 'schliessmittel', component: () => import('@/views/SchliessmittelView.vue'), meta: { seite: 'schluessel', modul: 'schluessel', recht: 'schluessel.lesen' }, props: true },
    { path: '/schluessel/tor/:id', name: 'tor', component: () => import('@/views/TorView.vue'), meta: { seite: 'schluessel', modul: 'schluessel', recht: 'schluessel.lesen' }, props: true },
    { path: '/hafen/boot/:id', redirect: (to) => `/boote/${String(to.params.id)}` },
    { path: '/hafen/platz/:id', name: 'platz', component: () => import('@/views/PlatzView.vue'), meta: { seite: 'hafen', modul: 'hafen', recht: 'hafen.lesen' }, props: true },
    { path: '/arbeitsstunden/dienst/:id', name: 'dienst', component: () => import('@/views/DienstView.vue'), meta: { seite: 'arbeitsstunden', modul: 'arbeitsstunden' }, props: true },
    { path: '/arbeitsstunden/zettel/:id', name: 'stundenzettel', component: () => import('@/views/StundenzettelView.vue'), meta: { seite: 'arbeitsstunden', modul: 'arbeitsstunden', recht: 'arbeitsstunden.stundenzettel' }, props: true },
    { path: '/arbeitsstunden', name: 'arbeitsstunden', component: () => import('@/views/ArbeitsstundenView.vue'), meta: { seite: 'arbeitsstunden', modul: 'arbeitsstunden' } },
    { path: '/beitraege/rechnungen', name: 'rechnungen', component: () => import('@/views/RechnungenView.vue'), meta: { seite: 'beitraege', modul: 'beitraege', recht: 'beitraege.lesen' } },
    { path: '/beitraege/lastschrift', name: 'lastschrift', component: () => import('@/views/LastschriftView.vue'), meta: { seite: 'beitraege', modul: 'beitraege', recht: 'beitraege.lesen' } },
    { path: '/beitraege/mahnungen', name: 'mahnungen', component: () => import('@/views/MahnungenView.vue'), meta: { seite: 'beitraege', modul: 'beitraege', recht: 'beitraege.lesen' } },
    { path: '/beitraege', name: 'beitraege', component: () => import('@/views/BeitraegeView.vue'), meta: { seite: 'beitraege', modul: 'beitraege', recht: 'beitraege.lesen' } },
    { path: '/profil', name: 'profil', component: () => import('@/views/MitgliedView.vue'), meta: { seite: 'profil' }, props: { ich: true } },
    { path: '/chat/:kanalId?', name: 'chat', component: () => import('@/views/ChatView.vue'), meta: { seite: 'chat', modul: 'chat' }, props: true },
    { path: '/verwaltung', name: 'verwaltung', component: () => import('@/views/VerwaltungView.vue'), meta: { seite: 'verwaltung' } },
    { path: '/verwaltung/module', name: 'module', component: () => import('@/views/ModuleView.vue'), meta: { seite: 'module', recht: 'system.module' } },
    { path: '/verwaltung/gruppen', name: 'gruppen', component: () => import('@/views/GruppenView.vue'), meta: { seite: 'gruppen', recht: 'mitglieder.lesen' } },
    { path: '/verwaltung/gruppen/:id', name: 'gruppe', component: () => import('@/views/GruppeView.vue'), meta: { seite: 'gruppen', recht: 'mitglieder.lesen' }, props: true },
    { path: '/verwaltung/beitragsgruppen', name: 'beitragsgruppen', component: () => import('@/views/BeitragsgruppenView.vue'), meta: { seite: 'beitragsgruppen', recht: 'mitglieder.lesen' } },
    { path: '/verwaltung/beitragsgruppen/:id', name: 'beitragsgruppe', component: () => import('@/views/BeitragsgruppenView.vue'), meta: { seite: 'beitragsgruppen', recht: 'mitglieder.lesen' }, props: true },
    { path: '/verwaltung/kassenbuch', name: 'kassenkategorien', component: () => import('@/views/KassenKategorienView.vue'), meta: { seite: 'kassenbuch', modul: 'kassenbuch', recht: 'kassenbuch.bearbeiten' } },
    { path: '/verwaltung/bankverbindung', name: 'bankverbindung', component: () => import('@/views/BankverbindungView.vue'), meta: { seite: 'bankverbindung', modul: 'beitraege', recht: 'beitraege.lesen' } },
    { path: '/verwaltung/mahnwesen', name: 'mahnwesen', component: () => import('@/views/MahnEinstellungenView.vue'), meta: { seite: 'mahnwesen', modul: 'beitraege', recht: 'beitraege.lesen' } },
    { path: '/verwaltung/benutzer', name: 'benutzer', component: () => import('@/views/BenutzerView.vue'), meta: { seite: 'benutzer', recht: 'system.benutzer' } },
    { path: '/verwaltung/berechtigungsgruppen', name: 'berechtigungsgruppen', component: () => import('@/views/BerechtigungsgruppenView.vue'), meta: { seite: 'berechtigungsgruppen', recht: 'system.benutzer' } },
    { path: '/verwaltung/sicherheit', name: 'sicherheit', component: () => import('@/views/SicherheitView.vue'), meta: { seite: 'sicherheit', recht: ['system.benutzer', 'system.protokoll'] } },
    { path: '/verwaltung/speicher', name: 'speicherverwaltung', component: () => import('@/views/SpeicherVerwaltungView.vue'), meta: { seite: 'speicherverwaltung', recht: 'system.benutzer' } },
    { path: '/verwaltung/chat', name: 'chatverwaltung', component: () => import('@/views/ChatVerwaltungView.vue'), meta: { seite: 'chatverwaltung', recht: 'chat.verwalten' } },
    { path: '/verwaltung/protokoll', name: 'protokoll', component: () => import('@/views/ProtokollView.vue'), meta: { seite: 'protokoll', recht: 'system.protokoll' } },
    { path: '/verwaltung/rechtliches', name: 'rechtliches', component: () => import('@/views/RechtlichesPflegeView.vue'), meta: { seite: 'rechtliches', recht: 'system.module' } },
    { path: '/verwaltung/training', name: 'trainingverwaltung', component: () => import('@/views/TrainingEinstellungenView.vue'), meta: { seite: 'training', recht: 'system.module' } },
    { path: '/verwaltung/ki', name: 'kiverwaltung', component: () => import('@/views/KiEinstellungenView.vue'), meta: { seite: 'ki', recht: 'system.ki' } },
    { path: '/verwaltung/mail', name: 'mailversand', component: () => import('@/views/MailEinstellungenView.vue'), meta: { seite: 'mailversand', recht: 'system.mail' } },
    { path: '/verwaltung/signal', name: 'signalversand', component: () => import('@/views/SignalEinstellungenView.vue'), meta: { seite: 'signalversand', recht: 'system.mail' } },
    { path: '/verwaltung/postausgang', name: 'postausgang', component: () => import('@/views/PostausgangView.vue'), meta: { seite: 'postausgang', recht: 'system.mail' } },
    { path: '/hilfe', name: 'hilfe', component: () => import('@/views/HilfeView.vue') },
    { path: '/kommentare', name: 'kommentare', component: () => import('@/views/KommentareView.vue') },
    { path: '/aenderungen', name: 'aenderungen', component: () => import('@/views/AenderungenView.vue') },
    { path: '/:rest(.*)*', redirect: '/' },
  ],
});

// Ein Seitenbaustein ließ sich nicht laden (Funkloch, oder nach einem Update gibt es die alte Datei nicht mehr):
// Zielseite komplett neu laden statt stehen zu bleiben.
router.onError((err, to) => {
  if (/dynamically imported module|Importing a module script failed|Loading chunk/i.test(String(err?.message ?? err))) {
    window.location.assign(to.fullPath ? router.resolve(to.fullPath).href : import.meta.env.BASE_URL);
  }
});

router.beforeEach(async (to) => {
  const auth = useAuthStore();
  if (to.meta.oeffentlich) return true;
  if (!auth.isLoggedIn) return { name: 'login', query: { weiter: to.fullPath } };
  // Startkennwort bzw. vom Admin zurückgesetzt: erst ein eigenes Kennwort festlegen.
  if (auth.konto?.mussKennwortAendern) {
    return to.name === 'kennwort-festlegen' ? true : { name: 'kennwort-festlegen', query: { weiter: to.fullPath } };
  }
  if (auth.module.length === 0) await auth.ladeModule().catch(() => {});
  if (to.meta.modul && !auth.modulAktiv(to.meta.modul)) return { name: 'start' };
  const recht = to.meta.recht;
  if (recht && !(Array.isArray(recht) ? recht.some((r) => auth.hat(r)) : auth.hat(recht))) return { name: 'start' };
  return true;
});
