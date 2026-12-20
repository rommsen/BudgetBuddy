---
id: budgeting-tehy1
title: "YNAB-Rückbau 4: Budget ohne YNAB. Zweig WithYnab, Rahmen und Monat aus YNAB, Vergleich mit YNAB, Targets nach YNAB, Übernahme- und Referenz-Dienst, Kategorie-Port nach YNAB und Filter „ausgeblendet“ entfernen; Stand, Monatsfenster und Anker bleiben lesbar"
status: backlog
type: refactor
context: budgeting
created: 2026-12-19
completed:
depends_on: [ledger-cmd1j]
blocks: [ynab-sync-h9s8f]
tags: [ynab-rückbau, budget]
related_adrs: [0119, 0112, 0106, 0065, 0072, 0084, 0101, 0107]
related_research: []
prior_art: []
---
## Why
In der Produktion läuft nur `WriteDestination.OnlyInBb`. `TakeoverWorker` und `ReferenceWorker` laufen alle 6 h leer (`Program.fs:64-81`), und der Rücktest schreibt bei jedem Start `budget_balance_comparisons`, eine Tabelle ohne Leser (`Budgeting/ReferenceWorker.fs:475`).

## What
- Weg: `WriteDestination.WithYnab`, `YnabPort`, `livePort`, `preparedMonth`/`sendAll`/`sendInOrder`/`recordAndSend`, `observeMonthWith`, `ensureTakenOverWith`, `frame`/`heldOrFetched`/`liveFramePort`, `budgetMonthWithChain`/`pageWithYnab`/`syncMonth`, `withYnabComparison`/`runningComparison`/`withActivityInYnab`/`withTargetInYnab`.
- Targets nach YNAB (`sendGoalCalls`, `writeDecision`, `sendOpenDecision`, `retryTargetWriteWith`, `writeAllTargetsWith`, YNAB-Teile in `TargetRules.fs`), die Target-Übernahme, `anchorFromYnabWith`.
- `TakeoverWorker` und `ReferenceWorker` samt Registrierung in `Program.fs`.
- `Categories.ynabTarget`/`CategoryPort`/`liveCategoryAdminPort`, `leaveYnabInListWith`, der Filter `HiddenInYnab` auf der Liste (`CategoryList.fs:245-256`, `Categories.fs:660`, `Bot/Domain.fs:103`), `category_list_comparison*`, `seedOn`.
- Endpoints weg: `syncBudgetMonth`, `retryTargetToYnab`, `writeAllTargetsToYnab`; `retryFailedTargets` (in der Produktion gibt es keinen `TargetWriteToYnabFailed`, Zählung 2026-12-19).
- Shared-Felder `*InYnab`, `TargetYnabState`, `YnabGoalGap` weg.
- Bleibt und wird weiter gelesen: `ynab_month_snapshot*` mit `isVisible` (`Budgeting/Domain.fs:61`), `ynab_month_window*`, `BudgetAnchoredFromYnab`, `TargetTakenOverFromYnab` als Startregel, `DeletedInYnab` als BBs „gelöscht“. Deren Schreiber fallen weg.
- `foldMonth` liefert für alte Streams dasselbe Soll wie heute `foldMonth >> withoutOpenWriteBacks` (`Assignments.fs:141`).

## Acceptance criteria
- [ ] `src/Server/Budgeting/**` ruft weder `YnabClient` noch `YnabTarget`; `TakeoverWorker.fs` und `ReferenceWorker.fs` existieren nicht, `Program.fs` registriert sie nicht.
- [ ] Budget-Seite, Befehle und Target-Prüfung geben für einen Monat vor dem Anker, den Ankermonat und einen Monat danach dieselben Werte wie heute ohne Ziel (Regressionstest gegen die bisherigen Tests „ohne YNAB“).
- [ ] Replay: alte Monats-Streams mit `BudgetTakenOverFromYnab`, Beobachtungen, Rückschreibungen und `Withdrawn` ergeben dasselbe Soll wie vorher.
- [ ] Monatsfenster wie heute (Historie erreichbar bis zum frühesten gehaltenen Monat).
- [ ] Shared ohne `*InYnab`; die Budget-Fixtures mitgezogen (budget-money-tab, budget-page, category-detail, layout-states, minus-ausgleichen, move-money, nach-ohne-ynab, target-change, target-check, targets-apply).
- [ ] Strukturtests angepasst: Takeover- und Referenz-Wächter entfallen, ein neuer Wächter samt Gegenbeweis „Budgeting ohne YnabClient“.
- [ ] budgeting- und categorization-README nachgezogen (Deltas durch `npm run check:readme-delta`).
- [ ] Abschluss-Suche über die READMEs aller BCs, nicht nur die berührten Bullets: kein Satz beschreibt eine mit dieser Task entfallene Fähigkeit als heutigen Zustand. Mindestens gesucht: `TakeoverWorker`, `ReferenceWorker`, Übernahme, „Nicht in YNAB“, `TargetInYnab`, „YNAB: x“, „nach YNAB“, „mit YNAB-Ziel“. Jeder Treffer steht im OUTCOME mit „historisch“, „Server-Code ohne Aufrufer bis <task-id>“ oder „nachgezogen“. (Prüfung 7 sieht nur seltene Begriffe ersetzter Bullets; ynab-sync-km6rx brauchte drei Iterationen.)
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Fachlich hängt die Task nur an Rückbau 1; `depends_on` auf Rückbau 3 wegen gemeinsamer Dateien (`Api.fs`).
Produktion (Zählung 2026-12-19, ADR 0119): kein `AssignmentWriteBackFailed`; 98 Übernahmen decken das Monatsfenster, Stand lückenlos 2026-05 bis 2027-01, Ankermonat 2026-11.

## Grundsatz (gilt für alle fünf Rückbau-Tasks)
Der Rückbau ändert kein Verhalten außer dem Wegfall von YNAB-Wörtern und toten Knöpfen: Seit dem 14.12. gibt `YnabTarget.explain` nie ein Ziel (`src/Server/YnabTarget.fs:49`), jeder Weg mit YNAB-Ziel ist in der Produktion tot. Memo-Kürzung, Zukunftsfilter des Imports, Sortierung der Konten, Bob-Vertrag und Bob-Grenzen (ADR 0068) bleiben. Gespeicherte Ereignisse bleiben dekodier- und anwendbar (ADR 0013 Punkt 7), Tabellen und Spalten bleiben (kein Drop), Typ- und Tabellennamen mit `Ynab` werden nicht umbenannt (ADR 0119 Punkt 7). Tests, die nur den YNAB-Weg prüfen, fallen im selben Schritt; gemischte Tests verlieren ihren Teil „mit Ziel“; Pflichttests (RemotingPipelineTests, RemotingEndpointNegativeTests, NetworkCallGuardTests, SettingsSecretsTests) werden angepasst, nicht gelöscht. Die fünf Tasks laufen nacheinander (`Api.fs` und `Ledger/CommandHandlers.fs` stecken in mehreren). Quelle: Bestandsaufnahme des Orchestrators vom 2026-12-19 (Fundstellen mit Zeilen dort und unten).

## Aus ledger-wy10y (2026-12-20)
- budgeting: `CategoryList.prepareMirrorWith`, `compareLists`, `rowsAfterFetch`, `upsertUnlessWithoutYnabOn` und ihre Tests sind seit ledger-wy10y ohne Aufrufer in der Produktion; budgeting-tehy1 nennt `category_list_comparison*`, die übrigen dort mitnehmen.
- ynab-sync: `YnabListedGroup`/`YnabListedCategoryEntry` in `YnabClient.fs` bedient nur noch die toten Teile von `CategoryList`; mit budgeting-tehy1 oder ynab-sync-h9s8f löschen.

## Aus ledger-cmd1j (2026-12-20)
- ledger: `Ledger.Persistence.loadEntriesNotLinkedToYnab` liest in der Produktion nur noch die Kette ab dem Anker (`liveLedgerInputPort.EntriesNotInYnab` in `bbMonthsWith`, Spalte „noch nicht in YNAB“ je Kategorie); seit ledger-cmd1j kommt keine neue nicht verknüpfte Buchung mehr dazu, mit budgeting-tehy1 klären.
- context-map.md Zeile 9 bis 10 („schreibt Zuweisungen über `ynab-sync` nach YNAB“) zieht der Conductor bei der Integration dieser Task nach.
