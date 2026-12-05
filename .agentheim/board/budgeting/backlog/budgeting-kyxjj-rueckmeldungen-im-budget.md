---
id: budgeting-kyxjj
title: "Rückmeldungen im Budget: Spinner am falschen Knopf, Ablehnungen am falschen Platz, Farben uneinheitlich"
status: backlog
type: chore
context: budgeting
created: 2026-12-05
completed:
depends_on: [design-system-001, design-system-bh4kx]
blocks: []
tags: [bestandsreview, tab-geld, rueckmeldung]
related_adrs: [0005, 0075, 0087, 0098]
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

Knöpfe im Tab Geld (`src/Client/Components/Budget/Moves.fs`, `MovesView.fs`):

- [ ] Der Spinner im Tab Geld steht nur am Knopf, dessen Aufruf läuft. „Fehlbetrag zuweisen“ ist nur beim eigenen Auftrag beschäftigt, „Holen“/„Abgeben“ ebenso. Laufen „Rückgängig“ oder ein anderer Auftrag, sind beide ohne Spinner gesperrt. Das regelt eine reine Funktion mit `{ Busy; Disabled }` nach dem Vorbild `pauseButtonState` (`Pause.fs:90`), die View ruft sie nur auf.
- [ ] Regressionstest als Aufzählung durch das echte `update` (Doktrin Punkt 20, Vorbild `moveWays` in `src/Tests/MoveMoneyClientTests.fs`): Fehlbetrag, Holen, Abgeben, Rückgängig und alle Antworten in jeder Reihenfolge. Das Orakel ist unabhängig vom Code: Genau der Knopf des laufenden Aufrufs ist beschäftigt. Vor dem Fix rot (Rückgängig läuft, „Fehlbetrag zuweisen“ zeigt den Spinner).
- [ ] „Holen“/„Abgeben“ hat `KeepsFocus`: Ein Tipp nimmt dem Betragsfeld den Fokus nicht, die Tastatur bleibt offen. Der bestehende Test `[fokus]` in `scripts/budget-money-tab.test.mjs` (um Zeile 190) wird um den Tipp auf „Holen“ ergänzt, kein neuer Test.

Feld Name (`CategoriesView.fs`):

- [ ] Kategorien: Das Feld Name ist während des Speicherns `ReadOnly` (wie `TargetFormView.fs:276`). Nach Enter bleibt der Fokus bis zur Antwort im Feld. Nach einer Ablehnung steht der Grund am Feld, und man tippt weiter.
- [ ] `[fokus]` Kategorien bei 412 px: Enter im Feld Name bei zurückgehaltener Antwort, der Fokus bleibt im Feld. Ein Test.

Ablehnungen am festen Platz (Styleguide §7.13 Platz 2):

- [ ] Eine abgelehnte Verschiebung (Holen/Abgeben) steht als rote Zeile `Feedback.sheetLine` über dem Hauptknopf (`SheetLine` mit `LineError`), nicht mehr als `ErrorDisplay.cardCompact` darunter. Sie endet wie jede Zeile im Sheet. Kam die Absage, während die Seite verlassen war, steht sie beim Wiederkommen in dieser Zeile (heute `RejectedAway`).
- [ ] Abgelehnte Pause (Tab Geld und Tab Target) und abgelehntes Speichern eines Targets stehen als rote Zeile über dem Hauptknopf des Tabs: im Tab Target über „Target speichern“, im Tab Geld in der Zeile über „Fehlbetrag zuweisen“ (eine Meldung je Sheet, §7.13). „Inzwischen geändert“ bleibt gelber Hinweis (`ErrorDisplay.notice`), weil es ein Zustand ist.
- [ ] Targets anwenden: Fehlt die Antwort (Transportfehler), steht der Satz gelb als `Feedback.sheetLineWrapping` mit Ton Warnung über „Schließen“, wie der unklare Ausgang in „Minus ausgleichen“ (`BalanceView.fs:185`, §7.13 „Warnungen gelb“). Lehnt der Server ab, steht der Grund rot an derselben Stelle, ohne „unklar“. Abweichung vom Befund, der `ErrorDisplay.inlineAttention` vorschlug. Grund: Im Dialog gilt Platz 2, `inlineAttention` ist für Karten. Ein .NET-Test durch `update` unterscheidet beide Fälle.

Farbe:

- [ ] Vorschau Targets anwenden: „Zu verteilen danach“ ist im Minus rot (§2 „Rot heißt Minus“), bei null und im Plus wie heute, ohne Währungszeichen wie in der Skizze. Den Ton wählt eine reine Funktion, mit .NET-Test für negativ, null und positiv.

Sweep und Abschluss:

- [ ] Layout-Sweep: Zustände „Tab Geld, Verschiebung abgelehnt“ und „Tab Target, Speichern abgelehnt“ am Handy, falls keiner die Zeile zeigt. Der Hauptknopf ist ohne Scrollen erreichbar.
- [ ] Tab Geld am Galaxy: Die abgelehnte Verschiebung steht über dem Knopf, die Tastatur bleibt offen. [human-eye]
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes

Refinement 2026-12-05: Alle fünf Befunde am Code auf `main` nachgelesen. Sie gelten, mit zwei Korrekturen:

- `MovesView.fs:174` („Fehlbetrag zuweisen“): Am Handy bleibt der Fokus beim Tipp im Feld (`KeepsFocus`, belegt durch den grünen Test in `scripts/budget-money-tab.test.mjs`). Verloren geht er am PC per Tastatur. Den Tausch `IsLoading` gegen `IsBusy` macht design-system-bh4kx (Laufender Aufruf hält Fokus und Tastatur), diese Task hängt daran.
- Neu gefunden, gleiche Art wie auf der Duplikat-Karte (ledger-rjzht): `IsLoading = (MoveInFlight <> NoMoveCall)` ist auch wahr, während „Rückgängig“ läuft (`Moves.fs:478` setzt `TabSend = Some UndoingMove`). Der Spinner dreht dann an „Fehlbetrag zuweisen“ bzw. „Holen“, obwohl dort nichts läuft.
- `TargetsView.fs:299`: `ApplyFailed` wirft zwei Fälle zusammen, die Ablehnung durch den Server und die fehlende Antwort (`State.fs:107`, `Targets.fs:104`). Beide bekommen heute den Satz „unklar“ in Rot.

Beim Verfeinern entschieden, mit Quelle:

- „Holen“/„Abgeben“ mit `KeepsFocus`: wie „Fehlbetrag zuweisen“ und Pause im Tab Geld (Styleguide §5, CLAUDE.md „Der Wechsel zwischen zwei Feldern darf die Tastatur nicht schließen“).
- Abgelehnte Pause im Tab Geld in der einen Zeile über „Fehlbetrag zuweisen“: eine Meldung je Sheet (§7.13). Die Alternative (rot direkt unter dem Pause-Knopf) wäre eine Abweichung mit zwei Plätzen im Sheet.
- Beides kommt als Punkt (b) in die Prüfliste, wenn gebaut.

Für den Worker:

- Laufende Aufrufe: `Moves.fs:478` (Rückgängig), `:604` und `:764` (`ForwardMove`). Ob Fehlbetrag oder Holen läuft, muss im Zustand stehen, etwa als Art in `SentMove`. Der Modus kann während des Laufs wechseln, deshalb nicht aus dem Modus ableiten.
- Absagen: `Moves.fs:785-791` (`applyMoveAnswered` setzt `Submission.Rejected`), `Types.fs:76-84`.
- Pause: `PauseView.fs:69-79`, `State.fs:779` (meldet heute nur im Fall „Seite verlassen“ über `LineError`).
- Targets anwenden: `State.fs:105-110` (`applyCmdWith`), `Targets.fs:104`. Den verlorenen Aufruf als eigene Nachricht führen. Vorher `applyTargetsWith` (`src/Server/Api.fs` um 1665) prüfen: Kommt ein `Error` nur vor jedem Schreiben, ist die Ablehnung rot mit eigenem Satz. Sonst bleibt „unklar“ gelb, und das steht im Outcome.
- Farbe: `dialogAmount` in `TargetsView.fs:20-27`, Vorbild `Money.available` in `MovesView.fs:98`.
- budgeting-vk926 (Minus ausgleichen) berührt ebenfalls `Budget/State.fs`: möglicher Merge-Konflikt, keine Abhängigkeit.
- `src/Shared` bleibt unverändert.
- README_DELTA budgeting nur, falls die README den Platz der Ablehnung im Tab Geld oder den Satz zu Targets anwenden beschreibt.
- Prüfliste nach dem Bau: Platz der Ablehnungen (Sichtprüfung am Handy), gelb und rot in Targets anwenden, „Zu verteilen danach“ rot.

Promote: bereit, sobald design-system-bh4kx erledigt ist (beide ändern `MovesView.fs:174`, `:335`, `:387` und `TargetsView.fs:312`).
