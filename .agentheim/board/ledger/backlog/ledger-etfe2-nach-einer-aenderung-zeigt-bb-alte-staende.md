---
id: ledger-etfe2
title: "Nach einer Änderung zeigt BB alte Stände: Kontostände, Listen und Übersicht laden nicht überall nach"
status: backlog
type: bug
context: ledger
created: 2026-12-22
completed:
depends_on: [ledger-t7ghn]
blocks: [ledger-t0na2]
tags: [client, kassenbuch, uebersicht, bestandsreview]
related_adrs: [0055, 0014]
related_research: []
prior_art: [ledger-g6x1m, ledger-s2f8v, ledger-s1weh, ledger-ct3cx, ledger-rd7gb, ynab-sync-km6rx]
---

## Why
Gruppe G1 aus dem Bestandsreview ledger vom 2026-12-22 (Bericht: `.agentheim/knowledge/reviews/2026-12-22-ledger.md`). Die gespeicherten Daten stimmen, die Anzeige nicht: Jede Antwort zählt ihre Folgeabfragen von Hand auf, und an acht Stellen fehlen die Kontostände.

## What
Entscheidung Roman, 2026-12-22: gezielte Reparatur, kein Umbau. Dass der Server die geänderten Buchungen fertig zurückgibt, steht in der Kann-Sammlung ledger.

### 1. Eine Stelle für die Folgen einer Änderung
Eine Funktion neben `afterEntryChange` (`src/Client/Components/Ledger/State.fs:1088`) nennt die Folgen einer gelungenen Änderung, alle Antworten rufen sie:
- Ändern sich Beträge, Konten oder Gegenbuchungen (Übertrag setzen, wechseln und lösen, auch über die Kategorie; Aufteilung; Betrag; Anlegen, Verwerfen, Löschen, Wiederherstellen; Dubletten; Gegenbuchung zurückholen): `LoadBalances`, `RefreshEntries` und `LoadCategories`.
- Ändert sich nur Kategorie oder Memo: die Buchung selbst neu lesen. So verschwinden „aus Bestellnummer“ nach eigener Wahl und „Ersetzt die Gegenbuchung …“, sobald es kein Rückgängig mehr gibt.

Heute fehlen die Kontostände an State.fs:3388, 3452, 3505, 4688, 4758, 5640, 5685, 5733.

### 2. Übersicht nach „Rückgängig“
`src/Client/State.fs:1184`: Auch `CapturedDiscarded (_, Ok ())` lädt die Übersicht neu.

### 3. App kommt in den Vordergrund
`VisibilityChanged` (`src/Client/State.fs:854`) lädt Kassenbuch, Übersicht und Budget still nach, wenn der Stand älter als zwei Minuten ist (gleiche Grenze wie bei den Kategorien). Die Übersicht rechnet mit dem neuen Tag. Seit ynab-sync-km6rx (Client ohne YNAB) laden nur noch die Kategorien.

### 4. Abruf endet auf einer anderen Seite
`FetchFinished` (`src/Client/State.fs:683`): Auf dem Tab „Regeln“ laden Liste und Kontostände wie auf „Buchungen“, auf der Budget-Seite liest BB den Monat still neu.

### 5. Monatssummen beim Kontowechsel
`PresetFilter` (State.fs:2670) und `presetWith` (1997) setzen `MonthFlow` über `monthFlowAfterSelect`.

## Acceptance criteria
- [ ] Regressionstests, vor dem Fix rot: Nach jedem der acht genannten Wege schickt der Client `LoadBalances`. Eine Tabelle zählt alle Antworten auf ändernde Befehle auf, damit eine neue auffällt.
- [ ] „Übertrag auf Konto B“ ohne passende Buchung dort: In „Alle im Budget“ steht danach die Gegenbuchung, der Stand von B stimmt. Test.
- [ ] Betrag ändern und sofort danach umbuchen: Die Karte „Budget nach dem Wechsel“ rechnet mit dem neuen Betrag. Test, vor dem Fix rot.
- [ ] Nach eigener Kategoriewahl auf der Karte des Durchgehens steht „aus Bestellnummer“ nicht mehr da. Regressionstest, vor dem Fix rot.
- [ ] „Rückgängig“ nach „+ Buchung“ auf der Übersicht schickt `ReloadRequested`. Regressionstest, vor dem Fix rot.
- [ ] Vordergrund mit altem Stand: Kassenbuch, Übersicht und Budget laden still nach, mit frischem Stand nicht. Über Mitternacht zeigt die Übersicht den neuen Tag. Die Uhrzeit kommt als Parameter. Die heutigen Tests in `LedgerPageTests.fs` (Liste „PWA-Vordergrund“) sind an die neue Regel angepasst.
- [ ] Stilles Nachladen lässt Auswahl, Scrollstand, offenes Detail, angefangene „Neue Buchung“ und eine laufende oder angefangene Zuweisung im Budget stehen. Tests je Seite.
- [ ] Abruf endet auf „Regeln“: Zurück auf „Buchungen“ stehen die neuen Buchungen da. Abruf endet auf der Budget-Seite: Der Monat liest neu. Je ein Regressionstest, vor dem Fix rot.
- [ ] Sprung aus einer anderen Seite auf Konto B zeigt nie die Monatssummen von Konto A. Regressionstest, vor dem Fix rot.
- [ ] README „Available frisch halten“ sagt, wann die Kategorien laden: beim Betreten des Kassenbuchs immer, im Vordergrund ab zwei Minuten, nach einer Änderung am Geld.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`; die ledger-README beschreibt den neuen Stand (`npm run check:readme-delta`).

## Notes
Verfeinert am 2026-12-22. Zeilennummern gelten für Stand 457cb440.
Kein neues sichtbares Element. Beim Durchgehen mit vielen Karten auf die Zahl der Abfragen je Karte achten: Eine reine Kategorieänderung lädt keine Kontostände.
