---
id: ledger-p507t
title: "Aufteilung: 1 Cent Abweichung lässt sich speichern, alte Aufteilungen mit YNAB-Kennung sind gesperrt"
status: done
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

## Outcome

**Summe genau.** `mkSplits` (`src/Shared/Domain.fs`) und die einzelne Zeile in `classifySplitLines` (`src/Server/Ledger/CommandHandlers.fs`) verlangen Gleichheit. Das gilt im Editor und auf dem Server, auch für „Betrag und Aufteilung zusammen speichern“.

Aufrufer von `mkSplits`:
- `SplitEditor.requestLines` (Client, Speichern): streng.
- `classifySplitLines` (Server, `setEntrySplits` und `setEntrySplitsWithAmount`): streng.
- `requireCategoryXorSplits` in `src/Server/Ledger/Domain.fs` (Anwenden von `EntryCategorizedByRule` und `EntryRecategorized`): nimmt höchstens 1 Cent Abweichung an. Die Toleranz steht nur noch dort.
- An der API-Grenze (`src/Server/Api.fs`) gibt es keine eigene Summenprüfung, sie geht in die beiden Befehle.

Der Import-Weg baut Ereignisse mit Aufteilung nur aus Review-Schritten mit Zeilen; solche Schritte erzeugt heute kein Aufrufer (`RulesEngine` setzt `Splits = None`, `OrderIdMatcher` setzt nur die Kategorie).

**Sperre für fremde import_id entfernt.** Weg sind `foreignImportIdChangeReason`, `hasForeignImportId`, `splitLocksOf`, `withImportIdLock`, `importIdLinksForEntries`, `SplitEditor.undoAvailable`, `SplitEditor.lockReasonFor`, `isBbOwnImportId` und `IngImportIdPrefix` (beide ohne Aufrufer in der Produktion). Der Lesepfad spart damit eine Abfrage je Seite. Aus `SplitLocks` mit zwei Gründen wurde ein Feld `LedgerEntryView.SplitLockReason: string option`, gespeist aus `splitNotChangeableReason`, die auch der Befehl fragt.

**Regressionstests, vor dem Fix rot:**
- `LedgerSplitWriteTests` „1 Cent Abweichung wird beim Speichern abgelehnt, die genaue Summe geht“ (−60,00 und −39,99, −40,01, einzelne Zeile −99,99): „1 Cent zu wenig: abgelehnt mit dem Satz“, tatsächlich `Ok … CategoryChanged`.
- „Betrag und Aufteilung zusammen: 1 Cent Abweichung vom neuen Betrag wird abgelehnt“: „zwei Zeilen. Expected Error, was Ok“.
- „eine Buchung mit import_id aus YNAB lässt sich aufteilen, ändern und aufheben“ (samt Rückgängig nach dem Aufteilen): „Befehl sollte gelingen, war: Eine Split-Buchung mit einer import_id aus YNAB lässt sich nur aufteilen …“.
- `LedgerSplitEditorClientTests` „bei 1 Cent Rest bleibt Speichern gesperrt und der Rest steht da, auch mit neuem Betrag“: „Aufteilung: 1 Cent offen. Actual value was true“.

Dazu „ein gespeichertes Ereignis mit 1 Cent Abweichung lässt sich anwenden, laden und berichtigen“ (vor und nach dem Fix grün, hält die Toleranz beim Laden) und in `LedgerSplitReadTests` „Split-Buchung mit import_id aus YNAB: nicht gesperrt“. Entfallen sind die Tests, die die alte Sperre festhielten, und der Test zu `isBbOwnImportId`. Die Tests der übrigen Sperren (abgeglichen, gelöscht, Übertrag, wartendes Duplikat) sind auf das eine Feld umgestellt und grün.

**Für die Zusammenführung:** Das Feld `SplitLocks` heißt jetzt `SplitLockReason`. Bringt ledger-etfe2 oder ledger-h5d5q eine neue Test-Fixture mit `SplitLocks = None` mit, bricht der Build ohne Textkonflikt; dort umbenennen.

**Grenze:** „Rückgängig“ nach dem Ändern einer alten Aufteilung mit 1 Cent Abweichung schickt die alten Zeilen, und der Server lehnt sie wegen der Summe ab. Der neue, richtige Stand bleibt stehen. Beim Speichern von Betrag und Aufteilung zusammen gibt es wie bisher kein „Rückgängig“ (ADR 0092).

**Gate:** `VERIFY: PASS` (dotnet 6884 grün, node 550 grün), danach keine Datei geändert. Kein Browser-Test lief in einen Timeout. Protokoll: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-p507t.gate.log`.

**README:** Delta für ledger, geprüft mit `check:readme-delta --hand` (Exit 0). Handänderungen:

- ALT: `Reconciled`, Ändern oder Aufheben mit fremder `import_id`, eine Zeile mit Kategorie
  NEU: `Reconciled`, eine Zeile mit Kategorie
- ALT: leere Liste, einzelne Übertrags-Zeile, Summe ungleich Betrag, unbekannte Kategorie, gelöscht
  NEU: leere Liste, einzelne Übertrags-Zeile, Summe ungleich Betrag (auch um 1 Cent, ledger-p507t), unbekannte Kategorie, gelöscht
- ALT: einen Verstoß laut ab.
  NEU: einen Verstoß laut ab. Nur eine Summe mit höchstens 1 Cent Abweichung nimmt `apply` an, weil BB bis ledger-p507t solche Aufteilungen speicherte.

„Ganz nachlesen“: SplitSetzen nachgezogen (Handänderung), EntryReplacementSentToYnab passt, EntryImportedFromIng passt, CashExpenseAdded passt, EntryReplacedInYnab passt. READMEs anderer BCs: ynab-sync nennt `mkSplits` ohne Toleranz und passt, banking-import nennt weder die Sperre noch `isBbOwnImportId`.
