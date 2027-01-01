---
id: banking-import-k8j3r
title: "ING: ein Depotabruf ohne Dokument ist ein Fehler, kein leeres Depot"
status: backlog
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
- [ ] Eine Antwort der ING mit `depotFound` `true`, ohne 9xxx und ohne Teile ergibt „Die ING hat keinen Bestand geliefert.“ am Depot. Das Kassenbuch
      bekommt keinen Depotbestand, der letzte bleibt stehen. Regressionstest, rot vor dem Fix.
- [ ] Der Lauf geht danach mit den übrigen Depots und Banken weiter, und die Antwort setzt keine Sperre.
- [ ] Ein Dokument ohne Positionen bleibt ein leeres Depot (Wert 0), bei beiden Banken.
- [ ] Consors verhält sich wie vorher, das Urteil steht nur noch an einer Stelle.
- [ ] README banking-import (und jede andere, die „leeres Depot“ der ING beschreibt) nachgezogen, Nachtrag in ADR 0126 stimmt mit dem Code überein.

## Notes
- Bekannte Folge, von Roman so gewählt: Schickt die ING für ein wirklich leeres Depot kein Dokument, steht bei jedem Abruf dieser Fehler, bis er
  das Depot abwählt. Nie beobachtet.
- Keine sichtbare UI-Änderung, keine Skizze.
