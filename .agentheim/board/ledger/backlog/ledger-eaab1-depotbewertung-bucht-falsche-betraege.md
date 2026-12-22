---
id: ledger-eaab1
title: "Depotbewertung bucht in Randfällen falsche Beträge"
status: backlog
type: bug
context: ledger
created: 2026-12-22
completed:
depends_on: []
blocks: []
tags: [depot, bewertung, bestandsreview]
related_adrs: [0117]
related_research: []
prior_art: [ledger-nwd34, ledger-be7st, ledger-xk67j]
---

## Why
Gruppe G3 aus dem Bestandsreview ledger vom 2026-12-22 (Bericht: `.agentheim/knowledge/reviews/2026-12-22-ledger.md`). Beträge aus der Bewertung landen in „Zu verteilen“, ein Fehler dort verfälscht das Budget.

## What
### 1. Übertrag gesetzt, Papier noch nicht im Bestand
Entscheidung Roman, 2026-12-22, Nachtrag in ADR 0117 (Depots als Wertpapierkonten): BB bucht dann nur den Kurseffekt. Heute prüft `unassignedQuantityChanges` (`src/Server/Ledger/Depot.fs:376`) nur Stücke ohne Übertrag. Beispiel: Basis 10 Stück und 1.000 €, Übertrag +500 €, Bestand weiter 10 Stück zu 1.000 €. BB bucht −500 € nach „Zu verteilen“.

Künftig gilt im Budget-Konto auch der umgekehrte Fall als nicht zugeordnet: Seit der Basis gibt es nur Überträge hinein und keine ISIN hat mehr Stück, oder nur Überträge hinaus und keine hat weniger. Gibt es Überträge in beide Richtungen, bleibt es beim vollen Ausgleich. Eine Bewertung mit Kurseffekt ist nie Basis, deshalb gleicht die nächste volle Bewertung alles aus.

Kein neuer Hinweis am Konto: `unassignedTradeGap` und die Depot-Ansicht melden weiter nur Stücke ohne Übertrag. Bis der Bestand nachkommt, zeigt der Bankvergleich die Lücke.

### 2. Alte Bewertung wiederherstellen
`restoreDeletedEntry` (`src/Server/Ledger/CommandHandlers.fs:2147`) lehnt ab, wenn das Konto inzwischen eine neuere, nicht gelöschte Bewertung hat: „Das Konto ist seitdem neu bewertet, die alte Bewertung lässt sich nicht zurückholen.“ Sonst zählten beide.

### 3. Kleines
- `src/Client/Components/Ledger/View.fs:3745` und 3753: Bei weniger Stück „Setze den Verkauf als Übertrag von diesem Konto.“
- `recordDepotSecurities` (CommandHandlers.fs:2667) entfällt, seine Tests gehen auf `recordDepotHoldings`.

## Acceptance criteria
- [ ] Regressionstest, vor dem Fix rot: das Beispiel oben ergibt `PriceEffectOnly` mit 0 € und damit keine Buchung. Mit Kurswechsel auf 101 € je Stück ergibt es +10 €.
- [ ] Folgemonat zum selben Fall: Der Bestand zeigt 15 Stück, BB gleicht voll aus, „Zu verteilen“ bekommt in Summe nur Kursgewinn oder Spread. Test.
- [ ] Spiegelfall Verkauf: Übertrag hinaus gesetzt, Stücke noch im Bestand, nur Kurseffekt. Test.
- [ ] Überträge in beide Richtungen bei gleicher Stückzahl: voller Ausgleich wie heute. Test.
- [ ] Der Befund der Depot-Ansicht ändert sich durch einen Übertrag ohne Stücke nicht. Test.
- [ ] Komplettverkauf: mit Übertrag hinaus (Basis 1.000, Übertrag −1.100, keine Position) entsteht +100 € `Full`, ohne Übertrag entsteht keine Buchung. Zwei Tests.
- [ ] Ein nach der Basis verschobener (`TransferCounterpartMovedInBb`) und ein nach der Basis verbundener Übertrag (`TransferCounterpartLinkedInBb`) zählen als nach der Basis gesetzt. Zwei Tests in `accountHistoryTests`.
- [ ] Wiederherstellen einer Bewertung bei neuerer Bewertung lehnt ohne Ereignis ab, ohne neuere geht es wie heute. Regressionstest, vor dem Fix rot.
- [ ] Außerhalb des Budgets bleibt die Bewertung unverändert. Tests bleiben grün.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`; die ledger-README beschreibt den neuen Stand (`npm run check:readme-delta`).

## Notes
Verfeinert am 2026-12-22. Zeilennummern gelten für Stand 457cb440.
Bekannte Grenze: Kommen von zwei Käufen erst die Stücke des einen an, erkennt BB das nicht und gleicht voll aus. Ob die ING Käufe später im Bestand zeigt als auf dem Konto, ist nicht belegt, `Wealth.fs` rechnet aber schon damit.
