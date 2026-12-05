---
id: ledger-k7e3s
title: Nach dem Aufteilen von der Karte führt jeder Ausgang des Split-Editors zurück zur Karte
status: backlog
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
