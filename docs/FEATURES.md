# Vereinsverwaltung – Feature-Liste

Stand: 2026-12-05 · Status: Entwurf zur Abstimmung · Technik: [ARCHITEKTUR.md](ARCHITEKTUR.md)

Web-Anwendung zur Verwaltung eines Segelvereins. Sie löst die heutige Excel-Verwaltung ab und läuft neben
[OnlineTraining](https://github.com/ceefge/OnlineTraining) auf demselben Server.

**Prioritäten:** **P1** = erster Einsatz · **P2** = sinnvoll, zeitnah · **P3** = später / optional

---

## 1. Getroffene Entscheidungen

| Thema | Entscheidung |
|---|---|
| Plattform-Kern | **Gemeinsamer Kern** mit OnlineTraining (Anmeldung, Rollen, SMTP, Rechtstexte, Datenschutz, Einladungen, Vereinsdesign, PDF). Er wird in eine gemeinsame Bibliothek ausgelagert, nicht kopiert. |
| JVerein | **Saubere Neuentwicklung.** Kein Code aus JVerein (GPLv3) wird übernommen oder übersetzt. Fachliche Begriffe und Abläufe dienen nur als Orientierung. |
| Ausgangslage | Mitgliederdaten liegen heute in **Excel**. Ein Import ist Teil des ersten Einsatzes; die Beispieldatei steht noch aus. |
| Größe | Heute **ca. 250 Mitglieder**; die Anwendung muss für **20.000 Mitglieder** tragfähig sein (siehe Abschnitt 4). |
| Mandanten | **Keine Mandantenfähigkeit:** eine Installation = ein Verein. |
| Chat | Gehört zum **ersten Einsatz** (MVP). |
| Rollen im Betrieb | Kasse: **Mitarbeiterin (Kassenwartin)** · Hafen: **Hafenwart** |
| Module | Fachmodule sind in der Verwaltung **einzeln aktivierbar**. |
| Kopplung mit OnlineTraining | **SSO** und **Austausch von Chat und Kommentaren** mit OnlineTraining, jeweils **aktivierbar**. |

## 2. Technik und Betrieb

Aufbau wie OnlineTraining:

- .NET 10 / ASP.NET Core Minimal APIs, EF Core + PostgreSQL, Vue 3 + Vite + TypeScript + Pinia,
  xUnit + Testcontainers, PDFs mit PDFsharp/MigraDoc (MIT), Schrift Lato (OFL), Symbole und einfarbige Emojis aus Noto Sans Symbols 2 / Noto Emoji (OFL).
- Ein Docker-Image; das Frontend wird über `wwwroot` von der API ausgeliefert.
- Eigenes Compose-Projekt `verein` mit **eigenem Datenbank-Container**, ohne veröffentlichte Ports, am
  gemeinsamen Proxy-Netz hinter dem vorhandenen Caddy (eigene Subdomain).
- Lokale Ports ohne Kollision: App **5130**, DB **5535** (Däsk 5110/5533, OnlineTraining 5120/5534).
- CI und Auto-Deploy wie in OnlineTraining (`deploy/deploy.sh`, GitHub Environment `production`).

### Gemeinsamer Kern

| Baustein | Herkunft in OnlineTraining |
|---|---|
| Konten, Anmeldung, Token, Kennwort-Rücksetzung – im PoC umgesetzt: Zugangsdaten weitergeben (Mail über den Postausgang oder Text in die Zwischenablage für WhatsApp), Startkennwort nur für die erste Anmeldung (`Konto.MussKennwortAendern`, bis dahin 403 außer `/api/auth/*`; gilt auch nach Admin-Reset), „Kennwort vergessen“ mit einmal verwendbarem Link (60 min, nur Hash gespeichert, gleiche Antwort für jede Adresse, Limit je IP und 3 Mails/Stunde je Konto, beendet alle Sitzungen), Anmelde-Link mit vorbelegter E-Mail, QR-Code „Auf dem Handy öffnen“ in der Hilfe, Web-App-Manifest und Hinweis „Vereinsverwaltung merken“ (Lesezeichen bzw. Startbildschirm); `Auth/KennwortEndpoints.cs`, `Auth/KennwortPflicht.cs` | `Auth/*` |
| Rollen und Freigabe neuer Konten | `Auth/*`, `Admin/*` |
| Nutzungsbedingungen mit Zustimmungspflicht | `Auth/TermsGate.cs` |
| SMTP-Einstellungen in der Verwaltung (verschlüsselt) – im PoC umgesetzt: Verwaltung → Mail-Versand, `Plattform/MailEinstellungen.cs` | `Platform/SmtpSettings.cs` |
| KI-Assistent (nur lesend, Onlinehilfe + Werkzeuge mit den Rechten des Benutzers) – im PoC umgesetzt: Verwaltung → KI-Assistent, `Ki/*` | Däsk `AssistantTools` |
| Datenexport, Konto löschen, Löschfristen | `Platform/DataExportService.cs`, `AccountService.cs`, `RetentionService.cs` |
| Einladungen | `Invitations/*` |
| Vereinsdesign, PDF-Grundlayout | `Brand/*`, `Documents/*` |

Ziel: Bibliothek (z. B. `Platform.Core` / `Platform.Web`) als NuGet-Paket oder gemeinsames Repository, das beide
Anwendungen nutzen. Sicherheitsfixes wirken dann in beiden.

---

## 3. Fachmodule

Jedes Modul lässt sich unter **Verwaltung → Module** ein- und ausschalten. Ein abgeschaltetes Modul verschwindet aus
Menü und API; seine Daten bleiben erhalten. Abhängigkeiten werden geprüft: Das Modul *Liegeplätze* braucht z. B. das
Modul *Boote*.

| Modul | Hängt ab von |
|---|---|
| Mitglieder | – (immer aktiv) |
| Beiträge & SEPA | Mitglieder |
| Boote | Mitglieder |
| Hafen & Halle | Boote |
| Winterlager | Boote |
| Kranen & Slippen | Boote, Events |
| Arbeitsdienst | Mitglieder, Events |
| Events & Kalender | Mitglieder |
| Vereinsboote | Boote, Events |
| Chat | Mitglieder |
| CMS | – |
| Schlüssel & Spinde | Mitglieder |
| Kassenbuch (Barkasse, zunächst aus) | – |
| Kopplung OnlineTraining | Mitglieder |

### A. Mitgliederverwaltung

| Feature | Prio |
|---|---|
| Stammdaten: Person, Adresse, Kontakt, Geburtsdatum, Eintritt/Austritt, Kündigungsgrund | P1 |
| Mitgliedsart und Beitragsgruppe (aktiv, passiv, Jugend, Familie, Ehrenmitglied), Wechsel mit Stichtag und Verlauf | P1 |
| Familienverbund: ein Zahler für mehrere Mitglieder | P1 |
| **Excel-Import** mit Vorschau, Feldzuordnung, Dublettenprüfung und Fehlerliste | P1 |
| Mitgliederlisten, Filter, Exporte (CSV/PDF), Serienbriefe und Serienmails | P1 |
| Zusatzfelder und Eigenschaften, frei definierbar (z. B. „Jugendwart“, „Schlüssel Bootshalle“) | P2 |
| Abteilungen und Funktionen (Vorstand, Hafenwart, Takelmeister …) mit Amtszeiten | P2 |
| Mitgliederportal: eigene Daten und Bankverbindung selbst pflegen, Änderungen gibt der Vorstand frei | P2 |
| Aufnahmeantrag online mit Freigabe | P2 |
| Bestandsmeldung an Landessportbund/DSV (Statistik nach Alter und Geschlecht) | P2 |
| Jubiläen, Geburtstage, Wiedervorlagen | P3 |

### B. Beiträge & SEPA

| Feature | Prio |
|---|---|
| Abrechnungslauf: Sollbuchungen aus Beitragsgruppe, Aufnahmegebühr und Zusatzbeträgen (Liegeplatz, Winterlager, Arbeitsstunden-Ersatz …) | P1 |
| SEPA-Mandate (Mandatsreferenz, Datum, Erst- und Folgelastschrift) – im PoC umgesetzt: Mandate je Mitglied mit Verlauf (höchstens eines aktiv), IBAN geprüft (Mod 97, Länge je Land) und verschlüsselt, Anzeige maskiert, volle IBAN nur auf „anzeigen“ (protokolliert), BIC optional, wiederkehrend/einmalig, erste/letzte Nutzung, Verfall nach 36 Monaten (Warnung), Widerruf mit Datum/Notiz, Scan des Mandats; Zahlungsweise je Mitglied (Lastschrift nur mit gültigem Mandat), Filter in der Mitgliederliste | P1 |
| Zahlweg je Rechnung (Vorgabe aus der Zahlungsweise, bis zum Versand änderbar), Vorabankündigung in Rechnungs-PDF und Mail (Betrag, Einzugstag ≥ 5 Tage, maskierte IBAN, Mandatsreferenz, Gläubiger-ID), Zahlungseingang mit Quelle Lastschrift vorbelegt, Kennzeichen und Filter in der Rechnungsliste – im PoC umgesetzt | P1 |
| „Einzugsliste“ der fälligen Lastschriften als CSV für das Online-Banking (volle IBAN, protokolliert) – im PoC umgesetzt | P1 |
| SEPA-Lastschriftdatei (pain.008.001.08) erzeugen – im PoC umgesetzt: Lastschriftlauf je Stichtag (Vorschau, ein Sammler je Sequenz FRST/RCUR/OOFF und Einzugstag, EndToEndId = Rechnungsnummer, Verwendungszweck transliteriert ≤ 140 Zeichen, BIC oder NOTPROVIDED), Status erstellt → übergeben → gebucht bzw. storniert, keine Rechnung doppelt, „gebucht“ legt Lastschrift-Zahlungen an und schaltet das Mandat auf Folgelastschrift, Download protokolliert | P1 |
| Bankverbindung & SEPA in der Verwaltung (Kontoinhaber, IBAN, BIC, Bank, Gläubiger-ID mit Warnung bei der Test-ID, Vorlauf, Rücklastschriftgebühr) – gespeichert vor Konfiguration, protokolliert – im PoC umgesetzt | P1 |
| Rücklastschriften – im PoC umgesetzt: Erfassen mit Datum, R-Code (deutsche Texte) und Gebühr; Gegenbuchung, Gebühr als Forderung, Rechnung wieder offen fürs Mahnwesen; bei endgültigen Gründen (AC04, AC06, MD01, MD06 …) Mandat widerrufen und Überweisung; Hinweis ab 2 Rückgaben in 12 Monaten; Mail an das Mitglied (Postausgang) | P1 |
| Selbstpflege der Bankverbindung durch Mitglieder – im PoC umgesetzt: Online-Mandat im Profil (IBAN geprüft, Mandatstext, Zustimmung, Zeitpunkt und IP gespeichert), Status „zu prüfen“ bis zur Bestätigung durch den Kassenwart (bestätigen/ablehnen mit Grund, Zähler am Reiter), Widerruf durch das Mitglied, Mails, Begrenzung je Tag | P1 |
| Bankanschluss (Hibiscus): pain.008 hochladen, Kontoumsätze/Rückgaben (CAMT.053/054) abholen und über die EndToEndId zuordnen | P2 |
| Kontoauszug-Import (CAMT.053), automatische Zuordnung der Zahlungen zu Sollbuchungen | P2 |
| Offene Posten, Mahnwesen | P2 |
| Zuwendungsbestätigungen nach amtlichem Muster (Spenden, Mitgliedsbeiträge) | P2 |
| Export für Steuerberater (DATEV-CSV) | P3 |
| Kassenbuch / Buchhaltung nach Sphären der Gemeinnützigkeit | **bewusst nicht geplant** – bleibt bei Kassenwartin bzw. Steuerberater (GoBD), versorgt über den Export |

### C. Boote der Mitglieder

| Feature | Prio |
|---|---|
| Boot: Name, Typ, Länge, Breite, Tiefgang, Gewicht, Kennzeichen, Eigner (auch Eignergemeinschaft) | P1 |
| Versicherungsnachweis mit Ablaufdatum und Erinnerung | P1 |
| Fotos und Dokumente zum Boot | P3 |

### D. Hafen & Halle (Hafenwart)

| Feature | Prio |
|---|---|
| Steganlage → Steg → Platz mit Maximalmaßen (Länge, Breite, Tiefgang), Strom/Wasser | P1 |
| Belegung je Saison, Zuordnung Boot ↔ Platz, Plausibilitätsprüfung der Maße | P1 |
| **Hafenbelegung grafisch:** Lageplan (SVG) mit Plätzen, farbig nach Status (belegt, frei, Gast, abwesend, gesperrt); Platz anklicken → Details; Zuweisen per Auswahl | P1 |
| Warteliste mit nachvollziehbarer Rangfolge (Datum, Kriterien) und Vergabeprotokoll | P1 |
| Liegeplatzgebühren nach Bootslänge oder Fläche → Zusatzbetrag im Abrechnungslauf | P1 |
| Plan-Editor: Stege und Plätze im Lageplan anlegen und verschieben | P2 |
| Abwesenheitsmeldung durch den Eigner → Platz für Gastlieger frei | P2 |
| Gastlieger: Belegung, Hafengeld, Quittung | P2 |
| Strom-Zählerstände am Steg und Abrechnung | P3 |

### E. Winterlager

| Feature | Prio |
|---|---|
| Hallen- und Freiplätze, Bootsböcke, Trailer; grafischer Belegungsplan analog zum Hafen | P2 |
| Gebühren → Zusatzbetrag im Abrechnungslauf | P2 |

### F. Kranen & Slippen

| Feature | Prio |
|---|---|
| Krantage als Event; Mitglieder buchen Zeitfenster | P2 |
| Reihenfolge, Gewichtsgrenze des Krans, Kranliste als PDF | P2 |

### G. Events & Kalender

| Feature | Prio |
|---|---|
| Vereinskalender (Monat/Woche/Liste) mit Eventarten: Arbeitsdienst, Feierabendsegeln, Krantag, Regatta, Versammlung, Training, Feier … | P1 |
| Event: Titel, Beschreibung, Ort, Zeit, Serientermine (z. B. jeden Mittwoch Feierabendsegeln), Verantwortliche | P1 |
| Anmeldung mit Teilnehmerlimit, Warteliste, Abmeldung bis Frist | P1 |
| Sichtbarkeit je Event: öffentlich, Mitglieder, Gruppe (z. B. Jugend, Vorstand) | P1 |
| Erinnerung per Mail vor dem Event, Mail bei Absage oder Änderung | P2 |
| Kalender-Abo (iCal-Feed, persönlich und je Eventart) | P2 |
| Event-Chat (siehe Chat) | P1 |
| Event-Details aus dem CMS | P2 |
| Bei Feierabendsegeln: Bootszuteilung (Vereinsboote, Skipper/Crew) | P3 |

### H. Arbeitsdienst

| Feature | Prio |
|---|---|
| Sollstunden je Mitglied und Jahr (nach Beitragsgruppe, Befreiungen) | P1 |
| Arbeitsdienst-Termine als Events mit Aufgaben und Plätzen | P1 |
| Stunden erfassen, Bestätigung durch Verantwortliche | P1 |
| Ersatzzahlung für fehlende Stunden automatisch in den Abrechnungslauf | P1 |
| Übersicht für Mitglieder: geleistet / offen | P1 |

### I. Vereinsboote

| Feature | Prio |
|---|---|
| Buchungskalender je Boot | P2 |
| Befähigung als Voraussetzung (SBF, vereinsinterne Freigabe; optional Zertifikat aus OnlineTraining) | P2 |
| Fahrtenbuch, Schadensmeldung mit Foto, Status und Zuständigkeit, Wartungsplan | P2 |
| Ausfahrtsmeldung mit Rückmeldung (Sicherheit, vor allem Jugend) | P3 |

### J. Chat

| Feature | Prio |
|---|---|
| Kanäle: Verein gesamt, Gruppen (Jugend, Vorstand, Hafen …), je Event, Direktnachrichten | P1 |
| Moderation: Kanal-Admins, Nachricht melden/löschen, Nutzungsregeln (Rechtstexte aus dem Kern) | P1 |
| Ungelesen-Zähler, Erwähnungen (@Name) | P1 |
| Echtzeit über SignalR, Fallback per Polling | P1 |
| **Benachrichtigung per Mail**, im Profil einstellbar: aus · sofort · gesammelt (täglich), je Kanal; nur Erwähnungen | P1 |
| **Benachrichtigung per Signal** (optional): Nummer im Profil per Code bestätigen, Weg Mail · Signal · beides; Volltext mit Link; Versand über den Postausgang (signal-cli-rest-api); Einrichtung unter Verwaltung → Signal-Versand inkl. Registrierung der Vereinsnummer | P2 |
| **Austausch mit OnlineTraining** (aktivierbar): Kommentare aus Trainings-Teams (`TeamComment`) erscheinen im Chat und umgekehrt | P3 |
| Dateianhänge / Bilder | P3 |
| **Reaktionen** auf Nachrichten: 👍 ❤️ 😂 😮 😢 👏 ⛵ ⚓ je Konto und Symbol einmal, erneut tippen nimmt sie zurück; Anzahl unter der Nachricht, eigene hervorgehoben, Namen im Tooltip; live per SignalR (`reaktion`); nicht bei gelöschten, ausgeblendeten Nachrichten und in inaktiven Kanälen. API `POST /api/chat/nachrichten/{id}/reaktion` | P2 | umgesetzt |

### K. CMS für Trainingsleiter

| Feature | Prio |
|---|---|
| Seiten und Abschnitte pflegen: Event-Details, Regeln (Hafenordnung, Bootsnutzung, Sicherheitsregeln), Infos für Neumitglieder | P2 |
| Editor (Markdown oder WYSIWYG) mit Bildern; Entwurf / veröffentlicht; Versionen | P2 |
| Rechte: Trainingsleiter pflegen ihre Bereiche, Vorstand alles | P2 |
| Sichtbarkeit: öffentlich (Vereinswebsite), Mitglieder, Gruppe | P2 |
| Einbindung in Events (Detailseite) und Vereinsboote (Regeln vor der Buchung bestätigen) | P3 |

### L. Schlüssel & Spinde

| Feature | Prio |
|---|---|
| Schlüssel/Transponder: Ausgabe, Rückgabe, Pfand, Protokoll | P2 |
| Spinde: Belegung, Gebühr → Abrechnungslauf | P3 |

### L2. Kassenbuch (Barkasse, aktivierbar)

Modul `kassenbuch`, zunächst abgeschaltet; Zugriff für Admin, Geschäftsstelle und Kassenwart (`kassenbuch.lesen` /
`kassenbuch.bearbeiten`).

| Feature | Prio | Stand |
|---|---|---|
| Einnahmen/Ausgaben mit fortlaufender Nummer je Jahr, Datum, Betrag, Kategorie, Verwendungszweck, Beleg-Nr., erfasst von/am | P2 | umgesetzt |
| Laufender Saldo je Zeile, Vortrag aus dem Vorjahr, Anfangsbestand als erste Buchung, Filter Jahr/Monat | P2 | umgesetzt |
| GoBD: kein Ändern/Löschen, Korrektur per Storno (Gegenbuchung mit Verweis), Bestand nie negativ, Änderungsprotokoll | P2 | umgesetzt |
| Kassenzählung (Kassensturz) mit Differenz zum Buchbestand | P2 | umgesetzt |
| CSV-Export eines Zeitraums für den Steuerberater | P2 | umgesetzt |
| KI-Assistent kann Kassenbuch und Saldo lesen | P3 | umgesetzt |
| Belege als Datei anhängen (PDF/Foto, max. 10 MB, SHA-256; auch nachträglich; entfernen nur durch Hochladende binnen 24 h; Protokoll) | P3 | umgesetzt |
| Kategorien je Einnahme/Ausgabe pflegbar (anlegen, umbenennen, sortieren, deaktivieren; löschen nur unbenutzt), Anfangsbestand fest | P2 | umgesetzt |
| Festschreibung bis zu einem Datum (GoBD, unumkehrbar): danach keine Buchung/Zählung/Beleg-Entfernung bis dahin, Storno heute erlaubt | P2 | umgesetzt |
| Anfangsbestand nachträglich (Hinweis + Knopf, Datum ≤ erste Buchung, steht am Tag zuerst) | P2 | umgesetzt |
| PDF-Ausdruck eines Jahres/Monats (A4 quer, Vortrag, Saldo, Summen, Storno- und Beleg-Markierung, „Seite x von y“) | P3 | umgesetzt |

### L3. Tidenkalender & Wetter (Modul `tiden`)

| Feature | Prio | Stand |
|---|---|---|
| HW/NW je Hafen und Revier: BSH-Vorhersage (mit Windeinfluss), danach eigenes harmonisches Modell bzw. Mondnäherung; Tagesverlauf als Kurve; PDF Monat/Jahr | P2 | umgesetzt |
| Startseite: nächste Tiden des gewählten Hafens mit DWD-Wetterwarnungen (Gemeinde und Küstengebiet) | P2 | umgesetzt |
| Startseite ganz oben, solange ich an Bord gemeldet bin: Boot (Link), Einstiegszeit, Mitfahrer; „Aussteigen“ mit Zeitpunkt (Vorgabe jetzt, unverändert = Zeitpunkt des Klicks) und [P] GPS-Position; als Verwalter mit weiteren an Bord „Fahrt Ende – alle von Bord“ oder „Nur ich von Bord“ | P2 | umgesetzt |
| **Wettervorhersage je Tag** in der Tidentabelle: DWD MOSMIX_L der nächstgelegenen Station (Open Data, KMZ), Symbol aus dem markantesten Wetter 6–21 Uhr bzw. der Bewölkung, Höchst-/Tiefsttemperatur, Niederschlag mm mit Wahrscheinlichkeit, Wind tagsüber in Bft/kn mit Richtungspfeil, stärkste Böe; Klick zeigt die Werte alle drei Stunden, auch im Tagesverlauf; mobil kompakt in der Tageszelle | P3 | umgesetzt |
| Station je Hafen nach Lage des Pegels (Helgoland, List, St. Peter-Ording, Norderney, Bremerhaven, Cuxhaven, Hamburg, Emden, Bremen), überschreibbar per `TidenWetter:Stationen:<hafen>`; Vorgabe ohne Lage `TidenWetter:Standard` (10224 Bremen); abschaltbar mit `TidenWetter:Aus` | P3 | umgesetzt |
| Zwischenspeicher je Station 1 h, nach Fehler letztes Ergebnis bis 24 h; ohne DWD zeigt der Kalender die Tiden mit Hinweis „Wettervorhersage derzeit nicht verfügbar“ | P3 | umgesetzt |
| KI-Assistent: Werkzeug `wetter` (Vorhersage je Tag für einen Hafen) | P3 | umgesetzt |
| DWD-Abrufe ohne TLS-Sitzungswiederaufnahme (Fehler „invalid session id“ unter OpenSSL 3), Verbindungen max. 2 min, ein Wiederholversuch bei TLS-Fehler | P2 | umgesetzt |
| Seite heißt „Tidenkalender & Wetter“; Ansichten **Tabelle / Tagesverlauf / Karte** (in Adresse `?ansicht=` und im Browser gemerkt) | P2 | umgesetzt |
| Windpfeile: Optionen **„Länge nach Windstärke“** (an; aus = alle wie 4 Bft) und **„Farbe nach Windstärke“** (aus; fließender Verlauf grau – blau – grün – Gelb bei 6 Bft – orange – Rot – Dunkelrot bei 12 Bft, aus den Knoten stetig gerechnet, Farbskala in der Legende) | P2 | umgesetzt |
| Ebene **„Winddrehung“** (aus, gemerkt): am Windpfeil je Stunde bis zum gewählten Zeitpunkt ein Kreissektor von Richtung zu Richtung, Grau von hell (bald) bis schwarz (später), spätere oben; Ebene **„Uhr“**: analoge Uhr oben rechts mit dem dargestellten Zeitpunkt (deutsche Zeit, Nacht dunkel) | P2 | umgesetzt |
| **Vorladen der Kartendaten** im Hintergrund (alle 10 min; Strömung und Windmodelle ab ¾ ihrer Gültigkeit neu, DWD-Wind der Kartenstationen, Prüfung Gewässer/Seezeichen; `App:Karte:Vorladen`); Anfragen bekommen sofort die vorhandenen Daten, ohne Daten nach höchstens 2,5 s „wird geladen“ mit Fortschritt in Prozent, die Karte fragt alle 2 s nach | P2 | umgesetzt |
| **Datenabrufe im Protokoll**: jeder Abruf bei externen Diensten (DWD, BSH, Open-Meteo, Overpass/OpenStreetMap, osmdata, OpenSeaMap) als Aktion „Datenabruf“ mit Quelle, Adresse (gekürzt), Status, Größe und Dauer bzw. Fehler; zentral für alle HttpClients außer dem KI-Assistenten, Filter „Datenabrufe“ | P2 | umgesetzt |
| **Absprung zur Trainingsplattform** ohne zweite Anmeldung: Verwaltung → Trainingsplattform (Adresse, gemeinsames Geheimnis von der Plattform, verschlüsselt), Menüpunkt „Trainingsplattform ↗“ öffnet `{Url}/sso#token=…` in neuem Tab; Token HMAC-SHA256 mit E-Mail, Name, Konto-Id, 2 min gültig, einmalig (`jti`), Absprung protokolliert; die Plattform legt unbekannte Benutzer als Teilnehmer an (`POST /api/training/absprung`) | P2 | umgesetzt |
| **Karte „Revier Nordsee/Ostsee“** vom IJsselmeer bis Stockholm (3,5–19,5° O, 52,2–60,0° N; Gewässer, Seezeichen und Marinas in Teilgebieten abgefragt, kleine Flüsse nur an der deutschen Küste und nur mit der Ebene „Kleine Gewässer“ (aus); befahrbare Binnenseen wie IJsselmeer, Müritz, Mälaren und Vänern nach Namen abgefragt und auf allen Zoomstufen als Wasser, `GET /api/tiden/karte/seen`): eigene Seekarte als SVG ohne fremde Kartendienste – Wasser, Land, Küstenlinie aus den OSM-Wasserflächen (osmdata.openstreetmap.de), vom Server einmalig geladen und als Kacheln Zoom 5–10 gebaut (Clipper2), im Browser mit ETag lange zwischengespeichert; Verschieben/Zoomen mit Maus, Rad, Fingern und Knöpfen, mobil 70 % Bildschirmhöhe; „Karte wird vorbereitet …“ bis zum ersten Bau | P2 | umgesetzt |
| Häfen auf der Karte: Punkt und Name, wenn Platz ist Wettersymbol, Wind (Pfeil + Bft) und Wasserstand der nächsten 24 h als Minikurve mit HW/NW (gewählter Hafen immer); Klick: Wasserstand jetzt mit Tendenz, nächstes HW/NW, Kurve mit Uhrzeiten, Wetter, Sprung zu Tabelle/Tagesverlauf | P2 | umgesetzt |
| Chat-Nachrichten mit Ortsangabe auf der Karte: nur lesbare Kanäle (Mitgliedschaft, nicht archiviert, nicht ausgeblendet), ohne gelöschte und fremde moderierte, höchstens 21 Tage; gebündelt als schwarzer Kreis mit Anzahl, Deckkraft nach neuester Nachricht (heute 100 %, gestern 80 %, linear bis 0 % nach 21 Tagen); Klick öffnet die Nachricht (`/chat/<kanal>?nachricht=<id>`, hervorgehoben) bzw. eine Liste mit Vorschaubild | P2 | umgesetzt |
| Ebene „Seezeichen“ (aus, gemerkt): Symbole wie in der Seekarte bzw. im Simulator des Trainingsportals, statisch – Tonnen/Baken nach Form (`seamark:buoy_*/beacon_*:shape`), Farben und Farbmuster (waagerecht/senkrecht), Toppzeichen (`seamark:topmark:*`, bei Kardinalzeichen nach IALA ergänzt), Lichtschein in Feuerfarbe, Leuchtturm als Stern, Feuerschiff als Rumpf; maßstabsabhängig (Überblick nur Leuchttürme/Feuerschiffe, ab Zoom 9 befeuerte Kardinal-/Ansteuerungszeichen, ab 10–11,5 alle), Entflechtung nach Wichtigkeit; Tooltip/Klick: Art, Name, Kennung (z. B. „Fl(2) G 9s“, Sektorenfeuer „Oc WRG 6s“) mit Erklärung, Farbe, Toppzeichen, Position. Eine Overpass-Abfrage für das ganze Revier (Tonnen, Baken, Feuer, Leuchttürme, rund 30–50 Tsd. Punkte), kompakt gespeichert (`karte/seezeichen-v2.json`, 30 Tage), Auslieferung je Zoom-8-Kachel (`/api/tiden/karte/seezeichen/{x}/{y}`) | P3 | umgesetzt |
| Oben gewählter Hafen auf der Karte hervorgehoben (größerer Punkt mit Hof, Name auf hellem Grund, Einzelheiten immer); Klick auf einen Hafen der Karte wählt ihn oben aus (Revier, Hafen, Adresse, Browser-Gedächtnis), die Karte bleibt | P2 | umgesetzt |
| Ebene „Wind“ (aus, gemerkt): Pfeile in Zugrichtung, Länge/Stärke nach Beaufort, Bft-Zahl am Pfeilende, Tooltip mit Richtung, kn und Böen; MOSMIX-Stationen der Nordsee plus Schleswig, Kiel-Leuchtturm, Kiel-Holtenau, Rostock-Warnemünde, Arkona, erweiterbar über `TidenWetter:KartenStationen` (Id, Name, Breite, Laenge) bzw. abwählbar über `TidenWetter:KartenOhne`; nicht abrufbare Stationen „nicht verfügbar“ | P3 | umgesetzt |
| Ebene „Strömung“ (aus, gemerkt, nur wenn eingerichtet): Pfeilraster (wohin, Länge nach kn, Zahl ab Zoom 8); Quelle `App:Karte:Stroemung:Quelle` = `Aus` (Vorgabe) / `OpenMeteo` (Marine-API, SMOC) / `OgcFeatures` (OGC API Features, z. B. BSH-ldproxy, Adresse und Feldnamen einstellbar); 1 h zwischengespeichert, nach Fehler 10 min Pause, „Strömung derzeit nicht verfügbar“ | P3 | umgesetzt |
| Zeitwahl für Wind und Strömung: jetzt, +1 h … +48 h in Stundenschritten (◀ ▶); Tidenkurven der Häfen (72 h vom Server) verschieben sich mit, Markierung des gewählten Zeitpunkts und Wasserstand dazu im Hafenfenster; Legende der eingeschalteten Ebenen, Quellenangaben (DWD, Strömungsquelle, OpenSeaMap) unten rechts; mobil Ebenen im Menü „Ebenen ▾“ | P3 | umgesetzt |
| **Orte markieren** per Rechtsklick bzw. langem Halten (600 ms, Finger) an Land oder auf See: Name, Kategorie (Hafen, Marina, Ankerplatz, Strand & Bucht, Gaststätte), *persönlich/privat* oder *für alle im Verein*, Lage aus der Stelle, optional GPS des Geräts oder Position aus einem Foto (EXIF); Einträge wie im Chat mit 0–5 Sternen, Langtext (4000) und bis zu 6 Fotos (verkleinert, serverseitig neu kodiert, zählen zum Speicherplatz, unter „Meine Daten“ löschbar); mit Boot ([B]-Regeln) zusätzlich privater Logbucheintrag „📍 Name (Kategorie) ★★★★☆“ mit Position und erstem Foto; Chat-Pseudokanal **[O] Orte** (öffentliche und eigene private, auch in „Alle gewählten“, Klick öffnet `/tiden?ansicht=karte&ort=<id>`); Ändern/Löschen eigener Orte und Einträge, öffentliche auch mit `chat.moderieren`; privat stellen nur ohne fremde Einträge. API `/api/tiden/orte` | P2 | umgesetzt |
| Ebene „Markierte Orte“ (an, gemerkt): Raute je Ort in der Farbe des Schnitts (neueste Bewertung je Konto, gerundet): grün 5★, hellgrün 4★, gelb 3★, orange 2★, rot 1★, schwarz 0★, grau ohne Bewertung; private gestrichelt, Name ab Zoom 9, Legende | P2 | umgesetzt |
| **Flüsse und Kanäle** als Wasserlinien unter allen Ebenen: Bundeswasserstraßen (CEMT) und Gewässer mit Freigabe für Boote/Schiffe aus OSM (Overpass, Gebiet 6,5–14,5° O, 52,9–55,2° N), vereinfacht (Douglas-Peucker 12 m), Breite aus `width` bzw. nach Art und CEMT-Klasse, mindestens 1,4/2,2 px; 30 Tage gespeichert (`karte/gewaesser-v1.json`), `GET /api/tiden/karte/fluesse?v=` einen Tag im Browser | P2 | umgesetzt |
| Ebene **„Schleusen“** (an, gemerkt, ab Zoom 8): Kammern gleichen Namens gebündelt; Fenster mit UKW-Kanal (`vhf`), Betriebszeiten (`opening_hours`, deutsch), Telefon, Website, Hinweis auf ELWIS, „nicht zur Navigation“; **Vereinsangaben** (UKW, Telefon, Zeiten, Hinweis, Quelle, geprüft am) mit `hafen.bearbeiten` pflegen bzw. entfernen, gehen den OSM-Daten vor (`tiden.schleusen_infos`, `PUT`/`DELETE /api/tiden/karte/schleusen`). Overpass: Hauptserver und zwei Ausweichserver | P2 | umgesetzt |
| **Binnenwasserflächen** ab Zoom 10: Hafenbecken, Becken (unbenannt erst ab 2 ha), Schleusenkammern, Kanäle, Flussufer, Lagunen aus OSM (Wege und Multipolygone, Ringe zusammengesetzt, Douglas-Peucker 4 m, ab 1500 m²), je Kachel Zoom 8 (`GET /api/tiden/karte/flaechen/{x}/{y}?v=`), gespeichert `karte/gewaesser-flaechen-v1.json`; Produktion mit voller Küstenlinie (`KARTE_DETAIL=voll`, Kacheln bis Zoom 12, Ansicht bis 15) | P2 | umgesetzt |
| **Karte als eigener Menüpunkt** `/karte` nach „Tiden & Wetter“ (alte Links `/tiden?ansicht=karte` werden umgeleitet); Hafenfenster „Tabelle“/„Tagesverlauf“ wechselt in den Tidenkalender | P2 | umgesetzt |
| **Windquellen** zur Auswahl (gemerkt): DWD-Stationen (MOSMIX) oder Modellraster über See aus Open-Meteo in einem Abruf (ICON-D2, ICON-EU, HARMONIE-AROME KNMI/DMI, ARPEGE, ECMWF IFS, GFS; Raster 0,8° × 0,5° ohne Landpunkte plus bis zu 120 Punkte etwa alle 10 km auf breiten schiffbaren Flüssen und Kanälen wie Elbe, Weser, Ems und Nord-Ostsee-Kanal mit Flussnamen, 3 h vorgehalten), je Quelle Anbieter, Raster, Lauftakt und gemessene Reichweite (`GET /api/tiden/karte/wind/quellen`, `GET /api/tiden/karte/wind/modell/{quelle}`) | P2 | umgesetzt |
| **Eigene Windvorhersage** „Eigene Mischung“: gewichtetes Mittel der Modelle (Gewicht nach Auflösung), Richtung als Vektormittel, Streuung (kn, Grad) und Modellanzahl je Punkt; unsichere Pfeile (≥ 5 kn oder ≥ 35°) blass gestrichelt | P2 | umgesetzt |
| Ebene **„Tidenhäfen“** (an, gemerkt): Hafenpunkte mit Tidenauskunft aus- und einblenden | P2 | umgesetzt |
| Ebene **„OpenSeaMap komplett“** (aus, gemerkt): Seezeichen-Rasterkacheln von OpenSeaMap über eigenen Server (`GET /api/tiden/karte/openseamap/{z}/{x}/{y}`, ohne Anmeldung, nur Kartengebiet und Zoom 6–16, Plattencache `karte/openseamap/` 30 Tage, höchstens 4 Abrufe gleichzeitig), Quellenangabe CC BY-SA | P2 | umgesetzt |
| Ebene **„Namen“** (an, gemerkt): Beschriftungen aller Objekte aus, nur der gewählte Hafen bleibt beschriftet | P2 | umgesetzt |
| **Alle Flüsse und benannten Kanäle** aus OSM (zusätzlich zu den schiffbaren mit CEMT/boat/ship): als „klein“ markiert (Vereinfachung 20 m, Breite 12/10 m geschätzt), gezeichnet ab Zoom 9; Datei `gewaesser-v3.json` | P2 | umgesetzt |
| **Treffer mit Toleranz** auf der Karte: nächstes Element (Hafen, Ort, Seezeichen, Chat, Schleuse, Marina) zum Mauszeiger wird ab 18 px umkreist und benannt, Klick wählt es; Fingertipp wählt das nächste im Umkreis von 32 px | P2 | umgesetzt |
| Ebene **„Marinas“** (an, gemerkt, ab Zoom 9): `leisure=marina` aus OSM mit Liegeplätzen (`capacity`), UKW, Telefon, Website; „Als Ort markieren“ öffnet einen neuen Ort mit Name und Kategorie Marina; Marinas mit markiertem Ort im Umkreis von 150 m zeigen die Raute statt des Ankers („Markierten Ort öffnen“). Doppelklick bzw. Doppeltipp zoomt eine Stufe hinein | P2 | umgesetzt |
| Ebene „Seezeichen“ mit drei Stufen: aus / Symbole (wie bisher) / Farbpunkte (kleiner Punkt in der Farbe der Tonne bzw. des Lichts, dichter entflochten, ohne Beschriftung, antippbar); gemerkt | P2 | umgesetzt |
| Ebene „Maßstab (km und sm)“ (an, gemerkt): zwei Balken unten rechts für die Breite der Kartenmitte, runde Werte 1/2/5·10ⁿ | P2 | umgesetzt |
| **Distanzkreise** um einen Hafen, ein Seezeichen, einen Ort oder eine per Rechtsklick/langem Halten gewählte Stelle („◎ Distanzkreise“): Großkreis-Ringe in Seemeilen oder Kilometern (umschaltbar, gemerkt), Abstand nach Zoom, bis an den Rand des Ausschnitts, beschriftet; Leiste über der Karte mit Lage, Einheit und „entfernen“ | P2 | umgesetzt |
| Erklärungen (Legende) und Quellenangaben stehen unter der Karte, nicht in ihr | P2 | umgesetzt |
| Kartendaten © OpenStreetMap-Mitwirkende (ODbL) unter der Karte; Detailstufe `App:Karte:Detail` (`vereinfacht`/`voll`), `App:Karte:AutoLaden`, `App:Karte:ErneuernTage` (90) | P3 | umgesetzt |

### M. Kopplung mit OnlineTraining (aktivierbar)

| Feature | Prio |
|---|---|
| **SSO:** ein Konto für beide Anwendungen | P2 |
| Chat-/Kommentar-Austausch (siehe Chat) | P3 |
| Zertifikate aus OnlineTraining als Befähigungsnachweis (Prüfcode `/verify/<code>`) | P3 |
| Wetter- und Pegeldaten aus OnlineTraining (z. B. im Kran- oder Eventkalender) | P3 |

**Hinweis zum SSO:** OnlineTraining nutzt heute eigene Bearer-Tokens aus seiner Datenbank. Für echtes SSO braucht
es einen gemeinsamen Identitätsdienst, z. B. OpenID Connect (OpenIddict im gemeinsamen Kern oder ein eigener Dienst).
Beide Anwendungen melden sich dort an. Die Kontenzusammenführung bestehender OnlineTraining-Konten wird geplant
(Abgleich per E-Mail mit Bestätigung).

---

## 4. Nicht-funktionale Anforderungen

### Skalierung (Ziel 20.000 Mitglieder)

- Listen nur mit serverseitigem Paging, Filtern und Sortieren; Indizes für alle Such- und Filterfelder.
- Abrechnungslauf, SEPA-Datei, Serienmails und Importe als **Hintergrundaufträge** mit Fortschritt und Protokoll.
- Mailversand über eine Warteschlange mit Rate-Limit (Provider-Grenzen), Bounces erfassen.
- SEPA-Dateien bei Bedarf nach Anzahl/Betrag aufteilen (Bankgrenzen).
- Chat: Nachrichten paginiert laden, Archiv, Aufbewahrungsfrist.
- Lasttest mit 20.000 Mitgliedern, 2.000 Booten und 500 Liegeplätzen als Testdaten.

### Datenschutz und Sicherheit

- Höherer Schutzbedarf als OnlineTraining (IBAN, Mandate, Geburtsdaten, Rückstände): eigene Datenbank,
  verschlüsselte Backups an einem zweiten Ort, Wiederherstellung regelmäßig testen.
- **Rechte je Funktion:** Hafenwart sieht Boote und Liegeplätze, aber keine Bankdaten; Kassenwartin sieht Finanzen;
  Trainingsleiter sehen Events/CMS und ihre Gruppen.
- Zwei-Faktor-Anmeldung für Admin, Vorstand und Kasse.
- Änderungsprotokoll (wer hat wann was geändert) für Mitglieder-, Bank- und Finanzdaten.
- Verzeichnis der Verarbeitungstätigkeiten, Löschkonzept (z. B. Aufbewahrungsfristen nach Austritt), Auskunft nach
  Art. 15 DSGVO über den Datenexport des Kerns.

### Rollen (Vorschlag)

| Rolle | Rechte |
|---|---|
| Admin | Technik, Module, alle Daten |
| Vorstand | Mitglieder, Freigaben, Berichte |
| Kassenwartin | Beiträge, SEPA, offene Posten, Zuwendungsbestätigungen |
| Hafenwart | Boote, Liegeplätze, Winterlager, Kranen, Gastlieger |
| Trainingsleiter | Events, CMS-Bereiche, Gruppen, Vereinsboote |
| Mitglied | Eigene Daten, Kalender, Anmeldungen, Chat, Arbeitsstunden |

---

## 5. Vorschlag für den ersten Einsatz (MVP)

1. Gemeinsamer Kern ausgelagert, OnlineTraining nutzt ihn
2. Mitglieder inkl. Excel-Import und Rollen
3. Beiträge & SEPA (Abrechnungslauf, Mandate, pain.008)
4. Boote, Liegeplätze mit grafischer Hafenbelegung
5. Events & Kalender, Arbeitsdienst
6. Chat mit Mail-Benachrichtigung
7. Modulverwaltung

Danach: CMS, SSO, Winterlager, Kranen, Vereinsboote.

---

## 6. Offene Fragen

1. **Trainingsleiter:** dieselbe Rolle wie „Ausbilder“ in OnlineTraining?
2. **Chat:** Sollen auch Nicht-Mitglieder (z. B. Teilnehmer aus OnlineTraining, Gastlieger) schreiben dürfen?
3. **SSO:** führend ist welches Konto, wenn Mitglied und Trainingsteilnehmer dieselbe Person sind, aber
   unterschiedliche E-Mail-Adressen haben?
4. **Excel:** Beispieldatei (anonymisiert) mit allen heutigen Spalten, um den Import zu planen – **steht noch aus**.
5. **Hafen:** Nummerierung ab dem Tor links – wie geht es weiter? Am Oststeg entlang nach Norden, dann Nordsteg,
   Mittelsteg, Weststeg? Werden die Außenseiten (z. B. Weststeg zum Strom) mitgezählt, und haben die Stege Namen?
6. **Hafen:** Welche Plätze fallen bei Niedrigwasser trocken, und welche Boote dürfen dort liegen?

---

## 7. Hafen SV „Weser“ – Ausgangslage für die grafische Belegung

Grundlage: Luftbild (Stand 2026) und die Steg-Geometrie aus OpenStreetMap, die OnlineTraining bereits für den
Segel-Simulator nutzt (`frontend/src/sim/revier/weser-bremen.json`, Eintrag „Segelverein „Weser“ e. V. von 1884“).

**Aufbau (aus dem Luftbild, Zählung geschätzt):**

| Bereich | Beschreibung | Plätze (ca.) |
|---|---|---|
| Weststeg | Längssteg an der Stromseite, Boote außen (Jollen, Dingis) und innen | 10 |
| Nordsteg | Längssteg zum Ufer, Boote an der Innenseite, größere Motorboote | 4 |
| Mittelsteg | Stichsteg vom Nordsteg nach Süden mit drei Paaren Auslegern | 10 |
| Oststeg | Längssteg mit kurzen Fingerstegen an der Innenseite, überwiegend Jollen und kleine Kielboote | 13 |
| Zugang | Brücke von Südost an Land, mit **Tor** am Übergang zum Oststeg | – |
| Ponton „Seemann“ (Süd) | Separater Ponton vor dem Hafen am Strom – **kein Liegeplatz** (Stand Hafenwart-Info 2026-12-05) | 0 |

Insgesamt grob **37 Plätze**; die genaue Zahl muss der Hafenwart bestätigen.

**Nummerierung:** beginnt **am Tor links**, also am Südende des Oststegs (von Land kommend auf der linken Seite).
Noch offen: in welcher Richtung und Reihenfolge weitergezählt wird (siehe Offene Fragen).

**Folgerungen für das Datenmodell:**

- Plätze an **Längsseite**, an **Auslegern** und an **Fingerstegen** unterscheiden (Platzart); Längsseitsplätze haben
  eine nutzbare Länge statt fester Boxbreite.
- **Tide:** Das Luftbild zeigt trockenfallende Flächen im Hafenbecken. Je Platz daher „fällt trocken bei NW“ und eine
  Wassertiefe bei mittlerem Niedrigwasser speichern; bei der Zuweisung mit dem Tiefgang des Boots abgleichen
  (Kielboot vs. Jolle). Pegeldaten liefert OnlineTraining (`/api/tide/weserwehr`).
- **Lageplan:** aus der OSM-Geometrie (ODbL, Quellenangabe nötig) als SVG erzeugen und Plätze darin anlegen.
  Das Luftbild dient nur als Vorlage beim Einzeichnen und wird **nicht** in die Anwendung übernommen
  (Bildrechte des Kartenanbieters).
