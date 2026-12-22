---
id: ledger-eaab1
title: "Depotbewertung bucht in Randfällen falsche Beträge"
status: done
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

## Outcome

- **Übertrag ohne Stücke:** `Ledger.Depot.unassignedTrade` (Bewertung) gilt jetzt auch, wenn seit der Basis nur Überträge hinein da sind und keine ISIN mehr Stück hat, oder nur hinaus und keine weniger. Dann bucht `valueAccount` nur den Kurseffekt. `unassignedQuantityChanges` und `unassignedTradeGap` (Depot-Ansicht) rechnen wie zuvor.
- **Wiederherstellen:** `restoreDeletedEntry` lehnt eine Bewertung mit `valuationRestoreSupersededText` ab, wenn im Log nach ihrem Löschen eine heute nicht gelöschte Bewertung des Kontos steht.
- **Texte:** Verkauf ohne Übertrag heißt „Setze den Verkauf als Übertrag von diesem Konto“ (`unassignedTradeText`).
- **Gestrichen:** `recordDepotSecurities` und das danach ungenutzte `Ledger.Persistence.insertNewSecurityAssignments`. Die Tests gehen über `recordDepotHoldings`.

**Selbst entschieden:** „Inzwischen neuere Bewertung“ heißt seit dem Löschen entstanden. Eine spätere Bewertung von vor dem Löschen hat mit der alten gerechnet; würde sie sperren, ließe sich das Löschen einer älteren Bewertung nie zurücknehmen, und der Stand bliebe falsch. Beide Fälle haben einen Test.

**Tests:** 11 neue (`LedgerValuationTests` 10, `LedgerDepotViewTests` 1), dazu zwei geänderte Erwartungen in `LedgerDepotViewClientTests`. Rot vor dem Fix: Übertrag hinein ohne Stücke (Buchung statt `ZeroAmount`), Folgemonat (erwartet 20 `Full`, war 10 `PriceEffectOnly`), Übertrag hinaus (erwartet 10 `PriceEffectOnly`, war 510 `Full`), Wiederherstellen bei neuerer Bewertung (nicht abgelehnt), beide Verkaufstexte. Die übrigen neuen Tests halten bestehendes Verhalten fest und waren schon vorher grün.

**Gate:** `./verify.sh` endet mit `VERIFY: PASS` (dotnet 6911 grün, node 550 grün), Protokoll `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-eaab1.gate.log`, danach keine Datei geändert. Es war der zweite volle Lauf: Der erste war rot wegen der description in `.claude/agents/review-complexity.md`, auf `main` behoben mit afc62de1.

**README:** `check:readme-delta` mit `--hand` Exit 0, „Ganz nachlesen: keine Einträge“. Kein anderer BC betroffen.

Kann: Der Kopf des Wertpapierkontos zeigt bei einem Übertrag ohne Stücke weiter „Mit der nächsten Bewertung nach „Zu verteilen““ mit Kurswert minus Stand (im Beispiel −500 €), gebucht wird aber nur der Kurseffekt (`depotGapDisplay`). Vor dieser Task stimmte die Zeile.
Kann: Ein Übertrag, zu dem nie Stücke kommen (etwa eine Ausschüttung, die vom Depot-Konto abgeht), hält das Konto beim Kurseffekt, bis sich die Stückzahl passend ändert. Folge der Entscheidung in ADR 0117 (Depots als Wertpapierkonten), Nachtrag 2026-12-22.
Kann: Werden zwei Bewertungen gelöscht, deren zweite ohne die erste gerechnet hat, lassen sich danach beide wiederherstellen und zählen doppelt.

Handänderungen ledger:
- ALT: - **Bewertung** (ledger-nwd34, ADR 0117 Punkt 5 mit den Nachträgen 2026-12-20 und 2026-12-21)
  NEU: - **Bewertung** (ledger-nwd34, ADR 0117 Punkt 5 mit den Nachträgen 2026-12-20, 2026-12-21 und 2026-12-22)
- ALT: solange kein **Kauf oder Verkauf nicht zugeordnet** ist, sonst nur der Kurseffekt (Ausgleich `PriceEffectOnly`)
  NEU: solange kein **Kauf oder Verkauf nicht zugeordnet** ist und kein Übertrag ohne Stücke im Bestand steht (ledger-eaab1), sonst nur der Kurseffekt (Ausgleich `PriceEffectOnly`)
- ALT: Eine gelöschte Bewertung zählt weder für den Takt noch als Basis, die nächste gleicht aus.
  NEU: Eine gelöschte Bewertung zählt weder für den Takt noch als Basis, die nächste gleicht aus. Hat das Konto seit dem Löschen eine neue, nicht gelöschte Bewertung, lehnt „Rückgängig“ (`restoreDeletedEntry`) mit „Das Konto ist seitdem neu bewertet, die alte Bewertung lässt sich nicht zurückholen.“ ab (`valuationRestoreSupersededText`, ledger-eaab1); eine spätere Bewertung von vor dem Löschen hindert es nicht.
- ALT: ohne Kandidat endet der Satz mit „Setze den Kauf als Übertrag auf dieses Konto.“.
  NEU: ohne Kandidat endet der Satz mit „Setze den Kauf als Übertrag auf dieses Konto.“, bei einem Verkauf mit „Setze den Verkauf als Übertrag von diesem Konto.“ (ledger-eaab1).
- ALT: im Budget „Mit der nächsten Bewertung nach „Zu verteilen““, außerhalb
  NEU: im Budget „Mit der nächsten Bewertung nach „Zu verteilen““ mit Kurswert minus Stand, auch bei einem Übertrag ohne Stücke im Bestand, bei dem die Bewertung nur den Kurseffekt bucht (ledger-eaab1), außerhalb
- ALT: - *PapiereAusDemAbrufZuordnen* (ledger-zjh7n): `Ledger.CommandHandlers.recordDepotSecurities` legt für jedes unbekannte Papier eine Zuordnung ins Auffangkonto mit der Marke „neu“ an und liefert die neuen Zuordnungen; ein unbekanntes Depot meldet „Das Depot ist nicht bekannt.“. Aufrufer ist „Depotbestand beobachten“ (`recordDepotHoldings`, banking-import-rrvwj), das dieselbe Zuordnung unter seiner Schreib-Sperre ausführt; einzeln rufen `recordDepotSecurities` nur Tests.
  NEU: - *PapiereAusDemAbrufZuordnen* (ledger-zjh7n): legt für jedes unbekannte Papier eine Zuordnung ins Auffangkonto mit der Marke „neu“ an (`Ledger.Depot.assignUnknownSecurities`, rein). Kein eigener Befehl, „Depotbestand beobachten“ (`recordDepotHoldings`, banking-import-rrvwj) führt es unter seiner Schreib-Sperre aus und liefert die neuen Zuordnungen (`DepotHoldingsRecorded.NewSecurities`).
- ALT: und einer, dessen andere Seite zusammengelegt oder zurückgehalten ist. Ein alter offener Ersatz
  NEU: und einer, dessen andere Seite zusammengelegt oder zurückgehalten ist, dazu eine **Bewertung**, deren Konto seit dem Löschen neu bewertet ist (`valuationRestoreSupersededText`, ledger-eaab1). Ein alter offener Ersatz
- ALT: bei `PriceEffectOnly` dazu „nur Kursänderung, Kauf oder Verkauf nicht zugeordnet“ (Bewertung des
  NEU: bei `PriceEffectOnly` dazu „nur Kursänderung, Kauf oder Verkauf nicht zugeordnet“, auch bei einem Übertrag ohne Stücke im Bestand (Bewertung des
