---
id: budgeting-tehy1
title: "YNAB-Rückbau 4: Budget ohne YNAB. Zweig WithYnab, Rahmen und Monat aus YNAB, Vergleich mit YNAB, Targets nach YNAB, Übernahme- und Referenz-Dienst, Kategorie-Port nach YNAB und Filter „ausgeblendet“ entfernen; Stand, Monatsfenster und Anker bleiben lesbar"
status: done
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
- [x] `src/Server/Budgeting/**` ruft weder `YnabClient` noch `YnabTarget`; `TakeoverWorker.fs` und `ReferenceWorker.fs` existieren nicht, `Program.fs` registriert sie nicht.
- [x] Budget-Seite, Befehle und Target-Prüfung geben für einen Monat vor dem Anker, den Ankermonat und einen Monat danach dieselben Werte wie heute ohne Ziel (Regressionstest gegen die bisherigen Tests „ohne YNAB“).
- [x] Replay: alte Monats-Streams mit `BudgetTakenOverFromYnab`, Beobachtungen, Rückschreibungen und `Withdrawn` ergeben dasselbe Soll wie vorher.
- [x] Monatsfenster wie heute (Historie erreichbar bis zum frühesten gehaltenen Monat).
- [x] Shared ohne `*InYnab`; die Budget-Fixtures mitgezogen (budget-money-tab, budget-page, category-detail, layout-states, minus-ausgleichen, move-money, nach-ohne-ynab, target-change, target-check, targets-apply).
- [x] Strukturtests angepasst: Takeover- und Referenz-Wächter entfallen, ein neuer Wächter samt Gegenbeweis „Budgeting ohne YnabClient“.
- [x] budgeting- und categorization-README nachgezogen (Deltas durch `npm run check:readme-delta`).
- [x] Abschluss-Suche über die READMEs aller BCs, nicht nur die berührten Bullets: kein Satz beschreibt eine mit dieser Task entfallene Fähigkeit als heutigen Zustand. Mindestens gesucht: `TakeoverWorker`, `ReferenceWorker`, Übernahme, „Nicht in YNAB“, `TargetInYnab`, „YNAB: x“, „nach YNAB“, „mit YNAB-Ziel“. Jeder Treffer steht im OUTCOME mit „historisch“, „Server-Code ohne Aufrufer bis <task-id>“ oder „nachgezogen“. (Prüfung 7 sieht nur seltene Begriffe ersetzter Bullets; ynab-sync-km6rx brauchte drei Iterationen.)
- [x] `./verify.sh` endet mit `VERIFY: PASS`.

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

## Verifier note (iteration 1)
FAIL, likely-fixable. Code, Tests, `./verify.sh` (PASS, dotnet 6685, node 539) und Sweeps (Exit 0) halten; der Wegfall von `HiddenInYnab` entspricht der Task, gelöschte und deaktivierte Kategorien bleiben gefiltert. budgeting-README nach Delta und Handpaaren:
- **Offene Überziehung**: Ursache „ausgeblendete (in Kategorien verwalten …)“ und Grund „weil Uncategorized und ausgeblendete Kategorien im Monat des Clients fehlen“ im Präsens; `listedMonthCategories` setzt `Hidden = false`, `OverspentHidden` entsteht nach dem Anker nicht mehr.
- **Decken aus Zu verteilen**: „ausgeblendete und gelöschte deckt er nicht“; früher ausgeblendete werden jetzt gedeckt.
- **Startmigration der Budget-Tabellen**: „neue ungesendete Schließungen in "erneut senden" … schreiben `AssignmentWriteBackWithdrawn`“, der Schreiber ist entfernt.
- Abschluss-Liste im OUTCOME ohne die Zeilen 140, 142, 156, 171.

## Outcome

Das Budget läuft ohne jeden Weg zu YNAB (ADR 0119). `WriteDestination.WithYnab`, `YnabPort`, Beobachten, Übernahme, Rahmen und Monat aus YNAB, der laufende Vergleich (`withYnabComparison`, `runningComparison`, `withActivityInYnab`, `withTargetInYnab`), Targets nach YNAB samt Target-Übernahme, `anchorFromYnabWith`, `Categories.ynabTarget`, `CategoryPort`, `liveCategoryAdminPort`, `leaveYnabInListWith`, der Filter „in YNAB ausgeblendet“ auf Liste, Picker, Bob-Kategorien und Eingangskorb der Steckbriefe, der Schattenvergleich der Kategorienliste und `seedOn` sind entfernt. `TakeoverWorker.fs` und `ReferenceWorker.fs` sind gelöscht, `Program.fs` registriert sie nicht mehr. Die Endpoints `syncBudgetMonth`, `retryTargetToYnab`, `writeAllTargetsToYnab` und `retryFailedTargets` gibt es nicht mehr. `src/Shared` hat keine Felder `*InYnab`, kein `TargetYnabState` und kein `YnabGoalGap` mehr (übrig sind nur Fälle gespeicherter Ereignisse wie `ObservedInYnab`, `ChangedInYnab`). Gelesen werden weiter `ynab_month_snapshot*` mit `isVisible`, `ynab_month_window*`, `BudgetAnchoredFromYnab`, `TargetTakenOverFromYnab` als Startregel und `DeletedInYnab`; deren Schreiber sind weg. `Assignments.foldMonth` schließt offene Rückschreibungen selbst (`withoutOpenWriteBacks`), das Soll alter Streams bleibt dasselbe. Tabellen und Spalten bleiben (kein Drop), Ereignisse bleiben dekodierbar.

Den Stand hat ein früherer Worker gebaut (Commit c614a065); in der Fortsetzung habe ich ihn Kriterium für Kriterium gegen den Diff geprüft, die README-Deltas geprüft und vervollständigt und das Gate laufen lassen. Am Quellcode war nichts nachzutragen. Iteration 2 ändert nur den RESULT-Block und die Deltas: `git diff --quiet c614a065 HEAD` im Worktree endet mit Exit 0, `git status --short` ist leer; das `VERIFY: PASS` der Iteration 1 gilt weiter.

Kriterien und Belege:
- Budgeting ohne `YnabClient`/`YnabTarget`: Strukturwächter „Struktur-Wächter: Budgeting ohne YnabClient (budgeting-tehy1, ADR 0119)“ in `src/Tests/StructureGuardTests.fs` mit zwei Gegenbeweisen (Aufruf wird mit Pfad gemeldet; Kommentar, String-Literal und `YnabClientFake` zählen nicht), dazu der Startcode-Test ohne `TakeoverWorker`/`ReferenceWorker`. Takeover- und Referenz-Wächter sind entfallen.
- Dieselben Werte vor dem Anker, im Ankermonat und danach: `regressionTests` in `src/Tests/BudgetWithoutYnabTests.fs` (Seite, alle Befehle samt Vorschau, Targets anwenden und Pausieren, Targets prüfen; erwartete Werte gegen den Stand vor budgeting-tehy1 ermittelt).
- Replay: „Ein alter Monats-Stream mit Übernahme, Beobachtung, Rückschreibungen und Zurückziehen ergibt dasselbe Soll“ (dieselbe Datei; Werte von `foldMonth >> withoutOpenWriteBacks` vor dem Rückbau).
- Monatsfenster: „Das Fenster ohne YNAB reicht lückenlos vom frühesten gehaltenen Monat bis zum Monat nach dem laufenden“ und die Fenster-Tests der Befehle.
- Fixtures mitgezogen: `scripts/budget-money-tab.test.mjs`, `budget-page`, `category-detail`, `layout-states.mjs`, `minus-ausgleichen`, `move-money`, `nach-ohne-ynab`, `target-change`, `target-check`, `targets-apply`.
- Pflichttests angepasst, nicht gelöscht: `RemotingPipelineTests.fs`, `RemotingEndpointNegativeTests.fs` (Zeilen der vier Endpoints entfallen).
- `./verify.sh`: `VERIFY: PASS (dotnet 6685 grün, node 539 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`. `npm run test:sweeps` grün (fail 0, Browser-Tests je Kennung: layout 42, fokus 4, tastatur 17).

Verhaltensänderungen über den Wegfall von YNAB-Wörtern hinaus (alle aus der Task):
- Das Merkmal „in YNAB ausgeblendet“ filtert nach dem Ankermonat nirgends mehr: Budget-Liste und Teile der Überziehung, Picker (`Categories.pickerEntries`, `Hidden` immer falsch, „Versteckt (n)“ leer), Seite Kategorien, `GET /bot/categories` und Bob-Auswahl (`Ledger/Bot/Domain.fs`), Eingangskorb der Steckbriefe. Vor und im Ankermonat kommt der Monat weiter aus dem gespeicherten Stand mit `isVisible`. In der Produktion steht das Merkmal seit dem Umschalten am 14.12. überall auf 0 (ynab-sync-f21nv), sichtbar wird also nur eine Kategorie, die damals wegen Geld aktiv blieb.
- Die Spalte „noch nicht in YNAB“ im Tab Geld (`loadEntriesNotLinkedToYnab`) ist mit der Abfrage entfernt (Notiz aus ledger-cmd1j geklärt).
- Styleguide-Route: die Budget-Beispiele „noch nicht in YNAB“ und „Erneut senden“ in „Minus ausgleichen“ sind ersetzt (`src/Client/Components/Styleguide/View.fs`), im Styleguide fällt „YNAB: x“ unter Zu verteilen weg (`standards/frontend/styleguide.md`).

README-Deltas (alle mit Exit 0 durch `npm run check:readme-delta`):
- budgeting: der Block `README_DELTA` unten, Handpaare in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-tehy1.hand-budgeting.iter-2.md`: `npm run check:readme-delta -- --bc budgeting --delta <README_DELTA> --hand /Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-tehy1.hand-budgeting.iter-2.md`, ohne `--keep`.
- categorization: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-tehy1.delta-categorization.iter-2.json`.
- infrastructure: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-tehy1.delta-infrastructure.iter-2.json`.
- ledger: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-tehy1.delta-ledger.iter-2.json` mit `--hand /Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-tehy1.hand-ledger.iter-2.md` (ein Paar, Bot-Commit: „gelöschte oder ausgeblendete Kategorie“ wird „gelöschte Kategorie“, das Merkmal ausgeblendet zählt seit budgeting-tehy1 nicht). Notiert nur dort, damit `--hand` mit diesem RESULT für budgeting gilt.
- ynab-sync: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-tehy1.delta-ynab-sync.iter-2.json` mit `--hand /Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-tehy1.hand-ynab-sync.iter-2.md`.
- factsheets, banking-import, design-system: kein Delta nötig (geprüft, siehe Abschluss-Suche).

Handänderungen budgeting (auch in der Hand-Datei):
- ALT: anwenden, Monat für Monat, mit Vortrag in den Folgemonat. BB führt, YNAB wird nachgezogen (ADR 0063).
  NEU: anwenden, Monat für Monat, mit Vortrag in den Folgemonat. BB führt allein, nach YNAB geht seit budgeting-tehy1 nichts (ADR 0063, ADR 0119).
- ALT: Buchungen zuordnen (`categorization`), YNAB-API-Verkehr (`ynab-sync`), Kategorien anlegen oder umbenennen (bleibt in YNAB).
  NEU: Buchungen zuordnen (`categorization`). YNAB-Aufrufe gibt es im Budget seit budgeting-tehy1 nicht.
- ALT: (`Balance.undoOffered`) und nicht nach „Erneut senden“.
  NEU: (`Balance.undoOffered`).
- ALT: der Hinweis Abweichung Kassenbuch/YNAB gleicht die Aktivität mit YNAB ab. (open since 2026-10-25)
  NEU: der Hinweis Abweichung Kassenbuch/YNAB glich die Aktivität mit YNAB ab (entfallen mit budgeting-tehy1). (open since 2026-10-25)
- ALT: für `goal_target_date` und `goal_needs_whole_amount` ohne `goal_frequency` steht der Beleg aus.
  NEU: für `goal_target_date` und `goal_needs_whole_amount` ohne `goal_frequency` steht der Beleg aus. Seit budgeting-tehy1 schreibt BB keine Goals mehr (ADR 0119).
- ALT: Nicht belegt, weil über die API nicht herstellbar: monatlich mit `goal_day`, alle 3 Monate mit Datum, MF. (open since 2026-11-02)
  NEU: Nicht belegt, weil über die API nicht herstellbar: monatlich mit `goal_day`, alle 3 Monate mit Datum, MF. Gegenstandslos seit budgeting-tehy1: BB schreibt keine Goals mehr nach YNAB (ADR 0119). (open since 2026-11-02)

- ALT: jede überzogene Kategorie der Liste (wählt sie mit Tab Geld im Modus Zuweisen, liegt sie im Vormonat, erst die Auswahl, dann der Wechsel dorthin), ausgeblendete („in Kategorien verwalten“, öffnet die Seite Kategorien) und gelöschte (ohne Ziel).
  NEU: jede überzogene Kategorie der Liste (wählt sie mit Tab Geld im Modus Zuweisen, liegt sie im Vormonat, erst die Auswahl, dann der Wechsel dorthin) und gelöschte (ohne Ziel). Bis budgeting-tehy1 standen in YNAB ausgeblendete als eigene Ursache („in Kategorien verwalten“), seitdem stehen sie als Kategorie der Liste.
- ALT: weil „Uncategorized“ und ausgeblendete Kategorien im Monat des Clients fehlen;
  NEU: weil „Uncategorized“ und gelöschte Kategorien im Monat des Clients fehlen;
- ALT: ausgeblendete und gelöschte deckt er nicht.
  NEU: gelöschte deckt er nicht (früher in YNAB ausgeblendete stehen seit budgeting-tehy1 in der Liste und werden gedeckt).
- ALT: neue ungesendete Schließungen in "erneut senden" (Quelle vor verlorenem Ziel, Ziel nach verlorener Quelle) schreiben `AssignmentWriteBackWithdrawn`.
  NEU: neue ungesendete Schließungen in "erneut senden" (Quelle vor verlorenem Ziel, Ziel nach verlorener Quelle) schrieben bis budgeting-tehy1 `AssignmentWriteBackWithdrawn`, seitdem gibt es "erneut senden" nicht mehr.

Am Code geprüft: `QueryHandlers.listedMonthCategories` setzt `Hidden = false` (`src/Server/Budgeting/QueryHandlers.fs`), darum erzeugt `Domain.overspentPartsOf` nach dem Anker kein `OverspentHidden` mehr; vor und im Ankermonat gibt es keine Teile (`overspentPartsByBb` liefert dort `None`). Im Monat des Clients fehlen nach `isVisible` und der Liste Gelöschte, Interne und „Uncategorized“.

Handänderung ynab-sync: ein Paar, nur in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-tehy1.hand-ynab-sync.iter-2.md` (hier nicht als Paar notiert, damit `--hand` mit diesem RESULT für budgeting gilt): der Satz zur Rückschreibung des Budgets im Purpose wird zu „seit budgeting-tehy1 schreibt auch das Budget nichts mehr nach YNAB.“

Prüfung der Endstände: Deltas und Handpaare auf Kopien aller acht BC-READMEs angewendet. Jeder Bezeichner in Backticks der Endstände von budgeting, categorization, factsheets, infrastructure, ledger, ynab-sync, banking-import und design-system gegen den Produktionscode von ead49be9 und heute abgeglichen; jeder, den dieser Diff entfernt (`anchorFromYnabWith`, `syncBudgetMonth`, `BudgetMonthSync`, `CategoryList.prepareMirrorWith`, `CategoryPort`, `observeMonth`, `ReferenceWorker`, `TakeoverWorker`, `retryFailedTargets`, `retryTargetToYnab`, `writeAllTargetsToYnab`, `rowsAfterFetch`, `seedOn`, `CategoryList.upsertUnlessWithoutYnabOn`, `Categories.ynabTarget`, `loadEntriesNotLinkedToYnab`, `Api.liveLedgerInputPort.EntriesNotInYnab`, `ynabAccessWith`, `TakeoverOutcome.WithoutYnab`), steht nur in der Vergangenheit oder mit „entfernt“/„gibt es nicht mehr“. Sätze mit Aufrufer geprüft: das Budget liest `YnabTarget` nicht mehr (einziger Leser außerhalb von YNAB-Modulen ist das Import-Ziel in `Api.fs`); `getAccountBalancesAtMonthEnds` hat keinen Aufrufer in der Produktion mehr (so in der ledger-README); `YnabClient` Monat lesen und Zuweisen sind Server-Code ohne Aufrufer bis ynab-sync-h9s8f (so in der infrastructure-README).

Ganz nachlesen:
- budgeting: keine Einträge.
- categorization: keine Einträge.
- infrastructure: keine Einträge.
- ynab-sync: keine Einträge.
- ledger README.md:353 Key commands BuchungÜbernehmen (gemeinsam `Server.Api`): passt (kein Budget-Bezug, Push nur in der Vergangenheit).
- ledger README.md:374 Key commands PayeeÄndern (gemeinsam `isHeldAsPossibleDuplicate`, `EntryPayeeChangedInBb`, `PayeeWriteBack`, `PayeeNotSent`): passt.
- ledger README.md:376 Key commands WartendeÜbernehmen (gemeinsam `WrittenInBbOnly`): passt.
- ledger README.md:458 Ereignisse EntryImportedFromIng (gemeinsam `date`, `payee`): passt.

Abschluss-Suche (Endstände aller acht READMEs, `standards/frontend/styleguide.md`, `src/Client/Components/Styleguide/View.fs`). Begriffe: `TakeoverWorker`, `ReferenceWorker`, Übernahme, „Nicht in YNAB“, `TargetInYnab`, „YNAB: x“, „nach YNAB“, „mit YNAB-Ziel“, zusätzlich Nachziehen, „YNAB-Stand von“, Rücktest, Kontrollsumme, Schattenvergleich, „Abweichung Kassenbuch“, „Vortrag BB“, „noch nicht in YNAB“, „Erneut senden“, laufender Vergleich, Referenz, Target-Übernahme, `goal_`, Goal, `WithYnab`, `YnabPort`, „ausgeblendet“. Zeilennummern im Endstand.
- budgeting, nachgezogen (vom Delta oder den Handpaaren ersetzt): 5, 19, 31, 35, 37, 45, 46, 47, 48, 50, 52, 53, 55, 70, 75, 76, 79, 82, 83, 85, 88, 91, 92, 95, 96, 97, 98, 99, 100, 106, 108, 110, 115, 116, 117, 119, 121, 122, 123, 127, 128, 129, 130, 131, 132, 138, 153, 154, 158, 159, 164, 166, 167, 171, 172, 178, 205, 206. Davon beschreiben 35 (Target-Übernahme, `goal_creation_month`), 37, 47, 52, 70, 76, 82, 83, 85, 88, 91, 97, 98, 116, 123, 129, 153, 154, 158, 159, 166 entfallene Wege als historisch; 5, 92, 95, 96, 99, 100, 138, 164, 167 sagen, dass nichts nach YNAB geht.
- budgeting, in Iteration 2 nachgezogen (Handpaare): 140 (Offene Überziehung: Ursache „ausgeblendete“ nur noch bis budgeting-tehy1, Grund „gelöschte Kategorien“), 142 (Decken aus Zu verteilen: „gelöschte deckt er nicht“), 156 (Startmigration: „schrieben bis budgeting-tehy1“).
- budgeting, geprüft und passt: 171 („auch ohne Übernahme aus YNAB“ beschreibt, was BB liest, gilt heute), 115 („Ausgeblendete und gelöschte Kategorien zählen voll“ in der Kette, gilt heute), 140 erster Satz („zählende Kategorien samt ausgeblendeten und gelöschten“, die Summe zählt sie weiter), 85, 106, 131, 133, 159, 170 („ausgeblendet“ als gespeichertes Merkmal oder „auch ausgeblendete“, gilt heute), 94 (Leiste Monatserster ausgeblendet, kein Bezug).
- Zusätzliche Suche über alle acht READMEs in Kleinschreibung und nach entferntem Code: „erneut senden“ (nur budgeting 156, nachgezogen; budgeting 206 historisch), „ausgeblendet“ (budgeting wie oben; ledger 239, 242, 243, 650 nachgezogen, 244 in Iteration 2 nachgezogen, 125, 160, 283, 619, 624 meinen gelöschte Buchungen, kein Bezug; categorization 50 „in YNAB ausgeblendete … bleiben gültig“ passt, die Regel-Kategorie prüft das Merkmal nicht; ynab-sync 80 historisch), `OverspentHidden`, `HiddenInYnab`, `planRetry`, `retryFailedIn`, `retryFailedWith`: kein Treffer; `retryFailedTargets`: budgeting 136 und 162, je „gibt es seit budgeting-tehy1 nicht mehr“.
- budgeting, unverändert und historisch: 73 („weil sie nie nach YNAB geht“, Pause, stimmt heute), 78 (YNABs Bedeutung von `goal_target_date`, Grundlage des Formulars), 80 (Parallelrechnung, entfallen mit budgeting-hbhzf), 89 (Anlegemonat aus der gespeicherten Target-Übernahme), 155 (Altbestand-Familie), 168 („auch ohne Übernahme aus YNAB“), 200, 202 (erledigte offene Fragen).
- ledger, nachgezogen: 208, 239, 242, 243, 258, 290, 291, 298, 650.
- ledger, unverändert und historisch (alles „bis ledger-cmd1j“, „bis ledger-wy10y“ oder „bis banking-import-h71zn“, oder verneint wie „geht nichts mehr nach YNAB“): 92, 198, 199, 202, 207, 214, 215, 216, 219, 221, 229, 232, 235, 236, 237, 244, 250, 251, 253, 254, 255, 256, 259, 260, 262, 268, 269, 270, 274, 276, 277, 285, 294, 296, 297, 301, 302, 303, 304, 305, 314, 332, 333, 334, 336, 337, 339, 340, 341, 342, 343, 344, 353, 354, 359, 361, 362, 364, 365, 369, 371, 372, 373, 374, 376, 452, 461, 462, 463, 464, 465, 471, 472, 477, 478, 480, 481, 486, 500, 501. Die Treffer „Referenz“ in 509, 510, 562 meinen die Comdirect-Reference, kein Bezug.
- ynab-sync, nachgezogen: 4, 79, 81. Unverändert und historisch: 10, 53, 78, 94, 101, 103.
- banking-import, unverändert und historisch: 21, 41, 47, 83 (alle seit banking-import-h71zn oder ynab-sync-km6rx ohne YNAB); 153 (Comdirect-Reference, kein Bezug).
- categorization, unverändert und historisch: 71 („einen Push nach YNAB gibt es seit banking-import-h71zn nicht mehr“); 45 (Picker-Zahlen) vom Delta nachgezogen.
- infrastructure, nachgezogen: 53 (Monat lesen und Zuweisen: Server-Code ohne Aufrufer bis ynab-sync-h9s8f).
- factsheets: kein Treffer. Der Eingangskorb heißt dort „die Kategorien der Seite Kategorien ohne die in BB deaktivierten …“ und gilt mit den früher ausgeblendeten unverändert.
- design-system: kein Treffer (314 „Referenz“ ohne Bezug).
- `standards/frontend/styleguide.md`: „YNAB: x“ nachgezogen (im Diff). `src/Client/Components/Styleguide/View.fs`: Tab Geld „noch nicht in YNAB“ entfernt, „Minus ausgleichen“ ohne „Erneut senden“ (beides im Diff); stehen bleiben „in YNAB geändert“ als Stand gespeicherter Historie (historisch) und Beispiele des Kassenbuchs („nicht in YNAB“, „YNAB nicht erreichbar“), die ynab-sync-h9s8f oder eine Kassenbuch-Task betreffen.

Abweichungen: keine gegenüber der Task. In `src/Server/YnabClient.fs` stehen `YnabListedGroup` und `YnabListedCategoryEntry` noch ohne Leser; die Notiz aus ledger-wy10y erlaubt „mit budgeting-tehy1 oder ynab-sync-h9s8f“, sie fallen mit ynab-sync-h9s8f (YnabClient).

Kann-Zeilen:
- budgeting: toter Zweig `OverspentHidden`: `Domain.overspentPartsOf` (`src/Server/Budgeting/Domain.fs`, `elif c.Hidden then OverspentHidden`) und der Client (`src/Client/Components/Budget/Overspent.fs`, Zeilen 131 und 164, „ausgeblendet · in Kategorien verwalten“) erzeugen bzw. zeigen ihn nach budgeting-tehy1 nie mehr; Fall in `src/Shared/Budgeting.fs` samt Zweigen und Test `OverspentClientTests.fs` entfernen.
- budgeting: veralteter Kommentar `src/Server/BotApi.fs:197` („Ausgeblendete und in BB deaktivierte filtert danach `selectableBotCategories`“), seit budgeting-tehy1 filtert es nur deaktivierte.
- budgeting: `createYnabReferenceSchemaOn` legt `ynab_reference_month*`, `budget_balance_comparisons` und `ynab_reference_chain_end` weiter an, obwohl keiner sie schreibt oder liest; wie bei `category_list_comparison*` nicht mehr anlegen (kein Drop).
- ledger: `Ledger.QueryHandlers.getAccountBalancesAtMonthEnds` und `getAccountBalancesAtMonthEndsWith` haben seit budgeting-tehy1 keinen Aufrufer in der Produktion; löschen samt Tests.

Prüflisten-Vorschläge:
- (a) Budget, Handy 412 px und PC, laufender Monat: unter „Zu verteilen“ steht kein „YNAB: x“, im Tab Geld keine Spalte oder Marke „noch nicht in YNAB“, im Tab Target keine gelbe Markierung „Nicht in YNAB“ und kein „Erneut senden“; im Sheet „Minus ausgleichen“ nach einem Teilfehler kein „Erneut senden“.
- (d) Mit echten Daten: Eine Kategorie, die am 14.12. in YNAB ausgeblendet war und wegen Geld aktiv blieb, steht jetzt in Budget-Liste, Picker, Bob-Kategorien und im Eingangskorb der Steckbriefe. Nachstellen: Seite Kategorien öffnen, nach früher ausgeblendeten Namen suchen, dann `/budget` und den Kategorie-Picker im Kassenbuch ansehen.

Vorschläge für context-map.md (zieht der Conductor nach):
- Zeile 9 bis 10: „es liest die Aktivität pro Kategorie aus dem Kassenbuch und schreibt Zuweisungen über `ynab-sync` nach YNAB.“ → „es liest die Aktivität pro Kategorie aus dem Kassenbuch; nach YNAB schreibt es seit budgeting-tehy1 nichts (ADR 0119).“
- budgeting, Purpose: „BB führt, YNAB wird nachgezogen.“ → „BB führt allein, seit budgeting-tehy1 ohne YNAB (ADR 0119).“ Key actors: „YNAB (Quelle der Targets, Ziel der Zuweisungen)“ → „YNAB (bis budgeting-tehy1 Quelle der Targets und Ziel der Zuweisungen; der gespeicherte YNAB-Stand bis zum Anker bleibt lesbar)“.
- ynab-sync, Purpose: „die Budget-Rückschreibung ist Server-Code, der ohne YNAB-Ziel in der Produktion nicht läuft (bis budgeting-tehy1).“ → „die Budget-Rückschreibung gibt es seit budgeting-tehy1 nicht mehr.“
- ynab-sync → YNAB: „nach YNAB schreibt heute nur Budget-Code, der ohne YNAB-Ziel in der Produktion nicht läuft (bis budgeting-tehy1), `YnabClient` fällt mit ynab-sync-h9s8f.“ → „nach YNAB schreibt seit budgeting-tehy1 nichts mehr, `YnabClient` fällt mit ynab-sync-h9s8f.“
- budgeting ↔ ynab-sync: „Partnership. `ynab-sync` holt Targets und Budget-Zustand aus YNAB und schreibt BBs Zuweisungen zurück …“ → „bis budgeting-tehy1 Partnership (Targets und Budget-Zustand aus YNAB, Zuweisungen und Targets zurück); seitdem keine Beziehung, das Budget liest nur den gespeicherten YNAB-Stand bis zum Anker.“
