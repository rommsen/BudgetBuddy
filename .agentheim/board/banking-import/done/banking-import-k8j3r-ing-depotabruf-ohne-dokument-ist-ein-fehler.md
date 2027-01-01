---
id: banking-import-k8j3r
title: "ING: ein Depotabruf ohne Dokument ist ein Fehler, kein leeres Depot"
status: done
type: bug
context: banking-import
created: 2027-01-01
completed:
depends_on: []
blocks: []
tags: [ing, depot, abruf, backend]
related_adrs: [0126, 0117, 0102]
related_research: []
prior_art: [banking-import-khyrs, banking-import-rrvwj]
---

## Why
Meldet die ING keinen Fehler, schickt zum Depot aber kein einziges MT535-Dokument, liest BB das als leeres Depot. Käme das irrtümlich, stünde das
Depot auf 0, und die nächste monatliche Bewertung buchte den ganzen Wert ab. Bei Consors ist dieser Fall seit banking-import-khyrs ein Fehler.
Entscheidung Roman (Prüfliste `w31-khyrs-ing-leer`, 2027-01-01): bei der ING auch. Bisher Punkt 10 der Kann-Sammlung banking-import-w5k8r.

## What
`judgeHoldings` (`src/Server/Ing/FintsSidecarClient.fs`) urteilt für beide Banken: `depotFound` `true` ohne Teile ist `HoldingsNotDelivered`. Die
Sonderregel in `judgeConsorsHoldings` entfällt damit, der Satz „Die ING hat keinen Bestand geliefert.“ und das Weiterlaufen des Laufs
(`continuationAfter`) gibt es schon.

## Acceptance criteria
- [x] Eine Antwort der ING mit `depotFound` `true`, ohne 9xxx und ohne Teile ergibt „Die ING hat keinen Bestand geliefert.“ am Depot. Das Kassenbuch
      bekommt keinen Depotbestand, der letzte bleibt stehen. Regressionstest, rot vor dem Fix.
- [x] Der Lauf geht danach mit den übrigen Depots und Banken weiter, und die Antwort setzt keine Sperre.
- [x] Ein Dokument ohne Positionen bleibt ein leeres Depot (Wert 0), bei beiden Banken.
- [x] Consors verhält sich wie vorher, das Urteil steht nur noch an einer Stelle.
- [x] README banking-import (und jede andere, die „leeres Depot“ der ING beschreibt) nachgezogen, Nachtrag in ADR 0126 stimmt mit dem Code überein.

## Notes
- Bekannte Folge, von Roman so gewählt: Schickt die ING für ein wirklich leeres Depot kein Dokument, steht bei jedem Abruf dieser Fehler, bis er
  das Depot abwählt. Nie beobachtet.
- Keine sichtbare UI-Änderung, keine Skizze.

## Outcome

Eine Antwort der ING mit bekanntem Depot, ohne Ablehnung und ohne ein einziges MT535-Dokument ist jetzt ein Fehler: „Depotbestand nicht abgerufen: Die ING hat keinen Bestand geliefert.“ Das Kassenbuch bekommt keinen Depotbestand, der letzte bleibt samt Bankstand stehen, das nächste Depot läuft, es entsteht keine Sperre.

**Code**
- `src/Server/Ing/FintsSidecarClient.fs`: `judgeHoldings` urteilt für beide Banken (`depotFound` `true` ohne Teile ist `HoldingsNotDelivered`). `judgeConsorsHoldings` ist nur noch das Urteil über die TAN davor, die Sonderregel ist weg. `provesLogin`, `sidecarErrorText` und `continuationAfter` kannten den Fall schon, daran ist nichts geändert.
- `src/Server/Ing/Mt535.fs`: nur Kommentar. `readParts` hatte für null Teile keinen eigenen Zweig.
- `fints-sidecar/README.md`, `fints-sidecar/bank.py` (Kommentar) und zwei Testnamen in `fints-sidecar/tests/` nannten eine Antwort ohne Dokument ein leeres Depot, nachgezogen. Verhalten des Sidecars unverändert, seine 121 Tests laufen grün (in einer Kopie mit den Paketen aus `requirements.lock`).

**Tests**
- Rot vor dem Fix: „ING-Abruf: Depotbestand nach den Konten.Schickt die ING zu einem Depot kein Dokument, ist das ein Fehler: der letzte Bestand bleibt stehen, das nächste Depot läuft“ (`src/Tests/IngImportTests.fs`). Ausgabe ohne Fix: „erstes nicht geliefert, zweites abgelegt erwartet: [IngDepotRecorded … Amount = 0M …; IngDepotRecorded … Amount = 1545.96M …]“, 19 tests run, 18 passed, 1 failed. Das war der Bug: Bankstand 0 im Kassenbuch. Mit Fix 19 von 19 grün.
- Neu je Bank „Ein Dokument ohne Position ist ein leeres Depot: kein Papier, Bankstand 0“ (`src/Tests/IngImportTests.fs`, `src/Tests/ConsorsDepotTests.fs`), über den Abruf bis ins Kassenbuch. Beide waren schon vor dem Fix grün, sie halten das gewollte Verhalten fest.
- Gegenprobe: ohne die neue Zeile in `judgeHoldings` werden der neue Test der ING und „Schickt die Bank kein Dokument, geht kein leerer Bestand ins Kassenbuch“ von Consors rot. Das Urteil steht also nur dort.
- Gelöscht: „Ohne Teile ist der Bestand leer“ in `src/Tests/IngMt535Tests.fs`. Aus der Produktion kommt kein Abruf ohne Teile mehr beim Leser an.
- „Weiter mit den übrigen Banken“ hat keinen neuen Test. Das Problem steht als `BankRan` mit Satz im Ergebnis der ING, und dass Comdirect nach einem Problem der ING weiterläuft, prüft `src/Tests/FetchRunTests.fs` („Die ING lehnt ab, Comdirect gelingt: …“). Für alle Lagen von Consors und Comdirect neben einer gescheiterten ING prüft es die Liste „Abruflauf: Zustandsfälle über alle Kombinationen“ (Hinweis des Verifiers).

**Gate:** `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-k8j3r.gate.log`, `VERIFY: PASS` (dotnet 8178 grün, node 493 grün, Browser-Tests außer `[fable]` übersprungen, weil der Diff keine Client-Pfade hat). Danach keine Datei im Worktree geändert.

**README-Delta** banking-import: im Block und als `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-k8j3r.delta-banking-import.iter-1.json`, `check:readme-delta` Exit 0 ohne Ausnahmen, „ganz nachlesen“ ohne Einträge. Ersetzt **Depotbestand im FinTS-Sidecar**, **MT535-Leser**, **Depotabruf**, **Consors-Abruf**. Geprüft und passend: **Depot wählen**, **Verbinden mit Consors**, **Consors-Einstellungen**, in der ledger-README **Depotbestand**, **Bankstand**, **Vermögen** und *DepotbestandBeobachten* (kein Delta für ledger). Client und `src/Shared` beschreiben das leere Depot der ING nirgends.

**ADR 0126:** letzter Punkt im Nachtrag beim Integrieren nachgezogen. ADR 0117 und ADR 0102 sagen zu einem Depotabruf ohne Dokument nichts, dort ist nichts zu ändern. Kein neues ADR.

**Bekannte Folge, in der Task so gewählt:** Schickt die ING für ein wirklich leeres Depot kein Dokument, steht dieser Fehler bei jedem Abruf, bis das Depot abgewählt ist.

## Nach dem Review

- **Halber Bestand galt als ganzer** (älter als diese Task, dieselbe Folge: das Depot stünde zu niedrig): Kündigte die Bank mit 3040 weitere Teile an und schickte
  dann eine Antwort ohne Dokument, gab der Sidecar nur den ersten Teil zurück. Jetzt ist es `bank-dialog-failed` (`fints-sidecar/bank.py`, Test rot vor dem
  Fix). Nie beobachtet: ING und Consors schicken laut Log vom 2027-01-01 je einen Teil ohne 3040.
- Die Antwort ohne Dokument hat eine Vertragsdatei (`fints-sidecar/contract/holdings-ohne-dokument.json`), geprüft vom Sidecar und von BB für beide Banken.
- Der Consors-Test zum Dokument ohne Position läuft ohne Datenbank, den Weg ins Kassenbuch prüft der Test der ING.
