---
id: budgeting-kyxjj
title: "Rückmeldungen im Budget: Knöpfe verlieren den Fokus, Ablehnungen am falschen Platz, Farben uneinheitlich"
status: backlog
type: chore
context: budgeting
created: 2026-12-05
completed:
depends_on: []
blocks: []
tags: [captured, review]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Bestandsreview budgeting vom 2026-12-05, Gruppe G3. Roman hat die Gruppe als Task gewählt.

## What
Alle Befunde der Gruppe in Befundform, wörtlich aus dem Bericht `.agentheim/knowledge/reviews/2026-12-05-budgeting.md`:

### G3 Rückmeldungen im Budget: Knöpfe verlieren den Fokus, Ablehnungen am falschen Platz, Farben uneinheitlich (mittel, 5 Befunde, budgeting)
„Minus ausgleichen“ (BalanceView.fs) hält das Muster des Styleguides, die älteren Ansichten nicht. Am Handy schließt
dadurch die Tastatur beim Senden.

- src/Client/Components/Budget/MovesView.fs:174 | standards/frontend/styleguide.md §5 Button (`IsBusy`, `KeepsFocus`) | mittel | „Fehlbetrag zuweisen“ hat `KeepsFocus`, setzt aber mit `IsLoading` `disabled`; der Fokus fällt auf `body`, am Handy schließt die Tastatur. Gleich bei MovesView.fs:335 (Verschieben), MovesView.fs:387 (Erneut senden) und TargetsView.fs:312. Überall `IsBusy` wie in PauseView.fs:37 und BalanceView.fs:231.
- src/Client/Components/Budget/CategoriesView.fs:312 | standards/frontend/styleguide.md §5 Input (`ReadOnly` solange ein Speichern läuft) | mittel | Das Feld Name ist während des Speicherns `Disabled`, Fokus und Tastatur gehen verloren. `ReadOnly = form.IsSaving` wie in TargetFormView.fs:276.
- src/Client/Components/Budget/MovesView.fs:357 | standards/frontend/styleguide.md §7.13 Platz 2 (`Feedback.sheetLine` über dem Hauptknopf) | mittel | Eine abgelehnte Verschiebung steht als `ErrorDisplay.cardCompact` unter dem Knopf, ebenso PauseView.fs:77 und TargetFormView.fs:385. Als `LineError` in die Zeile über dem Hauptknopf.
- src/Client/Components/Budget/TargetsView.fs:299 | standards/frontend/styleguide.md §5 ErrorDisplay (`inlineAttention`) und §7.13 | mittel | „Ob etwas geschrieben wurde, ist unklar“ steht rot; „Minus ausgleichen“ zeigt denselben Fall gelb (BalanceView.fs:185). `ErrorDisplay.inlineAttention` nehmen.
- src/Client/Components/Budget/TargetsView.fs:114 | standards/frontend/styleguide.md §2 (Rot heißt Minus) | mittel | „Zu verteilen danach“ ist in der Vorschau Targets anwenden immer neutral, im Tab Geld im Minus rot (MovesView.fs:98). Ein negatives Ergebnis auch hier rot.

## Acceptance criteria
- [ ] To be defined during refinement.

## Notes
Captured via `quick-capture` on 2026-12-05, raw, unrefined. Braucht einen Refine-Lauf in `modeling`, bevor sie nach todo geht. Dasselbe Muster wie Gruppe G2 im Bericht `.agentheim/knowledge/reviews/2026-12-05-ledger.md` (Speichern im Kassenbuch).
