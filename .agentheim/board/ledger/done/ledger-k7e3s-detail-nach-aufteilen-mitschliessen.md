---
id: ledger-k7e3s
title: Nach dem Aufteilen von der Karte führt jeder Ausgang des Split-Editors zurück zur Karte
status: done
type: feature
context: ledger
created: 2026-12-05
completed:
depends_on: [design-system-001]
blocks: []
tags: [durchgehen, split, karte]
related_adrs: []
related_research: []
prior_art: [ledger-cyd1t, ledger-pz5wv]
---

## Why
Beim Durchgehen ist zurück zur Karte heute ein Tipp mehr. Roman (Prüfliste f21-nach-aufteilen, 2026-12-05):
„sollte mitgeschlossen werden“.

## What
Heute öffnet „Aufteilen“ auf der Karte (Link, Feld „Aufgeteilt“, Taste A; `ReviewOpenSplit` in
`src/Client/Components/Ledger/State.fs`) das Detail und darin den Split-Editor. Nach Speichern, ×, „Abbrechen“ oder
Esc steht man im Detail (ledger-cyd1t, „Rückweg wie heute“). Zurück zur Karte braucht einen zweiten Schritt.

Entschieden (Roman, 2026-12-05): Kam man über „Aufteilen“ auf der Karte in den Editor, führt **jeder** Ausgang zurück
zur Karte. Das Detail schließt mit.

- **Speichern:** Das Detail schließt erst nach der Antwort des Servers. Bei Erfolg (auch „nichts geändert“) steht die
  Karte. Die Bestätigung kommt in die Zeile unter „Passt, weiter“, mit „Rückgängig“ wie am Feld. Dieser Weg besteht schon:
  `reportSplitNote` mit Route `NoteOnReviewCard` und `withDetailNoteLine`. Er greift heute, wenn das Detail vor der
  Antwort geschlossen wurde. Scheitert das Speichern, bleiben Editor und Detail offen, und der Fehler steht im Editor
  wie heute.
- **„Abbrechen“, × und Esc:** schließen Editor und Detail in einem Schritt. Esc ist dann ein Druck statt zwei.
- **Herkunft merken:** Die Session des Durchgehens hält fest, dass der Editor über „Aufteilen“ von der Karte kam, etwa
  als Feld in `ReviewSession`. Gesetzt wird es nur in `ReviewOpenSplit`, und nur, wenn das Detail vorher nicht offen
  war. Stand das Detail schon (am PC das Panel neben der Karte) oder kam man über „Details“ und dort „Aufteilen“, gilt
  der Rückweg wie heute: zurück ins Detail. Das Feld endet beim Kartenwechsel, beim Schließen des Details und beim
  Schließen des Editors.
- Das Schließen läuft über denselben Weg wie „Details schließen“ im Durchgehen (`CloseDetail` mit `DetailShown`):
  Die Karte liest die Buchung neu (`RunReviewRefresh`).
- Am Handy schließt das Detail-Sheet mit (ledger-hme9k), am PC das Panel rechts.

## Acceptance criteria
- [ ] Über „Aufteilen“ auf der Karte geöffnet, Speichern erfolgreich: Danach ist kein Detail offen, die Karte steht,
      und die Zeile unter „Passt, weiter“ zeigt die Bestätigung mit „Rückgängig“. Test im Client-`update` unter .NET.
- [ ] Dasselbe, wenn das Speichern nichts ändert (`CategoryUnchanged`): Die Karte steht, es gibt keine Bestätigung.
- [ ] Über „Aufteilen“ geöffnet, Speichern scheitert: Editor und Detail bleiben offen, der Fehler steht im Editor wie
      heute.
- [ ] Über „Aufteilen“ geöffnet: „Abbrechen“, × und Esc schließen Editor und Detail in einem Schritt.
- [ ] Über „Details“ geöffnet und dort „Aufteilen“ gewählt (oder das Detail stand schon, wie am PC neben der Karte):
      Speichern, „Abbrechen“, × und Esc zeigen das Detail wie heute.
- [ ] Die Reihenfolgen „Aufteilen“, Speichern läuft, Detail schließen bzw. Karte wechseln bzw. Esc, Antwort kommt, gehen
      als Aufzählung durch das echte `update`, mit einem Orakel nach Test-Doktrin Punkt 20. Vorbild sind die Orakel
      aus ledger-cyd1t („Index bleibt bei offenem Detail“).
- [ ] Taste A und das Feld „Aufgeteilt“ verhalten sich wie der Link.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Prüfliste nach dem Lauf: ein Punkt nach (a), Durchgehen am Handy (412 px) und am PC: Aufteilen, Speichern, die Karte
steht mit der Zeile „✓ … · Rückgängig“.

Kein Browser-Test nötig: Das Verhalten ist reiner Client-Zustand. Ein `[flow:…]` für Durchgehen gibt es schon, er muss
nur grün bleiben.

## Outcome

Kam der Split-Editor im Durchgehen über „Aufteilen“ auf der Karte (Link, Feld „Aufgeteilt“, Taste A; alle drei schicken `ReviewOpenSplit`), führt jetzt jeder Ausgang zurück zur Karte, das Detail schließt mit. Am Handy schließt das Detail-Sheet, am PC das Panel.

- Speichern: Das Detail schließt erst nach der Antwort. Bei Erfolg steht die Karte, die Bestätigung kommt in die Zeile unter „Passt, weiter“ mit „Rückgängig“ (`reportSplitNote` mit `NoteOnReviewCard`). Ändert das Speichern nichts (`CategoryUnchanged`), steht die Karte ohne Bestätigung. Scheitert es, bleiben Editor und Detail offen, der Fehler steht im Editor wie bisher. Dasselbe gilt für „Betrag und Aufteilung“ (`SplitsWithAmountSaved`).
- „Abbrechen“, × (`detailCloseStep` ergibt `CloseSplitEditor`) und Esc schließen Editor und Detail in einem Schritt; Esc ist ein Druck statt zwei.
- Stand das Detail schon (am PC das Panel neben der Karte) oder kam man über „Details“ und dort „Aufteilen“, bleibt der Rückweg ins Detail.
- Das Schließen läuft über denselben Weg wie „Details schließen“ im Durchgehen: neue Funktion `closeReviewDetail`, die `CloseDetail` jetzt selbst aufruft; die Karte liest die Buchung neu (`RunReviewRefresh`).

Code:
- `src/Client/Components/Ledger/Types.fs`: Feld `SplitFromCard: Guid option` in `ReviewSession` (Vorgabe `None` in `reviewStarting`).
- `src/Client/Components/Ledger/State.fs`: `splitClosesDetail` (rein), `closeReviewDetail`, `closeSplitDetail` (wählt nach der Antwort Detail schließen und Ziel der Rückmeldung). `ReviewOpenSplit` setzt `SplitFromCard` nur, wenn das Detail vorher zu war. `CloseSplitEditor`, `SplitsSaved` und `SplitsWithAmountSaved` werten das Feld aus. `update` beendet die Herkunft, sobald Editor, Detail oder Karte enden.
- `src/Client/Components/Ledger/View.fs`: nur der Kommentar am × des Editors.

Tests:
- `src/Tests/LedgerReviewSplitClientTests.fs`, neue Liste „Aufteilen auf der Karte: jeder Ausgang führt zur Karte“ (7 Tests): Speichern mit Erfolg (kein Detail, Karte, Zeile „Aufgeteilt in 2 Zeilen“ mit „Rückgängig“, `RunReviewRefresh`), `CategoryUnchanged` (keine Zeile), Betrag und Aufteilung, Fehler (Editor und Detail offen, Fehler im Editor, zweiter Versuch schließt), „Abbrechen“, × und Esc je für Link/Feld (`ReviewOpenSplit`) und Taste A, der Weg über „Details“ und über das schon offene Panel (Detail bleibt, Bestätigung am Feld), Herkunft überdauert einen Fehler und endet mit dem Detail.
- Zustandsfolge (Doktrin Punkt 20) erweitert: zusätzlich „Details“, „Aufteilen im Detail“ und Esc; das Orakel führt die Herkunft selbst und prüft: nach Erfolg steht das Detail nur, wenn der Editor dort geöffnet wurde, sonst die Zeile; „Editor schließen“ und Esc führen genau dann zur Karte, wenn der Editor von der Karte kam. Der `visited`-Schlüssel trägt jetzt die verbleibende Tiefe: vorher wurde ein Zustand, der zuerst tief im Baum erreicht wurde, von flacheren Stellen aus nie weiter verfolgt. „Detail schließen“ und „Aufteilen im Detail“ bietet die Aufzählung nur bei offenem Detail an (sonst gibt es den Knopf nicht).
- Der cyd1t-Test „Esc schließt erst den Editor, dann das Detail …“ prüft die dreistufige Kette jetzt über „Details“, dann „Aufteilen“.
- Gegenprobe: mit `SplitFromCard` immer `None` werden 7 Tests rot, mit `SplitFromCard` immer gesetzt 2 (Weg über Details/Panel und die Aufzählung).
- Browser: `[tastatur]` in `scripts/durchgehen.test.mjs` angepasst (A öffnet Panel und Editor, Esc aus einem Editor-Feld schließt beides, das nächste Esc verlässt die Ansicht). Der erste Gate-Lauf war genau an diesem Test rot, weil er die alte dreistufige Kette erwartete. `[flow:durchgehen]` unverändert grün.
- `./verify.sh`: VERIFY: PASS (dotnet 6139 grün, node 451 grün). test:scripts wartete rund 4 Minuten auf die parallelen Worktrees (Lock), ohne Fehler.

Feld „Aufgeteilt“: schickt in der View dieselbe Nachricht wie der Link (`openSplit`), deshalb kein eigener Test.

README-Delta: mit `npm run check:readme-delta -- --bc ledger` geprüft, Exit 0, Prüfung 7 ohne Treffer, „Ganz nachlesen: keine Einträge“, kein `--keep`. Nachgezogen sind im Bullet **Durchgehen** der Satz „Speichern, ×, „Abbrechen“ und Esc führen ins Detail …“ und die Esc-Kette der Tastenleiste.

Screenshots: keine. Damit der Zustand nach dem Speichern zu sehen ist, braucht `npm run screenshot:route` die Kopie der Entwicklungsdatenbank, und Speichern würde zu YNAB schicken. Ein gemockter Zustand hieße, einen neuen Zustand im Layout-Sweep zu bauen (`mockReview` mit `setEntrySplits`). Für diese Task war mir das zu viel Aufwand.

Kann-Sammlung ledger (eine Zeile):
- „Aufteilen“ im Detail (`OpenSplitEditor`) prüft nicht, ob „Passt“ der Karte läuft. Am PC mit offenem Panel: „Passt“, dann sofort „Aufteilen“ im Panel, dann kommt die Antwort und die nächste Karte, und der eben geöffnete Editor schließt. Gefunden von der erweiterten Aufzählung, das gab es schon vor dieser Task (ledger-cyd1t). Die Aufzählung lässt „Aufteilen im Detail“ deshalb aus, solange „Passt“ läuft.

Prüfliste:
- (a) Route `#/review`, Handy 412 px und PC. Bedingung: eine ungeprüfte Buchung, bei der Aufteilen frei ist, Detail zu. Auf der Karte „Aufteilen“ tippen (am PC auch Taste A oder das Feld „Aufgeteilt“), aufteilen und speichern. Erwartet: Sheet bzw. Panel schließt nach der Antwort, die Karte steht, darunter die Zeile „✓ Aufgeteilt in <n> Zeilen · Rückgängig“. Außerdem: „Abbrechen“, × oder Esc im Editor führen in einem Schritt zur Karte. Am PC mit schon offenem Panel bleibt der Rückweg ins Panel.
- Keine Entscheidung nach (b): Die Task legt den Rückweg auch bei schon offenem Panel fest.
