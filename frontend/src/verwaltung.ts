import { computed } from 'vue';
import { useAuthStore } from '@/stores/auth';

export interface VerwaltungsEintrag {
  pfad: string;
  titel: string;
  text: string;
}

/** Einträge unter „Verwaltung“ – je nach Rechten und aktiven Modulen, nicht fest verdrahtet. */
export function useVerwaltung() {
  const auth = useAuthStore();
  return computed<VerwaltungsEintrag[]>(() => {
    const e: VerwaltungsEintrag[] = [];
    if (auth.hat('mitglieder.lesen')) {
      e.push({ pfad: '/verwaltung/gruppen', titel: 'Gruppen', text: 'Gruppen anlegen, umbenennen, Mitglieder zuordnen. Jede Gruppe hat ihren Chat-Kanal.' });
    }
    if (auth.hat('mitglieder.lesen') && auth.modulAktiv('beitraege')) {
      e.push({ pfad: '/verwaltung/beitragsgruppen', titel: 'Beitragsgruppen', text: 'Jahresbeitrag und Arbeitsstunden je Gruppe, neue Gruppen anlegen, inaktiv setzen, zugeordnete Mitglieder.' });
    }
    if (auth.hat('beitraege.lesen') && auth.modulAktiv('beitraege')) {
      e.push({ pfad: '/verwaltung/bankverbindung', titel: 'Bankverbindung & SEPA', text: 'Vereinskonto (IBAN, BIC, Bank), Gläubiger-ID, Vorlauf der Lastschrift und Rücklastschriftgebühr – für Rechnungen, Mahnungen und die SEPA-Datei.' });
      e.push({ pfad: '/verwaltung/mahnwesen', titel: 'Mahnwesen', text: 'Karenz, Abstand zwischen den Stufen, Zahlungsfrist, Mahngebühren und Anschreiben der Zahlungserinnerung und Mahnungen.' });
    }
    if (auth.hat('kassenbuch.bearbeiten') && auth.modulAktiv('kassenbuch')) {
      e.push({ pfad: '/verwaltung/kassenbuch', titel: 'Kassenbuch-Kategorien', text: 'Kategorien für Einnahmen und Ausgaben der Barkasse anlegen, umbenennen, sortieren und deaktivieren.' });
    }
    if (auth.hat('system.benutzer')) {
      e.push({ pfad: '/verwaltung/benutzer', titel: 'Benutzer', text: 'Anmeldekonten anlegen, Mitglied zuordnen, Berechtigungsgruppen zuweisen, sperren, Kennwort neu vergeben.' });
      e.push({ pfad: '/verwaltung/berechtigungsgruppen', titel: 'Berechtigungsgruppen', text: 'Gruppen wie Vorstand oder Hafenwart anlegen, umbenennen und löschen; festlegen, welche Rechte jede Gruppe hat.' });
    }
    if (auth.hat('versicherung.pruefen') && auth.modulAktiv('boote')) {
      e.push({ pfad: '/boote/haftpflicht', titel: 'Haftpflicht', text: 'Haftpflicht-Nachweise der Lieger prüfen, auswerten und an fehlende per Chat oder Mail erinnern.' });
    }
    if (auth.hat('chat.moderieren')) {
      e.push({ pfad: '/kommentare', titel: 'Kommentare', text: 'Alle [K]-Kommentare zu den Menüpunkten, neueste zuerst; beantworten und moderieren.' });
    }
    if (auth.hat('system.benutzer')) {
      e.push({ pfad: '/verwaltung/speicher', titel: 'Speicherplatz', text: 'Belegter Platz je Benutzer (Chat- und Logbuch-Anhänge, Fotos), Standard-Kontingent und Ausnahmen je Benutzer.' });
    }
    if (auth.hat('chat.verwalten')) {
      e.push({ pfad: '/verwaltung/chat', titel: 'Chat', text: 'Kanäle und Moderatoren, ausgeblendete Beiträge prüfen und endgültig entfernen, Kanäle inaktiv setzen oder löschen.' });
    }
    if (auth.hat('system.module')) {
      e.push({ pfad: '/verwaltung/module', titel: 'Module', text: 'Funktionen des Vereins an- und abschalten.' });
    }
    if (auth.hat('system.protokoll')) {
      e.push({ pfad: '/verwaltung/protokoll', titel: 'Protokoll', text: 'Wer hat wann was geändert, Anmeldungen und Fehlversuche, Aufbewahrungsfristen.' });
    }
    if (auth.hat('system.benutzer') || auth.hat('system.protokoll')) {
      e.push({ pfad: '/verwaltung/sicherheit', titel: 'Sicherheit', text: 'Gesperrte Konten und IP-Adressen ansehen und aufheben, Anmeldeschutz einstellen (Schwellen, Sperrdauer, Ausnahme-IPs).' });
    }
    if (auth.hat('system.module')) {
      e.push({ pfad: '/verwaltung/rechtliches', titel: 'Rechtliches', text: 'Öffentliche Seiten Impressum, Datenschutzerklärung und Nutzungsbedingungen pflegen (mit Mustertexten und Vorschau).' });
    }
    if (auth.hat('system.module')) {
      e.push({ pfad: '/verwaltung/training', titel: 'Trainingsplattform', text: 'Absprung zur Trainingsplattform ohne zweite Anmeldung: Adresse und gemeinsames Geheimnis.' });
    }
    if (auth.hat('system.ki')) {
      e.push({ pfad: '/verwaltung/ki', titel: 'KI-Assistent', text: 'KI-Anbieter (Mistral, OpenAI, Anthropic), API-Schlüssel, Modell, an/aus und Tageslimit je Benutzer; Verbindung testen.' });
    }
    if (auth.hat('system.mail')) {
      e.push({ pfad: '/verwaltung/postausgang', titel: 'Postausgang', text: 'Versendete und wartende Mails und Signal-Nachrichten (Rechnungen, Chat-Benachrichtigungen), Fehler, erneut senden.' });
      e.push({ pfad: '/verwaltung/mail', titel: 'Mail-Versand', text: 'SMTP-Server, Absender und Zugangsdaten für den Mailversand, Verbindung testen, Testmail an mich.' });
      e.push({ pfad: '/verwaltung/signal', titel: 'Signal-Versand', text: 'Chat-Benachrichtigungen per Signal: Signal-Dienst, Absendernummer des Vereins registrieren, Verbindung prüfen, Testnachricht.' });
    }
    return e;
  });
}
