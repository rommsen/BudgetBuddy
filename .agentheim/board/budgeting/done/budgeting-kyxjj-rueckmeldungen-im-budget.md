---
id: budgeting-kyxjj
title: "Rückmeldungen im Budget: Spinner am falschen Knopf, Ablehnungen am falschen Platz, Farben uneinheitlich"
status: done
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

## Outcome

Alle fünf Befunde der Gruppe G3 sind behoben. Gate: `VERIFY: PASS (dotnet 6495 grün, node 465 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`. Ein erster Gate-Lauf wurde von Hand abgebrochen, weil danach noch ein Test dazukam. Der zweite Lauf ging komplett durch, ohne Zeitabbruch.

**Spinner am eigenen Knopf (Tab Geld).** `TabSend.ForwardMove` trägt jetzt den Knopf (`MoveButton`: `CoverButton`, `TransferButton`, in `Types.fs`). Die reine Funktion `Moves.moveButtonState` liefert `{ Busy; Disabled }` nach dem Vorbild von `pauseButtonState`. `MovesView` ruft sie für „Fehlbetrag zuweisen“ und „Holen“/„Abgeben“ auf. „Holen“/„Abgeben“ hat `KeepsFocus = true`. Regressionstest: die Aufzählung „Tab Geld: Spinner am eigenen Knopf“ in `src/Tests/MoveMoneyClientTests.fs`. Sie geht Fehlbetrag, Holen, Abgeben, Rückgängig, Antwort, Absage, Abbruch, Moduswechsel und Neu-Lesen in jeder Reihenfolge bis Tiefe 5 durch das echte `update`. Das Orakel führt den laufenden Aufruf selbst mit. Vor dem Fix (`busy = MoveInFlight <> NoMoveCall`) rot, gemeldet als „Holen/Abgeben dreht nur beim eigenen Auftrag: Fehlbetrag“. Der Test `[fokus]` in `scripts/budget-money-tab.test.mjs` ist um den Tipp auf „Holen“ ergänzt. Mit `KeepsFocus = false` war er rot.

**Feld Name (Kategorien).** `CategoriesView.fs`: `ReadOnly = form.IsSaving` statt `Disabled`. Ein zweites Enter sendet nicht, das verhindert `canSave`. Neuer Test `[fokus]` in `scripts/budget-categories.test.mjs` bei 412 px mit zurückgehaltener Antwort. Mit `Disabled` war er rot („der Fokus bleibt im Feld, solange gespeichert wird“). Nach der Ablehnung bleibt der Fokus im Feld.

**Ablehnungen am festen Platz (§7.13 Platz 2).**
- Verschiebung: `applyMoveAnswered` meldet eine Absage als rote `ShowLine`. Der Text kommt aus `rejectedMoveText`: „Nicht verschoben: …“ nach Holen, Abgeben und Rückgängig, „Nicht zugewiesen: …“ nach dem Fehlbetrag-Knopf. Die Karte `transfer-error` ist weg, ebenso der Fall `Submission.Rejected`. Kam die Absage, während die Seite verlassen war, merkt sich `RejectedAway` den Text. `Inspector.backOnPage` setzt ihn beim Wiederkommen als `SheetLine`.
- Pause: Eine Ablehnung oder ein Abbruch geht immer als rote Zeile hinaus. Entfernt sind `PauseRejected`, `pauseError`, `pauseAnswerInTab`, `syncPause` und die Karte `target-pause-error`. Im Tab Geld steht die Zeile über „Fehlbetrag zuweisen“.
- Target speichern: `TargetFormView` zeigt über „Target speichern“ genau eine Zeile. Welche, entscheidet `TargetFormCore.formSaveLine`: die Zeile des Sheets geht vor, sonst kommt die Absage des Formulars als rote `Feedback.sheetLine` (`target-error`). „Inzwischen geändert“ bleibt gelbe `ErrorDisplay.notice` unter dem Knopf. Wann die Zeile des Sheets über dem Knopf steht statt oben im Tab, entscheidet `TargetEdit.sheetLineAboveSave` (`InspectorView`, `TargetEditView`). Auf Targets prüfen steht die Absage im Panel ebenfalls über dem Knopf.
- Targets anwenden: Der Transportfehler ist eine eigene Nachricht `TargetsApplyLost` (`applyCmdWith`), der Zustand heißt jetzt `ApplyFailed of TargetPreview * ApplyFailure` (`ApplyRefused`, `ApplyLost`). `Targets.applyFailureLine` liefert rot „Nicht angewendet: <Grund>“ oder gelb „Ob etwas geschrieben wurde, ist unklar: <Grund>. Beim Schließen wird der Monat neu gelesen.“. Die Zeile steht als `Feedback.sheetLineWrapping` über „Schließen“ (`targets-apply-failed`). Tests in `src/Tests/TargetsApplyClientTests.fs`: beide Fälle durch `update`, dazu der echte Cmd bei einer Ausnahme.

**Farbe.** `Targets.toBeBudgetedAfterTone` (`AfterMinus`/`AfterPlain`). In `TargetsView` ist „Zu verteilen danach“ im Minus `text-error`, ohne Währungszeichen. .NET-Test für negativ, null und positiv.

**Layout-Sweep.** Neue Zustände in `scripts/layout-states.mjs`: `budget-geld-abgelehnt` (Handy, mit Tastatur) und `budget-target-abgelehnt` (Handy). Beide sind in einem Einzellauf grün, ebenso `budget-geld-fehler` und `budget-target`. Im Gate läuft der volle Sweep.

**Screenshots** unter `/private/tmp/claude-501/s/046190226256/scratchpad/shots/budgeting-kyxjj/`, je `-handy.png` (412 px) und `-pc.png` (1440 px), Route `#/budget`:
- `geld-verschiebung-abgelehnt`: Essen, Tab Geld, Abgeben 5 € nach Reise, der Server lehnt ab. Rote Zeile über dem Knopf.
- `target-speichern-abgelehnt`: Essen, Tab Target, Betrag 120, Speichern abgelehnt. Rote Zeile über „Target speichern“.
- `geld-pause-abgelehnt`: Essen, Tab Geld, Zuweisen, „Target pausieren“ abgelehnt. Zeile über „Fehlbetrag zuweisen“.
- `target-pause-abgelehnt`: Essen, Tab Target, Pause abgelehnt. Zeile über „Target speichern“.
- `targets-anwenden-vorschau-minus`: Vorschau Targets anwenden, „Zu verteilen danach“ rot.
- `targets-anwenden-abgelehnt`: Anwenden, der Server lehnt ab. Rote Zeile über „Schließen“.
- `targets-anwenden-unklar`: Anwenden, Netzabbruch. Gelbe Zeile über „Schließen“.
Kein Bild gibt es vom laufenden Spinner, weil der Zustand nur während eines Aufrufs besteht. Er ist durch die Aufzählung unter .NET belegt.

**Offen [human-eye]:** Tab Geld am Galaxy: Die abgelehnte Verschiebung steht über dem Knopf, die Tastatur bleibt offen.

**Vom Worker entschieden** (Punkte (b) für die Prüfliste):
- Texte der Zeilen. Vorher stand der rohe Grund in einer Karte. Jetzt steht „Nicht verschoben: <Grund>“ bzw. „Nicht zugewiesen: <Grund>“ (Fehlbetrag-Knopf), bei der Pause „Pause nicht gespeichert: <Grund>“, bei Targets anwenden „Nicht angewendet: <Grund>“. Grund: gleiche Form wie die vorhandenen roten Zeilen (§8).
- Der unklare Satz in Targets anwenden. Vorher: „<Grund> Ob etwas geschrieben wurde, ist unklar. …“ ohne Satzzeichen nach dem Grund. Jetzt: „Ob etwas geschrieben wurde, ist unklar: <Grund>. Beim Schließen wird der Monat neu gelesen.“ Grund: so ist `pauseCallLostText` gebaut, und vorher fehlte der Punkt.
- Die Ablehnung durch den Server ist rot. Geprüft wurde `applyTargetsWith`: Validierung, Einrichtung, das Lesen des Monats und das Planen lehnen ab, bevor etwas geschrieben wird. Ein einziger Fall ist anders: `reportOf` kann nach dem Senden mit `LocalReadFailed` scheitern, wenn das Lesen der eigenen Datenbank fehlschlägt. Das kommt dann ebenfalls rot an. Das nehme ich hin, weil Schließen den Monat in jedem Fall neu liest.
- Eine abgelehnte Pause endet jetzt wie jede Zeile im Sheet, mit der nächsten Aktion. Vorher blieb sie stehen, solange Kategorie und Monat gezeigt wurden.
- Ein abgelehntes Rückgängig, während die Seite verlassen war, hält den Tab jetzt auch fest und steht beim Wiederkommen in der Zeile. Vorher ging die Meldung beim Neubetreten verloren.

**Für die Kann-Sammlung:**
- budgeting: Targets anwenden kann eine Ablehnung nach dem Senden (`LocalReadFailed` in `reportOf`) nicht vom Fall „nichts geschrieben“ unterscheiden. Dafür bräuchte `ApplyResult` in `src/Shared` einen eigenen Fall.
