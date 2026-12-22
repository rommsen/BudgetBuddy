---
id: ledger-p2pgd
title: "Angefangene „Neue Buchung“ und Filter gehen beim Wechsel der Sicht still verloren"
status: done
type: bug
context: ledger
created: 2026-12-10
completed:
depends_on: [design-system-001-styleguide]
blocks: []
tags: [client, kassenbuch, bestandsreview]
related_adrs: [0087, 0053]
related_research: []
prior_art: [ledger-at63w, ledger-cnaz3, ledger-s1weh, ledger-k4d2r]
---

## Why
G1 aus dem Bestandsreview ledger vom 2026-12-10 (`.agentheim/knowledge/reviews/2026-12-10-ledger.md`), höchste
Schwere mittel. Zwei Übergänge im Kassenbuch-Client ändern still, was Roman eingegeben oder eingestellt hat. Beide am
2026-12-22 am Code geprüft, sie gelten noch.

## What

### 1. Angefangene „Neue Buchung“ (Entscheidung Roman 2026-12-22: nachfragen)
Am PC teilen sich Formular und Detail das Panel. Der Nachlauf in `Ledger.State.update` (`State.fs`, „Detail und
Formular teilen sich Panel und Sheet“) setzt `Capture = None`, sobald ein anderes Detail öffnet, und schützt nur
`Saving`. Betroffen ist jeder Weg, der ein Detail öffnet: Klick auf eine Zeile, Enter, Einzelauswahl, Sprung über die
Route (etwa eine Buchung aus dem Report).

Künftig: Ist etwas angefangen (`Capture.inputStarted`, dieselbe Regel wie bei „Neu laden“), öffnet das Detail nicht
sofort. BB fragt in einem Dialog:

- Titel „Angefangene Buchung verwerfen?“, Text „Deine Eingaben in „Neue Buchung“ gehen verloren.“
- „Weiter eingeben“ (links, Fokus beim Öffnen, auch Esc und Klick daneben): das Formular steht unverändert da, das
  Detail öffnet nicht.
- „Verwerfen“ (rot): das Formular schließt, das gewünschte Detail öffnet.

Ist nichts angefangen (nur Vorbelegung), schließt das Formular wie heute ohne Frage.

**Auswahl fragt nicht.** Das Ankreuzen einer Zeile (Kästchen, Taste) ist kein Wunsch, das Detail zu sehen. Mit
angefangenem Formular bleibt das Formular stehen, wie heute schon ab zwei gewählten Buchungen (`panelContentFor`).
Schließt das Formular danach und ist genau eine Buchung gewählt, zeigt das Panel ihr Detail.

**„n durchgehen“ fragt nicht.** `ReviewOpened` setzt heute ebenfalls `Capture = None`. Das Durchgehen ist eine andere
Seite; bei jedem anderen Seitenwechsel bleibt das Formular im Modell. Das gilt künftig auch hier: ein angefangenes
Formular steht nach der Rückkehr ins Kassenbuch wieder da. Der Nachlauf darf es während des Durchgehens nicht
schließen (die Karte liegt in `DetailFor`).

### 2. Filter beim Sprung ins Kassenbuch
`presetWith` (`State.fs`) lässt `IncludeDeleted` und `Sort` stehen. Es dient `presetQuickFilter` („Zu tun“ in der
Übersicht) und `presetFilters` („Im Kassenbuch zeigen“ im Report, budgeting-rp097). War „Gelöschte zeigen“ an, zeigt
„Lena“ aus der Übersicht gelöschte Buchungen mit und weicht vom Zähler ab; der Report-Sprung ebenso. Beide Wege bauen
künftig auf `clearAllFilters` auf und setzen danach nur ihre eigenen Filter.

### Nicht Teil dieser Task
- „Abbrechen“, ✕ und Esc am Formular verwerfen wie heute ohne Frage: das ist der ausdrückliche Weg zum Schließen.
- `PresetFilter` (Konto öffnen aus Übersicht oder Seitenleiste) lässt gesetzte Filter stehen, sie sind als Chips
  sichtbar.

## Acceptance criteria
- [ ] Regressionstest, vor dem Fix rot: mit angefangenem Formular (je ein Fall Betrag, Payee, Memo, selbst gewähltes
      Ziel) lässt das Öffnen eines Details das Formular mit denselben Werten stehen, `DetailFor` bleibt leer, die
      Frage ist offen. Geprüft für Klick auf eine Zeile, Enter und Sprung über die Route.
- [ ] „Verwerfen“ schließt das Formular und öffnet genau die gewünschte Buchung samt Historie; „Weiter eingeben“, Esc
      und Klick neben den Dialog schließen nur die Frage, Formular und Werte bleiben. Tests.
- [ ] Ohne Eingabe (nur Vorbelegung) öffnet das Detail sofort und ohne Frage; während „Buchung anlegen“ läuft, bleibt
      das Verhalten wie heute. Tests.
- [ ] Einzelauswahl mit angefangenem Formular: keine Frage, das Formular bleibt, die Buchung ist gewählt. Regressionstest,
      vor dem Fix rot. Nach dem Schließen des Formulars zeigt das Panel bei genau einer gewählten Buchung ihr Detail;
      Test.
- [ ] „n durchgehen“ mit angefangenem Formular: nach dem Durchgehen steht das Formular mit denselben Werten wieder im
      Kassenbuch, auch nachdem mehrere Karten gezeigt wurden. Regressionstest, vor dem Fix rot.
- [ ] Die Frage ist `Modal.confirmDanger` mit dem Text „Weiter eingeben“ statt „Abbrechen“ (Variante mit eigenem Text
      für den linken Knopf, Aussehen unverändert, im Styleguide §5 eingetragen). Der Fokus steht beim Öffnen auf „Weiter
      eingeben“ und geht danach in das Formular zurück. Solange die Frage offen ist, wirken die Tasten der Liste nicht
      (§7.8 Punkt 6). Ein Browser-Test `[fokus]`.
- [ ] Unter 1024 px liegt das Formular als Sheet über der Liste, von dort führt kein Weg zu einer Zeile. Kommt das Detail
      über die Route (Zurück im Browser), steht dieselbe Frage als `Modal` (Abweichung vom Muster „am Handy Sheet“:
      eine kurze Frage, der Fall ist selten).
- [ ] `presetQuickFilter` und `presetFilters` setzen `IncludeDeleted = false` und die Standardsortierung. Je ein
      Regressionstest, vor dem Fix rot: mit „Gelöschte zeigen“ und eigener Sortierung trägt die nächste Seitenanfrage
      (`buildPageQuery`) nach dem Sprung keins von beiden, die Chips zeigen nur den Filter des Sprungs.
- [ ] README ledger: **Buchung erfassen (Neue Buchung)** nennt die Frage, die Ausnahme bei der Auswahl und das
      Durchgehen; der Bullet zu „Zu tun“ und dem Report-Sprung nennt „alle übrigen Filter, Sortierung und „Gelöschte
      zeigen“ zurückgesetzt“.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Ablageort der Frage: ein Feld im Kassenbuch-Modell mit dem gewünschten Detail, etwa die zurückgestellte Nachricht.
  `updateCore` ist die Stelle vor dem Öffnen; der Nachlauf allein reicht nicht, dort ist `DetailFor` schon gesetzt und
  die Historie lädt.
- Keine Skizze: der Dialog ist ein vorhandener Baustein, die Seite ändert sich sonst nicht.
- Heimat der Tests: `src/Tests/LedgerCaptureClientTests.fs`, `LedgerReviewClientTests.fs`,
  `LedgerBackgroundRefreshTests.fs`.

## Outcome

**Neue Buchung.** Ist etwas angefangen, öffnet kein Detail mehr sofort. Klick auf eine Zeile, Enter und der Sprung über `#/ledger/entry/<id>` stellen die Frage „Angefangene Buchung verwerfen?“.

- Das gewünschte Detail wartet in `Model.CaptureQuestion` (`DetailFromList`, `DetailFromRoute`), Nachrichten `KeepCaptureInput`, `DiscardCaptureInput`, `FocusCaptureAmount` (`src/Client/Components/Ledger/Types.fs`, `State.fs`).
- Beim Sprung hält `PendingRouteEntry` die Route, bis die Frage beantwortet ist. „Weiter eingeben“ und Esc führen in die Liste (`#/ledger`), auch wenn das Budget auf die Rückkehr wartet (`src/Client/State.fs`).
- Der Fokus geht nach „Weiter eingeben“ in den Betrag, nicht in das zuletzt benutzte Feld.
- Ankreuzen fragt nicht, das Formular bleibt. Schließt es und ist genau eine Buchung gewählt, zeigt das Panel ihr Detail.
- `ReviewOpened` lässt „Neue Buchung“ im Modell, der Nachlauf schließt sie bei den Karten nicht. Nach dem Durchgehen führt „Zur Übersicht“ auf die Übersicht, dort steht das Formular wie bei jedem Seitenwechsel als Dialog oder Sheet.

**Filter.** `presetWith` baut auf `clearAllFilters` auf, „Zu tun“ und die Sprünge aus Report, Budget und Steckbrief setzen Sortierung und „Gelöschte zeigen“ zurück.

**Dialog.** Neu ist `Modal.confirmDangerWith` (`src/Client/DesignSystem/Modal.fs`, Styleguide §5 und Galerie Abschnitt 16): eigener Text und Fokus für den linken Knopf, Aussehen wie `confirmDanger`. Dazu zwei Schalter an `ModalProps`, beide sonst aus:

- `AboveSheet`: ein `Modal` liegt sonst mit `z-50` unter dem Sheet (`z-index` 60), die Frage wäre am Handy verdeckt.
- `CloseOnClickBeside`: `CloseOnBackdropClick` wirkt heute bei keinem `Modal`, weil der zentrierende Behälter über der Abdunklung liegt. Im Browser-Test war der Klick daneben zuerst wirkungslos. Bewusst nur für diese Frage gelöst: allgemein würde ein Klick neben „Neue Buchung“ auf der Übersicht den Entwurf verwerfen.

**Über den Wortlaut der Task hinaus**, beides mit Test:

- „+ Buchung“ überholt den Sprung zur gerade angelegten Buchung, sonst käme die Frage mitten im Tippen.
- Ankreuzen ohne Eingabe schließt das Formular jetzt und zeigt das Detail. Vorher blieb das leere Formular vor dem Detail stehen.

**Tests.** 16 Tests unter .NET, einer im Browser.

- Vor dem Fix rot gesehen, mit der alten `State.fs` samt leeren Nachrichten (14 rot): in `LedgerCaptureClientTests` „mit angefangenem Formular fragt jeder Weg …“ (Betrag, Payee, Memo, Ziel je mit Klick, Enter, Route), „„Verwerfen“ …“, „„Weiter eingeben“ und Esc …“, „solange die Frage offen ist, wirken die Tasten …“, „Einzelauswahl mit angefangenem Formular …“, „Einzelauswahl ohne Eingabe …“, „nach dem Schließen des Formulars …“, „nach einem gescheiterten Anlegen …“, „verlässt man das Kassenbuch …“, „ein neues „+ Buchung“ überholt …“; in `LedgerReviewClientTests` „… übersteht das Durchgehen über mehrere Karten“; in `LedgerPageTests` die beiden Filter-Sprünge und die Route.
- Intakt-Fälle, vorher und nachher grün: „ohne Eingabe öffnet jeder Weg …“ und „während „Buchung anlegen“ läuft …“.
- Browser `[fokus]` in `scripts/ledger-capture.test.mjs`: Knopf, Esc und Klick daneben. Er wurde erst nach dem Fix geschrieben und nicht gegen den alten Stand gefahren.
- Zusätzlich von Hand mit gemockter API bei 1440 und 412 px: Sprung über die Route, „Weiter eingeben“ bzw. Klick daneben, danach „Verwerfen“. Bilder: `/private/tmp/claude-501/s/095939580046/scratchpad/p2pgd/pc-frage.png`, `/private/tmp/claude-501/s/095939580046/scratchpad/p2pgd/handy-frage.png`.

**Gate:** `VERIFY: PASS`, Protokoll `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-p2pgd.gate.log`. Danach keine Datei geändert. Die Sweeps sind nicht gelaufen.

**README-Delta:** `check:readme-delta` Exit 0, keine Handänderungen. Ganz nachgelesen: *BuchungÜbernehmen* passt, *BuchungErfassen* passt. Der Satz zu „Im Kassenbuch zeigen“ in der budgeting-README passt weiter.

Kann-Sammlung design-system: `Modal.CloseOnBackdropClick` wirkt nicht (siehe oben); entfernen oder je Dialog entscheiden, die Galerie verspricht „Schließen über Button oder Backdrop“.

**Nachbesserung nach Verifier-FAIL (Conductor):** zwei weitere README-Einträge, **Fokuszeile (keyboardCursor)** (Enter fragt, das angefangene Formular bleibt im Panel) und **Sortierung im Client (Kassenbuch)** (auch die Sprünge setzen sie zurück), dazu der Kommentar an `Model.Sort` in `Types.fs`. `check:readme-delta` Exit 0. Das Gate oben lief vor der Kommentaränderung, das volle Gate folgt auf dem Endstand nach dem Review.

## Verifier note (iteration 1)
**REASONS:** README-Abgleich. (1) **Sortierung im Client (Kassenbuch)** nannte „Filter löschen“ als einzige Ausnahme, `presetWith` setzt die Sortierung jetzt auch bei den Sprüngen zurück; ebenso der Kommentar an `Model.Sort`. (2) **Fokuszeile (keyboardCursor)** sagte ohne Bedingung, dass Enter das Detail öffnet und das Panel bei genau einer gewählten Buchung ihr Detail zeigt.
**SUGGESTED_FIX:** zwei weitere `replace` im README-Delta, Kommentar korrigieren, `check:readme-delta` erneut.
**ITERATION_HINT:** likely-fixable
