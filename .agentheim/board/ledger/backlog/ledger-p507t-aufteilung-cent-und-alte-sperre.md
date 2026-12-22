---
id: ledger-p507t
title: "Aufteilung: 1 Cent Abweichung lässt sich speichern, alte Aufteilungen mit YNAB-Kennung sind gesperrt"
status: backlog
type: bug
context: ledger
created: 2026-12-22
completed:
depends_on: [ledger-t7ghn]
blocks: []
tags: [kassenbuch, split, bestandsreview]
related_adrs: [0006, 0058, 0119]
related_research: []
prior_art: [ledger-kxme4, ledger-h5d2n, ledger-pafkp]
---

## Why
Gruppe G2 aus dem Bestandsreview ledger vom 2026-12-22 (Bericht: `.agentheim/knowledge/reviews/2026-12-22-ledger.md`), Teil „Aufteilung“, abgetrennt von ledger-h5d5q („Neue Buchung“). Fehlt beim Aufteilen ein Cent, stimmen Kontostand und Kategorien nicht mehr überein.

## What
### 1. Die Summe muss genau stimmen
`mkSplits` (`src/Shared/Domain.fs:173`) und die einzelne Zeile in `classifySplitLines` (`src/Server/Ledger/CommandHandlers.fs:1582`) lassen 1 Cent Abweichung zu. ADR 0006 (Split-Zeilen) verlangt Gleichheit. Künftig gilt beim Speichern genau 0, im Editor und auf dem Server.

Das Anwenden gespeicherter Ereignisse (`src/Server/Ledger/Domain.fs:558`) prüft heute mit derselben Funktion und wirft bei einem Verstoß. Dort bleibt die Toleranz von 1 Cent, sonst ließe sich eine alte Buchung nicht mehr laden.

### 2. Sperre für fremde import_id fällt weg
Entscheidung Roman, 2026-12-22, Nachtrag in ADR 0058 (Split-Schreibweg nach YNAB): Der Grund war YNABs Verhalten beim Neuanlegen. Es entfallen `foreignImportIdChangeReason`, `hasForeignImportId`, ihre Prüfung in `setEntrySplits` (1875) und im Lesepfad `splitLocksOf` (1663) und `SplitEditor.undoAvailable`. „Rückgängig“ gibt es danach nach jeder Aufteilung. Bleiben `CannotSplitReason` und `CannotChangeReason` dann immer gleich, wird daraus ein Feld.

## Acceptance criteria
- [ ] Regressionstest, vor dem Fix rot: −100,00 mit Zeilen −60,00 und −39,99 lehnt der Server ab, im Editor ist „Speichern“ gesperrt und der Rest von 0,01 steht da. −60,00 und −40,00 geht.
- [ ] Dasselbe für eine einzelne Zeile mit 1 Cent Abweichung und für „Betrag und Aufteilung zusammen speichern“.
- [ ] Ein gespeichertes Ereignis mit 1 Cent Abweichung lässt sich weiter laden und anwenden. Test.
- [ ] Eine Aufteilung mit `import_id` „YNAB:…“ lässt sich ändern und aufheben. Regressionstest, vor dem Fix rot. Nach dem Aufteilen einer solchen Buchung gibt es „Rückgängig“.
- [ ] Die übrigen Sperren (abgeglichen, gelöscht, wartendes Duplikat, Übertrag) gelten unverändert. Tests bleiben grün.
- [ ] `isBbOwnImportId` ist gelöscht, falls es danach keinen Aufrufer in der Produktion mehr hat.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`; die ledger-README beschreibt den neuen Stand (`npm run check:readme-delta`).

## Notes
Verfeinert am 2026-12-22. Zeilennummern gelten für Stand 457cb440.
Ob es gespeicherte Aufteilungen mit 1 Cent Abweichung gibt, ist nicht geprüft. Die Task ändert solche Buchungen nicht. Der Fixture-Feldname der Sperren steht in `scripts/`, bei einer Änderung mitziehen.
