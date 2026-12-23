---
id: banking-import-r9tfx
title: "Verlust der Bankverbindung per Web-Push melden"
status: backlog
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
