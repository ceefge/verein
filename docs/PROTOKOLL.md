# Vereinsverwaltung – Änderungsprotokoll (Audit)

Stand: 2026-12-08 · Status: umgesetzt (Abschnitt 10), Entscheidungen in Abschnitt 9 · Bezug: [ARCHITEKTUR.md](ARCHITEKTUR.md) Abschnitte 5.7 und 6.2,
[FEATURES.md](FEATURES.md) („Änderungsprotokoll“)

## 1. Ziel

- **Jede Änderung** an fachlichen Objekten wird protokolliert: wer, wann, welches Objekt, welche Felder, alter und neuer
  Wert. Das gilt für Mitglieder, Boote, Plätze, Termine, Benutzer, Arbeitsstunden usw.
- **Sicherheitsereignisse** werden ebenfalls protokolliert: Anmeldungen, Fehlversuche, Abmeldungen, Sperren,
  Kennwortwechsel und Rechteänderungen.
- **Jedes Objekt zeigt seine Änderungshistorie** direkt in der Detailansicht.
- **Unter Verwaltung → Protokoll** gibt es eine zentrale Anzeige. Sie lässt sich nach Zeitraum (Standard: letzte 24 h,
  alternativ von–bis), Objekt, Benutzer und Freitext filtern.
- **Schutz der Anmeldung**: Konto- und IP-Sperre nach Fehlversuchen, Hinweis an die Admins per Chat (Abschnitt 2.3).
- **Datenschutzerklärung und Impressum** als öffentliche, im Programm pflegbare Seiten (Abschnitt 7.1).

Abgrenzung zu dem, was es schon gibt:

| Vorhanden | Zweck | Verhältnis zum Protokoll |
|---|---|---|
| `MitgliedEreignis` (Mitgliederhistorie) | fachliche Lebensereignisse mit fachlichem Datum (Eintritt, Beitragsgruppe, Mahnung …), handgeschrieben, für Vorstand lesbar | bleibt; das Protokoll ist die technische, vollständige Ergänzung |
| `BootEreignis` (Bootsakte) | Schäden, Kranen, Notizen | bleibt |
| `/aenderungen` (Git-Änderungshistorie) | Änderungen **an der Software** | anderes Thema, nur der Name ähnelt sich → im Menü „Protokoll“ nennen |

## 2. Was protokolliert wird

### 2.1 Datenänderungen (automatisch)

Erfasst werden alle Entitäten des `VereinDbContext` mit den Aktionen **Angelegt**, **Geändert** und **Gelöscht**.
Dazu gehören zunächst:

| Bereich | Entitäten | Anzeigename („Objekt“) |
|---|---|---|
| Mitglieder | Mitglied, GruppenZugehoerigkeit, Gruppe, Beitragsgruppe, Tarifstufe | „Mitglied 1042 Max Muster“ |
| Hafen | Boot, Platz, Belegung, Bootsmann, Wartelisteneintrag, Schaden, Bereich | „Boot Seeadler“, „Platz A-12“ |
| Termine | Termin, TerminEinladung, Anmeldung | „Termin Ansegeln 01.05.2027“ |
| Arbeitsstunden | Arbeitseinsatz, Stundenzettel | „Stundenzettel Kranen 12.04.2027“ |
| Finanzen | Rechnung, Sollbuchung, Zahlung, Mahnung, MahnPosition, MahnEinstellung, Nummernkreis | „Rechnung 2027-0013“ |
| Plattform | Konto (Benutzer), KontoRolle, Rolle, ModulEinstellung | „Benutzer kasse@verein.local“ |
| Chat | Kanal, KanalMitglied, Kommentar | nur Anlegen/Löschen/Moderation, **kein** Nachrichteninhalt |

**Ausgenommen** sind Daten mit eigenem Verlauf oder mit technischem Charakter: `AuthToken`, `MailAusgang`,
`MailAnhang`, `Nachricht` (Chatinhalt), `MitgliedEreignis`, `BootEreignis` und die Protokolltabelle selbst.

**Unterdrückte Felder**: Bei `PasswordHash` und Token-Hashes wird nur „geändert“ vermerkt, ohne Werte. Die IBAN
erscheint maskiert (`DE…1234`), ebenso jedes Feld, das später mit Data Protection verschlüsselt wird. Lange Texte wie
Anschreiben oder Beschreibungen werden auf 500 Zeichen gekürzt.

### 2.2 Sicherheits- und Sitzungsereignisse (explizit)

Diese Ereignisse ändern keine Fachdaten. Deshalb ruft der jeweilige Dienst sie ausdrücklich auf
(`Protokoll.Ereignis(...)`):

| Ereignis | Quelle | Inhalt |
|---|---|---|
| Anmeldung erfolgreich | `AuthService.LoginAsync` | Konto, IP, User-Agent (gekürzt) |
| Anmeldung fehlgeschlagen | `AuthService.LoginAsync` | eingegebene E-Mail (normalisiert), Grund: unbekannt / Kennwort / gesperrt / IP gesperrt, IP |
| Konto vorübergehend gesperrt, IP gesperrt, Sperre aufgehoben | Anmeldeschutz (2.3), Benutzerverwaltung | Konto bzw. IP, Grund, gesperrt bis, durch wen aufgehoben |
| Abmeldung, Sitzung widerrufen | `LogoutAsync`, `RevokeFamilyAsync` | Konto, Grund (z. B. Token-Wiederverwendung) |
| Kennwort geändert / neu vergeben | Benutzerverwaltung, „Kennwort vergessen“ | Konto, durch wen |
| Konto gesperrt / entsperrt, Rollen geändert | Benutzerverwaltung | kommt bereits aus 2.1, wird als „Sicherheit“ markiert |
| Export / PDF-Liste / Serienmail | Export-Endpunkte (Mitgliederliste, Stundenzettel-Liste, Kalender-PDF, Mahnlauf) | wer, welche Liste, Filter, Anzahl Datensätze |

Token-Refresh wird **nicht** protokolliert, weil er zu viele Einträge ohne Aussagewert erzeugen würde.

### 2.3 Anmeldeschutz: Sperren und Hinweis an die Admins

Entschieden (Frage 4): **beides**, also Sperre und Hinweis.

| Auslöser (gleitendes Fenster 1 h, Werte konfigurierbar) | Folge |
|---|---|
| **5 falsche Kennwörter** für dasselbe Konto | Konto **vorübergehend gesperrt** (Standard 1 h) **und** die IP, von der der 5. Versuch kam, für **1 h gesperrt** |
| **3 unbekannte Benutzernamen** (E-Mail-Adressen ohne Konto) von derselben IP | IP für **1 h gesperrt** |
| Anmeldeversuch von einer gesperrten IP oder auf ein vorübergehend gesperrtes Konto | wird abgewiesen, ohne das Kennwort zu prüfen; Protokolleintrag „Anmeldung fehlgeschlagen – gesperrt“, verlängert die Sperre aber nicht |

- **Protokoll**: Jeder Fehlversuch und jede Sperre bekommt einen Eintrag (Art `Sicherheit`). Die Zähler werden direkt
  aus den Protokolleinträgen „Anmeldung fehlgeschlagen“ der letzten Stunde je Konto bzw. je IP berechnet. Einen
  zweiten Zähler gibt es also nicht.
- **Speicherung der Sperren**: Tabelle `anmeldesperre` (Art Konto/IP, Schlüssel = Konto-ID bzw. IP, `bis`, Grund,
  `aufgehoben_von`). Sie liegt in der Datenbank, damit die Sperren einen Neustart überstehen. Die dauerhafte Sperre
  `Konto.Gesperrt` durch einen Admin bleibt davon getrennt.
- **Hinweis an die Admins per Chat**: Bei jeder neuen Sperre geht eine Nachricht in den Systemkanal **„Sicherheit“**.
  Mitglieder des Kanals sind alle Konten mit `system.benutzer`; der Abgleich läuft wie bei Gruppen. Absender ist
  „System“. Beispiel: „🔒 Konto kasse@verein.local nach 5 falschen Kennwörtern bis 15:42 gesperrt, IP 203.0.113.7
  ebenfalls. [Im Protokoll öffnen]“. Die **Mail** kommt über die bestehende Chat-Benachrichtigung
  (`ChatMailDienst`) und richtet sich nach der Einstellung des jeweiligen Admins (sofort/täglich/aus).
  Damit ein Angriff mit vielen IPs den Kanal nicht flutet, werden höchstens 10 Hinweise je Stunde einzeln gesendet,
  danach kommt eine Sammelmeldung.
- **Aufheben**: In der Benutzerverwaltung zeigt ein gesperrtes Konto „gesperrt bis …“ mit dem Knopf „Sperre aufheben“.
  Unter Verwaltung → **Sicherheit** gibt es den Reiter **„Sperren“** mit allen aktiven IP- und Kontosperren, ebenfalls
  aufhebbar. Jedes Aufheben wird protokolliert.
- **Keine Auskunft für Angreifer**: Die Anmeldemaske antwortet bei falschem Kennwort, unbekanntem Benutzer und
  Kontosperre gleich („Anmeldung fehlgeschlagen“). Bei IP-Sperre kommt HTTP 429 mit „Zu viele Versuche, bitte später
  erneut“, ohne Angabe, ob es das Konto gibt.
- **Bewusste Abwägung**: Ein Angreifer kann ein fremdes Konto absichtlich für 1 h sperren. Das wird hingenommen,
  weil die Sperre zeitlich begrenzt ist und ein Admin sie sofort aufheben kann.
- **Richtige IP**: Hinter Caddy wird die Client-IP aus `X-Forwarded-For` übernommen. Das ist in `Program.cs` mit
  `App:TrustForwardedHeaders` schon vorgesehen und muss in Produktion aktiv sein; sonst würden alle Nutzer unter der
  IP des Caddy-Containers gesperrt. Ein Test prüft das.
- **Einstellungen** (Verwaltung → Sicherheit → Anmeldeschutz; Aufbewahrung unter Verwaltung → Protokoll → Aufbewahrung): Schwellen 5/3, Fenster, Sperrdauer Konto und IP,
  Liste von Ausnahme-IPs (z. B. Vereinsheim), Hinweis per Chat an/aus.

## 3. Datenmodell

Eine Tabelle `protokoll` (Entität `ProtokollEintrag`, in `Verein.Core/Plattform`). Sie wird nur angehängt und nie
geändert:

| Spalte | Typ | Bedeutung |
|---|---|---|
| `id` | uuid (v7) | zeitlich sortierbar |
| `zeit` | timestamptz | Zeitpunkt (UTC, aus `TimeProvider`) |
| `konto_id` | uuid null | handelnder Benutzer; `null` = System (Job, Import, Demodaten) |
| `konto_name` | text | Name/E-Mail **zum Zeitpunkt** der Aktion; bleibt lesbar, auch wenn das Konto gelöscht wird |
| `konto_rolle` | text | Funktion zum Zeitpunkt (z. B. „Geschäftsstelle“), für die anonymisierte Anzeige an Mitglieder |
| `art` | smallint | `Angelegt`, `Geaendert`, `Geloescht`, `Anmeldung`, `AnmeldungFehlgeschlagen`, `Abmeldung`, `Export`, `Sicherheit` |
| `objekt_typ` | text | z. B. `Mitglied`, `Boot`, `Termin`, `Konto` |
| `objekt_id` | uuid null | Primärschlüssel des Objekts |
| `objekt_name` | text | lesbare Bezeichnung zum Zeitpunkt (s. 2.1) |
| `bezug_typ`, `bezug_id` | text / uuid null | übergeordnetes Objekt, damit die Historie es mitzeigt: GruppenZugehoerigkeit → Mitglied, Belegung → Platz **und** Boot (zweiter Eintrag), Anmeldung → Termin, MahnPosition → Mahnung |
| `aenderungen` | jsonb | `[{"feld":"Email","alt":"a@x.de","neu":"b@x.de"}, …]`; bei Angelegt nur `neu`, bei Gelöscht nur `alt` |
| `text` | text | Zusammenfassung für Liste und Freitextsuche, z. B. „E-Mail: a@x.de → b@x.de; Telefon geändert“ |
| `ip` | inet null | nur bei Anmelde- und Sicherheitsereignissen |
| `vorgang_id` | uuid | gleiche ID für alle Einträge **eines** `SaveChanges` bzw. einer Anfrage; damit lassen sich Massenaktionen gruppiert anzeigen, etwa ein Mahnlauf mit 40 Mahnungen oder eine Serienänderung |

**Indizes:** `(zeit desc)`, `(objekt_typ, objekt_id, zeit desc)`, `(bezug_typ, bezug_id, zeit desc)`,
`(konto_id, zeit desc)`. Für die Freitextsuche ein `pg_trgm`-GIN-Index auf `text || ' ' || objekt_name`. Für
PoC-Mengen genügt zunächst `ILIKE`, der Index kommt mit der Migration gleich dazu.

**Unveränderlich:** Die Anwendung hat keine Endpunkte zum Ändern oder Löschen. Zusätzlich lehnt
`SaveChanges` geänderte oder gelöschte `ProtokollEintrag`-Objekte ab. Nur der Aufbewahrungsjob (Abschnitt 7) löscht
alte Einträge, und das per SQL.

## 4. Technische Umsetzung

### 4.1 Erfassung per EF-Core-Interceptor

Ein `ProtokollInterceptor : SaveChangesInterceptor` wird in `AddDbContext` registriert:

1. **`SavingChangesAsync`**: Der Interceptor läuft über den `ChangeTracker` und nimmt alle `Added`/`Modified`/`Deleted`-
   Einträge protokollierter Typen. Bei `Modified` zählen nur Properties mit `IsModified` **und** `alt != neu`.
   Daraus baut er die `ProtokollEintrag`e und hängt sie an denselben Kontext an. Damit liegen sie in **derselben
   Transaktion**: Scheitert die Änderung, entsteht auch kein Protokolleintrag.
2. **Neue IDs**: Alle Entitäten erzeugen ihre IDs selbst (`Guid.CreateVersion7()`). Die ID ist also schon vor dem
   Speichern bekannt, und ein zweiter Schritt nach dem Speichern entfällt.
3. **Wer handelt**: Ein `IAktuellerBenutzer` (scoped) liest `KontoId` und Namen aus dem `HttpContext`. In Jobs,
   Seed und Import liefert er „System“ bzw. den Jobnamen.
4. **Anzeigename und Bezug** kommen aus einer kleinen Registry: je Typ eine Funktion
   `(Entity) → (Name, BezugTyp, BezugId)`. Navigationen werden nicht nachgeladen. Wo nur eine Fremd-ID vorhanden ist,
   z. B. `MitgliedId`, steht im Namen der Wert aus dem Tracker oder die Nummer, die per kurzem Lookup im selben
   Kontext ermittelt wird.
5. **Feldnamen** werden für die Anzeige übersetzt (`Email` → „E-Mail“, `BeitragsgruppeId` → „Beitragsgruppe“). Die
   Übersetzung steht als Dictionary je Typ, mit dem Property-Namen als Rückfall. Fremd-IDs zeigt die Oberfläche als
   Namen. Dafür wird beim Erfassen alt/neu zusätzlich als Text aufgelöst, sofern die Zielentität geladen ist.
6. **Massenänderungen** über `ExecuteUpdate`/`ExecuteDelete` umgehen den Interceptor. Im Code muss es deshalb an
   diesen Stellen einen expliziten `Protokoll.Massenaenderung(...)`-Eintrag geben. Ein Unit-Test sucht im Quelltext
   nach `ExecuteUpdate`/`ExecuteDelete` ohne diesen Aufruf.

### 4.2 Explizite Ereignisse

`Protokoll.Ereignis(db, art, objektTyp, objektId, objektName, text, ip)` hängt einen Eintrag an. Er wird mit dem
nächsten `SaveChanges` des Aufrufers gespeichert, wie heute `Historie.Eintragen`. Fehlgeschlagene Anmeldungen
speichert der Dienst sofort, weil dort sonst nichts gespeichert wird.

### 4.3 Verhältnis zur Mitgliederhistorie

`Historie.Eintragen` bleibt für fachliche Ereignisse. Die Mitglieds-Detailseite bekommt zwei Reiter:
**Historie** (fachlich, wie bisher) und **Änderungen** (Protokoll). So werden die beiden Arten nicht vermischt.

## 5. API

| Methode | Pfad | Recht | Zweck |
|---|---|---|---|
| GET | `/api/protokoll` | `system.protokoll` | zentrale Anzeige mit Filtern (s. u.) |
| GET | `/api/protokoll/objekt/{typ}/{id}` | Leserecht **des Objekts** (z. B. `mitglieder.lesen` für Mitglied, `hafen.lesen` für Boot) | Historie eines Objekts inkl. Bezugseinträgen |
| GET | `/api/protokoll/export.csv` | `system.protokoll` | gefilterte Liste als CSV (wird selbst protokolliert) |
| GET | `/api/protokoll/typen` | `system.protokoll` | Liste der Objekttypen für den Filter |
| GET | `/api/protokoll/eigene` | angemeldet | Historie des eigenen Mitglieds- und Kontodatensatzes inkl. eigener Anmeldungen, Bearbeiter anonymisiert |
| GET / DELETE | `/api/protokoll/sperren`, `/api/protokoll/sperren/{id}` | `system.benutzer` | aktive Sperren anzeigen / aufheben |
| GET / PUT | `/api/protokoll/einstellungen` | `system.protokoll` | Aufbewahrungsfristen und Anmeldeschutz |
| GET / PUT | `/api/rechtliches/{impressum\|datenschutz}` | GET öffentlich, PUT `system.module` | Texte für Impressum und Datenschutzerklärung |

Filterparameter für `/api/protokoll`:

- `von`, `bis` (ISO-Datum/Zeit). Fehlen beide, gilt **jetzt − 24 h bis jetzt**.
- `objektTyp` (mehrfach möglich), `objektId` (optional, z. B. aus einem Link)
- `kontoId` (handelnder Benutzer); `system=true` zeigt nur Systemaktionen
- `art` (mehrfach: Angelegt/Geändert/Gelöscht/Anmeldung/…)
- `q`: Freitext, durchsucht `objekt_name`, `text`, `konto_name` und die Werte in `aenderungen` (case-insensitiv)
- Paging: `limit` (Standard 100, max. 500) und `vor` (Cursor = ID des letzten Eintrags; IDs sind v7, also zeitlich
  sortiert)

**Datenschutz in der Objekt-Historie:** Wer das Objekt lesen, aber z. B. keine Bankdaten sehen darf, bekommt
diese Felder geschwärzt geliefert. Ein Mitglied sieht in der Historie seines eigenen Datensatzes keine Daten anderer
Konten.

**Eigene Historie für Mitglieder** (entschieden, Frage 3): Jedes Mitglied sieht unter „Meine Daten“ die
Änderungshistorie seines Mitgliedsdatensatzes und seines Kontos, dazu die eigenen Anmeldungen und Fehlversuche. Das
hilft auch, fremde Anmeldeversuche zu bemerken. Bearbeiter erscheinen **ohne Namen**: eigene Änderungen als „Sie“,
alle anderen nach ihrer Funktion („Geschäftsstelle“, „Vorstand“, „Kasse“, „System“). Die Funktion ergibt sich aus der
Rolle des Bearbeiters zum Zeitpunkt der Änderung und wird beim Erfassen mitgespeichert (Spalte `konto_rolle`).

## 6. Oberfläche

### 6.1 Verwaltung → Protokoll (`/verwaltung/protokoll`)

Eintrag in `verwaltung.ts`, sichtbar mit `system.protokoll`.

```
┌ Protokoll ───────────────────────────────────────────────────────────────────────────┐
│ Zeitraum [Letzte 24 h ▾]  von [__.__.____ __:__]  bis [__.__.____ __:__]             │
│ Objekt   [Alle ▾]   Benutzer [Alle ▾]   Art [Alle ▾]   Suche [______________] [CSV]  │
├──────────────────┬───────────────┬──────────┬───────────────────────┬────────────────┤
│ Zeit             │ Benutzer      │ Aktion   │ Objekt                │ Änderung       │
├──────────────────┼───────────────┼──────────┼───────────────────────┼────────────────┤
│ 08.12. 14:03     │ Kasse         │ Geändert │ Mitglied 1042 Muster  │ E-Mail: a → b  │
│ 08.12. 13:55     │ System        │ Angelegt │ Mahnung 2027-0007 +39 │ Mahnlauf       │
│ 08.12. 09:12     │ –             │ Anmeldung fehlgeschlagen │ x@y.de │ Kennwort       │
└──────────────────┴───────────────┴──────────┴───────────────────────┴────────────────┘
                                            [Weitere laden]
```

- **Zeitraum-Schnellwahl**: Letzte 24 h (Standard), Heute, Letzte 7 Tage, Letzte 30 Tage, Benutzerdefiniert (von–bis).
  Die Filter stehen in der URL (`?von=…&objekt=Boot&q=…`), damit man Ansichten verlinken und den Zurück-Knopf nutzen
  kann.
- **Objektfilter**: Auswahl der Typen aus `/api/protokoll/typen`, gruppiert nach Bereich.
- **Benutzerfilter**: Auswahl aus den Konten plus „System“.
- **Freitext** mit 300 ms Verzögerung. Er sucht in Objektname, Änderungstext und Benutzer.
- **Zeile aufklappen**: Tabelle Feld | alt | neu, dazu IP bei Anmeldungen und ein Link **„Zum Objekt“** (falls es
  noch existiert).
- **Vorgänge**: Einträge mit gleicher `vorgang_id` und mehr als 3 Elementen erscheinen zusammengefasst als
  „Mahnlauf: 40 Mahnungen angelegt“ und lassen sich aufklappen.
- Gelöschte Objekte bleiben mit ihrem letzten Namen sichtbar und sind durchgestrichen markiert.
- Mobil: Die Karten zeigen Zeit, Benutzer, Aktion, Objekt und Änderung untereinander.

### 6.2 Änderungshistorie je Objekt

Eine gemeinsame Komponente `<AenderungsHistorie typ="Boot" :id="boot.id" />`. Sie wird eingeblendet als:

- Knopf **„Änderungshistorie“** in der Detailansicht. Er öffnet einen Seitenbereich bzw. Dialog mit der Zeitleiste
  (neueste zuerst): Zeit · Benutzer · Aktion · Feld alt → neu.
- Einbau zuerst in: Mitglied (Reiter „Änderungen“), Boot (Bootsakte), Platz, Termin (bei Serien mit Hinweis „betrifft
  ganze Serie“ über `vorgang_id`), Benutzer, Stundenzettel, Rechnung/Mahnung.
- Einträge zu Bezugsobjekten erscheinen mit, z. B. „Gruppe Jugend hinzugefügt“ beim Mitglied und „Belegung durch Boot
  Seeadler“ beim Platz.
- Für Benutzer mit `system.protokoll` gibt es den Link „Im Protokoll öffnen“, der die zentrale Anzeige mit dem
  Objektfilter vorbelegt.

### 6.3 Hilfe

Einträge in `hilfe/inhalt.ts` für „Protokoll“ und „Änderungshistorie“.

## 7. Rechte, Aufbewahrung, Datenschutz

- Neues Recht **`system.protokoll`**, standardmäßig für **Admin, Vorstand und Geschäftsstelle** (entschieden, Frage 1).
- Die Objekt-Historie folgt dem Leserecht des Objekts (Abschnitt 5).
- Das Lesen des Protokolls wird nicht protokolliert, der CSV-Export schon.
- **Aufbewahrung** (entschieden, Frage 2: Standardwerte so, **konfigurierbar** unter Verwaltung → Protokoll →
  Einstellungen): Anmelde- und Sicherheitsereignisse 90 Tage, Datenänderungen 2 Jahre, Finanzobjekte 10 Jahre
  (steuerliche Aufbewahrung). Für Finanzobjekte lässt sich keine kürzere Frist als 10 Jahre einstellen; die Maske weist
  darauf hin. Ein täglicher Job löscht ältere Einträge und protokolliert, wie viele es waren. Jede Änderung der
  Fristen wird protokolliert.
- **Löschkonzept / DSGVO**: Wird ein Mitglied nach Austritt anonymisiert, werden auch die Protokollwerte zu diesem
  Objekt anonymisiert: `alt`/`neu` personenbezogener Felder werden durch „[gelöscht]“ ersetzt und `objekt_name` durch
  die Mitgliedsnummer. Das ist die einzige erlaubte Änderung am Protokoll; sie läuft als Job und wird selbst
  protokolliert.
- Wer seine Daten anfordert (Auskunft nach Art. 15 DSGVO), bekommt die Historie seines Datensatzes mit.
- Das Protokoll kommt in die Datensicherung (siehe Wartung/Backup).

### 7.1 Datenschutzerklärung und Impressum

Entschieden (zu Frage 2): Beide Seiten sind vorgesehen. Sie sind nötig, weil die Anwendung personenbezogene Daten
und IP-Adressen speichert und öffentlich erreichbar ist.

- **Öffentliche Seiten** `/impressum` und `/datenschutz`, ohne Anmeldung erreichbar. Links stehen im Fuß jeder Seite
  **und auf der Anmeldeseite**.
- **Pflege im Programm**: unter Verwaltung → **Rechtliches** (Recht `system.module`). Es gibt zwei Textfelder mit
  einfacher Formatierung (Markdown: Überschriften, Listen, Links); die Ausgabe wird bereinigt (kein HTML/Skript).
  Gespeichert wird in `ModulEinstellung` bzw. einer Tabelle `rechtstext` mit Stand-Datum, und jede Änderung wird
  protokolliert.
- **Vorlage beim ersten Start**: Ein Musterimpressum für Vereine (Vereinsname, Anschrift, Vertretungsberechtigter
  Vorstand nach § 26 BGB, Registergericht und VR-Nummer, Kontakt, Verantwortlicher nach § 18 Abs. 2 MStV) mit
  Platzhaltern aus den Vereinsdaten. Dazu eine Musterdatenschutzerklärung mit den Abschnitten Verantwortlicher,
  verarbeitete Daten (Mitgliederverwaltung, Beiträge/SEPA, Liegeplätze, Termine, Chat, Mails), Rechtsgrundlagen
  (Art. 6 Abs. 1 lit. b DSGVO Mitgliedschaft, lit. c Aufbewahrungspflichten, lit. f Sicherheit/Protokoll),
  **Änderungs- und Anmeldeprotokoll mit IP-Adressen**, Speicherdauer, Empfänger und Auftragsverarbeiter (Hoster,
  Mailversand), Cookies/lokaler Speicher (nur technisch notwendig: Anmeldetoken), Betroffenenrechte und Beschwerderecht
  bei der Aufsichtsbehörde.
- **Fristen als Platzhalter**: Die Datenschutzerklärung nutzt Platzhalter wie `{{frist.anmeldungen}}` und
  `{{frist.aenderungen}}`. Ändert der Verein die Aufbewahrung, stimmt der Text automatisch.
- Fehlt ein Pflichtfeld (z. B. Anschrift oder Vorstand), zeigt die Verwaltung einen Hinweis. Die Muster ersetzen
  keine Rechtsberatung; das steht deutlich in der Pflegemaske.

## 8. Umsetzungsschritte

1. **Fundament**: Entität und Migration `ProtokollEintrag`, `IAktuellerBenutzer`, `ProtokollInterceptor` mit Registry
   für Mitglied, Boot, Platz, Termin, Konto und Stundenzettel. Dazu Unit-Tests: Anlegen, Ändern nur geänderter Felder,
   Löschen, Maskierung, gleiche Transaktion, Systembenutzer.
2. **Anmeldung und Anmeldeschutz**: Ereignisse in `AuthService` und der Benutzerverwaltung, IP über die Forwarded
   Headers, Tabelle `anmeldesperre`, Konto- und IP-Sperre, Systemkanal „Sicherheit“ mit Hinweis per Chat und Mail,
   Reiter „Sperren“. Tests: 5 falsche Kennwörter, 3 unbekannte Benutzer, Ausnahme-IP, Aufheben, gleiche Antwort ohne
   Kontoauskunft.
3. **Zentrale Anzeige**: API `/api/protokoll` mit Filtern und Cursor-Paging sowie die Seite `/verwaltung/protokoll`.
4. **Objekt-Historie**: Endpunkt, Komponente, Einbau in die Detailseiten; „Meine Daten“ mit eigener Historie.
5. **Rest der Entitäten** in die Registry, Feldnamen übersetzen, Massenänderungen (`ExecuteUpdate`) und Exporte
   nachziehen.
6. **Aufbewahrung**: Job, Einstellungen (konfigurierbare Fristen), Anonymisierung.
7. **Rechtliches**: Seiten Impressum und Datenschutz, Pflegemaske, Muster mit Platzhaltern, Links auf Anmeldeseite
   und im Fuß.

Aufwand grob: Schritte 1–4 etwa 3–4 Tage, 5–7 etwa 2 Tage.

## 9. Entscheidungen (2026-12-08)

| # | Frage | Entscheidung |
|---|---|---|
| 1 | Wer sieht das zentrale Protokoll? | Admin, Vorstand **und Geschäftsstelle** |
| 2 | Aufbewahrungsfristen | 90 Tage / 2 Jahre / 10 Jahre als Standard, **konfigurierbar**; Datenschutzerklärung und Impressum vorsehen (7.1) |
| 3 | Eigene Historie für Mitglieder | **Ja**, ohne Namen der Bearbeiter (Abschnitt 5) |
| 4 | Fehlversuche bei der Anmeldung | **Beides**: nach 5 falschen Kennwörtern Konto vorübergehend sperren; IP für 1 h sperren, auch schon nach 3 unbekannten Benutzernamen; Protokolleintrag; Hinweis an die Admins per Chat und damit ggf. per Mail (2.3) |
| 5 | Bestehende Mitgliederhistorie übernehmen | **Nein** |

Noch festzulegen (Vorschläge sind im Konzept als Standard eingetragen und änderbar):

- Dauer der vorübergehenden Kontosperre: Vorschlag 1 h, wie bei der IP.
- Wird die IP auch nach 5 falschen Kennwörtern gesperrt? Vorschlag ja, das ist in 2.3 so eingetragen.

## 10. Umsetzungsstand (2026-12-08)

Umgesetzt (Migration `Protokoll`):

- Tabellen `platform.protokoll`, `anmeldesperren`, `protokoll_einstellungen`, `rechtstexte`; Recht `system.protokoll` für
  Admin, Vorstand, Geschäftsstelle und alle Rollen mit `system.benutzer`.
- Erfassung per `ProtokollInterceptor` (Verein.Data/Protokollierung) mit Registry für alle Fachobjekte. Abweichend von
  Abschnitt 3 hat ein Eintrag **zwei Bezugsspalten** (`bezug_*`, `bezug2_*`) statt eines zweiten Eintrags, z. B.
  Belegung → Platz und Boot.
- Anmeldeschutz, Systemkonto „System“ und Chat-Kanal „Sicherheit“ (Kanalart `System`), Export-Einträge für alle
  PDF-Listen und den CSV-Export, täglicher `AufbewahrungsDienst`.
- Oberfläche: Verwaltung → Protokoll (Protokoll, Sperren, Einstellungen), Verwaltung → Impressum und Datenschutz,
  öffentliche Seiten `/impressum` und `/datenschutz`, Fußzeile, Hinweis auf der Anmeldeseite, Knopf
  „Änderungshistorie“ bei Mitglied, Boot, Platz, Termin, Benutzer und Stundenzettel, „Meine Änderungshistorie“ im Profil.

Noch offen:

- Anonymisierung der Protokollwerte beim Löschen eines Mitglieds: kommt mit dem Löschkonzept (es gibt noch keine
  Löschung von Mitgliedern).
- Knopf „Änderungshistorie“ bei Rechnung und Mahnung: bis dahin über Verwaltung → Protokoll (Objekt „Rechnung“/„Mahnung“).
- Massenänderungen per `ExecuteUpdate`/`ExecuteDelete` protokolliert der Interceptor nicht; betroffen sind nur technische
  Daten (Token, Chat-Mitgliedschaften, Gelesen-Markierungen).
