---
id: budgeting-z3we7
title: "Pausieren in Targets anwenden: jede Zeile der Vorschau kann ihr Target für den Monat pausieren, die Zeile verschwindet danach"
status: backlog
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
