---
id: ynab-sync-h9s8f
title: "YNAB-Rückbau 5: YNAB-Code löschen und den Kontext ynab-sync stilllegen. YnabClient, YnabTarget und Live-Tests entfernen, Netzwächter auf Comdirect und ING umstellen, Doku, Context-Map, Regeln und Standards ohne YNAB als laufendes System"
status: done
type: refactor
context: ynab-sync
created: 2026-12-19
completed:
depends_on: [budgeting-tehy1]
blocks: []
tags: [ynab-rückbau, doku]
related_adrs: [0119, 0112, 0106, 0012]
related_research: []
prior_art: []
---
## Why
Nach den Rückbau-Tasks 1 bis 4 hat `YnabClient.fs` (2815 Zeilen) keinen Aufrufer mehr und `YnabTarget.fs` nur noch Reste.

## What
- Gelöscht werden `YnabClient.fs`, `YnabTarget.fs` (samt `WithoutYnabText`), YnabClientTests, YnabTargetTests, YnabIntegrationTests, `scripts/test-ynab.fsx` samt Abschnitt in `scripts/README.md`.
- Die Zeile `without_ynab_since` wird einmalig aus `settings` gelöscht.
- NetworkCallGuardTests: Netz-Module und Gegenbeweise auf Comdirect und ING umstellen; das Host-Muster für YNAB bleibt als Verbot.
- Doktrin und Standards: `.claude/rules/test-doctrine.md` Punkt 12, 14 und das Vorbild in Punkt 18, `semantic-messaging.md`, `standards/backend/overview.md`, `standards/frontend/styleguide.md`.
- `context-map.md` (Pipeline und Abschnitt ynab-sync), `vision.md` (Projektion und Fallback), ynab-sync-README als „stillgelegt seit …, ADR 0119“.
- Kann-Sammlung ynab-sync-k9r4v auflösen: was noch gilt, zieht um (Leaks in `save_sync_settings`/`save_lena_flag_color` nach infrastructure, Select mit geschlossenem Konto in der Karte „Konten“ nach ledger), der Rest ist erledigt oder gegenstandslos.
- CLAUDE.md-Abschnitte zu YNAB: nur nach Romans Freigabe des konkreten Diffs.

## Acceptance criteria
- [x] `grep -rn "YnabClient\|YnabTarget" src/` ist leer; kein Code ruft `api.ynab.com`/`api.youneedabudget.com`, NetworkCallGuardTests meldet einen Verstoß mit Gegenbeweis.
- [x] SettingsSecretsTests, RemotingPipelineTests und RemotingEndpointNegativeTests grün und nicht gelöscht.
- [x] Nach dem Start fehlt `without_ynab_since` in `settings`, ein zweiter Start ändert nichts.
- [x] Keine README, keine Regel und kein Standard beschreibt YNAB als laufendes System; Herkunft „YNAB-Spiegel“ und „Roman in YNAB“ ist als Historie beschrieben.
- [x] Abschluss-Suche über die READMEs aller BCs, nicht nur die berührten Bullets: kein Satz beschreibt eine mit dieser Task entfallene Fähigkeit als heutigen Zustand. Mindestens gesucht: YNAB, `YnabClient`, `YnabTarget`, Token, `without_ynab_since`, Spiegel, auch in `context-map.md`, `vision.md` und `standards/`. Jeder Treffer steht im OUTCOME mit „historisch“, „Server-Code ohne Aufrufer bis <task-id>“ oder „nachgezogen“. (Prüfung 7 sieht nur seltene Begriffe ersetzter Bullets; ynab-sync-km6rx brauchte drei Iterationen.)
- [x] CLAUDE.md nur mit dem von Roman freigegebenen Diff geändert. [human-eye]
- [x] `./verify.sh` endet mit `VERIFY: PASS`; `npm run test:sweeps` grün.

## Notes
Deploy: löscht eine Zeile aus `settings`, vorher `scripts/backup-db.sh backup` (nur auf Romans Auftrag).

## Grundsatz (gilt für alle fünf Rückbau-Tasks)
Der Rückbau ändert kein Verhalten außer dem Wegfall von YNAB-Wörtern und toten Knöpfen: Seit dem 14.12. gibt `YnabTarget.explain` nie ein Ziel (`src/Server/YnabTarget.fs:49`), jeder Weg mit YNAB-Ziel ist in der Produktion tot. Memo-Kürzung, Zukunftsfilter des Imports, Sortierung der Konten, Bob-Vertrag und Bob-Grenzen (ADR 0068) bleiben. Gespeicherte Ereignisse bleiben dekodier- und anwendbar (ADR 0013 Punkt 7), Tabellen und Spalten bleiben (kein Drop), Typ- und Tabellennamen mit `Ynab` werden nicht umbenannt (ADR 0119 Punkt 7). Tests, die nur den YNAB-Weg prüfen, fallen im selben Schritt; gemischte Tests verlieren ihren Teil „mit Ziel“; Pflichttests (RemotingPipelineTests, RemotingEndpointNegativeTests, NetworkCallGuardTests, SettingsSecretsTests) werden angepasst, nicht gelöscht. Die fünf Tasks laufen nacheinander (`Api.fs` und `Ledger/CommandHandlers.fs` stecken in mehreren). Quelle: Bestandsaufnahme des Orchestrators vom 2026-12-19 (Fundstellen mit Zeilen dort und unten).

## Aus ledger-wy10y (2026-12-20)
- ledger: Einstellungen `ledger_mirror_last_run`, `ledger_mirror_server_knowledge_*`, `ledger_mirror_full_read_generation_*` und Tabellen `ledger_account_comparisons`, `ledger_account_comparison_runs` bleiben ungenutzt (ADR 0119 Punkt 3); bei ynab-sync-h9s8f in der Doku als ungenutzt führen.
- ynab-sync: `YnabListedGroup`/`YnabListedCategoryEntry` in `YnabClient.fs` bedient nur noch die toten Teile von `CategoryList`; mit budgeting-tehy1 oder ynab-sync-h9s8f löschen.

## Aus ledger-cmd1j (2026-12-20)
- ledger: `Ledger.Persistence.saveMirroredAccount` hat in der Produktion nur den Aufrufer `saveAccount`; viele Tests nutzen es noch. Mit ynab-sync-h9s8f zusammenziehen.
- ledger: Test-Doktrin Punkt 3 nennt `MemoProbe` in `src/Tests/LedgerMemoTests.fs` als Vorbild; den Typ gibt es nicht mehr (Änderung der Doktrin nur mit Freigabe, ynab-sync-h9s8f ändert sie ohnehin).
- ledger: Kopfkommentare mehrerer Testdateien (LedgerReviewMarkTests, LedgerLenaFlagTests, LedgerMemoTests, LedgerPayeeTests, LedgerAmountTests, LedgerSplitWriteTests) nennen noch YNAB-PUT/PATCH-Tests; die verbliebenen YnabClient-Tests darin fallen mit ynab-sync-h9s8f.
- ynab-sync: In `YnabClient.fs` haben keinen Aufrufer außerhalb von YnabClient mehr (nur Tests): `updateReviewMark(Batch)`, `updateCategory(Batch)`, `updateFlag(Batch)`, `updateMemo`, `updatePayee`, `updateAmount`, `updateSplits`, `updateTransfer`, `createReplacement`, `buildReplacementBody`, `deleteTransaction`, `createTransactionOn`, `isTrackingAccount`, `transferPayeesWith`, `SplitReplacement`, `TransferAccount`, `replacementRejectedByYnab`. Fallen mit ynab-sync-h9s8f.
- Review-Lauf ledger-cmd1j (review-tests): Der Strukturwächter „keine Datei unter src/Server/Ledger referenziert den YNAB-Client“ (`StructureGuardTests.fs`, Rückbau-Wächter, von ledger-cmd1j verlangt) fällt hier mit `YnabClient`; danach übernimmt der Compiler. Die Listen „YnabClient … (Fake-Handler)“ in elf Testdateien (etwa `LedgerAmountTests.fs` `sendAmount`/`buildAmountBody`, `LedgerSplitWriteTests.fs` `sendSplits`/`sendDeleteTransaction`/`buildReplacementBody`, Memo, Payee, Flag, Prüfvermerk, Übertrag) testen YnabClient-Funktionen ohne Aufrufer; sie fallen mit.
- Review-Lauf ledger-cmd1j (review-frontend): `confirmEntryIsNew: Guid -> Async<Result<PushToYnabWriteBack, string>>` liefert immer `WrittenInBbOnly`; beim Schnitt am Vertrag auf `Result<unit, string>` verengen, ebenso die übrigen `…WriteBack`-Ergebnistypen (Kann-Sammlung ledger).

## CLAUDE.md-Diff (von Roman freigegeben am 2026-12-20)
Wendet der Conductor bei der Integration an; der Worker ändert CLAUDE.md nicht.
- Zeile 4: „YNAB bleibt Projektion und Fallback, solange BB eine Fähigkeit noch nicht hat.“ → „YNAB ist seit ADR 0119 (Dezember 2026) ausgebaut; gespeicherte YNAB-Ereignisse bleiben lesbar.“
- Kassenbuch: „Der **Spiegel** zieht YNABs Zustand nach.“ → „Bis Dezember 2026 zog ein Spiegel YNABs Zustand nach und BB pushte seine Entscheidungen zu YNAB; beides ist entfernt (ADR 0119).“; der Bullet **BB entscheidet, YNAB wird nachgezogen** entfällt.
- **Lena fragen**: „setzt in YNAB ein Flag“ → „setzt an der Buchung ein Flag“.
- „Live-Dienste (YNAB, Comdirect)“ → „Live-Dienste (Comdirect, ING)“.
- Laufzeitfallen: die zwei Zeilen „Beträge sind im Modell `Money` (decimal), an der YNAB-Grenze Milliunits … verwirft YNAB die Buchung still.“ → „Beträge sind im Modell `Money` (decimal), in SQLite Milliunits (`int64`).“
- README-Deltas, Prüfung 8: „(etwa ein Satz über den Weg mit YNAB-Ziel)“ → „(etwa ein Satz über einen stillgelegten Weg)“.

## Aus budgeting-tehy1 (2026-12-20)
- `LineOutcome`-Fälle `Failed`, `ChangedInYnab`, `WithdrawnInBb` (Shared) entstehen in einem neuen Lauf nicht mehr (nur gespeicherte Alt-Ergebnisse bei Wiederholung einer Befehls-Id); die Client-Zweige in `TargetsView.fs` (`outcomeLook`), `Balance.fs` (`failureReason`), `Moves.fs` (`moveLine`) sind als nicht erreichbar kommentiert. Mit dieser Task abbauen, wenn die Alt-Ergebnisse dabei lesbar bleiben.
- `YnabCategory.Hidden` hat als letzten Erzeuger die Decoder in `YnabClient.fs`; mit ihnen fällt der Zweig „Versteckt (n)“ in `CategoryPicker` und `CategoryMultiSelect` samt Styleguide-Beispiel.
- Strukturwächter „Budgeting ohne YnabClient“ (`StructureGuardTests.fs`, Rückbau-Wächter, von budgeting-tehy1 verlangt) fällt mit `YnabClient`, danach prüft der Compiler.
- `Api.bbChainSource` hat in der Produktion keinen Aufrufer mehr (nur Tests und Strukturwächter); prüfen, ob es samt Wächtermuster wegfällt.
- Der Kassenbuch-Teil der Styleguide-Route nennt noch „YNAB nicht erreichbar“ (Styleguide/View.fs um 1909, 2084, 2850, 2857).

## Verifier note (iteration 1)
FAIL, likely-fixable. Code, Tests, `BB_VERIFY_FULL=1 ./verify.sh` (PASS, dotnet 6489 grün und 4 übersprungen, node 538) und Sweeps (63 von 63) halten; `check:readme-delta` für alle sieben BCs Exit 0. Endstände nach Delta und Handpaaren beschreiben YNAB noch als heutigen Zustand, die Abschluss-Suche führt alle Stellen als „historisch“:
- budgeting `## Classification` (Z. 12–13): „das Budget ist die Fähigkeit, die am stärksten an YNAB bindet. Ohne sie bleibt YNAB unverzichtbar.“
- budgeting **Anwendung** (Z. 146): „Beträge auf 10 Milliunits (YNAB rundet sonst still)“.
- categorization `## Purpose` (Z. 4): „Ordnet geholten Transaktionen automatisch YNAB-Kategorien zu“.
- ledger `## Purpose` (Z. 12): „YNAB-API-Verkehr (`ynab-sync`)“.
- ledger `## Oberfläche` (Z. 559–560): „die Arbeit, für die Roman heute YNAB öffnet“.
- ledger „Rückfrage an Lena“ (Z. 608): „das YNAB-Flag ist die Umsetzung dahinter“.
- banking-import **Invariante Duplikatprüfung** (Z. 92): „sie fällt mit dem Rückbau“; die Tabelle bleibt (ADR 0119, kein Drop).
Hinweis für die Prüfliste: `scripts/deploy-rules.sh` ohne Argument fügt jetzt hinzu, `--clear` löscht jetzt wirklich alle Regeln der Live-Datenbank.

## Verifier note (iteration 2)
FAIL, likely-fixable, nur Buchhaltung. `git diff --quiet bd4796e2 HEAD` Exit 0, das `VERIFY: PASS` aus Iteration 1 gilt weiter; `check:readme-delta` für alle sieben BCs Exit 0; die sieben Mängel aus Iteration 1 sind behoben, kein weiterer Präsens-Satz, Stichproben der neuen NEU-Texte stimmen am Code. Mangel: Die Zeile ynab-sync der Abschluss-Suche im OUTCOME stammte aus dem Endstand von Iteration 1 (51 statt 49 Trefferzeilen, Nummern verschoben). Der Conductor hat die Zeile aus dem Endstand von Iteration 2 neu erzeugt (Trefferzeile unverändert gegenüber `main` = historisch, sonst nachgezogen) und als `ynab-sync-h9s8f.iter-3.md` abgelegt; sonst unverändert, `check:readme-delta --hand` darauf Exit 0. Keine dritte Worker-Iteration.

## Outcome

Der YNAB-Code ist gelöscht und der Kontext ynab-sync stillgelegt (ADR 0119). `grep -rn "YnabClient\|YnabTarget" src/` ist leer.

**Gelöscht:** `src/Server/YnabClient.fs`, `src/Server/YnabTarget.fs` (samt `WithoutYnabText`), `src/Tests/YnabClientTests.fs`, `YnabTargetTests.fs`, `YnabIntegrationTests.fs`, `SplitPushTests.fs` (nur Encoder des YNAB-Clients), `WithoutYnabSwitchTests.fs` (nur der Schalter, die zwei Fälle stehen in LedgerCashBookingTests und BotApiTests), `scripts/test-ynab.fsx` samt Abschnitt in `scripts/README.md`. In elf Ledger-Testdateien fielen die Listen „YnabClient … (Fake-Handler)“ samt `FakeHandler`, dazu die Decoder- und Abruftests in BudgetingTests, TargetsApplyTests, CategoryAdminTests, CategoryLayoutTests, CategoryGroupLayoutTests, ManualTransactionTests und LedgerAccountSourceTests; die Kopfkommentare sind nachgezogen. Die zwei Rückbau-Strukturwächter (Budgeting und Ledger ohne YnabClient) fielen mit dem Modul, der Compiler übernimmt. `Api.bbChainSource` (ohne Aufrufer) fiel samt Wächtermuster, der Test liest `bbChainSourceWith liveRunningChainPort`. Ohne Verwender fielen in `src/Shared/Domain.fs` `YnabBudget`, `YnabBudgetId`, `YnabPayee`, `YnabPayeeId`, `YnabBudgetWithAccounts`, `YnabTransaction` (in keinem Remoting-Vertrag). `Server.Api.importTargetOfAccountWith` liest kein YNAB-Ziel mehr (ohne Import-Konto immer `importAccountMissingText`, `importNotConfiguredText` entfiel).

**Neu (TDD):** `Persistence.Settings.removeWithoutYnabSinceOn` löscht `without_ynab_since` einmal hinter der Marke `remove-without-ynab-since` in `settings_migrations` (gemeinsamer Kern `removeSettingsOnceOn` mit `removeYnabSecretsOn`), aufgerufen über `removeStoredWithoutYnabSince` in `src/Server/Program.fs` nach `initializeDatabase`. Tests: `withoutYnabSinceRemovalTests` in `src/Tests/SettingsSecretsTests.fs` (erster Start löscht, zweiter Start ändert nichts, Marke unabhängig von der Token-Marke), Anschluss `isWithoutYnabSinceRemovalWired` in `src/Tests/StructureGuardTests.fs` mit Gegenbeweis (fehlt, zu früh, zu spät, nur Kommentar).

**NetworkCallGuardTests** (`src/Tests/NetworkCallGuardTests.fs`): Netz-Module und Gegenbeweise auf Comdirect (`getFirstTransactionsPage`) und ING umgestellt; der Host von YNAB bleibt als Verbot: neu `findYnabHostMentions` mit dem Test „kein Quelltext unter src/ nennt einen Host von YNAB“ (Server, Shared, Client, Tests) und Gegenbeweis (Code, Kommentar, Testfall ohne Schalter). Pflichttests SettingsSecretsTests, RemotingPipelineTests, RemotingEndpointNegativeTests, NetworkCallGuardTests angepasst, nicht gelöscht.

**Client:** Der Zweig „Versteckt (n)“ ist aus `CategoryPicker` und `CategoryMultiSelect` entfernt (`Layout.Hidden`/`HiddenCount`, `navigableRows` ohne Parameter, `HiddenCategoriesExpanded`/`ToggleHiddenCategoriesExpanded` im Kassenbuch), samt Styleguide-Beispiel; die Styleguide-Route nennt statt „YNAB nicht erreichbar“ einen Datenbankfehler. Das Feld `YnabCategory.Hidden` in Shared bleibt (immer falsch, Kann-Zeile), damit keine Fable-Fixtures brechen.

**Doku, Regeln, Standards:** `.claude/rules/test-doctrine.md` (Punkt 3 Vorbild `Probe` in `IngSettingsTests.fs` statt `MemoProbe`, Punkt 12 Comdirect und ING plus Host-Verbot, Punkt 14, Punkt 18 Vorbild `IngCamt052Tests.fs`), `.claude/rules/semantic-messaging.md`, `standards/backend/overview.md`, `standards/frontend/styleguide.md`, `scripts/README.md`, `README.md`, `.env.example`. CLAUDE.md ist unverändert (den freigegebenen Diff wendet der Conductor an).

**Abweichungen aus der Task:**
- `scripts/import-rules.fsx` lud `YnabClient.fs` und holte Kategorien aus YNAB. Es liest die Kategorien jetzt aus BBs Kategorienliste in derselben Datenbank (`budget_category_list_categories`, ohne gelöschte); `scripts/deploy-rules.sh` hat dazu die Form `deploy-rules.sh [--clear]` und `--list` (Kategorien statt Budgets), ohne Budget-Namen und ohne `.env`-Pflicht. Geprüft mit `--list` auf einer erfundenen Datenbank im Scratchpad, nicht gegen die Live-Datenbank. Vorher hätte der Aufruf aus CLAUDE.md (`deploy-rules.sh --clear`) `--clear` als Budget-Namen gelesen.
- Zusätzlich nachgezogen: `README.md` (Wurzel), `.env.example`, Fixture-Texte „YNAB nicht erreichbar“ in `scripts/layout-states.mjs`, `scripts/ledger-memo.test.mjs`, `scripts/ledger-split-editor.test.mjs` (jetzt „Datenbankfehler“), die versteckte Kategorie in `scripts/ledger-filter-bar.mjs` entfernt.
- `LineOutcome`-Fälle `Failed`, `ChangedInYnab`, `WithdrawnInBb` nicht abgebaut: gespeicherte Ergebnisse einer wiederholten Befehls-Id können sie tragen, ein Abbau braucht einen Decoder für Alt-Ergebnisse (Kann-Zeile budgeting).
- `saveMirroredAccount` nicht zusammengezogen, `confirmEntryIsNew` nicht verengt (Verhaltens- bzw. Vertragsänderung über die Löschung hinaus, Kann-Zeilen ledger).

**Iteration 2** (nach Verifier-FAIL): geändert ist nur der RESULT-Block. `git diff --quiet bd4796e2 HEAD` im Worktree endet mit Exit 0, `git status --porcelain` ist leer; das `VERIFY: PASS` aus Iteration 1 gilt weiter. Nachgezogen sind die sieben Sätze aus dem Verifier-Befund (budgeting Classification und Rundung bei Targets anwenden, categorization Purpose, ledger Purpose, Oberfläche und Rückfrage an Lena, banking-import Invariante Duplikatprüfung) und weitere Sätze im Präsens nach dem Durchlesen der Endstände: banking-import Classification und „aktuelle YNAB-Id“, budgeting Snooze, YNABs Lesart, Grenze 200 Aufrufe, Übertragskonto, Gruppen-API, categorization Classification, ledger Abweichung, `getLedgerAccounts`, Split-Zeilen-Übertrag, Barbuchung ohne import_id, Übertrag setzen, „YNAB erfährt … nichts“ (zweimal), Zielwechsel (zweimal), Gegenbuchung, Umverknüpfung, Geräte, Prüfen, Kategoriewechsel, design-system Vision-Zitat, ynab-sync Transfer-Payee, Transfer-Ziel-Filter, Lesepfad, 404.

**Prüfungen:** `./verify.sh` → `VERIFY: PASS` (dotnet 6489 grün, 4 übersprungen wie vorher hinter `RUN_INTEGRATION_TESTS`, node 538 grün). `npm run test:sweeps` → 63 von 63 grün (layout 42, fokus 4, tastatur 17).

**README-Deltas:** Block `README_DELTA` (ynab-sync, Bullet **Ohne YNAB (Schalter)**) und die Handpaare unten. Weitere BCs als Dateien, je mit `npm run check:readme-delta -- --bc <bc> --delta <datei> --hand <datei>` Exit 0:
- banking-import: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ynab-sync-h9s8f.delta-banking-import.iter-2.json` (`[]`), `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ynab-sync-h9s8f.hand-banking-import.iter-2.md` (7 Paare)
- budgeting: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ynab-sync-h9s8f.delta-budgeting.iter-2.json` (`[]`), `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ynab-sync-h9s8f.hand-budgeting.iter-2.md` (12 Paare)
- categorization: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ynab-sync-h9s8f.delta-categorization.iter-2.json` (`[]`), `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ynab-sync-h9s8f.hand-categorization.iter-2.md` (5 Paare)
- design-system: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ynab-sync-h9s8f.delta-design-system.iter-2.json` (`[]`), `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ynab-sync-h9s8f.hand-design-system.iter-2.md` (5 Paare)
- infrastructure: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ynab-sync-h9s8f.delta-infrastructure.iter-2.json` (`[]`), `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ynab-sync-h9s8f.hand-infrastructure.iter-2.md` (4 Paare)
- ledger: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ynab-sync-h9s8f.delta-ledger.iter-2.json` (`[]`), `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ynab-sync-h9s8f.hand-ledger.iter-2.md` (24 Paare)
- ynab-sync: Delta auch als `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ynab-sync-h9s8f.delta-ynab-sync.iter-2.json`, Handpaare auch als `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ynab-sync-h9s8f.hand-ynab-sync.iter-2.md` (19 Paare)
- factsheets: keine Änderung nötig.

**Ganz nachlesen:** Das Gate meldet für alle sieben Prüfungen „keine Einträge“.

**Handänderungen ynab-sync-README:**
- ALT: Vermittelt in **beide Richtungen** zwischen Kassenbuch (`ledger`) und YNAB (seit ADR 0012, 2026-09-06). **Push:** bis ledger-cmd1j BB-geführte Entscheidungen des Kassenbuchs nach YNAB, mit Respekt vor YNABs eigenem Import-ID-Dedup (den Push kategorisierter Transaktionen aus dem Bank-Import gibt es seit banking-import-h71zn nicht mehr); seit ledger-cmd1j pusht das Kassenbuch nichts mehr (ADR 0119), seit budgeting-tehy1 schreibt auch das Budget nichts mehr nach YNAB. **Spiegel:** bis ledger-wy10y YNABs Zustand (Konten, Buchungen, Änderungen) ins Kassenbuch holen; seit dem 14.12.2026 lief er nicht mehr, mit ledger-wy10y ist er entfernt (ADR 0119). Stellt außerdem YNAB-Strukturen (Budgets/Accounts/Categories/Payees) zum Auswählen bereit. Die Spiegel-*Mechanik* (Delta, Intervall, Rate-Limit) lebte bis ledger-wy10y hier; seine Ereignisse bleiben im `ledger` lesbar.
  NEU: **Stillgelegt seit ynab-sync-h9s8f (ADR 0119).** Bis Dezember 2026 vermittelte der Kontext in **beide Richtungen** zwischen Kassenbuch (`ledger`) und YNAB (seit ADR 0012, 2026-09-06): **Push** BB-geführter Entscheidungen nach YNAB (aus dem Kassenbuch bis ledger-cmd1j, aus dem Bank-Import bis banking-import-h71zn, aus dem Budget bis budgeting-tehy1) und **Spiegel** von YNABs Zustand ins Kassenbuch (bis ledger-wy10y, seit dem 14.12.2026 lief er nicht mehr). Mit ynab-sync-h9s8f sind der YNAB-Client (`src/Server/YnabClient.fs`), die Entscheidung YNAB-Ziel (`src/Server/YnabTarget.fs`), die Live-Tests gegen YNAB und `scripts/test-ynab.fsx` gelöscht; kein Code ruft YNAB, `NetworkCallGuardTests` meldet jeden Host von YNAB im Quelltext. Es bleiben gespeicherte Ereignisse mit YNAB-Herkunft (im `ledger` und im `budgeting` lesbar und anwendbar), Typ-, Tabellen- und Einstellungsnamen mit `Ynab` (ADR 0119 Punkt 7) und die geteilten Split-Typen in `src/Shared/Domain.fs`. Die Begriffe unten beschreiben, was bis dahin galt, soweit nicht anders gesagt.
- ALT: **core** (bis ADR 0119) — ohne sauberen, dedup-sicheren Push war das Tool wertlos; seit ledger-cmd1j pusht BB keine Buchung mehr. Zugleich **Conformist** gegenüber der YNAB-API: BB ordnet sich YNABs Datenmodell unter.
  NEU: **stillgelegt** seit ynab-sync-h9s8f (ADR 0119). Bis dahin **core** (ohne sauberen, dedup-sicheren Push war das Tool wertlos; seit ledger-cmd1j pushte BB keine Buchung mehr) und **Conformist** gegenüber der YNAB-API: BB ordnete sich YNABs Datenmodell unter.
- ALT: - **YNAB** — externes Upstream/Downstream-System (über Personal Access Token; in der Produktion liegt seit ynab-sync-km6rx keiner mehr in den Einstellungen).
  NEU: - **YNAB** — bis ADR 0119 externes Upstream/Downstream-System über Personal Access Token; ein Token liegt seit ynab-sync-km6rx nicht mehr in den Einstellungen, seit ynab-sync-h9s8f ruft kein Code YNAB.
- ALT: der Encoder in `YnabClient` ist seitdem Server-Code ohne Aufrufer bis ynab-sync-h9s8f.
  NEU: der Encoder in `YnabClient` ist mit ynab-sync-h9s8f gelöscht.
- ALT: `transferPayeeByAccount` und `resolveSplits` in `YnabClient` sind Server-Code ohne Aufrufer bis ynab-sync-h9s8f.
  NEU: `transferPayeeByAccount` und `resolveSplits` sind mit `YnabClient` in ynab-sync-h9s8f gelöscht.
- ALT: - **YnabBudget / YnabAccount / YnabCategory / YnabPayee** — gespiegelte YNAB-Strukturen zur Auswahl. `YnabAccount` trägt `OnBudget`/`Closed` (aus YNABs `on_budget`/`closed`), damit der Transfer-Ziel-Picker auf **offene On-Budget-Konten** filtern kann.
  NEU: - **YnabBudget / YnabAccount / YnabCategory / YnabPayee** — bis ledger-wy10y gespiegelte YNAB-Strukturen zur Auswahl; `YnabBudget` und `YnabPayee` sind mit ynab-sync-h9s8f gelöscht. `YnabAccount` und `YnabCategory` bleiben als Typen der Auswahl (der Name bleibt, ADR 0119 Punkt 7) und kommen aus dem Kassenbuch und aus BBs Kategorienliste; `YnabAccount` trägt `OnBudget`/`Closed`, damit der Transfer-Ziel-Picker auf **offene On-Budget-Konten** filtern kann.
- ALT: `buildManualTransactionBody` in `YnabClient` ist Server-Code ohne Aufrufer bis ynab-sync-h9s8f.
  NEU: `buildManualTransactionBody` ist mit `YnabClient` in ynab-sync-h9s8f gelöscht.
- ALT: (der Encoder ist seitdem Server-Code ohne Aufrufer bis ynab-sync-h9s8f)
  NEU: (der Encoder ist mit ynab-sync-h9s8f gelöscht)
- ALT: - **Ladefehler** (ynab-sync-k3vq8, seit banking-import-d0fey nur Quick Add): Scheitert das Laden der Quick-Add-Kategorien, erscheint der Fehlertext als Toast, nur auf der Seite Quick Add und nicht, solange derselbe Text noch sichtbar ist (`shouldShowLoadFailure`). Die Kategorien laden auch im Hintergrund auf anderen Seiten, dort bleibt ihr Fehler still. Das Split-Sheet im Import, die Konten im Import und die wartende Barabhebungs-Zeile sind mit dem Sync-Ablauf entfallen (ADR 0093).
  NEU: - **Ladefehler** (ynab-sync-k3vq8, entfallen mit der Seite Quick Add in ledger-ea70s): Scheiterte das Laden der Quick-Add-Kategorien, erschien der Fehlertext als Toast, nur auf der Seite Quick Add und nicht, solange derselbe Text noch sichtbar war (`shouldShowLoadFailure`). Das Split-Sheet im Import, die Konten im Import und die wartende Barabhebungs-Zeile entfielen schon mit dem Sync-Ablauf (ADR 0093).
- ALT: und `without_ynab_since` trägt den Zeitpunkt.
  NEU: und `without_ynab_since` trug den Zeitpunkt, bis der Serverstart sie mit ynab-sync-h9s8f löschte.
- ALT: - **YnabTransaction** — Invariante: gültige ImportId; bei Splits Summe == Amount und ≥2 Teile.
  NEU: - **YnabTransaction** — historisch (bis ledger-cmd1j, der Typ ist mit ynab-sync-h9s8f gelöscht): Invariante: gültige ImportId; bei Splits Summe == Amount und ≥2 Teile.
- ALT: - *RefreshYnabStructures* (Budgets/Accounts/Categories/Payees laden).
  NEU: - *RefreshYnabStructures* (Budgets/Accounts/Categories/Payees laden): entfallen, die Abrufe mit ledger-wy10y und ynab-sync-km6rx, der YNAB-Client mit ynab-sync-h9s8f.
- ALT: - **Conformist zu:** YNAB-API (Datenmodell, Dedup, Cleared-/Transfer-Semantik).
  NEU: - **Conformist zu:** YNAB-API (Datenmodell, Dedup, Cleared-/Transfer-Semantik), bis ynab-sync-h9s8f (ADR 0119).
- ALT: - Rate-Limit-Handling bei größeren Batches (YNAB ~200 req/h)?
  NEU: - ~~Rate-Limit-Handling bei größeren Batches (YNAB ~200 req/h)?~~ Gegenstandslos seit ynab-sync-h9s8f (ADR 0119).
- ALT: (die gespeicherten Einstellungen bleiben ungenutzt stehen).
  NEU: (die gespeicherten Einstellungen `ledger_mirror_last_run`, `ledger_mirror_server_knowledge_*` und `ledger_mirror_full_read_generation_*` bleiben ungenutzt stehen, ADR 0119 Punkt 3).
- ALT: Ein Transfer wird bei YNAB **ausschließlich** über deren `payee_id` kodiert (kein `transfer_account_id`). BB spiegelt Payees nicht;
  NEU: Ein Transfer wurde bei YNAB **ausschließlich** über deren `payee_id` kodiert (kein `transfer_account_id`). BB spiegelte Payees nie;
- ALT: jedes YNAB-Konto trägt eh eine auto-erzeugte Transfer-Payee, der Filter schließt nichts technisch Notwendiges aus;
  NEU: jedes YNAB-Konto trug eh eine auto-erzeugte Transfer-Payee, der Filter schloss nichts technisch Notwendiges aus;
- ALT: YNAB nennt die Payee einer Übertrags-Zeile
  NEU: YNAB nannte die Payee einer Übertrags-Zeile
- ALT: (YNAB antwortet 404)
  NEU: (YNAB antwortete 404)

**Abschluss-Suche** (Endstand nach Delta und Handpaaren, gesucht: YNAB, Ynab, ynab, `YnabClient`, `YnabTarget`, Token, `without_ynab_since`, Spiegel; Zeilennummern der Endstände). Jeder Satz, der `YnabClient`, `YnabTarget`, `without_ynab_since`, „Versteckt (n)“, das Import-Ziel mit YNAB-Ziel oder „ohne Aufrufer bis ynab-sync-h9s8f“ nennt, ist nachgezogen; die übrigen Treffer sind Historie mit „bis …“/„entfallen“, gespeicherte Ereignisse oder bleibende Namen. „Nachgezogen“ nennt jede Zeile, die Delta oder Handpaare ändern (auch Zeilen, die danach kein YNAB-Wort mehr tragen).
- banking-import (18 Zeilen mit YNAB/Ynab/ynab/Spiegel/without_ynab_since, 10 nur mit Token): nachgezogen Zeile 9, 47, 49, 57, 85, 91–92; historisch, gespeichertes Ereignis, Beschreibung von YNABs Modell oder bleibender Typ-/Schlüsselname (ADR 0119 Punkt 7) Zeile 21, 23, 34, 39, 41, 52–53, 56, 64, 70, 78, 80, 83; Token in anderer Bedeutung (OAuth der Comdirect, Bob, Design-Token, guard:tokens) Zeile 26, 29, 36–38, 58, 115, 122–124.
- budgeting (110 Zeilen mit YNAB/Ynab/ynab/Spiegel/without_ynab_since, 1 nur mit Token): nachgezogen Zeile 12, 47, 89, 95–96, 118, 135, 142, 145, 170, 177; historisch, gespeichertes Ereignis, Beschreibung von YNABs Modell oder bleibender Typ-/Schlüsselname (ADR 0119 Punkt 7) Zeile 5, 9, 18–19, 22, 28, 30–34, 36, 44–46, 49, 51, 53–54, 56, 69–72, 74–88, 90–91, 94, 97–99, 102, 104–109, 114–117, 119–120, 122–123, 126, 128–132, 134, 136–141, 150–158, 161, 163, 165–169, 181, 194, 196–200, 202, 204–205; Token in anderer Bedeutung (OAuth der Comdirect, Bob, Design-Token, guard:tokens) Zeile 191.
- categorization (8 Zeilen mit YNAB/Ynab/ynab/Spiegel/without_ynab_since, 1 nur mit Token): nachgezogen Zeile 4, 9, 22, 25, 41; historisch, gespeichertes Ereignis, Beschreibung von YNABs Modell oder bleibender Typ-/Schlüsselname (ADR 0119 Punkt 7) Zeile 44, 49, 70; Token in anderer Bedeutung (OAuth der Comdirect, Bob, Design-Token, guard:tokens) Zeile 81.
- design-system (6 Zeilen mit YNAB/Ynab/ynab/Spiegel/without_ynab_since, 25 nur mit Token): nachgezogen Zeile 19, 56, 78, 93; historisch, gespeichertes Ereignis, Beschreibung von YNABs Modell oder bleibender Typ-/Schlüsselname (ADR 0119 Punkt 7) Zeile 12, 89; Token in anderer Bedeutung (OAuth der Comdirect, Bob, Design-Token, guard:tokens) Zeile 6, 20, 26–27, 29, 32, 50, 52–54, 62, 65, 75, 95, 100, 105, 108–109, 113, 122, 126, 132, 231, 243, 310.
- factsheets (4 Zeilen mit YNAB/Ynab/ynab/Spiegel/without_ynab_since, 0 nur mit Token): nachgezogen Zeile keine; historisch, gespeichertes Ereignis, Beschreibung von YNABs Modell oder bleibender Typ-/Schlüsselname (ADR 0119 Punkt 7) Zeile 81, 98, 151, 215; Token in anderer Bedeutung (OAuth der Comdirect, Bob, Design-Token, guard:tokens) Zeile keine.
- infrastructure (4 Zeilen mit YNAB/Ynab/ynab/Spiegel/without_ynab_since, 4 nur mit Token): nachgezogen Zeile 47, 53, 101; historisch, gespeichertes Ereignis, Beschreibung von YNABs Modell oder bleibender Typ-/Schlüsselname (ADR 0119 Punkt 7) Zeile 56; Token in anderer Bedeutung (OAuth der Comdirect, Bob, Design-Token, guard:tokens) Zeile 11, 60, 89, 94.
- ledger (244 Zeilen mit YNAB/Ynab/ynab/Spiegel/without_ynab_since, 2 nur mit Token): nachgezogen Zeile 12, 42, 110, 185, 187, 249–250, 252–253, 295, 297, 302, 421, 496, 526, 558, 565, 592, 596, 605, 647; historisch, gespeichertes Ereignis, Beschreibung von YNABs Modell oder bleibender Typ-/Schlüsselname (ADR 0119 Punkt 7) Zeile 7, 22, 28, 31, 33–34, 38, 43–45, 47, 49, 56–57, 59, 73–75, 77, 79, 81–82, 84, 86–89, 91–93, 96, 100, 103–104, 150, 155, 165, 182–183, 189–190, 193–194, 196–198, 200–201, 206–208, 213–215, 218, 220–223, 228, 230–232, 234–237, 241–244, 246, 248, 251, 254–264, 267–269, 275–276, 278–279, 282–290, 294, 296, 298–301, 303–304, 306–307, 313, 318–319, 328–329, 331–348, 351–353, 357, 359–365, 367–376, 378, 384–385, 399, 407–408, 410–412, 414–415, 417, 420, 424, 426, 431, 433–434, 436, 440–441, 445, 448, 451–452, 457, 460–464, 470–471, 476–477, 479–482, 485, 489, 494, 499–500, 505, 507–510, 520, 523–525, 528, 530, 532, 542, 559–560, 567, 639–641, 645–646, 663, 670–671; Token in anderer Bedeutung (OAuth der Comdirect, Bob, Design-Token, guard:tokens) Zeile 309, 657.
- ynab-sync (49 Zeilen mit YNAB/Ynab/ynab/Spiegel/without_ynab_since, 1 nur mit Token): nachgezogen Zeile 4, 7, 11, 33, 38, 40, 43, 48, 62, 66, 68, 71–74, 78, 87, 96, 121; historisch, gespeichertes Ereignis, Beschreibung von YNABs Modell oder bleibender Typ-/Schlüsselname (ADR 0119 Punkt 7) Zeile 1, 10, 14–17, 28, 37, 39, 45, 52–55, 59–60, 69, 75, 79, 82–83, 86, 88–89, 91, 95, 97, 111, 114, 116; Token in anderer Bedeutung (OAuth der Comdirect, Bob, Design-Token, guard:tokens) Zeile 108.
- context-map.md: nachgezogen über die Ersetzungen unten (Zeilen 3, 6–8, 27, 71–83, 121–124, 130–133); historisch oder Beschreibung von YNABs Modell Zeilen 10, 33, 40, 43–44, 47–48, 53, 58–60, 114, 116–120, 134–136, 139, 141–143, 160.
- vision.md: nachgezogen über die Ersetzungen unten (neuer Revisionskopf, Zeilen 29–33, 35–37, 41, 224–225); alle übrigen Treffer (Problem, Stufen, Non-Goals, offene Fragen) sind Historie unter dem neuen Revisionskopf.
- standards/: `standards/frontend/styleguide.md` nachgezogen (Gelb ohne „nicht in YNAB“, Picker ohne „Versteckt (n)“, Kopf ohne „ohne YNAB“, Kürzel YNAB als Historie); bleiben: Zeile 30 (Vision-Zitat „angenehmer als YNAB-Web“, historisch), 546 (`ynab_quickadd_account_id`, Schlüsselname), 564 (Task-Id ynab-sync-km6rx), 808 (Kürzel YNAB für gespeicherte Ereignisse). `standards/backend/overview.md` nachgezogen (Remoting-Werte ohne `ynabApi`, Beträge, Secrets), bleibt Zeile 27 (Herkunft des Namens Milliunits, historisch).
- `.claude/rules/`: test-doctrine.md und semantic-messaging.md nachgezogen; partielle-zugriffe.md nennt nur `YnabAccountId` (Typname, bleibt).

**Ersetzungen context-map.md** (vom Conductor von Hand anzuwenden; jedes „Alt“ steht genau einmal in der Datei, geprüft whitespace-flexibel; bewusst nicht im Format „- ALT:“, damit `--hand` sie nicht auf die ynab-sync-README anwendet):
- Alt: BudgetBuddy zerfällt in sechs fachliche Bounded Contexts plus zwei Infrastruktur-Contexts.
  Neu: BudgetBuddy zerfällt in sechs fachliche Bounded Contexts plus zwei Infrastruktur-Contexts; einer davon, `ynab-sync`, ist seit ynab-sync-h9s8f stillgelegt (ADR 0119).
- Alt: `ynab-sync` wird dadurch beidseitig: es pushte bis ledger-cmd1j BBs Entscheidungen des Kassenbuchs nach YNAB und spiegelte bis ledger-wy10y YNABs Zustand ins Kassenbuch zurück (ADR 0119).
  Neu: `ynab-sync` war dadurch beidseitig: es pushte bis ledger-cmd1j BBs Entscheidungen des Kassenbuchs nach YNAB und spiegelte bis ledger-wy10y YNABs Zustand ins Kassenbuch zurück; seit ynab-sync-h9s8f ist der Context stillgelegt, kein Code ruft YNAB (ADR 0119).
- Alt: - **Purpose:** Geholten Transaktionen automatisch YNAB-Kategorien zuordnen — über eine
  Neu: - **Purpose:** Geholten Transaktionen automatisch Kategorien aus BBs Kategorienliste zuordnen (die Ids stammen aus der Zeit mit YNAB) — über eine
- Alt: - **Purpose:** In **beide Richtungen** zwischen Kassenbuch und YNAB vermitteln. Push: bis banking-import-h71zn kategorisierte Transaktionen, bis ledger-cmd1j BB-Entscheidungen des Kassenbuchs nach YNAB, mit Import-ID-Dedup; die Budget-Rückschreibung gibt es seit budgeting-tehy1 nicht mehr. Spiegel: bis ledger-wy10y YNABs Zustand (Konten, Buchungen, Änderungen) ins Kassenbuch geholt und Abweichungen erkannt, seitdem entfernt. Stellt YNAB-Strukturen (Budgets/Accounts/Categories/Payees) bereit.
  Neu: - **Purpose:** Stillgelegt seit ynab-sync-h9s8f (ADR 0119). Vermittelte bis dahin in **beide Richtungen** zwischen Kassenbuch und YNAB. Push: bis banking-import-h71zn kategorisierte Transaktionen, bis ledger-cmd1j BB-Entscheidungen des Kassenbuchs nach YNAB, mit Import-ID-Dedup, bis budgeting-tehy1 die Budget-Rückschreibung. Spiegel: bis ledger-wy10y YNABs Zustand (Konten, Buchungen, Änderungen) ins Kassenbuch geholt und Abweichungen erkannt. YNAB-Client, YNAB-Ziel und Live-Tests sind mit ynab-sync-h9s8f gelöscht; gespeicherte Ereignisse mit YNAB-Herkunft bleiben in `ledger` und `budgeting` lesbar.
- Alt: Transfer-Payee, YnabBudget/Account/Category, Spiegel-Lauf, Delta.
  Neu: Transfer-Payee, YnabBudget/Account/Category, Spiegel-Lauf, Delta (alles historisch).
- Alt: - **Classification:** stillgelegt nach ADR 0119 Punkt 8 (vorher core, Conformist gegenüber der YNAB-API).
  Neu: - **Classification:** stillgelegt seit ynab-sync-h9s8f nach ADR 0119 Punkt 8 (vorher core, Conformist gegenüber der YNAB-API).
- Alt: - **Key actors:** Roman, YNAB (externes Upstream/Downstream-System).
  Neu: - **Key actors:** Roman, YNAB (bis ADR 0119 externes Upstream/Downstream-System).
- Alt: - **ynab-sync → YNAB (extern):** **Conformist** — BB ordnet sich der YNAB-API unter (ImportId-Dedup, Delta-Sync, Cleared-Verhalten, Transfer-Semantik).
  Neu: - **ynab-sync → YNAB (extern):** bis ynab-sync-h9s8f **Conformist** — BB ordnete sich der YNAB-API unter (ImportId-Dedup, Delta-Sync, Cleared-Verhalten, Transfer-Semantik).
- Alt: schreibt seit budgeting-tehy1 nichts mehr, `YnabClient` fällt mit ynab-sync-h9s8f.
  Neu: schreibt seit budgeting-tehy1 nichts mehr, `YnabClient` ist mit ynab-sync-h9s8f gelöscht.
- Alt: (DuplicateStatus); `ynab-sync` besitzt YNABs *eigenes* Dedup (ImportId → RejectedByYnab DuplicateImportId). Die **ImportId** ist der Shared-Kernel-Begriff, der beide verbindet, und wird im Kassenbuch als Teil der Herkunft mitgeführt.
  Neu: (DuplicateStatus); `ynab-sync` besaß bis banking-import-h71zn YNABs *eigenes* Dedup (ImportId → RejectedByYnab DuplicateImportId). Die **ImportId** war der Shared-Kernel-Begriff, der beide verband, und wird im Kassenbuch weiter als Teil der Herkunft mitgeführt.

**Ersetzungen vision.md** (vom Conductor von Hand anzuwenden; jedes „Alt“ steht genau einmal in der Datei, geprüft whitespace-flexibel; bewusst nicht im Format „- ALT:“, damit `--hand` sie nicht auf die ynab-sync-README anwendet):
- EINFÜGEN direkt unter „# Vision: BudgetBuddy“ und einer Leerzeile, vor „> **Revision 2026-12-14.**“, als eigener Absatz mit Leerzeile „>“ danach:
  > **Revision 2026-12-20 (ADR 0119, ynab-sync-h9s8f).** YNAB ist ausgebaut: kein Code ruft YNAB, der Kontext `ynab-sync` ist stillgelegt, gespeicherte Ereignisse mit YNAB-Herkunft bleiben lesbar. Sätze weiter unten, die YNAB als Projektion, Spiegel, Fallback, Nachzieh-Ziel oder Ort für Reports nennen, beschreiben die Zeit bis Dezember 2026.
- Alt: YNAB bleibt so lange Projektion und Fallback, wie BudgetBuddy eine Fähigkeit noch nicht hat. Die Richtung ist, YNAB perspektivisch nicht mehr zu brauchen.
  Neu: YNAB war bis Dezember 2026 Projektion und Fallback, solange BudgetBuddy eine Fähigkeit noch nicht hatte; seit ADR 0119 ist es ausgebaut, BB führt jede Fähigkeit allein.
- Alt: Herkunft (BB-Regel, Roman in BB, Roman in YNAB, Bank-Import).
  Neu: Herkunft (BB-Regel, Roman in BB, Bank-Import; bis Dezember 2026 auch Roman in YNAB und YNAB-Spiegel, in der Historie weiter lesbar).
- Alt: Kassenbuch und Budget stehen und werden benutzt: Spiegel, Prüfvermerk, Kategorie ändern,
  Neu: Kassenbuch und Budget stehen und werden benutzt: Prüfvermerk, Kategorie ändern,
- Alt: demselben Muster (**BB entscheidet, YNAB wird nachgezogen**).
  Neu: demselben Muster (**BB entscheidet**; bis Dezember 2026 wurde YNAB nachgezogen).
- Alt: Budget), und das sieht man. YNAB bleibt Spiegel und Ort für Reports, bis BB sie hat.
  Neu: Budget), und das sieht man. Spiegel und Reports in YNAB gibt es seit ADR 0119 nicht mehr.
- Alt: **In-Scope = eine Fähigkeit, die heute in YNAB liegt, nach BB holen, so dass BB sie führt und YNAB nachgezogen wird.
  Neu: **In-Scope = eine Fähigkeit, die bis Dezember 2026 in YNAB lag, in BB führen (nachgezogen wird YNAB seit ADR 0119 nicht mehr).

**Auflösung Kann-Sammlung ynab-sync-k9r4v** (danach kann die Task geschlossen werden):
- Punkt 1 `createTransactionFor`: erledigt, `YnabClient.fs` ist gelöscht.
- Punkt 2 Leaks: `save_ynab_token` gegenstandslos (entfallen mit ynab-sync-km6rx); `save_sync_settings` und `save_lena_flag_color` erledigt, sie geben seit ynab-sync-km6rx den festen Satz `settingsSaveFailedText` und loggen (`src/Server/Api.fs` 325, 339). Nichts zieht nach infrastructure.
- Laufzustand „Token speichern“, Fall `SettingsError.WithoutYnab`, unlesbarer Zeitpunkt „ohne YNAB“, `readSince`/`figures` außerhalb `try`, Karte „YNAB Verbindung“: gegenstandslos (mit ynab-sync-km6rx entfallen).
- Punkt 3 Übertragszeile als „Inflow“ in YNAB: gegenstandslos, BB pusht nichts.
- Rundungs-Verdrahtung `isOnlyInBb`: gegenstandslos, die Funktion gibt es seit budgeting-tehy1 nicht mehr.
- `AppSettingsView` liefert Konten nur mit Token: erledigt (`Api.fs` 84 und 132 lesen die Konten ohne Token).
- `importAccountNotMirroredText` rät zu „Jetzt spiegeln“: erledigt. `quickAddAccountNotMirroredText` (`Ledger/QueryHandlers.fs` 1275) sagt es noch: zieht nach Kann-Sammlung ledger.
- Select der Karte „Konten“ mit geschlossenem gespeichertem Konto: zieht nach Kann-Sammlung ledger.

**Kann-Zeilen je BC:**
- ledger: `quickAddAccountNotMirroredText` nennt „Jetzt spiegeln“ (gibt es nicht mehr); Satz ohne Spiegel.
- ledger: Karte „Konten“ zeigt bei geschlossenem gespeichertem Import- oder Quick-Add-Konto „Konto wählen…“ (`Settings/View.fs` um 248); gespeichertes Konto mit „(geschlossen)“ in die Optionen.
- ledger: `Ledger.Persistence.saveMirroredAccount` mit seinem einzigen Produktionsaufrufer `saveAccount` zusammenziehen (viele Tests nutzen es).
- ledger: `confirmEntryIsNew` und die übrigen `…WriteBack`-Ergebnistypen auf `Result<unit, string>` verengen (Vertrag in Shared, Fixtures mitziehen).
- ledger: `reviewMarkHintTitle` „Prüfvermerk nicht in YNAB“ und der Zweig `ReviewMarkSendFailed` im Client prüfen; vermutlich ohne Erzeuger seit ledger-cmd1j.
- ledger: Doc-Kommentare in `src/Server/Ledger/Events.fs` (etwa `EntryTransferTargetSetInBbPayload`: „Trägt, was der Push braucht … damit der Spiegel danach keine Änderung sieht“) beschreiben Push und Spiegel im Präsens.
- design-system: Feld `YnabCategory.Hidden` in `src/Shared/Domain.fs` ist immer falsch und hat keinen Leser im Client mehr; mit allen Fixtures (F# und `scripts/*.mjs`) entfernen.
- budgeting: `LineOutcome`-Fälle `Failed`, `ChangedInYnab`, `WithdrawnInBb` mit einem Decoder für gespeicherte Alt-Ergebnisse abbauen (Client-Zweige `outcomeLook`, `failureReason`, `moveLine`).
- ledger: `duplicateAlreadyInYnabText` „Die Buchung ist schon in YNAB“ (`Ledger/CommandHandlers.fs` 185) nennt YNAB in einer Ablehnung von *WartendeÜbernehmen*; Satz für eine verknüpfte Buchung ohne YNAB.
- banking-import: `liveResolveTargetOfAccountWith` und `liveIngImportTargetWith` tragen den Parameter `setting`, der seit ynab-sync-h9s8f nichts mehr liest (`_setting`); mit den Struktur-Wächtermustern entfernen.

**Prüflisten-Vorschläge:**
- (a) `/styleguide`, PC und Handy 412 px, Sektion 25 „Kategorienauswahl mit Mehrfachauswahl“ und Sektion 26 „Kategorie-Picker“: kein Abschnitt „Versteckt (n)“ mehr, Toast- und Feldfehler-Beispiele zeigen „Datenbankfehler …“ statt „YNAB nicht erreichbar“. In BB selbst ändert sich nichts Sichtbares, weil der Server seit budgeting-tehy1 keine versteckte Kategorie liefert (`Categories.pickerEntries`).
- (d) Nach dem nächsten Deploy (vorher `scripts/backup-db.sh backup`, nur auf Romans Auftrag): im Server-Log einmal „Einstellung „ohne YNAB seit“ gelöscht“; ein zweiter Neustart schreibt die Zeile nicht.
- (b) Vom Worker entschieden: `scripts/deploy-rules.sh` verhält sich anders. Vorher verlangte es einen Budget-Namen als erstes Argument (`deploy-rules.sh "Budget" [--clear]`), der Aufruf aus CLAUDE.md `deploy-rules.sh --clear` las `--clear` als Budget-Namen und löschte nichts. Jetzt fügt es ohne Argument neue Regeln hinzu, `--clear` löscht wirklich alle Regeln der Live-Datenbank und importiert neu, `--list` zeigt BBs Kategorien statt YNAB-Budgets; die Kategorien kommen aus BBs Kategorienliste statt aus YNAB. Grund: das Skript lud `YnabClient.fs` und wäre ohne Umbau gar nicht gelaufen. Vorher und nachher stehen in `scripts/deploy-rules.sh` (Kopf und `usage`). Frage an Roman: passt das, oder soll `--clear` eine Rückfrage im Skript bekommen? Der Aufruf bleibt nach CLAUDE.md nur nach Rückfrage erlaubt.