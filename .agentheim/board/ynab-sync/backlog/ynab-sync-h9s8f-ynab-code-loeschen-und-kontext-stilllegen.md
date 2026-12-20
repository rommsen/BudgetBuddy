---
id: ynab-sync-h9s8f
title: "YNAB-Rückbau 5: YNAB-Code löschen und den Kontext ynab-sync stilllegen. YnabClient, YnabTarget und Live-Tests entfernen, Netzwächter auf Comdirect und ING umstellen, Doku, Context-Map, Regeln und Standards ohne YNAB als laufendes System"
status: backlog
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
- [ ] `grep -rn "YnabClient\|YnabTarget" src/` ist leer; kein Code ruft `api.ynab.com`/`api.youneedabudget.com`, NetworkCallGuardTests meldet einen Verstoß mit Gegenbeweis.
- [ ] SettingsSecretsTests, RemotingPipelineTests und RemotingEndpointNegativeTests grün und nicht gelöscht.
- [ ] Nach dem Start fehlt `without_ynab_since` in `settings`, ein zweiter Start ändert nichts.
- [ ] Keine README, keine Regel und kein Standard beschreibt YNAB als laufendes System; Herkunft „YNAB-Spiegel“ und „Roman in YNAB“ ist als Historie beschrieben.
- [ ] Abschluss-Suche über die READMEs aller BCs, nicht nur die berührten Bullets: kein Satz beschreibt eine mit dieser Task entfallene Fähigkeit als heutigen Zustand. Mindestens gesucht: YNAB, `YnabClient`, `YnabTarget`, Token, `without_ynab_since`, Spiegel, auch in `context-map.md`, `vision.md` und `standards/`. Jeder Treffer steht im OUTCOME mit „historisch“, „Server-Code ohne Aufrufer bis <task-id>“ oder „nachgezogen“. (Prüfung 7 sieht nur seltene Begriffe ersetzter Bullets; ynab-sync-km6rx brauchte drei Iterationen.)
- [ ] CLAUDE.md nur mit dem von Roman freigegebenen Diff geändert. [human-eye]
- [ ] `./verify.sh` endet mit `VERIFY: PASS`; `npm run test:sweeps` grün.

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
