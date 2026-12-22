---
id: ledger-etfe2
title: "Nach einer Änderung zeigt BB alte Stände: Kontostände, Listen und Übersicht laden nicht überall nach"
status: backlog
type: bug
context: ledger
created: 2026-12-22
completed:
depends_on: []
blocks: []
tags: [captured]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Gruppe G1 aus dem Bestandsreview ledger vom 2026-12-22, von Roman zur Task gewählt.

## What
Bericht: `.agentheim/knowledge/reviews/2026-12-22-ledger.md`, Gruppe G1.

Der Server meldet nach einem Befehl nur ein Teilergebnis. Der Client baut Zeile und Folgeabfragen je Befehl von Hand nach und
vergisst dabei Stellen. Die gespeicherten Daten stimmen, falsch ist die Anzeige.

- src/Client/Components/Ledger/State.fs:3505 (auch 3388, 3452, 4688, 4758, 5640, 5685, 5733) | .claude/rules/elmish-state.md, Cross-Feature-Zustand; Kommentar State.fs:2401 | hoch | Nach jedem Befehl, der eine Gegenbuchung anlegt, verschiebt oder wegnimmt, `LoadBalances` schicken, bei Übertrag und Aufteilung dazu `RefreshEntries`.
  Nach „Übertrag auf Konto B“ bleiben der Stand von B, der Bankvergleich und die Monatssummen alt, in „Alle im Budget“ fehlt die Gegenbuchung.
- src/Client/State.fs:1184 | .claude/rules/elmish-state.md, Cross-Feature nur im Root-State | hoch | Auf der Übersicht auch `CapturedDiscarded (_, Ok ())` mit `ReloadRequested` beantworten.
  „Rückgängig“ nach „+ Buchung“ verwirft die Buchung, die Übersicht zeigt sie weiter.
- src/Client/Components/Ledger/State.fs:918 (auch 988, 1001, 1016, 1099, 1197) | review-complexity 4 Zustand, der sich ableiten ließe | mittel | Jeder schreibende Befehl gibt die betroffenen Buchungen als fertige `LedgerEntryView` zurück, ein Handler trägt sie ein und lädt Stände und Historie.
  Ursache des ersten Befunds. Weiterer Schaden: „aus Bestellnummer“ bleibt nach eigener Kategoriewahl auf der Karte stehen (`CategoryFromOrderId`), der Hinweis „Ersetzt die Gegenbuchung …“ ebenso. Rund 160 Zeilen weniger. Kleine Vorstufe: eine Funktion `afterBookingChange` neben `afterEntryChange`.
- src/Client/State.fs:854 | .claude/rules/elmish-state.md, RouteChanged Data-Loading | mittel | Kommt die PWA in den Vordergrund, Kassenbuch, Übersicht und Budget still nachladen, mit Altersgrenze.
  Seit a1f9ebac (ynab-sync-km6rx) laden nur noch die Kategorien. Nach Stunden fehlen Buchungen aus Abruf oder von Bob, die Übersicht hat noch den alten Tag. LedgerPageTests.fs:1333 hält das heutige Verhalten fest.
- src/Client/State.fs:683 (mit 391) | ledger-README „Nachladen im Hintergrund“ | mittel | In `FetchFinished` auch auf dem Tab „Regeln“ `RefreshEntries` und `LoadBalances` schicken, auf der Budget-Seite den Monat still neu lesen.
  Endet der Abruf auf „Regeln“, fehlen die neuen Buchungen zurück auf „Buchungen“.
- src/Client/Components/Ledger/Types.fs:3837 (Auslöser State.fs:1016, 1099, 1197, 4456, 4532) | ledger-README „Available frisch halten“, ADR 0055 Punkt 8 | mittel | Nach Betrag, Aufteilung, Übertrag, Anlegen, Löschen und Wiederherstellen `LoadCategories` schicken.
- src/Client/Components/Ledger/State.fs:2670 (auch 1997) | Kommentar an `monthFlowAfterSelect` (State.fs:257, ledger-rd7gb) | mittel | In `PresetFilter` und `presetWith` `MonthFlow` über `monthFlowAfterSelect` setzen.
  Beim Sprung aus einer anderen Seite stehen unter Konto B kurz die Monatssummen von Konto A.

Zusammenhang: Die Task zu G5 (Reste von YNAB im Kassenbuch) zuerst zu bauen macht den Umbau „fertige Buchungen zurückgeben“ kleiner. Die beiden hohen Befunde lassen sich auch vorher einzeln beheben.

## Acceptance criteria
- [ ] To be defined during refinement.

## Notes
Captured via `quick-capture` on 2026-12-22, raw, unrefined. Needs a `modeling` refine pass before it can be promoted. Die Task ist bewusst groß, kleiner geschnitten wird beim Verfeinern.
