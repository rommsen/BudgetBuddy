---
id: budgeting-z3we7
title: "Pausieren in Targets anwenden: jede Zeile der Vorschau kann ihr Target für den Monat pausieren, die Zeile verschwindet danach"
status: done
type: feature
context: budgeting
created: 2026-12-01
completed:
depends_on: [design-system-001]
blocks: []
tags: [targets, pause, vorschau, design-system]
related_adrs: [0073, 0079, 0085]
related_research: []
prior_art: [budgeting-h2zfn, budgeting-m3x7f, budgeting-k7wmd, budgeting-t6p8z, budgeting-gvajj]
---

## Why
In der Vorschau von Targets anwenden sieht Roman Kategorien, deren Target er diesen Monat nicht erfüllen will. Abwählen
lässt die Zeile nur diesmal aus, danach steht der Fehlbetrag weiter als gelbes „fehlt“ da. Zum Pausieren muss er heute
die Vorschau schließen, die Kategorie öffnen, pausieren und Targets anwenden neu öffnen. Er will es dort entscheiden, wo
er den Fehlbetrag sieht.

## What
Vorlage ist die von Roman am 2026-12-01 freigegebene Skizze, Variante A (claude.ai-Artifact
https://claude.ai/artifact/TLZfY52CzEnxSZQQYYnmjQ, Kopie im Repo): `docs/ux/budget/skizze-pausieren/`. Dazu gehören
`Main.dc.html` (bedienbar), `Fehler.dc.html`, `AllePausiert.dc.html`, `Pc.dc.html`, die Screenshots
`pausieren-handy-laeuft-fehler.png`, `pausieren-handy-alle.png` und `pausieren-pc.png` und die Notizen „annahmen“ und
„abgleich“ in `canvas.json`. `VarianteB.dc.html` ist verworfen. BB heute zeigen `bb/bb-vorschau-handy.png` und
`bb/bb-vorschau-pc.png`.

- **Pausieren je Zeile:** Rechts in jeder Zeile steht ein Pause-Symbol mit dem `aria-label` „<Name> für <Monat>
  pausieren“, `<Monat>` ohne Jahr (`Dezember`). Es wirkt sofort über den bestehenden Endpoint `setTargetPause` mit
  `PauseTarget` (ADR 0079), Monat = `shown.Shown.Month`. Danach ist die Zeile verborgen. Summe und „Zu verteilen danach“
  rechnen ohne sie, die Häkchen der übrigen Zeilen bleiben. Der geladene Monat hinter dem Dialog übernimmt die Pause über
  `withPause`, Fehlt und Frei folgen.
- **Zeile über den Knöpfen:** „✓ <Name> für <Monat> pausiert“ mit der Aktion „Rückgängig“ rechts. Rückgängig ruft
  denselben Endpoint mit `LiftPause` für die zuletzt pausierte Kategorie. Die Zeile kehrt an ihren Platz zurück, mit
  ihrem Häkchen von vorher. Danach verschwindet die Zeile über den Knöpfen. Nach mehreren Pausen nennt sie die letzte,
  Rückgängig gilt nur dieser. Frühere Pausen bleiben bestehen und lassen sich im Inspektor aufheben.
- **Läuft:** Die Zeile ist gedämpft (`opacity-50`), das Symbol dreht, ihre Checkbox ist gesperrt. Anwenden, Rückgängig
  und die übrigen Pause-Symbole sind gesperrt (`aria-disabled`, nicht gedämpft). Abbrechen bleibt frei.
- **Fehlgeschlagen:** Die Zeile bleibt stehen. Darunter steht rot „Nicht pausiert: <Grund>.“ mit `role="alert"`, am
  Element und nicht als Toast. Die nächste Aktion im Dialog (Häkchen, Pausieren, Rückgängig) nimmt den Text weg.
- **Alle pausiert:** Statt der Zeilen steht „Alle Kategorien mit Fehlbetrag sind pausiert. Es gibt nichts anzuwenden.“,
  Summe 0,00, Anwenden gesperrt, die Zeile mit Rückgängig bleibt.
- **Bleibt wie heute** (Notiz „abgleich“): Titel, Häkchen je Zeile (alle gewählt), Name mit „…“ gekürzt, Betrag in Mono
  ohne €, Summe, „Zu verteilen danach“ (darf negativ sein), Abbrechen und Anwenden gleich breit und neutral, Anwenden
  ohne Wahl gesperrt, Hinweis „Stand hat sich geändert“, leere Vorschau, Laden, Fehler mit Wiederholen, Bericht nach dem
  Anwenden.
- **Server:** keine Änderung, kein neues Feld in `src/Shared` (kein Fixture-Risiko). Neu in Shared ist nur die reine
  Funktion `monthNameLabel` neben `monthLabel` (`src/Shared/Budgeting.fs:790`): „2026-12-01“ ergibt „Dezember“.

## Acceptance criteria
- [ ] Ein Tipp auf das Pause-Symbol der Zeile X schickt `setTargetPause` mit dem Monat der Vorschau und
      `{ CategoryId = X; Intent = PauseTarget }`. Rückgängig schickt `LiftPause` für die zuletzt pausierte Kategorie.
      Pausieren und Rückgängig tragen je eine eigene Befehls-Id, eine Wiederholung nach Status 0 dieselbe (Client-`update`
      und `BudgetCommandCmdTests.fs` nach Vorlage Zeile 77-103).
- [ ] Nach der Antwort ist die Zeile verborgen. Summe und „Zu verteilen danach“ sind ohne sie gerechnet, die Abwahl
      anderer Zeilen bleibt, und die Kategorie ist im geladenen Monat pausiert (Client-`update` unter .NET).
- [ ] Rückgängig bringt die Zeile an ihren Platz und mit ihrem früheren Häkchen zurück, auch wenn sie vorher abgewählt
      war. Danach steht keine Zeile über den Knöpfen. Nach zwei Pausen nennt die Zeile die zweite, Rückgängig hebt nur sie
      auf.
- [ ] Anwenden nach einem Pausieren sendet nur gewählte, nicht pausierte Zeilen. Handler-Test als intakte Gegenseite zu
      `TargetPauseTests.fs:282`: GIVEN eine Vorschau mit A und B, WHEN B wird pausiert und Übernehmen sendet nur A, THEN
      `Applied`, nur A geht nach YNAB, B steht in `skippedPaused`.
- [ ] Zustandsregel als Aufzählung aller Reihenfolgen durch das echte `update` (Doktrin Punkt 20, Vorbild `moveWays` in
      `MoveMoneyClientTests.fs:474` und `walkFrom` in `TargetPauseClientTests.fs:292`). Ereignisse: Pause A, Pause B,
      Antwort A ok, Antwort A Fehler, Abbruch A, Antwort B ok, Anwenden, Häkchen A, Schließen, Öffnen mit neuer Vorschau,
      Rückgängig, Antwort Aufheben ok, Antwort Aufheben Fehler, „Stand hat sich geändert“ als Antwort auf Anwenden. Das
      Orakel ist ein eigenes Testmodell `{ Open; Gen; PausedOnServer; Hidden; Excluded; Pending; Last; Applying }`. Je
      Schritt gilt: Solange eine Pause läuft, schicken Pausieren, Rückgängig und Anwenden nichts. Anwenden schickt genau
      Lines minus Excluded minus Hidden, mit Summe aus den Testbeträgen. Die sichtbaren Zeilen sind Lines minus Hidden.
      Die Zeile über den Knöpfen nennt `Last`. Am Ende entspricht die Pause im Monat `PausedOnServer`, und
      `PauseCall = PauseIdle`.
- [ ] Lehnt der Server ab, bleibt die Zeile stehen und darunter steht „Nicht pausiert: <Grund>.“ (`role="alert"`). Weder
      Toast noch Leiste werden gesendet.
- [ ] Bricht der Aufruf ab, steht unter der Zeile der Text aus `pauseCallLostText`, und der Monat wird still neu gelesen,
      wenn er gezeigt wird.
- [ ] Scheitert Rückgängig oder bricht es ab, bleibt die Zeile verborgen. Die Zeile über den Knöpfen wird rot: „Pause bei
      <Name> nicht aufgehoben:“ mit Grund (bei Abbruch „Ob die Pause aufgehoben ist, ist unklar: …“) und dem Knopf
      „Erneut“. Solange Aufheben läuft, steht dort `Tone.Running` „Pause bei <Name> wird aufgehoben …“ ohne Knopf.
- [ ] Wird der Dialog während einer Pause geschlossen, setzt die Antwort die Pause im Monat. Eine Ablehnung oder ein
      Abbruch meldet sich dann wie heute über die Zeile im Sheet oder die Leiste (`pauseRejectedAwayText`,
      `pauseCallLostText`). Eine Antwort einer früheren Öffnung (`TargetsPreviewGeneration`) ändert den Dialog nicht. Bis
      das globale `PauseRunning` endet, bleiben Pausieren und Anwenden in der neuen Vorschau gesperrt.
- [ ] Eine Pause aus dem Dialog sperrt den Pause-Knopf im Inspektor, bis die Antwort da ist. Eine laufende Pause aus dem
      Inspektor sperrt die Pause-Symbole im Dialog.
- [ ] Nach „Stand hat sich geändert“ bleiben Rückgängig und das frühere Häkchen der zuletzt pausierten Kategorie
      erhalten. Eine Kategorie, die die frische Vorschau wieder liefert, ist nicht mehr verborgen, und `LastPause` fällt
      weg, wenn es sie ist.
- [ ] Sind alle Zeilen pausiert, steht der Satz „Alle Kategorien mit Fehlbetrag sind pausiert. …“, Anwenden ist gesperrt
      und Rückgängig bleibt. Ohne jede Zeile steht weiter der heutige Satz „Keine Kategorie hat einen Fehlbetrag. …“
      (reine Funktion `previewEmptyText`).
- [ ] DS: `Icons.pause` (Pfad `M9 6v12M15 6v12`, Strich 2, runde Enden) und `Icons.spinnerArc` (Bogen
      `M12 3a9 9 0 1 0 9 9`, `animate-spin`, ohne Bewegung bei reduced-motion) mit `IconSize.Row` (20 px am Handy, 16 px
      ab md). Neu ist `Button.rowIconAction` mit den Zuständen Idle, Busy und Locked: am Handy 48×48 mit Radius 12, ab md
      32×32 mit Radius 8, Hover nur die Fläche `bg-surface-hover`, Fokusrand 2 px im Akzent nach innen. Busy setzt
      `aria-busy` und `aria-disabled`, der Fokus bleibt, das Label lautet „<Name> wird pausiert“. Dazu
      `Feedback.rowFailure` (`role="alert"`, `FontSizes.compact`, Fehlerfarbe, bricht um), `Feedback.sheetLineSlot`
      (immer gerendert, `min-h-12 md:min-h-10`, `aria-live="polite"` am Container, Schrift und Töne wie
      `Feedback.sheetLine`, also halbfett, siehe Abweichung 5) und `Input.checkboxNativeWhen`. Alle neuen Bausteine stehen
      auf der Route `/styleguide` (Abschnitte 3 Button, 11 Icons, 17a Feedback) und in `standards/frontend/styleguide.md`
      §5. In §7.13 kommt ein Satz dazu.
- [ ] Layout-Sweep (`scripts/layout-states.mjs`, nach `budget-targets-anwenden`, je `HANDY_WIDTH` und `PC_WIDTH`):
      `budget-targets-pausiert` (Zeile über den Knöpfen sichtbar), `budget-targets-pause-laeuft` (Route `setTargetPause`
      antwortet nie, warten auf `[data-testid="targets-line"][aria-busy="true"]`), `budget-targets-pause-fehler` (langer
      Grund, Umbruch statt Abschneiden), `budget-targets-alle-pausiert` (Vorschau mit einer Zeile, `LONG_CATEGORY`). Die
      Trefferfläche von 48 px am Handy und kein seitliches Scrollen misst der Sweep.
- [ ] Seite neben der Skizze verglichen, Abweichungen nur die genannten. Das Outcome enthält je Ansicht einen Screenshot
      von BB neben dem der Skizze: Handy normal mit Zeile über den Knöpfen, Handy läuft und Fehler, Handy alle pausiert,
      PC.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`. README-Delta mit `npm run check:readme-delta -- --bc budgeting` geprüft.

## Notes
- **Client-Zustand** (`Types.fs` vor `PreviewShown`):
  ```fsharp
  type PreviewPauseCall =
      | PreviewPauseIdle
      | PreviewPauseRunning of categoryId: System.Guid * intent: PauseIntent
      | PreviewPauseFailed of categoryId: System.Guid * intent: PauseIntent * message: string
  // PreviewShown bekommt dazu:
  //   Paused: Set<System.Guid>        im Dialog pausiert, verborgen; Excluded bleibt unberührt
  //   LastPause: TargetLine option    die ganze Zeile, damit Name und Zurückholen auch nach „Stand hat sich geändert“ gehen
  //   PauseCall: PreviewPauseCall
  ```
  - `Shown.Lines` behält alle Zeilen des Servers. `selectedPreview` filtert `Excluded` und `Paused` und rechnet über
    `previewWithLines`. `Skipped` nicht anfassen.
  - Ein Konstruktor `previewShownOf preview` ersetzt die rund 20 Literale `{ Shown = …; Changed = …; Excluded = … }` in den
    Tests (TargetsApplyClientTests, MoveMoneyClientTests:497 und :1742, MonthStartClientTests:336-417,
    BudgetHistoryClientTests:230, BudgetPageTests:766) und `Targets.fs:28`.
  - `applyApplied` bei `PreviewChanged`: `Excluded` mit (frische Ids ∪ Id von `LastPause`) schneiden, `Paused` minus
    frische Ids. `LastPause := None`, wenn die frische Vorschau sie enthält. Klappt danach ein Aufheben, kommt die
    gemerkte `TargetLine` zurück in `Shown.Lines`, falls sie fehlt. Ist sie veraltet, fängt das der Abgleich beim
    Anwenden ab.
- **Neues Modul** `src/Client/Components/Budget/TargetsPause.fs`, in `Client.fsproj` zwischen `Pause.fs` und `State.fs`.
  Darin rein: `startPreviewPause catId model`, `startPreviewLift model`, `applyPreviewPauseAnswered`,
  `applyPreviewPauseCallLost`, `previewRowState` (`RowIdle | RowRunning | RowLocked | RowFailed of text`),
  `previewPauseLabel`, `previewPauseBusyLabel`, `previewPauseLine` (Ton, Text, Act `UndoAct | RetryLiftAct | NoAct`),
  `previewEmptyText`, `canApplyPreview model shown = canApplyTargets shown && not (pauseBusy model) && canStartMove model`.
  Die View ruft nur diese Funktionen auf.
  - `startPreviewPause` sendet nur bei `PreviewReady`, wenn `shownMonth model = Some shown.Shown.Month`, kein
    Monatswechsel läuft, die Zeile in `Lines` und nicht in `Paused` steht, im Dialog nichts läuft und
    `pauseLocked model catId` falsch ist. Sie setzt `model.PauseCall = PauseRunning (cat, month, model.MonthGeneration)`.
    `model.Selected` wird nicht gebraucht.
  - Die Antwort setzt das globale `PauseCall` auf `PauseIdle`, nie auf `PauseRejected`, weil `syncPause` die Ablehnung
    sonst löschte. Bei Ok folgen `withPause` und `afterPauseAnswered … (pauseNeedsReread …)` wie heute. Den Dialog ändert
    die Antwort nur bei gleicher `TargetsPreviewGeneration` und `PreviewReady`.
  - Antwortet Pausieren mit `None`, steht das wie eine Ablehnung unter der Zeile („Nicht pausiert.“). Antwortet Aufheben
    mit `Some`, steht ein Fehler in der Zeile über den Knöpfen.
  - Weil `Targets.fs` vor `Pause.fs` übersetzt wird, prüft `confirmTargets` direkt auf `PauseRunning _`, oder `pauseBusy`
    zieht nach `Month.fs`. `toggleTargetLine` sperrt die laufende Zeile.
- **Neue Msgs:** `PausePreviewLine of Guid`, `UndoPreviewPause` (auch für „Erneut“),
  `PreviewPauseAnswered of generation * month * categoryId * intent * Result<PauseSource option, string>` und
  `PreviewPauseCallLost of generation * month * categoryId * intent * message`. In `routeOf` alle vier als
  `MsgRoute.Free`, nicht in `endsSheetLine`. `pauseCmdWith` (`State.fs:217`) wird zu
  `pauseCallCmdWith call onAnswer onLost` verallgemeinert, `pauseCmdWith` und `previewPauseCmdWith` werden dünne Hüllen
  darum. `Client.Api` steht nur hinter Lambdas.
- **Markup der Zeile** (ersetzt den `Html.label` in `TargetsView.fs:30-40`): ein äußeres `div` mit
  `data-testid="targets-line"`, bei Lauf `aria-busy` und `opacity-50`. Darin eine Zeile mit dem `label` (Checkbox und
  Name, schaltet) und daneben, außerhalb des `label`, Betrag und `Button.rowIconAction`, sonst schaltet der Tipp die
  Checkbox. Bei Fehler folgt darunter `Feedback.rowFailure` mit Einzug unter dem Namen (`pl-[30px] md:pl-7`). Ein roher
  `Html.button` im View ist verboten (`TargetsApplyClientTests.fs:293`).
- **Neue Testdatei** `src/Tests/TargetsPreviewPauseClientTests.fs` mit den Kriterien oben als deutsche Sätze.
  `monthNameLabel` testen neben `monthLabel` (`BudgetPageTests.fs:269`). Kein Test für Klassen, Größen, Icon-Pfade oder
  Satzkonstanten (Punkt 6). Kein Browser-Test für Logik, kein `[flow:…]`: `targets-anwenden` steht schon in `FLOWS`
  (`scripts/browser-usage.mjs:102`), und die Sweep-Zustände klicken den echten Knopf. Die Sweep-Mocks laufen mit
  CURRENT = November, das Label heißt dort „… für November pausieren“. Ob `primary` mit gesperrtem Anwenden im Zustand
  alle pausiert durchgeht, beim Bau prüfen, sonst `primary: null`.
- **Bewusste Abweichungen von der Skizze:**
  1. Die Beschriftungen „LÄUFT“ und „FEHLGESCHLAGEN“ in `Fehler.dc.html` (Klasse `.lab`) erklären nur die Zustände der
     Skizze und werden nicht gebaut.
  2. Das laufende Symbol bleibt ein `button` mit `aria-busy` und `aria-disabled`. Die Skizze nutzt dort ein `span`, das
     ließe den Fokus fallen.
  3. Trefferfläche 48 px am Handy statt 44 px aus der ersten Annahme, wie von Roman freigegeben und nach Styleguide.
  4. Die Zustände „Aufheben läuft“ und „Aufheben fehlgeschlagen“ zeigt die Skizze nicht. Sie folgen §7.13 (Running- und
     Error-Ton am selben Platz).
  5. Der Text der Zeile über den Knöpfen ist halbfett wie `Feedback.sheetLine`, nicht normal wie in der Skizze.
     Entscheidung von Roman (2026-12-02): gleiche Schrift wie die übrigen Bestätigungen in BB.
- **README-Delta budgeting** (aus dem RESULT-Block, vor der Integration mit `npm run check:readme-delta` prüfen):
  - **Vorschau**: Nach „… in BB deaktivierte auch nicht (budgeting-t7dka).“ kommt dazu: „Jede Zeile trägt ein
    Pause-Symbol (budgeting-z3we7): es pausiert das Target der Kategorie sofort für den Monat der Vorschau
    (`setTargetPause`, `PauseTarget`), die Zeile verschwindet, Summe und Zu verteilen danach folgen, die Abwahl der übrigen
    bleibt; darüber steht „✓ <Name> für <Monat> pausiert · Rückgängig“. Sind alle Zeilen pausiert, steht „Alle Kategorien
    mit Fehlbetrag sind pausiert. Es gibt nichts anzuwenden.“; ein Fehler beim Pausieren steht an der Zeile.“ Hinter
    „abgewählte oder neu hinzugekommene Zeilen zählen dabei nicht“ kommt „, ebenso eine in der Vorschau pausierte“.
  - **Pausiert**: Ergänzung „Pausieren geht außerdem über das Pause-Symbol je Zeile der Vorschau von Targets anwenden
    (budgeting-z3we7).“
  - **TargetPausieren** (Key commands): „… ergibt „Stand hat sich geändert“, wenn die pausierte Kategorie noch als
    gewählte Zeile gesendet wird. Pausieren aus der Vorschau nimmt die Zeile heraus und löst es nicht aus.“ Achtung,
    Prüfung 7: der Begriff steht auch in **Vorschau**.
  - Neu ist **Rückgängig (Pause in der Vorschau)**: „Die Aktion in der Zeile „✓ <Name> für <Monat> pausiert“ im Dialog
    Targets anwenden hebt die Pause mit `LiftPause` auf; die Zeile kehrt an ihren Platz zurück, mit dem Häkchen von
    vorher, die Zeile über den Knöpfen verschwindet. Nach mehreren Pausen gilt sie nur der letzten.“
  - **Rückgängig (Verschiebung)** und Key events bleiben unverändert. **Zeile im Sheet** wird nicht gedehnt, die neue
    Zeile gehört zum Dialog.
- **Nicht in dieser Task:** Pausieren in vergangenen Monaten bleibt gesperrt. Roman hat es am 2026-12-01 für unnötig
  erklärt (budgeting-pb4wf).
- Kein ADR nötig: ADR 0073, 0079 und 0085 Punkt 2 decken den Fall, die Präzisierung steht im README-Delta.

## Verifier note (iteration 1)

**REASONS:**
- standards/frontend/styleguide.md §7.13 (um Zeile 755-765 im Worktree): der neue Absatz „**Aktion an einer Zeile in einem Dialog** (… budgeting-z3we7)“ steht mitten im bestehenden Absatz „**Gelöschtes in einer Liste**“, zwischen „Die Zeile trägt keine Nummer, … (Tab „Regeln“, categorization-t6j00).“ und dessen Fortsetzung „Im Kassenbuch steht sie nach „Buchung löschen“ am Platz der Buchung, … (`Feedback.removedRowUnnamed`). Steht die Buchung nicht in der geladenen Liste, meldet die Leiste bzw. am PC der Toast (ledger-k68sd).“ (vergleiche `git show HEAD~1:standards/frontend/styleguide.md`, Zeilen 755-761). Die ledger-k68sd-Regel liest sich jetzt als Teil des neuen Absatzes, und „Gelöschtes in einer Liste“ hat seine Kassenbuch-Regel verloren.
- Alles andere bestanden: `./verify.sh` mit `VERIFY: PASS` (dotnet 5738, node 360), README_DELTA-Gate Exit 0, jedes Kriterium mit Test oder Sweep-Zustand, Screenshots passen zur Skizze bis auf die genannten Abweichungen, ADR 0073, 0079, 0085 eingehalten.

**SUGGESTED_FIX:** In §7.13 den neuen Absatz „Aktion an einer Zeile in einem Dialog“ hinter die drei ledger-k68sd-Fortsetzungszeilen („Im Kassenbuch steht sie nach …“ bis „(ledger-k68sd).“) verschieben, direkt vor „**Bestätigung am Feld im Detail**“. „Gelöschtes in einer Liste“ bleibt wie vorher. Danach `./verify.sh` neu.

**ITERATION_HINT:** likely-fixable

## Outcome

Jede Zeile der Vorschau Targets anwenden trägt ein Pause-Symbol. Ein Tipp pausiert das Target der Kategorie sofort für den Monat der Vorschau über den bestehenden Endpoint `setTargetPause` (`PauseTarget`), die Zeile verschwindet, Summe und „Zu verteilen danach“ folgen, die Häkchen der übrigen bleiben. Über den Knöpfen steht „✓ <Name> für <Monat> pausiert“ mit „Rückgängig“ (`LiftPause`). Server und `src/Shared`-Records sind unverändert, kein Fixture-Risiko; neu in Shared ist nur `monthNameLabel`. `./verify.sh` im Worktree: `VERIFY: PASS` (dotnet 5738 grün, 16 opt-in übersprungen, node 360 grün, Build und beide Wächter grün). `npm run check:readme-delta -- --bc budgeting` endet mit Exit 0, „ganz nachlesen“: keine Einträge.

**Client-Zustand** (`src/Client/Components/Budget/Types.fs`): `PreviewPauseCall` (`PreviewPauseIdle | PreviewPauseRunning | PreviewPauseFailed`), `PreviewShown` hat `Paused`, `LastPause` (ganze `TargetLine`) und `PauseCall`. Neue Msgs `PausePreviewLine`, `UndoPreviewPause` (auch „Erneut“), `PreviewPauseAnswered` und `PreviewPauseCallLost` mit Öffnung (`TargetsPreviewGeneration`), Monat, Kategorie und Absicht; in `routeOf` alle `Free`, nicht in `endsSheetLine`.

**Neues Modul** `src/Client/Components/Budget/TargetsPause.fs` (zwischen `Pause.fs` und `TargetEdit.fs`), rein: `startPreviewPause`, `startPreviewLift`, `previewPauseLocked`, `previewAnswerInDialog`, `applyPreviewPauseAnswered`, `applyPreviewPauseCallLost`, `previewRowState`, `previewPauseLabel`, `previewPauseBusyLabel`, `previewPauseLine`, `previewEmptyText`, `canApplyPreview`. Ein Aufruf aus dem Dialog setzt auch das globale `PauseCall = PauseRunning`, so ist der Pause-Knopf im Inspektor gesperrt, und eine laufende Pause aus dem Inspektor sperrt die Symbole (`pauseLocked`). Die Antwort setzt das globale `PauseCall` auf `PauseIdle`, nie auf `PauseRejected`; bei `Ok` folgen `withPause` und `afterPauseAnswered` mit `pauseNeedsReread` wie im Inspektor. Den Dialog ändert sie nur bei gleicher Öffnung und laufendem Aufruf. Steht der Dialog nicht mehr, gehen Ablehnung und Abbruch wie heute in die Zeile im Sheet oder die Leiste (`pauseRejectedAwayText`, `pauseCallLostText`). Pausieren mit Antwort `None` steht als „Nicht pausiert.“ an der Zeile, Aufheben mit Antwort `Some` als Fehler „Die Pause besteht weiter.“ über den Knöpfen.

**Targets.fs**: `previewShownOf` ersetzt die Literale (Targets.fs und 21 Stellen in fünf Testdateien), `visiblePreviewLines`, `selectedPreview` filtert `Excluded` und `Paused`, `toggleTargetLine` sperrt die laufende Zeile und nimmt eine Fehlermeldung weg, `confirmTargets` sendet nicht, solange irgendeine Pause läuft (`pauseCallRunning`, weil `Pause.fs` später übersetzt wird). `applyApplied` bei `PreviewChanged`: `Excluded` geschnitten mit frischen Ids und der Id von `LastPause`, `Paused` minus frische Ids, `LastPause` fällt weg, wenn die frische Vorschau sie liefert. Klappt danach ein Aufheben, kommt die gemerkte Zeile zurück in `Shown.Lines`.

**State.fs**: `pauseCmdWith` verallgemeinert zu `pauseCallCmdWith call onAnswer onLost`, `pauseCmdWith` und das neue `previewPauseCmdWith` sind Hüllen darum; `Client.Api` nur hinter Lambdas. Jeder Aufruf geht über `Retry.command`, also eine eigene Befehls-Id je Pausieren und je Rückgängig, die Wiederholung nach Status 0 mit derselben.

**View** (`TargetsView.fs`): Zeile als `div` mit `data-testid="targets-line"`, darin das `label` mit Checkbox und Name, außerhalb davon Betrag und `Button.rowIconAction`; bei Lauf `aria-busy` und `opacity-50`, Checkbox `Input.checkboxNativeWhen` gesperrt; bei Fehler `Feedback.rowFailure` mit Einzug `pl-[30px] md:pl-7`. Über den Knöpfen `Feedback.sheetLineSlot` (immer gerendert). Anwenden folgt `canApplyPreview`. Leerer Satz aus `previewEmptyText`.

**DS** (alle auf `/styleguide` in den Abschnitten 3, 11 und 17a und in `standards/frontend/styleguide.md` §5, dazu ein Absatz in §7.13): `Icons.pause`, `Icons.spinnerArc` (`motion-reduce:animate-none`), Größe `IconSize.Row`; `Button.rowIconAction` mit `RowIconIdle | RowIconBusy | RowIconLocked` (Fokusrand nach innen über `.row-icon-action` in `styles.css`, weil Tailwind-Utilities gegen `*:focus-visible` verlieren); `Feedback.sheetLineSlot` (Knopf sperrbar, intern `sheetLineLockable` und `actButtonLockable`, die bestehenden Bausteine unverändert) und `Feedback.rowFailure`; `Input.checkboxNativeWhen` (mit `shrink-0`).

**Befund beim Bau, behoben**: Das Pause-Symbol ragt wie in der Skizze über den Zeilenrand (`-mr-3 md:-mr-1.5`). Bekam es nach dem Tipp den Fokus, scrollte die Liste (`overflow-y-auto`) 12 px seitlich und schnitt die Checkboxen ab. Die Liste reicht jetzt um dasselbe Maß weiter (`-mr-3 pr-3 md:-mr-1.5 md:pr-1.5`). Gesehen nur im Screenshot; der Sweep misst seitliches Scrollen nur am Dokument (siehe Kann-Sammlung).

**Tests (22 neu)**:
- `src/Tests/TargetsPreviewPauseClientTests.fs` (18, Client-`update` unter .NET): Auftrag für Pausieren und Rückgängig, Zeile verborgen mit Summe, Zu verteilen danach, Abwahl und Pause im Monat, Rückgängig mit früherem Häkchen, zwei Pausen, Anwenden ohne pausierte Zeile, Ablehnung an der Zeile ohne Toast, „Nicht pausiert.“, Abbruch mit `pauseCallLostText` und stillem Neu-Lesen, Aufheben läuft, scheitert und bricht ab, Dialog geschlossen, frühere Öffnung, gegenseitige Sperre mit dem Inspektor, „Stand hat sich geändert“, alle pausiert und leere Vorschau, Labels. Dazu die Aufzählung aller Reihenfolgen bis Tiefe 6 nach Doktrin Punkt 20 über die 14 Ereignisse der Task mit eigenem Orakel `{ Open; Gen; PausedOnServer; Hidden; Excluded; Pending; Last; Applying; Lines }` (`Lines` kommt dazu, weil „Stand hat sich geändert“ nur nicht pausierte Kategorien liefert). Je Schritt: Pausieren, Rückgängig und Anwenden senden nur ohne laufende Pause, Anwenden schickt genau Lines minus Excluded minus Hidden mit Summe aus den Testbeträgen, sichtbare Zeilen sind Lines minus Hidden, die Zeile über den Knöpfen nennt `Last`, die Pause im Monat entspricht `PausedOnServer`, `PauseCall = PauseIdle` genau ohne laufenden Aufruf.
- `src/Tests/BudgetCommandCmdTests.fs` (+2): Pausieren und Rückgängig aus der Vorschau je mit eigener Befehls-Id, Wiederholung nach Status 0 mit derselben; Abbruch im zweiten Versuch als `PreviewPauseCallLost`.
- `src/Tests/TargetPauseTests.fs` (+1, Handler mit In-Memory-SQLite, intakte Gegenseite zum Fall „Eine Pause zwischen Vorschau und Übernehmen ergibt PreviewChanged“): A und B in der Vorschau, B pausiert, Übernehmen sendet nur A: `Applied`, nur A geht nach YNAB, B steht in `skippedPaused`.
- `src/Tests/BudgetPageTests.fs` (+1): `monthNameLabel` neben `monthLabel`.
- Gegenprobe, je Mutante einzeln gesetzt, gebaut und zurückgenommen, alle rot in der neuen Testdatei: `confirmTargets` ohne Pause-Sperre (1 rot), `applyApplied` behält `LastPause` (1), `startPreviewPause` ohne `previewPauseLocked` (3), `selectedPreview` ohne `Paused`-Filter (4), Antwort ändert den Dialog ohne `previewAnswerInDialog` (2), `toggleTargetLine` ohne Sperre der laufenden Zeile (1). Die Aussage gilt nur für diese sechs Mutanten.
- Kein Browser-Test, kein `[flow:…]`. Layout-Sweep (`scripts/layout-states.mjs`, nach `budget-targets-anwenden`, je 412 und 1440 px): `budget-targets-pausiert`, `budget-targets-pause-laeuft` (Antwort kommt nie, wartet auf `aria-busy`), `budget-targets-pause-fehler` (langer Grund bricht um), `budget-targets-alle-pausiert` (eine Zeile mit `LONG_CATEGORY`, `primary: null`, weil Anwenden dort gesperrt ist). Der Sweep tippt das echte Symbol; Trefferfläche 48 px und kein seitliches Scrollen bestehen.

**Seite neben der Skizze verglichen** (Screenshots mit gemockten Beträgen der Skizze, `docs/ux/budget/skizze-pausieren/ist/`, je mit dem Read-Tool neben das Bild der Skizze gelegt; der Mock-Monat ist November statt Dezember, die Reihenfolge alphabetisch, weil die Mock-Kategorien nicht in der Kategorie-Reihenfolge stehen):
- Handy normal, `ist/skizze-normal-412.png` neben `Main.dc.html` (bedienbare Skizze, Zustand nach dem Pausieren von Kleidung): Zeilen mit Checkbox, Name gekürzt mit „…“, Betrag in Mono ohne €, Pause-Symbol rechts auf der Kante, Kleidung verborgen, Summe 835,00 und Zu verteilen danach 65,00, darüber „✓ Kleidung für November pausiert“ mit „Rückgängig“ im Akzent, zwei gleich breite neutrale Knöpfe. Abweichung 5: Text halbfett. Schrift und Zeilenhöhe wie BB heute (14 px, 48 px), die Skizze zeigt 16 px.
- Handy läuft, `ist/skizze-laeuft-fehler-412.png` neben `pausieren-handy-laeuft-fehler.png`: Kleidung gedämpft, Checkbox gesperrt, Bogen dreht, Anwenden gesperrt, die übrigen Symbole unverändert hell. Handy Fehler, `ist/budget-targets-pause-fehler-412.png`: Zeile bleibt, darunter rot „Nicht pausiert: <Grund>.“ mit Einzug unter dem Namen, bricht um. Abweichung 1: keine Beschriftungen „LÄUFT“ und „FEHLGESCHLAGEN“; beide Zustände stehen in BB nicht zugleich, weil der nächste Tipp den Fehlertext wegnimmt (Kriterium „Die nächste Aktion im Dialog … nimmt den Text weg“).
- Handy alle pausiert, `ist/skizze-alle-412.png` neben `pausieren-handy-alle.png`: Satz „Alle Kategorien mit Fehlbetrag sind pausiert. Es gibt nichts anzuwenden.“, Summe 0,00, Zu verteilen danach 900,00, „✓ Handy für November pausiert · Rückgängig“, Anwenden gesperrt.
- PC, `ist/skizze-normal-1440.png` neben `pausieren-pc.png`: Dialog mit fünf Zeilen, Auto Rücklage abgewählt, Symbol 32 px, Summe 715,00, Zu verteilen danach 185,00, Zeile über den Knöpfen und Knöpfe wie die Skizze. Abweichungen nur die genannten (5: halbfett; Breite und Rahmen des Dialogs sind die heutigen von `Modal`).

**Auslegungen**: Pausieren hält dieselbe globale Sperre wie im Inspektor; solange es läuft, sperrt `pauseWaitHint` im Inspektor andere Kategorien mit „Wartet, bis die Pause bei <Name> gespeichert ist.“. Eine Häkchen-Aktion nimmt auch die rote Zeile eines gescheiterten Aufhebens weg, danach steht wieder „✓ … pausiert · Rückgängig“. Der Abbruch eines Aufhebens sagt „Ob die Pause aufgehoben ist, ist unklar: <Grund>.“ und verspricht das Neu-Lesen nur, wenn es passiert (wie `pauseCallLostText`). Anwenden bleibt über `Button.view` `IsDisabled` gesperrt wie bisher ohne Auswahl.

**Iteration 2 (Verifier-FAIL, behoben)**: In `standards/frontend/styleguide.md` §7.13 stand der neue Absatz „Aktion an einer Zeile in einem Dialog“ mitten im Absatz „Gelöschtes in einer Liste“. Er steht jetzt direkt vor „**Bestätigung am Feld im Detail**“. `git diff HEAD~1 -- standards/frontend/styleguide.md` zeigt in §7.13 nur noch die vier eingefügten Zeilen, „Gelöschtes in einer Liste“ steht wörtlich wie vorher; sonst nur die Zeilen Button, Input, Feedback und Icons in §5 aus Iteration 1. Kein Code und kein Test geändert (TESTS_ADDED nennt die 22 Tests der Task aus Iteration 1). `./verify.sh`: `VERIFY: PASS` (dotnet 5738 grün, 16 opt-in übersprungen, node 360 grün).

**Kann-Sammlung budgeting**:
- Invariante 10 im Zustand `budget-targets-pause-laeuft`: die laufende Zeile ist nach der Skizze `opacity-50`, Name und Betrag haben 4,41:1; Ausnahme auf genau diese zwei Texte verengt, beide Breiten.
- Der Layout-Sweep misst seitliches Scrollen nur am Dokument, nicht in einem inneren Scrollbereich (Fund oben, Liste der Vorschau).
