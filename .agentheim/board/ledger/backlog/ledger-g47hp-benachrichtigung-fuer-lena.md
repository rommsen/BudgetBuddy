---
id: ledger-g47hp
title: "Nachricht über ntfy bei neuen Fragen"
status: backlog
type: feature
context: ledger
created: 2026-10-24
completed:
depends_on: [ledger-p2hd0]
blocks: []
tags: [backend, frontend, multi-user, ntfy, benachrichtigung, secrets]
related_adrs: [0056, 0071]
related_research: []
prior_art: [ledger-xfjcp]
---

## Why
Der Gefragte erfährt von einer Frage, ohne BB zu öffnen.

## What
Der Entwurf unten.

### Entwurf: Entprellung und Versand
**Zustand je Frage:** Tabelle `question_notifications (question_id PRIMARY KEY, notified_at)`. Einstellungen je Nutzer in `user_notifications (user_id PRIMARY KEY, topic verschlüsselt, enabled_since)`.
- Zu melden an U: offen, an U gerichtet, Buchung sichtbar, `AskedAt >= enabled_since`, `questionId` nicht in der Tabelle.
- Fällig: `now >= jüngste AskedAt + 5 min` oder `now >= älteste AskedAt + 30 min`. Reine Funktion, Uhr als Parameter.
- `enabled_since` macht eine Sonderbehandlung überflüssig: Übernommene Lena-Flags und Fragen vor dem Einschalten melden nie. Aus und wieder an setzt den Zeitpunkt neu.
- Gegen einen Zeiger je Nutzer: Er versagt, wenn während des Sendens eine Frage dazukommt.

**Neustart und Ausfall:** erst senden, nach 2xx genau die gezählten Ids eintragen. Ein Absturz dazwischen gibt höchstens eine doppelte Nachricht, die umgekehrte Reihenfolge verlöre eine. Bei Ausfall Pausen von 1, 5, 15, 60 Minuten im Speicher, die Zahl wird je Versuch neu berechnet. 4xx außer 429 erscheint in den Einstellungen und wird erst nach einer Änderung oder Testnachricht wieder versucht. Timeout 10 s.

**Testbar: ja.** `NtfyWorker(tick, period)` wie `Server/AutoFetchWorker.fs:17`, Takt 1 Minute, Ports `UtcNow`, `LoadPending`, `MarkNotified`, `Send` mit eingespeistem `HttpClient`. Registriert nur in `Program.fs`. `NetworkCallGuardTests.fs` bekommt das Modul in `clientModules` und `ntfy\.sh` in `directMarker`, `StructureGuardTests.fs` ein Verdrahtungsmuster samt Gegenbeweis.

**ntfy** (docs.ntfy.sh/publish, geprüft): JSON per POST an die Wurzel-URL mit `topic` im Rumpf, das Topic steht damit in keiner URL. „The topic is essentially a password“, höchstens 64 Zeichen aus `[-_A-Za-z0-9]`. Grenzen: 250 Nachrichten am Tag, 60 Anfragen auf einmal. `click` öffnet eine URL.

**Topic: ja, ein Secret, mit einer benannten Ausnahme.** Wer es kennt, liest mit und kann selbst Nachrichten schicken.
- 128 Bit Zufall, ohne Namen und ohne „budgetbuddy“. Verschlüsselt gespeichert, nie im Log, nie in `AppSettingsView` oder der Nutzerliste. „Neu erzeugen“ vorhanden.
- Ein eigener Endpoint gibt nur das Topic des Nutzers aus dem Header heraus. Ohne Login kann ein Gerät im Tailnet einen anderen Nutzer angeben. Vertretbar, weil dasselbe Gerät alle Buchungen liest.

**Link:** Basis-URL aus `BB_PUBLIC_URL` in `compose.yaml`, der Hintergrunddienst hat keine Anfrage. Ziel ist die Übersicht mit „Fragen an dich“, ohne Buchungs- oder Nutzer-Id. ntfy.sh sieht den Hostnamen; er steht schon im öffentlichen Repo (`compose.yaml`, `homepage.href`).
**Schalter:** Ohne `BB_PUBLIC_URL` sendet BB nichts, die Einstellungen sagen „auf diesem Server nicht eingerichtet“. Sonst schriebe ein lokaler Server mit einer Kopie der Produktionsdaten Lena echte Nachrichten.

**Text:** „Roman hat dir 3 Fragen gestellt“, Einzahl „Roman hat dir eine Frage gestellt“, bei mehreren Fragenden „Roman und Kim haben dir 3 Fragen gestellt“. Mehr steht nie in der Nachricht.

## Acceptance criteria
- [ ] GIVEN drei Fragen um 10:00, 10:02, 10:04 THEN eine Nachricht um 10:09 mit 3. GIVEN alle 4 Minuten eine neue Frage ab 10:00 THEN Nachricht um 10:30.
- [ ] GIVEN zwei Fragen und eine wird vorher erledigt THEN zählt die Nachricht 1; sind alle erledigt oder zurückgenommen, geht keine raus.
- [ ] GIVEN Neustart vor dem Senden THEN geht die Nachricht danach raus; GIVEN Neustart nach dem Eintragen THEN keine zweite.
- [ ] GIVEN ntfy antwortet mit 500 oder gar nicht THEN neuer Versuch nach den Pausen, danach eine Nachricht mit aktueller Zahl, kein Fehler beim Fragen selbst.
- [ ] GIVEN übernommene Lena-Flags oder Fragen vor dem Einschalten THEN keine Nachricht. GIVEN gemeldet, erledigt, Rückgängig THEN keine zweite.
- [ ] Der gesendete Rumpf enthält nur Topic, den Satz und die Basis-URL. Ein Test mit einer Buchung samt Payee, Memo, Betrag und Kategorie findet nichts davon.
- [ ] Topic verschlüsselt in der Datenbank, nicht in Log, `AppSettingsView` oder Nutzerliste; der Endpoint gibt nur das eigene Topic heraus.
- [ ] Ohne `BB_PUBLIC_URL` sendet BB nichts. Kein Test ruft ntfy.sh auf, beide Wächter sind erweitert.
- [ ] `npm run skizze:vergleich -- ledger-g47hp` endet mit Exit 0, Abweichungen nur die genannten.
- [ ] Eine Testnachricht kommt auf Romans Handy an, ein Tipp öffnet BB. [human-eye, nach dem Deploy]
- [ ] Ein ADR (global) hält Kanal, Entprellung, Inhalt und den Umgang mit dem Topic fest; ADR 0071 Punkt 9 bekommt einen Nachtrag.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
Entscheidungen Roman, 2026-12-22: Nutzer ohne Login, Rechte und Passwort. Nur zuweisen, ohne Fragetext und Antwort. Nachricht 5 Minuten nach der letzten Frage, nur Name und Zahl. Skizzen vor dem Bau.

Skizze von Roman freigegeben am 2026-12-22. Skizze: `design/skizzen/ledger-g47hp/` (`einstellungen`). Die Ausnahme von „Secrets gehen nie an den Client“ für das eigene Topic ist freigegeben und steht in `CLAUDE.md`. Der Web-Push-Kanal `infrastructure-jsys4` ist dafür nicht nötig.

Dateien: neu `Server/Notifications.fs` und `Server/NtfyWorker.fs`, `Server/{Program,ServerConfig,Api,Users}.fs`, `Shared/Api.fs`, `Client/Components/Settings/*`, `compose.yaml`, `.env.example`, `NetworkCallGuardTests.fs`, `StructureGuardTests.fs`.
