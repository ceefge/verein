# Vereinsverwaltung – Änderungsprotokoll (Audit)

Stand: 2026-12-08 · Status: Konzept zur Abstimmung · Bezug: [ARCHITEKTUR.md](ARCHITEKTUR.md) Abschnitte 5.7 und 6.2,
[FEATURES.md](FEATURES.md) („Änderungsprotokoll“)

## 1. Ziel

- **Jede Änderung** an fachlichen Objekten wird protokolliert: wer, wann, welches Objekt, welche Felder, alter und neuer
  Wert. Das gilt für Mitglieder, Boote, Plätze, Termine, Benutzer, Arbeitsstunden usw.
- **Sicherheitsereignisse** werden ebenfalls protokolliert: Anmeldungen, Fehlversuche, Abmeldungen, Sperren,
  Kennwortwechsel und Rechteänderungen.
- **Jedes Objekt zeigt seine Änderungshistorie** direkt in der Detailansicht.
- **Unter Verwaltung → Protokoll** gibt es eine zentrale Anzeige. Sie lässt sich nach Zeitraum (Standard: letzte 24 h,
  alternativ von–bis), Objekt, Benutzer und Freitext filtern.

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
| Anmeldung fehlgeschlagen | `AuthService.LoginAsync` | eingegebene E-Mail (normalisiert), Grund: unbekannt / Kennwort / gesperrt, IP |
| Abmeldung, Sitzung widerrufen | `LogoutAsync`, `RevokeFamilyAsync` | Konto, Grund (z. B. Token-Wiederverwendung) |
| Kennwort geändert / neu vergeben | Benutzerverwaltung, „Kennwort vergessen“ | Konto, durch wen |
| Konto gesperrt / entsperrt, Rollen geändert | Benutzerverwaltung | kommt bereits aus 2.1, wird als „Sicherheit“ markiert |
| Export / PDF-Liste / Serienmail | Export-Endpunkte (Mitgliederliste, Stundenzettel-Liste, Kalender-PDF, Mahnlauf) | wer, welche Liste, Filter, Anzahl Datensätze |

Token-Refresh wird **nicht** protokolliert, weil er zu viele Einträge ohne Aussagewert erzeugen würde.

## 3. Datenmodell

Eine Tabelle `protokoll` (Entität `ProtokollEintrag`, in `Verein.Core/Plattform`). Sie wird nur angehängt und nie
geändert:

| Spalte | Typ | Bedeutung |
|---|---|---|
| `id` | uuid (v7) | zeitlich sortierbar |
| `zeit` | timestamptz | Zeitpunkt (UTC, aus `TimeProvider`) |
| `konto_id` | uuid null | handelnder Benutzer; `null` = System (Job, Import, Demodaten) |
| `konto_name` | text | Name/E-Mail **zum Zeitpunkt** der Aktion; bleibt lesbar, auch wenn das Konto gelöscht wird |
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
Konten, also nur „durch Geschäftsstelle“ statt Name und E-Mail. Ob Mitglieder ihre eigene Historie überhaupt sehen,
ist offene Frage 3.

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

- Neues Recht **`system.protokoll`**, standardmäßig für Admin und Vorstand (wie in ARCHITEKTUR 6.2 festgelegt).
- Die Objekt-Historie folgt dem Leserecht des Objekts (Abschnitt 5).
- Das Lesen des Protokolls wird nicht protokolliert, der CSV-Export schon.
- **Aufbewahrung** (in den Einstellungen änderbar): Anmeldeereignisse 90 Tage, Datenänderungen 2 Jahre,
  Finanzobjekte 10 Jahre (steuerliche Aufbewahrung). Ein täglicher Job löscht ältere Einträge und protokolliert, wie
  viele es waren.
- **Löschkonzept / DSGVO**: Wird ein Mitglied nach Austritt anonymisiert, werden auch die Protokollwerte zu diesem
  Objekt anonymisiert: `alt`/`neu` personenbezogener Felder werden durch „[gelöscht]“ ersetzt und `objekt_name` durch
  die Mitgliedsnummer. Das ist die einzige erlaubte Änderung am Protokoll; sie läuft als Job und wird selbst
  protokolliert.
- Wer seine Daten anfordert (Auskunft nach Art. 15 DSGVO), bekommt die Historie seines Datensatzes mit.
- Das Protokoll kommt in die Datensicherung (siehe Wartung/Backup).

## 8. Umsetzungsschritte

1. **Fundament**: Entität und Migration `ProtokollEintrag`, `IAktuellerBenutzer`, `ProtokollInterceptor` mit Registry
   für Mitglied, Boot, Platz, Termin, Konto und Stundenzettel. Dazu Unit-Tests: Anlegen, Ändern nur geänderter Felder,
   Löschen, Maskierung, gleiche Transaktion, Systembenutzer.
2. **Anmeldung**: Ereignisse in `AuthService` und der Benutzerverwaltung, IP über die Forwarded Headers.
3. **Zentrale Anzeige**: API `/api/protokoll` mit Filtern und Cursor-Paging sowie die Seite `/verwaltung/protokoll`.
4. **Objekt-Historie**: Endpunkt, Komponente, Einbau in die Detailseiten.
5. **Rest der Entitäten** in die Registry, Feldnamen übersetzen, Massenänderungen (`ExecuteUpdate`) und Exporte
   nachziehen.
6. **Aufbewahrung**: Job, Einstellungen, Anonymisierung.

Aufwand grob: Schritte 1–4 etwa 2–3 Tage, 5–6 etwa 1–2 Tage.

## 9. Offene Fragen

1. **Wer darf das zentrale Protokoll sehen?** Vorschlag: Admin und Vorstand. Gehört auch die Geschäftsstelle dazu?
2. **Aufbewahrungsfristen**: Passen 90 Tage / 2 Jahre / 10 Jahre, oder legt der Verein eigene Fristen fest?
3. **Darf ein Mitglied die Änderungshistorie seines eigenen Datensatzes sehen** (ohne Namen der Bearbeiter)?
4. **Fehlversuche bei der Anmeldung**: Soll nach X Fehlversuchen ein Hinweis an den Admin gehen, oder das Konto
   vorübergehend gesperrt werden?
5. **Bestehende Daten**: Das Protokoll beginnt bei der Einführung leer. Sollen die vorhandenen
   Mitgliedereinträge (`MitgliedEreignis`) einmalig als Startpunkt übernommen werden? Vorschlag: nein, sie bleiben
   in der fachlichen Historie sichtbar.
