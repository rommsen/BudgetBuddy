---
id: ledger-rjzht
title: "Speichern im Kassenbuch: Spinner am falschen Knopf, Fokus und Tastatur gehen verloren"
status: backlog
type: bug
context: ledger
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
Bestandsreview ledger vom 2026-12-05, Gruppe G2. Roman hat die Gruppe als Task gewählt.

## What
Alle Befunde der Gruppe in Befundform, wörtlich aus dem Bericht `.agentheim/knowledge/reviews/2026-12-05-ledger.md`:

### G2 Speichern im Kassenbuch: Spinner am falschen Knopf, Fokus und Tastatur gehen verloren (hoch, 7 Befunde, ledger, design-system)
Während ein Speichern läuft, setzen Felder und Knöpfe `disabled` (über `Disabled` oder `IsLoading`) statt `ReadOnly`
und `IsBusy`. Am Handy schließt die Tastatur. Dasselbe Muster steht im Bericht budgeting unter G3.

- src/Client/Components/Ledger/View.fs:5596 | standards/frontend/styleguide.md §5 Button (`IsBusy` am Knopf des eigenen Aufrufs) und §7.13 | hoch | `review.Deciding` wird von „Ist neu“ und von „Ist doppelt, verwerfen“ gesetzt (State.fs:5302 und :5355). Nach einem Tipp auf „Ist neu“ wird dieser Knopf `disabled`, den Spinner zeigt „Ist doppelt, verwerfen“ (Zeile 5606, `IsBusy = deciding`). Im Zustand festhalten, welche Entscheidung läuft, nur deren Knopf `IsBusy` geben, den anderen über `aria-disabled` sperren.
- src/Client/DesignSystem/SplitEditor.fs:161 | standards/frontend/styleguide.md §5 Input/DateField (`ReadOnly` statt `disabled`), §5 Button `pillWhen` | mittel | Betrag und Memo der Split-Zeile (auch Zeile 203) setzen beim Speichern `Disabled` (aus View.fs:2053). `ReadOnly` setzen, das Ziel-Feld (Zeile 123) per `aria-disabled` sperren.
- src/Client/DesignSystem/SplitEditor.fs:170 | standards/frontend/styleguide.md §5 Button (`pill`/`pillWhen` für „Rest“) | mittel | „Rest“ ist `Button.Secondary` klein ohne `KeepsFocus`, in „Minus ausgleichen“ `pill`. `Button.pillWhen`.
- src/Client/DesignSystem/SplitEditor.fs:274 | standards/frontend/styleguide.md §7.13 Platz 2 (`Feedback.sheetLine` über dem Hauptknopf) | mittel | Abgelehntes Speichern als `ErrorDisplay.inline'`, im Sheet „Betrag“ (View.fs:2215) als `Feedback.sheetLine`. Angleichen.
- src/Client/DesignSystem/Detail.fs:297 | standards/frontend/styleguide.md §5 Button (`IsBusy`) | mittel | Die Aktion der Hinweisleiste („Erneut senden“) zeigt den eigenen Lauf über `IsLoading`, der Fokus fällt auf `body`. `IsBusy = action.Busy`.
- src/Client/DesignSystem/Detail.fs:608 | standards/frontend/styleguide.md §5 Input (`ReadOnly`), §5 Button `IsBusy` und `KeepsFocus` | mittel | Im Memo-Editor ist das Feld beim Speichern `Disabled`, „Speichern“ (Zeile 636) läuft über `IsLoading`; die Tastatur schließt trotz `KeepsFocus`. Feld `ReadOnly`, Knopf `IsBusy`.
- src/Client/Components/Ledger/View.fs:524 | standards/frontend/styleguide.md §5 Button (`IsBusy`) | mittel | „Erneut senden“ im Hinweis „Prüfvermerk nicht in YNAB“ nutzt `IsLoading = sending`. `IsBusy = sending`.

## Acceptance criteria
- [ ] To be defined during refinement.

## Notes
Captured via `quick-capture` on 2026-12-05, raw, unrefined. Braucht einen Refine-Lauf in `modeling`, bevor sie nach todo geht. Dasselbe Muster wie Gruppe G3 im Bericht `.agentheim/knowledge/reviews/2026-12-05-budgeting.md` (Rückmeldungen im Budget).
