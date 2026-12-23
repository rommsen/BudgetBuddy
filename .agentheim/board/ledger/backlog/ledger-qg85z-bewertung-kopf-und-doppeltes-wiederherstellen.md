---
id: ledger-qg85z
title: "Depotbewertung: Kopf kündigt einen falschen Betrag an, zwei gelöschte Bewertungen zählen doppelt"
status: backlog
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
