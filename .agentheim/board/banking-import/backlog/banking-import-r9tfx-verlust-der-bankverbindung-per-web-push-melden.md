---
id: banking-import-r9tfx
title: "Verlust der Bankverbindung per Web-Push melden"
status: backlog
type: feature
context: banking-import
created: 2026-11-01
completed:
depends_on: [banking-import-bftq0, ledger-fkbqw]
blocks: []
tags: [comdirect, benachrichtigung, web-push]
related_adrs: [0071, 0124]
related_research: []
prior_art: []
---

## Why
Verliert BB die Verbindung zur Comdirect, steht das heute nur im Server-Log (`ReportLoss` in `livePorts`, `ComdirectAuthSession.fs`). Roman merkt es erst, wenn er die App öffnet.

## What
`ReportLoss` merkt den Verlust vor, `NotificationWorker` sendet ihn im nächsten Takt über Web-Push (ADR 0124). So bleibt das Bank-Gate frei, und die Regeln für Pausen und abgelehnte Geräte gelten mit. Der Text ist fest und ohne Bankdaten, der Grund bleibt im Log.

Zu ändern gegenüber dem gebauten Web-Push (ledger-fkbqw):
- `reportQuestionsWith` kennt nur Fragen, `contentOf` hat ein festes Ziel (`#/fragen`).
- `push-sw.js` gibt jeder Nachricht die Kennung `bb-fragen`. Eine Bankmeldung würde eine ungelesene Frage ersetzen und umgekehrt, sie braucht eine eigene Kennung.

## Acceptance criteria
- [ ] GIVEN die Verbindung geht verloren (Refresh abgelehnt, 401 oder 403 auch nach dem Refresh, unbrauchbarer gespeicherter Wert) THEN geht je Verlust genau eine Nachricht hinaus.
- [ ] GIVEN „Bank trennen“, geänderte Zugangsdaten oder eine gescheiterte TAN THEN keine Nachricht.
- [ ] GIVEN der Versand scheitert oder hängt THEN laufen Verbindung und Abruf weiter, der Fehler steht im Log ohne Adresse und Schlüssel des Geräts.
- [ ] Eine Bankmeldung und eine Frage stehen auf dem Handy nebeneinander.
- [ ] `ReportLoss` in `livePorts` auf `ignore` macht mindestens einen Test rot.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
Fragen an Roman:
1. Wer bekommt die Nachricht: nur Roman (er hat die TAN) oder jeder mit eingeschalteten Nachrichten? Vorschlag: nur Roman.
2. Eigener Schalter neben „Nachricht, wenn mich jemand fragt“? Vorschlag: ja.
3. Wohin führt der Tipp? Vorschlag: Übersicht mit „Abrufen“.
4. Nachts sofort oder erst morgens? Vorschlag: ab 8 Uhr.
5. Entfällt sie, wenn vorher neu verbunden wurde? Vorschlag: ja.

Vor dem Bau zählen, wie oft „Bankverbindung verloren“ im Log der Produktion steht. Bei fast täglichem Verlust ist eine Zeile in „Zu tun“ besser als eine Nachricht (für die ING gibt es sie, `TodoIngBlocked`).
Technisch zu klären: Übersteht ein vorgemerkter Verlust einen Neustart? Scheitert `discardStored`, meldet jeder weitere Versuch denselben Verlust noch einmal.
Wann der Port einen Verlust meldet, prüft `BankConnectionTests.fs` schon.
