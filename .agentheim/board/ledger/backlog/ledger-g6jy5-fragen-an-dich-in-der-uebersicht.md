---
id: ledger-g6jy5
title: "„Fragen an dich“ in der Übersicht, eine nach der anderen"
status: backlog
type: feature
context: ledger
created: 2026-12-22
completed:
depends_on: [ledger-p2hd0]
blocks: []
tags: [frontend, multi-user, uebersicht, durchgehen]
related_adrs: [0086, 0087]
related_research: []
prior_art: [ledger-v6s7c, ledger-s1weh]
---

## Why
Lena soll ihre Fragen ohne Filter finden.

## What
Eintrag „n Fragen an dich“ in „Zu tun“ statt „Rückfragen an Lena offen“ (`Client/Components/Overview/Types.fs:384`). Ein Tipp öffnet die vorhandene Durchgehen-Karte mit eigener Schlange, Hauptknopf „Erledigt“. Kein zweiter Karten-Baustein.

Texte und Aufbau nach der Skizze: Der Eintrag heißt „n Fragen an dich“ und steht zuerst in „Zu tun“. Eigene offene Fragen an andere stehen als „n Fragen an <Name> offen“ am Ende.

## Acceptance criteria
- [ ] GIVEN zwei offene Fragen an mich THEN zeigt die Übersicht „2 Fragen an dich“; der andere Nutzer sieht seine eigene Zahl; bei null fehlt der Eintrag.
- [ ] Ein Tipp öffnet die älteste Frage; „Erledigt“ führt zur nächsten, nach der letzten steht das Ende.
- [ ] Kategorie und Memo lassen sich auf der Karte ändern, die Frage bleibt dabei offen. „Erledigt“ setzt keinen Prüfvermerk.
- [ ] Gelöschte und zurückgehaltene Buchungen stehen nicht in der Schlange.
- [ ] Das normale Durchgehen verhält sich wie vorher.
- [ ] `npm run skizze:vergleich -- ledger-g6jy5` endet mit Exit 0, Abweichungen nur die genannten.
- [ ] Die Karte behält Payee ändern, Vorschläge, Aufteilen, Regel anlegen und Details; neu ist das Feld Memo. Der Wechsel zwischen Feldern schließt die Tastatur bei 412 px nicht.
- [ ] „<Fragender> fragen“ gibt die Frage zurück und zeigt die nächste, „Später“ lässt sie offen. Wischen: rechts „Erledigt“, links „Später“.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
Entscheidungen Roman, 2026-12-22: Nutzer ohne Login, Rechte und Passwort. Nur zuweisen, ohne Fragetext und Antwort. Nachricht 5 Minuten nach der letzten Frage, nur Name und Zahl. Skizzen vor dem Bau.

Skizze von Roman freigegeben am 2026-12-22. Skizzen: `design/skizzen/ledger-g6jy5/` (`uebersicht`, `fragen`).

Dateien: `Shared/Api.fs`, `Server/Api.fs`, `Server/Ledger/{QueryHandlers,Persistence}.fs`, `Client/Components/Overview/*`, `Client/Components/Ledger/{Types,State,View}.fs`, `Client/{State,Types}.fs`, `scripts/durchgehen.test.mjs`.
