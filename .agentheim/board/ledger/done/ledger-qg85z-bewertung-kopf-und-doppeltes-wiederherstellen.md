---
id: ledger-qg85z
title: "Depotbewertung: Kopf kündigt einen falschen Betrag an, zwei gelöschte Bewertungen zählen doppelt"
status: done
type: bug
context: ledger
created: 2026-12-22
completed:
depends_on: []
blocks: []
tags: [depot, bewertung]
related_adrs: [0117]
related_research: []
prior_art: [ledger-eaab1, ledger-qj7tk]
---

## Why
Zwei Reste aus ledger-eaab1 (Randfälle der Depotbewertung). Der Kopf eines Wertpapierkontos im Budget kündigt bei einem Übertrag ohne Stücke im Bestand einen Betrag für „Zu verteilen“ an, den die Bewertung nicht bucht. Und zwei gelöschte Bewertungen lassen sich beide zurückholen, dann steht ihr Betrag doppelt in „Zu verteilen“, bis die nächste volle Bewertung ausgleicht.

## What
### 1. Kopf des Wertpapierkontos
`depotGapDisplay` (`src/Client/Components/Ledger/View.fs:3764`) zeigt in „Mit der nächsten Bewertung nach „Zu verteilen““ immer Kurswert minus Stand. `valueAccount` (`src/Server/Ledger/Depot.fs`) bucht seit ledger-eaab1 bei einem Übertrag ohne Stücke im Bestand nur den Kurseffekt.

- Die Wahl zwischen vollem Ausgleich und Kurseffekt samt Betrag wird eine reine Funktion in `Ledger.Depot`. `valueAccount` und `depotAccountView` rufen beide sie auf, damit Ankündigung und Buchung nicht auseinanderlaufen.
- `DepotAccountView` bekommt ein Feld für diesen Betrag (Vorschlag `NextValuation: Money option`): was die Bewertung mit dem jüngsten Bestand buchen würde, ohne Rücksicht auf den Takt. `None`, wenn `MarketValue` `None` ist. Ohne Basis-Bewertung ist der Kurseffekt 0.
- Die letzte Zeile zeigt im Budget diesen Betrag, Farbe wie heute über `gainColor`.
- Entscheidung Roman, 2026-12-23: Weicht der Betrag von Kurswert minus Stand ab, steht davor eine Zeile „Übertrag ohne Änderung im Bestand“ mit der Differenz, in `text-secondary` und Mono. Reihenfolge: Kurswert, Stand, diese Zeile, nächste Bewertung. Sonst fehlt die Zeile. Der Satz oben („Kurswert heute … gegenüber dem Stand“) bleibt.

Beispiel: Basis 10 Stück und 1.000 €, Übertrag +500 €, Bestand weiter 10 Stück zu 1.000 €. Der Kopf zeigt „Übertrag ohne Änderung im Bestand“ −500,00 € und für „Zu verteilen“ 0,00 €. Bei 101 € je Stück: −500,00 € und +10,00 €.

Unverändert: der Kopf außerhalb des Budgets und der Kopf bei „Kauf oder Verkauf nicht zugeordnet“ (`Card.bankDeviation`). Kein gelber Hinweis und kein Hinweis am Konto (ADR 0117, Depots als Wertpapierkonten, Nachtrag 2026-12-22). Die neue Zeile ist kein solcher Hinweis, sie erklärt die Rechnung.

### 2. Zwei gelöschte Bewertungen
Heute lehnt `restoreDeletedEntry` ab, wenn eine lebende Bewertung nach dem letzten Löschen entstanden ist (`revaluedSinceDeletion`, `src/Server/Ledger/CommandHandlers.fs:2085`). Zwei Wege führen daran vorbei:

- A löschen, B entsteht ohne A, B löschen, A zurückholen, B zurückholen.
- A löschen, B entsteht ohne A, B löschen, A zurückholen, A löschen, B zurückholen, A zurückholen. Das letzte Löschen von A liegt jetzt nach B.

Neue Regel: Zwei Bewertungen eines Kontos schließen sich aus, wenn die frühere gelöscht war, als die spätere geschrieben wurde (Ereignisreihenfolge, aus `EntryDeletedInBb` und `EntryRestoredInBb` der früheren). `restoreDeletedEntry` lehnt eine Bewertung ohne Ereignis ab, wenn sie sich mit einer lebenden Bewertung des Kontos ausschließt. Die Regel ist rein und liegt in `Ledger.Depot`; sie ersetzt `revaluedSinceDeletion`.

Texte:
- Die lebende Bewertung ist die spätere: wie heute „Das Konto ist seitdem neu bewertet, die alte Bewertung lässt sich nicht zurückholen.“
- Die lebende Bewertung ist die frühere: „Eine frühere Bewertung ist wieder da, zusammen zählten beide doppelt.“

## Acceptance criteria
- [ ] Regressionstest, vor dem Fix rot: das Beispiel oben ergibt im Kopf „Übertrag ohne Änderung im Bestand“ −500,00 € und „Mit der nächsten Bewertung nach „Zu verteilen““ 0,00 €; bei 101 € je Stück −500,00 € und +10,00 €.
- [ ] Verkauf gesetzt, Stücke noch im Bestand: Die Zeile zeigt die Differenz mit Plus, die letzte Zeile den Kurseffekt. Test.
- [ ] Ohne Basis-Bewertung, mit Übertrag hinein und ohne Stücke kündigt der Kopf 0,00 € an. Test.
- [ ] Ohne Übertrag seit der Basis und mit Übertrag samt passenden Stücken stehen dieselben drei Zeilen wie heute da. Test.
- [ ] Ankündigung gleich Buchung: Für vollen Ausgleich, Übertrag ohne Stücke, Stücke ohne Übertrag und ein Konto außerhalb des Budgets ist der Betrag der Sicht gleich dem Betrag aus `valueAccount` (0 bei `ZeroAmount`). Test auf dem Server.
- [ ] Der Kopf außerhalb des Budgets und bei „Kauf oder Verkauf nicht zugeordnet“ ist unverändert, bestehende Tests bleiben grün.
- [ ] Regressionstest, vor dem Fix rot: erster Weg oben, das Zurückholen von B wird mit dem neuen Text und ohne Ereignis abgelehnt, der Kontostand enthält nur A.
- [ ] Umgekehrte Reihenfolge: erst B zurückgeholt, dann A abgelehnt mit dem heutigen Text. Test.
- [ ] Regressionstest, vor dem Fix rot: zweiter Weg oben, das letzte Zurückholen von A wird abgelehnt.
- [ ] Rechnete die spätere Bewertung mit der früheren, lassen sich nach dem Löschen beider beide zurückholen. Test. Die drei Wiederherstellen-Tests aus ledger-eaab1 bleiben grün.
- [ ] `scripts/depot-fixture.mjs` und weitere Fixtures mit `DepotAccountView` tragen das neue Feld.
- [ ] Screenshot des Kopfs mit vier Zeilen bei 412 px und am PC im Outcome, nichts ist abgeschnitten.
- [ ] Die ledger-README beschreibt den neuen Stand (`npm run check:readme-delta` Exit 0), `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Verfeinert am 2026-12-23. Zeilennummern gelten für Stand 83e5b1a4.

- README-Stellen: **Bewertung** (Absatz „Ändern“), **Tab „Positionen“** (der Satz zu Kurswert minus Stand „auch bei einem Übertrag ohne Stücke im Bestand“ wird falsch), *BuchungLöschen* / *GelöschteBuchungWiederherstellen*.
- Neues Pflichtfeld in `src/Shared`: Ein vor dem Deploy geöffnetes BB muss neu geladen werden.
- Keine neue Skizze nötig (spätere Änderung an einer gebauten Seite). Die Skizze in `design/skizzen/ledger-qj7tk/` zeigt den Normalfall mit drei Zeilen und bleibt gültig.
- Den zweiten Fehler erreicht man praktisch nur mit zwei Geräten oder Tabs, weil in der Liste nur die zuletzt gelöschte Zeile „Rückgängig“ zeigt. Roman will die Sperre trotzdem (2026-12-23).
- Nicht Teil der Task: Der Knopf „Rückgängig“ bleibt nach einer dauerhaften Ablehnung stehen (Kann-Sammlung ledger-k4n2s), und ein Übertrag, zu dem nie Stücke kommen, hält das Konto beim Kurseffekt (Folge von ADR 0117).

## Outcome

- **Kopf:** `Ledger.Depot.valuationAmount` (rein) wählt zwischen vollem Ausgleich und Kurseffekt samt Betrag. `valueAccount` und `depotAccountView` rufen beide sie auf. `DepotAccountView.NextValuation` trägt den Betrag ohne Rücksicht auf den Takt, `None` ohne Kurswert. `depotGapDisplay` zeigt ihn im Budget in der letzten Zeile und davor „Übertrag ohne Änderung im Bestand“ mit der Differenz, wenn er auf den Cent von Kurswert minus Stand abweicht.
- **Wiederherstellen:** `Ledger.Depot.valuationRestoreConflict` (rein) ersetzt `revaluedSinceDeletion`: Zwei Bewertungen schließen sich aus, wenn die frühere gelöscht war, als die spätere geschrieben wurde. `restoreDeletedEntry` lehnt dann ohne Ereignis ab, mit dem heutigen Text oder mit „Eine frühere Bewertung ist wieder da, zusammen zählten beide doppelt.“ (`valuationRestoreEarlierIsBackText`).
- **Fixtures:** `scripts/depot-fixture.mjs` trägt `NextValuation`. `scripts/layout-states.mjs` und die Vergleiche der Skizzen bauen ihre Ansichten aus dieser Datei, eigene Records mit `DepotAccountView` gibt es dort nicht.

**Tests:** 9 neue (`LedgerValuationTests` 4, `LedgerDepotViewTests` 3, `LedgerDepotViewClientTests` 2), dazu ein bestehender Client-Test, dessen Daten das neue Feld mitsetzen. Rot vor dem Fix, mit dem neuen Feld zunächst auf dem alten Wert Kurswert minus Stand:
- „Übertrag ohne Stücke im Bestand: eigene Zeile …“: erwartet vier Zeilen mit −500,00 € und 0,00 €, war drei Zeilen mit −500,00 € für „Zu verteilen“. Der Test enthält auch den Kurs 101 und den Verkauf.
- „Der angekündigte Betrag der nächsten Bewertung ist der, den die Bewertung bucht“: erwartet 0, war −500 (Übertrag hinein ohne Stücke). Acht Fälle, je gegen `valueAccount`.
- „Ohne Basis, mit Übertrag hinein und ohne Stücke kündigt die Sicht 0 an“: erwartet 0, war −500.
- „Von zwei gelöschten Bewertungen … kommt nur eine zurück“ (erster Weg): erwartet Ablehnung, war `Ok ()`.
- „Ein weiteres Löschen der früheren Bewertung hebt die Sperre nicht auf“ (zweiter Weg): erwartet Ablehnung, war `Ok ()`.

Die vier übrigen halten Verhalten fest und waren schon vorher grün: umgekehrte Reihenfolge, spätere rechnete mit der früheren (beide Reihenfolgen), drei Zeilen bei vollem Ausgleich, Betrag ohne Takt und ohne Kurswert. Die drei Wiederherstellen-Tests aus ledger-eaab1 (Randfälle der Depotbewertung) sind unverändert grün.

**Gate:** `./verify.sh` endet mit `VERIFY: PASS` (dotnet 7270 grün, node 567 grün), Protokoll `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-qg85z.gate.log`. Danach keine Datei im Worktree geändert. Sweeps nicht gelaufen, die sichtbare Änderung braucht sie einmal auf dem Endstand.

**Screenshots** (gemockte Fixtures mit einem Übertrag von 5.000 €, Kopf mit vier Zeilen, selbst angesehen, nichts abgeschnitten):
- 412 px: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-qg85z-shots/handy-412.png`, nur der Kopf: `handy-412-kopf.png` im selben Ordner
- PC, 1440 px: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-qg85z-shots/pc-1440.png`, nur der Kopf: `pc-1440-kopf.png` im selben Ordner

Die Beispielseite `/styleguide` ist unverändert, ihr Hinweis zu `Card.valuationGap` stimmt weiter.

**README:** `check:readme-delta` mit leerem Delta und `--hand` endet mit Exit 0, „Ganz nachlesen: keine Einträge“. Kein anderer BC betroffen (die Beschreibung von `Card.valuationGap` in der design-system-README bleibt richtig).

Kann-Sammlung: Ein Budget-Konto ohne gezähltes Papier und ohne Bewertung, dessen Stand nicht aus einem Übertrag in nur eine Richtung kommt (etwa aus einer gewöhnlichen Buchung), kündigt weiter Kurswert minus Stand an, die Bewertung bucht dort nichts (`NothingToValue`). Das war schon vorher so.

Handänderungen ledger:
- ALT: Hat das Konto seit dem Löschen eine neue, nicht gelöschte Bewertung, lehnt „Rückgängig“ (`restoreDeletedEntry`) mit „Das Konto ist seitdem neu bewertet, die alte Bewertung lässt sich nicht zurückholen.“ ab (`valuationRestoreSupersededText`, ledger-eaab1); eine spätere Bewertung von vor dem Löschen hindert es nicht.
  NEU: Zwei Bewertungen eines Kontos schließen sich aus, wenn die frühere gelöscht war, als die spätere geschrieben wurde (Ereignisreihenfolge, `Ledger.Depot.valuationRestoreConflict`, rein, ledger-qg85z): die spätere hat ohne die frühere ausgeglichen, zusammen zählten beide doppelt. „Rückgängig“ (`restoreDeletedEntry`) lehnt eine Bewertung ab, die sich mit einer nicht gelöschten des Kontos ausschließt: ist die nicht gelöschte die spätere, mit „Das Konto ist seitdem neu bewertet, die alte Bewertung lässt sich nicht zurückholen.“ (`valuationRestoreSupersededText`, ledger-eaab1), ist sie die frühere, mit „Eine frühere Bewertung ist wieder da, zusammen zählten beide doppelt.“ (`valuationRestoreEarlierIsBackText`). Rechnete die spätere mit der früheren, lassen sich beide zurückholen.
- ALT: der Kurswert der Papiere ohne Marke „neu“ mit Kurszeitpunkt und gegenüber dem Stand, die Kursänderung
  NEU: der Kurswert der Papiere ohne Marke „neu“ mit Kurszeitpunkt und gegenüber dem Stand, der Betrag, den die **Bewertung** mit dem jüngsten Bestand buchen würde (`NextValuation`, ohne Rücksicht auf den Takt, fehlt ohne Kurswert; dieselbe Funktion `Ledger.Depot.valuationAmount` wie in `valueAccount`, ledger-qg85z), die Kursänderung
- ALT: im Budget „Mit der nächsten Bewertung nach „Zu verteilen““ mit Kurswert minus Stand, auch bei einem Übertrag ohne Stücke im Bestand, bei dem die Bewertung nur den Kurseffekt bucht (ledger-eaab1), außerhalb
  NEU: im Budget „Mit der nächsten Bewertung nach „Zu verteilen““ mit dem Betrag, den die Bewertung bucht (`NextValuation`); weicht er bei einem Übertrag ohne Stücke im Bestand von Kurswert minus Stand ab, steht davor die Zeile „Übertrag ohne Änderung im Bestand“ mit der Differenz (ledger-qg85z); außerhalb
- ALT: dazu eine **Bewertung**, deren Konto seit dem Löschen neu bewertet ist (`valuationRestoreSupersededText`, ledger-eaab1).
  NEU: dazu eine **Bewertung**, die sich mit einer nicht gelöschten Bewertung des Kontos ausschließt (`valuationRestoreSupersededText` oder `valuationRestoreEarlierIsBackText`, ledger-qg85z).
