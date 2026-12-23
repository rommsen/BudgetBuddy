---
id: ledger-g47hp
title: "Nachricht über ntfy bei neuen Fragen"
status: done
type: feature
context: ledger
created: 2026-10-24
completed:
depends_on: [ledger-p2hd0]
blocks: []
tags: [backend, frontend, multi-user, ntfy, benachrichtigung, secrets]
related_adrs: [0056, 0071, 0123]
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

## Outcome

Wer in den Einstellungen Nachrichten einschaltet, bekommt über ntfy einen Satz, wenn ihn jemand gefragt hat: „Roman hat dir 3 Fragen gestellt“. Der Tipp öffnet BB.

- **Regel und Versand:** `src/Server/Notifications.fs` (Fälligkeit, Satz, Thema, `sendWith` mit eingespeistem `HttpClient`, Tabellen `user_notifications` und `question_notifications`, Einstellungen), `src/Server/NtfyWorker.fs` (Takt 1 Minute, registriert nur in `Program.fs`). Die offenen Fragen liest `Ledger.Persistence.loadOpenQuestionsOn` mit derselben Bedingung wie der Zähler.
- **Vertrag:** `NotificationsApi` in `src/Shared/Api.fs`, je Anfrage mit dem Nutzer aus `X-BB-User`. Ohne bekannten Nutzer antwortet dort auch das Lesen mit `Error`.
- **Client:** `src/Client/Components/Settings/{Notifications,NotificationsView}.fs`, Karte „Nachrichten an <Name>“ unter „Nutzer“.
- **Betrieb:** `BB_PUBLIC_URL` in `compose.yaml` und `.env.example`, eine Zeile im Startlog.

### Belege

- Gate: `VERIFY: PASS` (dotnet 7164, node 556), Protokoll `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-g47hp.gate.log`. Danach ist keine Datei im Worktree geändert.
- `npm run skizze:vergleich -- ledger-g47hp`: Exit 0, keine Unterschiede bei neun Breiten (`/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-g47hp.vergleich.log`). `vergleich.mjs` misst unter `settings-notify` und nimmt den beiden `Button.view` die Klassen `disabled:` und `aria-disabled:`, die der Baustein immer trägt und die Skizze nicht zeigt, wie bei infrastructure-hndrc. Die Karte selbst und ihr Titel tragen in der Skizze keine Kennung und zählen dort nicht mit.
- Kein Aufruf an ntfy.sh, weder in Tests noch von Hand. `NetworkCallGuardTests.fs` kennt beide Module und den Host, `StructureGuardTests.fs` prüft Registrierung und Live-Ports, je mit Gegenbeweis. `Main.fs` und `test.runsettings` leeren `BB_PUBLIC_URL` im Testlauf.
- `src/Tests/NotificationTests.fs`: Verläufe mit eigener Uhr (10:09, 10:30, Neustart, Pausen, 4xx), der Rumpf mit genau drei Feldern, eine echte Buchung mit Payee, Memo, Betrag und Kategorie bis zum Rumpf, das Thema nur zum eigenen Header über `Api.webApp`.
- Layout-Zustände `einstellungen` und `einstellungen-fehler` bei 412 und 1440 px einzeln ohne Verletzung gemessen. Die Sweeps liefen nicht.
- Screenshots (412 und 1440 px, erfundene Daten): `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-g47hp-shots/` (`an`, `aus`, `nicht-eingerichtet`, `abgelehnt`, `neues-thema`, `test-ohne-antwort`).
- Die Wächter standen vor dem Dienst. Die übrigen Tests entstanden zusammen mit dem Code, nicht davor. Eine Gegenprobe mit Mutanten gab es nicht.

### Offen: Testnachricht auf Romans Handy (nach dem Deploy)

1. App ntfy installieren und Benachrichtigungen erlauben.
2. BB am Handy öffnen, Einstellungen, Karte „Nachrichten an Roman“, Schalter ein.
3. „In ntfy abonnieren“ tippen. Öffnet sich die App nicht: „Kopieren“ und das Thema in ntfy von Hand abonnieren (Server ntfy.sh).
4. „Testnachricht senden“. Es kommt „Testnachricht von BudgetBuddy“, ein Tipp darauf öffnet BB (Tailscale an).
5. Von Lenas Gerät (oder mit der Wahl „Lena“) Roman zu einer Buchung fragen. Nach 5 bis 6 Minuten kommt „Lena hat dir eine Frage gestellt“.

Der Link `ntfy://` ist nur im Browser geprüft (BB ruft ihn auf), nicht mit der App. Ob ihn die App auf Lenas Handy annimmt, ist nicht belegt, „Kopieren“ ist der zweite Weg.

### Entscheidungen, die Skizze und Task offenließen

1. **Thema ohne Vorsatz, 22 Zeichen.** Die Skizze zeigt `bb-beispiel-…`, die Task verlangt „ohne Namen“. 22 Zeichen aus 57 ergeben 128 Bit und passen bei 412 px ganz in die Zeile.
2. **Ausgeschaltet** steht nur der Schalter da, ohne Thema und Knöpfe. Der Server gibt das Thema dann auch nicht heraus.
3. **Nicht eingerichtet:** Schalter gesperrt, darunter „Auf diesem Server nicht eingerichtet.“
4. **Rückmeldung am Ort** (Regel R3): „✓ Gespeichert“ unter dem Schalter, „✓ Kopiert“ und „✓ Neues Thema, bitte in ntfy neu abonnieren“ unter dem Thema, „✓ Testnachricht gesendet“ unter den Knöpfen. Kein Toast.
5. **Fehlerzeile** unter den Knöpfen: rot bei einer Ablehnung durch ntfy, gelb „Keine Antwort. Ob die Testnachricht ankommt, ist offen.“, wenn die Antwort fehlt.
6. **„Neues Thema erzeugen“ fragt nicht nach.** Ein Versehen kostet ein neues Abo, keine Daten. Der Satz danach sagt, was zu tun ist.
7. **„In ntfy abonnieren“** öffnet die App über `ntfy://` statt einer Seite auf ntfy.sh, damit das Thema in keinem Browserverlauf und keiner Webadresse steht. Am PC ohne App passiert nichts.
8. **Text der Testnachricht:** „Testnachricht von BudgetBuddy“. Damit sieht ntfy.sh einmal den Namen der App.
9. **Eine gescheiterte Testnachricht hebt die Ruhe nach einer Ablehnung nicht auf**, nur eine angenommene. Ein Neustart des Servers versucht es ebenfalls neu, weil Störungen nur im Speicher stehen.
10. **Karte mit `Card.standard`** wie „Nutzer“ darüber. In der Skizze fehlen ihr die Hover-Klassen.
11. **Scheitert das Lesen**, steht der Fehler mit „Erneut versuchen“ statt des letzten Stands da: Ein ersetztes Thema sähe sonst gültig aus.

Über die Task hinaus: Lässt sich eine gesendete Frage nicht eintragen (Datenbank gestört), merkt sich der laufende Server sie. Sonst ginge jede Minute dieselbe Nachricht raus.

### Für den Conductor

- **ADR-Nummer:** 0123 ist vorläufig. Bei einer Umnummerierung auch die Verweise „ADR 0123“ in Code, Tests, `compose.yaml`, `.env.example` und den README-Deltas ändern (`grep -rn "ADR 0123"`).
- **Berührung mit ledger-g6jy5:** Eine der Handänderungen an der ledger-README steht im Absatz „Die Rückfrage“, eine im Bullet **Rückfrage**. Beide Sätze nennen auch ledger-g6jy5. Nach dessen Integration die Paare neu prüfen.
- `UserStore.onDatabase` und `inTransaction` sind nicht mehr privat, `Notifications.fs` nutzt sie mit.

### README-Deltas

Beide Prüfungen enden mit Exit 0, „Ganz nachlesen“ ohne Einträge.

- ledger: Block `README_DELTA` mit `--hand /Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-g47hp.hand-ledger.md`
- infrastructure: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-g47hp.delta-infrastructure.iter-1.json` mit `--hand /Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-g47hp.hand-infrastructure.md`
- design-system: kein Delta, die Karte nutzt vorhandene Bausteine und freies Markup laut Skizze.

Die Handänderungen stehen nur in den Dateien, weil `--hand` alle Paare auf eine README anwendet.

### Nachtrag ADR 0071

## Nachtrag 2026-12-23 (ledger-g47hp)

Punkt 9 (Web-Push-Kanal in `infrastructure`) gilt nicht mehr. Nachrichten gehen über ntfy (ADR 0123): kein VAPID, keine Abos in SQLite, kein Handler im Service Worker. Es bleibt dabei, dass der Text fest ist und keine Beträge oder Bankdaten nennt. Den Verlust der Bankverbindung meldet BB weiterhin nicht, das ist banking-import-r9tfx; diese Task baut dann auf dem Kanal aus ADR 0123 auf. infrastructure-jsys4 ist damit abgelöst.

### Nach dem Review-Lauf (2026-12-23)

- `npm run skizze:vergleich -- ledger-g47hp` meldet jetzt je Breite drei Unterschiede: „Kopiert“ steht direkt unter dem Thema auf einem festen Platz (`role="status"`), den die Skizze nicht zeigt. Die Karte ist dadurch 22 px höher, dafür springen die Knöpfe nicht.
- „Neues Thema erzeugt“ steht in Grün, darunter in Gelb „In ntfy neu abonnieren, sonst kommt nichts an.“
- Der Takt prüft direkt vor dem Senden, ob Empfänger und Thema noch gelten.
