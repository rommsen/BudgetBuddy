---
id: ledger-s2f8v
title: "Übertragszeilen in einem Split bekommen je eine Gegenbuchung in BB und werden bei einer Änderung des Splits nachgezogen"
status: backlog
type: feature
context: ledger
created: 2026-12-06
completed:
depends_on: [ledger-n2c7d, ledger-w4r8t]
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
- Nur ohne YNAB-Ziel (Roman, 2026-12-08). Mit Ziel bleibt der heutige Weg: BB pusht den Split (`pushSplitState`), YNAB
  legt die Gegenbuchung an, der Spiegel holt und verknüpft sie (`linkSplitTransferCounterparts`). Die Ablehnung
  `splitTransferWithoutYnabReason` fällt.
- Romans einziger Fall im Alltag: Einkauf mit Bargeld. Eine Kartenzahlung, eine Zeile mit Kategorie, eine Zeile als
  Übertrag nach Bar.

## Acceptance criteria
- [ ] GIVEN ein Split mit zwei Übertragszeilen auf zwei Konten und einer Kategoriezeile, THEN steht in jedem Zielkonto
      genau eine Gegenbuchung mit dem Gegenbetrag der Zeile; die Salden stimmen (ohne YNAB-Ziel).
- [ ] GIVEN der Split wird geändert (Betrag einer Übertragszeile, Ziel gewechselt, Zeile entfernt, Split aufgelöst),
      THEN folgen die Gegenbuchungen; es bleibt keine verwaiste.
- [ ] GIVEN kein YNAB-Ziel und der Einkauf mit Bargeld (Kartenzahlung im Giro, eine Kategoriezeile, eine Übertragszeile
      nach Bar), THEN steht im Barkonto genau eine Gegenbuchung mit dem Gegenbetrag der Zeile.
- [ ] Mit YNAB-Ziel ändert sich nichts (bestehende Tests nur im Aufbau geändert).
- [ ] GIVEN ein vor dieser Task gespeicherter Split mit Übertragszeile, THEN verhält er sich unverändert.
- [ ] README ledger ist nachgezogen.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- 2026-12-08 (Roman): Der Teil mit YNAB-Ziel ist gestrichen (ADR 0112, Nachtrag 2026-12-08). Der Weg über YNAB und den
  Spiegel funktioniert heute und fällt am Schalter weg. Prüfliste: der erste echte Einkauf mit Bargeld nach dem Schalter.
- Angelegt am 2026-12-06, braucht Verfeinern nach ledger-g6x1m (Ereignis und Verknüpfung stehen erst dann fest).
- Heute: Split-Zeilen verknüpft der Spiegel über einen Nachlauf (`CommandHandlers.fs` um 543), Push über
  `pushSplitState` (3463).
- Wie oft Roman den Fall nutzt, ist nicht bekannt; ein Blick in die echten Daten beim Verfeinern klärt, welche
  Änderungen am Split wirklich vorkommen.
- 2026-12-07: ledger-g6x1m ist in vier Tasks geschnitten (ledger-q5p0v Probelauf, ledger-g6x1m Kern mit YNAB-Ziel,
  ledger-r8b3k Wiederherstellen, ledger-n2c7d ohne YNAB-Ziel). Roman hat entschieden, dass ein Übertrag ein Paar
  gleichrangiger Buchungen ist (Modell: `.agentheim/knowledge/research/ledger-gegenbuchung-in-bb-taktisches-modell-2026-12-07.md`).
  Beim Verfeinern prüfen, ob diese Task auch an ledger-n2c7d hängt (Übertragszeile ohne Ziel).
