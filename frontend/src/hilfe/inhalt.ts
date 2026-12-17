import type { HilfeAbschnitt } from './suche';

/**
 * Onlinehilfe je Menüpunkt. Die `id` eines Abschnitts entspricht `meta.seite` der Routen – das [?] auf einer Seite
 * zeigt genau diesen Abschnitt, die Seite „Hilfe“ alle mit Suche.
 */
export const hilfe: HilfeAbschnitt[] = [
  {
    id: 'start',
    titel: 'Übersicht',
    artikel: [
      {
        id: 'start-ueberblick', titel: 'Was zeigt die Übersicht?', stichworte: ['startseite', 'dashboard', 'moin', 'tide', 'wetter', 'warnung', 'dwd', 'sturm', 'an bord', 'aussteigen'],
        text: [
          'Die Übersicht ist deine Startseite nach der Anmeldung. Bist du noch an Bord gemeldet, steht das ganz oben: Boot, seit wann du an Bord bist und wer noch mit dir an Bord ist. „Aussteigen“ öffnet den Zeitpunkt – vorbelegt mit jetzt, änderbar, falls du schon früher von Bord gegangen bist; [P] 📍 übernimmt deine GPS-Position. Sind als Verwalter noch andere an Bord, wählst du „Fahrt Ende – alle von Bord“ oder „Nur ich von Bord“. Darunter stehen kurz die nächsten Hoch- und Niedrigwasser eines Hafens (voreingestellt Bremen-Weserwehr), darunter – nur wenn es welche gibt – die Wetterwarnungen des Deutschen Wetterdienstes für den Hafen und sein Küstengebiet. Ein Klick auf „Tiden …“ öffnet den Tidenkalender mit allen Erklärungen. Ob und für welchen Hafen, stellst du unter Profil → „Einstellungen“ ein. Darunter zeigt sie die nächsten Termine, deine Anmeldungen, ungelesene Chat-Nachrichten, deinen Stand bei den Arbeitsstunden, offene Beiträge und – wenn du ein Boot hast – deinen Liegeplatz bzw. deinen Platz auf der Warteliste.',
          'Welche Kacheln erscheinen, hängt von den eingeschalteten Modulen und deinen Rechten ab. Über die Links in den Kacheln („Zum Kalender →“, „Stunden erfassen →“ …) geht es direkt weiter.',
        ],
      },
      {
        id: 'start-k-und-hilfe', titel: '[K] Kommentare und [?] Hilfe', stichworte: ['kommentar', 'feedback', 'frage', 'hilfe', 'fragezeichen', 'änderungen', 'neu', 'neuigkeiten', 'version'],
        text: [
          'Neben jeder Seitenüberschrift stehen zwei Symbole: [K] öffnet die Kommentare zu diesem Menüpunkt, [?] die Hilfe dazu. Eine Zahl am [K] zeigt, wie viele Kommentare es schon gibt.',
          'Kommentare sehen alle angemeldeten Vereinsmitglieder. Du kannst antworten und deine eigenen Kommentare bearbeiten oder löschen; Moderatoren (Vorstand) können jeden Kommentar löschen. Die gesamte Hilfe mit Suche erreichst du über „Hilfe“ oben im Menü.',
          'In der Hilfe oben stehen zwei Knöpfe: „Alle Kommentare“ listet alle Kommentare, neueste zuerst; „Änderungshistorie“ zeigt, was wann neu in die Vereinsverwaltung kam – mit Suche, automatisch aus der Versionsverwaltung erzeugt.',
        ],
      },
      {
        id: 'anmeldung', titel: 'Anmelden, erstes Kennwort und Kennwort vergessen', stichworte: ['anmelden', 'login', 'kennwort', 'passwort', 'vergessen', 'zurücksetzen', 'erste anmeldung', 'startkennwort', 'ändern'],
        text: [
          'Deine Zugangsdaten bekommst du vom Verein per Mail oder Nachricht (z. B. WhatsApp): einen Link zur Anmeldung, deine E-Mail-Adresse als Benutzer und ein Kennwort, das nur für die erste Anmeldung gilt. Der Link füllt die E-Mail-Adresse schon aus – du kannst sie im Anmeldeformular ändern.',
          'Bei der ersten Anmeldung (und nachdem ein Admin dein Kennwort zurückgesetzt hat) legst du sofort ein eigenes Kennwort fest: mindestens 10 Zeichen, nicht deine E-Mail-Adresse, nicht das bisherige. Vorher geht nichts anderes.',
          'Kennwort vergessen? Auf der Anmeldeseite „Kennwort vergessen?“ anklicken und deine E-Mail-Adresse eingeben. Falls die Adresse bei uns registriert ist, bekommst du eine Mail mit einem Link; er gilt 60 Minuten und nur einmal. Damit legst du ein neues Kennwort fest, alle bisherigen Sitzungen (auch auf anderen Geräten) werden beendet. Ist der Link abgelaufen, fordere einfach einen neuen an. Aus Sicherheitsgründen sagt die Seite nie, ob es die Adresse gibt; Anfragen sind begrenzt (höchstens 3 Mails je Stunde).',
          'Dein Kennwort ändern kannst du jederzeit unter Profil → „Einstellungen“ → „Kennwort ändern“.',
        ],
      },
      {
        id: 'merken', titel: 'Als Lesezeichen merken, auf dem Handy öffnen', stichworte: ['lesezeichen', 'favorit', 'startbildschirm', 'home-bildschirm', 'app', 'installieren', 'handy', 'qr', 'qr-code', 'smartphone'],
        text: [
          'Nach dem Festlegen deines ersten Kennworts zeigt die Übersicht einmal die Karte „Vereinsverwaltung merken“: am Computer als Lesezeichen mit Strg+D (Mac: ⌘+D), auf Android-Handys (Chrome, Edge) mit „Zum Startbildschirm hinzufügen“ wie eine App, auf iPhone/iPad in Safari über das Teilen-Symbol → „Zum Home-Bildschirm“. Mit „Erledigt“ verschwindet die Karte.',
          'In der Hilfe oben steht „Auf dem Handy öffnen“: ein QR-Code mit dem Link zur Anmeldung, deiner E-Mail-Adresse und der Hilfe als Ziel. Mit der Handy-Kamera scannen, Kennwort eingeben – fertig. Den Benutzernamen kannst du im Anmeldeformular ändern.',
        ],
      },
      {
        id: 'offline', titel: 'Ohne Netz: Offline, gespeicherter Stand und wartende Einträge', stichworte: ['offline', 'kein netz', 'internet', 'funkloch', 'see', 'unterwegs', 'gespeichert', 'warteschlange', 'wartet', 'nachsenden', 'verbindung', 'cache'],
        text: [
          'Die App merkt sich auf dem Gerät, was du zuletzt geöffnet hast – Seiten, Boote, Logbuch, Termine, Chat und die Karte mit den angesehenen Ausschnitten. Ohne Netz (oder bei sehr langsamer Verbindung) startet sie trotzdem und zeigt diesen Stand; oben steht dann „Offline – du siehst den gespeicherten Stand vom …“. Verwaltung, Beiträge, Kassenbuch, Protokoll und PDFs werden nicht gespeichert.',
          'Logbucheinträge (auch Schäden, mit Foto und Position) und Ein- und Aussteigen kannst du ohne Netz eintragen: Sie bleiben auf dem Gerät und gehen automatisch raus, sobald wieder eine Verbindung da ist – mit dem Zeitpunkt deiner Eingabe. Oben steht „⏳ … wartet auf die Verbindung“; „Jetzt senden“ versucht es sofort, „anzeigen“ listet die Einträge. Nimmt der Server einen Eintrag nicht an (z. B. „schon an Bord“), steht die Meldung daneben; „verwerfen“ löscht ihn.',
          'Beim Abmelden löscht die App die gespeicherten Daten auf dem Gerät; die Karte bleibt. Wartende Einträge bleiben erhalten und werden nach der nächsten Anmeldung mit demselben Konto gesendet.',
        ],
      },
      {
        id: 'app', titel: 'App auf dem Handy (Android, iPhone)', stichworte: ['app', 'android', 'apk', 'installieren', 'herunterladen', 'download', 'handy', 'smartphone', 'iphone', 'home-bildschirm', 'unbekannte quellen', 'aktualisieren', 'update'],
        text: [
          'Für Android-Handys gibt es die Vereinsverwaltung als App. Oben auf dieser Hilfeseite unter „Android-App“ auf „App herunterladen (APK)“ tippen – am PC zeigt die Karte einen QR-Code, den du mit dem Handy scannst. Die App kommt direkt vom Vereinsserver, nicht aus dem Play Store.',
          'Installieren: die heruntergeladene Datei „verein.apk“ öffnen. Beim ersten Mal fragt Android, ob der Browser (bzw. die Dateien-App) Apps installieren darf – „Zulassen“ bzw. „Installation aus dieser Quelle erlauben“, dann „Installieren“. Play Protect kann warnen, weil die App nicht aus dem Play Store stammt; „Trotzdem installieren“ wählen.',
          'Die App zeigt dieselben Seiten wie im Browser und ist immer auf dem aktuellen Stand – Neuerungen kommen ohne neue Installation. Beim ersten Öffnen der Karte bzw. des Logbuchs fragt sie nach dem Standort, bei Fotos nach Kamera und Ortsangaben. Ohne Netz gilt alles aus „Ohne Netz“. Nur wenn sich die App selbst ändert, steht hier eine neue Datei bereit; sie wird einfach über die alte installiert, die Anmeldung bleibt.',
          'Nur in der App: Strecke aufzeichnen und Ankerwache im Hintergrund (siehe „Strecke aufzeichnen, Ankerwache und Boote auf der Karte“) und Fotos mit Ortsangabe aus der Galerie – beim ersten Foto fragt die App nach dem Zugriff auf Fotos; „Alle zulassen“ wählen, sonst fehlt die Position.',
          'iPhone: Eine App gibt es noch nicht. In Safari die Vereinsverwaltung öffnen, Teilen-Symbol → „Zum Home-Bildschirm“ – dann startet sie wie eine App mit eigenem Symbol.',
        ],
      },
    ],
  },
  {
    id: 'termine',
    titel: 'Termine',
    artikel: [
      {
        id: 'termine-kalender', titel: 'Kalender und Anmeldung', stichworte: ['kalender', 'reservierung', 'bootsreservierung', 'pdf', 'drucken', 'jahresplaner', 'wochenplan', 'veranstaltung', 'anmelden', 'abmelden', 'warteliste', 'teilnehmer'],
        text: [
          'Unter „Termine“ siehst du alle Vereinstermine im Kalender (Monat, Woche, Tag oder Liste; auf dem Handy zuerst die Liste). Ein Klick auf einen Termin öffnet die Details mit Ort, Zeit, Beschreibung und Teilnehmern.',
          'Mit „Anmelden“ meldest du dich an, optional mit einem Kommentar. Ist der Termin voll, landest du auf der Warteliste und rückst automatisch nach, wenn jemand absagt. „Abmelden“ nimmt die Anmeldung zurück.',
          'Über „Chat zum Termin“ geht es in den Chat-Kanal der Teilnehmer.',
          'Als PDF: oben rechts Tag, Woche, Monat oder Jahr wählen und „Als PDF“ klicken. Gedruckt wird der Zeitraum, den der Kalender gerade zeigt – Tag als Terminliste mit Ort und Beschreibung, Woche in sieben Spalten, Monat als Raster, Jahr als Jahresplaner (12 Monate × 31 Tage, Wochenenden grau). Es erscheinen nur Termine, die du sehen darfst; mit „nur meine Anmeldungen“ nur deine.',
          'Bootsreservierungen: Mit dem Häkchen „Bootsreservierungen“ stehen die Reservierungen reservierbarer Boote mit ⛵ im Kalender (Boot – für wen, ggf. Bemerkung), über mehrere Tage als durchgehender Balken. Du siehst die Reservierungen aller Vereinsboote und die privater Boote, die du sehen darfst (als Eigner oder Mit-Verwalter). „nur meine Reservierungen“ zeigt nur die für dich. Ein Klick führt zur Bootsseite. Beide Häkchen gelten auch für das PDF und bleiben im Browser gespeichert.',
        ],
      },
      {
        id: 'termine-anlegen', titel: 'Termine anlegen und bearbeiten', stichworte: ['neuer termin', 'serie', 'serientermin', 'löschen', 'absagen', 'umwandeln', 'wiederholung', 'ganze serie'],
        text: [
          'Wer Termine bearbeiten darf (z. B. Vorstand, Trainingsleiter), sieht „Neuer Termin“. Titel, Beginn, Ende, Ort, Kategorie, Beschreibung und optional eine Teilnehmergrenze eintragen; ganztägige Termine sind möglich. Liegt das Ende vor dem Beginn, setzt die Maske das Ende automatisch auf den Beginn. Beim Anlegen kann ein wöchentlicher Serientermin (alle n Wochen bis zu einem Datum) erzeugt werden.',
          '„Bearbeiten“ und „Löschen“ stehen in den Termindetails. Bei einem Serientermin wählst du beim Bearbeiten, ob die Änderung nur für diesen Termin oder für die ganze Serie gilt (dieser und alle noch anstehenden; vergangene bleiben, wie sie waren). Eine geänderte Uhrzeit oder ein anderer Tag wird dabei auf alle übertragen – z. B. „eine Stunde später“. Einzeln abgesagte Termine bleiben abgesagt. Wer die Termine per Mail bekommen hat, erhält eine Mail mit allen geänderten Terminen.',
          'Einen einzelnen Termin machst du nachträglich zur Serie: „Bearbeiten“ → „In Serientermin umwandeln“, Intervall und Enddatum wählen. Der Termin bleibt der erste der Serie, die weiteren werden mit denselben Angaben angelegt.',
        ],
      },
      {
        id: 'termine-mail', titel: 'Termine per E-Mail, Zu- und Absage per Link', stichworte: ['mail', 'einladung', 'kalender', 'ics', 'zusagen', 'absagen', 'link'],
        text: [
          'Wer unter deinem Namen → „Einstellungen“ „Neue Termine per E-Mail“ eingeschaltet hat, bekommt neue Termine als Mail mit Kalenderdatei (.ics) zum Übernehmen in den eigenen Kalender.',
          'Ist eine Anmeldung möglich, enthält die Mail die Links „Zusagen“ und „Absagen“. Ein Klick trägt die Antwort direkt ein – ohne Anmeldung; bei vollem Termin geht es auf die Warteliste. Die Entscheidung lässt sich über denselben Link noch ändern.',
          'Wird ein Termin verschoben, abgesagt oder gelöscht, erhalten alle Eingeladenen automatisch eine Mail.',
        ],
      },
    ],
  },
  {
    id: 'chat',
    titel: 'Chat',
    artikel: [
      {
        id: 'chat-kanaele', titel: 'Kanäle und Nachrichten', stichworte: ['nachricht', 'kanal', 'gruppe', 'reaktion', 'like', 'daumen', 'emoji', 'ungelesen', 'benachrichtigung', 'mail', 'signal', 'handy', 'kommentar'],
        text: [
          'Jede Gruppe des Vereins hat einen eigenen Chat-Kanal, dazu gibt es Kanäle zu Terminen und Arbeitsdiensten. Du siehst die Kanäle, in denen du Mitglied bist; die Zahl am Menüpunkt „Chat“ zeigt ungelesene Nachrichten.',
          'Nachricht eingeben und mit „Senden“ (oder Enter) abschicken. Über „Mitglieder“ siehst du, wer im Kanal ist.',
          'Reagieren: „☺+“ unter einer Nachricht öffnet die Symbole 👍 ❤️ 😂 😮 😢 👏 ⛵ ⚓. Darunter steht je Symbol, wie viele reagiert haben (Namen beim Draufzeigen); deine eigenen sind hervorgehoben, nochmals tippen nimmt sie zurück.',
          '[B] ⛵ über dem Eingabefeld nimmt dein Boot mit in die Nachricht (eigenes Boot, Boot als Verwalter/Miteigentümer/Bootsmann oder ein Boot, auf dem du gerade an Bord bist). Die Nachricht steht dann zusätzlich als privater Eintrag im Logbuch des Bootes. Hast du mehrere Boote, wählst du es aus der Liste – das Boot, auf dem du bist, und sonst das zuletzt benutzte steht oben. Daneben geht „an Bord“ per Tipp an Bord bzw. wieder von Bord. [P] 📍 hängt deine aktuelle GPS-Position an (Handy, Standortfreigabe nötig); mit [B] landet sie auch im Logbucheintrag. Mit Position darf der Text leer bleiben.',
          '📎 hängt Fotos und Dokumente an (bis zu 10 je Nachricht): Fotos werden vor dem Hochladen verkleinert und ohne GPS-Daten gespeichert; erlaubt sind außerdem PDF, Word/Excel/PowerPoint (.docx, .xlsx, .pptx), OpenDocument, Text/CSV, GPX/KML und ZIP bis 10 MB je Datei. Zum Schutz aller prüft der Server jede Datei: Fotos werden neu erzeugt (ohne versteckte Inhalte und Ortsdaten), PDF mit Skripten oder eingebetteten Dateien, Dokumente mit Makros (auch alte .doc/.xls/.ppt) und ZIP-Archive mit Programmen oder weiteren Archiven werden abgelehnt – mit Hinweis, woran es liegt. Fotos erscheinen als Vorschaubild, PDF öffnet sich zum Ansehen, andere Dateien werden heruntergeladen. Sehen kann sie nur, wer im Kanal ist. Mit [B] kommt das erste Foto bzw. PDF auch in den Logbucheintrag. Mit Anhang darf der Text leer bleiben.',
          'Fotos mit Aufnahmezeit und Position: Beim Anhängen liest der Browser beides aus dem Foto (JPEG, bevor es verkleinert wird) und bietet es unter den Anhängen zum Übernehmen an – „📷 Aufnahme …“ und „📍 Position …“, jeweils einzeln abwählbar. Übernommen stehen sie an der Nachricht (mit [B] auch im Logbucheintrag); die Position aus dem Foto ersetzt dann eine mit [P] angehängte. Nachrichten mit Position erscheinen drei Wochen lang als Punkt auf der Karte unter „Tidenkalender & Wetter“ – für alle, die den Kanal lesen dürfen. Bei mehreren Fotos zählt das erste mit Angaben. Fehlen sie, hat das Handy sie nicht gespeichert oder beim Auswählen entfernt (iPhone: beim Auswählen unter „Optionen“ „Ort“ einschalten). Android entfernt die Position oft schon beim Auswählen über die Galerie, obwohl sie im Original steht (in der Galerie nach oben wischen zeigt den Ort) – die App erkennt das und weist darauf hin. Dann kann es helfen, das Foto über „Dateien“ bzw. „Eigene Dateien“ zu wählen.',
          'In der Kanalliste stehen auch „Kommentare [K]“ (alle Kommentare aus den [K]-Symbolen der Menüpunkte) „Logbuch [L]“ (öffentliche Logbucheinträge der Boote) und „Orte [O]“ (Einträge zu markierten Orten der Karte: die öffentlichen und deine privaten) – wie Kanäle nach dem letzten Eintrag eingereiht, mit der Zahl neuer Einträge. Ein Klick auf einen Kommentar öffnet das Gespräch zum Antworten, ein Logbucheintrag führt zum Boot, ein Orts-Eintrag öffnet den Ort in der Karte des Tidenkalenders.',
          '„Kanäle wählen“ über der Liste: Häkchen weg blendet einen Kanal (auch [K], [L] oder [O]) aus – er verschwindet aus der Liste und zählt nicht mehr zu den ungelesenen Nachrichten. Die Auswahl gilt für dein Konto auf allen Geräten; „Fertig“ schließt sie.',
          '„Alle gewählten“ ganz oben ist die Mischsicht: alle eingeblendeten Kanäle samt [K], [L] und [O] in einer Liste, zeitlich geordnet; jeder Eintrag zeigt, woher er kommt. Ein Tipp darauf öffnet den Kanal bzw. das Gespräch zum Antworten. Was die Mischsicht zeigt, gilt als gelesen.',
          'Ob du benachrichtigt wirst – nie, einmal täglich zu einer Uhrzeit (Vorgabe 16:00) oder sofort bei jeder Nachricht – stellst du unter deinem Namen → „Einstellungen“ ein. Das gilt für alle deine Kanäle, auch die Chats zu Terminen.',
          'Hat der Verein Signal eingerichtet, kannst du dort zusätzlich oder statt der Mail eine Signal-Nachricht bekommen: Handynummer eingeben, „Code senden“, den 6-stelligen Code aus Signal eingeben und „Bestätigen“. Danach wählst du „Nur per Mail“, „Nur per Signal“ oder „Mail und Signal“ und speicherst. Die Signal-Nachricht enthält den vollständigen Text und einen Link in den Chat. „Entfernen“ löscht die Nummer; Benachrichtigungen kommen dann wieder per Mail.',
          'Vor dem ersten Beitrag nimmst du die Nutzungsbedingungen an (Link unten auf jeder Seite): keine Hassrede, keine rechtswidrigen Inhalte in Text, Bild oder Ton, keine fremden Fotos, Texte oder Musik ohne Erlaubnis. Ändert der Verein die Bedingungen wesentlich, wirst du erneut gefragt.',
        ],
      },
      {
        id: 'chat-moderation', titel: 'Eigene Kanäle und Moderation', stichworte: ['kanal anlegen', 'moderator', 'moderation', 'ausblenden', 'inaktiv', 'löschen', 'hassrede', 'urheberrecht', 'nutzungsbedingungen', 'melden'],
        text: [
          '„+ Kanal“ legt einen eigenen Kanal an: Name eingeben, Mitglieder suchen und hinzufügen. Wer den Kanal anlegt, ist Moderator (🛡). In Direktnachrichten sind beide Moderator; in Gruppen- und Terminkanälen moderieren eingetragene Moderatoren (bei Terminen: wer den Termin angelegt hat) und alle mit dem Recht „Chat moderieren“.',
          '„🛡 Mitglieder & Moderation“ im Kanalkopf: Moderatoren machen andere Mitglieder zu Moderatoren oder entziehen es wieder – jeder Kanal behält mindestens einen. In eigenen Kanälen fügen sie Mitglieder hinzu, entfernen sie und benennen den Kanal um. Jeder kann einen eigenen Kanal verlassen; geht das letzte Mitglied, wird der Kanal gelöscht.',
          'Verstößt ein Beitrag oder Anhang gegen die Nutzungsbedingungen – Hassrede, rechtswidriger Inhalt, Verletzung von Urheber- oder Bildrechten, Verstoß gegen Moral und Ethik –, blendet ein Moderator ihn mit „ausblenden“ und dem Grund aus. Die anderen sehen dann nur noch „Von der Moderation ausgeblendet“; Absender und Moderatoren sehen den Inhalt weiter, gekennzeichnet. „einblenden“ macht es rückgängig.',
          'Moderatoren und die Administration setzen einen Kanal „inaktiv“: Er bleibt lesbar, nimmt aber keine Nachrichten mehr an. Vereins- und Systemkanal bleiben immer aktiv.',
          'Eigene, Gruppen- und Terminkanäle ohne Beiträge werden nach 12 Monaten automatisch inaktiv (einstellbar unter Verwaltung → Chat, 0 = nie). Einen Monat vorher bekommen die Moderatoren – ohne eingetragene Moderatoren die Mitglieder mit „Chat moderieren“, sonst die Administration – einen Hinweis in ihrem Chat-Kanal „Hinweise“; im Kanal steht der Termin unter „Mitglieder“. Ein Beitrag hält den Kanal aktiv; „Wieder aktivieren“ startet die Frist neu.',
          'Die Administration (Recht „Chat verwalten“) prüft unter Verwaltung → Chat alles Ausgeblendete und entfernt Beiträge oder Anhänge endgültig, etwa wenn das gesetzlich vorgeschrieben ist – im Kanal steht dann „Von der Administration entfernt“. Dort lassen sich auch Kanäle löschen. Jede Maßnahme steht ohne den Inhalt im Protokoll.',
        ],
      },
      {
        id: 'speicherplatz', titel: 'Speicherplatz für Anhänge und Fotos', stichworte: ['speicher', 'speicherplatz', 'kontingent', 'datenvolumen', 'voll', 'anhänge löschen', 'mb', 'video'],
        text: [
          'Was du hochlädst – Chat-Anhänge, Logbuch-Anhänge, Portrait- und Bootsfotos – zählt gegen dein Kontingent (Vorgabe 200 MB). Haftpflicht-Nachweise zählen nicht mit. Ist es voll, lehnt die App neue Uploads mit einem Hinweis ab.',
          'Unter deinem Namen → „Speicherplatz“ siehst du, wie viel belegt ist, und alle deine Anhänge – größte zuerst, filterbar nach Chat, Logbuch, Fotos und Orten (Fotos zu markierten Orten zählen mit). Ankreuzen und „löschen“ gibt Platz frei; die Chat-Nachricht bzw. der Logbucheintrag bleibt dabei ohne Anhang stehen.',
          'Den Standard und Ausnahmen für einzelne Benutzer legt die Verwaltung unter Verwaltung → Speicherplatz fest (Recht „Benutzer verwalten“). Videos lassen sich derzeit nicht hochladen.',
        ],
      },
    ],
  },
  {
    id: 'mitglieder',
    titel: 'Mitglieder',
    artikel: [
      {
        id: 'mitglieder-liste', titel: 'Mitgliederliste und Suche', stichworte: ['suche', 'filter', 'status', 'ausgetreten', 'mitgliedsnummer'],
        text: [
          'Die Liste zeigt alle Mitglieder mit Nummer, Name, Kontakt und Beitragsgruppe. Mit „Suche“ findest du Name, Nummer, E-Mail oder Ort; „Gruppe“ und „Status“ (aktiv, ausgetreten, alle) grenzen die Liste ein. Ein Klick öffnet das Mitglied.',
          'Wer Beiträge lesen darf, sieht zusätzlich den Filter „Zahlungsweise“ (Lastschrift/Überweisung); Mitglieder mit Lastschrift tragen in der Liste das Kennzeichen „Lastschrift“.',
          '„Neues Mitglied“ legt einen Datensatz an (Recht „Mitglieder bearbeiten“). Die Mitgliedsnummer wird automatisch vergeben.',
        ],
      },
      {
        id: 'mitglieder-detail', titel: 'Ein Mitglied: Stammdaten, Historie, Beiträge, Stunden, Boote', stichworte: ['stammdaten', 'historie', 'eintritt', 'austritt', 'beitragsgruppe', 'boot anlegen', 'einzeln abrechnen'],
        text: [
          'Stammdaten: Name, Anschrift, Kontakt, Eintritt/Austritt, Beitragsgruppe und Gruppen. Jede Änderung wird in der „Historie“ protokolliert; dort kann der Vorstand auch Notizen hinterlegen.',
          '„Beiträge“ zeigt oben die Zahlungsweise mit dem SEPA-Lastschriftmandat (siehe „Zahlungsweise und SEPA-Lastschriftmandat“), darunter Forderungen, Zahlungen und Rechnungen. Mit „Einzeln abrechnen“ wird der Vereinsbeitrag oder ein Liegeplatz/Winterlager nur für dieses Mitglied bzw. Boot abgerechnet.',
          '„Arbeitsstunden“ zeigt Soll und Ist des Jahres. Unter „Boote & Plätze“ stehen die Boote des Mitglieds mit Liegeplatz; „Boot anlegen“ legt direkt ein neues Boot für das Mitglied an, ein Klick auf ein Boot bearbeitet es.',
        ],
      },
      {
        id: 'mitglieder-lastschrift', titel: 'Zahlungsweise und SEPA-Lastschriftmandat', stichworte: ['lastschrift', 'sepa', 'mandat', 'einzugsermächtigung', 'iban', 'bic', 'kontoinhaber', 'mandatsreferenz', 'gläubiger-id', 'widerruf', 'widerrufen', 'überweisung', 'zahlungsweise', 'bankverbindung', 'scan'],
        text: [
          'Am Mitglied unter „Beiträge“ steht die Karte „Zahlungsweise & Lastschriftmandat“. Standard ist Überweisung. Lastschrift lässt sich nur einschalten, wenn ein gültiges, aktives SEPA-Lastschriftmandat hinterlegt ist und der Verein eine gültige Gläubiger-ID hat (sie steht auf der Karte und wird unter „Verwaltung → Bankverbindung & SEPA“ gepflegt). Pflegen darf das, wer „Beiträge bearbeiten“ hat; sehen, wer „Beiträge lesen“ hat.',
          '„Mandat erfassen“: Mandatsreferenz (vorgeschlagen aus Mitgliedsnummer und laufender Nummer, z. B. M1001-01, beim Erfassen änderbar), Datum der Unterschrift, Kontoinhaber (vorbelegt mit dem Namen), IBAN, BIC (optional) und Art (wiederkehrend oder einmalig). Die IBAN wird auf Prüfsumme und Länge geprüft und verschlüsselt gespeichert; angezeigt wird sie nur maskiert (DE•• •••• … ••12 34). Mit „anzeigen“ siehst du die volle IBAN – das wird im Protokoll vermerkt. Der Scan bzw. das Foto des unterschriebenen Mandats (PDF, JPEG, PNG) lässt sich hochladen und in einem neuen Tab ansehen.',
          'Je Mitglied gibt es höchstens ein aktives Mandat. Bei einer neuen Bankverbindung „Neues Mandat erfassen“ – das bisherige wird dabei widerrufen und bleibt unter „Frühere Mandate“ sichtbar. „Widerrufen“ (mit Datum und Notiz) beendet das Mandat und stellt das Mitglied zurück auf Überweisung; noch nicht versendete Rechnungsentwürfe werden mit umgestellt (und müssen neu geprüft werden).',
          'SEPA-Regel: Ein Mandat verfällt, wenn 36 Monate lang nicht eingezogen wurde. Die Karte warnt 90 Tage vorher und zeigt ein verfallenes Mandat als „verfallen“; dann geht keine Lastschrift mehr, ein neues Mandat ist nötig. Die „letzte Nutzung“ setzt der Rechnungsversand bzw. der gebuchte Lastschriftlauf.',
          'Hat das Mitglied online eine neue Bankverbindung angegeben, steht auf der Karte „Online erteiltes Mandat – wird geprüft“ (und unter „Beiträge → Lastschrift“ mit Zähler am Reiter). „Bestätigen“ macht es zum aktiven Mandat (das bisherige wird widerrufen) und stellt auf Lastschrift; „Ablehnen…“ verlangt einen Grund. Das Mitglied bekommt in beiden Fällen eine Mail. Rücklastschriften der letzten 12 Monate stehen auf der Karte; ab zwei gibt es einen Hinweis.',
          'Als Mitglied siehst du unter Profil → „Beiträge“ deine Zahlungsweise und dein Mandat (IBAN maskiert). Mit „Lastschrift erteilen“ bzw. „Bankverbindung ändern“ gibst du Kontoinhaber, IBAN und optional BIC an, liest den Mandatstext und bestätigst ihn mit dem Häkchen. Das neue Mandat ist zunächst „wird geprüft“ – bis der Kassenwart es bestätigt, gilt die bisherige Bankverbindung weiter. Gespeichert werden Zeitpunkt, IP-Adresse und der Mandatstext. „Lastschrift widerrufen“ beendet das Mandat; künftige Rechnungen bezahlst du dann per Überweisung. Zu allem bekommst du eine Mail.',
        ],
      },
      {
        id: 'mitglieder-benutzer', titel: 'Mitglied als Benutzer freischalten', stichworte: ['benutzer', 'konto', 'anmeldung', 'kennwort', 'rolle', 'berechtigung'],
        text: [
          'Wer Benutzer verwalten darf, sieht in den Stammdaten die Karte „Benutzerkonto“. „ist Benutzer“ anhaken, Berechtigungsgruppen wählen (optional mit „gültig bis“) und „Benutzer anlegen & Kennwort erzeugen“ klicken. Das Startkennwort wird nur einmal angezeigt und gilt nur für die erste Anmeldung; mit „Per Mail senden“ oder „In Zwischenablage kopieren“ gibst du die Zugangsdaten weiter (siehe Benutzer → „Zugangsdaten weitergeben“).',
          'Bei bestehenden Konten lassen sich Gruppen ändern, das Konto sperren oder ein neues Kennwort erzeugen. Geänderte Rechte gelten sofort; das Menü des Benutzers passt sich beim nächsten Neuladen der Seite an (spätestens nach einer Stunde).',
        ],
      },
    ],
  },
  {
    id: 'boote',
    titel: 'Boote',
    artikel: [
      {
        id: 'hafen-boote', titel: 'Bootsliste, Liegeort und PDF', stichworte: ['boot', 'eigner', 'liegeort', 'ais', 'tracking', 'transponder', 'marina', 'trailer', 'extern', 'ohne platz', 'pdf', 'bootsliste'],
        text: [
          '„Boote“ (Menü zwischen „Mitglieder“ und „Hafen & Halle“, eigenes Modul) listet alle Boote der Mitglieder und des Vereins – auch die, die nicht auf einem Vereinsplatz im Hafen, in der Halle oder im Außenbereich liegen – und vereinsfremde Boote (Charter, Mitfahrt). „[+] Boot anlegen“ oben klappt das Anlegen auf: Charterboote kann jedes Mitglied anlegen, Vereins- und Mitgliedsboote wer „Boote bearbeiten“ darf.',
          'Jedes Mitglied sieht von jedem Boot Name, Länge, Eigner und Bilder. Alle weiteren Daten (Typ, Maße, Kennzeichen, Liegeort, Bootsleute, Schäden, Historie) sehen der Eigner, die Bootsleute und wer das Recht „Alle Bootsdaten sehen“ hat (Hafenwart, Vorstand, Admin).',
          'Der Filter „alle Liegeorte / mit Vereinsplatz / ohne Vereinsplatz“ grenzt die Liste ein. In der Spalte „Liegt“ stehen die Vereinsplätze; hat ein Boot keinen, steht dort der „Liegeort“ aus den Bootsdaten (z. B. „Marina Vegesack“ oder „Trailer zu Hause“), sonst „kein Vereinsplatz“.',
          'In den Bootsdaten steht auch, ob ein AIS-Transponder an Bord ist. Mit AIS legt der Eigner (oder ein Bootsmann) unter „AIS-Tracking“ fest, wer die Position des Bootes im Verein sehen darf: „aus“ – niemand, „privat“ – nur Eigner und Bootsleute, „öffentlich“ – alle Mitglieder. Ohne AIS ist das Tracking immer aus.',
          '„Bootsliste (PDF)“ erstellt eine Liste zum Ausdrucken, sortiert nach Eigner oder Bootsname. Plätze, Lageplan, Warteliste und Abrechnung bleiben unter „Hafen & Halle“.',
        ],
      },
      {
        id: 'hafen-boot', titel: 'Bootsseite, Bootsdaten und Bootsakte', stichworte: ['boot', 'historie', 'kommentar', 'notiz', 'bearbeiten', 'k', 'segelnummer', 'mmsi', 'gasprüfung', 'gasanlage', 'beschreibung', 'anhang', 'bedienungsanleitung', 'pdf', 'bootsakte'],
        text: [
          'Ein Klick auf ein Boot (Menü „Boote“, Platz-Details oder im Mitglied unter „Boote & Plätze“) öffnet die Bootsseite mit Bootsdaten, Platz, Bootsleuten und Schadensmeldungen.',
          'Jedes Boot hat eine Historie: Änderungen an den Bootsdaten (alt → neu), Platzvergaben, Bootsleute und Schäden werden automatisch eingetragen. Das [K] am Boot öffnet die Historie; dort kann jeder, der das Boot sieht, freie Einträge (Kommentare) schreiben. Die Zahl am [K] zählt diese Kommentare. Eigene Kommentare kannst du löschen, der Hafenwart alle; automatische Einträge bleiben.',
          'Die ganze Bootsseite sehen der Eigner, die Bootsleute und wer „Alle Bootsdaten sehen“ darf; alle anderen sehen Name, Länge, Eigner und Bilder. Bearbeiten dürfen „Boote bearbeiten“ und die Bootsleute des Bootes.',
          'Außerdem stehen in den Bootsdaten Segelnummer, ENI, MMSI, Rufzeichen, ATIS (Binnenfunk), Baujahr, Werft, Masthöhe über Wasser und „Gasanlage“ – nur mit Gasanlage gibt es „Gasprüfung gültig bis“ (auf der Bootsseite direkt über „ändern“ einzutragen); eine fällige Gasprüfung wird rot markiert.',
          '„Beschreibung des Boots“: freier Text mit Überschriften, Listen, Links und Bildern (Bild-Knopf, Einfügen oder Hineinziehen). „Anhänge“ nehmen z. B. Bedienungsanleitungen auf. Beides pflegt, wer das Boot bearbeiten darf; mit „öffentlich“ sehen es alle Mitglieder, sonst nur, wer das Boot sieht. Die Dateien zählen für den Speicherplatz dessen, der sie hochlädt.',
          'Haftpflicht: Ein fehlender oder abgelaufener Nachweis ist nur bei Booten auf einem Vereinsplatz rot markiert.',
          'Mit „PDF“ neben „Bearbeiten“ entsteht die Bootsakte zum Ausdrucken. Ankreuzen, was hinein soll: Stammdaten, Historie, Bilder und – für Eigner und Prüfer – die Haftpflicht mit der aktuellen Police. Ein Foto der Police wird abgebildet, eine PDF-Police als weitere Seiten angehängt.',
        ],
      },
      {
        id: 'boote-eigner', titel: 'Eigenes Boot, Bootsverwalter und Miteigentümer', stichworte: ['eigner', 'verwalter', 'bootsverwalter', 'miteigentümer', 'rechte', 'eintragen'],
        text: [
          'Dein eigenes Boot bearbeitest du selbst („Bearbeiten“ bei den Bootsdaten); Eigner und Liegeplatz vergibt der Hafenwart. Unter „Bootsverwalter“ trägst du als Eigner weitere Mitglieder mit Zugang zur App ein – sie haben für das Boot dieselben Rechte wie du (Bootsdaten, Bilder, Haftpflicht, Schäden, Bootsakte) und finden es unter „Mein Hafen“. Mit „beenden“ nimmst du die Rechte wieder weg.',
          'Gehört das Boot mehreren, trägst du die anderen als „Miteigentümer“ ein (Rolle beim Eintragen oder „zum Miteigentümer“ bei einem Verwalter). Miteigentümer dürfen zusätzlich selbst Verwalter und weitere Miteigentümer eintragen und beenden. Eigner im Sinne von Liegeplatz und Rechnung bleibt der eingetragene Eigner.',
        ],
      },
      {
        id: 'hafen-vereinsboote', titel: 'Vereinsboote und Bootsleute', stichworte: ['vereinsboot', 'bootsmann', 'bootsleute', 'stellvertreter', 'jugend'],
        text: [
          'Beim Anlegen oder Bearbeiten eines Bootes macht „Vereinsboot“ den Verein zum Eigner. Für Vereinsboote entsteht keine Liegeplatzrechnung; in Bootsliste und PDF stehen die Bootsleute als Ansprechpartner. In der Liste „Boote“ filtert „nur Vereinsboote“.',
          'Auf der Bootsseite trägt der Hafenwart unter „Bootsleute“ Bootsmann oder Stellvertretung mit Startdatum ein und beendet die Zuordnung mit „beenden“. Wechsel stehen in der Historie des Bootes und des Mitglieds.',
          'Bootsleute dürfen die Bootsdaten ihres Bootes ändern und Schadensmeldungen bearbeiten; Eigner und Liegeplatz bleiben beim Hafenwart. Ihre Boote finden sie unter „Profil → Boote & Plätze“.',
          'Einweisung: Wer in ein Vereinsboot eingewiesen ist, ist dessen Mitverwalter – mit denselben Rechten wie die Bootsleute (Bootsdaten, Logbuch, Ein- und Aussteigen auch bei Beschränkung auf Verwalter, Mitfahrer eintragen). Bootsmann, Stellvertretung und Hafenwart tragen unter „Bootsleute“ mit „Einweisung eintragen“ ein, wer wann von wem eingewiesen wurde (Einweiser: man selbst oder eine andere Person). Das steht in der Liste „Eingewiesen“ sowie in der Historie des Bootes und des Mitglieds; „beenden“ nimmt die Rechte wieder weg.',
        ],
      },
      {
        id: 'boote-charter', titel: 'Charter & Mitfahrt', stichworte: ['charter', 'mitfahrt', 'mitsegeln', 'vereinsfremd', 'fremdboot', 'anlegen'],
        text: [
          'Vereinsfremde Boote – gechartert oder zum Mitsegeln – stehen mit dem Zeichen „Charter“ in der normalen Bootsliste; oft genutzte findest du über die Suche wieder. Neu anlegen: oben auf „[+] Boot anlegen“ tippen, „Charter / vereinsfremd“, Name genügt. Wer anlegt, wird Verwalter des Bootes. Verwalter und wer gerade an Bord ist pflegen Bootsdaten und Bilder und tragen weitere Verwalter ein. Für Liegeplätze, Rechnungen und Haftpflicht zählen diese Boote nicht.',
        ],
      },
      {
        id: 'boote-bord', titel: 'An Bord: Ein- und Aussteigen, Mitfahrer', stichworte: ['an bord', 'einsteigen', 'aussteigen', 'mitfahrer', 'gast', 'crew', 'törn', 'position'],
        text: [
          'Auf der Seite jedes Bootes zeigt „An Bord“, wer gerade auf dem Boot ist. Mit „Einsteigen“ gehst du an Bord, mit „Aussteigen“ wieder von Bord. Der Zeitpunkt ist änderbar (leer = jetzt), mit [P] 📍 kommt deine aktuelle Position dazu. Beides steht im Logbuch des Bootes („An Bord“). Du kannst immer nur auf einem Boot zugleich sein. Solange du an Bord bist, steht das Boot auch ganz oben in der Übersicht – dort steigst du ebenso aus.',
          'Solange du an Bord bist, siehst du das Boot und schreibst Logbuch – auch bei Vereinsbooten und Booten anderer Mitglieder. Bei Charterbooten pflegst du dann auch Bootsdaten und Bilder.',
          'Bootsverwalter (Eigner, Verwalter, Miteigentümer, Bootsleute) tragen mit „Mitfahrer eintragen“ Vereinsmitglieder oder Gäste (freier Name) ein und bringen sie mit „von Bord“ wieder herunter. In den Bootsdaten („Bearbeiten“) legst du unter „Ein- und Aussteigen“ fest: „nur durch Verwalter“ (andere Mitglieder können nicht selbst einsteigen), „frei für alle“ oder „nicht anbieten“ (keine Bordliste, auch kein „an Bord“ im Chat).',
          'Fahrt Ende: Fahrer (Eigner, Verwalter, Miteigentümer, Bootsleute, Eingewiesene) beenden mit „Fahrt Ende“ die Fahrt – alle an Bord steigen zugleich aus, mit einem gemeinsamen Logbucheintrag. Steigt ein Fahrer selbst aus, während noch andere an Bord sind, fragt die App: „Fahrt Ende – alle von Bord“ oder „Nur ich von Bord“.',
          'Im Chat: Ist [B] mit einem Boot gewählt, steht daneben „an Bord“ – ein Tipp geht an Bord (mit Position, wenn [P] an ist), „✓ an Bord“ heißt, du bist an Bord; erneut tippen steigt aus.',
        ],
      },
      {
        id: 'boote-strecke', titel: 'Strecke aufzeichnen, Ankerwache und Boote auf der Karte', stichworte: ['gps', 'tracker', 'tracking', 'aufzeichnen', 'aufzeichnung', 'strecke', 'track', 'seemeilen', 'anker', 'ankerwache', 'ankeralarm', 'alarm', 'slippen', 'position', 'freigabe', 'ais', 'karte', 'boote', 'fahrten', 'fahrt', 'zeitraum', 'saison', 'knoten', 'fahrtenbuch'],
        text: [
          'In der Android-App steht unter „An Bord“ (auf der Startseite und auf der Bootsseite), solange du an Bord bist: „📡 Aufzeichnen“ und „⚓ Ankerwache“. Beides läuft auch mit gesperrtem Handy weiter; solange es aktiv ist, zeigt Android die Mitteilung „An Bord“. Im Browser gibt es beides nicht.',
          'Aufzeichnen: Das Handy speichert die Position (alle 10 m bzw. jede Minute) und sendet sie alle 30 Sekunden an den Verein; ohne Netz bleiben die Punkte auf dem Handy und gehen später raus. Die Aufzeichnung endet mit „Aufzeichnung beenden“, beim Aussteigen oder bei „Fahrt Ende“. Aufzeichnen geht nur, wenn das Boot die Position freigegeben hat – in den Bootsdaten unter „Position im Verein“: aus (keine Aufzeichnung), privat (sehen nur Eigner, Bootsverwalter, Bootsleute und wer an Bord ist) oder öffentlich (sehen alle Mitglieder). Sind mehrere an Bord, reicht ein Handy.',
          'Ankerwache: „Ankerwache“ → Radius eingeben (etwa Kettenlänge plus Bootslänge) → „Anker hier setzen“ – der Ankerplatz ist die aktuelle Position. Verlässt das Boot den Kreis (dreimal hintereinander, abzüglich der GPS-Ungenauigkeit), klingelt das Handy in Wecker-Lautstärke und vibriert, bis du „Alarm aus“ tippst; ist das Boot danach noch draußen, kommt der Alarm nach 2 Minuten wieder. Fällt das GPS 2 Minuten aus, gibt es eine Warnung. Die Ankerwache bleibt nur auf dem Handy und braucht kein Netz. Tipp: Handy laden, Energiesparen für die App ausschalten (Einstellungen → Apps → Verein → Akku → „Nicht eingeschränkt“).',
          'Auf der Karte (Tidenkalender & Wetter → Karte → Ebenen) zeigt „Boote“ die letzte Position: „eigenes Boot“ (Boote, die du verwaltest oder auf denen du bist), ein einzelnes freigegebenes Boot oder „alle Boote“. „Strecke“ zeichnet die Linie von heute, eines Zeitraums (von–bis) oder gesamt; unter der Karte stehen je Boot die Seemeilen der gewählten Strecke, heute und gesamt, wann die letzte Position kam und wer an Bord ist – ein Klick springt hin. Ist die Position älter als 30 Minuten, ist das Boot grau. Die Ankerwache steht als gestrichelter Kreis ⚓ auf der Karte. Später kommt AIS als zweite Quelle für die Position dazu.',
          'Fahrten: Auf der Bootsseite listet „Fahrten“ jede aufgezeichnete Fahrt (Einsteigen bis Aussteigen) mit Tag, Uhrzeit, Seemeilen, Fahrzeit, Durchschnitts- und Höchstfahrt in Knoten und wer an Bord war; oben die Summe für den Zeitraum (7 Tage, Monat, Saison 1. April bis 31. Oktober, Jahr oder von–bis). Tippen auf eine Fahrt zeigt ihre Strecke auf der Karte; „Fahrt ausblenden“ unter der Karte kehrt zur normalen Auswahl zurück. Ist die Position nur privat freigegeben, sieht ein Mitfahrer nur die Fahrten, bei denen er an Bord war.',
          'Datenpunkte: Unterwegs entsteht etwa alle 15 m ein Punkt der Strecke. Liegt das Boot (näher als 15 m bzw. die GPS-Genauigkeit am letzten Punkt), entsteht kein neuer Punkt – der letzte bekommt eine Liegezeit (auf der Karte ein gefüllter Punkt). Liegezeiten und GPS-Zittern im Liegen zählen weder zur Strecke noch zur Fahrzeit. Antippen eines Punktes oder der Linie zeigt darüber die Uhrzeit (bei Liegezeit von–bis, zwischen zwei Punkten geschätzt mit „ca.“) und darunter das Datum.',
          'Logbuch: Beim Aussteigen schreibt der Verein für den, der aufgezeichnet hat, einen Logbucheintrag „📡 Fahrt“ mit Zeit, Seemeilen, Fahrzeit, Schnitt, Höchstfahrt und wer mit an Bord war – privat oder öffentlich wie deine anderen Logbucheinträge (Einstellung im Profil). Kommen danach noch Punkte vom Handy (ohne Netz gesammelt), wird der Eintrag nachgeführt, solange du ihn nicht selbst bearbeitet hast.',
        ],
      },
      {
        id: 'boote-regatta', titel: 'Yardstick und Polardiagramm', stichworte: ['yardstick', 'regatta', 'polare', 'polardiagramm', 'twa', 'tws', 'geschwindigkeit'],
        text: [
          'In den Bootsdaten („Bearbeiten“, Abschnitt „Regatta“) stehen die Yardstickzahl und ihre Quelle, z. B. „DSV-Liste 2026“. Sie erscheint in den Bootsdaten, in der Bootsakte und Änderungen stehen in der Historie.',
          'Das Polardiagramm zeigt, wie schnell das Boot bei welchem Windwinkel (TWA) und welcher Windstärke (TWS) segelt – je Windstärke eine Kurve, Wind von oben. „Tabelle“ zeigt die Zahlen. Bootsverwalter tragen es mit „Polare eintragen“ bzw. „Bearbeiten“ ein: Tabelle einfügen (z. B. aus Excel) oder eine Datei der Navigationsprogramme laden (CSV/POL/TXT, etwa aus Expedition, OpenCPN oder qtVlm). Erste Zeile die Windgeschwindigkeiten in Knoten, darunter je Windwinkel eine Zeile mit den Bootsgeschwindigkeiten; Semikolon, Tabulator oder Leerzeichen trennen, Dezimalkomma geht. Sehen kann es jedes Mitglied, das das Boot sieht.',
        ],
      },
      {
        id: 'boote-reservierung', titel: 'Boot reservieren', stichworte: ['reservierung', 'reservieren', 'reservierbar', 'vereinsboot', 'mitverwalter', 'buchen', 'stornieren', 'tide', 'hochwasser', 'niedrigwasser'],
        text: [
          'Ob ein Boot reserviert werden kann, wird für jedes Boot einzeln festgelegt: unter „Bearbeiten“ das Häkchen „Reservierbar“. Erst dann erscheint auf der Bootsseite die Karte „Reservierungen“.',
          'Vereinsboot: Die Karte zeigt allen Mitgliedern, wann das Boot vergeben ist. Reservieren können die Bootsleute des Bootes einschließlich der Eingewiesenen. Privates oder vereinsfremdes Boot: Reservieren können der Eigner und die Mit-Verwalter (Bootsverwalter, Miteigentümer, Crew) – für sich und füreinander; die Reservierungen sieht, wer das Boot sieht.',
          'Reserviert wird mit „Reservieren“, Beginn und Ende sowie einer Bemerkung. Höchstens 14 Tage am Stück, bis Ende des nächsten Jahres; Reservierungen dürfen sich nicht überschneiden.',
          'Beim Anlegen stehen darunter Hoch- und Niedrigwasser für jeden Tag des Zeitraums – für den Hafen aus deinen Einstellungen, umschaltbar. Was in die Reservierung fällt, ist hervorgehoben.',
          'Beim Vereinsboot reservieren Bootsmann, Stellvertretung und Boote-Bearbeiter auch für andere Berechtigte und stornieren jede Reservierung; alle anderen stornieren ihre eigenen. Beim privaten Boot stornieren Eigner und Mit-Verwalter jede Reservierung. Anlegen und Stornieren stehen in der Historie des Bootes.',
        ],
      },
      {
        id: 'boote-logbuch', titel: 'Logbuch', stichworte: ['logbuch', 'eintrag', 'privat', 'öffentlich', 'foto', 'position', 'gps', 'zeitpunkt', 'bearbeiten'],
        text: [
          'Logbuch: Im [K] bzw. unter „Historie & Kommentare“ „Logbuch“ wählen – eigener Eintrag mit Text und optional Foto oder PDF. Neue Einträge sind zunächst privat (nur du siehst sie; änderbar im Profil unter Einstellungen). Mit „öffentlich machen“ sehen ihn alle, die das Boot sehen, und er erscheint im Chat unter „Logbuch [L]“; „privat stellen“ nimmt ihn wieder heraus.',
          'Foto im Logbuch: Aufnahmezeit und GPS-Position werden aus dem Foto gelesen und zum Übernehmen angeboten (Häkchen; abwählbar). Übernommen stehen sie am Eintrag – die Position mit Link zur Karte – und in der Bootsakte. Das gespeicherte Foto selbst enthält keine Ortsdaten mehr. Fehlen die Angaben, hat das Handy sie nicht gespeichert oder beim Auswählen entfernt (iPhone: beim Auswählen unter „Optionen“ „Ort“ einschalten).',
          'Ohne Foto (oder wenn das Foto keine Position hat): „📍 Aktuelle Position übernehmen“ fragt den Standort des Handys ab. Beim ersten Mal fragt der Browser, ob die Seite den Standort verwenden darf; abgelehnt lässt sich das in den Browser-Einstellungen für die Seite ändern. Die Position steht dann wie beim Foto am Eintrag; „entfernen“ verwirft sie vor dem Eintragen.',
          'Zeitpunkt: Leer bleibt „jetzt“; für nachgetragene Einträge Datum und Uhrzeit wählen (bei einem Foto mit Aufnahmezeit per Klick übernehmen). Eigene Logbucheinträge lassen sich später mit „bearbeiten“ ändern – Text und Zeitpunkt; am Eintrag steht dann „(bearbeitet)“, die ursprüngliche Eintragszeit bleibt gespeichert.',
          'Ohne Netz: Der Eintrag bleibt mit Foto, Position und Zeitpunkt auf dem Gerät und wird gesendet, sobald wieder Netz da ist (siehe „Ohne Netz“ unter Erste Schritte).',
          'Aus dem Chat: [B] ⛵ über dem Eingabefeld schreibt die Nachricht zusätzlich als privaten Eintrag ins Logbuch deines Bootes, [P] 📍 hängt die aktuelle Position an (siehe Hilfe zum Chat).',
        ],
      },
      {
        id: 'hafen-schaden', titel: 'Schadensmeldungen', stichworte: ['schaden', 'defekt', 'kaputt', 'reparatur', 'status', 'erledigt'],
        text: [
          'Schäden: Jede Schadensmeldung ist ein Logbucheintrag. Im Logbuch „⚠ als Schaden melden“ anhaken – der Eintrag (gern mit Foto) erscheint dann zusätzlich unter „Schadensmeldungen“ am Boot, ist bei Vereins- und Charterbooten öffentlich (auch im Chat „Logbuch [L]“), bei Privatbooten ein privater Eintrag, und lässt sich nicht löschen, nur bearbeiten. Auch „Schaden melden“ am Boot legt einen solchen Logbucheintrag an.',
          'Auf der Bootsseite meldet „Schaden melden“ einen Schaden mit kurzer Bezeichnung und Beschreibung. Der Status ist zuerst „offen“; Bootsleute und Hafenwart setzen ihn mit „Status ändern“ auf „in Arbeit“ oder „erledigt“, auf Wunsch mit Bemerkung.',
          'Meldung und jeder Statuswechsel stehen in der Historie. Offene Schäden sind in der Bootsliste mit ⚠ markiert.',
          'Vereinsboote: Jedes Mitglied kann einen Schaden melden – auch ohne Zugriff auf die übrigen Bootsdaten steht auf der Seite des Vereinsbootes „Schaden melden“.',
        ],
      },
      {
        id: 'hafen-bilder', titel: 'Bilder vom Boot', stichworte: ['foto', 'bild', 'boot', 'hochladen', 'titelbild', 'hauptbild'],
        text: [
          'Auf der Bootsseite gibt es bis zu 12 Bilder; eins ist das Hauptbild. Bilder des eigenen Bootes lädt der Eigner hoch, bei Vereinsbooten die Bootsleute sowie Vorstand, Admin und Geschäftsstelle (Recht „Bilder pflegen“).',
          'Ein Klick vergrößert das Bild (Pfeiltasten blättern). Über „Text“ gibst du eine Bildunterschrift ein, „Als Hauptbild“ macht es zum Titelbild. Die Bilder werden beim Hochladen verkleinert, Ortsdaten entfernt.',
        ],
      },
      {
        id: 'boote-haftpflicht', titel: 'Haftpflicht-Nachweis', stichworte: ['haftpflicht', 'versicherung', 'police', 'nachweis', 'verifiziert', 'erinnerung', 'gültig', 'abgelaufen'],
        text: [
          'Auf der Seite deines Bootes steht der Abschnitt „Haftpflicht“. Mit „Police hochladen“ wählst du ein Foto oder einen Scan (JPEG, PNG oder PDF) und trägst Versicherer, Policennummer und – wenn bekannt – „gültig bis“ ein. Fotos werden vor dem Hochladen verkleinert, Ortsdaten entfernt. Den Nachweis sehen nur du, der Hafenwart, Vorstand, Geschäftsstelle und Admin.',
          'Vorstand, Hafenwart, Geschäftsstelle und Admin prüfen den Nachweis: „Prüfen“ → „Gültig bis“ eintragen → „Verifiziert“, oder mit Begründung „Ablehnen“ (dann bitte neu hochladen). Jedes Jahr eine neue Police hochladen; frühere bleiben unter „Frühere Nachweise“ erhalten. Ungeprüfte Nachweise kannst du selbst zurückziehen.',
          'Unter Boote → „Haftpflicht der Lieger prüfen und erinnern“ (auch in der Verwaltung) stehen alle Hafenlieger (oder Winterlager) mit Stand: kein Nachweis, wartet auf Prüfung, abgelehnt, abgelaufen oder gültig bis. Der Filter zeigt z. B. „ohne gültigen Nachweis“ oder „läuft in 30 Tagen ab“. Boote ankreuzen oder „Alle ausstehenden auswählen“, dann per Chat (Direktnachricht von dir) oder Mail erinnern – mit Standardtext je nach Stand oder eigenem Text ({vorname} und {boot} werden ersetzt). Ohne Konto ist kein Chat möglich, ohne Mailadresse keine Mail. Wann zuletzt erinnert wurde, steht in der Liste und in der Bootshistorie.',
        ],
      },
    ],
  },
  {
    id: 'hafen',
    titel: 'Hafen & Halle',
    artikel: [
      {
        id: 'hafen-plaetze', titel: 'Plätze, Lageplan und Liste', stichworte: ['liegeplatz', 'steg', 'lageplan', 'winterlager', 'halle', 'stichtag', 'belegung', 'belegungsliste', 'pdf', 'drucken', 'frei', 'gesperrt'],
        text: [
          'Den Hafen sehen alle Mitglieder. Telefonnummern in der Belegungsliste und die Warteliste sieht nur, wer „Mitglieder lesen“ darf.',
          'Unter „Plätze“ siehst du Hafen und Winterlager als Lageplan oder Liste. Der Lageplan zeigt die Stege wie im Luftbild (abschaltbar über „wie Luftbild gedreht“); Boote erscheinen in Originallänge, rot umrandet, wenn ein Boot länger als der Platz ist. Mit − / + / „Einpassen“ zoomst du.',
          'Der „Stichtag“ bestimmt, welche Belegung angezeigt wird – so lässt sich auch die nächste Saison planen. Ein Klick auf einen Platz öffnet Details, Belegungshistorie und „Platz vergeben“.',
          '„Belegungsliste (PDF)“ druckt die Belegung von Hafen oder Winterlager/Halle zum Stichtag: „nur Liste“ (je Steg/Halle alle Plätze mit Boot, Eigner, Telefon, Zeitraum und Hinweisen wie „Boot länger als Platz“), „Liste mit Lageplan“ (vorne der Lageplan als Grafik) oder „nur Lageplan“. Hafen oder Winterlager wählst du vorher oben.',
          '„Neuer Platz“ legt einen Platz mit Steg/Bereich, Nummer, Platzart, Maßen, Wassertiefe, Strom und Wasser an (Recht „Hafen bearbeiten“).',
        ],
      },
      {
        id: 'hafen-warteliste', titel: 'Warteliste', stichworte: ['warteliste', 'platz', 'suche', 'wunsch'],
        text: [
          'In der „Warteliste“ stehen Mitglieder, die einen Platz suchen, mit Eingangsdatum und gewünschten Maßen. „Eintrag hinzufügen“ → Mitglied und Wunschmaße eintragen → „Aufnehmen“ setzt jemanden auf die Warteliste.',
        ],
      },
      {
        id: 'hafen-abrechnung', titel: 'Liegeplatz- und Winterlagerabrechnung', stichworte: ['abrechnung', 'tarif', 'liegegeld', 'rechnung', 'entwurf'],
        text: [
          'Unter „Abrechnung“ wählst du Jahr und Anlage (Hafen/Winterlager). Die Vorschau berechnet für jede Belegung den Betrag nach Tarif (Bootslänge, Zeitraum). Mit „Abrechnen“ entstehen Forderungen und Rechnungsentwürfe für alle offenen Zeilen, mit „abrechnen“ in einer Zeile nur für dieses Boot.',
          'Die Entwürfe prüfst und versendest du anschließend unter „Beiträge → Rechnungen“. Ein Klick auf den Status einer abgerechneten Zeile (z. B. „Entwurf“) öffnet die Rechnung als PDF.',
        ],
      },
    ],
  },
  {
    id: 'schluessel',
    titel: 'Schlüssel & Tore',
    artikel: [
      {
        id: 'schluessel-bestand', titel: 'Schlüssel und Chips', stichworte: ['schlüssel', 'chip', 'transponder', 'kombischlüssel', 'generalschlüssel', 'programmieren', 'ausgeben', 'rückgabe', 'verloren', 'pfand', 'bestand'],
        text: [
          'Unter „Schlüssel“ → „Schlüssel & Chips“ steht der ganze Bestand: jeder Schlüssel und jeder Chip mit Nummer, den Toren, die er öffnet, und bei wem er gerade ist. Ein Schlüssel oder Chip kann mehrere Tore öffnen (Kombi- oder Generalschlüssel); bei einem Chip heißt das „programmiert für“. Filtern lässt sich nach Tor und nach „ausgegeben“, „im Bestand“ oder „verloren / ausgemustert“.',
          '„Neuer Schlüssel / Chip“ legt ein Stück an: Art, Nummer (eindeutig, z. B. die eingravierte Nummer), optional eine Bezeichnung wie „Kombi Steg + Clubhaus“ und die Tore, die er öffnet. Wird ein Chip später umprogrammiert, ändert man auf seiner Seite unter „Programmieren / bearbeiten“ die Tore; ist er gerade ausgegeben, steht die Änderung auch in der Historie des Mitglieds.',
          'Ausgeben geht auf der Seite des Schlüssels („Ausgeben an …“) oder im Mitglied unter dem Reiter „Schlüssel“ mit „Schlüssel / Chip ausgeben“ – dort wählt man einen freien aus dem Bestand oder legt gleich einen neuen an. Ab, optional bis und eine Bemerkung (z. B. Pfand) werden eingetragen. „Zurücknehmen“ setzt den letzten Tag; der Schlüssel ist danach wieder im Bestand. „korrigieren“ und „löschen“ sind für Fehleingaben gedacht.',
          'Geht ein Schlüssel verloren, wird er unter „bearbeiten“ auf „verloren“ gesetzt (ausrangierte auf „ausgemustert“): Die Ausgabe endet damit, und er zählt nicht mehr als Zugang. Löschen lässt sich ein Schlüssel nur, solange er nie ausgegeben war.',
        ],
      },
      {
        id: 'schluessel-tore', titel: 'Tore und Zugang', stichworte: ['tor', 'zugang', 'pforte', 'steg', 'clubhaus', 'halle', 'stilllegen', 'ausgetreten'],
        text: [
          'Unter „Tore“ stehen alle Tore und Türen mit Schließanlage mit der Zahl der Mitglieder, die sie öffnen können, und der Schlüssel/Chips dafür. Ein Klick auf ein Tor zeigt, wer Zugang hat und über welchen Schlüssel, sowie die freien Schlüssel im Bestand, die es öffnen. Ist ein Mitglied ausgetreten und hat noch einen Schlüssel, weist das Tor darauf hin.',
          'Der Zugang eines Mitglieds ergibt sich allein aus den Schlüsseln und Chips, die es hat – im Mitglied unter „Schlüssel“ steht oben „Zugang zu: …“. Jedes Mitglied sieht seine eigenen Schlüssel unter Profil → „Schlüssel“.',
          'Ein Tor, das nicht mehr genutzt wird, wird unter „Tor bearbeiten“ stillgelegt; löschen lässt es sich nur, solange kein Schlüssel es öffnet. Verwalten dürfen zunächst Vorstand, Hafenwart, Geschäftsstelle und Admin (Rechte „Tore und Schlüssel sehen“ und „Schlüssel und Chips verwalten“).',
        ],
      },
    ],
  },
  {
    id: 'tiden',
    titel: 'Tidenkalender & Wetter',
    artikel: [
      {
        id: 'tiden-lesen', titel: 'Hoch- und Niedrigwasser nachsehen', stichworte: ['tide', 'gezeiten', 'hochwasser', 'niedrigwasser', 'hw', 'nw', 'pegel', 'revier', 'hafen', 'skn', 'seekartennull', 'mond', 'springtide', 'nipptide'],
        text: [
          'Oben wählst du in den beiden Auswahllisten das Revier (Weser, Jade und Ostfriesland, Ems, Elbe, Helgoland und Nordfriesland) und den Hafen. Die Seite merkt sich deinen Hafen. Mit ◀ ▶ blätterst du monatsweise, oder du wählst den Monat direkt in der Liste – vom letzten Monat bis rund vier Monate voraus; „PDF“ erzeugt den Monat zum Ausdrucken. Erklärungen zu Höhenbezug und Quellen stehen unter dem Kalender.',
          'Je Tag stehen Hoch- (HW) und Niedrigwasser (NW) mit Uhrzeit und Höhe in Metern über Seekartennull (SKN) – dem Bezug der Seekarte: Wassertiefe laut Karte plus Höhe = Wassertiefe zu diesem Zeitpunkt. Zum Vergleich stehen oben das mittlere Hoch- und Niedrigwasser des Hafens. In der Spalte „Mond“ siehst du Voll- und Neumond; ein bis zwei Tage danach ist Springtide (großer Tidenhub), nach den Vierteln Nipptide.',
          'Für die nächsten rund sechs Tage kommen die Werte aus der amtlichen Vorausberechnung des Bundesamts für Seeschifffahrt und Hydrographie (BSH); weicht die aktuelle Wasserstandsvorhersage wegen Wind ab, steht sie rot darunter („Vorhersage …“). Darüber steht der Vorhersagetext des BSH.',
          'Werte mit * hat die Vereinsverwaltung selbst berechnet (harmonische Analyse der Messwerte bzw. der gesammelten BSH-Vorausberechnung, täglich am BSH abgeglichen). Sie sind nicht amtlich: in den ersten Tagen meist 10–20 Minuten, zeitweise bis 40 Minuten und einige Dezimeter daneben, Wind kommt hinzu. Mehr als zwei Monate voraus (Jahreskalender, „Jahr“ als PDF) sind Abweichungen bis etwa 45 Minuten möglich, weil jahreszeitliche Schwankungen im Modell fehlen. Zur Navigation gelten die Gezeitentafeln und Vorhersagen des BSH.',
          'Bremen (Weserwehr) führt das BSH nicht. Dort rechnet die Vereinsverwaltung allein aus den Messwerten von PEGELONLINE und gleicht am BSH-Pegel Wilhelm-Kaisen-Brücke ab, der nur gut drei Kilometer entfernt liegt.',
          'Werte mit ≈ sind nur eine Näherung aus dem Mondlauf – so, wie man Gezeiten früher aus dem Mondkalender bestimmt hat: Hochwasser kommt eine feste Zeit (die Hafenzeit) nach dem Durchgang des Mondes durch den Meridian, dazu Springtide nach Voll- und Neumond, Nipptide nach den Vierteln, außerdem Mondentfernung und -höhe. Die Hafenzeit gleicht die Vereinsverwaltung an der BSH-Vorhersage ab. Das gilt für Häfen ohne eigene Messwerte (Harlesiel, Bensersiel, Wyk) nach den Tagen der BSH-Vorhersage. Meist liegen die Werte auf 15 Minuten und 15 cm richtig, vereinzelt bis eine Stunde und einen halben Meter daneben.',
        ],
      },
      {
        id: 'tiden-verlauf', titel: 'Tagesverlauf als Grafik', stichworte: ['tide', 'kurve', 'grafik', 'tagesverlauf', 'wasserstand', 'sonnenaufgang', 'sonnenuntergang', 'messung'],
        text: [
          'Mit „Tagesverlauf“ oben links wechselst du von der Tabelle zur Grafik; ein Klick auf einen Tag in der Tabelle öffnet direkt dessen Verlauf. Mit ◀ ▶ blätterst du tageweise; über das Datumsfeld wählst du einen Tag direkt im Kalender.',
          'Die blaue Linie ist der vorausberechnete Wasserstand: durchgezogen die Kurve des BSH, gestrichelt die eigene Berechnung (dort zwischen Hoch- und Niedrigwasser interpoliert). Orange ist die Vorhersage des BSH mit Windeinfluss, grün der gemessene Wasserstand (gestern und heute). Die gepunkteten Linien zeigen mittleres Hoch- und Niedrigwasser, grau hinterlegt ist die Nacht.',
          'Fährst du mit der Maus über die Grafik (oder tippst darauf), siehst du die Werte zu jeder Uhrzeit im 10-Minuten-Raster; mit der Tastatur geht das über die Pfeiltasten.',
        ],
      },
      {
        id: 'tiden-wetter', titel: 'Wettervorhersage zu den Tiden', stichworte: ['wetter', 'vorhersage', 'dwd', 'mosmix', 'wind', 'böen', 'beaufort', 'bft', 'knoten', 'temperatur', 'regen', 'niederschlag', 'symbol'],
        text: [
          'Für heute und die nächsten rund neun Tage steht in der Tabelle neben dem Tag das Wetter: ein Symbol (sonnig, heiter, wolkig, bedeckt, Nebel, Sprühregen, Regen, Schauer, Gewitter, Schnee, Schneeregen), die höchste und tiefste Temperatur des Tages, die Niederschlagsmenge in mm (mit der Wahrscheinlichkeit für Niederschlag tagsüber) und der Wind. Auf dem Handy steht das Wetter kompakt unter dem Datum.',
          'Beim Wind steht die mittlere Stärke tagsüber (6–21 Uhr) in Beaufort, dahinter in Knoten und die stärkste Böe des Tages in Knoten. Der Pfeil zeigt, wohin der Wind weht; die Buchstaben (z. B. SW) sagen, woher er kommt. Fährst du mit der Maus über das Wetter, siehst du alles ausgeschrieben.',
          'Ein Klick auf das Wetter eines Tages klappt die Werte alle drei Stunden auf (Symbol, Temperatur, Niederschlag, Wind und Böen); im Tagesverlauf stehen sie unter der Grafik.',
          'Die Daten stammen aus der Stationsvorhersage MOSMIX des Deutschen Wetterdienstes (Quelle: Deutscher Wetterdienst) für die Wetterstation, die dem Hafen am nächsten liegt – sie steht unter dem Kalender. Die Vorhersage wird viermal täglich neu gerechnet und von der Vereinsverwaltung stündlich geholt. Ist der DWD gerade nicht erreichbar, siehst du die Tiden trotzdem, mit dem Hinweis „Wettervorhersage derzeit nicht verfügbar“. Für Törns gelten zusätzlich Seewetterbericht und Warnungen des DWD.',
        ],
      },
    ],
  },
  {
    id: 'karte',
    titel: 'Karte',
    artikel: [
      {
        id: 'karte-uebersicht', titel: 'Karte: Häfen, Wetter, markierte Orte, Seezeichen, Wind und Strömung', stichworte: ['karte', 'marina', 'sportboothafen', 'hafenbecken', 'fluss', 'kanal', 'schleuse', 'ukw', 'betriebszeiten', 'elwis', 'farbpunkte', 'maßstab', 'distanzkreis', 'entfernung', 'seemeilen', 'kilometer', 'ort markieren', 'markierung', 'bewertung', 'sterne', 'ankerplatz', 'marina', 'gaststätte', 'bucht', 'strand', 'seekarte', 'revier', 'nordsee', 'ostsee', 'deutsche bucht', 'wind', 'wetter', 'chat', 'position', 'seezeichen', 'leuchtturm', 'tonne', 'bake', 'kennung', 'toppzeichen', 'strömung', 'strom', 'gezeitenstrom', 'windpfeile', 'beaufort', 'ebenen', 'zoom'],
        text: [
          'Der Menüpunkt „Karte“ (nach „Tiden & Wetter“) zeigt alle Häfen mit Tidenauskunft auf einer Seekarte vom IJsselmeer bis Stockholm: Nordseeküste der Niederlande und Deutschlands, Dänemark mit Skagerrak und Kattegat, westliche und mittlere Ostsee bis zu den Stockholmer Schären. Häfen mit Tidenauskunft gibt es weiterhin nur an der deutschen Küste. Befahrbare Binnenseen hinter Deichen und Schleusen (IJsselmeer, Markermeer und Randmeren, friesische Seen, Steinhuder Meer, Müritz, Schweriner See, Mälaren, Vänern, Vättern …) sind auf jeder Zoomstufe Wasser. Nach einer Erweiterung des Gebiets lädt der Server Flüsse, Seen und Seezeichen einmal neu (einige Minuten); danach die Seite neu laden. Verschieben mit Maus oder Finger, zoomen mit dem Mausrad, mit zwei Fingern, per Doppelklick bzw. zweimal kurz Antippen (eine Stufe hinein) oder mit + und −; ⤢ zeigt wieder das ganze Revier. Marken muss man nicht genau treffen: Mit der Maus wird das nächste Element in der Nähe des Zeigers rot umkreist und mit Namen angezeigt, ein Klick wählt es. Mit dem Finger wählt ein Tipp das nächste Element im Umkreis von etwa einer Fingerbreite. Die Karte merkt sich den Ausschnitt.',
          'Jeder Hafen ist ein Punkt mit Namen. Der oben in der Auswahl gewählte Hafen ist hervorgehoben: größerer roter Punkt mit Hof, Name auf hellem Grund und immer mit Einzelheiten. Ein Klick auf einen Hafen der Karte wählt ihn auch oben aus – „Tabelle“ und „Tagesverlauf“ zeigen dann diesen Hafen, die Karte bleibt offen. Wo Platz ist (beim Hineinzoomen immer mehr), stehen daneben das Wetter der nächsten Stunden (Symbol), der Wind (Pfeil in Zugrichtung, Zahl in Beaufort) und eine kleine Kurve des Wasserstands der nächsten 24 Stunden – dunkler Punkt Hochwasser, heller Niedrigwasser, links die rote Linie „jetzt“. Ein Klick auf einen Hafen zeigt den Wasserstand jetzt (steigend oder fallend), das nächste Hoch- und Niedrigwasser, die Kurve mit Uhrzeiten, das Wetter mit Wind und Böen sowie Knöpfe zu „Tabelle“ und „Tagesverlauf“ dieses Hafens.',
          'Schwarze Kreise mit einer Zahl sind Chat-Nachrichten mit Ortsangabe (📍 eigene Position oder Position aus dem Foto) aus Kanälen, die du lesen darfst – nur aus den letzten drei Wochen und nur aus Kanälen, die du unter „Kanäle wählen“ eingeblendet hast. Liegen mehrere nah beieinander, zählt die Zahl sie zusammen. Je älter die neueste Nachricht, desto blasser der Kreis: heute kräftig, gestern 80 %, dann immer blasser, nach 21 Tagen verschwunden. Ein Klick öffnet die Nachricht im Chat; bei mehreren erscheint erst eine Liste. Über „Chat-Nachrichten mit Ort“ blendest du sie aus.',
          '„📍 Zu mir“ zeigt deine Position (GPS des Geräts) als blauen Punkt – mit hellblauem Kreis für die Genauigkeit und in Fahrt mit einem Pfeil in Kursrichtung – und springt dorthin; unter „Ebenen“ schaltet „Eigene Position (GPS)“ sie ein und aus. Die Position bleibt auf dem Gerät und wird nicht gesendet. Ohne Netz zeigt die Karte die zuletzt angesehenen Ausschnitte und Daten.',
          'Über der Karte schaltest du Ebenen ein und aus (auf dem Handy unter „Ebenen ▾“); die Karte merkt sich die Auswahl. „Tidenhäfen“ blendet die Hafenpunkte mit Hoch- und Niedrigwasser aus und ein. „OpenSeaMap komplett“ legt die vollständige Seekarten-Ebene von OpenSeaMap über die Karte (alle Seezeichen mit Leuchtfeuer-Sektoren, Hafen- und Liegeplatzsymbole usw., als Bild – antippen geht dort nicht); dazu am besten die eigene Ebene „Seezeichen“ auf „aus“ stellen, sonst stehen die Tonnen doppelt. Die Bilder holt die Vereinsverwaltung selbst und hält sie vor – dein Gerät spricht OpenSeaMap nicht direkt an. „Namen“ blendet die Beschriftungen aller Objekte (Häfen, Orte, Seezeichen samt Kennung, Schleusen, Marinas) aus; der Name erscheint dann beim Zeigen mit der Maus bzw. im Fenster, nur der gewählte Hafen bleibt beschriftet. „Seezeichen“ hat drei Stufen: aus, „Symbole“ oder „Farbpunkte“ – als Farbpunkte ist jedes Seezeichen ein kleiner Punkt in seiner Farbe (Tonnen und Baken rot, grün, gelb bzw. schwarz für Kardinal- und Gefahrenzeichen, Feuer in der Farbe ihres Lichts), übersichtlich bei vielen Tonnen, antippen zeigt ebenso die Kennung. „Symbole“ zeigt die Seezeichen aus OpenSeaMap wie in der Seekarte, aber ohne Blinken: Tonnen und Baken in Form und Farbe (z. B. rote Stumpftonne, grüne Spitztonne, schwarz-gelbe Kardinaltonne), darüber das Toppzeichen, bei befeuerten ein Lichtschein in der Farbe des Feuers; Leuchttürme als Stern, Feuerschiffe als kleiner Rumpf. Im Überblick stehen nur Leuchttürme und Feuerschiffe; beim Hineinzoomen kommen befeuerte Kardinal- und Ansteuerungstonnen, dann die übrigen befeuerten und schließlich alle Tonnen und Baken dazu – liegen Zeichen zu dicht, bleiben die wichtigeren. Tooltip bzw. Antippen zeigt Art, Name und Kennung (z. B. „Fl(2) G 9s“ = grünes Blitzfeuer in 2er-Gruppen, Wiederkehr 9 Sekunden), Farbe, Toppzeichen und Position.',
          '„Wind“ zeichnet an den Stationen des Deutschen Wetterdienstes an Nord- und Ostsee Pfeile in die Karte: Der Pfeil zeigt, wohin der Wind weht, je länger und dicker, desto stärker; die Zahl am Pfeilende ist die Windstärke in Beaufort, der Tooltip nennt Richtung, Knoten und Böen. „Strömung“ (nur, wenn der Verein eine Datenquelle eingerichtet hat) zeichnet ein Raster aus Pfeilen: wohin der Strom setzt, Länge nach Knoten, beim Hineinzoomen mit Zahl. Mit der Zeitauswahl („jetzt“, „+1 h“ … „+48 h“, ◀ ▶ in Stundenschritten) siehst du beide für spätere Zeitpunkte; die kleinen Tidenkurven an den Häfen und im Hafenfenster gehen mit (dunkler Strich = gewählter Zeitpunkt, rot gestrichelt = jetzt), und das Hafenfenster nennt den Wasserstand zu diesem Zeitpunkt. Eine kleine Legende oben links erklärt die eingeschalteten Ebenen; die Quellen stehen unten rechts.',
          'Laden: Strömung, Windmodelle und DWD-Wind lädt der Server im Hintergrund vor und hält sie aktuell – beim Öffnen der Karte sind sie meist sofort da. Nur direkt nach einem Neustart des Servers kann der erste Abruf ein bis zwei Minuten dauern; dann zeigt die Karte „wird geladen …“ mit einem Balken und Prozent und zeichnet die Pfeile, sobald sie da sind.',
          'Windpfeile: Unter „Ebenen“ wählst du, ob die Länge der Pfeile der Windstärke folgt („Länge nach Windstärke“, Vorgabe) oder alle gleich lang sind, und ob sie nach Windstärke eingefärbt werden („Farbe nach Windstärke“): fließend von grau (still) über blau und grün zu Gelb bei 6 Bft, dann orange und Rot bis Dunkelrot bei Orkan (12 Bft); die Legende zeigt die Farbskala.',
          'Winddrehung: Mit der Ebene „Winddrehung“ zeigt jeder Windpfeil schattierte Kreissektoren – je Stunde von jetzt bis zum gewählten Zeitpunkt einen Sektor von der Richtung zu Beginn zur Richtung am Ende der Stunde. Hell ist bald, schwarz ist kurz vor dem gewählten Zeitpunkt. So siehst du, wann und in welche Richtung der Wind dreht: Dreht er zum Beispiel von Ost über Nord und zurück auf Nordost, liegt der Pfeil am Ende im Fächer, und die Schattierung zeigt, wie weit er zwischendurch gedreht hat. Bei „jetzt“ gibt es keine Sektoren.',
          'Uhr: Die Ebene „Uhr“ blendet oben rechts eine analoge Uhr ein, die beim Vor- und Zurückschalten den dargestellten Zeitpunkt zeigt (deutsche Zeit, darunter Wochentag und Uhrzeit; nachts mit dunklem Zifferblatt).',
          'Wind auf Flüssen: Bei den Modellquellen gibt es auch Pfeile auf den breiten schiffbaren Flüssen und Kanälen (Elbe, Weser, Ems, Eider, Nord-Ostsee-Kanal …), etwa alle 10 km; der Tooltip nennt den Fluss. Die Werte gelten für 10 m Höhe in der Modellzelle – zwischen hohen Ufern, Deichen und Bäumen ist der Wind oft schwächer und böiger.',
          'Windquellen: Neben „Wind“ wählst du, woher der Wind kommt; in Klammern steht, wie fein die Quelle rechnet und wie weit sie vorhersagt, unter der Karte die Einzelheiten (Anbieter, Raster, wie oft neu gerechnet wird, bis wann). „DWD-Stationen (MOSMIX)“: Vorhersage des Deutschen Wetterdienstes nur an seinen Stationen (meist Küste und Inseln), an Messungen angepasst, bis +240 h. Wettermodelle als Raster über See: ICON-D2 (DWD, 2,2 km, gut 2 Tage), HARMONIE-AROME von KNMI und DMI (2–5,5 km, gut 2 Tage), ICON-EU (DWD, 7 km, knapp 5 Tage), ARPEGE (Météo-France, 11 km, knapp 4 Tage), ECMWF IFS (25 km, rund 15 Tage) und GFS (NOAA, rund 16 Tage) – die feinen Modelle treffen Küste und Böen besser, die groben reichen weiter. Die Karte zeigt jeweils jetzt bis +48 h.',
          'Eigene Vorhersage: „Eigene Mischung“ berechnet die Vereinsverwaltung selbst aus allen Modellen – Geschwindigkeit und Böen als gewichtetes Mittel (feine Modelle zählen mehr), die Richtung als Mittel der Windvektoren, dazu die Streuung zwischen den Modellen. Fährst du über einen Pfeil, steht dort z. B. „7 Modelle, Streuung ±1,1 kn und ±4°“. Liegen die Modelle weit auseinander (ab 5 kn oder 35°), ist der Pfeil blass und gestrichelt: Dort ist die Vorhersage unsicher, und es lohnt sich, die Einzelmodelle oder den Seewetterbericht anzusehen. Die Mischung ist keine amtliche Vorhersage.',
          'Orte markieren: Rechtsklick (am Handy: lange auf die Stelle drücken) – an Land oder auf See. Du gibst Namen und Kategorie an (Hafen, Marina, Ankerplatz, Strand & Bucht, Gaststätte) und wählst „persönlich / privat“ (nur du siehst den Ort) oder „für alle im Verein“. Die Lage kommt aus der angeklickten Stelle; mit „GPS-Position übernehmen“ nimmst du stattdessen deinen Standort, mit „Position aus Foto“ die Aufnahmeposition eines gewählten Fotos. Gleich dazu oder später schreibst du Einträge wie im Chat: Bewertung 0–5 Sterne, Langtext und bis zu 6 Fotos; mit einem deiner Boote steht der Eintrag außerdem (privat, mit Position und erstem Foto) im Logbuch des Bootes. Alle Einträge erscheinen im Chat unter „Orte [O]“.',
          'Die Ebene „Markierte Orte“ zeigt jeden Ort als Raute, gefärbt nach der Bewertung im Schnitt: grün 5 ★, hellgrün 4 ★, gelb 3 ★, orange 2 ★, rot 1 ★, schwarz 0 ★, grau ohne Bewertung (je Person zählt ihre neueste Bewertung). Private Orte haben einen gestrichelten Rand, ab Zoom 9 steht der Name daneben. Ein Klick öffnet den Ort mit allen Einträgen und Fotos; eigene Einträge änderst oder löschst du dort, eigene Orte bearbeitest du (Name, Kategorie, privat/öffentlich, GPS-Position). Hat schon jemand anderes an einem öffentlichen Ort geschrieben, bleibt er öffentlich. Die Moderation (Chat moderieren) darf öffentliche Orte und Einträge löschen.',
          'Flüsse und Kanäle: Die schiffbaren Wasserstraßen (Weser, Elbe, Ems, Hunte, Lesum, Nord-Ostsee-Kanal, Eider, Trave usw.) stehen als Wasserlinien in der Karte – aus OpenStreetMap, die Breite ist geschätzt. Beim Herauszoomen bleiben nur die breiten Wasserstraßen (Elbe, Weser, Ems, Nord-Ostsee-Kanal …), ab Zoom 9 alle schiffbaren. Die übrigen Flüsse und benannten Kanäle ohne Angaben zur Schifffahrt (Tiefs, Stadtkanäle, Entwässerung – meist nicht schiffbar) zeigt nur die Ebene „Kleine Gewässer“ (aus, gemerkt) ab Zoom 10 (z. B. Wümme, Oste, Este, Schwinge, Alster, Warnow), auch wenn OpenStreetMap für sie keine Angaben zur Schifffahrt hat – ob und womit sie befahrbar sind, bitte vorher selbst klären. So liegen auch die Tonnen auf den Flüssen im Wasser. Die Ebene „Schleusen“ zeigt ab Zoom 8 jede Schleuse als dunkles Quadrat; antippen zeigt UKW-Kanal, Betriebszeiten und Telefon, soweit bekannt. Wer Liegeplätze bearbeiten darf (Hafen), pflegt unter „Angaben pflegen“ die Angaben des Vereins mit Quelle und Prüfdatum – sie stehen dann vor den Daten aus OpenStreetMap. Vor der Fahrt Sperrungen und aktuelle Zeiten bei ELWIS prüfen. Ab Zoom 10 kommen Hafenbecken, Schleusenkammern und Flussufer als Wasserflächen dazu (auch Häfen hinter Schleusen wie in Bremerhaven); die Küste ist bis Zoom 12 in voller Genauigkeit gezeichnet, hineinzoomen geht bis 15.',
          'Marinas: Die Ebene „Marinas“ zeigt ab Zoom 9 die Sportboothäfen aus OpenStreetMap als blauen Anker. Antippen zeigt Liegeplätze, UKW-Kanal, Telefon und Website, soweit eingetragen. „Als Ort markieren“ legt daraus einen markierten Ort (Kategorie Marina, Name vorbelegt) an – für Bewertung, Einträge und Fotos. Liegt dort schon ein markierter Ort, steht seine Raute statt des Ankers in der Karte.',
          'Maßstab: Die Ebene „Maßstab (km und sm)“ zeigt unten rechts zwei Balken in Kilometern und Seemeilen – sie gelten für die Breite der Kartenmitte. Distanzkreise: Hafen, Seezeichen oder Ort antippen bzw. mit Rechtsklick (Handy: lange drücken) eine freie Stelle wählen und „◎ Distanzkreise“ tippen. Um den Punkt erscheinen beschriftete Ringe; über der Karte wechselst du zwischen Seemeilen und Kilometern oder entfernst sie. Der Ringabstand passt sich dem Zoom an. Legende und Quellenangaben stehen unter der Karte.',
          'Die Karte ist eine Übersicht, keine Seekarte zur Navigation: Seezeichen können in OpenSeaMap fehlen oder veraltet sein, Wind und Strömung sind Modellvorhersagen.',
          'Küsten und Wasserflächen stammen aus OpenStreetMap (Kartendaten © OpenStreetMap-Mitwirkende, ODbL). Die Vereinsverwaltung lädt sie einmalig selbst herunter und baut daraus die Karte; dein Browser holt nichts von fremden Servern. Direkt nach einer Neuinstallation steht kurz „Karte wird vorbereitet …“ – die Häfen siehst du trotzdem schon. Ebenso holt der Server die Seezeichen (einmal für das ganze Revier, danach alle 30 Tage), die Windvorhersage des DWD und die Strömung selbst und hält sie vor.',
        ],
      },
    ],
  },
  {
    id: 'arbeitsstunden',
    titel: 'Arbeitsstunden',
    artikel: [
      {
        id: 'stunden-meine', titel: 'Meine Stunden erfassen', stichworte: ['stunden', 'erfassen', 'soll', 'ist', 'nachweis'],
        text: [
          'Unter „Meine Stunden“ siehst du dein Soll (aus der Beitragsgruppe) und die geleisteten Stunden des Jahres. Stunden trägst du selbst mit Datum, Dauer und Tätigkeit ein; sie zählen, sobald sie bestätigt sind. Der Vorstand kann Stunden auch für andere erfassen (dann sofort bestätigt).',
          'Nicht geleistete Stunden werden am Jahresende mit dem Stundensatz der Beitragsgruppe abgerechnet.',
        ],
      },
      {
        id: 'stunden-dienste', titel: 'Arbeitsdienste', stichworte: ['arbeitsdienst', 'zusagen', 'absagen', 'einladen', 'teilnehmer'],
        text: [
          '„Arbeitsdienste“ sind geplante Einsätze (z. B. Slipptermin, Stegpflege). Mit „Zusagen“ trägst du dich ein, „Zusage zurückziehen“ nimmt das zurück. Nach dem Dienst werden die Stunden eingetragen und bestätigt.',
          'Wer einladen darf, legt Dienste an und lädt Mitglieder oder Gruppen ein; zu jedem Dienst gibt es einen Chat.',
        ],
      },
      {
        id: 'stunden-bestaetigen', titel: 'Stunden bestätigen', stichworte: ['bestätigen', 'ablehnen', 'übersicht', 'prüfen'],
        text: [
          'Mit dem Recht „Arbeitsstunden bestätigen“ siehst du offene Einträge und bestätigst oder lehnst sie ab („Alle bestätigen“ für alle sichtbaren). Die „Übersicht“ zeigt Soll und Ist aller Mitglieder.',
        ],
      },
      {
        id: 'stunden-zettel', titel: 'Stundenzettel zentral eingeben', stichworte: ['stundenzettel', 'zettel', 'geschäftsstelle', 'papier', 'liste', 'abtippen'],
        text: [
          'Papier-Stundenzettel (z. B. die Liste vom Arbeitsdienst oder vom Aushang) gibt die Geschäftsstelle zentral ein; das dürfen außerdem Vorstand und Admin (Recht „Stundenzettel zentral eingeben“, Berechtigungsgruppe „Geschäftsstelle“).',
          'Unter „Arbeitsstunden → Stundenzettel“ öffnet „+ Stundenzettel eingeben“ die Eingabe: oben Datum, Bezeichnung und auf Wunsch der Arbeitsdienst, darunter je Zeile Mitglied und Stunden. Schnell abtippen: Name oder Mitgliedsnummer eingeben, Enter, Stunden, Enter – schon steht der Cursor in der nächsten Zeile. Tätigkeit und Datum je Zeile nur ausfüllen, wenn sie vom Kopf abweichen. Strg+Enter speichert.',
          'Gespeicherte Stunden gelten sofort als bestätigt, zählen fürs Jahreskonto und stehen in der Historie des Mitglieds. Ein Zettel lässt sich später öffnen und korrigieren (Stunden, Mitglied, Zeilen hinzufügen oder entfernen) oder ganz löschen – auch das wird in der Historie vermerkt.',
          'Als PDF: „Liste <Jahr> (PDF)“ über der Zettel-Übersicht erzeugt alle Stundenzettel des gewählten Jahres mit ihren Zeilen und am Ende die Stunden je Mitglied – zum Abheften oder für die Kassenprüfung. Ein einzelner Zettel lässt sich in seiner Ansicht über „PDF“ ausgeben.',
          'Steht ein Mitglied zum gewählten Arbeitsdienst schon mit eingereichten Stunden im System, lehnt das Speichern die Zeile ab; diese Einreichung bitte unter „Zu prüfen“ bestätigen.',
        ],
      },
    ],
  },
  {
    id: 'beitraege',
    titel: 'Beiträge',
    artikel: [
      {
        id: 'beitraege-lauf', titel: 'Beitragslauf und Forderungen', stichworte: ['beitragslauf', 'jahresbeitrag', 'forderung', 'sollbuchung', 'stornieren', 'zahlung'],
        text: [
          'Der „Beitragslauf“ erzeugt für ein Jahr die Beitragsforderungen aller Mitglieder nach ihrer Beitragsgruppe. Erst „Vorschau“ ansehen, dann „Anlegen“. Mehrfaches Ausführen erzeugt keine doppelten Forderungen.',
          '„Einzelne Forderung“ erfasst eine sonstige Forderung für ein Mitglied (Zweck, Betrag). Einen Zahlungseingang buchst du, indem du die Forderung anklickst und „Zahlung buchen“ wählst (Betrag, Datum, Weg); „Stornieren“ hebt eine Forderung auf.',
          'Der Statusfilter „überfällig“ zeigt offene Forderungen, deren Fälligkeit verstrichen ist. Die Spalte „Rechnung / Mahnung“ zeigt, ob eine Forderung schon in einer Rechnung steht und welche Mahnstufe erreicht ist.',
          'Für einzelne Mitglieder geht es auch direkt am Mitglied unter „Beiträge → Einzeln abrechnen“.',
        ],
      },
      {
        id: 'beitraege-rechnungen', titel: 'Rechnungen prüfen und versenden', stichworte: ['rechnung', 'entwurf', 'geprüft', 'versenden', 'pdf', 'mail'],
        text: [
          'Unter „Rechnungen“ stehen die Rechnungen nach Status: Entwürfe, Geprüft, Versendet. „Entwürfe erzeugen“ fasst offene Forderungen je Mitglied zu Rechnungen zusammen.',
          'Jede Rechnung als PDF prüfen, dann „Als geprüft markieren“. „Ausgewählte versenden“ verschickt die Rechnungen per Mail mit PDF-Anhang; den Versand siehst du unter „Verwaltung → Postausgang“.',
        ],
      },
      {
        id: 'beitraege-lastschrift', titel: 'Rechnungen per SEPA-Lastschrift', stichworte: ['lastschrift', 'sepa', 'zahlweg', 'vorabankündigung', 'pre-notification', 'einzug', 'einzugsliste', 'csv', 'mandat', 'gläubiger-id', 'rücklastschrift', 'überweisung', 'pain.008', 'xml', 'lastschriftlauf'],
        text: [
          'Jede Rechnung hat einen Zahlweg. Beim Erzeugen (Beitragslauf mit Entwürfen, Liegeplatzabrechnung, Rechnung einzeln) gilt die Zahlungsweise des Mitglieds: mit aktivem Mandat Lastschrift, sonst Überweisung. In der Rechnungsliste steht bei Lastschrift das Kennzeichen „Lastschrift“, der Filter „alle Zahlwege“ grenzt ein. Bis zum Versand lässt sich der Zahlweg je Rechnung in der Vorschau umstellen; die Rechnung muss danach erneut geprüft werden.',
          'Bei Lastschrift ersetzt die Rechnung (PDF und Mail) die Bitte um Überweisung durch die SEPA-Vorabankündigung: Betrag, Einzugstag (die Fälligkeit: Rechnungsdatum plus Vorlauf aus „Verwaltung → Bankverbindung & SEPA“, mindestens 5 Tage), maskierte IBAN, Mandatsreferenz und Gläubiger-ID. Ist das Mandat beim Versand nicht mehr nutzbar (widerrufen, verfallen, Einmal-Mandat genutzt), geht die Rechnung als Überweisung hinaus – die Meldung nach dem Versand nennt die Anzahl.',
          'Unter „Rechnungen → Versendet“ erzeugt „Einzugsliste (CSV)“ die Lastschriften mit offenem Betrag, die bis zum gewählten Tag fällig sind (Kontoinhaber, IBAN, BIC, Betrag, Mandatsreferenz, Datum der Unterschrift, Fälligkeit, Sequenz FRST/RCUR/OOFF, Verwendungszweck) – zum Erfassen im Online-Banking. Die Liste enthält die vollständigen IBANs; sie erfordert „Beiträge bearbeiten“ und wird protokolliert. Bequemer ist der SEPA-Lastschriftlauf (nächster Artikel).',
          'Ohne Lastschriftlauf buchst du den Zahlungseingang wie gewohnt unter „Beiträge“ – bei Lastschrift-Rechnungen ist die Quelle „Lastschrift“ schon vorgewählt.',
        ],
      },
      {
        id: 'beitraege-sepa-lauf', titel: 'SEPA-Lastschriftlauf (pain.008)', stichworte: ['lastschriftlauf', 'pain.008', 'xml', 'sepa-datei', 'online-banking', 'einzug', 'frst', 'rcur', 'erstlastschrift', 'folgelastschrift', 'gebucht', 'stornieren', 'hibiscus'],
        text: [
          'Unter „Beiträge → Lastschrift“ wählst du „fällig bis“, siehst mit „Vorschau“ alle versendeten Lastschrift-Rechnungen mit nutzbarem Mandat, die noch in keinem Lauf sind, und legst mit „Lauf erstellen“ den Lastschriftlauf an. Der Einzugstag ist die Fälligkeit, frühestens aber der zweite Bankarbeitstag ab heute.',
          '„SEPA-Datei (XML)“ lädt die Datei im Format pain.008 herunter – sie wird im Online-Banking hochgeladen. Die Datei enthält je Sequenz (Erst-, Folge- oder Einmal-Lastschrift) und Einzugstag einen Sammler; Verwendungszweck ist Rechnungsnummer, Mitgliedsnummer und Inhalt, die Rechnungsnummer dient zugleich als Ende-zu-Ende-Referenz. Umlaute werden umgeschrieben (ä → ae). Das Herunterladen wird protokolliert.',
          'Status: „erstellt“ → „an Bank übergeben“ (vermerkt, dass die Datei eingereicht ist) → „gebucht“. „Als eingegangen buchen“ legt für jede Lastschrift die Zahlung (Quelle Lastschrift) an, vermerkt das Mandat als genutzt und macht aus der nächsten Lastschrift auf dasselbe Mandat eine Folgelastschrift. Eine Rechnung kommt nur einmal in einen Lauf; erst „Stornieren…“ (mit Grund, z. B. wenn die Bank die Datei abgelehnt hat) gibt sie für einen neuen Lauf frei.',
          'Die Test-Gläubiger-ID der Bundesbank (DE98ZZZ09999999999) erzeugt eine gültige Datei, die echte Banken aber ablehnen – die Seite warnt. Später kann ein Bankanschluss (Hibiscus) das Buchen und die Rücklastschriften automatisch übernehmen.',
        ],
      },
      {
        id: 'beitraege-ruecklastschrift', titel: 'Rücklastschrift erfassen', stichworte: ['rücklastschrift', 'rückgabe', 'geplatzt', 'widerspruch', 'deckung', 'am04', 'md06', 'ac04', 'gebühr', 'bankgebühr'],
        text: [
          'Kommt eine Lastschrift zurück, öffnest du den Lauf unter „Beiträge → Lastschrift“ (oder die Rechnung) und klickst bei der gebuchten Lastschrift „Rücklastschrift…“. Anzugeben sind Datum, Rückgabegrund (z. B. AM04 Deckung unzureichend, MD06 Widerspruch, AC04 Konto erloschen) und die weiterberechnete Bankgebühr (Vorschlag aus „Verwaltung → Bankverbindung & SEPA“).',
          'Die Zahlung wird als Gegenbuchung zurückgenommen: Die Rechnung ist wieder offen und erscheint im Mahnwesen. Die Gebühr wird eine eigene Forderung „Rücklastschriftgebühr“. Bei Gründen, nach denen das Mandat nicht mehr taugt (Konto erloschen oder gesperrt, kein Mandat, Widerspruch u. a.), wird das Mandat widerrufen und das Mitglied auf Überweisung gestellt.',
          'Mit dem Häkchen (Vorgabe an) geht eine freundliche Mail mit Betrag, Grund und Bankverbindung in den Postausgang. Ab zwei Rücklastschriften in 12 Monaten erscheint ein Hinweis am Mitglied.',
        ],
      },
      {
        id: 'beitraege-einzeln', titel: 'Rechnung oder Mahnung für ein Mitglied', stichworte: ['rechnung erzeugen', 'mahnung erzeugen', 'einzeln', 'forderung', 'mitglied'],
        text: [
          'Am Mitglied unter „Beiträge → Rechnungen & Mahnungen“: „Rechnung erzeugen“ nimmt alle offenen, noch nicht abgerechneten Forderungen in einen Rechnungsentwurf (je Jahr und Art); „Mahnung erzeugen“ erstellt einen Mahnvorschlag über alle überfälligen Posten.',
          'Entwürfe und Vorschläge kannst du dort direkt ansehen, als geprüft markieren und versenden. Für eine einzelne Forderung gibt es dieselben Knöpfe in der Forderungstabelle bzw. unter „Beiträge“ beim Aufklappen einer Forderung.',
        ],
      },
      {
        id: 'beitraege-mahnwesen', titel: 'Mahnlauf und Mahnungen', stichworte: ['mahnung', 'mahnlauf', 'zahlungserinnerung', 'mahngebühr', 'überfällig', 'frist', 'mahnstufe'],
        text: [
          'Unter „Beiträge → Mahnungen“ sucht der „Mahnlauf“ überfällige, offene Forderungen und schlägt je Mitglied die nächste Stufe vor: Zahlungserinnerung (ohne Gebühr), 1. Mahnung, 2. Mahnung. Zwischen den Stufen liegt ein Mindestabstand; Forderungen aus noch nicht versendeten Rechnungsentwürfen werden nicht gemahnt.',
          'Erst „Vorschau“, dann „Mahnvorschläge erzeugen“. Jeden Vorschlag als PDF prüfen („Geprüft & weiter“) oder verwerfen, danach versenden: per Mail mit PDF-Anhang, ohne Mailadresse als Druckdatei für die Post.',
          'Beim Versand werden Datum, Zahlungsfrist und Gebühr festgeschrieben; eine Mahngebühr wird als eigene Forderung angelegt. Inzwischen bezahlte Posten fallen automatisch heraus. Jede versendete Mahnung steht in der Historie des Mitglieds.',
        ],
      },
    ],
  },
  {
    id: 'kassenbuch',
    titel: 'Kassenbuch',
    artikel: [
      {
        id: 'kassenbuch-buchen', titel: 'Kassenbuch der Barkasse führen', stichworte: ['kasse', 'barkasse', 'kassenbuch', 'bargeld', 'einnahme', 'ausgabe', 'buchung', 'saldo', 'anfangsbestand', 'vortrag', 'beleg', 'kassenwart', 'gobd', 'getränke', 'spende'],
        text: [
          'Das Kassenbuch ist ein Modul, das unter „Verwaltung → Module“ eingeschaltet werden muss (zunächst aus). Sehen dürfen es Berechtigungsgruppen mit dem Recht „Kassenbuch sehen und exportieren“, buchen mit „Im Kassenbuch buchen, stornieren, Belege anhängen und Kasse zählen“ – voreingestellt Admin, Geschäftsstelle und Kassenwart.',
          'Zum Start das vorhandene Bargeld zählen und als erste Buchung mit der Kategorie „Anfangsbestand“ erfassen. Jedes weitere Jahr beginnt automatisch mit dem Vortrag (Bestand am Ende des Vorjahres).',
          '„Neue Buchung“: Einnahme oder Ausgabe, Datum (nicht in der Zukunft), Betrag, Kategorie (angeboten werden nur die aktiven Kategorien der gewählten Art, z. B. Getränke, Verkauf Kleidung oder Bank (Abhebung) bei Einnahmen, Material oder Bank (Einzahlung) bei Ausgaben), Verwendungszweck und optional die Beleg-Nr. des Kassenbons oder der Quittung. Jede Buchung bekommt eine fortlaufende Nummer je Jahr (z. B. 2026-0007) und es wird festgehalten, wer sie wann erfasst hat.',
          'Die Liste zeigt je Jahr oder Monat den Vortrag, alle Buchungen in Datumsreihenfolge mit dem laufenden Saldo (Kassenbestand nach der Buchung), die Summen der Einnahmen und Ausgaben und den Bestand am Ende des Zeitraums. Eine Barkasse kann nicht ins Minus gehen: Eine Ausgabe, durch die der Bestand an irgendeinem Tag negativ würde, wird abgelehnt.',
        ],
      },
      {
        id: 'kassenbuch-anfangsbestand', titel: 'Anfangsbestand nachträglich eintragen', stichworte: ['anfangsbestand', 'vergessen', 'nachträglich', 'start', 'bargeld', 'erste buchung', 'versehentlich'],
        text: [
          'Wurde schon gebucht, bevor der Anfangsbestand erfasst war, zeigt das Kassenbuch oben einen Hinweis mit dem Knopf „Anfangsbestand eintragen“. Er öffnet die neue Buchung mit der Kategorie „Anfangsbestand“ und schlägt als Datum den Tag der ersten Buchung vor (ohne Buchungen den 1. Januar).',
          'Der Anfangsbestand muss am oder vor dem Tag der ersten Buchung liegen. Am selben Tag steht er immer vor allen anderen Buchungen, so dass der laufende Saldo von Anfang an stimmt – auch wenn er eine spätere Nummer bekommt. In einem festgeschriebenen Zeitraum lässt er sich nicht mehr eintragen; dann bleibt nur eine Einnahme mit heutigem Datum (z. B. Kategorie „Sonstiges“, Text „Kassenbestand nachgetragen“).',
        ],
      },
      {
        id: 'kassenbuch-storno', titel: 'Fehler korrigieren: Storno', stichworte: ['storno', 'stornieren', 'korrektur', 'fehler', 'ändern', 'löschen', 'gegenbuchung', 'falsch'],
        text: [
          'Gespeicherte Buchungen lassen sich nicht ändern oder löschen – so verlangen es die Grundsätze ordnungsmäßiger Buchführung (GoBD). Einen Fehler korrigierst du mit „Storno“ an der Buchung: Grund angeben, dann entsteht eine Gegenbuchung mit heutigem Datum und Verweis auf das Original („Storno zu …“). Das Original bleibt durchgestrichen sichtbar („storniert durch …“). Anschließend die Buchung richtig neu erfassen.',
          'Eine Buchung kann nur einmal storniert werden, eine Stornobuchung selbst nicht. Alle Buchungen und Stornos stehen zusätzlich im Änderungsprotokoll.',
        ],
      },
      {
        id: 'kassenbuch-kategorien', titel: 'Kategorien für Einnahmen und Ausgaben', stichworte: ['kategorie', 'kategorien', 'einnahmen', 'ausgaben', 'umbenennen', 'deaktivieren', 'kleidung', 'stander', 'kurse', 'ausbildung'],
        text: [
          'Die Kategorien pflegst du unter „Verwaltung → Kassenbuch-Kategorien“ (oder mit „Kategorien“ auf der Kassenbuch-Seite), getrennt für Einnahmen und Ausgaben. Vorgegeben sind bei Einnahmen Getränke, Verkauf Kleidung, Verkauf Stander/Abzeichen, Kurse/Ausbildung, Gebühren, Spenden, Bank (Abhebung) und Sonstiges, bei Ausgaben Material, Getränke/Einkauf, Gebühren, Bank (Einzahlung) und Sonstiges. Was ihr nicht braucht (z. B. Kurse), einfach deaktivieren.',
          'Neue Kategorien hinzufügen, umbenennen und mit ↑/↓ sortieren geht jederzeit; eine Umbenennung gilt auch für bisherige Buchungen, das Änderungsprotokoll hält den alten Namen fest. Löschen geht nur, solange keine Buchung die Kategorie verwendet – sonst deaktivieren: Sie wird dann für neue Buchungen nicht mehr angeboten, bleibt an alten aber sichtbar. „Anfangsbestand“ ist fest und lässt sich weder ändern noch löschen. Dafür braucht es das Recht zum Buchen.',
        ],
      },
      {
        id: 'kassenbuch-festschreiben', titel: 'Kassenbuch festschreiben (Monats-/Jahresabschluss)', stichworte: ['festschreiben', 'festschreibung', 'abschluss', 'monatsabschluss', 'jahresabschluss', 'sperren', 'gobd', 'schloss'],
        text: [
          'Mit „Festschreiben“ schließt du das Kassenbuch bis zu einem Tag ab – typischerweise zum Monats- oder Jahresende, nachdem die Kasse gezählt wurde und alles stimmt. Das Datum darf nicht in der Zukunft und nicht vor einer früheren Festschreibung liegen. Eine Festschreibung lässt sich nicht rückgängig machen; vorher fragt die App deshalb noch einmal nach.',
          'Danach gilt bis einschließlich diesem Tag: keine neuen Buchungen (auch kein Anfangsbestand), keine Kassenzählungen und kein Entfernen von Belegen. Erlaubt bleiben Storno (die Gegenbuchung bekommt das heutige Datum und liegt damit im offenen Zeitraum) und das Nachreichen von Belegen. Oben steht „Festgeschrieben bis …“, betroffene Buchungen tragen ein Schloss 🔒 – auch im PDF-Ausdruck. Jede Festschreibung steht im Änderungsprotokoll.',
        ],
      },
      {
        id: 'kassenbuch-belege', titel: 'Belege als Datei anhängen', stichworte: ['beleg', 'belege', 'quittung', 'kassenbon', 'rechnung', 'foto', 'scan', 'pdf', 'anhang', 'anhängen', 'büroklammer', 'hochladen', 'heic', 'iphone'],
        text: [
          'Zu jeder Buchung lassen sich Belege als Datei ablegen – PDF oder Foto (JPEG, PNG, auch HEIC vom iPhone, soweit der Browser es lesen kann), höchstens 10 MB je Datei. Entweder gleich in „Neue Buchung“ unter „Belege“ oder später mit „📎 Beleg“ an der Buchung – Belege kommen ja oft erst nach. Fotos werden dabei als JPEG gespeichert (ohne Metadaten wie den Aufnahmeort), PDFs mit Skripten werden aus Sicherheitsgründen abgelehnt.',
          'Buchungen mit Belegen zeigen eine Büroklammer mit der Anzahl und die Dateinamen; ein Klick öffnet den Beleg in einem neuen Tab. Ansehen darf jeder, der das Kassenbuch sehen darf; anhängen braucht das Recht zum Buchen.',
          'Einen versehentlich angehängten Beleg kann nur die Person entfernen, die ihn hochgeladen hat, und nur innerhalb von 24 Stunden (✕ neben dem Dateinamen) – und nicht, wenn die Buchung festgeschrieben ist. Danach bleibt er unveränderlich. Gespeichert werden Dateiname, Format, Größe, eine Prüfsumme (SHA-256) sowie wer ihn wann hochgeladen hat; Anhängen und Entfernen stehen im Änderungsprotokoll der Buchung.',
        ],
      },
      {
        id: 'kassenbuch-zaehlung', titel: 'Kasse zählen, CSV-Export und PDF-Ausdruck', stichworte: ['kassensturz', 'zählen', 'zählung', 'kassenprüfung', 'differenz', 'csv', 'export', 'excel', 'steuerberater', 'datev', 'pdf', 'drucken', 'ausdruck', 'kassenprüfer'],
        text: [
          '„Kasse zählen“ hält einen Kassensturz fest: gezähltes Bargeld und Datum eintragen; verglichen wird mit dem Buchbestand an diesem Tag, die Differenz erscheint unter „Kassenzählungen“. Bei einer Differenz die Ursache klären (fehlender Beleg?) und die fehlende Einnahme oder Ausgabe buchen.',
          '„CSV-Export“ lädt den gewählten Zeitraum (Jahr oder Monat) als CSV-Datei für Excel bzw. den Steuerberater: Vortrag, alle Buchungen mit Nummer, Datum, Kategorie, Verwendungszweck, Beleg-Nr., Einnahme, Ausgabe, Saldo und Storno-Verweisen, am Ende der Endbestand. Jeder Export wird protokolliert.',
          '„PDF“ öffnet das Kassenbuch des gewählten Zeitraums als Ausdruck (A4 quer) – etwa für die Kassenprüfung oder die Ablage: Kopf mit Vereinsname, Zeitraum und wer wann gedruckt hat, darunter Vortrag, alle Buchungen mit Nr., Datum, Beleg-Nr., Kategorie, Text, Einnahme, Ausgabe und Saldo, am Ende die Summen und der Endbestand; Seitenzahlen „Seite x von y“. Stornierte Buchungen und Stornobuchungen sind grau und beschriftet, Buchungen mit Beleg-Dateien mit „[n Dateien]“ markiert, festgeschriebene mit 🔒; im Kopf steht, bis wann festgeschrieben ist. Auch der PDF-Ausdruck wird protokolliert.',
        ],
      },
    ],
  },
  {
    id: 'verwaltung',
    titel: 'Verwaltung',
    artikel: [
      {
        id: 'verwaltung-ueberblick', titel: 'Was gibt es unter Verwaltung?', stichworte: ['einstellungen', 'admin'],
        text: [
          'Unter „Verwaltung“ stehen die Einstellungen des Vereins: Gruppen, Beitragsgruppen, Benutzer, Berechtigungsgruppen, Module, Postausgang, Mail-Versand und KI-Assistent. Welche Einträge du siehst, hängt von deinen Rechten ab.',
        ],
      },
    ],
  },
  {
    id: 'gruppen',
    titel: 'Gruppen',
    artikel: [
      {
        id: 'gruppen-verwalten', titel: 'Gruppen anlegen und Mitglieder zuordnen', stichworte: ['gruppe', 'jugend', 'regatta', 'chat-kanal'],
        text: [
          '„Neue Gruppe“ legt eine Gruppe mit Name und Beschreibung an. Ein Klick auf eine Gruppe zeigt die Mitglieder; dort lassen sich Mitglieder hinzufügen und entfernen.',
          'Jede Gruppe hat automatisch einen Chat-Kanal mit ihren Mitgliedern. Gruppen dienen auch als Filter in der Mitgliederliste und beim Einladen zu Arbeitsdiensten.',
        ],
      },
    ],
  },
  {
    id: 'beitragsgruppen',
    titel: 'Beitragsgruppen',
    artikel: [
      {
        id: 'beitragsgruppen-verwalten', titel: 'Beitragsgruppen pflegen', stichworte: ['jahresbeitrag', 'sollstunden', 'stundensatz', 'inaktiv', 'neue beitragsgruppe'],
        text: [
          'Jede Beitragsgruppe hat einen Jahresbeitrag, Soll-Arbeitsstunden und einen Stundensatz für nicht geleistete Stunden. „Neue Beitragsgruppe“ legt eine an, ein Klick bearbeitet sie.',
          '„Inaktiv setzen“ verhindert neue Zuordnungen; bisherige Mitglieder behalten die Gruppe. Unter jeder Gruppe stehen die zugeordneten Mitglieder (mit „auch ausgetretene“ inklusive ehemaliger).',
        ],
      },
    ],
  },
  {
    id: 'mahnwesen',
    titel: 'Mahnwesen',
    artikel: [
      {
        id: 'verwaltung-bankverbindung', titel: 'Bankverbindung & SEPA', stichworte: ['bankverbindung', 'iban', 'bic', 'kontoinhaber', 'gläubiger-id', 'glaeubiger', 'vorlauf', 'rücklastschriftgebühr', 'vereinskonto'],
        text: [
          'Unter „Verwaltung → Bankverbindung & SEPA“ stehen Kontoinhaber, IBAN, BIC und Bank des Vereinskontos, die Gläubiger-Identifikationsnummer, der Vorlauf bis zum Einzug (mindestens 5 Tage) und der Vorschlag für die Rücklastschriftgebühr. Rechnungen, Mahnungen, Mails und die SEPA-Datei lesen diese Werte.',
          'Solange hier nichts gespeichert ist, gelten die Werte aus der Konfiguration des Servers; „Auf Konfiguration zurücksetzen“ verwirft die gespeicherten Werte. IBAN und Gläubiger-ID werden auf ihre Prüfziffern geprüft; bei der Test-ID der Bundesbank warnt die Seite deutlich.',
          'Sehen darf das, wer „Beiträge lesen“ hat, ändern nur mit „Beiträge bearbeiten“. Jede Änderung steht im Protokoll. Bereits versendete Rechnungen bleiben unverändert.',
        ],
      },
      {
        id: 'mahnwesen-regeln', titel: 'Fristen, Gebühren und Texte der Mahnungen', stichworte: ['mahnfrist', 'frist', 'karenz', 'mahngebühr', 'gebühr', 'abstand', 'mahntext', 'anschreiben'],
        text: [
          '„Karenz“: so viele Tage nach Fälligkeit schlägt der Mahnlauf frühestens eine Zahlungserinnerung vor. „Abstand“: Mindestzeit zwischen zwei Mahnstufen. „Zahlungsfrist“: neue Frist ab Mahndatum, sie steht in der Mahnung.',
          'Die Gebühr je Stufe wird beim Versand als eigene Forderung angelegt (0 € = keine). Den Anschreibentext je Stufe kannst du anpassen; leer bzw. „Standardtext“ verwendet die Vorgabe. Tabelle, Summe und Bankverbindung ergänzt das Programm.',
          'Änderungen gelten sofort für neue Vorschläge und noch nicht versendete Mahnungen; bereits versendete Mahnungen bleiben unverändert.',
        ],
      },
    ],
  },
  {
    id: 'benutzer',
    titel: 'Benutzer',
    artikel: [
      {
        id: 'benutzer-verwalten', titel: 'Benutzerkonten und Berechtigungsgruppen', stichworte: ['konto', 'rolle', 'recht', 'sperren', 'kennwort', 'admin', 'vorstand', 'kassenwart', 'hafenwart'],
        text: [
          'Ein Benutzer ist ein Anmeldekonto (E-Mail + Kennwort), das einem Mitglied zugeordnet wird. Berechtigungsgruppen (z. B. Admin, Vorstand, Kassenwart, Hafenwart, Geschäftsstelle, Mitglied) bestimmen, was der Benutzer sehen und tun darf; die Rechte ergeben sich aus allen zugewiesenen Gruppen. Eine Gruppe kann befristet werden (z. B. Amtszeit).',
          'Welche Rechte eine Gruppe enthält, legst du unter Verwaltung → Berechtigungsgruppen fest.',
          '„Neuer Benutzer“ erzeugt ein Startkennwort, das nur einmal angezeigt wird. „gesperrt“ beendet sofort alle Sitzungen und verhindert die Anmeldung; „Neues Kennwort“ ersetzt das bisherige und beendet alle Sitzungen des Benutzers. Dein eigenes Konto kannst du nicht sperren.',
          'Dasselbe geht auch direkt am Mitglied in den Stammdaten (Karte „Benutzerkonto“).',
        ],
      },
      {
        id: 'benutzer-zugang', titel: 'Zugangsdaten weitergeben und erste Anmeldung', stichworte: ['zugangsdaten', 'mail', 'whatsapp', 'zwischenablage', 'kopieren', 'startkennwort', 'erste anmeldung', 'kennwort zurücksetzen', 'passwort'],
        text: [
          'Nach „Anlegen“ und nach „Neues Kennwort“ erscheint das Kennwort mit zwei Knöpfen: „Per Mail senden“ stellt eine Mail an die Anmelde-Adresse in den Postausgang; „In Zwischenablage kopieren“ kopiert denselben Text, z. B. zum Einfügen in WhatsApp. Er enthält die Adresse zum Merken als Lesezeichen, den Link zur ersten Anmeldung (E-Mail schon ausgefüllt), den Benutzer (E-Mail) und das Kennwort. Bei „Neues Kennwort“ heißt es „Dein Kennwort wurde zurückgesetzt“.',
          'Das Kennwort gilt nur für die nächste Anmeldung: Danach muss der Benutzer sofort ein eigenes festlegen, vorher kann er nichts anderes tun. Per Mail verschicken geht nur, solange das so ist – hat er schon ein eigenes Kennwort, erzeugst du bei Bedarf ein neues.',
          'Ist unter Verwaltung → Mail-Versand noch kein Mailserver eingetragen, weist die Seite darauf hin; die Mail bleibt dann im Postausgang liegen. Im Postausgang ist das Kennwort für andere Admins unkenntlich, nach dem Versand wird es auch in der gespeicherten Kopie entfernt.',
          'Vergessene Kennwörter setzen Benutzer selbst über „Kennwort vergessen?“ auf der Anmeldeseite zurück – dafür braucht es keinen Admin.',
        ],
      },
    ],
  },
  {
    id: 'berechtigungsgruppen',
    titel: 'Berechtigungsgruppen',
    artikel: [
      {
        id: 'berechtigungsgruppen-pflegen', titel: 'Berechtigungsgruppen anlegen und Rechte festlegen', stichworte: ['rolle', 'recht', 'rechte', 'berechtigung', 'gruppe', 'admin', 'vorstand', 'geschäftsstelle', 'hafenwart', 'kassenwart', 'ki', 'löschen', 'umbenennen'],
        text: [
          'Unter Verwaltung → Berechtigungsgruppen (Recht „Benutzer verwalten“) stehen alle Gruppen mit der Zahl ihrer Benutzer. „Neue Gruppe“ legt eine an, ein Klick auf eine Gruppe öffnet sie zum Bearbeiten: Name ändern und Rechte nach Bereichen (Mitglieder, Termine, Hafen & Halle, Boote, Beiträge, Arbeitsstunden, Chat, Schlüssel, System, KI-Assistent) an- oder abhaken. Das Häkchen am Bereich wählt alle Rechte des Bereichs.',
          'Änderungen gelten sofort für alle Benutzer der Gruppe – die Rechte werden bei jedem Zugriff neu geprüft. Das Menü eines bereits angemeldeten Benutzers passt sich beim nächsten Neuladen der Seite an, spätestens nach einer Stunde.',
          'Löschen geht nur, wenn kein Benutzer die Gruppe mehr hat; sonst steht da, wie viele Benutzer sie noch haben. Die Zuweisung entfernst du unter Verwaltung → Benutzer.',
          '„Admin“ ist geschützt: Die Gruppe hat immer alle Rechte, auch solche, die mit neuen Funktionen dazukommen, und kann nicht umbenannt, geändert oder gelöscht werden. Damit du dich nicht selbst aussperrst, kannst du „Benutzer verwalten“ nicht aus der letzten deiner Gruppen entfernen, die dieses Recht enthält.',
          'Jede Änderung steht im Protokoll; „Änderungshistorie“ im Formular zeigt, wer die Gruppe wann geändert hat. Eine Gruppe ohne Rechte gibt nur die Grundrechte (Kalender, Chat, eigenes Profil).',
        ],
      },
    ],
  },
  {
    id: 'module',
    titel: 'Module',
    artikel: [
      {
        id: 'module-schalten', titel: 'Module an- und abschalten', stichworte: ['modul', 'funktion', 'aktivieren'],
        text: [
          'Termine, Chat, Arbeitsstunden, Beiträge, Hafen und Kassenbuch sind Module. Ein abgeschaltetes Modul verschwindet für alle aus Menü und Übersicht; die Daten bleiben erhalten und sind nach dem Einschalten wieder da.',
        ],
      },
    ],
  },
  {
    id: 'postausgang',
    titel: 'Postausgang',
    artikel: [
      {
        id: 'postausgang-mails', titel: 'Versendete und wartende Mails', stichworte: ['mail', 'e-mail', 'fehler', 'erneut senden', 'versand'],
        text: [
          'Der Postausgang zeigt alle Mails der Vereinsverwaltung (Rechnungen, Chat-Benachrichtigungen) mit Status „wartet“, „gesendet“ oder „Fehler“. Fehlgeschlagene Mails werden automatisch mehrfach erneut versucht. Chat-Benachrichtigungen per Signal stehen ebenfalls hier, markiert mit „Signal“; der Filter „nur Signal“ zeigt nur sie.',
          'Ein Klick zeigt Text und Anhänge; „Erneut senden“ stößt den Versand sofort wieder an.',
          'Verschickt wird nur, wenn ein SMTP-Server eingerichtet ist (Verwaltung → Mail-Versand). Ohne Server bleiben die Mails im Postausgang bzw. werden als Datei abgelegt – niemand bekommt sie.',
        ],
      },
    ],
  },
  {
    id: 'mailversand',
    titel: 'Mail-Versand',
    artikel: [
      {
        id: 'mailversand-einstellungen', titel: 'SMTP-Server, Absender und Kennwort', stichworte: ['smtp', 'mail', 'e-mail', 'server', 'kennwort', 'passwort', 'starttls', 'absender', 'port', 'testmail', 'verbindung testen'],
        text: [
          'Unter Verwaltung → Mail-Versand trägst du ein, über welchen Mailserver (SMTP) die Vereinsverwaltung verschickt: Server, Port (meist 587), STARTTLS, Benutzer, Kennwort, Absenderadresse und -name sowie die Höchstzahl an Mails je Minute. Dafür brauchst du das Recht „Postausgang“.',
          'Oben steht, welche Einstellungen gelten: „der Server-Konfiguration“ (Vorgaben beim Einrichten des Servers) oder „der Verwaltung“. Sobald du hier speicherst, gelten deine Werte vollständig – ohne Neustart, der Postausgang nimmt sie bei der nächsten Runde (spätestens nach 10 Sekunden). „Auf Server-Konfiguration zurücksetzen“ verwirft die gespeicherten Werte wieder.',
          'Das Kennwort wird verschlüsselt gespeichert und nie angezeigt – du siehst nur „Kennwort gesetzt: ja/nein“. Bleibt das Feld beim Speichern leer, bleibt das bisherige Kennwort (beim ersten Speichern wird ein in der Server-Konfiguration hinterlegtes übernommen). „Kennwort löschen“ entfernt es ausdrücklich. Jede Änderung steht im Protokoll, das Kennwort dort nur als „neu gesetzt“.',
          '„Verbindung testen“ meldet sich nur am Server an (Verbindung, STARTTLS, Anmeldung) und verschickt nichts. „Testmail an mich“ schickt eine Mail an die Adresse deines Kontos. Beide verwenden die Werte im Formular, auch wenn du noch nicht gespeichert hast. Port 465 (SSL ab Verbindungsbeginn) wird nicht unterstützt – nimm 587 mit STARTTLS.',
          'Ist kein Server eingetragen, wird nichts verschickt: Mails bleiben im Postausgang (bzw. werden als Datei abgelegt).',
        ],
      },
    ],
  },
  {
    id: 'signalversand',
    titel: 'Signal-Versand',
    artikel: [
      {
        id: 'signalversand-einstellungen', titel: 'Signal einrichten', stichworte: ['signal', 'messenger', 'handy', 'sms', 'captcha', 'registrieren', 'absendernummer', 'testnachricht', 'verbindung prüfen'],
        text: [
          'Unter Verwaltung → Signal-Versand richtest du ein, dass Mitglieder Chat-Benachrichtigungen per Signal bekommen können: Adresse des Signal-Dienstes auf dem Server (meist http://signal:8080), Absendernummer des Vereins und die Höchstzahl an Nachrichten je Minute. Dafür brauchst du das Recht „Mail- und Signal-Versand, Postausgang“.',
          'Wie beim Mail-Versand gilt: Sobald du speicherst, gelten deine Werte vollständig vor der Server-Konfiguration – ohne Neustart. „Auf Server-Konfiguration zurücksetzen“ verwirft sie. Ist Adresse oder Absendernummer leer, ist Signal aus und im Profil der Mitglieder nicht zu sehen.',
          'Der Verein braucht eine eigene Nummer (Prepaid-SIM oder Festnetz), die nicht schon in einer Signal-App registriert ist. Einmalig registrieren: „Verbindung prüfen“ zeigt, ob der Dienst läuft und die Nummer schon registriert ist. Wenn nicht: die Captcha-Seite öffnen, lösen, den Link hinter „Open Signal“ kopieren (beginnt mit signalcaptcha://) und einfügen, „Code anfordern“ – Signal schickt einen Code per SMS bzw. mit Haken „per Anruf“ als Sprachanruf. Den Code eingeben und „Registrierung abschließen“. Danach speichern.',
          '„Testnachricht an mich“ schickt eine Nachricht an deine eigene Signal-Nummer. Die bestätigst du vorher in deinem Profil unter „Einstellungen“ → „Per Signal“ – das ist zugleich der erste echte Test.',
          'Signal hat keine offizielle Schnittstelle für Vereine; der Dienst „signal-cli-rest-api“ ist inoffiziell. Nach Änderungen bei Signal kann ein Update des Dienstes nötig sein. Nachrichten, die nicht rausgehen, stehen mit Fehler im Postausgang.',
        ],
      },
    ],
  },
  {
    id: 'training',
    titel: 'Trainingsplattform',
    artikel: [
      {
        id: 'training-absprung', titel: 'Zur Trainingsplattform wechseln', stichworte: ['training', 'trainingsplattform', 'onlinetraining', 'kurse', 'prüfung', 'sso', 'anmeldung', 'absprung'],
        text: [
          'Ist der Absprung eingerichtet, steht im Menü „Trainingsplattform ↗“. Ein Klick öffnet die Trainingsplattform in einem neuen Tab – du bist dort sofort angemeldet, ohne Kennwort.',
          'Gibt es dich auf der Trainingsplattform noch nicht, wirst du dort mit deiner E-Mail-Adresse und deinem Namen als Teilnehmer angelegt. Beim ersten Mal bestätigst du dort noch die Nutzungsbedingungen der Plattform. Rechte als Ausbilder, Prüfer oder Admin vergibt nur die Administration der Trainingsplattform.',
          'Mitgegeben werden nur E-Mail-Adresse, Name und die Kennung deines Kontos in einem signierten Token, das zwei Minuten gilt und nur einmal benutzt werden kann. Jeder Absprung steht im Protokoll.',
        ],
      },
      {
        id: 'training-einrichten', titel: 'Absprung einrichten (Verwaltung)', stichworte: ['training', 'trainingsplattform', 'geheimnis', 'adresse', 'url', 'sso', 'einrichten'],
        text: [
          'Unter Verwaltung → Trainingsplattform (Recht „Module verwalten“) trägst du die Adresse der Trainingsplattform ein, z. B. https://training.example.org, und das gemeinsame Geheimnis.',
          'Das Geheimnis erzeugt die Trainingsplattform: dort als Admin unter Sicherheit → „Anmeldung aus der Vereinsverwaltung“ einschalten und „Neues Geheimnis erzeugen“ – es wird nur einmal angezeigt. Kopieren und hier einfügen. Es wird verschlüsselt gespeichert und nie wieder angezeigt; ein neues Geheimnis auf der Plattform macht das alte sofort ungültig.',
        ],
      },
    ],
  },
  {
    id: 'ki',
    titel: 'KI-Assistent',
    artikel: [
      {
        id: 'ki-benutzen', titel: 'Den KI-Assistenten fragen', stichworte: ['ki', 'assistent', 'chatbot', 'fragen', 'hilfe', 'künstliche intelligenz'],
        text: [
          'Mit dem Recht „KI-Assistent benutzen“ siehst du unten rechts auf jeder Seite den Knopf „✦ Fragen“. Er öffnet ein Chatfenster (auf dem Handy bildschirmfüllend), in dem du Fragen zur Vereinsverwaltung stellen kannst – z. B. „Wie melde ich einen Schaden an meinem Boot?“, „Wie viele Arbeitsstunden fehlen mir noch?“ oder „Was kann ich auf dieser Seite tun?“.',
          'Der Assistent kennt die komplette Onlinehilfe und weiß, auf welcher Seite du gerade bist und welchen Datensatz (Mitglied, Boot, Termin, Liegeplatz) du dir ansiehst. Bei Bedarf schlägt er Daten nach – Termine, Boote (auch nach Eigner), Liegeplätze, Mitglieder mit ihren Booten, deine eigenen Arbeitsstunden, Beiträge und Rechnungen, das Kassenbuch –, aber nur, was du mit deinen Rechten auch selbst sehen darfst.',
          'Er liest nur und ändert nichts: Für Änderungen beschreibt er dir den Weg und verlinkt den passenden Hilfeartikel oder die Seite. Antworten können Fehler enthalten – im Zweifel gilt, was in der Vereinsverwaltung selbst steht.',
          'Am PC kannst du das Chatfenster an der dunklen Kopfzeile verschieben und an den Rändern und Ecken größer oder kleiner ziehen; Lage und Größe merkt sich der Browser, ein Doppelklick auf die Kopfzeile stellt die Standardgröße unten rechts wieder her. Den Datenschutz-Hinweis oben im Fenster klappst du mit einem Klick ein oder aus.',
          '„Neues Gespräch“ leert den Verlauf. Das Gespräch wird nirgends gespeichert und ist nach dem Neuladen der Seite weg. Ist ein Tageslimit eingestellt, steht unten, wie viele Fragen du heute noch hast.',
        ],
      },
      {
        id: 'ki-datenschutz', titel: 'Datenschutz beim KI-Assistenten', stichworte: ['datenschutz', 'ki', 'anbieter', 'daten', 'dsgvo', 'mistral', 'openai', 'anthropic'],
        text: [
          'Deine Frage, der bisherige Gesprächsverlauf, die aktuelle Seite und die Daten, die der Assistent für die Antwort nachschlägt, gehen an den eingestellten KI-Anbieter (Mistral, OpenAI oder Anthropic) und werden dort verarbeitet. Gib deshalb keine Daten ein, die dort nicht hingehören.',
          'Kontakt- und Bankdaten (E-Mail, Telefon, Anschrift, Geburtsdatum, IBAN) gibt der Assistent grundsätzlich nicht an den Anbieter weiter. Die Vereinsverwaltung speichert nur, wie viele Fragen jemand an einem Tag gestellt hat – keine Inhalte. Die Zähler werden nach einer Woche gelöscht.',
        ],
      },
      {
        id: 'ki-einrichten', titel: 'KI-Assistent einrichten (Verwaltung)', stichworte: ['ki', 'api-schlüssel', 'api key', 'modell', 'anbieter', 'tageslimit', 'einrichten', 'verbindung testen'],
        text: [
          'Unter Verwaltung → KI-Assistent (Recht „KI-Assistent einrichten“) wählst du den Anbieter (Mistral, OpenAI oder Anthropic), trägst den API-Schlüssel ein und schaltest den Assistenten ein. Das Modell kannst du leer lassen – dann gilt die Vorgabe des Anbieters. Das Tageslimit begrenzt die Fragen je Benutzer und Tag (0 = unbegrenzt) und damit die Kosten.',
          'Der API-Schlüssel wird verschlüsselt gespeichert und nie angezeigt, auch nicht im Protokoll. Leer lassen behält den bisherigen, „Schlüssel löschen“ entfernt ihn. „Verbindung testen“ schickt eine kurze Testfrage an den Anbieter (eine echte, ggf. kostenpflichtige Anfrage) und verwendet die Werte im Formular.',
          'Wer den Assistenten benutzen darf, regelt das Recht „KI-Assistent benutzen“ in den Berechtigungsgruppen (Verwaltung → Berechtigungsgruppen). Bevor du ihn einschaltest, kläre mit dem Vorstand, ob und mit welchem Anbieter Vereinsdaten verarbeitet werden dürfen (Datenschutzerklärung, ggf. Vertrag zur Auftragsverarbeitung).',
        ],
      },
    ],
  },
  {
    id: 'protokoll',
    titel: 'Protokoll',
    artikel: [
      {
        id: 'protokoll-anzeige', titel: 'Wer hat wann was geändert?', stichworte: ['protokoll', 'audit', 'änderungen', 'historie', 'filter', 'suche', 'csv'],
        text: [
          'Jede Änderung an Mitgliedern, Booten, Plätzen, Terminen, Arbeitsstunden, Rechnungen, Benutzern und Einstellungen wird automatisch protokolliert – mit Zeitpunkt, Benutzer, Feld, altem und neuem Wert. Dazu kommen Anmeldungen, Fehlversuche, Sperren und Exporte (PDF-Listen, CSV).',
          'Standardmäßig siehst du die letzten 24 Stunden. Filtern kannst du nach Zeitraum (auch von–bis), Objekt, Benutzer, Aktion und mit freiem Text (Name, Wert, E-Mail, IP). Die Filter stehen in der Adresse – du kannst eine Ansicht also als Link weitergeben.',
          'Datenabrufe: Jeder Abruf bei externen Diensten steht mit der Aktion „Datenabruf“ im Protokoll – DWD (Wetter, Warnungen, MOSMIX), BSH und WSV-Pegelonline (Wasserstände), Open-Meteo (Strömung, Windmodelle), OpenStreetMap (Overpass, Küstendaten) und OpenSeaMap (Kacheln) – mit Adresse (lange Abfragen gekürzt), Antwort, Größe und Dauer bzw. Fehler. Handelnder ist „System“. Über den Filter „Aktion → Datenabrufe“ siehst du nur diese.',
          'Ein Klick auf eine Zeile zeigt alle Felder mit alt und neu und einen Link zum Objekt. Viele gleichzeitige Änderungen (z. B. ein Mahnlauf oder eine Serienänderung) erscheinen zusammengefasst als „Vorgang“ und lassen sich aufklappen. „CSV“ lädt die gefilterte Liste herunter (wird selbst protokolliert).',
          'Kennwörter erscheinen nie im Protokoll (nur „neu gesetzt“), Bankverbindungen nur gekürzt. Das Protokoll lässt sich nicht ändern; alte Einträge löscht das System nach den eingestellten Fristen.',
        ],
      },
    ],
  },
  {
    id: 'sicherheit',
    titel: 'Sicherheit',
    artikel: [
      {
        id: 'protokoll-sperren', titel: 'Anmeldeschutz und Sperren', stichworte: ['sperre', 'gesperrt', 'fehlversuch', 'ip', 'kennwort falsch', 'aufheben', 'sicherheit'],
        text: [
          'Nach 5 falschen Kennwörtern innerhalb einer Stunde wird das Konto vorübergehend gesperrt (Standard 1 Stunde), die IP-Adresse ebenfalls. Nach 3 Anmeldeversuchen mit unbekannten Benutzernamen wird die IP-Adresse für 1 Stunde gesperrt.',
          'Bei jeder Sperre geht ein Hinweis in den Chat-Kanal „Sicherheit“ an alle, die Benutzer verwalten – je nach deren Chat-Einstellung auch per Mail. Unter Verwaltung → Sicherheit → „Sperren“ (und in der Benutzerverwaltung) lassen sich Sperren sofort aufheben; dafür braucht man das Recht „Benutzer verwalten“.',
          'Unter „Anmeldeschutz“ stellst du Schwellen, Zeitfenster, Sperrdauer, Ausnahme-IPs (z. B. Vereinsheim) und den Hinweis im Chat ein (Recht „Protokoll“). Die Aufbewahrungsfristen stehen im Protokoll unter „Aufbewahrung“.',
        ],
      },
    ],
  },
  {
    id: 'rechtliches',
    titel: 'Rechtliches',
    artikel: [
      {
        id: 'rechtliches-pflege', titel: 'Impressum, Datenschutzerklärung und Nutzungsbedingungen pflegen', stichworte: ['impressum', 'datenschutz', 'dsgvo', 'rechtliches', 'platzhalter'],
        text: [
          'Alle drei Seiten sind ohne Anmeldung erreichbar und unten auf jeder Seite verlinkt. Beim ersten Mal wird ein Mustertext angezeigt – bitte anpassen, speichern und rechtlich prüfen lassen.',
          'Die Nutzungsbedingungen gelten für Chat und Uploads; jeder Benutzer nimmt sie vor dem ersten Chat-Beitrag an. Mit „Wesentliche Änderung“ beim Speichern müssen alle sie erneut annehmen. Oben steht, wie viele Benutzer den aktuellen Stand angenommen haben.',
          'Platzhalter wie {{verein.name}} oder {{frist.anmeldungen}} werden beim Anzeigen ersetzt. So stimmen Vereinsdaten und Aufbewahrungsfristen automatisch, wenn sie sich ändern. Die Vorschau rechts zeigt das Ergebnis.',
        ],
      },
      {
        id: 'datenschutz-kenntnisnahme', titel: 'Datenschutzerklärung zur Kenntnis nehmen', stichworte: ['datenschutz', 'dsgvo', 'einwilligung', 'zustimmung', 'kenntnisnahme', 'erste anmeldung'],
        text: [
          'Beim ersten Anmelden zeigt die App die Datenschutzerklärung und bittet um „Zur Kenntnis genommen“. Das ist keine Einwilligung: Die Daten für die Mitgliedschaft verarbeitet der Verein auf Grundlage der Satzung (Art. 6 Abs. 1 lit. b DSGVO). Gespeichert wird nur der Zeitpunkt – als Nachweis, dass informiert wurde. Du findest ihn im Profil unter „Einstellungen“.',
          'Freiwillig ist dagegen, ob dein Portraitfoto anderen Mitgliedern in Mitgliederliste und Chat gezeigt wird. Das wählst du im selben Fenster und änderst es jederzeit in deinem Profil.',
          'Wer die Datenschutzerklärung pflegt, setzt bei einer wesentlichen Änderung den Haken „Wesentliche Änderung“. Dann werden alle Benutzer beim nächsten Öffnen erneut gebeten, sie zur Kenntnis zu nehmen. Wie viele das schon getan haben, steht über dem Text. Tippfehler ohne Haken speichern.',
        ],
      },
    ],
  },
  {
    id: 'profil',
    titel: 'Mein Profil',
    artikel: [
      {
        id: 'profil-daten', titel: 'Eigene Daten und Einstellungen', stichworte: ['profil', 'adresse', 'telefon', 'benachrichtigung', 'einstellungen'],
        text: [
          'Unter deinem Namen oben rechts findest du deine Stammdaten. Kontaktdaten (Anschrift, E-Mail, Telefon) kannst du selbst ändern; Name, Eintritt, Beitragsgruppe und Gruppen pflegt der Vorstand.',
          'Außerdem siehst du deine Beiträge, Arbeitsstunden und Boote. Unter „Einstellungen“ legst du fest, ob und wann du per Mail über neue Chat-Nachrichten informiert wirst (nie, täglich um eine Uhrzeit, sofort) und ob du neue Termine per E-Mail bekommst. Dort wählst du auch, ob die Startseite oben die Tiden eines Hafens zeigt, welchen Hafen und ob mit Wetterwarnungen des DWD.',
        ],
      },
      {
        id: 'profil-foto', titel: 'Portraitfoto', stichworte: ['foto', 'bild', 'portrait', 'profilbild', 'hochladen'],
        text: [
          'Unter „Stammdaten“ kannst du freiwillig ein Portraitfoto hochladen (bis zu 3, eins davon ist das Hauptbild). Nur du selbst lädst dein Foto hoch; sehen können es nur Berechtigte im Verein, nicht die Öffentlichkeit.',
          'Das Hauptbild erscheint auch als kleines Rundbild in der Mitgliederliste und bei deinen Chat-Nachrichten. Das kannst du unter dem Foto mit „Hauptbild auch in Mitgliederliste und Chat zeigen“ abschalten; dann sehen es nur noch Berechtigte der Mitgliederverwaltung auf deiner Mitgliedsseite.',
          'Das Foto wird vor dem Hochladen im Browser verkleinert; dabei werden Metadaten wie der Aufnahmeort entfernt. Du kannst es jederzeit entfernen. Unpassende Bilder können Vorstand und Geschäftsstelle entfernen.',
        ],
      },
      {
        id: 'profil-historie', titel: 'Meine Änderungshistorie', stichworte: ['historie', 'änderungen', 'anmeldungen', 'protokoll', 'fehlversuch', 'datenschutz'],
        text: [
          '„Meine Änderungshistorie“ zeigt, wann deine Mitglieds- und Kontodaten geändert wurden (Feld, alt und neu) und wann du dich angemeldet hast – auch fehlgeschlagene Anmeldeversuche mit IP-Adresse. Wer geändert hat, erscheint nur mit seiner Funktion (z. B. „Geschäftsstelle“), deine eigenen Änderungen als „Sie“.',
          'Siehst du Anmeldeversuche, die nicht von dir stammen, ändere dein Kennwort (Einstellungen → „Kennwort ändern“) und informiere den Vorstand.',
        ],
      },
    ],
  },
];

export const hilfeAbschnitt = (id: string | undefined) => hilfe.find((h) => h.id === id);
