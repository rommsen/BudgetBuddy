---
id: ledger-s2f8v
title: "Übertragszeilen in einem Split bekommen je eine Gegenbuchung in BB und werden bei einer Änderung des Splits nachgezogen"
status: backlog
type: feature
context: ledger
created: 2026-12-06
completed:
depends_on: [ledger-g6x1m]
blocks: []
tags: [etappe-4, ohne-ynab, uebertrag, gegenbuchung, split, server]
related_adrs: ["0112", "0016"]
related_research: []
prior_art: []
---

## Why
Etappe 4 Punkt 4 (ADR 0112 Punkt 6, Roman 2026-12-06: jetzt mitbauen). Geht ein Teil einer aufgeteilten Buchung auf
ein anderes Konto, legt heute YNAB je Übertragszeile eine Gegenbuchung an. Ohne YNAB fehlen sie.

## What
- Jede Übertragszeile eines Splits bekommt beim Speichern eine Gegenbuchung im Zielkonto, nach dem Muster aus
  ledger-g6x1m (Betrag der Zeile mit umgekehrtem Vorzeichen, Datum der Buchung, Verweis auf Buchung und Zeile).
- Ändert sich der Split (Zeile dazu, Zeile weg, Betrag oder Ziel einer Zeile, Split aufgelöst), folgen die
  Gegenbuchungen. Löschen und Wiederherstellen der Buchung wie beim einfachen Übertrag.
- Mit YNAB-Ziel verknüpft der Spiegel YNABs Gegenbuchungen je Zeile, statt neue anzulegen.

## Acceptance criteria
- [ ] GIVEN ein Split mit zwei Übertragszeilen auf zwei Konten und einer Kategoriezeile, THEN steht in jedem Zielkonto
      genau eine Gegenbuchung mit dem Gegenbetrag der Zeile; die Salden stimmen (mit und ohne YNAB-Ziel).
- [ ] GIVEN der Split wird geändert (Betrag einer Übertragszeile, Ziel gewechselt, Zeile entfernt, Split aufgelöst),
      THEN folgen die Gegenbuchungen; es bleibt keine verwaiste.
- [ ] GIVEN ein YNAB-Ziel und ein Spiegel-Lauf mit YNABs Gegenbuchungen, THEN gibt es je Zeile genau eine Buchung im
      Zielkonto.
- [ ] GIVEN ein vor dieser Task gespeicherter Split mit Übertragszeile, THEN verhält er sich unverändert.
- [ ] README ledger ist nachgezogen.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Angelegt am 2026-12-06, braucht Verfeinern nach ledger-g6x1m (Ereignis und Verknüpfung stehen erst dann fest).
- Heute: Split-Zeilen verknüpft der Spiegel über einen Nachlauf (`CommandHandlers.fs` um 543), Push über
  `pushSplitState` (3463).
- Wie oft Roman den Fall nutzt, ist nicht bekannt; ein Blick in die echten Daten beim Verfeinern klärt, welche
  Änderungen am Split wirklich vorkommen.
- 2026-12-07: ledger-g6x1m ist in vier Tasks geschnitten (ledger-q5p0v Probelauf, ledger-g6x1m Kern mit YNAB-Ziel,
  ledger-r8b3k Wiederherstellen, ledger-n2c7d ohne YNAB-Ziel). Roman hat entschieden, dass ein Übertrag ein Paar
  gleichrangiger Buchungen ist (Modell: `.agentheim/knowledge/research/ledger-gegenbuchung-in-bb-taktisches-modell-2026-12-07.md`).
  Beim Verfeinern prüfen, ob diese Task auch an ledger-n2c7d hängt (Übertragszeile ohne Ziel).
