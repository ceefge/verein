# Vereinsverwaltung – Proof of Concept

Durchstich durch die [Architektur](docs/ARCHITEKTUR.md) mit diesen Modulen:

- **Mitglieder:** Liste mit Suche, Gruppen- und Statusfilter, serverseitigem Paging; Detail und Bearbeiten
  (Vorstand alles, Mitglied nur die eigenen Kontaktdaten); Beitragsgruppe; optimistische Sperre über `xmin`.
  **Historie** wie im CRM: Eintritt, Austritt, Änderungen, Gruppenwechsel, Forderungen, Zahlungen, bestätigte
  Arbeitsstunden und Liegeplatzvergaben werden automatisch eingetragen, Notizen und Kontakte von Hand (nur Vorstand).
- **Verwaltung** (Menü je nach Rechten): Gruppen, Module, Postausgang.
- **Gruppen** als eigene Liste: anlegen, umbenennen (Chat-Kanal zieht mit), Mitglieder zuordnen/entfernen, löschen
  (gesperrt, solange Termine die Gruppe nutzen).
- **Hafen & Halle:** Plätze je Steg bzw. Winterlagerfläche als Kachelplan zum Stichtag, Boote, Vergabe mit
  Platzprüfung (Maße, Tiefgang, trockenfallend, Überschneidung; Warnungen nur mit Begründung übergehbar),
  Platzvorschläge, Beenden, Warteliste nach Eingangsdatum. Gebühren je Meter Bootslänge für den Beitragslauf.
- **Arbeitsdienste:** Funktionsträger (Recht `arbeitsdienst.einladen`) laden ein – Kalendereintrag mit Zusage, Einladung
  im Vereins- bzw. Gruppenkanal, eigener Chat-Kanal. Wer zugesagt hat, reicht nach dem Dienst seine Stunden ein; der
  Einladende bestätigt oder weist mit Begründung zurück (Direktnachricht), dann kann neu eingereicht werden.
- **Arbeitsstunden:** Mitglieder erfassen, Vorstand/Hafenwart bestätigt oder lehnt mit Begründung ab; Jahreskonto
  (Soll aus Beitragsgruppe), Übersicht mit Fehlstunden; Ersatz für Fehlstunden fließt in den Beitragslauf des Folgejahres.
- **Beiträge:** Beitragslauf je Jahr (Beitrag + Zusatzbeträge der aktiven Module, wiederholbar), einzelne
  Forderungen, Zahlungen von Hand (Teilzahlungen), Storno mit Grund. Bank nur lesend geplant – noch keine Anbindung.
- **Rechnungen:** Entwürfe je Mitglied aus offenen Forderungen, Prüfung mit PDF-Vorschau („geprüft & weiter“),
  Massenversand in Paketen: lückenlose Nummer je Jahr erst beim Versand, Inhalt und PDF werden eingefroren; Mail mit
  PDF über den Postausgang, ohne Mailadresse Sammeldruck für die Post. Mitglieder sehen ihre Rechnungen im Profil.
- **Mail:** Postausgang mit Rate-Limit und Wiederholung (Architektur 4.4). SMTP-Server, Absender und Zugangsdaten unter
  **Verwaltung → Mail-Versand** (Recht `system.mail`): gespeicherte Werte gelten vor der Konfiguration (`App:Mail`, im Container
  `SMTP_*`), das Kennwort liegt mit ASP.NET Data Protection verschlüsselt in der DB (Schlüssel unter `/keys`) und wird nie
  angezeigt; der Versanddienst liest die Einstellungen in jeder Runde neu (kein Neustart). „Verbindung testen“ (nur
  EHLO/STARTTLS/AUTH) und „Testmail an mich“ sind ausdrückliche Admin-Aktionen. Ohne SMTP-Server landen Mails als
  .eml in `backend/Verein.Api/mail-ablage/` bzw. bleiben im Postausgang. Chat-Benachrichtigung je Profil: keine, sofort (gebündelt nach 5 Minuten)
  oder täglich zur gewählten Uhrzeit.
- **Offline:** Ein Service Worker hält App, zuletzt geladene Daten und Kartenausschnitte auf dem Gerät; ohne Netz startet die App
  mit dem gespeicherten Stand („Offline – Stand vom …“). Logbuch (auch Schäden, mit Foto/GPS) und Ein-/Aussteigen warten ohne
  Netz in einer Warteschlange (IndexedDB) und gehen beim nächsten Kontakt raus – mit dem Zeitpunkt der Eingabe, ohne Dubletten.
  Karte mit eigener GPS-Position („📍 Zu mir“).
- **Signal (optional):** Chat-Benachrichtigungen zusätzlich oder statt per Mail als Signal-Nachricht mit vollem Text. Die Nummer
  wird im Profil per 6-stelligem Code bestätigt; erst dann geht etwas an sie. Versand über den Postausgang (Kanal „Signal“,
  eigener `SignalVersandDienst`) an eine `signal-cli-rest-api`. Adresse, Absendernummer und Begrenzung pflegt ein Admin unter
  **Verwaltung → Signal-Versand** (Recht `system.mail`); gespeicherte Werte gelten wie beim Mail-Versand vor der Konfiguration
  (`App:Signal`, im Container `SIGNAL_URL`/`SIGNAL_NUMMER`) und werden ohne Neustart wirksam. Dort lässt sich auch die
  Vereinsnummer registrieren (Captcha, SMS-/Anruf-Code), die Verbindung prüfen und eine Testnachricht schicken. Ohne Adresse
  oder Absendernummer ist Signal aus und im Profil nicht zu sehen.
- **KI-Assistent** (wie in Däsk, nur lesend): Chatfenster auf jeder Seite für Benutzer mit Recht `ki.nutzen` (Demo:
  Admin, Vorstand). Kennt die komplette Onlinehilfe (beim Frontend-Build aus `src/hilfe/inhalt.ts` als `wwwroot/hilfe.json`
  exportiert), die aktuelle Seite samt angezeigtem Datensatz und schlägt mit lesenden Werkzeugen nach (Termine, Boote,
  Liegeplätze, Mitglieder, eigene Arbeitsstunden/Beiträge) – über die Handler der normalen Endpunkte, also mit denselben
  Rechteprüfungen. Kontakt- und Bankdaten gehen nicht an den Anbieter. Einrichtung unter **Verwaltung → KI-Assistent**
  (Recht `system.ki`): Anbieter Mistral, OpenAI oder Anthropic, API-Schlüssel (Data Protection, nie angezeigt), Modell,
  an/aus, Tageslimit je Benutzer, „Verbindung testen“. Kein gespeicherter Verlauf, nur ein Zähler je Benutzer und Tag.
  Ohne Einrichtung geht nichts an einen Anbieter.
- **Termine:** Kalender (FullCalendar, Monat/Woche/Liste, auf dem Handy Liste zuerst), Sichtbarkeit für alle oder
  eine Gruppe, wöchentliche Serien (in Vereinszeit, über die Zeitumstellung hinweg), Anmeldung mit Teilnehmerlimit,
  Anmeldeschluss und Warteliste mit automatischem Nachrücken.
- **Chat:** Vereinskanal, Gruppenkanäle (Mitglieder automatisch abgeglichen), Kanal je Termin, Direktnachrichten;
  live über SignalR, Ungelesen-Zähler, Löschen eigener Nachrichten bzw. Moderation.

Dazu das Grundgerüst: Module an/aus (`/verwaltung/module`), Rechte über Rollen statt Flags, ein DB-Schema je Modul.

## Starten (Entwicklung)

Voraussetzungen: .NET SDK 10, Node 22, Docker.

```bash
docker compose up -d db                       # PostgreSQL auf Port 5535
cd backend/Verein.Api && dotnet run           # API auf http://localhost:5130 (migriert und spielt Demodaten ein)
cd frontend && npm install && npm run dev     # Frontend auf http://localhost:5174
```

Oder alles als Container: `docker compose up -d --build` → http://localhost:5130

**Demo-Konten** (Kennwort für alle: `Demo-Verein-2026`): `admin@verein.local`, `vorstand@verein.local`,
`hafenwart@verein.local`, `kasse@verein.local`, `trainer@verein.local`, `mitglied@verein.local`. Die Grunddaten
(300 Mitglieder, Termine, Chat) werden eingespielt, wenn `App:DemoDaten` an ist und die Datenbank noch keine Mitglieder
enthält; Historie, Beitragsgruppen, Boote, Plätze, Arbeitsstunden und Beiträge, solange es noch keine Beitragsgruppen
gibt (läuft also auch auf einer bestehenden PoC-Datenbank nach).

## Android-App (APK)

`app/` ist eine Capacitor-Hülle: Sie öffnet die Web-App vom Server (`server.url` in `app/capacitor.config.json`), Offline
übernimmt deren Service Worker; ohne Netz beim allerersten Start zeigt sie `www/offline.html`. Die App erlaubt Standort
(Karte, Logbuch, An Bord), Kamera und Ortsangaben in Fotos (`ACCESS_MEDIA_LOCATION`).
Nativ dazu: `BordDienst` (Vordergrund-Dienst: Strecke aufzeichnen – Punkte an `/api/boote/position/punkte` mit an die Mitfahrt
gebundenem Schlüssel, ohne Netz in einer Datei gepuffert – und Ankerwache mit Alarm), gesteuert über das Plugin `Bord`
(`frontend/src/app/bord.ts`); `FotoAuswahl` liest ausgewählte Fotos im Original (`MediaStore.setRequireOriginal`), damit die
GPS-Position erhalten bleibt.

```bash
cd app && npm install
npm run apk     # braucht JDK 21 (JAVA_HOME) und das Android-SDK; Ergebnis: android/app/build/outputs/apk/release/
```

Signiert wird mit dem Schlüssel aus `app/android/signing.properties` (nicht im Repository; Schlüssel und Kennwort liegen
unter `%USERPROFILE%\.verein-app`). **Diesen Schlüssel sichern:** Ohne ihn lassen sich installierte Apps nicht mehr
aktualisieren.

Zum Download liegt die APK im Datenverzeichnis des Servers (`/data/app/verein.apk`, Volume `verein_data`); die API liefert
sie ohne Anmeldung unter `/api/app/verein.apk`, verlinkt in der Hilfe („Android-App“ mit QR-Code):

```bash
docker exec verein-app mkdir -p /data/app
docker cp app-release.apk verein-app:/data/app/verein.apk
```

Eine neue APK ist nur nötig, wenn sich die Hülle ändert (Berechtigungen, Symbol, Plugins) – dann `versionCode` in
`app/android/app/build.gradle` erhöhen. Push-Benachrichtigungen brauchen `app/android/app/google-services.json` aus dem Firebase-Projekt.

## Tests

```bash
dotnet test Verein.slnx
cd frontend && npm run typecheck
```

## Bewusst noch nicht im PoC

- Gemeinsamer Kern mit OnlineTraining: Die Anmeldung ist eine verkürzte Kopie (`Auth/AuthService.cs`); kein
  Registrieren, kein Kennwort-Reset, keine Zwei-Faktor-Anmeldung, keine Nutzungsbedingungen.
- Audit-Protokoll, Job-Tabelle, Mail-Outbox und Mail-Benachrichtigungen im Chat.
- Excel-Import, Rollenverwaltung in der Oberfläche, iCal-Feed.
- Integrationstests (Testcontainers).
- Grafischer Lageplan, Eignergemeinschaften, Krantermine; Beiträge anteilig bei Eintritt im Jahr; SEPA und CAMT-Import.

## Betrieb unter quescall.csbg.de/verein

Die App kann unter einem Unterpfad laufen: Frontend mit `VEREIN_BASIS=/verein/` bauen (Docker-Build-Argument), Backend mit
`App__BasisPfad=/verein`. `docker-compose.production.yml` setzt beides, hängt den Container `verein-app` ins Netz von Quescall
und braucht nur `POSTGRES_PASSWORD` (optional SMTP – oder später unter Verwaltung → Mail-Versand). Den Caddy-Eintrag zeigt `deploy/Caddyfile.verein`.

Ausliefern: Der Server bekommt die Quellen per `git archive` (ohne `.git`). Die Änderungshistorie (Hilfe → Änderungshistorie)
vorher mit `tools/changelog.sh` erzeugen und ins Archiv legen:

```sh
tools/changelog.sh
git archive --prefix=backend/Verein.Api/ --add-file=backend/Verein.Api/changelog.txt --prefix= HEAD | ssh <server> 'cd /opt/verein && tar xf - && docker compose -f docker-compose.production.yml --env-file .env up -d --build'
```

### Signal einrichten

Signal hat keine offizielle Bot-Schnittstelle; die Anbindung läuft über
[signal-cli-rest-api](https://github.com/bbernhard/signal-cli-rest-api) (inoffiziell – nach Änderungen bei Signal ggf. Image
aktualisieren). Der Verein braucht eine **eigene Nummer** (Prepaid-SIM oder Festnetz mit Sprachanruf), die nicht schon in einer
Signal-App registriert ist.

1. Container starten: `docker compose -f docker-compose.production.yml --env-file .env --profile signal up -d`
   (die App kennt die Adresse `http://signal:8080` bereits als Vorgabe).
2. In der App unter **Verwaltung → Signal-Versand** die Absendernummer eintragen, „Verbindung prüfen“.
3. Ist die Nummer noch nicht registriert: Captcha lösen, „Code anfordern“ (SMS oder Anruf), Code eingeben, „Registrierung
   abschließen“ – dann „Speichern“.
4. Eigene Nummer im Profil bestätigen, danach „Testnachricht an mich“.
5. Volume `verein_signal_data` ins Backup aufnehmen – es enthält die Schlüssel der Nummer.

Danach sehen Mitglieder im Profil unter „Benachrichtigungen“ den Abschnitt „Per Signal“.
