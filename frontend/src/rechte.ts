/**
 * Rechte der Vereinsverwaltung mit deutschen Bezeichnungen (Spiegel von backend/Verein.Core/Plattform/Rechte.cs).
 * Ein Test im Backend prüft, dass jedes Recht hier eine Bezeichnung und einen Bereich hat.
 */
export const RECHT_TEXT: Record<string, string> = {
  'mitglieder.lesen': 'Mitglieder lesen',
  'mitglieder.bearbeiten': 'Mitglieder bearbeiten',
  'gruppen.bearbeiten': 'Gruppen bearbeiten',
  'events.bearbeiten': 'Termine bearbeiten',
  'chat.moderieren': 'Chat moderieren',
  'chat.verwalten': 'Chat verwalten (Kanäle löschen, Beiträge entfernen)',
  'beitraege.lesen': 'Beiträge lesen',
  'beitraege.bearbeiten': 'Beiträge bearbeiten',
  'arbeitsstunden.bestaetigen': 'Arbeitsstunden bestätigen',
  'arbeitsstunden.stundenzettel': 'Stundenzettel zentral eingeben',
  'arbeitsdienst.einladen': 'Arbeitsdienste einladen',
  'hafen.lesen': 'Hafen lesen',
  'hafen.bearbeiten': 'Hafen bearbeiten',
  'boote.lesen': 'Alle Bootsdaten sehen',
  'boote.bearbeiten': 'Boote bearbeiten',
  'versicherung.pruefen': 'Haftpflicht-Nachweise prüfen, auswerten und erinnern',
  'bilder.verwalten': 'Bilder von Vereinsbooten pflegen, unpassende Bilder entfernen',
  'schluessel.lesen': 'Tore und Schlüssel sehen',
  'schluessel.bearbeiten': 'Schlüssel und Chips verwalten (ausgeben, programmieren)',
  'kassenbuch.lesen': 'Kassenbuch sehen und exportieren',
  'kassenbuch.bearbeiten': 'Im Kassenbuch buchen, stornieren, Belege anhängen und Kasse zählen',
  'system.module': 'Module verwalten (auch Rechtliches)',
  'system.mail': 'Mail- und Signal-Versand, Postausgang',
  'system.benutzer': 'Benutzer verwalten (auch Berechtigungsgruppen, Sicherheit, Speicherplatz)',
  'system.protokoll': 'Protokoll einsehen',
  'system.ki': 'KI-Assistent einrichten (Anbieter, API-Schlüssel, Tageslimit)',
  'ki.nutzen': 'KI-Assistent benutzen',
};

/** Bezeichnung eines Rechts (unbekannte Rechte unverändert). */
export const rechtText = (recht: string) => RECHT_TEXT[recht] ?? recht;

/** Rechte nach Bereichen gruppiert – für die Auswahl im Formular. */
export const RECHT_BEREICHE: { titel: string; rechte: string[] }[] = [
  { titel: 'Mitglieder', rechte: ['mitglieder.lesen', 'mitglieder.bearbeiten', 'gruppen.bearbeiten'] },
  { titel: 'Termine', rechte: ['events.bearbeiten'] },
  { titel: 'Hafen & Halle', rechte: ['hafen.lesen', 'hafen.bearbeiten'] },
  { titel: 'Boote', rechte: ['boote.lesen', 'boote.bearbeiten', 'versicherung.pruefen', 'bilder.verwalten'] },
  { titel: 'Beiträge', rechte: ['beitraege.lesen', 'beitraege.bearbeiten'] },
  { titel: 'Kassenbuch', rechte: ['kassenbuch.lesen', 'kassenbuch.bearbeiten'] },
  { titel: 'Arbeitsstunden', rechte: ['arbeitsstunden.bestaetigen', 'arbeitsstunden.stundenzettel', 'arbeitsdienst.einladen'] },
  { titel: 'Chat', rechte: ['chat.moderieren', 'chat.verwalten'] },
  { titel: 'Schlüssel', rechte: ['schluessel.lesen', 'schluessel.bearbeiten'] },
  { titel: 'System', rechte: ['system.benutzer', 'system.protokoll', 'system.module', 'system.mail'] },
  { titel: 'KI-Assistent', rechte: ['ki.nutzen', 'system.ki'] },
];
