# Bestandsreview budgeting, 2026-12-05

Lauf: `/architecture-review budgeting`, Stand `main` 3eb38bae. Letztes Bestandsreview des BC am 2026-11-07, seitdem 32 erledigte Tasks.
Agents: review-backend (security, semantik Server), review-frontend (semantik Client), review-tests, review-design.
Code: 201 Dateien aus den Commits der erledigten Tasks.
ADRs: die im BC-INDEX gelisteten und die mit `scope: global`, 31 gültige.

Befunde: hoch 1, mittel 27, niedrig 29 (57). Der hohe ist am Code nachgelesen und bestätigt. Neun Rohbefunde ohne Regel
aus Rule, standards, README oder ADR sind verworfen (stille Rückfälle ohne Log in `Categories.fs:328`,
`QueryHandlers.fs:69`, `YnabClient.fs:313`, neuer `HttpClient` je PATCH in `YnabClient.fs:469`, doppelte Helfer in
`ReferenceWorker.fs:106`, `Pause.fs:42` und `State.fs:641`, ungenutztes `previewDetailText` in `Month.fs:537`,
Nachrichtennamen `Load…` in `Types.fs:520`).

Security: Die Grenzen unter `/bot/` sind eingehalten (Drosselung vor Token, Token vor Sperrschalter, fremde Pfade per
`skipPipeline`). Über die Budget- und Kategorie-Endpoints erreichen keine Secrets den Client. Beträge gehen als
JSON-Zahl zu YNAB. `Domain.fs`, `Assignments.fs` und `TargetRules.fs` lesen keine Uhr und machen kein I/O.

## G1 Minus ausgleichen: Sheet überlebt den Monatswechsel und verliert Antworten (hoch, 4 Befunde, budgeting)

Task: budgeting-vk926

Das Sheet hängt an seinem Monat, die Seite rechnet aber mit dem gezeigten Monat. Rückt der gezeigte Monat weiter oder
schließt das Sheet während eines Aufrufs, passen Rechnung, Auftrag und Rückmeldung nicht mehr zusammen.

- src/Client/Components/Budget/State.fs:504 | ADR 0104 (Ausgleichen an den Monat des Sheets), .claude/rules/elmish-state.md (Zustand nur gültig in einer Kombination) | hoch | `closesBalance` schließt das Sheet bei `SelectMonth`, aber nicht, wenn `FrameRefreshed` (State.fs:588) den gezeigten Monat weiterrückt (Seite offen über den Monatsersten). Danach rechnet `Balance.update` mit `ctx.Month` (neuer Monat), `Submit` (Balance.fs:507) schickt den Auftrag an `sheet.Month` (alter Monat): Beträge aus dem neuen Monat werden im alten zurückgenommen. Das Sheet schließen, sobald `shownMonth` nicht mehr `sheet.Month` ist, und in `Balance.input` nur arbeiten, wenn `month.Month = sheet.Month`.
- src/Client/Components/Budget/Balance.fs:527 | ADR 0098 (jede Rückmeldung hat einen festen Platz, Fehler bleiben bis zur nächsten Aktion) | mittel | `Close` und jedes `closesBalance` schließen das Sheet auch während `BalanceSending`. Die Antwort fällt in `discarded` (Balance.fs:407-415) und bringt nur `MonthStale`: Ablehnung, Abbruch oder gescheiterte Zeilen mit „Erneut senden“ erscheinen nirgends. Schließen sperren, solange `Call <> BalanceIdle`, oder die verworfene Antwort als `ShowLine` in die Leiste geben.
- src/Client/Components/Budget/State.fs:689 | standards/frontend/overview.md „Gelerntes“ (späte Antworten) | niedrig | `recentCmd` startet aus `OpenPicker`, `OpenBalance` und `BalanceFromOverview`, `RecentCounterpartsLoaded` trägt keine Generation; eine ältere Antwort kann eine neuere überschreiben. Lese-Nummer mitgeben wie `MonthStartCheckGeneration`.
- src/Client/Components/Budget/Moves.fs:726 | .claude/rules/elmish-state.md (jede Failure wird angezeigt) | niedrig | `RecentCounterparts = Failure` wird still zu einer leeren Liste, auch im Sheet (`balanceContext`, State.fs:488). Den Ausfall als kurzen Satz zeigen oder die Ausnahme in der README festhalten.

## G2 Kategorien an der Server-Grenze: Bob sieht deaktivierte, Ids ungeprüft, Übernahme rechnet den Monat in UTC (mittel, 4 Befunde, budgeting, ledger)

Task: budgeting-wyhhr

Die Kategorienverwaltung (ADR 0088) kam nach Bob und nach den ersten Budget-Endpoints. Mehrere Stellen kennen ihre Regeln nicht.

- src/Server/Ledger/Bot/Domain.fs:96 | ADR 0088 Punkt 2 und Nachtrag 2026-11-20 („Wirksam deaktiviert … gilt überall“) | mittel | `selectableBotCategories` filtert nur interne und versteckte Kategorien; `/bot/categories` (BotApi.fs:499) und `resolveBotCategory` bieten Bob in BB deaktivierte Kategorien und Kategorien deaktivierter Gruppen an. `effectiveDeactivated` aus dem Layout ebenfalls herausfiltern.
- src/Server/Api.fs:1996 | standards/backend/overview.md „Konventionen“ (Validierung an der API-Grenze) | mittel | `retryTargetToYnab` prüft die Kategorie-Id nicht; bei `Guid.Empty` oder unbekannter Kategorie meldet `retryTargetWriteWith` `Ok ()`, also „in YNAB“. Leere und unbekannte Ids an der Grenze ablehnen.
- src/Server/Api.fs:2092 | standards/backend/overview.md „Konventionen“, .claude/rules/semantic-messaging.md | mittel | `setCategoryActive` ruft `Categories.setCategoryActiveWith` ohne Prüfung, während `setCategoryGroupActive` (Api.fs:2104) `validateCategoryGroupActiveSave` nutzt. Ein `validateCategoryActiveSave` ergänzen, damit keine Layout-Zeile für `Guid.Empty` entsteht.
- src/Server/Budgeting/CommandHandlers.fs:265 | README budgeting, Budget-Seite („Der laufende Monat ist der Monat des Berliner Kalendertags“), .claude/rules/domain-purity.md | mittel | `takeOverIfAwaited` bestimmt „vergangen“ über `monthKeyOf now` in UTC statt über den Berliner Monat. Den laufenden Berliner Monat als Parameter hineingeben wie bei `setTargetPause` und `changeTarget`.

## G3 Rückmeldungen im Budget: Knöpfe verlieren den Fokus, Ablehnungen am falschen Platz, Farben uneinheitlich (mittel, 5 Befunde, budgeting)

Task: budgeting-kyxjj

„Minus ausgleichen“ (BalanceView.fs) hält das Muster des Styleguides, die älteren Ansichten nicht. Am Handy schließt
dadurch die Tastatur beim Senden.

- src/Client/Components/Budget/MovesView.fs:174 | standards/frontend/styleguide.md §5 Button (`IsBusy`, `KeepsFocus`) | mittel | „Fehlbetrag zuweisen“ hat `KeepsFocus`, setzt aber mit `IsLoading` `disabled`; der Fokus fällt auf `body`, am Handy schließt die Tastatur. Gleich bei MovesView.fs:335 (Verschieben), MovesView.fs:387 (Erneut senden) und TargetsView.fs:312. Überall `IsBusy` wie in PauseView.fs:37 und BalanceView.fs:231.
- src/Client/Components/Budget/CategoriesView.fs:312 | standards/frontend/styleguide.md §5 Input (`ReadOnly` solange ein Speichern läuft) | mittel | Das Feld Name ist während des Speicherns `Disabled`, Fokus und Tastatur gehen verloren. `ReadOnly = form.IsSaving` wie in TargetFormView.fs:276.
- src/Client/Components/Budget/MovesView.fs:357 | standards/frontend/styleguide.md §7.13 Platz 2 (`Feedback.sheetLine` über dem Hauptknopf) | mittel | Eine abgelehnte Verschiebung steht als `ErrorDisplay.cardCompact` unter dem Knopf, ebenso PauseView.fs:77 und TargetFormView.fs:385. Als `LineError` in die Zeile über dem Hauptknopf.
- src/Client/Components/Budget/TargetsView.fs:299 | standards/frontend/styleguide.md §5 ErrorDisplay (`inlineAttention`) und §7.13 | mittel | „Ob etwas geschrieben wurde, ist unklar“ steht rot; „Minus ausgleichen“ zeigt denselben Fall gelb (BalanceView.fs:185). `ErrorDisplay.inlineAttention` nehmen.
- src/Client/Components/Budget/TargetsView.fs:114 | standards/frontend/styleguide.md §2 (Rot heißt Minus) | mittel | „Zu verteilen danach“ ist in der Vorschau Targets anwenden immer neutral, im Tab Geld im Minus rot (MovesView.fs:98). Ein negatives Ergebnis auch hier rot.

## G4 Budget-Ansichten uneinheitlich: Auswahl, Köpfe, Leerzustände, Begriffe (mittel, 13 Befunde, budgeting)

Task: Kann-Sammlung budgeting-k7m3q

Monat, Targets prüfen, Kategorien, Historie und Übersicht lösen dieselben Dinge verschieden. Überschneidet sich mit
budgeting-wnkgj (Budget-Seite angleichen, Teil D).

- src/Client/Components/Budget/MonthView.fs:341 | standards/frontend/styleguide.md §2 (`ListRoles.selectedRow`) und §5 Button `selectableListRow` | mittel | Die gewählte Zeile hat nur `Backgrounds.accentSubtle` ohne Akzentkante. `ListRoles.selectedRow` nutzen, ebenso `Button.selectableListRow` (Button.fs:366).
- src/Client/Components/Budget/TargetCheckView.fs:64 | standards/frontend/styleguide.md §2 (`ListRoles.selectedRow`) | mittel | Die Zeile mit offenem „Anpassen …“ ist in `bg-surface-hover` markiert wie beim Darüberfahren. `ListRoles.selectedRow`.
- src/Client/Components/Budget/MonthView.fs:496 | standards/frontend/styleguide.md §7.12 (`Card.emptyState`) | mittel | Leere Zustände sind einzelne gedämpfte Sätze ohne Kopf, auch InspectorView.fs:117, HistoryView.fs:141 und TargetCheckView.fs:293. `Card.emptyState` bzw. `Card.emptyStateCompact`.
- src/Client/Components/Budget/CategoriesView.fs:373 | standards/frontend/styleguide.md §2 und §5 Button `Outline` | mittel | „Abbrechen“ neben „Speichern“ ist `Button.Secondary`, ebenso TargetCheckView.fs:387 (dort unter „Target entfernen“). `Button.Outline`.
- src/Client/Components/Budget/TargetCheckView.fs:407 | standards/frontend/styleguide.md §5 Detail (`sheetHead`) | mittel | Panelköpfe uneinheitlich: Targets prüfen `h2` mit Textknopf „Schließen“, Kategorien (CategoriesView.fs:396) `h2` mit ×, Inspector (InspectorView.fs:491-497) Listenschrift ohne Schließen. Auf `Detail.sheetHead` umstellen wie BalanceView.fs:289. Der Kopf des Budget-Panels steht in budgeting-wnkgj.
- src/Client/Components/Overview/View.fs:376 | standards/frontend/styleguide.md §5 Money (`available`) | mittel | Verfügbar in „Angepinnt“ ist von Hand gebaut, halbfett, 0 nicht gedämpft; auch im Sheet (Overview/View.fs:583-587). `Money.available`.
- src/Client/Components/Budget/InspectorView.fs:48 | standards/frontend/styleguide.md §8 (konsistente Begriffe) | mittel | „Ohne Empfänger“, sonst überall „ohne Payee“ (Overview/Types.fs:383). Angleichen.
- src/Client/Components/Overview/View.fs:195 | standards/frontend/styleguide.md §8, README budgeting „Budget-Seite“ | niedrig | „Im Minus“ öffnet den Filter „Überzogen“, die Leiste sagt „Überzogene decken“. Ein Wort festlegen.
- src/Client/Components/Budget/BalanceView.fs:61 | standards/frontend/styleguide.md §8 | niedrig | Schrittknöpfe heißen für den Screenreader „10 weniger/mehr“, im Tab Geld „10 abziehen/dazu“ (MovesView.fs:110). Eine Formulierung.
- src/Client/Components/Budget/HistoryView.fs:119 | standards/frontend/styleguide.md §7.9 und §5 Modal | niedrig | Kurze Auswahlen in `Modal.Large` (auch CategoriesView.fs:272), „Wochentag“ in `Modal.Small` (TargetFormView.fs:239). Eine Größe.
- src/Client/Components/Budget/TargetCheckView.fs:310 | standards/frontend/styleguide.md §6 (Skeletons) | niedrig | `aria-label` auf einem `div` ohne Rolle. `role "status"` ergänzen.
- src/Client/Components/Budget/TargetsView.fs:48 | standards/frontend/styleguide.md §3 und §4 | niedrig | Rohe Schriftklassen im Dialog (auch Zeilen 149, 209, 216, 230, 268). `ListRoles.primary`/`secondary`, `Presets.blockTitle`.
- src/Client/Components/Budget/MonthView.fs:569 | standards/frontend/styleguide.md §3 | niedrig | `text-text-primary` statt `Colors.textPrimary`, `rounded-[12px]` (Zeile 564) statt `Radius`-Token.

## G5 Zustand des Budget-Clients: parallele Felder für dasselbe, veraltete Kommentare (niedrig, 6 Befunde, budgeting)

Task: Kann-Sammlung budgeting-k7m3q

- src/Client/Components/Budget/Types.fs:435 | .claude/rules/elmish-state.md (keine unmöglichen Kombinationen) | niedrig | `MoveInFlight` und `TabSend` beschreiben denselben Aufruf in zwei Feldern. `TabSend` als Nutzlast in `MoveCallRunning`/`MoveCallRunningAway`.
- src/Client/Components/Budget/Types.fs:404 | .claude/rules/elmish-state.md | niedrig | Drei `ReturnPending`-Flags (auch Zeilen 231, 317) für eine Rückkehr, die es nur einmal gibt. Ein Feld `PendingReturn: ReturnFrom option`.
- src/Client/State.fs:998 | .claude/rules/elmish-state.md (Cross-Feature nur über das Child-`update`) | niedrig | Die Wurzel schreibt `Budget.SheetLine` direkt (Zeilen 998-1000, 1013) und umgeht `routeSheetLine` und `endsSheetLine`. Eine Budget-Nachricht wie `PinSaveFailed`.
- src/Client/Components/Budget/State.fs:316 | ADR 0084 Punkt 8, Modulkommentar `src/Client/Retry.fs` | niedrig | `targetRetryCmdWith` wiederholt den schreibenden Aufruf `retryTargetToYnab` ohne Befehls-Id. Die Ausnahme als benannte Funktion in `Retry` führen oder auf eine Befehls-Id umstellen.
- src/Client/Components/Budget/Types.fs:654 | ADR 0098, README budgeting (Hinweis „nicht neu gelesen“) | niedrig | Kommentare sprechen von „Toast“, der Code setzt Hinweis oder `ShowLine` (auch TargetEdit.fs:258, :318, Pause.fs:195). Kommentare angleichen.
- src/Client/Components/Budget/Types.fs:3 | README budgeting („Budget-Seite“, „Fehlbetrag“) | niedrig | Modulkopf, `SelectedCategory` (Zeilen 395-396) und `MonthFreshness` (Zeilen 94-95) sagen „live aus YNAB“ und „YNAB rechnet ihn“. Die Seite liest aus BBs Datenbank, den Fehlbetrag rechnet BB.

## G6 Tests: Verdrahtung per Teilstring, Konstanten gegen sich selbst, Schlange ohne Aufzählung (mittel, 12 Befunde, budgeting, design-system)

Task: Kann-Sammlung budgeting-k7m3q

- src/Tests/CategoryPickerTests.fs:314 | .claude/rules/test-doctrine.md Punkt 7 | mittel | Liste „Ansicht (Quelltext)“ löschen: Teilstrings auf `CategoryPicker.fs` ohne Gegenbeweis; das Verhalten prüfen die reinen Funktionen (Zeilen 280-309) und `scripts/category-picker.test.mjs:44`.
- src/Tests/CategoryPickerTests.fs:415 | .claude/rules/test-doctrine.md Punkt 7 und 2 | mittel | „Die Hülle zeigt Spinner und Knopf … und ruft OnRetry“ löschen, `scripts/category-picker.test.mjs:78` klickt denselben Knopf im DOM.
- src/Tests/TargetsApplyClientTests.fs:293 | .claude/rules/test-doctrine.md Punkt 7 | mittel | „Die Ansicht enthält keine Hex-Farben und keine rohen Knöpfe“ löschen oder repo-weit mit Gegenbeweis nach `scripts/token-guard.mjs` bzw. `StructureGuardTests.fs`.
- src/Tests/MoveMoneyClientTests.fs:252 | .claude/rules/test-doctrine.md Punkt 20 | mittel | Die Zuweisen-Schlange (`AssignQueue`) als Aufzählung der Reihenfolgen testen, nach dem Vorbild `orders` in `TargetsApplyClientTests.fs`.
- src/Tests/CategoryAdminClientTests.fs:424 | .claude/rules/test-doctrine.md Punkt 5 und 6 | mittel | `Expect.equal markFlashMs 900` durch `CmdTiming.expectAfter markFlashMs (MarkFlashEnded n)` ersetzen; heute bleibt der Test grün, wenn der Zeitgeber fehlt.
- src/Tests/CategoryPickerTests.fs:423 | .claude/rules/test-doctrine.md Punkt 6 und 7 | niedrig | „Galerie und geschriebener Styleguide führen den Picker“ löschen, prüft Doku.
- scripts/budget-page.test.mjs:157 | .claude/rules/test-doctrine.md Punkt 5 und 2 | niedrig | „Kein horizontales Scrollen“ und „am Handy keine Tabelle“ (Zeilen 175-184) streichen, der Sweep besucht `budget` (layout-states.mjs:1220); die Zählung bestätigt nur die Fixture.
- scripts/move-money.test.mjs:263 | .claude/rules/test-doctrine.md Punkt 5 | niedrig | Kennung `[tastatur]` passt nicht zu einem Mausklick; `[fokus]` oder eine Kennung für Zeigerereignisse.
- scripts/category-picker.test.mjs:78 | .claude/rules/test-doctrine.md Punkt 5 und 2 | niedrig | Der „Flow“ läuft auf der Galerie und doppelt `CategoryPickerTests.fs:393`. Auf den Klick „Erneut versuchen“ kürzen, möglichst im echten Picker.
- src/Tests/TargetsApplyTests.fs:217 | .claude/rules/test-doctrine.md Punkt 2 | niedrig | Dritter, schwächerer Test für `ynabErrorText` (neben MoveMoneyTests.fs:728 und LedgerPushFailureTests.fs:167). Löschen.
- src/Tests/TargetCheckClientTests.fs:949 | .claude/rules/test-doctrine.md Punkt 6 | niedrig | Wortlaut-Asserts auf Literale entfernen, auch TargetToYnabClientTests.fs:75, BudgetMonthStartTests.fs:89, CategoryAdminClientTests.fs:439, CategoryPickerTests.fs:139, :386, :397.
- src/Tests/ButtonSizeTests.fs:15 | .claude/rules/test-doctrine.md Punkt 6 | niedrig | Asserts auf `min-w-[48px]` und `md:min-w-0` streichen, nur die Verzweigung behalten; gleiches Muster in RuhigeListenTests.fs:157 und AuswahlTests.fs:40 (design-system).

## G7 Kleinkram Server: Namen und Kommentare (niedrig, 5 Befunde, budgeting)

Task: Kann-Sammlung budgeting-k7m3q

- src/Server/Budgeting/Categories.fs:192 | .claude/rules/semantic-messaging.md | niedrig | `writeLayout` meldet einen gescheiterten Schreibvorgang als `LocalReadFailed`. `LocalWriteFailed`.
- src/Server/Budgeting/CommandHandlers.fs:225 | .claude/rules/semantic-messaging.md | niedrig | Gescheiterte Schreibvorgänge loggen über `logReadFailure` (auch Zeilen 1163, 1295). Ein `logWriteFailure` in Budgeting/Persistence.fs.
- src/Server/Budgeting/CommandHandlers.fs:1001 | .claude/rules/semantic-messaging.md | niedrig | „Keine Anwendung“ als `ApplicationId = string Guid.Empty`. Ein `option`-Feld oder eigener Fall, Fixtures mitziehen.
- src/Server/Api.fs:1914 | README budgeting, Budget-Seite (ADR 0101) | niedrig | Doc-Kommentar von `budgetApiWith` sagt „liest den Monat live aus YNAB“, überholt seit budgeting-m5pqn. Anpassen.
- src/Server/Budgeting/Domain.fs:233 | README budgeting, Zuweisen und Ausgleichen (ADR 0104) | niedrig | Kommentar von `MovePlan` sagt „Zuweisen hat genau eine Zeile“, `planAssignMany` erzeugt mehrere. Berichtigen.

## Schon erfasst (8 Befunde, kein neuer Vorschlag)

- src/Client/Components/Budget/Types.fs:46 | .claude/rules/elmish-state.md „Verboten“ | mittel | `AppliedTargets.Retrying: bool` neben `RetryError`. Steht in budgeting-h9c3w (Kann-Sammlung, Kleinkram Gruppe 7).
- src/Client/Components/Budget/Types.fs:324 | .claude/rules/elmish-state.md „Verboten“ | niedrig | `TargetCheckPage.LoadPending: bool`. Steht in budgeting-h9c3w.
- src/Server/Api.fs:1957 | standards/backend/overview.md „Konventionen“ | mittel | `Guid.TryParse` der Anwendungs-Id von `retryFailedTargets` nach Validation.fs. Steht in budgeting-h9c3w (Benennung).
- src/Server/Budgeting/CommandHandlers.fs:1440 | README budgeting, Budget-Bewegung | niedrig | „Targets-Anwendung nicht gefunden“ gilt auch für Verschieben und Zuweisen. Steht in budgeting-h9c3w (Benennung).
- src/Client/Components/Budget/InspectorView.fs:513 | standards/frontend/styleguide.md §7.12 und §5 Detail | mittel | Leeres Panel nur „Kategorie wählen“. Steht in budgeting-wnkgj (Leerflächen am PC).
- src/Client/Components/Budget/View.fs:284 | standards/frontend/styleguide.md §6 | mittel | Spinner statt Skeleton für die Kategorienliste. Steht in budgeting-h9c3w (Darstellung).
- src/Client/Components/Budget/TargetsView.fs:284 | standards/frontend/styleguide.md §8 | niedrig | Ladetexte in drei Formen und mit „...“. Steht in budgeting-h9c3w (Darstellung).
- src/Client/Components/Budget/CategoriesView.fs:55 | standards/frontend/styleguide.md §5 PageHeader (`top`) | mittel | Drei verschiedene Köpfe der Unterseiten. Steht in budgeting-h9c3w (Seite Kategorien).

## Offene Fragen aus dem Design-Review

- Dialog „Targets anwenden“ (Route `#/budget`, 412 px und 1440 px): „Anwenden“ ist laut Skizze `Secondary`, der Dialog hat keinen gefüllten Knopf. Styleguide §7.14 verlangt eine Hauptaktion je Ansicht. Soll „Anwenden“ `primary` werden und „Abbrechen“ `Outline`?
- Feld Zugewiesen im Tab Geld (412 px): `inputmode="decimal"`, je nach Tastatur-App ohne Minus. Laut README darf Zugewiesen negativ werden. Muss man ein negatives Zugewiesen eintippen können, oder reichen „Holen“ und die Schritte?
