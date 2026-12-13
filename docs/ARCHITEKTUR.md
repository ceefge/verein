# Vereinsverwaltung – Architektur

Stand: 2026-12-05 · Status: Entwurf zur Abstimmung · Fachliche Grundlage: [FEATURES.md](FEATURES.md)

Dieses Dokument beschreibt, wie die Vereinsverwaltung technisch aufgebaut wird, wie sie den Kern mit
[OnlineTraining](https://github.com/ceefge/OnlineTraining) teilt und wie das Datenmodell aussieht. Die
getroffenen Entscheidungen stehen in Abschnitt 12.

---

## 1. Leitlinien

1. **Wie OnlineTraining:** gleicher Stack, gleiche Ordnerstruktur, gleiches Deployment. Wer eine der beiden Anwendungen
   kennt, findet sich in der anderen zurecht.
2. **Modularer Monolith:** eine Anwendung, ein Image, eine Datenbank – intern aber in Module mit klaren Grenzen
   getrennt, die sich einzeln abschalten lassen. Keine Microservices.
3. **Person ≠ Konto:** Ein Mitglied existiert auch ohne Anmeldung (z. B. aus dem Excel-Import). Ein Konto ist die
   Anmeldung; es kann mit einem Mitglied verknüpft sein, muss aber nicht.
4. **Fachlogik ohne Abhängigkeiten:** Beitragsberechnung, SEPA-Datei, Warteliste, Platzprüfung liegen in
   `Verein.Core` und sind ohne Datenbank testbar.
5. **Schutzbedarf hoch:** Bank- und Mitgliederdaten werden verschlüsselt, protokolliert und nur nach Funktion gezeigt.
6. **Einfach betreibbar:** ein ehrenamtlicher Admin muss Updates, Backups und Wiederherstellung beherrschen können.
   Jede zusätzliche Komponente (Redis, Message-Broker, eigener Identitätsdienst) braucht einen guten Grund.

---

## 2. Systemüberblick

```mermaid
flowchart LR
    subgraph Server
        caddy[Caddy<br/>TLS, Reverse Proxy]
        subgraph verein [Compose-Projekt verein]
            vapp[verein-app<br/>ASP.NET Core + Vue]
            vdb[(verein-db<br/>PostgreSQL)]
        end
        subgraph training [Compose-Projekt onlinetraining]
            tapp[onlinetraining-app]
            tdb[(onlinetraining-db)]
        end
    end
    browser[Browser] -->|HTTPS| caddy
    caddy -->|verein.example.org| vapp
    caddy -->|training.example.org| tapp
    vapp --- vdb
    tapp --- tdb
    tapp -.->|OIDC, wenn SSO aktiv| vapp
    vapp -.->|Kommentar-Austausch, wenn aktiv| tapp
    vapp -->|SMTP| mail[Mailserver]
    vapp -->|Pegel| pegel[PEGELONLINE]
    vapp -->|Tiden| bsh[BSH]
    vapp -->|Warnungen| dwd[DWD-Geodienst]
```

- Zwei getrennte Anwendungen mit **getrennten Datenbanken**. Sie teilen Code (Kern), aber keine Tabellen.
- Verbindungen zwischen beiden laufen ausschließlich über definierte HTTP-Schnittstellen (Abschnitt 8) und sind
  abschaltbar.
- Die Vereinsverwaltung ist bei aktivem SSO der **Identitätsanbieter** (Abschnitt 7).

---

## 3. Gemeinsamer Kern

### 3.1 Was in den Kern gehört

| Baustein | Heute in OnlineTraining | Im Kern |
|---|---|---|
| Konto, Kennwort (BCrypt), Token-Paare mit Rotation | `Auth/AuthService.cs`, `Domain/User.cs`, `AuthToken` | `Platform.Core` (Domäne), `Platform.Web` (Endpunkte) |
| Token-Authentifizierung | `Auth/TokenAuthenticationHandler.cs` | `Platform.Web` |
| Nutzungsbedingungen mit Zustimmungspflicht | `Auth/TermsGate.cs` | `Platform.Web` |
| Plattform-Einstellungen (Rechtstexte, Zugang, Freigabe) | `Domain/Platform.cs` | `Platform.Core` – **ohne** anwendungsspezifische Felder |
| SMTP in der Verwaltung, verschlüsselt mit Data Protection | `Platform/SmtpSettings.cs`, `Auth/EmailSender.cs` | `Platform.Web` |
| Datenexport, Konto löschen, Löschfristen | `Platform/*Service.cs` | `Platform.Web` mit Erweiterungspunkten |
| Einladungen | `Invitations/*` | `Platform.Web` |
| Rate-Limit, Forwarded Headers, Health | `Program.cs` | `Platform.Web` (`AddPlatform()`, `UsePlatform()`) |
| Vereinsdesign, PDF-Grundlayout (PDFsharp/MigraDoc) | `Brand/*`, `Documents/*` | `Platform.Documents` |
| Frontend: API-Client mit Sitzung, Anmeldung, Profil, Rechtstexte, Admin-Grundseiten | `frontend/src/api`, Views | npm-Paket `@verein/platform-web` |

**Nicht** in den Kern: alles Fachliche (Kurse, Simulator, Mitglieder, Hafen …).

### 3.2 Erweiterungspunkte

Der Kern kennt die Anwendungen nicht. Sie hängen sich über Schnittstellen ein:

| Schnittstelle | Zweck | Beispiel Verein |
|---|---|---|
| `IPlatformDbContext` | Kern-Tabellen (`users`, `auth_tokens`, `platform_settings`, `invitations`) liegen in der DB der Anwendung; ihr `DbContext` ruft `modelBuilder.ApplyPlatformModel()` | `VereinDbContext` |
| `IAccountDataContributor` | Eigene Daten zum Datenexport (Art. 15 DSGVO) beitragen | Mitgliedsdaten, Boote, Arbeitsstunden |
| `IAccountDeletionHandler` | Beim Löschen eines Kontos aufräumen **oder Löschung verhindern** | Konto löschen ja, Mitgliedsdaten bleiben (Aufbewahrungspflicht) |
| `IRetentionPolicy` | Ob und wann inaktive Konten automatisch gelöscht werden | **In der Vereinsverwaltung aus** – siehe unten |
| `IPermissionProvider` | Rechte, die die Anwendung definiert | `finanzen.lesen`, `hafen.bearbeiten` … |

> **Achtung Löschfristen:** OnlineTraining löscht inaktive Konten automatisch nach 24 Monaten. In der
> Vereinsverwaltung darf das höchstens das *Konto* treffen, nie den Mitgliedsdatensatz. Viele Mitglieder melden sich
> jahrelang nicht an. Deshalb ist die automatische Löschung hier standardmäßig aus.

### 3.3 Rechte statt Rollen-Flags

OnlineTraining kennt `IsAdmin` und `IsInstructor`. Die Vereinsverwaltung braucht Rechte je Funktion. Der Kern wird
erweitert:

- `Permission` – Zeichenkette, von der Anwendung definiert (`mitglieder.lesen`, `finanzen.bankdaten` …)
- `Role` – Name + Menge von Permissions, in der Verwaltung pflegbar
- `UserRole` – Zuordnung Konto ↔ Rolle, optional mit Gültigkeit (Amtszeit)
- Policies werden automatisch je Permission registriert: `.RequirePermission("hafen.bearbeiten")`

OnlineTraining bildet `IsAdmin`/`IsInstructor` auf die Rollen „Admin“ und „Ausbilder“ ab; eine Migration überführt die
bestehenden Flags.

### 3.4 Wie der Kern geteilt wird

| Variante | Vorteile | Nachteile |
|---|---|---|
| **A: eigenes Repo `plattform`, NuGet- und npm-Pakete über GitHub Packages** (empfohlen) | Saubere Versionierung, jede App aktualisiert bewusst, kein Code doppelt | Docker-Build braucht Lese-Token (Build-Secret), Änderungen am Kern brauchen ein Release |
| B: Git-Submodule | Kein Paket-Feed | Fehleranfällig (vergessene Updates, Detached HEAD), CI komplizierter |
| C: Monorepo mit beiden Apps | Änderungen am Kern sofort in beiden testbar | Deploy von OnlineTraining und Verein verkoppelt, großes Repo |

Empfehlung **A**, mit einem Integrationstest-Paket im Kern, das beide Apps in ihrer CI ausführen.

---

## 4. Backend-Aufbau

```
backend/
  Verein.Core/            Domäne und Fachlogik, keine Abhängigkeiten (außer Platform.Core)
    Mitglieder/  Finanzen/  Sepa/  Boote/  Hafen/  Events/  Arbeitsdienst/  Chat/  Cms/
  Verein.Data/            VereinDbContext, Konfigurationen, Migrationen
  Verein.Api/             Program.cs, Module (Endpunkte, Services, Hintergrundaufträge), PDFs
    Modules/
      Mitglieder/  Finanzen/  Boote/  Hafen/  Winterlager/  Kran/  Events/  Arbeitsdienst/
      Vereinsboote/  Chat/  Cms/  Schluessel/  TrainingKopplung/
  Verein.Tests.Unit/
  Verein.Tests.Integration/   Testcontainers wie OnlineTraining
frontend/                 Vue 3 + Vite + TypeScript + Pinia
tools/                    z. B. Hafenplan aus OSM erzeugen
deploy/                   deploy.sh wie OnlineTraining
```

### 4.1 Module

Jedes Modul implementiert eine gemeinsame Schnittstelle:

```csharp
public interface IVereinModule
{
    string Key { get; }                        // "hafen"
    string Name { get; }                       // "Hafen & Halle"
    IReadOnlyList<string> DependsOn { get; }   // ["boote"]
    bool AlwaysOn => false;                    // nur "mitglieder"
    IEnumerable<PermissionDefinition> Permissions { get; }
    void AddServices(IServiceCollection services, IConfiguration config);
    void MapEndpoints(IEndpointRouteBuilder app);   // unter /api/{Key}
}
```

- **Abschalten:** Die Endpunkte eines Moduls hängen an einer Gruppe mit `ModuleEnabledFilter`; ist das Modul aus,
  antwortet die API mit 404. Hintergrundaufträge prüfen den Schalter ebenfalls.
- **Abhängigkeiten:** Beim Einschalten werden benötigte Module mit eingeschaltet (nach Rückfrage); beim Ausschalten
  wird verhindert, dass ein benötigtes Modul abgeschaltet wird.
- **Daten bleiben:** Abschalten löscht nichts. Migrationen laufen immer für alle Module – so bleibt das Schema einfach.
- **Frontend:** `GET /api/module` liefert die aktiven Module samt Rechten des Nutzers; Router und Menü blenden
  danach ein und aus.
- **Querbezüge** zwischen Modulen laufen über Schnittstellen in `Verein.Core`, nicht über direkte Service-Aufrufe.
  Beispiel: Der Abrechnungslauf fragt alle registrierten `IZusatzbetragQuelle` ab (Liegeplatz, Winterlager,
  Arbeitsdienst-Ersatz, Spind). Ist ein Modul aus, ist seine Quelle nicht registriert.

### 4.1a Tidenkalender (Modul `tiden`)

- **Ziel:** Hoch- und Niedrigwasser für wichtige Häfen je Revier (Weser, Jade/Ostfriesland, Ems, Elbe,
  Helgoland/Nordfriesland) – Webseite und Monats-PDF, lesbar für alle Mitglieder. Liste der Häfen: `TidenKatalog`.
- **Quellen (offen, ohne Schlüssel, keine personenbezogenen Daten):**
  - BSH-Wasserstandsvorhersage (`gdi.bsh.de`, OGC API, CC BY 4.0): HW/NW der nächsten ~6 Tage (astronomisch und mit
    Windeinfluss), Vorhersagetext, SKN-Bezug, 10-Minuten-Kurve der astronomischen Vorausberechnung.
  - PEGELONLINE (WSV, DL-DE/Zero-2.0): Messwerte der letzten 31 Tage.
- **Danach eigene Berechnung:** harmonische Analyse (18 Partialtiden, kleinste Quadrate, `Verein.Core/Tiden/Harmonik.cs`).
  Grundlage sind die gesammelten BSH-Kurven (Tabelle `tiden.astro`, 30-Minuten-Raster), sobald 4 Wochen beisammen sind,
  sonst die PEGELONLINE-Messwerte. Täglicher Abgleich an der BSH-Vorausberechnung (mittlerer Versatz je HW/NW in Zeit und
  Höhe). Prüfung im Dezember 2026: 3 Tage hinter dem Abgleichsfenster meist 5–15 min und 10–20 cm Abweichung.
  Mondphasen nach Meeus (Spring-/Nipptide).
- **Pegel ohne BSH** (z. B. Bremen-Weserwehr): Katalogeintrag mit PEGELONLINE-Nummer und BSH-Nachbarpegel. Mittleres HW/NW und
  Lage von PEGELONLINE, Seekartennull vom Nachbarn über die Pegelnullpunkte (NHN) übertragen. Abgleich: Messwertmodell des
  Nachbarn gegen dessen BSH-Vorausberechnung – der Versatz gilt für beide Pegel, weil beide Modelle aus denselben Messtagen stammen.
- **Näherung aus dem Mondlauf** (`Verein.Core/Tiden/MondModell.cs`, `Mondlauf.cs`), wo es kein harmonisches Modell gibt
  (Harlesiel, Bensersiel, Wyk – weder BSH-Kurve noch PEGELONLINE): HW/NW = Meridiandurchgang des Mondes + Hafenzeit, mit
  halbmonatlicher Ungleichheit (S2/M2-Zeiger, Alter der Gezeit), Mondentfernung (Kraft ∝ Parallaxe³) und Deklination (tägliche
  Ungleichheit). Hafenkonstanten aus den gesammelten BSH-HW/NW (`tiden.pegel.ereignisarchiv`, 62 Tage); Verhältnis, Alter und
  tägliche Ungleichheit erst ab 14 Tagen Daten, sonst Werte der Deutschen Bucht. Prüfung im Dezember 2026 an sieben Häfen gegen
  das harmonische Modell (drei Monate): Zeit Median 10–14 min, 90 % unter 24–36 min; Höhe Median 9–16 cm, 90 % unter 20–38 cm.
  Markiert mit ≈.
- **Tagesverlauf** (`GET /api/tiden/{id}/tag?datum=`): 10-Minuten-Raster aus der gespeicherten BSH-Kurve (Vorausberechnung,
  automatische Vorhersage, Messung) und den PEGELONLINE-Messwerten der letzten zwei Tage (`tiden.pegel.kurve`); sonst
  Kosinus-Interpolation zwischen den HW/NW des Kalenders. Windeinfluss ohne BSH-Kurvenvorhersage: Abweichung der HW/NW-Vorhersage
  linear verteilt. Sonnenauf-/-untergang aus der Lage des Pegels (`Verein.Core/Tiden/Sonne.cs`).
- **Dienst:** `TidenDienst` alle 2 Stunden (BSH), Modell einmal täglich; Admins können unter Tiden „Jetzt aktualisieren“.
  Der Kalender reicht 31 Tage zurück und 120 Tage voraus. Anzeige stets in Europe/Berlin, Höhen über SKN.
- **Startseite** (`GET /api/tiden/start`): je Konto einstellbar (`platform.konten.tiden_start/_hafen/_warnungen`, Voreinstellung
  an, Bremen-Weserwehr, mit Warnungen) – die nächsten vier HW/NW, der BSH-Vorhersagetext (bei Pegeln ohne BSH der des Nachbarn)
  und die Warnungen des DWD: Geodienst `maps.dwd.de/geoserver` (WFS, offene Daten), Ebene `Warnungen_Gemeinden` über die Lage
  des Hafens und `Warnungen_Kueste` über das Küstengebiet aus `TidenKatalog.Kueste`. Übertragen werden nur die Koordinaten des
  Hafens. Der Geodienst braucht je Abfrage oft 4–6 s: `DwdWarnungenDienst` holt die Warnungen der gewählten Häfen alle 10 Minuten
  im Hintergrund (beide Abfragen parallel), die Startseite liest aus dem Zwischenspeicher; scheitert ein Abruf, gilt das letzte
  Ergebnis noch eine Stunde. Die Kachel ist knapp gehalten (HW/NW, Warnungen nur wenn vorhanden), Erklärungen im Tidenkalender.
- **Karte** (Ansicht „Karte“ der Seite „Tidenkalender & Wetter“): eigene Seekarte „Revier Nordsee/Ostsee“
  (`KartenGebiet.Revier`, 3,5–15,5° O, 52,9–56,2° N – Deutsche Bucht, Elbe/Weser/Jade/Ems, Westküste Schleswig-Holsteins,
  Kieler und Mecklenburger Bucht bis Rügen). Wie in OnlineTraining baut der Server die Karte selbst, der Browser lädt nichts
  von fremden Servern:
  - `RevierKarte` lädt zur Laufzeit einmalig die OSM-Wasserflächen von osmdata.openstreetmap.de – Vorgabe
    `simplified-water-polygons-split-3857.zip` (rund 25–30 MB, EPSG:3857, für kleine Maßstäbe vereinfacht), mit
    `App:Karte:Detail=voll` `water-polygons-split-4326.zip` (rund 900 MB, bis Zoom 12). Der Shapefile-Leser
    (`RevierKarteBau.ShapefileLesen`, Typ 5, Projektion an der Hülle erkannt) behält nur Polygone, die die Kacheln des Gebiets
    bei Zoom 5 berühren, und legt sie als `karte/wasser/polygone.bin.gz` ab (Neubau ohne neuen Download).
  - Kacheln im Web-Mercator-Raster (256 px) je Zoomstufe 5–10: Wasser je Kachel zugeschnitten (mit 64/4096 Rand), vereinigt
    (Teilungslinien der Quelle verschwinden) und auf 0,5 px vereinfacht (Clipper2 1.5.4); Küstenlinie = Ringkanten ohne die
    Schnittkanten am Kachelrand. JSON in Kachelkoordinaten 0…4096: `{"w":[…],"k":[…]}`, ganz Wasser `{"v":1}`, Land ohne
    Eintrag. Ablage `karte/revier-v1/z{z}.json.gz` + `meta.json` (Stand = Version), im Speicher je Zoomstufe nach Bedarf.
  - `RevierKarteDienst` baut 30 s nach dem Start, wenn die Karte fehlt oder älter als `App:Karte:ErneuernTage` (90) ist, und
    sieht täglich nach; ein Aufruf der Karte weckt ihn sofort. `App:Karte:AutoLaden=false` schaltet alle Downloads ab.
  - Endpunkte: `GET /api/tiden/karte/status`, `GET /api/tiden/karte/kachel/{z}/{x}/{y}?v=<Stand>` (ETag, `private,
    max-age=2592000`, 304 bei passendem `If-None-Match`, 404 außerhalb von Gebiet/Zoomstufen), `GET /api/tiden/karte` (Häfen
    mit Lage, Wasserstand der nächsten 24 h im 30-Minuten-Raster aus BSH-Kurve bzw. interpoliert, HW/NW; 10 min im Speicher),
    `GET /api/tiden/karte/wetter` (MOSMIX-Abschnitt „jetzt“ je Hafen, Stationen parallel, 15 min), `GET
    /api/tiden/karte/seezeichen` (Overpass wie OnlineTraining: Leuchttürme, `light_major`, Feuerschiffe, `buoy_safe_water`;
    `karte/seezeichen.json`, 30 Tage; erst beim Einschalten der Ebene).
  - Frontend: `SeeKarte.vue` (SVG, Web-Mercator, Ziehen/Rad/Pinch/Knöpfe, Detailstufe nach Zoom, gröbere Kachel als Ersatz
    bis zum Laden, Ausschnitt in `localStorage`), `TidenKarte.vue` (Häfen mit Kollisionsprüfung nach Bildschirmabstand,
    Chat-Bündel, Fenster), `karte/karte.ts` (Projektion, Deckkraft, Bündelung); als eigenes Bundle nachgeladen.
  - Lizenz: Kartendaten © OpenStreetMap-Mitwirkende, ODbL – Hinweis unten rechts auf der Karte und in der Hilfe. Die
    abgeleiteten Kacheln werden nur angemeldeten Mitgliedern ausgeliefert.
- Ausdrücklich **nicht amtlich und nicht zur Navigation**; Quellenangabe auf Seite und PDF.

### 4.1b Schlüssel & Tore (Modul `schluessel`)

- Schema `schluessel`: `tore` (Name eindeutig, Beschreibung, Aktiv = nicht stillgelegt, Reihenfolge), `schliessmittel`
  (Schlüssel oder Chip: Nummer eindeutig sofern gesetzt, Art, Bezeichnung, Status Aktiv/Verloren/Ausgemustert),
  `schliessmittel_tore` (welche Tore ein Stück öffnet – Kombi-/Generalschlüssel, programmierbare Chips) und `ausgaben`
  (Schließmittel × Mitglied, Von/Bis, Bemerkung; je Stück keine überlappenden Zeiträume).
- Zugang eines Mitglieds wird **abgeleitet**: Vereinigung der Tore aller aktiven Schließmittel, die es gerade hat. Keine eigene
  Freischaltungstabelle mehr (die frühere `freischaltungen` wurde in der Migration `Schliessmittel` in Stücke + Ausgaben umgewandelt).
- Ausgeben, Zurücknehmen, Umprogrammieren eines ausgegebenen Stücks und Verlust schreiben in die Mitgliederhistorie
  (`EreignisArt.Schluessel`); Korrekturen und Löschen nur ins Änderungsprotokoll. „Verloren“/„Ausgemustert“ beendet die Ausgabe.
- Rechte `schluessel.lesen` / `schluessel.bearbeiten` (Admin, Vorstand, Hafenwart, Geschäftsstelle); jedes Mitglied liest
  seine eigenen Schlüssel (`/api/schluessel/ich`). Oberfläche: Menü „Schlüssel“ (Reiter Bestand und Tore, Seite je Stück und
  je Tor) und Reiter „Schlüssel“ im Mitglied.

### 4.1c Kassenbuch (Modul `kassenbuch`, zunächst aus)

- Erstes Modul mit `StandardAktiv => false` (`IVereinModul`): ohne Eintrag in `platform.module_einstellungen` ist es aus und wird unter
  Verwaltung → Module eingeschaltet; aus → Endpunkte 404, Menüpunkt weg.
- Schema `kassenbuch`: `buchungen` (Jahr + laufende Nummer eindeutig, Datum, Art Einnahme/Ausgabe, Betrag > 0, `kategorie_id`,
  Text, Beleg-Nr., `storno_von_id`/`storniert_durch_id`, erfasst von/am, xmin) und `zaehlungen` (Kassensturz: gezählt,
  Buchbestand zum Tag, Bemerkung), `belege` (Beleg-Dateien: `buchung_id`, Dateiname, MIME-Typ, Größe, SHA-256 der gespeicherten
  Bytes, `daten` bytea, hochgeladen von/am; Migration `KassenbuchBelege`), `kategorien` (Art, Name – je Art eindeutig –,
  Reihenfolge, aktiv, `system`; Vorgaben mit festen IDs aus `KassenKategorie.Standard()`, „Anfangsbestand“ = Systemkategorie
  `0b1d6a5e-…-000000000001`) und `festschreibungen` (bis, erfasst von/am; maßgeblich ist das späteste `bis`). Die Migration
  `KassenbuchKategorienFestschreibung` legt die Vorgaben an und ordnet die alte Aufzählung je Art zu; ohne Migration (Tests)
  legt das Modul die Vorgaben beim ersten Zugriff an.
- Kategorien: `GET/POST /api/kassenbuch/kategorien`, `PUT/DELETE /kategorien/{id}` (Art unveränderlich, System fest, Löschen nur
  ohne Buchungen → sonst 409, deaktivieren). Buchung prüft: Kategorie passt zur Art und ist aktiv. CSV/PDF/KI nutzen den Namen.
- Festschreibung: `POST /api/kassenbuch/festschreibung { bis }` (≤ heute, ≥ bisherige; kein Aufheben). Danach mit Datum ≤ bis:
  keine Buchung, keine Storno-Gegenbuchung (Datum heute), keine Kassenzählung, kein Beleg entfernen; Belege anhängen bleibt.
  DTO: `festgeschriebenBis`, je Buchung `festgeschrieben`.
- Anfangsbestand: einmal (nicht storniert), Datum ≤ früheste Buchung; Saldo-Reihenfolge Datum, Anfangsbestand zuerst, Jahr,
  Nummer. DTO: `anfangsbestandFehlt`, `ersteBuchung` (Vorschlag im Formular).
- GoBD-orientiert: kein Ändern, kein Löschen; Korrektur nur per Storno (Gegenbuchung heute, Verweis auf das Original; einmal
  je Buchung, Storno nicht stornierbar). Nummer je Jahr des Buchungsdatums = bisheriges Maximum + 1 (eindeutiger Index,
  bei Kollision neu gezogen). Saldo in Reihenfolge Datum, Nummer; der Bestand darf an keinem Tag negativ werden.
  Anfangsbestand einmalig als Buchung, spätere Jahre beginnen mit dem Vortrag.
- Endpunkte: `GET /api/kassenbuch?jahr=&monat=`, `GET /api/kassenbuch/export.csv` (Semikolon, deutsches Zahlenformat,
  Export wird protokolliert), `GET /api/kassenbuch/export.pdf?jahr=&monat=` (`Dokumente/KassenbuchPdf`, A4 quer, protokolliert),
  `POST /buchungen`, `POST /buchungen/{id}/storno`, `POST /zaehlungen`. Alles im Änderungsprotokoll.
- Belege: `POST /buchungen/{id}/belege` (multipart/form-data, eine oder mehrere Dateien, alles oder nichts; `kassenbuch.bearbeiten`),
  `GET /buchungen/{id}/belege/{belegId}` (inline, nosniff; `kassenbuch.lesen`), `DELETE …/{belegId}` (nur Hochladende innerhalb
  von 24 h, sonst 403/409). Die Liste steckt im Buchungs-DTO (`belege`, ohne Inhalt). Format an den Bytes erkannt (PDF, JPEG,
  PNG, WebP), Prüfung wie alle Uploads (`Plattform/Upload`: Fotos neu kodiert, PDF ohne aktive Inhalte), höchstens 10 MB je
  Datei und 20 je Buchung; HEIC wandelt der Browser vorher in JPEG um. Speicherung wie Chat-/Boot-Anhänge in der Datenbank
  (Volume `pgdata`), kein Dateisystem-Volume nötig; zählt nicht gegen das persönliche Speicherkontingent (Vereinsunterlagen).
- Rechte `kassenbuch.lesen` / `kassenbuch.bearbeiten` (Admin, Geschäftsstelle, Kassenwart – die Migration `Kassenbuch` legt
  die Gruppe „Kassenwart“ bei Bedarf an). Der KI-Assistent hat ein lesendes Werkzeug `kassenbuch` (sieht je Buchung die
  Beleg-Liste ohne Inhalt).

### 4.2 Datenbank

- **Eine** PostgreSQL-Datenbank, **ein Schema je Modul** (`mitglieder`, `finanzen`, `hafen`, `events`, `chat`,
  `cms` …), Kern-Tabellen in `platform`. Das hält Grenzen sichtbar, ohne die Transaktion zu trennen.
- Ein `VereinDbContext`; jedes Modul bringt seine `IEntityTypeConfiguration`s mit.
- IDs: `Guid.CreateVersion7()` wie OnlineTraining (zeitlich sortierbar, gut für Indizes und Chat-Paging).
- Geld: `decimal(12,2)`, nur EUR. Kein `double`.
- Zeit: `timestamptz`, Anzeige in Europe/Berlin (`GermanTime` aus OnlineTraining übernehmen); reine Daten
  (Geburtstag, Eintritt) als `date`.
- Freie Zusatzfelder als `jsonb` mit GIN-Index statt EAV-Tabellen.
- Namenssuche mit `pg_trgm` (unscharf, schnell auch bei 20.000 Einträgen).
- Optimistische Nebenläufigkeit über `xmin` für alle bearbeitbaren Stammdaten (zwei Bearbeiter gleichzeitig).

### 4.3 Hintergrundaufträge

Ohne zusätzliche Infrastruktur (kein Hangfire, kein Broker):

- Tabelle `jobs` (Art, Parameter, Status, Fortschritt, Protokoll, Ersteller) und ein `JobWorker` als
  `BackgroundService`, der Aufträge nacheinander abarbeitet – wie `SimRevierWorker` in OnlineTraining.
- Verwendet für: Excel-Import, Abrechnungslauf, SEPA-Datei, Serienmails, CAMT-Import, Bestandsmeldung.
- Wiederkehrende Aufgaben (Mail-Digest, Erinnerungen, Versicherungsablauf, Aufräumen) als `PeriodicTimer`-Dienste.

### 4.4 Mailversand

- **Outbox:** Jede Mail wird zuerst in `mail_outbox` geschrieben (in derselben Transaktion wie der Auslöser) und von
  einem Dienst mit Rate-Limit verschickt. Kein Mailverlust bei Neustart, keine Überlastung des Providers bei
  Serienmails an 20.000 Mitglieder.
- Status je Mail (wartend, gesendet, Fehler), Wiederholung mit Backoff, Bounce-Adressen markieren.
- SMTP-Konfiguration aus dem Kern.

### 4.5 Echtzeit (Chat)

- **SignalR** in derselben Anwendung, Hub unter `/hubs/chat`, Anmeldung über das Zugriffs-Token.
- Eine Instanz, daher kein Backplane nötig. Sollte später horizontal skaliert werden: PostgreSQL `LISTEN/NOTIFY`
  als Backplane, bevor Redis eingeführt wird.
- Caddy leitet WebSockets ohne weitere Konfiguration weiter.
- Fällt die Verbindung aus, lädt der Client per REST nach (`GET /api/chat/kanaele/{id}/nachrichten?vor=…`).

---

## 5. Datenmodell

Überblick über die Kernentitäten (Felder gekürzt). Tabellen- und Spaltennamen in der DB in `snake_case`.

### 5.1 Mitglieder und Konten

```mermaid
erDiagram
    KONTO ||--o| MITGLIED : "verknüpft (optional)"
    MITGLIED ||--o{ MITGLIEDSCHAFT : "Verlauf"
    BEITRAGSGRUPPE ||--o{ MITGLIEDSCHAFT : ""
    MITGLIED }o--o| MITGLIED : "zahlt für (Familie)"
    MITGLIED ||--o{ FUNKTION : "Ämter"
    MITGLIED ||--o{ GRUPPENZUGEHOERIGKEIT : ""
    GRUPPE ||--o{ GRUPPENZUGEHOERIGKEIT : ""
    MITGLIED ||--o{ SEPA_MANDAT : "als Zahler"

    MITGLIED {
        uuid id
        int mitgliedsnummer "eindeutig"
        string vorname
        string nachname
        date geburtsdatum
        string anschrift
        string email
        date eintritt
        date austritt "null = aktiv"
        uuid zahler_id "null = zahlt selbst"
        uuid konto_id "null = ohne Anmeldung"
        jsonb zusatzfelder
    }
    MITGLIEDSCHAFT {
        uuid mitglied_id
        uuid beitragsgruppe_id
        date gueltig_ab
        date gueltig_bis
    }
    BEITRAGSGRUPPE {
        string name
        decimal beitrag
        string intervall "jährlich, halbjährlich, …"
        decimal sollstunden_arbeitsdienst
    }
    GRUPPE {
        string name "Jugend, Vorstand, Hafen …"
    }
```

- **Gruppe** ist ein allgemeiner Baustein: Sichtbarkeit von Events und CMS-Seiten, Chat-Kanäle, Verteiler.
- **Funktion** (Vorstand, Hafenwart, Kassenwartin …) mit Amtszeit kann automatisch eine Rolle im Kern vergeben –
  endet die Amtszeit, endet das Recht.

### 5.2 Finanzen und SEPA

```mermaid
erDiagram
    MITGLIED ||--o{ SEPA_MANDAT : ""
    ABRECHNUNGSLAUF ||--o{ SOLLBUCHUNG : "erzeugt"
    MITGLIED ||--o{ SOLLBUCHUNG : "Zahler"
    SOLLBUCHUNG ||--o{ ZUORDNUNG : ""
    ZAHLUNG ||--o{ ZUORDNUNG : ""
    LASTSCHRIFTDATEI ||--o{ SOLLBUCHUNG : "zieht ein"
    SEPA_MANDAT ||--o{ SOLLBUCHUNG : "Einzug über"

    SEPA_MANDAT {
        string mandatsreferenz "eindeutig"
        date unterschrieben_am
        bytes iban_verschluesselt
        string iban_hash "Dublettenprüfung"
        string iban_letzte4 "Anzeige"
        string kontoinhaber
        date letzte_nutzung "verfällt nach 36 Monaten"
        string status "aktiv, widerrufen, verfallen"
    }
    ABRECHNUNGSLAUF {
        date stichtag
        string zeitraum
        string status "Entwurf, festgeschrieben"
    }
    SOLLBUCHUNG {
        decimal betrag
        date faellig
        string zweck
        string herkunft "Beitrag, Liegeplatz, Arbeitsdienst, …"
        uuid herkunft_id
        string status "offen, bezahlt, storniert"
    }
    ZAHLUNG {
        decimal betrag
        date valuta
        string quelle "Lastschrift, CAMT, bar"
        string verwendungszweck
    }
```

- **Abrechnungslauf** erst als *Entwurf* (Vorschau, Prüfliste), dann *festgeschrieben*. Festgeschriebene
  Sollbuchungen werden nicht geändert, nur storniert (Gegenbuchung) – nachvollziehbar für die Kassenprüfung.
- **pain.008:** eigene Erzeugung in `Verein.Core/Sepa` (kein externer Dienst). Version nach aktueller Vorgabe der
  Deutschen Kreditwirtschaft (derzeit pain.008.001.08 – vor der Umsetzung gegen die Spezifikation der Hausbank
  prüfen). Tests validieren jede erzeugte Datei gegen das XSD.
- Gläubiger-ID, Vereinskonto und Vorlaufzeiten unter „Verwaltung → Bankverbindung & SEPA“ (umgesetzt, 5.2.1).
- **IBAN-Prüfung** (Modulo 97) bei Eingabe, BIC wird aus der IBAN nicht erraten, sondern optional gepflegt.
- **CAMT.053-Import** ordnet Zahlungen über Mandatsreferenz, Verwendungszweck und Betrag zu; Unklares landet in einer
  Klärungsliste für die Kassenwartin.

**Umgesetzt (PoC, Lastschriftmandate):** `finanzen.lastschriftmandate` (`Verein.Core/Finanzen/Lastschrift.cs`, Endpunkte
`Beitraege/Lastschriftmandate.cs` unter `/api/beitraege/lastschrift`). Je Mitglied beliebig viele Mandate (Verlauf), höchstens
eines `Aktiv` (gefilterter eindeutiger Index `ix_lastschriftmandate_mitglied_aktiv`); Mandatsreferenz eindeutig, Vorschlag
`M{Mitgliedsnummer}-{laufend}` (SEPA-Zeichensatz, ≤ 35 Zeichen). IBAN: normalisiert, Länge je Land und Modulo 97 geprüft, mit Data
Protection verschlüsselt (`iban_geschuetzt`, Zweck `Verein.Lastschrift.Iban.v1`), unverschlüsselt nur die Maske
`DE•• •••• … ••12 34` (`iban_maskiert`); kein HMAC/Dublettenprüfung (bei IBANs per Wörterbuch umkehrbar, daher weggelassen).
BIC optional mit Formatprüfung. „Abgelaufen“ wird berechnet: 36 Monate nach letzter Nutzung bzw. Unterschrift; Einmal-Mandate
sind nach der ersten Nutzung verbraucht. Widerruf (Datum, Notiz) stellt das Mitglied auf Überweisung. Der Scan des
unterschriebenen Mandats liegt als `bytea` in der Zeile (Upload-Prüfung wie Kassenbelege, PDF/JPEG/PNG, ≤ 10 MB).
`mitglieder.zahlungsweise` (Überweisung/Lastschrift) ist die Vorgabe für neue Rechnungen; Lastschrift nur mit nutzbarem Mandat
und gültiger Gläubiger-ID. `finanzen.rechnungen.zahlweg` (Bestand per Migration „Ueberweisung“) ist bis zum Versand je Rechnung
änderbar; unversendete Entwürfe folgen Änderungen der Zahlungsweise. Beim Versand per Lastschrift: Fälligkeit = Datum + max(Zahlungsziel,
5 Tage), `mandat_id` und `letzte_nutzung` gesetzt, PDF/Mail mit Vorabankündigung (`RechnungPdf.Zahlungshinweis`, eingefroren als
`RechnungInhalt.Lastschrift`); ohne nutzbares Mandat geht die Rechnung als Überweisung hinaus. „Einzugsliste (CSV)“ je Fälligkeit
mit voller IBAN (protokollierter Export). **Bankverbindung und Gläubiger-ID** pflegt die Kasse unter „Verwaltung → Bankverbindung
& SEPA“ (`finanzen.bank_einstellungen`, eine Zeile; leer = Konfiguration `App:Verein:*`, Vorgabe Test-ID `DE98ZZZ09999999999`),
siehe 5.2.1. Rechte: sehen
`beitraege.lesen` (das Mitglied sieht eigene Zahlungsweise und Maske), pflegen und volle IBAN anzeigen `beitraege.bearbeiten`
(Finanzdaten gehören zur Kasse, nicht zur Mitgliederpflege). Protokoll: `IbanGeschuetzt` nur „(neu gesetzt)“, `IbanMaskiert` als
`DE…1234`, „IBAN angezeigt“ als eigener Eintrag; der KI-Assistent bekommt weder Mandate noch IBAN, Mandatsreferenz oder Gläubiger-ID.
Noch offen: CAMT-Abgleich bzw. Bankanschluss (siehe 5.2.2).

#### 5.2.1 SEPA-Lastschriftlauf, Rücklastschriften, Online-Mandate (umgesetzt)

- **Bankverbindung** (`BankEinstellung`, `Beitraege/Bankverbindung.cs`): Kontoinhaber, IBAN, BIC, Bank, Gläubiger-ID, Vorlauf
  (5–60 Tage, Vorgabe 14), Rücklastschriftgebühr. `Bankverbindung.VereinsDatenAsync` führt DB und `AppOptions.Verein` zusammen
  (DB gewinnt, Briefkopf bleibt Konfiguration); Rechnungen, Mahnungen, Mails, Zahlungsziel und pain.008 lesen nur noch darüber.
  Das Vereinskonto steht auf jeder Rechnung und gilt nicht als geheim (Klartext, protokolliert); Mitglieds-IBANs bleiben verschlüsselt.
- **Lastschriftlauf** (`finanzen.lastschrifteinzuege` + `einzug_posten`, `Beitraege/Lastschrifteinzuege.cs`): Posten = versendete
  Lastschrift-Rechnung mit aktivem Mandat und offenem Betrag, die in keinem nicht stornierten Lauf steht (genau einmal einziehen).
  Snapshot je Posten (Mandatsreferenz, Unterschrift, Kontoinhaber, BIC, Sequenz, Einzugstag = max(Fälligkeit, 2. TARGET-Bankarbeitstag),
  EndToEndId = Rechnungsnummer, Verwendungszweck); Gläubigerdaten am Lauf. Die XML (`SepaXml`, pain.008.001.08, UTF-8 ohne BOM) wird
  bei jedem Download aus Snapshot + entschlüsselter Mandats-IBAN neu erzeugt – keine Datei mit Klartext-IBANs in der DB. Sequenz:
  OOFF für Einmal-Mandate, FRST solange `lastschriftmandate.erster_einzug` leer ist, sonst RCUR. Status `Erstellt → Uebergeben →
  Gebucht`, `Storniert` gibt die Rechnungen frei. Erstellen läuft unter pg-Advisory-Lock; Erstellen, Download (`ProtokollArt.Export`),
  Statuswechsel stehen im Protokoll.
- **Rücklastschrift**: negative Zahlung (Quelle Lastschrift, verknüpft über `zahlungen.einzug_posten_id`) statt Storno – der Verlauf
  bleibt sichtbar, `Bezahlt` sinkt, Rechnung und Mahnwesen sehen den Posten wieder offen. Gebühr als `Sollbuchung` mit
  `Herkunft.Ruecklastschrift`. R-Codes in `Ruecklastschrift.Gruende`; AC01/AC04/AC06/AG01/MD01/MD06/MD07 widerrufen das Mandat und
  stellen auf Überweisung. Eine zurückgegebene Erstlastschrift setzt `erster_einzug` zurück (nächste wieder FRST). Optional Mail
  (Anlass `ruecklastschrift`, nur Postausgang). Die Rechnung kommt nicht automatisch in den nächsten Lauf – sie läuft ins Mahnwesen.
- **Online-Mandat** (`Beitraege/MandatOnline.cs`): Mitglied erteilt unter Profil → Beiträge ein Mandat (`Quelle Online`, Status
  `ZuPruefen`, Zeitpunkt, IP wie im Protokoll, Mandatstext mit maskierter IBAN). Das alte Mandat bleibt aktiv, bis die Kasse
  bestätigt (altes → `Widerrufen`, neues → `Aktiv`, Zahlungsweise Lastschrift) oder mit Grund ablehnt (`Abgelehnt`). Widerruf durch
  das Mitglied: aktives widerrufen, offenes abgelehnt, Überweisung. Rate-Limit `mitglied-bank` (10/10 min) plus höchstens 3
  Online-Mandate je 24 h; Mails (Anlass `lastschrift-mandat`) in den Postausgang. Protokoll ohne `OnlineText`/`OnlineIp`, KI-Filter
  entfernt EndToEndId, Verwendungszweck, Rückgaben, Online-Daten.

#### 5.2.2 Bankanschluss über Hibiscus (geplant)

Hibiscus (Jameica, mit HBCI/FinTS-Zugang des Vereinskontos) läuft beim Kassenwart oder als Hibiscus-Server; die Vereinsverwaltung
bekommt **keine** Bankzugangsdaten.

- **Einreichen**: Statt manuellem Upload übergibt ein Dienst den Lauf an Hibiscus – entweder als pain.008-Datei (Import in Hibiscus,
  „SEPA-Sammellastschrift“) oder über die XML-RPC-Schnittstelle des Hibiscus-Servers (Sammellastschrift anlegen; genaue Methode bei der Umsetzung gegen die Hibiscus-Version prüfen). Danach
  `POST …/einzuege/{id}/uebergeben`.
- **Bestätigen**: Kontoumsätze per CAMT.053 (Tagesauszug) bzw. CAMT.054 (Sammlerauflösung) importieren. Gutschrift eines Sammlers
  bzw. Einzelposten → `Lastschrifteinzuege.EinzugBestaetigenAsync(db, einzugId, endToEndIds, datum, kontoId: null, …)`; ohne
  `endToEndIds` werden alle offenen Posten gebucht.
- **Rückgaben**: Rücklastschriften (CAMT mit `RtrInf/Rsn/Cd`, Bank-Transaktionscode Rücklastschrift) →
  `Lastschrifteinzuege.RuecklastschriftErfassenAsync(db, endToEndId, datum, grund, gebuehr, mailSenden, …)`; die Bankgebühr steht im
  Umsatz (`ChrgsInf`) und kann als Gebühr übernommen werden.
- **Zuordnung** ausschließlich über die **EndToEndId** (= Rechnungsnummer, je Lauf eindeutig; `einzug_posten.end_to_end_id` ist
  indiziert). Mehrfach gelieferte Umsätze sind unkritisch: beide Hooks prüfen den Posten-Status und sind idempotent (Konflikt statt
  Doppelbuchung). Überweisungen (CAMT ohne Lastschriftbezug) später über Verwendungszweck/Rechnungsnummer.

### 5.3 Boote, Hafen, Winterlager

**Umgesetzt (Boote):** Neben den Maßen führt jedes Boot AIS (vorhanden, Tracking aus/privat/öffentlich), Kennung und Funk
(ENI, MMSI, Rufzeichen, ATIS, Segelnummer), Bau (Baujahr, Werft, Masthöhe) und die Gasprüfung (gültig bis); Änderungen
schreibt die Bootshistorie. **Haftpflicht:** `hafen.versicherungen` hält je Boot die hochgeladenen Nachweise (Foto/Scan
bzw. PDF in der Datenbank, im Browser verkleinert und ohne Metadaten), der jüngste gilt. Eigner, Boote-Bearbeiter und
Bootsleute eines Vereinsbootes laden hoch; `versicherung.pruefen` (Admin, Vorstand, Hafenwart, Geschäftsstelle) setzt
„verifiziert“ mit Gültigkeit oder lehnt mit Begründung ab. Die Auswertung `/boote/haftpflicht` zeigt die Lieger
(Hafen/Winterlager) mit Stand keiner/offen/abgelehnt/abgelaufen/gültig; ausgewählte Eigner werden per Chat-Direktnachricht
(vom Prüfer) oder Mail über den Postausgang erinnert, die Erinnerung steht in der Bootshistorie.

**Logbuch:** Freie Einträge der Historie gibt es als Kommentar (für alle, die das Boot sehen) oder als Logbucheintrag (`BootEreignisArt.Logbuch`) mit optionalem Foto/PDF in `hafen.boot_anhaenge` (getrennt, damit die Historie ohne Dateiinhalt lädt). Logbucheinträge sind privat (nur Verfasser) oder öffentlich; Vorgabe für neue Einträge ist die Kontoeinstellung `LogbuchPrivat` (Standard: privat). Öffentliche Einträge zählen zum [K]-Zähler und laufen im Kommentar-Feed des Chats mit (`/api/kommentare/alle`, Thema `logbuch:{BootId}`); ihr Anhang ist für alle Angemeldeten abrufbar, private nur für den Verfasser.

Liegeplätze, Winterlagerplätze (und später Spinde) teilen eine gemeinsame Struktur, damit der grafische Plan und die
Belegungslogik nur einmal gebaut werden.

```mermaid
erDiagram
    MITGLIED ||--o{ BOOTSEIGNER : ""
    BOOT ||--o{ BOOTSEIGNER : "Eignergemeinschaft"
    ANLAGE ||--o{ BEREICH : ""
    BEREICH ||--o{ PLATZ : ""
    PLATZ ||--o{ BELEGUNG : ""
    BOOT ||--o{ BELEGUNG : ""
    BELEGUNG ||--o{ ABWESENHEIT : ""
    MITGLIED ||--o{ WARTELISTE : ""

    BOOT {
        string name
        string typ
        decimal laenge_m
        decimal breite_m
        decimal tiefgang_m
        int gewicht_kg
        string kennzeichen
        date versichert_bis
    }
    ANLAGE {
        string name "Hafen, Winterlager"
        string art "hafen, winterlager"
        jsonb lageplan "SVG-Grundlage"
    }
    BEREICH {
        string name "Weststeg, Nordsteg, …"
    }
    PLATZ {
        string nummer
        string platzart "laengsseits, ausleger, fingersteg, halle, frei"
        decimal max_laenge_m
        decimal max_breite_m
        decimal max_tiefgang_m
        decimal wassertiefe_mnw_m
        bool faellt_trocken
        bool strom
        bool wasser
        jsonb geometrie "Polygon im Lageplan"
        string status "nutzbar, gesperrt"
    }
    BELEGUNG {
        date von
        date bis
        string art "saison, gast, vertretung"
    }
    WARTELISTE {
        date eingang
        jsonb wunsch "Maße, Bereich"
        string status
    }
```

- **Platzprüfung** in `Verein.Core/Hafen/PlatzPruefung`: Maße, Tiefgang gegen Wassertiefe bzw. „fällt trocken“
  (Kielboot nicht auf trockenfallendem Platz), Überschneidung von Belegungen. Liefert Fehler und Warnungen;
  Warnungen kann der Hafenwart bewusst übergehen (wird protokolliert).
- **Nummerierung:** `nummer` ist die fachliche Platznummer (Text, frei wählbar), dazu ein Sortierfeld für Listen.
  Im Hafen SV „Weser“ beginnt die Zählung am Tor links (Südende Oststeg). Der Plan-Editor kann Nummern entlang
  eines Stegs fortlaufend vergeben.
- **Stege ohne Liegeplätze** (z. B. Ponton „Seemann“) erscheinen im Lageplan nur als Kontur, ohne Plätze.
- **Warteliste:** Rangfolge über eine dokumentierte, konfigurierbare Regel (Standard: Eingangsdatum). Jede Vergabe
  und jedes Überspringen wird mit Begründung protokolliert.
- **Lageplan:** `tools/hafenplan` erzeugt aus der OSM-Geometrie der Stege (wie `tools/revier` in OnlineTraining) eine
  SVG-Grundlage in Metern. Plätze werden im Plan-Editor als Polygone darauf gezeichnet. Quellenangabe
  „© OpenStreetMap-Mitwirkende (ODbL)“ im Plan.
- **Gebühren:** `IZusatzbetragQuelle` des Hafen-Moduls liefert je aktiver Saisonbelegung einen Betrag nach
  Gebührenordnung (z. B. € je Meter Bootslänge).

### 5.4 Events, Arbeitsdienst, Kran

```mermaid
erDiagram
    EVENTART ||--o{ EVENT : ""
    EVENTSERIE ||--o{ EVENT : "Termine"
    EVENT ||--o{ ANMELDUNG : ""
    MITGLIED ||--o{ ANMELDUNG : ""
    EVENT ||--o{ AUFGABE : "z. B. Arbeitsdienst"
    MITGLIED ||--o{ ARBEITSSTUNDEN : ""
    EVENT |o--o{ ARBEITSSTUNDEN : ""
    EVENT ||--o{ ZEITFENSTER : "z. B. Krantag"

    EVENT {
        string titel
        timestamptz beginn
        timestamptz ende
        string ort
        string sichtbarkeit "oeffentlich, mitglieder, gruppe"
        int teilnehmerlimit
        timestamptz anmeldeschluss
        uuid cms_seite_id
        uuid chat_kanal_id
    }
    EVENTSERIE {
        string rrule "z. B. jeden Mittwoch"
    }
    ARBEITSSTUNDEN {
        date datum
        decimal stunden
        string status "erfasst, bestaetigt, abgelehnt"
    }
```

- **Serientermine** über RRULE (RFC 5545); einzelne Termine werden beim Anlegen erzeugt (für ein Jahr im Voraus)
  und lassen sich einzeln ändern oder absagen.
- **iCal-Feed** je Person mit geheimem Token in der URL (widerrufbar), je Eventart öffentlich, sofern freigegeben.
- **Kran:** Krantag = Event mit Zeitfenstern; Buchung je Boot, Prüfung gegen Krangewicht.
- **Arbeitsdienst:** Jahreskonto wird berechnet (Soll aus Beitragsgruppe minus bestätigte Stunden). Fehlstunden ×
  Satz werden über `IZusatzbetragQuelle` im Abrechnungslauf berechnet.

### 5.5 Chat

```mermaid
erDiagram
    KANAL ||--o{ KANALMITGLIED : ""
    KONTO ||--o{ KANALMITGLIED : ""
    KANAL ||--o{ NACHRICHT : ""
    NACHRICHT |o--o{ NACHRICHT : "Antwort"
    NACHRICHT ||--o{ MELDUNG : ""

    KANAL {
        string art "verein, gruppe, event, direkt, training"
        string name
        uuid bezug_id "Gruppe oder Event"
        bool archiviert
    }
    KANALMITGLIED {
        uuid zuletzt_gelesen "Nachrichten-ID"
        string mail_benachrichtigung "aus, sofort, taeglich, erwaehnungen"
        bool kanal_admin
    }
    NACHRICHT {
        uuid id "UUIDv7, sortierbar"
        text text
        timestamptz bearbeitet
        timestamptz geloescht "Platzhalter bleibt"
        jsonb erwaehnungen
    }
```

- Chat hängt am **Konto**, nicht am Mitglied (auch Ausbilder ohne Mitgliedschaft können teilnehmen, wenn erlaubt).
- Gruppen- und Event-Kanäle synchronisieren ihre Mitglieder automatisch mit Gruppe bzw. Anmeldungen.
- **Ungelesen** = Nachrichten mit `id > zuletzt_gelesen` (dank UUIDv7 ohne Zeitstempel-Vergleich).
- **Mail-Benachrichtigung:** Ein Dienst prüft regelmäßig ungelesene Nachrichten je Kanalmitglied und Einstellung;
  „sofort“ wird um einige Minuten verzögert und gebündelt (keine Mail je Nachricht), „täglich“ als Digest. Kein Mail,
  wenn die Person in der Zwischenzeit gelesen hat.
- **Aufbewahrung:** konfigurierbare Frist (z. B. 24 Monate), danach werden Nachrichten gelöscht.
- **Orte auf der Karte** (`GET /api/chat/orte?tage=`, `ChatOrte`): Nachrichten mit Position der letzten höchstens 21 Tage nach
  denselben Regeln wie beim Lesen – nur Kanäle mit Mitgliedschaft, nicht archiviert, nicht unter „Kanäle wählen“ ausgeblendet,
  ohne gelöschte; moderiert Ausgeblendetes nur für Absender, Moderatoren des Kanals und „Chat verwalten“ (`ChatService.Filtern`).
  Deep Link `/chat/<kanal>?nachricht=<id>` lädt ältere Seiten nach und hebt die Nachricht hervor.

### 5.6 CMS

- `Seite` (Slug, Titel, Bereich, Sichtbarkeit, Gruppe) und `Seitenversion` (Inhalt, Autor, Zeitpunkt, Status
  Entwurf/veröffentlicht).
- Editor: **Tiptap** wie im Fragen-Editor von OnlineTraining (`RichTextEditor.vue`), Ausgabe HTML.
- **HTML wird serverseitig bereinigt** (Allowlist, wie `ExplanationHtml.cs` in OnlineTraining) und im Browser
  zusätzlich mit DOMPurify. Bilder als Upload im Volume `uploads`.
- Rechte je Bereich: Trainingsleiter pflegen „ihre“ Bereiche, Vorstand alle.

### 5.7 Querschnitt

| Tabelle | Zweck |
|---|---|
| `module_einstellungen` | Modul an/aus, modulbezogene Einstellungen (jsonb) |
| `protokoll` | Wer, wann, welche Entität, Änderungen als jsonb (alt → neu); alle Fachobjekte und Anmeldungen – Konzept: [PROTOKOLL.md](PROTOKOLL.md) |
| `jobs` | Hintergrundaufträge mit Fortschritt und Protokoll |
| `mail_outbox` | Mailwarteschlange |
| `dateien` | Uploads (Bootsfotos, CMS-Bilder, Importe) mit Verweis aufs Volume |

---

## 6. Sicherheit und Datenschutz

### 6.1 Rechte (Vorschlag)

| Permission | Admin | Vorstand | Kassenwartin | Hafenwart | Trainingsleiter | Mitglied |
|---|:-:|:-:|:-:|:-:|:-:|:-:|
| `mitglieder.lesen` | ✓ | ✓ | ✓ | Name, Kontakt | Name, Kontakt | – |
| `mitglieder.bearbeiten` | ✓ | ✓ | – | – | – | eigene |
| `finanzen.lesen` / `.bearbeiten` | ✓ | lesen | ✓ | – | – | eigene |
| `finanzen.bankdaten` | ✓ | – | ✓ | – | – | eigene |
| `boote.*`, `hafen.*` | ✓ | lesen | lesen | ✓ | – | eigene Boote |
| `schluessel.lesen` / `.bearbeiten` | ✓ | ✓ | – | ✓ | – | eigene Schlüssel |
| `kassenbuch.lesen` / `.bearbeiten` (auch Geschäftsstelle) | ✓ | – | ✓ | – | – | – |
| `versicherung.pruefen` (auch Geschäftsstelle) | ✓ | ✓ | – | ✓ | – | eigene Police hochladen |
| `events.bearbeiten` | ✓ | ✓ | – | Krantage | ✓ | – |
| `cms.bearbeiten` | ✓ | ✓ | – | – | eigene Bereiche | – |
| `chat.moderieren` | ✓ | ✓ | – | – | eigene Kanäle | – |
| `system.module`, `system.einstellungen` | ✓ | – | – | – | – | – |

„Eigene“ wird nicht über Permissions, sondern über Datenfilter im Endpunkt gelöst (Konto ↔ Mitglied).

### 6.2 Maßnahmen

- **Verschlüsselung der IBAN** auf Spaltenebene mit ASP.NET Data Protection (wie das SMTP-Passwort in
  OnlineTraining). Für die Dublettenprüfung zusätzlich ein HMAC der IBAN, zur Anzeige nur die letzten vier Stellen.
  *(Umgesetzt für Lastschriftmandate, siehe 5.2 – ohne HMAC.)*
  → **Der Schlüsselordner `/keys` ist damit geschäftskritisch:** Geht er verloren, sind alle Bankdaten unlesbar.
  Er wird getrennt von der Datenbank, aber mit gleicher Sorgfalt gesichert.
- **Zwei-Faktor-Anmeldung (TOTP)** im Kern, Pflicht für alle Konten mit `beitraege.bearbeiten`, `mitglieder.bearbeiten` oder
  `system.*` – Konzept: [ZWEI-FAKTOR.md](ZWEI-FAKTOR.md).
- **Audit-Protokoll** (Abschnitt 5.7), nur für Admin und Vorstand einsehbar, Aufbewahrung nach Löschkonzept.
- **Datensparsamkeit in Listen:** Bankdaten und Geburtsdaten erscheinen nur in Detailansichten mit Recht, nie in
  Exporten ohne ausdrückliche Auswahl.
- **Exporte und Serienmails** werden protokolliert (wer hat welche Liste exportiert).
- **Löschkonzept:** Nach Austritt werden Kontaktdaten nach Frist X gelöscht bzw. anonymisiert; Finanzdaten bleiben
  gemäß Aufbewahrungsfrist (steuerlich bis zu 10 Jahre) und werden danach gelöscht. Fristen in den Einstellungen,
  Löschung als Job mit Protokoll.
- Rate-Limit, sichere Header, Forwarded Headers hinter Caddy: aus dem Kern.

---

## 7. SSO mit OnlineTraining

### 7.1 Ausgangslage

OnlineTraining gibt eigene, undurchsichtige Bearer-Tokens aus (Hash in der DB, Rotation). Das funktioniert nur
innerhalb einer Anwendung. Für SSO braucht es einen Standard.

### 7.2 Vorschlag

- Die Vereinsverwaltung wird bei aktivem SSO zum **OpenID-Connect-Anbieter** (OpenIddict im Kern, Modul
  `TrainingKopplung`). Sie ist führend, weil sie die Mitglieder kennt.
- OnlineTraining wird **OIDC-Client** (Authorization Code + PKCE). Nach der Anmeldung über die Vereinsverwaltung
  stellt OnlineTraining wie bisher seine eigenen Tokens aus – der Rest von OnlineTraining bleibt unverändert.
- **Lokale Anmeldung in OnlineTraining bleibt vollwertig und dauerhaft erhalten.** OnlineTraining wird auch
  Nichtmitgliedern angeboten (z. B. Kursteilnehmer von außen). Diese haben kein Konto in der Vereinsverwaltung und
  sollen auch keins bekommen – sie melden sich lokal in OnlineTraining an (Registrierung, Einladung, Kennwort
  vergessen, Profil, Datenexport, Konto löschen). SSO ist ein **zusätzlicher** Anmeldeweg für Mitglieder, kein Ersatz.
- **Kontenzusammenführung:** Beim ersten SSO-Login wird per E-Mail-Adresse ein vorhandenes OnlineTraining-Konto
  gesucht und nach Bestätigung (Kennwort des alten Kontos) verknüpft. Unterschiedliche Adressen: manuelle
  Verknüpfung im Profil.
- Abschaltbar auf beiden Seiten; ohne SSO arbeiten beide Anwendungen wie bisher.

### 7.3 Folgen der lokalen Anmeldung für Nichtmitglieder

- **Kern:** Die lokale Anmeldung (Kennwort, Token-Rotation, Einladungen, Kennwort-Reset, TOTP) bleibt vollständig im
  Kern und wird von beiden Anwendungen genutzt. OIDC ist ein optionaler Zusatz, kein Umbau der Anmeldung.
- **Anmeldeseite in OnlineTraining:** E-Mail/Kennwort wie bisher, darunter „Mit Vereinskonto anmelden“, wenn SSO aktiv
  ist.
- **Kontoart in OnlineTraining:** `lokal` oder `verknüpft` (mit `external_subject` der Vereinsverwaltung). Ein
  verknüpftes Konto kann zusätzlich ein lokales Kennwort behalten, damit Mitglieder auch bei Ausfall der
  Vereinsverwaltung weiterarbeiten können (beschlossen, abschaltbar).
- **Keine Abhängigkeit im Betrieb:** Fällt die Vereinsverwaltung aus oder wird SSO abgeschaltet, funktioniert
  OnlineTraining für lokale Konten unverändert weiter.
- **Austritt aus dem Verein:** Das verknüpfte Konto in OnlineTraining wird nicht gelöscht, sondern verliert nur die
  Verknüpfung bzw. vereinsgebundene Rollen; die Person kann OnlineTraining als Nichtmitglied mit lokalem Kennwort
  weiter nutzen.
- **Datenschutz:** Daten von Nichtmitgliedern bleiben ausschließlich in der Datenbank von OnlineTraining und werden
  nicht an die Vereinsverwaltung übertragen. Datenexport und Löschung laufen für sie allein über OnlineTraining.
- **Löschfristen:** Die automatische Löschung inaktiver Konten (24 Monate) bleibt in OnlineTraining für lokale Konten
  aktiv – im Gegensatz zur Vereinsverwaltung (E15).

### 7.4 Alternative

Alternative: ein dritter Dienst nur für Identität (z. B. Keycloak). Mehr Trennung, aber ein weiterer Container,
eine weitere Datenbank und deutlich mehr Betriebsaufwand – für einen Verein nicht gerechtfertigt.

---

## 8. Austausch von Chat und Trainings-Kommentaren

OnlineTraining hat Team-Kommentare (`TeamComment`: Team, Inhalt `bereich:kennung`, Antworten).

- Austausch über eine **Server-zu-Server-Schnittstelle** mit eigenem Client (OIDC Client Credentials, nur wenn SSO
  aktiv ist – sonst fehlt die Zuordnung der Personen).
- Abbildung: Ein OnlineTraining-Team kann mit einem Chat-Kanal der Art `training` verbunden werden. Neue Kommentare
  erscheinen dort mit Link zum kommentierten Inhalt; Antworten im Chat gehen als Antwort zurück an den Kommentar.
- Übertragung per Webhook (OnlineTraining → Verein) und API-Aufruf (Verein → OnlineTraining), mit Wiederholung über
  die Outbox. Duplikate werden über die ID des Ursprungs verhindert.
- Sichtbarkeit bleibt wie in OnlineTraining: nur Teammitglieder. Anonyme Teams werden nicht verbunden.
- **Nichtmitglieder im Team:** Ihre Kommentare erscheinen im Chat nur mit Anzeigename und Kennzeichnung „Gast“;
  es wird kein Konto in der Vereinsverwaltung angelegt. Antworten aus dem Chat sehen sie weiterhin in OnlineTraining.
  Ob Teams mit Nichtmitgliedern überhaupt verbunden werden dürfen, entscheidet der Teamleiter (Zustimmung der
  Teilnehmer im Team-Hinweis).

Dafür braucht OnlineTraining neue Endpunkte und Webhooks – das ist eine Änderung im Repo OnlineTraining.

---

## 9. Frontend

- Vue 3 + Vite + TypeScript + Pinia wie OnlineTraining; Build nach `backend/Verein.Api/wwwroot`.
- Gemeinsame Teile aus `@verein/platform-web`: API-Client mit Sitzung, Anmeldung, Profil, Rechtstexte,
  Admin-Grundseiten, Grundstil.
- Ordner je Modul unter `src/modules/<key>/` mit eigenen Routen; der Router registriert nur aktive Module.
- **Hafenplan:** eigene SVG-Komponente mit Zoom/Pan, Plätze als Polygone, Farben nach Status, Tastaturbedienung und
  Liste als Alternative (Barrierefreiheit). Auf dem Handy Liste zuerst, Plan optional.
- **Kalender:** FullCalendar (Standard-Pakete, MIT-Lizenz) für Monats-/Wochenansicht; Liste als Standard auf dem Handy.
- **Chat:** `@microsoft/signalr`; Nachrichten virtuell gescrollt.
- **Mobil zuerst** für Mitgliederfunktionen (Kalender, Anmeldung, Chat, Abwesenheit, Arbeitsstunden);
  Verwaltungsansichten für Desktop optimiert.
- Später optional: PWA mit Web-Push für Chat-Benachrichtigungen.

---

## 10. Betrieb

### 10.1 Deployment

| | Vereinsverwaltung | OnlineTraining |
|---|---|---|
| Compose-Projekt | `verein` | `onlinetraining` |
| Container | `verein-app`, `verein-db` | `onlinetraining-app`, `onlinetraining-db` |
| Volumes | `pgdata`, `dp_keys`, `verein_data` (`/data`, App:DatenVerzeichnis) | `pgdata`, `dp_keys`, `mapdata` |
| Lokale Ports (Entwicklung) | 5130 / 5535 | 5120 / 5534 |
| Proxy-Netz | gemeinsames externes Netz (`PROXY_NETWORK`) | dto. |
| Deploy | `deploy/deploy.sh`, GitHub Environment `production` | dto. |

Caddy bekommt einen zusätzlichen Site-Block für die Subdomain der Vereinsverwaltung.

### 10.2 Backup und Wiederherstellung

- **Täglich** `pg_dump` (komprimiert, verschlüsselt) plus Sicherung von `dp_keys` und `uploads`. `verein_data` (Seekarte,
  Seezeichen) lässt sich jederzeit neu erzeugen und gehört nicht ins Backup.
- **Außer Haus** (zweiter Standort / Cloud-Speicher), Aufbewahrung z. B. 7 täglich, 4 wöchentlich, 12 monatlich.
- **Wiederherstellung wird geübt** (mindestens halbjährlich, dokumentiert in `deploy/RESTORE.md`). Ein Backup, das nie
  zurückgespielt wurde, ist keins.
- Vor jedem Deploy mit Migration ein zusätzlicher Dump.

### 10.3 Überwachung

- `/api/health` wie OnlineTraining (prüft auch DB und Job-Worker).
- Fehlgeschlagene Jobs und Mails erscheinen in der Verwaltung; optional Mail an Admin.

---

## 11. Qualität

### 11.1 Tests

| Ebene | Inhalt |
|---|---|
| Unit (`Verein.Tests.Unit`) | Beitragsberechnung, Abrechnungslauf, pain.008 gegen XSD, CAMT-Zuordnung, IBAN-Prüfung, Platzprüfung, Warteliste, RRULE, Arbeitsstundenkonto |
| Integration (`Verein.Tests.Integration`) | Endpunkte mit Testcontainers, Rechte je Rolle (jede Permission wird positiv und negativ getestet), Modul-Abschaltung, Import |
| Frontend | Vitest für Logik und Komponenten |
| Last | Testdatengenerator mit 20.000 Mitgliedern, 2.000 Booten, 500 Plätzen, 1 Mio. Chat-Nachrichten; Ziel: Listen < 300 ms, Abrechnungslauf < 2 min |

### 11.2 Skalierung auf 20.000 Mitglieder

Für PostgreSQL ist das eine kleine Datenmenge. Engpässe entstehen eher im Code:

- Listen ausschließlich mit serverseitigem Paging, Filter und Sortierung; keine „alle laden“-Endpunkte.
- Keine N+1-Abfragen (Projektionen statt Lazy Loading, Lazy Loading ist aus).
- Massenoperationen (Abrechnungslauf, Import) in Batches mit `ExecuteUpdate`/`COPY`.
- Serienmails über die Outbox mit Rate-Limit.
- Chat: Paging über UUIDv7, Index auf `(kanal_id, id)`.

---

## 12. Entscheidungen

| Nr. | Entscheidung | Status |
|---|---|---|
| E1 | Gemeinsamer Kern mit OnlineTraining | **beschlossen** |
| E2 | Saubere Neuentwicklung ohne JVerein-Code | **beschlossen** |
| E3 | Keine Mandantenfähigkeit | **beschlossen** |
| E4 | Chat im ersten Einsatz | **beschlossen** |
| E5 | Modularer Monolith, Module abschaltbar | **beschlossen** |
| E6 | Kern als eigenes Repo `plattform`, verteilt über GitHub Packages (NuGet + npm) | **beschlossen** |
| E7 | Rechte (Permissions + Rollen) statt Flags im Kern; OnlineTraining wird migriert | **beschlossen** |
| E8 | Eine DB, ein Schema je Modul | **beschlossen** |
| E9 | Hintergrundaufträge und Mail-Outbox in PostgreSQL, keine weitere Infrastruktur | **beschlossen** |
| E10 | Chat über SignalR in der App, ohne Backplane | **beschlossen** |
| E11 | Vereinsverwaltung als OIDC-Anbieter (OpenIddict), OnlineTraining als Client | **beschlossen** |
| E12 | IBAN mit Data Protection verschlüsselt, HMAC für Dubletten | **beschlossen** |
| E13 | Keine Buchhaltung, nur Sollbuchungen/Zahlungen/OP + Export | **beschlossen** |
| E14 | Hafenplan aus OSM-Geometrie, nicht aus Luftbildern | **beschlossen** |
| E15 | Automatische Löschung inaktiver Konten in der Vereinsverwaltung aus | **beschlossen** |
| E16 | OnlineTraining behält vollwertige lokale Anmeldung für Nichtmitglieder; SSO nur zusätzlich | **beschlossen** |

---

## 13. Umsetzungsreihenfolge

| Phase | Inhalt | Repo |
|---|---|---|
| 0 | Kern aus OnlineTraining herauslösen (Repo `plattform`, Pakete), Rechte-Modell, TOTP; OnlineTraining stellt auf den Kern um – **ohne sichtbare Änderung für Nutzer** | plattform, OnlineTraining |
| 1 | Grundgerüst Vereinsverwaltung: Projektstruktur, CI/Deploy, Modulsystem, Audit, Jobs, Outbox | verein |
| 2 | Mitglieder, Gruppen, Funktionen, Excel-Import | verein |
| 3 | Beiträge & SEPA (Abrechnungslauf, Mandate, pain.008), danach CAMT-Import | verein |
| 4 | Boote, Hafen mit Lageplan und Warteliste | verein |
| 5 | Events & Kalender, Arbeitsdienst | verein |
| 6 | Chat mit Mail-Benachrichtigung | verein |
| 7 | **Erster Einsatz** – Parallelbetrieb mit Excel für eine Abrechnungsperiode | – |
| 8 | CMS, Winterlager, Kran, Vereinsboote, Schlüssel | verein |
| 9 | SSO und Kommentar-Austausch mit OnlineTraining | verein, OnlineTraining |

**Risiko Phase 0:** Sie verändert eine laufende Anwendung, ohne dass Nutzer etwas davon haben. Sie muss vollständig
durch die vorhandenen Tests von OnlineTraining abgesichert sein und kann notfalls zurückgestellt werden: Phase 1–6
lassen sich auch mit einer zunächst kopierten Kernversion beginnen, die später durch das Paket ersetzt wird. Dann
aber mit festem Termin für die Zusammenführung.

---

## 14. Offene Punkte

1. Domain bzw. Subdomain der Vereinsverwaltung.
2. Hausbank und deren SEPA-Spezifikation (Format-Version, EBICS oder Datei-Upload im Online-Banking) – Bankdaten
   noch unbekannt, wird später geklärt. **Beschlossen:** Bankanbindung nur lesend (Kontoauszüge abrufen bzw.
   importieren); die Anwendung erteilt keine Zahlungsaufträge an die Bank.
3. Wer übernimmt die Rolle Admin im Betrieb (Updates, Backups, Wiederherstellung)?
4. Speicherort für Backups außer Haus.
5. Löschfristen nach Austritt (Vorstandsbeschluss / Datenschutzkonzept).
