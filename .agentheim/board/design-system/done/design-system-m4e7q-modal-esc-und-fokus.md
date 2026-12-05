---
id: design-system-m4e7q
title: "Modal: Esc schließt den Dialog auch ohne Fokus darin, der Fokus kehrt zum Auslöser zurück"
status: done
type: bug
context: design-system
created: 2026-11-15
completed:
depends_on: []
blocks: []
tags: [frontend, tastatur, dialog]
related_adrs: [0087]
related_research: []
prior_art: [design-system-gcpws]
---

## Why
`Modal.fs` hat ein Feld `CloseOnEscape`, wertet es aber nirgends aus. Öffnet man „Targets anwenden“ mit der Maus, steht der Fokus nicht im Dialog, und Esc schließt ihn nicht. Styleguide §7.8 Punkt 6 verlangt: Esc schließt den obersten Dialog, der Fokus geht auf den Auslöser. Gefunden vom Tasten-Sweep in design-system-gcpws; dort prüft die Ebene „Targets anwenden“ deshalb nur, dass die Liste darunter ruht (`escape: false` in `scripts/key-invariants.mjs`).

## What
`Modal.view` schließt bei offenem Dialog und `CloseOnEscape` auf Esc am Dokument, wenn kein innerer Baustein die Taste genommen hat (`defaultPrevented`), und setzt den Fokus danach auf das Element, das ihn vor dem Öffnen hatte. Die Reihenfolge mit anderen Dokument-Handlern (Kassenbuch `KeyboardNavigation`, `CaptureDialogEscape`) darf keine Stufe doppelt schließen.

## Acceptance criteria
- [ ] GIVEN „Targets anwenden“ ist per Mausklick offen, WHEN Esc, THEN der Dialog ist zu und der Fokus steht auf dem Auslöser (kaputt-Szenario, vor dem Fix rot im Tasten-Sweep, Ebene ohne `escape: false`).
- [ ] GIVEN im Dialog ist ein Picker offen, WHEN Esc, THEN schließt nur der Picker (intakt-Szenario).
- [ ] GIVEN „Neue Buchung“ als Dialog auf der Übersicht, WHEN Esc, THEN genau ein Schließen (kein doppeltes `CloseCapture`).
- [ ] `escape: false` an der Ebene „Targets anwenden“ in `scripts/key-invariants.mjs` entfällt.

## Notes
Kein eigener Tastentest je Dialog: die Ebene steht im Tasten-Sweep (`LISTS[budget].layers`).

## Verifier note (iteration 1)

VERDICT: FAIL

REASONS:
- Check 1 (acceptance-criteria coverage) fails for AC2 („GIVEN im Dialog ist ein Picker offen, WHEN Esc, THEN schließt nur der Picker“) and AC3 („GIVEN „Neue Buchung“ als Dialog auf der Übersicht, WHEN Esc, THEN genau ein Schließen (kein doppeltes `CloseCapture`)“). The only proof for either is a manual Playwright script in the session scratchpad (`m4e7q-check.mjs`). It is not committed and the gate never runs it. No committed test exercises Esc with a picker open inside a `Modal`, or Esc on the Übersicht capture dialog. In `scripts/key-invariants.test.mjs`, the DIALOGS/checkDialog checks P1 to P3 (focus, ↓, Enter) contain no Esc step. „Konto in „Neue Buchung““ uses the Kassenbuch panel (`kassenbuch-erfassen-panel`), not the Übersicht dialog. The sweep layers Wochentag and Gruppe are dialogs over a panel, not pickers inside a dialog.
- The task Notes („Kein eigener Tastentest je Dialog: die Ebene steht im Tasten-Sweep“) only cover AC1. The sweep layer they refer to is „Targets anwenden“, which has no picker and is not the Übersicht capture dialog. So the Notes do not waive AC2 or AC3.
- Project test doctrine `.claude/rules/test-doctrine.md` point 9 requires both a broken scenario and an intact scenario as tests („beide grün“). AC2 is labelled „intakt-Szenario“ in the task itself. AC3 is exactly the regression risk this change creates (a new handler on the document that could close twice). Both must stay protected against a future change in handler order.
- For the record, no defect found in the code: the handler order the worker describes holds today (`CaptureDialogEscape` is the earlier sibling of `Modal.view` in `captureDialogView`, page handlers attach at page mount, React `onKeyDown` handlers run before `document`). `openDialogs` does not leak. `confirmDanger`, `confirm` and `alert` treat Esc as cancel. Regression test for AC1 satisfies doctrine point 8. README_DELTA sentences match the code, the three worker decisions fill gaps.
- Minor: if `OnClose` after Esc does not actually close the dialog, `closedByEscape` stays true, and a later close by button would return focus to the trigger. Kann-Sammlung at most.
- Gate: verifier's own `./verify.sh` was green through Expecto (6177 passed) and still running in step 3 when it returned; no full `VERIFY: PASS` of its own.

SUGGESTED_FIX: Add durable [tastatur] checks for AC2 and AC3, as a sweep entry in `scripts/key-invariants.mjs`/`key-invariants.test.mjs` rather than a test per dialog. Use state `uebersicht-erfassen` at 1440 px. With the category or account picker open, Esc must close only the picker and the dialog must stay. Esc from the amount field must only leave the field and the dialog must stay. The next Esc must close the dialog. Each check needs a counter-proof that turns red when the order is broken (for example an init script that removes the `preventDefault` of `CaptureDialogEscape` or registers the Modal handler first). Then run `./verify.sh` to `VERIFY: PASS`.

ITERATION_HINT: likely-fixable

## Outcome

`Modal.view` (`src/Client/DesignSystem/Modal.fs`) wertet `CloseOnEscape` jetzt aus. Solange ein Dialog offen ist, hängt er über `PageKeys.OnDocument` einen Handler am Dokument. Bei Esc schließt er mit `OnClose`, wenn drei Dinge gelten: `CloseOnEscape`, er ist der zuletzt geöffnete offene `Modal` (Liste `openDialogs` im Modul), und kein anderer Handler hat die Taste genommen (`defaultPrevented`). Der Auslöser wird beim ersten Rendern als offen gelesen (`document.activeElement`, bevor ein Feld im Dialog den Fokus nimmt). Nach einem Schließen per Esc geht der Fokus dorthin zurück, aber nur, wenn er mit dem Dialog auf `body` gefallen ist.

Reihenfolge der Handler am Dokument: Die Handler der Seite (Kassenbuch `KeyboardNavigation`, `ReviewKeyboard`, Regeln, `PageKeys.OnDocument` von Budget, Kategorien und Targets prüfen) hängen schon beim Laden der Seite. `CaptureDialogEscape` steht in `captureDialogView` vor dem `Modal`, deshalb läuft sein Effekt zuerst. Der Handler des Dialogs hängt erst beim Öffnen und läuft deshalb als letzter. Jeder dieser Handler setzt bei einem Esc, das er nimmt, `preventDefault`, und der Dialog tut dann nichts. Das Popover der Kategorie hält Esc selbst an, es erreicht das Dokument nicht. Ein Druck schließt also genau eine Stufe.

Der Handler läuft über `PageKeys.OnDocument` und nicht über ein eigenes `addEventListener`. So bleibt der Strukturwächter „nur Kassenbuch, Tab Regeln und Budget-Seite hören auf Tasten am Dokument“ (`src/Tests/LedgerKeyboardTests.fs`) unverändert. Der erste Gate-Lauf mit eigenem `addEventListener` in `Modal.fs` war dort rot.

**Regressionstest für AC1 (Test-Doktrin Punkt 8):** Die Ebene „Targets anwenden“ in `LISTS[budget].layers` (`scripts/key-invariants.mjs`) hat kein `escape: false` mehr. Der Kommentar dort nennt den Bug. Rot vor dem Fix, nur mit der gestrichenen Zeile und noch ohne Änderung an `Modal.fs`:
- Befehl: `npm run test:scripts -- scripts/key-invariants.test.mjs`
- Meldungen: `budget @ 1024 px, T5, Taste Escape: die Ebene Targets anwenden bleibt offen` und `budget @ 1440 px, T5, Taste Escape: die Ebene Targets anwenden bleibt offen` (`2 Verletzungen in 13 Läufen`)

Nach dem Fix ist dieselbe Datei grün, auch die T5-Prüfung „der Fokus steht auf dem Auslöser“.

**Iteration 2: Dialog-Stufen T9 für AC2 und AC3 (Verifier-FAIL in Iteration 1, weil AC2 und AC3 nur ein Handskript hatten).** In `scripts/key-invariants.mjs` steht die neue Invariante T9 („Esc in einem Dialog schließt genau eine Stufe“) mit der Tabelle `DIALOG_STEPS` und dem Läufer `runDialogSteps`. Eintrag heute: „Neue Buchung auf der Übersicht“ (Zustand `uebersicht-erfassen`, 1440 px) mit drei Stufen: Kontoliste, Kategorie-Picker, Betragsfeld. Je Stufe eine frische Seite: Stufe öffnen, Esc, dann gilt: die Stufe ist zu, der Dialog steht. Steht der Fokus danach in einem Feld (nach dem Kategorie-Picker steht er im Feld Kategorie), muss das nächste Esc nur das Feld verlassen, der Dialog bleibt. Das Esc danach muss den Dialog schließen. Ein neuer Dialog mit Picker bekommt dort einen Eintrag statt eines eigenen Tests. Neue Tests in `scripts/key-invariants.test.mjs`, alle `[tastatur]`, kein Flow:
- `[tastatur] Dialog-Stufen: Esc schließt im Dialog erst den Picker oder das Feld, das nächste Esc den Dialog` (AC2 intakt-Szenario, AC3)
- `[tastatur] Gegenbeweis T9: ein Esc, das niemand als genommen markiert, meldet je Stufe den mitgeschlossenen Dialog`: Init-Skript macht `preventDefault`, `stopPropagation` und `stopImmediatePropagation` für Esc wirkungslos, so sieht `Modal` ein freies Esc. Rote Meldungen: `Neue Buchung auf der Übersicht @ 1440 px, T9, Taste Escape: Esc schloss mit der Stufe Kontoliste auch den Dialog`, dasselbe für `Kategorie-Picker` und `Betragsfeld`.
- `[tastatur] Gegenbeweis T9: ein Esc, das das Dokument nicht erreicht, meldet den stehenden Dialog`: Esc außerhalb der Felder wird vor dem Dokument angehalten. Rote Meldungen: `Esc schloss die Stufe Kontoliste nicht` und `nach der Stufe Kontoliste|Kategorie-Picker|Betragsfeld schloss das nächste Esc den Dialog nicht`.

Zusätzlich von Hand am echten Code gegengeprüft (je Mutante zurückgedreht, `git status` danach ohne Quellcode-Änderung): (1) `Modal.fs` Zeile 229 mit `closesOnEscape e.key false …` statt `e.defaultPrevented` (Modal läuft so, als käme es vor den anderen Handlern), (2) `CaptureDialogEscape` in `src/Client/Components/Ledger/View.fs` ohne `e.preventDefault ()`. Beide Mutanten machen den Haupttest rot mit denselben drei Meldungen: `Esc schloss mit der Stufe Kontoliste auch den Dialog`, `nach der Stufe Kategorie-Picker schloss Esc aus dem Feld den Dialog`, `Esc schloss mit der Stufe Betragsfeld auch den Dialog`. Ein doppeltes `CloseCapture` ohne sichtbare Wirkung erkennt der Browser nicht; jede Reihenfolge, in der zwei Handler dasselbe Esc nehmen, schließt aber den Dialog eine Stufe zu früh, und genau das meldet T9.

**Akzeptanzszenarien:**
- Kaputt-Szenario, „Targets anwenden“ per Mausklick offen, dann Esc: Der Tasten-Sweep (T5, 1024 und 1440 px) belegt, dass der Dialog zu ist, das Panel bleibt und der Fokus auf `month-start-apply` steht.
- Intakt-Szenario, Picker im Dialog: T9 belegt für die Kontoliste und den Kategorie-Picker in „Neue Buchung“, dass Esc nur den Picker schließt und der Dialog bleibt.
- „Neue Buchung“ als Dialog auf der Übersicht: T9 belegt, dass Esc im Betragsfeld nur das Feld verlässt und das nächste Esc den Dialog schließt; jede Stufe braucht genau ein Esc.

**Dialoge mit `Modal.view` und `CloseOnEscape` (Standard `true`, keiner setzt es auf `false`) und wie sie geprüft sind.** Bei den Zeilen mit „Skript“ wurde in Iteration 1 der Dialog von Hand mit Playwright geöffnet, der Fokus per `blur` auf `body` gesetzt und dann Esc gedrückt.
- Budget, Targets anwenden (`TargetsView.dialogCard`): Sweep T5 und Skript. Der Dialog schließt, der Fokus steht auf dem Auslöser.
- Budget, Targets anwenden mit Bericht (`budget-targets-bericht`): Skript. Der Dialog schließt, der Fokus steht auf „Targets anwenden“.
- Budget, Historie zeigen (`HistoryView`): Skript. Der Dialog schließt, der Fokus steht auf dem Feld „Zeigen“.
- Budget, Wochentag im Tab Target (`TargetFormView.weekdayChoiceDialog`): Sweep (Ebene „Wochentag“, unverändert grün) und Skript. Der Fokus steht auf dem Feld.
- Kategorien, Gruppe (`CategoriesView.groupChoiceDialog`): Sweep (Ebene „Gruppe“, grün) und Skript. Der Fokus steht auf dem Feld „Gruppe“.
- Kassenbuch, Payee (`payeeDialog`): Skript. Es schließt die Seite (Kassenbuch-Handler mit `preventDefault`), der Fokus steht auf `detail-payee-arrow`. Kein doppeltes Schließen, das Panel bleibt.
- Übersicht, „Neue Buchung“ (`captureDialogView`): Dialog-Stufen T9 (Iteration 2).
- Nicht einzeln im Browser geprüft, abgedeckt über den gemeinsamen Code und das volle Gate: Kassenbuch „Betrag“ (`amountDialog`), Regel-Formular im Durchgehen (`ruleFormDialog`, `ReviewKeyboard` nimmt Esc vorher mit `RuleFormBack`), Abrufen am PC (`Fetch/View.fs`), Angepinnt auf der Übersicht (eigener `onKeyDown` bei Fokus im Dialog, sonst schließt jetzt `Modal` mit `OnClose`), `Modal.confirm`, `confirmDanger` und `alert` (Targets nach YNAB schreiben, Target entfernen, Wechsel der Art; Esc heißt dort Abbrechen oder Schließen), der Bericht „Targets nach YNAB“ und `Modal.simple` im Styleguide.

**Vom Worker entschieden (Task ließ es offen):**
- Der Fokus kehrt nur nach einem Schließen durch den Esc-Handler des Dialogs selbst zurück, nicht nach Schließen per Knopf oder Hintergrund. Vorher ging der Fokus in keinem Fall zurück. Grund: Die Task beschreibt nur Esc, und ein Rücksprung nach jedem Schließen hätte Leertaste und Enter nach dem Speichern auf einen Knopf gelegt.
- Schließt die Seite den Dialog über ihren eigenen Esc-Handler, setzt `Modal` den Fokus nicht. Auf der Übersicht steht er nach Esc in „Neue Buchung“ deshalb auf `body` statt auf dem Knopf „Neue Buchung“. Das war vorher genauso.
- Bei zwei offenen `Modal` übereinander schließt Esc nur den zuletzt geöffneten (§7.8 Punkt 6, „oberster Dialog“).

**Gate:** Iteration 1: `./verify.sh` ergab `VERIFY: PASS` (dotnet 6177, node 458). Iteration 2: `./verify.sh` ergab `VERIFY: PASS (dotnet 6177 grün, node 461 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`, kein Flake. Ein älterer `verify.sh` in diesem Worktree (Log `m4e7q-verify.log`) lief noch, während ich den ersten Gegenbeweis schrieb, und endete rot an dessen Zwischenstand; der spätere Lauf auf dem fertigen Stand ist grün.

README-Delta geprüft mit `npm run check:readme-delta -- --bc design-system --delta <datei>`: Exit 0, „Ganz nachlesen: keine Einträge“, kein `--keep`.

**Kann-Sammlung**
- Übersicht „Neue Buchung“: Nach Esc steht der Fokus auf `body` statt auf dem Knopf „Neue Buchung“ (`CaptureDialogEscape` schließt selbst und gibt keinen Fokus zurück).
- Kategorie-Picker im Dialog „Neue Buchung“ (Übersicht, PC): Nach Esc steht der Fokus je nach Weg auf `body` (nach vorheriger Kontoliste) oder im Feld Kategorie (frisch geöffnet), dann braucht der Dialog ein Esc mehr.
- `Input.fs` (Zeilen um 1178 und 1583): Die Auswahlfelder setzen bei Esc immer `preventDefault`, auch wenn ihre Liste zu ist. Steht der Fokus in so einem Feld in einem `Modal`, schließt Esc den Dialog nicht.
- Der Rücksprung des Fokus nach dem Schließen per Knopf oder Hintergrund fehlt bei `Modal` weiterhin. Romans Entscheidung, ob er dazu soll.
- `Modal.fs`: `closedByEscape` bleibt `true`, wenn `OnClose` nach Esc den Dialog nicht wirklich schließt; ein späteres Schließen per Knopf gäbe dann den Fokus an den Auslöser zurück (Anmerkung des Verifiers, Iteration 1).
