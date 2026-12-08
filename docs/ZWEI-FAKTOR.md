# Zwei-Faktor-Anmeldung (2FA) – Konzept

Stand: 2026-12-08 · Status: Konzept, noch nicht umgesetzt

## 1. Ziel

Konten mit weitreichenden Rechten (Funktionsträger) sollen sich nicht allein mit einem Kennwort anmelden können. Ein
gestohlenes oder erratenes Kennwort reicht dann nicht mehr, um Mitgliederdaten, Finanzen oder Rechte zu ändern.

- Für Funktionsträger ist 2FA **Pflicht**, für alle anderen Mitglieder **freiwillig**.
- Das bestehende Anmeldeverfahren (Access-/Refresh-Token, Anmeldeschutz, Protokoll) bleibt erhalten; 2FA ist ein
  zusätzlicher Schritt zwischen Kennwortprüfung und Token-Ausgabe.

## 2. Verfahren

| Verfahren | Einsatz |
|---|---|
| **TOTP** (RFC 6238, 6 Ziffern, 30 s) über eine Authenticator-App (z. B. Aegis, Google/Microsoft Authenticator, 2FAS) | Standard, Stufe 1 |
| **Wiederherstellungscodes** (10 Stück, je einmal nutzbar) | Ersatz bei verlorenem Handy |
| **Passkeys** (WebAuthn) | optional, Stufe 2 – ersetzt dann Kennwort *und* Code |

Bewusst **nicht**: SMS (Kosten, SIM-Swapping) und Codes per E-Mail (das Postfach ist oft mit demselben Kennwort
geschützt).

## 3. Wer muss 2FA nutzen?

Pflicht hängt an **Rechten**, nicht an Rollennamen, damit neue Rollen automatisch erfasst werden. Einstellbar unter
Verwaltung → Protokoll → Einstellungen (Abschnitt „Zwei-Faktor-Anmeldung“), Vorgabe:

- `system.module`, `system.benutzer`, `system.mail`, `system.protokoll`
- `mitglieder.bearbeiten`
- `beitraege.bearbeiten`

Damit sind Admin, Vorstand, Geschäftsstelle und Kassenwart erfasst; Hafenwart und Trainingsleiter nur, wenn ihre Rolle
eines dieser Rechte enthält. Zusätzlich kann ein Admin 2FA für einzelne Konten verlangen.

**Übergangsfrist:** Beim Einschalten der Pflicht (bzw. wenn jemand ein betroffenes Recht neu bekommt) gilt eine
einstellbare Frist (Vorgabe 14 Tage). In dieser Zeit erscheint nach der Anmeldung ein Hinweis „2FA jetzt einrichten“;
danach ist die Anmeldung erst nach dem Einrichten möglich (die Einrichtungsseite ist dann die einzige erreichbare Seite).

## 4. Abläufe

### 4.1 Einrichten (Profil → Einstellungen → Sicherheit)

1. Aktuelles Kennwort bestätigen.
2. Server erzeugt ein Geheimnis (160 bit) und zeigt QR-Code (`otpauth://totp/Verein:<E-Mail>?secret=…&issuer=<Vereinsname>`)
   und den Schlüssel zum Abtippen.
3. Nutzer gibt einen Code aus der App ein → erst dann ist 2FA aktiv.
4. Anzeige der 10 Wiederherstellungscodes (einmalig, mit „Drucken“/„Kopieren“ und Hinweis, sie sicher aufzubewahren).

### 4.2 Anmelden

1. E-Mail + Kennwort wie bisher (inkl. Anmeldeschutz).
2. Ist 2FA aktiv, gibt `/api/auth/login` **kein** Token aus, sondern `{ zweiterFaktor: true, vorgang: "<kurzlebiges Ticket>" }`
   (Ticket 5 Minuten gültig, nur für diesen Schritt, gehasht gespeichert).
3. Eingabe des 6-stelligen Codes oder eines Wiederherstellungscodes → `/api/auth/login/2fa` → Tokens wie bisher.
4. Optional „Diesem Gerät 30 Tage vertrauen“: eigenes, an das Gerät gebundenes Token (HttpOnly-Cookie bzw. lokaler
   Speicher), widerrufbar unter Profil → Sicherheit. Für Funktionsträger einstellbar abschaltbar.

Toleranz: ±1 Zeitfenster (30 s) wegen Uhrabweichung; jeder Code nur einmal verwendbar (letztes verwendetes Zeitfenster je
Konto speichern).

### 4.3 Verlorenes Handy

- Mit Wiederherstellungscode anmelden → 2FA neu einrichten (alte Codes werden ungültig).
- Ohne Code: Admin (Recht `system.benutzer`) setzt 2FA unter Verwaltung → Benutzer zurück. Der Nutzer muss beim nächsten
  Anmelden neu einrichten. Ein Admin kann seine eigene 2FA nicht selbst zurücksetzen (Vier-Augen-Prinzip; mindestens zwei
  Admins empfohlen).

## 5. Datenmodell

`platform.konten` (neu):

| Feld | Bedeutung |
|---|---|
| `zweiter_faktor_geheimnis` | TOTP-Geheimnis, **verschlüsselt** mit ASP.NET Data Protection (Schlüssel im Volume `/keys`, nicht in der DB) |
| `zweiter_faktor_seit` | aktiv seit (null = aus) |
| `zweiter_faktor_letztes_fenster` | gegen Wiederverwendung eines Codes |
| `zweiter_faktor_pflicht_ab` | Ende der Übergangsfrist (null = keine Pflicht) |

`platform.wiederherstellungscodes`: Konto, Hash (wie Kennwörter), verwendet am.
`platform.vertraute_geraete`: Konto, Token-Hash, Bezeichnung (Browser/OS), erstellt, zuletzt genutzt, läuft ab.

Die Geheimnis-Spalte ist im Protokoll-Interceptor als geheim markiert (wie `PasswordHash`).

## 6. Anmeldeschutz und Protokoll

- Falsche Codes zählen wie falsche Kennwörter in den Anmeldeschutz (5 Fehlversuche → Konto- und IP-Sperre).
- Neue Protokollarten bzw. -texte: „2FA eingerichtet“, „2FA zurückgesetzt (durch …)“, „Anmeldung mit
  Wiederherstellungscode“, „Gerät als vertraut gespeichert/entfernt“, „zweiter Faktor falsch“.
- Hinweis im Chat-Kanal „Sicherheit“ bei: Zurücksetzen durch Admin, Anmeldung mit Wiederherstellungscode,
  Häufung falscher Codes.
- Die eigene Änderungshistorie zeigt diese Ereignisse ebenfalls.

## 7. Oberfläche

- Profil → Einstellungen → **Sicherheit**: Status, Einrichten/Neu einrichten, neue Wiederherstellungscodes, vertraute
  Geräte, Abschalten (nur wenn keine Pflicht).
- Anmeldeseite: zweiter Schritt „Code aus der Authenticator-App“ mit Link „Wiederherstellungscode verwenden“.
- Verwaltung → Benutzer: Spalte/Badge „2FA“, Filter „Pflicht, aber nicht eingerichtet“, Knopf „2FA zurücksetzen“.
- Hilfe: Artikel zum Einrichten mit App-Empfehlungen.

## 8. Technik

- TOTP selbst implementiert (HMAC-SHA1 nach RFC 6238, wenige Zeilen) oder Bibliothek `Otp.NET`; QR-Code
  clientseitig erzeugen (das Geheimnis verlässt den Server nur einmal beim Einrichten).
- Data-Protection-Schlüssel dauerhaft im Docker-Volume speichern, sonst sind die Geheimnisse nach einem Neustart
  unlesbar (beim Ausliefern prüfen).
- Tests: TOTP-Berechnung gegen RFC-6238-Testvektoren, Zeitfenster-Toleranz, Wiederverwendung, Pflicht-/Fristlogik.

## 9. Umsetzung in Stufen

1. TOTP + Wiederherstellungscodes, freiwillig, Admin-Zurücksetzen, Protokoll. (≈ 1–2 Tage)
2. Pflicht nach Rechten mit Übergangsfrist, Benutzerliste/Filter, „Gerät vertrauen“.
3. Optional Passkeys (WebAuthn).

## 10. Offene Fragen

- Soll „Gerät vertrauen“ für Funktionsträger erlaubt sein (Bequemlichkeit vs. Sicherheit)?
- Länge der Übergangsfrist (Vorschlag 14 Tage).
- Sollen auch Bootsleute/Hafenwart (Recht `boote.bearbeiten`, `hafen.bearbeiten`) unter die Pflicht fallen?
