---
id: banking-import-r9tfx
title: "Verlust der Bankverbindung per Web-Push melden"
status: done
type: feature
context: banking-import
created: 2026-11-01
completed:
depends_on: [banking-import-bftq0, ledger-fkbqw, design-system-cz7w7]
blocks: []
tags: [comdirect, benachrichtigung, web-push]
related_adrs: [0071, 0124]
related_research: []
prior_art: []
---

## Why
Verliert BB die Verbindung zur Comdirect, steht das heute nur im Server-Log (`ReportLoss` in `livePorts`, `ComdirectAuthSession.fs`). Roman merkt es erst, wenn er die App öffnet.

## What
**Vormerken.** `ReportLoss` schreibt den Verlust weiter ins Log und merkt ihn in der Datenbank vor (eigene Tabelle, Zustand nach ADR 0083, keine Ereignisse): Zeitpunkt, gemeldet am, erledigt am. Der Grund steht nur im Log. So übersteht der Verlust einen Neustart, und BB kann später sagen, wie oft es passiert.
- Offen ist höchstens ein Verlust. Kommt ein weiterer, solange einer offen ist, ändert sich nichts. Das deckt den Fall ab, dass `discardStored` scheitert und jeder Start denselben Verlust meldet.
- Erledigt ist er mit der nächsten gelungenen Verbindung und mit „Bank trennen“.
- Scheitert das Vormerken, läuft die Verbindung weiter, der Fehler steht im Log.

**Senden.** `NotificationWorker` prüft im Minutentakt. Fällig ist ein offener, nicht gemeldeter Verlust 5 Minuten nach seinem Zeitpunkt (`quietPeriod`): Ist Roman gerade beim Abrufen, verbindet er in dieser Zeit neu und bekommt nichts. Von 22 bis 8 Uhr (Europe/Berlin, Zeit und Zone als Parameter) wartet er. Pausen und abgelehnte Geräte gelten wie bei Fragen (`DeliveryMemory`), das Bank-Gate bleibt frei.

**Wer und wohin.** Nur Geräte von Roman (`romanUserId`) mit eingeschaltetem Schalter. Text: „Bankverbindung verloren. Beim nächsten Abrufen ist eine TAN nötig.“ Der Tipp öffnet die Übersicht.

**Schalter.** In der Karte der Nachrichten unter „Nachricht, wenn mich jemand fragt“ steht „Nachricht, wenn die Bankverbindung verloren geht“ (`Input.switchRow`, je Gerät, am Anfang aus). Er ist nur da, wenn das Gerät Roman gehört. Beide Schalter sind unabhängig, das Abo des Geräts gibt es, solange einer an ist. Bestehende Abos behalten Fragen an und Bank aus (`push_subscriptions` ergänzen, `enabled_since` gilt weiter nur für Fragen).

Zu ändern gegenüber dem gebauten Web-Push (ledger-fkbqw):
- `contentOf` hat ein festes Ziel (`#/fragen`), `PushNotice` bekommt Ziel und Kennung.
- `push-sw.js` gibt jeder Nachricht die Kennung `bb-fragen`. Eine Bankmeldung würde eine ungelesene Frage ersetzen und umgekehrt, sie bekommt `bb-bank`. Fehlt die Kennung im Inhalt, gilt `bb-fragen`.

## Acceptance criteria
- [ ] GIVEN die Verbindung geht verloren (Refresh abgelehnt, 401 oder 403 auch nach dem Refresh, unbrauchbarer gespeicherter Wert) und der Schalter ist an THEN geht je Verlust und Gerät genau eine Nachricht hinaus, auch über einen Neustart hinweg.
- [ ] GIVEN der gespeicherte Wert ließ sich nicht löschen und BB startet dreimal THEN bleibt es bei einer Nachricht.
- [ ] GIVEN Roman verbindet neu oder trennt die Bank, bevor die Nachricht fällig ist THEN entfällt sie.
- [ ] GIVEN Verlust um 23:10 Uhr THEN Nachricht um 8:00 Uhr. Verlust um 21:58 Uhr: fällig um 22:03 Uhr, also auch 8:00 Uhr. Ein Test liegt auf der Zeitumstellung.
- [ ] GIVEN „Bank trennen“, geänderte Zugangsdaten oder eine gescheiterte TAN THEN keine Nachricht.
- [ ] Lenas Geräte bekommen nie eine Bankmeldung, auch wenn der Server für sie einen eingeschalteten Schalter bekäme. Wechselt ein Gerät den Nutzer, ist der Bank-Schalter aus.
- [ ] Jede Kombination der zwei Schalter wirkt nur auf ihre Nachricht. Ein Abo von vor dieser Task meldet weiter Fragen.
- [ ] GIVEN Versand oder Vormerken scheitert oder hängt THEN laufen Verbindung und Abruf weiter, der Fehler steht im Log ohne Adresse und Schlüssel des Geräts.
- [ ] Eine Bankmeldung und eine Frage stehen auf dem Handy nebeneinander (Test `[worker]`: verschiedene Kennungen, Ziel je Nachricht).
- [ ] `ReportLoss` in `livePorts` auf `ignore` macht mindestens einen Test rot.
- [ ] Neue Felder in `NotificationSettings` stehen auch in den Playwright-Fixtures.
- [ ] ADR 0124 bekommt einen Nachtrag: zweite Art von Nachricht, eigener Schalter, Nachtruhe.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`, Sweeps einmal am Endstand.

## Notes
Entschieden (Roman, 2026-12-23, nach Vorschlag): nur an Roman, eigener Schalter, Tipp führt zur Übersicht mit „Abrufen“, nachts erst ab 8 Uhr, entfällt nach neuer Verbindung.

Beim Verfeinern vom Conductor festgelegt (2026-12-23): Nachtruhe ab 22 Uhr, 5 Minuten Wartezeit, Wortlaut von Nachricht und Schalter, Schalter am Anfang aus.

Das Zählen vor dem Bau entfällt: Das Log des Containers beginnt mit jedem Deploy neu (geprüft am 2026-12-23, es reichte 4 Stunden zurück, kein Verlust darin). Die Tabelle zählt ab dem Bau. Kommen die Verluste fast täglich, ist eine Zeile in „Zu tun“ besser als eine Nachricht (für die ING gibt es sie, `TodoIngBlocked`).

Wann der Port einen Verlust meldet, prüft `BankConnectionTests.fs` schon. Nach design-system-cz7w7, weil beide die Einstellungen ändern. Kann gleichzeitig mit budgeting-wnkgj laufen.

## Outcome

Verliert BB die Verbindung zur Comdirect, bekommt Roman auf jedem Gerät mit eingeschaltetem Schalter die Nachricht „Bankverbindung verloren. Beim nächsten Abrufen ist eine TAN nötig.“ Sie kommt 5 Minuten nach dem Verlust, von 22 bis 8 Uhr erst um 8 Uhr. Ein Tipp öffnet die Übersicht.

- **Vormerken:** `src/Server/BankConnectionLoss.fs`, Tabelle `bank_connection_losses`, höchstens ein offener Verlust (eindeutiger Index). `ReportLoss` und der neue Port `ResolveLoss` in `ComdirectAuthSession.fs` stellen nur in eine Warteschlange, das Bank-Gate wartet nie auf die Datenbank.
- **Senden:** `NotificationWorker.reportLossWith`, daneben die Fragen wie bisher (`reportAllWith`; scheitert eine Art, läuft die andere). Fälligkeit und Nachtruhe rein in `Notifications.isLossDue`.
- **Schalter:** `push_subscriptions` mit `questions` und `bank_loss`, Typ `Shared.Api.DeviceNotices`, Karte in `src/Client/Components/Settings/`, Wege in `src/Client/PushDevice.fs`.
- **Service Worker:** `push-sw.js` nimmt die Kennung aus dem Inhalt, ohne sie gilt `bb-fragen`.

### Belege

- Gate: `VERIFY: PASS` (dotnet 7450, node 591), Protokoll `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-r9tfx.gate.log`. Danach ist keine Datei im Worktree geändert.
- **Offen: die Sweeps.** Sie liefen nicht, sie gehören auf den Endstand. Der Zustand `einstellungen` zeigt jetzt beide Schalter.
- Gegenprobe: `ReportLoss = ignore` in `livePorts`, neu gebaut, ganzer Expecto-Lauf: genau ein Test rot, „Struktur-Wächter: Hintergrunddienste nur in Program.fs … die Ports des Servers nutzen den echten Speicher und die echten Schlüssel“. Code danach wiederhergestellt. Tests dürfen `livePorts` nicht anfassen, deshalb ein Strukturwächter; `ReportLoss` und `ResolveLoss` haben dort je einen eingebauten Gegenbeweis. Den Schreiber dahinter prüft ein Test auf der Datenbank der Anwendung.
- Der Weg von der Verbindung bis zum Versand: `src/Tests/BankConnectionLossTests.fs` (26 Tests), eigene Datenbank und eigene Uhr. Darin: fünf Arten von Verlust über zwei Neustarts, drei Starts mit nicht löschbarem Wert, neu verbinden und trennen vor der Fälligkeit, 22:00 und 8:00 genau, beide Zeitumstellungen, hängendes und scheiterndes Vormerken, hängender Versand, Lena mit `bank_loss = 1` in der Datenbank, jede Kombination der Schalter, die Tabelle in alter Form.
- „Geänderte Zugangsdaten“ prüft weiter `BankConnectionTests.fs` (kein Verlust gemeldet).
- Client: `PushDeviceTests.fs`, `SettingsNotificationsTests.fs` (die Aufzählung aller Reihenfolgen läuft jetzt mit beiden Schaltern, Tiefe 9 statt 10), `PwaTests.fs`. Browser: `scripts/nachrichten.test.mjs` mit neuem `[worker]`-Test, Frage und Bankmeldung stehen nebeneinander und jede öffnet ihre Seite.
- Die Tests entstanden nach dem Code, nicht davor. Mutanten außer den genannten Gegenbeweisen habe ich nicht geprüft.
- Kein Abruf bei der Bank, kein Versand an einen echten Push-Dienst.
- Bilder (erfundene Daten): `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-r9tfx-shots/`, je 412 und 1440 px: `roman-beide-an`, `roman-nur-fragen`, `roman-nur-bank`, `roman-aus`, `lena`.

### Entscheidungen, die die Task offenließ

1. **Gemeldet ist ein Verlust, sobald ein Gerät angenommen hat**, wie bei Fragen (ADR 0124 Punkt 8). Alle Geräte bekommen ihn im selben Takt; eines, das gerade pausiert, geht dann leer aus. Die Tabelle hat laut Task nur ein „gemeldet am“ je Verlust.
2. **Auch ein gelungener Refresh erledigt den Verlust**, nicht nur eine TAN. Das betrifft die Wiederaufnahme nach einem Neustart.
3. **Schaltet Roman die Bankmeldung ein, während ein Verlust offen und ungemeldet ist, kommt sie im nächsten Takt** (nachts um 8 Uhr), auch wenn der Verlust älter ist. Er besteht ja noch.
4. **Der Satz über dem Knopf „Testnachricht senden“** richtet sich nach den Schaltern: „… öffnet deine Fragen.“, „… öffnet die Übersicht zum Abrufen.“ oder beides. Die Testnachricht öffnet bei einem Gerät nur mit Bankmeldung die Übersicht.
5. **Erklärsatz unter dem neuen Schalter:** „Gilt nur für dieses Gerät. Verbindest du innerhalb von 5 Minuten neu, kommt keine. Von 22 bis 8 Uhr wartet sie bis zum Morgen.“
6. **Fragen gelten ab dem Einschalten ihres Schalters:** Schaltet ein Gerät nur mit Bankmeldung später Fragen ein, meldet BB die Fragen von vorher nicht.
7. **War nur die Bankmeldung an und geht das Gerät an Lena, ist es dort aus** und das Abo gelöscht.
8. **Der Browser merkt sich die eingeschalteten Nachrichten** (`bb-push`), sonst verlöre ein vom Browser ersetztes Abo den Bank-Schalter. Einträge in der alten Form gelten als „nur Fragen“.

### Hinweise

- **ADR 0124** hat einen Nachtrag bekommen, ADR 0071 einen Verweis darauf.
- **Remoting:** `NotificationSettings` hat `Notices` und `BankLossOffered` statt `Subscribed`, `subscribeDevice` nimmt zusätzlich `DeviceNotices`. Eine noch offene App mit altem Stand zeigt in der Karte bis zum Update (ADR 0057) einen Fehler. Fixtures in `scripts/user-fixture.mjs` und `scripts/layout-states.mjs` sind nachgezogen.
- **Prüfliste (Sichtprüfung):** Einstellungen, Karte „Nachrichten an Roman“, Handy und PC. Die Bankmeldung ist der Titel der Benachrichtigung und mit 66 Zeichen länger als die Sätze zu Fragen; ob Android sie zugeklappt kürzt, zeigt erst das Gerät.

### README-Deltas

- banking-import: Block `README_DELTA`, Exit 0, „Ganz nachlesen“ ohne Einträge.
- infrastructure: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-r9tfx.delta-infrastructure.iter-1.json`, Exit 0, ohne Einträge.
- ledger: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-r9tfx.delta-ledger.iter-1.json`, Exit 0, ohne Einträge.
- design-system: kein Delta, die Karte nutzt `Input.switchRow` unverändert.
- Keine Handänderungen.

Kann-Sammlung: keine Einträge.
