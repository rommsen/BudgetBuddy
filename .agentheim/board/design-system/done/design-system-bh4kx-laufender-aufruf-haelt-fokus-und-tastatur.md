---
id: design-system-bh4kx
title: "Laufender Aufruf hält Fokus und Tastatur: IsBusy und ReadOnly statt disabled"
status: done
type: chore
context: design-system
created: 2026-12-05
completed:
depends_on: [design-system-001]
blocks: []
tags: [bestandsreview, fokus, tastatur]
related_adrs: [0005, 0087, 0098]
related_research: []
prior_art: []
---

## Why
Bestandsreviews ledger (G2) und budgeting (G3) vom 2026-12-05. Während ein Speichern läuft, setzen Felder und Knöpfe `disabled`. Der Fokus fällt auf `body`, am Handy schließt die Tastatur (Split-Editor, Memo, „Erneut senden“, Tab Geld).

## What
Die Befunde in Befundform, wörtlich aus den Berichten `.agentheim/knowledge/reviews/2026-12-05-ledger.md` (Gruppe G2) und `2026-12-05-budgeting.md` (Gruppe G3, nur der Befund zu `IsBusy`):

- src/Client/DesignSystem/SplitEditor.fs:161 | standards/frontend/styleguide.md §5 Input/DateField (`ReadOnly` statt `disabled`), §5 Button `pillWhen` | mittel | Betrag und Memo der Split-Zeile (auch Zeile 203) setzen beim Speichern `Disabled` (aus View.fs:2053). `ReadOnly` setzen, das Ziel-Feld (Zeile 123) per `aria-disabled` sperren.
- src/Client/DesignSystem/SplitEditor.fs:170 | standards/frontend/styleguide.md §5 Button (`pill`/`pillWhen` für „Rest“) | mittel | „Rest“ ist `Button.Secondary` klein ohne `KeepsFocus`, in „Minus ausgleichen“ `pill`. `Button.pillWhen`.
- src/Client/DesignSystem/SplitEditor.fs:274 | standards/frontend/styleguide.md §7.13 Platz 2 (`Feedback.sheetLine` über dem Hauptknopf) | mittel | Abgelehntes Speichern als `ErrorDisplay.inline'`, im Sheet „Betrag“ (View.fs:2215) als `Feedback.sheetLine`. Angleichen.
- src/Client/DesignSystem/Detail.fs:297 | standards/frontend/styleguide.md §5 Button (`IsBusy`) | mittel | Die Aktion der Hinweisleiste („Erneut senden“) zeigt den eigenen Lauf über `IsLoading`, der Fokus fällt auf `body`. `IsBusy = action.Busy`.
- src/Client/DesignSystem/Detail.fs:608 | standards/frontend/styleguide.md §5 Input (`ReadOnly`), §5 Button `IsBusy` und `KeepsFocus` | mittel | Im Memo-Editor ist das Feld beim Speichern `Disabled`, „Speichern“ (Zeile 636) läuft über `IsLoading`; die Tastatur schließt trotz `KeepsFocus`. Feld `ReadOnly`, Knopf `IsBusy`.
- src/Client/Components/Ledger/View.fs:524 | standards/frontend/styleguide.md §5 Button (`IsBusy`) | mittel | „Erneut senden“ im Hinweis „Prüfvermerk nicht in YNAB“ nutzt `IsLoading = sending`. `IsBusy = sending`.
- src/Client/Components/Budget/MovesView.fs:174 | standards/frontend/styleguide.md §5 Button (`IsBusy`, `KeepsFocus`) | mittel | „Fehlbetrag zuweisen“ hat `KeepsFocus`, setzt aber mit `IsLoading` `disabled`; der Fokus fällt auf `body`, am Handy schließt die Tastatur. Gleich bei MovesView.fs:335 (Verschieben), MovesView.fs:387 (Erneut senden) und TargetsView.fs:312. Überall `IsBusy` wie in PauseView.fs:37 und BalanceView.fs:231.

## Acceptance criteria

Knöpfe (`src/Client/DesignSystem/Button.fs`, `Form.fs`):

- [ ] `ButtonProps` hat kein `IsLoading` mehr. `Button.primaryLoading`, `Button.secondaryLoading`, `Button.heroLoading` und `Form.LoadingCall` sind entfernt oder auf `IsBusy` umgestellt. Ein Knopf, dessen eigener Aufruf läuft, zeigt den Spinner und trägt `aria-busy` und `aria-disabled`, nie `disabled` (Styleguide §5 Button `IsBusy`). Damit meldet der Compiler jede neue Stelle.
- [ ] `buttonState`: `IsBusy` geht vor `IsDisabled`. Der .NET-Test in `src/Tests/ButtonSizeTests.fs` („gesperrt geht vor“) wird umgeschrieben und deckt alle vier Kombinationen ab. Der Kommentar nennt den Bug (der eigene Lauf in der Sperre des Aufrufers ergab `disabled` ohne Spinner).
- [ ] Während des eigenen Aufrufs dreht der Spinner und der Fokus bleibt am Knopf bei: „Erneut senden“ der Hinweisleiste im Detail (Kassenbuch und Tab Geld), „Speichern“ im Memo, „Erneut senden“ des Prüfvermerks an der Zeile, den drei Sammelaktionen der Auswahl („Geprüft“, „Kategorie setzen“, „Lena fragen“), „Fehlbetrag zuweisen“, „Holen“/„Abgeben“, „Erneut senden“ der offenen Verschiebungen, „Fehlgeschlagene erneut senden“ und „Regel speichern“.

Felder:

- [ ] `Input.AutoGrowTextarea` kennt `ReadOnly`: `readOnly`, gedämpft wie `Input.text`, der Fokus bleibt (§5 Input).
- [ ] Memo im Detail: Während das Speichern läuft, ist das Feld `ReadOnly` und „Speichern“ `IsBusy`. Nach Enter bzw. „Fertig“ bleibt der Fokus im Feld, bis die Antwort da ist. Nach einer Ablehnung steht der Grund wie heute unter dem Feld, und man tippt ohne neuen Tipp ins Feld weiter.
- [ ] Split-Editor beim Speichern: Betrag und Memo jeder Zeile sind `ReadOnly`. Das Ziel-Feld ist per `aria-disabled` gesperrt wie `Input.pickerFieldWith`, ein Tipp öffnet keinen Picker. „Rest“ ist `Button.pillWhen`: hält den Fokus im Betragsfeld, gesperrt solange gespeichert wird (§5 `pill`/`pillWhen`). „Speichern“ hat `KeepsFocus`: Die Tastatur bleibt bis zur Antwort offen, nach einer Ablehnung tippt man gleich weiter, nach dem Erfolg schließt sie mit dem Editor.
- [ ] Ein abgelehntes Speichern im Split-Editor steht als `Feedback.sheetLine` mit Ton Fehler über „Speichern“, in Panel und Sheet, aufgebaut wie „Nicht geändert“ im Sheet „Betrag“ (§7.13 Platz 2). Der Wortlaut folgt §8 und steht im Outcome.

Tests:

- [ ] `[fokus]` Memo bei 412 px: Enter bei zurückgehaltener Antwort (`page.route` hält sie), `document.activeElement` bleibt das Memo-Feld, auch nach der Ablehnung. Ein Test.
- [ ] `[fokus]` Split-Editor bei 412 px: Fokus im Betragsfeld, Tipp auf „Speichern“, Antwort zurückgehalten: Der Fokus bleibt im Feld, auch nach der Ablehnung. Ein Test.
- [ ] Layout-Sweep: ein Zustand „Split-Editor, Speichern abgelehnt“ am Handy, falls keiner die Zeile zeigt. Die Zeile verdeckt nichts, „Speichern“ ist ohne Scrollen erreichbar.
- [ ] Styleguide §5 nachgezogen: `*Loading` gestrichen, Vorrang von `IsBusy` beschrieben, `AutoGrowTextarea` mit `ReadOnly`. Die Route `/styleguide` zeigt die Beispiele mit `IsBusy`.

Prüfung durch Roman:

- [ ] Am Galaxy S25 Ultra bleibt die Tastatur offen, solange Memo („Fertig“) und Split („Speichern“) auf die Antwort warten. [human-eye]
- [ ] „Rest“ als Pille in der Split-Zeile, am Handy und am PC neben der Pille in „Minus ausgleichen“ verglichen. [human-eye]
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes

Refinement 2026-12-05: entstanden aus ledger-rjzht (Bestandsreview ledger, G2) und budgeting-kyxjj (Bestandsreview budgeting, G3). Beide hatten dieselbe Ursache: Während ein Speichern läuft, setzen Felder und Knöpfe `disabled` (über `Disabled` oder `IsLoading`) statt `ReadOnly` und `IsBusy`, der Fokus fällt auf `body`, am Handy schließt die Tastatur. Die Befunde am Code auf `main` nachgelesen, sie gelten. ledger-rjzht behält die Duplikat-Karte und läuft parallel, budgeting-kyxjj kommt nach dieser Task.

Warum der Vorrang zuerst umgedreht wird: `buttonState` (`Button.fs:147-155`) lässt heute „gesperrt“ vor „beschäftigt“ gewinnen. Mehrere Aufrufer rechnen den eigenen Lauf in ihre Sperre ein (`MovesView.fs:204-205` und `:387`, `TargetsView.fs:312`, `SaveDisabled` in `Ledger/View.fs:1743`, `Locked` in `Ledger/View.fs:3918`). Ein bloßer Tausch von `IsLoading` gegen `IsBusy` ergäbe dort `disabled` ohne Spinner. `Form.submitState` (`BusyCall`) macht es schon richtig.

Beim Verfeinern entschieden (Quelle Styleguide §5, CLAUDE.md „Der Wechsel zwischen zwei Feldern darf die Tastatur nicht schließen“, Vorbild Sheet „Betrag“ aus ledger-q42pg): „Speichern“ im Split-Editor bekommt `KeepsFocus`. Kommt als Punkt (b) in die Prüfliste, wenn gebaut.

Für den Worker:

- Aufrufer von `IsLoading`: `Detail.fs:297` und `:636`, `MultiSelect.fs:178`, `:191`, `:207`, `Ledger/View.fs:524`, `MovesView.fs:174`, `:335`, `:387`, `TargetsView.fs:312`, `Form.fs:39` und `:76`, `Styleguide/View.fs:270-271`. `Button.heroLoading` hat keinen Aufrufer.
- In dieser Task nur der mechanische Tausch in den Budget-Ansichten. Welcher Knopf im Tab Geld beschäftigt ist, wenn „Rückgängig“ läuft, regelt budgeting-kyxjj.
- Nach dem Umdrehen des Vorrangs werden Umwege überflüssig (Kommentar `SplitEditor.fs:242-243`, `Ledger/View.fs:2258`, `not busy &&` in `Pause.fs:90` und `TargetFormCore.fs:463`, `:468`). Nur entfernen, wenn sicher.
- `SplitEditor.LineProps.Disabled` in `Locked` umbenennen und alle Aufrufer nachziehen (`Ledger/View.fs:2053` und der Sheet-Weg um `:2374`). Der Baustein wählt `ReadOnly` selbst.
- `Input.AutoGrowTextarea` (`Input.fs:266-273`) kennt heute kein `ReadOnly`.
- Im Split-Editor ist der Platz der Ablehnung schon richtig (über „Speichern“), nur der Baustein weicht ab (`ErrorDisplay.inline'` statt `Feedback.sheetLine`).
- Gewollt und bleibt: `Segment.Disabled` (§5 Segmented), „Abbrechen“ mit `IsDisabled = saving` (fremde Sperre, §5 `Form.submitButtonBusy`), Auswahlfelder in den Einstellungen mit `Disabled` beim Speichern (ein `select` kennt kein readonly).
- Kein mechanischer Wächter für Felder: eine Sweep-Invariante „kein `disabled`-Feld neben einem `aria-busy`-Knopf“ bräuchte Zustände mit zurückgehaltener Antwort und prüfte nur die besuchten. Für Knöpfe ist der Compiler der Wächter.
- `src/Shared` bleibt unverändert, keine Fixtures nötig.
- README_DELTA design-system, falls die README `*Loading` nennt.
- Prüfliste nach dem Bau: „Rest“ als Pille (sichtbare Änderung), Tastatur am Galaxy, `KeepsFocus` an „Speichern“ im Split-Editor.
- Läuft parallel zu ledger-rjzht (dort `Ledger/View.fs` nur 5560 bis 5615), ledger-mmh7k und ledger-dgf6p.

Nicht in dieser Task, Zeilen in den Kann-Sammlungen: Regel-Formular mit `Disabled` an Name und Muster beim Speichern (`Rules/View.fs:401`, `:430`, schadet nach dieser Task nicht mehr); das Betragsfeld im Sheet „Betrag“ bleibt beim Speichern bearbeitbar (`Ledger/View.fs:2201`); „Token speichern“ ohne Laufzustand (`Settings/View.fs:269`).

## Outcome

Ein Knopf zeigt seinen eigenen Aufruf nur noch über `IsBusy`, und `IsBusy` geht vor `IsDisabled`. Memo und Split-Editor halten Fokus und Tastatur, solange gespeichert wird.

**Knöpfe**
- `src/Client/DesignSystem/Button.fs`: `ButtonProps.IsLoading`, `primaryLoading`, `secondaryLoading` und `heroLoading` sind entfernt. `buttonState`: beschäftigt geht vor gesperrt, ohne `IsBusy` setzt `IsDisabled` weiter `disabled`. Im Kommentar steht der Bug: Der eigene Lauf in der Sperre des Aufrufers ergab `disabled` ohne Spinner.
- `src/Client/DesignSystem/Form.fs`: `LoadingCall` ist entfernt, `SubmitState.IsLoading` ebenso. `submitButton`, `submitButtonBlock`, `submitButtonWithIcon` und `submitButtonSecondary` zeigen ihren Aufruf über `BusyCall (isBusy, false)`. Damit läuft auch „Regel speichern“ (`Rules/View.fs:531`) über `IsBusy`.
- Von `IsLoading` auf `IsBusy` getauscht: die Aktion der Hinweisleiste (`Detail.fs`, „Erneut senden“ im Kassenbuch und im Tab Geld), „Speichern“ im Memo (`Detail.fs`), die drei Sammelaktionen (`MultiSelect.fs`), „Erneut senden“ des Prüfvermerks (`Ledger/View.fs:524`), „Fehlbetrag zuweisen“, „Holen“/„Abgeben“ und „Erneut senden“ der offenen Verschiebungen (`MovesView.fs`), „Fehlgeschlagene erneut senden“ (`TargetsView.fs`). Nur der Tausch; welcher Knopf im Tab Geld dreht, regelt budgeting-kyxjj (Rückmeldungen im Budget).

**Felder**
- `Input.AutoGrowTextarea` hat `ReadOnly` statt `Disabled`: `readOnly`, gedämpft wie `Input.text` (`opacity-60 cursor-default`), der Fokus bleibt. Einziger Aufrufer ist das Memo im Detail: Dort ist das Feld während des Speicherns `ReadOnly` und „Speichern“ `IsBusy`.
- `SplitEditor.LineProps.Disabled` heißt jetzt `Locked`, die Aufrufer sind nachgezogen (`Ledger/View.fs`, Panel und Sheet nutzen dieselbe Zeile, dazu die Styleguide-Demo). Beim Speichern sind Betrag und Memo `ReadOnly`. Das Ziel-Feld ist per `aria-disabled` gesperrt, gedämpft, ohne Hover, mit `preventDefault` auf `mousedown`, und ein Tipp öffnet keinen Picker. „Rest“ ist `Button.pillWhen` (Testid `split-rest-button-<i>`, Name „Rest“). „Speichern“ hat `KeepsFocus`.
- Ein abgelehntes Speichern im Split-Editor steht als `Feedback.sheetLine` mit Ton Fehler über „Speichern“, in Panel und Sheet (`SplitEditor.saveError`). `SplitEditor.saveErrorMessage` teilt den Satz aus dem Kassenbuch („Was: Grund“) in Aktion und Grund, aufgebaut wie „Nicht geändert“ im Sheet „Betrag“. Wortlaut nach §8: **„Aufteilung nicht gespeichert“** halbfett in Rot, dahinter der Grund des Servers (etwa „YNAB nicht erreichbar“). Kommt der Fehler aus dem Betrag-Weg, lautet die Aktion „Betrag nicht geändert“.

**Tests**
- `src/Tests/ButtonSizeTests.fs`: „Beschäftigt geht vor gesperrt, in allen vier Kombinationen“ ersetzt „IsLoading und IsDisabled setzen weiter disabled“ und den alten Einzeltest zu `IsBusy`. Rot belegt: Mit der alten Zeile `let busy = props.IsBusy && not props.IsDisabled` schlägt er fehl. Der Test zu `LoadingCall` ist mit dem Fall entfallen.
- `src/Tests/FeedbackDesignTests.fs`: zwei Fälle für `SplitEditor.saveErrorMessage` (mit Grund, ohne Grund).
- `scripts/ledger-memo.test.mjs`: `[fokus] Handy (412): Enter im Memo bei zurückgehaltener Antwort …`. `scripts/ledger-split-editor.test.mjs`: `[fokus] Handy (412): Tipp auf Speichern bei zurückgehaltener Antwort …`. Beide halten die Antwort per `page.route` zurück und prüfen `document.activeElement` während des Wartens und nach der Ablehnung, danach tippt der Test ohne neuen Tipp weiter. Rot belegt: Mit `disabled` am Feld (und ohne `KeepsFocus` an „Speichern“ im Split-Editor) schlagen beide bei „der Fokus bleibt …, solange die Antwort aussteht“ fehl.
- Layout-Sweep: Der Zustand `kassenbuch-aufteilen-speicherfehler` (Handy) zeigt die Zeile schon, mit `reach` auf die Zeile und `primary` auf „Speichern“. Nachgezogen ist nur der gesuchte Text, weil Aktion und Grund jetzt getrennte Spans sind.

**Styleguide und /styleguide**
- `standards/frontend/styleguide.md` §5: `*Loading` gestrichen, Vorrang von `IsBusy` vor `IsDisabled` beschrieben, `IsDisabled` als fremde Sperre, `KeepsFocus` auch für Memo und Split-Editor, `pill` auch in der Split-Zeile, `AutoGrowTextarea` mit `ReadOnly`, `Form.submitButton*` mit `IsBusy`.
- `/styleguide`: Die Beispiele mit `primaryLoading`/`secondaryLoading` sind durch `IsBusy` ersetzt. Dazu kommt ein Beispiel „gesperrt und beschäftigt“ (dreht). Die Notiz zum Split-Editor nennt die Pille, `ReadOnly`, `IsBusy`, `KeepsFocus` und `sheetLine`.

**Screenshots (Rest als Pille, für Romans Vergleich)**, Route `/styleguide`, Abschnitt 27 Split-Editor und „Pille neben einem Betragsfeld“, immer sichtbar:
- /private/tmp/claude-501/s/046190226256/scratchpad/shots/design-system-bh4kx/split-zeile-rest-pille-handy-412.png
- /private/tmp/claude-501/s/046190226256/scratchpad/shots/design-system-bh4kx/split-zeile-rest-pille-pc-1440.png
- /private/tmp/claude-501/s/046190226256/scratchpad/shots/design-system-bh4kx/minus-ausgleichen-pille-handy-412.png
- /private/tmp/claude-501/s/046190226256/scratchpad/shots/design-system-bh4kx/minus-ausgleichen-pille-pc-1440.png
Im Kassenbuch sieht man die Pille, wenn man im Detail einer Buchung „Aufteilen“ wählt (Panel am PC, Sheet am Handy).

**Vom Worker entschieden**
- „Rest“: vorher `Button.Secondary` Small mit `title` „Restbetrag einsetzen“, nachher `Button.pillWhen` mit `aria-label` „Rest“ und ohne `title`. Grund: `pillWhen` kennt kein `title`, und die Browser-Tests suchen den Knopf über den Namen „Rest“. `restButtonTitle` ist entfernt.
- Aktion und Grund der Ablehnung: Der Split-Editor teilt den vorhandenen Satz am ersten „: “. Den Zustand im Kassenbuch (`SaveError: string option`) wollte ich nicht umbauen, weil ledger-mmh7k (Kassenbuch-Client) parallel im Kassenbuch-Client arbeitet.
- Das Ziel-Feld nimmt nur im gesperrten Zustand per `preventDefault` den Fokus nicht. Frei bleibt es wie bisher.
- Die Umwege `not busy &&` in `Pause.fs:90` und `TargetFormCore.fs:463/468` bleiben stehen. Sie schaden nicht, und ihre .NET-Tests prüfen genau diese Ausgabe. Der Kommentar `SplitEditor.fs:242-243` und der Kommentar `Ledger/View.fs:2258` sind entfernt bzw. angepasst.

**Offen [human-eye]**
- Galaxy S25 Ultra: Die Tastatur bleibt offen, solange Memo („Fertig“) und Split („Speichern“) auf die Antwort warten.
- „Rest“ als Pille in der Split-Zeile neben der Pille in „Minus ausgleichen“ vergleichen (Screenshots oben).
- Prüfliste (b): `KeepsFocus` an „Speichern“ im Split-Editor.

**README-Delta**: `npm run check:readme-delta -- --bc design-system` endet mit Exit 0. „Ganz nachlesen“ meldet keine Einträge.

**Gate**: `VERIFY: PASS (dotnet 6283 grün, node 464 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`

**Für die Kann-Sammlung**
- design-system: `Pause.pauseButtonState` und `TargetFormCore.formSaveButton`/`formRemoveButton` rechnen `not busy &&` noch selbst heraus. Seit design-system-bh4kx (Vorrang von IsBusy) ist das überflüssig und könnte samt Tests vereinfacht werden.
- design-system: `Button.pillWhen` kennt keinen `title`.
