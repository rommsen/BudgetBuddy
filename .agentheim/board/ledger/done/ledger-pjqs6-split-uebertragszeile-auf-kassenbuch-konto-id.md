---
id: ledger-pjqs6
title: "Split-Übertragszeile auf Kassenbuch-Konto-Id: Diskriminator ledgerTransfer, alte Form transfer per Upcaster, Umschlüsselung der Split-JSON und des Split-Index, Split-Editor wählt aus der neuen Sicht „Übertragsziele“"
status: done
type: refactor
context: ledger
created: 2026-12-19
completed:
depends_on: [ledger-bvrw9, ledger-cmd1j]
blocks: []
tags: [kassenbuch, split, uebertrag, migration, upcaster, backend, frontend]
related_adrs: [0119, 0118, 0117, 0013, 0113]
related_research: []
prior_art: [ledger-fb961, ledger-r1w23]
---

## Why
Die Split-Zeile ist der letzte Ort im Kassenbuch, der ein Übertragsziel als YNAB-Konto-Id trägt (ADR 0118 Punkt 6).
Erst danach kann `ledger-fb961` BB-eigene Konten als Ziel zulassen.

## What
Schritt 2 von 4 aus ADR 0118 (Schritt 1 `ledger-bvrw9` erledigt, Schritt 3 `ledger-fb961`, Schritt 4 `ledger-zhcmq`).
Stand nach dem YNAB-Rückbau (ADR 0119, `ledger-cmd1j`): kein Spiegel, kein Push, `ObservedSplitTransfer` und
`linkSplitTransferCounterparts` gibt es nicht mehr.

- `SplitTarget.ToTransfer` (`src/Shared/Domain.fs`) trägt die Kassenbuch-Konto-Id (in Shared als `Guid` wie
  `LedgerEntryView.TransferAccountId`, oder ein eigener Shared-Typ; der Worker entscheidet) und den Namen.
- Codec (`Ledger.Events.Codec.encodeSplitTarget`/`decodeSplitTarget`): schreibt `kind = "ledgerTransfer"` mit der
  Kassenbuch-Id; liest `transfer` (YNAB-Id) über die Abbildung `resolveYnabAccount`, wie die Upcaster aus
  `ledger-bvrw9` (Decoder bleibt rein, Abbildung als Parameter). Fehlt eine Abbildung, scheitert das Laden laut
  (ADR 0118 Punkt 4). Betroffen sind alle Payloads mit `splits`, `oldSplits`, `newSplits` und `baselineSplits`.
- Einmalige Umschlüsselung des Zustands: JSON-Spalte `ledger_entries.splits` und die `BaselineSplits` im gespeicherten
  `CategorizationWriteBackFailure` (nur Replay seit `ledger-cmd1j`, muss aber lesbar bleiben); danach
  `rebuildSplitIndexes`, damit `ledger_entry_split_transfers` die Kassenbuch-Id trägt (`splitTransferAccountIds`).
- `Domain.splitTransferLines` und die Prüfung der Split-Übertragszeilen im Befehl (`CommandHandlers`, heute über
  `Validation.checkTransferTargetInLedger` mit YNAB-Id) arbeiten mit der Kassenbuch-Id. Ein `BbOwned`-Konto als Ziel
  einer Split-Zeile bleibt bis `ledger-fb961` abgelehnt.
- Neue Lesesicht „Übertragsziele“ (neuer Remoting-Endpunkt, Entscheidung Roman 2026-12-20): aus `ledger_accounts`,
  offen und im Budget, je Eintrag Kassenbuch-Id, Name und Stand; vorerst nur die gespiegelten Konten in der heutigen
  Reihenfolge (eingefrorene `ynab_position`, Konten ohne Stelle nach Name, wie `budgetAccountsOf`). Sichtbar ändert
  sich nichts. Der Split-Editor (`SplitEditor.fs`, `State.fs`) wählt sein Ziel daraus. Detail-Picker und
  „Neue Buchung“ bleiben bis `ledger-fb961` auf `getBudgetAccounts`; `getBudgetAccounts` bleibt für die
  ING-Kontenauswahl.
- „Barabhebung“ (`SplitEditor.cashbackTarget`) findet das Quick-Add-Konto heute über dessen YNAB-Id
  (`quickAddAccountId`). Die Einstellung bleibt eine YNAB-Id (ADR 0119 Punkt 7); die Sicht oder der Server muss das
  Quick-Add-Konto weiter erkennbar machen, ohne dass die Split-Zeile die YNAB-Id trägt.
- `buildCashbackSplit` (`src/Shared/Domain.fs`) hat nur Aufrufer in Tests; seine Signatur zieht mit.
- Entfallen gegenüber dem alten Zuschnitt: Rückrechnung für den Push, Regressionstest des YNAB-Payloads, eigener
  Split-Typ für `banking-import`. `sync_transactions.review_steps` wird weder gelesen noch geschrieben (nur das
  `CREATE TABLE` steht noch in `src/Server/Persistence.fs`), und Regeln liefern nie Splits (`RulesEngine`:
  `Splits = None`); die Review-Spur aus dem Import geht nur im Speicher in die Entstehungs-Ereignisse.

## Acceptance criteria
- [ ] Altes Split-JSON mit `kind = "transfer"` ergibt mit Abbildung `ToTransfer` mit der Kassenbuch-Id, ohne
      Abbildung `Error` (Codec-Test je Payload-Feld `splits`, `oldSplits`/`newSplits`, `baselineSplits`).
- [ ] Neu geschriebene Split-Zeilen tragen `kind = "ledgerTransfer"`; Hin und zurück ergibt denselben Wert.
- [ ] Replay-Test grün: der Zustand nach der Umschlüsselung gleicht dem Zustand aus dem Replay der Ereignisse; der
      Split-Index nach der Migration gleicht dem Index nach `rebuildSplitIndexes`.
- [ ] Die Umschlüsselung läuft genau einmal und ist auf einer schon umgeschlüsselten Datenbank ohne Wirkung.
- [ ] Split speichern mit Übertragszeile auf ein gespiegeltes Konto erzeugt wie bisher die Gegenbuchung dort
      (Regressionstest, Handler mit Ports); Ziel `BbOwned` wird abgelehnt, ebenso eigenes Konto, geschlossen,
      unbekannt, je mit eigenem Fall.
- [ ] Die Sicht „Übertragsziele“ liefert die offenen gespiegelten Konten im Budget in derselben Reihenfolge wie
      `getBudgetAccounts` (Regressionstest gegen dieselben Daten); geschlossene Konten und Konten außerhalb des Budgets
      fehlen.
- [ ] Split-Editor unter .NET (Client-`update`): Zeile auf Übertrag stellen, „Barabhebung“ wählt das Quick-Add-Konto
      wie vorher, Speichern sendet die Kassenbuch-Id.
- [ ] Fable.Remoting-Fixtures im selben Schritt mitgezogen, der neue Endpunkt gemockt (`ledger-split-editor.test.mjs`,
      `ledger-split-cashback.test.mjs`, `nach-ohne-ynab.test.mjs`, `ledger-capture-fixture.mjs`, `layout-states.mjs`,
      weitere per `grep -l ToTransfer\|"transfer" scripts`).
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0118 (Übertragsziel ist die Kassenbuch-Konto-Id), ADR 0117, ADR 0119. Keine echten Daten in Code, Tests,
Fixtures oder Doku (Repo öffentlich). Zählung Produktion 2026-12-19: 2 Ziele in der Split-Tabelle, keines ohne
Eintrag in `ledger_accounts.ynab_account_id`.

Verfeinert 2026-12-20 gegen `main` (728ae694): die Rückbau-Notiz eingearbeitet und am Code geprüft. Schnitt der
Kontenquelle von Roman entschieden: die Sicht „Übertragsziele“ entsteht hier, `ledger-fb961` hängt Detail-Picker und
„Neue Buchung“ daran, `ledger-zhcmq` nimmt die BB-eigenen Konten in die Sicht auf.

## Verifier note (iteration 1)

**REASONS:**
- Check 5 (README-Sync über BC-Grenzen): Der Diff ändert `SplitTarget.ToTransfer`, `buildCashbackSplit` und die Zielauswahl der Split-Zeile. Die README von ynab-sync, Bullet **Transfer-Ziel-Filter** (`.agentheim/knowledge/contexts/ynab-sync/README.md:41-45`), sagt: „die Auswahl für eine `ToTransfer`-Split-Zeile bietet nur offene On-Budget-Konten (`openOnBudgetAccounts` in `src/Shared/Domain.fs`)“. Nach dieser Task nimmt der Split-Editor seine Ziele aus `splitTransferTargetsFor` über `getTransferTargets` (Filter im Server, `ReadModel.transferTargetsOf`); `openOnBudgetAccounts` gilt nur noch für Detail und „Neue Buchung“ (`transferTargetsExcluding`, View.fs:1401-1403). Kein Delta für ynab-sync, im OUTCOME nicht genannt.
- Check 5, ledger-README, Bullet **Übertrag in BB setzen** (README.md:250), ohne Delta-Op: „mit denselben Konten wie im Split (`transferTargetsFor`: offene Budget-Konten ohne das eigene, geladen beim Öffnen über `getBudgetAccounts`)“. Der Split liest seit diesem Diff weder `transferTargetsFor` noch `getBudgetAccounts`; der Satz widerspricht den neuen Bullets **Split-Editor** und **Übertragsziele (Sicht)**.
- Sonst in Ordnung: `./verify.sh` VERIFY: PASS (dotnet 6507, node 538), `check:readme-delta --bc ledger` Exit 0, jedes Kriterium mit Test.

**SUGGESTED_FIX:** Nur den RESULT-Block nachziehen, Code bleibt. Delta für ynab-sync (`.worktrees/.results/ledger-pjqs6.delta-ynab-sync.iter-2.json`, im OUTCOME genannt, durch `check:readme-delta --bc ynab-sync`) ersetzt **Transfer-Ziel-Filter**: Split-Zeile wählt seit ledger-pjqs6 aus der Sicht „Übertragsziele“ (`getTransferTargets`, Filter im Server), `openOnBudgetAccounts` nur für Detail und „Neue Buchung“. Dazu ein replace-Op im ledger-Delta für **Übertrag in BB setzen**. Ändert sich kein Pfad, gilt das VERIFY: PASS dieser Iteration weiter (CLAUDE.md).

**ITERATION_HINT:** likely-fixable

## Verifier note (iteration 2)

**REASONS:**
- Beide Gründe aus Iteration 1 behoben (ynab-sync **Transfer-Ziel-Filter**, ledger **Übertrag in BB setzen**). Code unverändert (`git diff --quiet af6177a5 HEAD` Exit 0), `check:readme-delta` für ledger, ynab-sync und design-system Exit 0; das VERIFY: PASS aus Iteration 1 gilt weiter.
- Check 5: Das design-system-Delta (replace **Ziel-Picker (Split-Zeile)**) gibt zwei falsche Aussagen neu aus: „Split-Zeile in Kassenbuch und Import“ (das Split-Sheet im Import ist mit ADR 0093 entfallen, nur Ledger übergibt `Accounts`) und „`OfferWithout = false` blendet Ohne Kategorie aus (Import)“ (Aufrufer heute: Factsheets/View.fs:622, Rules/View.fs:409, Budget/MovesView.fs:221). Älterer Wortlaut, aber durch das Ersetzen Teil des Deltas.
- Kein FAIL, Kann-Sammlung ledger: Kommentare an `YnabAccount.OnBudget` (src/Shared/Domain.fs:407-409) und `openOnBudgetAccounts` (Domain.fs:415-418) nennen noch den Split-Picker als Nutzer.

**SUGGESTED_FIX:** Im design-system-Delta „in Kassenbuch und Import“ durch „im Kassenbuch“ ersetzen und „(Import)“ durch die heutigen Aufrufer ersetzen oder streichen; `check:readme-delta --bc design-system` erneut.

**ITERATION_HINT:** likely-fixable

**Conductor:** Fix im design-system-Delta selbst ausgeführt (nur Buchhaltungstext, kein Pfad im Worktree), beide Aussagen vorher am Code geprüft; keine dritte Worker-Iteration (wie ynab-sync-h9s8f Iteration 2).

## Outcome

Schritt 2 von 4 aus ADR 0118: die Übertragszeile einer Aufteilung trägt das Kassenbuch-Konto.

- Typ (`src/Shared/Domain.fs`): `LedgerAccountId` ist von `Ledger.Events` nach `Shared.Domain` gezogen (die Task ließ Guid oder eigenen Shared-Typ offen; der getypte Wert verhindert Verwechslung mit der YNAB-Konto-Id im Client und ist der Typ, den ledger-fb961 für Detail-Picker und „Neue Buchung“ braucht). `SplitTarget.ToTransfer of LedgerAccountId * string`, `buildCashbackSplit` nimmt die Kassenbuch-Id. Alle `Ledger.Events.LedgerAccountId` im Code heißen jetzt `Shared.Domain.LedgerAccountId`. Am JSON der Remoting-Grenze ändert sich nur der Name des Einzelfall-Unions (`{ LedgerAccountId: … }` statt `{ YnabAccountId: … }`).
- Codec (`src/Server/Ledger/Events.fs`): `encodeSplitTarget` schreibt `kind = "ledgerTransfer"`; `decodeSplitTarget`/`decodeSplit`/`decodeSplits` nehmen `YnabAccountResolution` und lesen `transfer` über `ynabTargetVia` (ohne Abbildung `Error` mit der YNAB-Id). Jeder Decoder mit Split-Zeilen bekommt `resolve` (Observed V1 bis V3, CategorizationChange, CategorizedByRule, Recategorized V1/V2, CategorizationWriteBackFailed V1/V2, DeletedInBb V1 bis V3). Keine neuen Ereignisversionen (ADR 0118 Punkt 6).
- Umschlüsselung (`src/Server/Ledger/Persistence.fs`): `migrateSplitTransferTargetsOn` läuft in `createLedgerSchemaOn` direkt nach `migrateTransferTargetsOn`, hinter der Marke `split-transfer-ledger-account-id`, in einer Transaktion: verwaiste YNAB-Ziele aus Log, `ledger_entries.splits` und `baselineSplits` bekommen ein Platzhalter-Konto (Name aus der Zeile; `insertPlaceholderAccountsOn` ist aus der bvrw9-Migration herausgezogen, `legacyTransferTargetsOf` nimmt Namen jetzt auch aus Split-Zeilen), beide JSON-Spalten werden neu geschrieben (nur geänderte Zeilen), `ledger_entry_split_transfers` per Join umgestellt. `rowToEntry` und der Fehlschlag-Leser lesen ohne Abbildung, eine Zeile in alter Form nach der Migration scheitert laut.
- Domäne und Befehl: `splitTransferAccountIds`, `splitTransferLines`, `splitCounterpartEvents` (Map nach `LedgerAccountId`) mit Kassenbuch-Id. Neu `Validation.checkSplitTransferTargetInLedger` (eigenes Konto, unbekannt, geschlossen, BB-eigen bis ledger-fb961; dieselben Sätze wie beim Übertrag); `planSplitCounterparts` und `splitCounterpartMemoEvents` (`CommandHandlers.fs`) nutzen das Kassenbuch-Konto direkt. `checkTransferTargetInLedger` bleibt für `setEntryTransfer` und „Neue Buchung“ (YNAB-Id bis ledger-fb961).
- Sicht „Übertragsziele“: `Shared.Domain.TransferTargetView` (`AccountId`, `Name`, `Balance`, `YnabAccountId option`), Endpunkt `LedgerApi.getTransferTargets`, `QueryHandlers.getTransferTargets` mit rein `ReadModel.transferTargetsOf` (gleiche Folge wie `budgetAccountsOf` über den gemeinsamen Helfer `openInListOrder`, nur `InBudget`, nur gespiegelt). Das Quick-Add-Konto findet der Client über `YnabAccountId` des Eintrags, weil die Einstellung eine YNAB-Id bleibt (ADR 0119 Punkt 7) und der Client sie schon aus den Settings des Root hält (ledger-pz028); so bleibt eine Änderung der Einstellung sofort wirksam.
- Client: `Model.SplitTransferTargets`, `RunLoadSplitTransferTargets`/`SplitTransferTargetsLoaded`; Öffnen des Split-Editors (auch über „Betrag“) lädt die Sicht statt `getBudgetAccounts`. `View.splitTransferTargetsFor` (ohne eigenes Konto), `SelectSplitAccount of int * LedgerAccountId`, `SplitEditor.cashbackTarget` über `TransferTargetView`. `CategoryPicker` kennt statt `YnabAccount` ein neutrales `PickerAccount { Id: Guid; Name }` und `ChoseAccount of Guid` (Helfer `pickerAccountOfYnab`); Detail und „Neue Buchung“ übersetzen weiter in die YNAB-Id, der Split-Editor in die Kassenbuch-Id. Sichtbar ändert sich nichts.
- Tests: neu `src/Tests/LedgerSplitTransferLedgerIdTests.fs` (Codec je Payload-Feld alte Form mit und ohne Abbildung, neue Form Rundreise, alte Form wörtlich; Umschlüsselung auf eigener In-Memory-DB: Zustand gleich dem übersetzten Vorzustand, Replay gleich Zustand, Split-Index gleich `rebuildSplitIndexes`, Platzhalter mit Namen aus der Zeile, zweiter Lauf mit und ohne Marke folgenlos, frisches Kassenbuch nur Marke; Sicht in derselben Folge wie die Kontenwahl, geschlossen, außerhalb und BB-eigen fehlen). `LedgerSplitTransferWithoutYnabTests`: Übertragszeilen auf Kassenbuch-Konten, Gegenbuchung wie bisher, Ablehnung unbekannt, geschlossen, BB-eigen (neu) und eigenes Konto je eigener Fall. `LedgerSplitEditorClientTests`: Laden der Sicht beim Öffnen, `splitTransferTargetsFor`, `SelectSplitAccount` mit Kassenbuch-Id, Barabhebung über die Sicht bis zum Speichern mit Kassenbuch-Id. Neue Zeilen in `RemotingEndpointNegativeTests` und im Retry-Inventar. Übrige Tests mechanisch auf `LedgerAccountId` gezogen.
- Fixtures: `getTransferTargets` gemockt in `scripts/ledger-split-editor.test.mjs` (prüft zusätzlich, dass `setEntrySplits` die Kassenbuch-Id sendet), `ledger-split-cashback.test.mjs`, `nach-ohne-ynab.test.mjs`, `ledger-capture-fixture.mjs`, `layout-states.mjs`. Kein Fixture enthielt `"transfer"`.
- Gate: `./verify.sh` endet mit `VERIFY: PASS` (Iteration 1, dotnet 6507 grün, node 538 grün). Iteration 2 ändert nur den RESULT-Block, kein Pfad im Worktree.
- README-Deltas (Iteration 2 nach Verifier-Hinweis): ledger im Block `README_DELTA` (zusätzlich **Übertrag in BB setzen**: das Detail liest `transferTargetsFor`/`getBudgetAccounts`, der Split-Editor die Sicht **Übertragsziele**), `npm run check:readme-delta -- --bc ledger --delta <delta>` Exit 0, keine Handänderungen. Weitere Deltas als Dateien: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-pjqs6.delta-ynab-sync.iter-2.json` (ynab-sync: **SplitTarget** mit Kassenbuch-Konto, **YnabBudget / YnabAccount / YnabCategory / YnabPayee** und **Transfer-Ziel-Filter**: die Split-Zeile wählt aus `getTransferTargets`, gefiltert im Server in `ReadModel.transferTargetsOf`, `openOnBudgetAccounts` nur noch für Detail und „Neue Buchung“), `check:readme-delta --bc ynab-sync` Exit 0; `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-pjqs6.delta-design-system.iter-3.json` (design-system: **Ziel-Picker (Split-Zeile)** mit `PickerAccount` und `ChoseAccount of Guid`), `check:readme-delta --bc design-system` Exit 0. Alle READMEs nach `transferTargetsFor`, `openOnBudgetAccounts`, `ChoseAccount`, `ToTransfer`, `buildCashbackSplit`, `getBudgetAccounts` durchsucht: banking-import (ING-Kontenauswahl über `getBudgetAccounts`) passt, ynab-sync **Cashback-Split**, **Transfer-Zeile**, **Transfer-Payee im Lesepfad** passen, design-system **Kategorie-Picker (Einfachauswahl)** passt. Ganz nachlesen (ledger): KategorieÄndern passt, SplitSetzen passt, ÜbertragSetzen passt (YNAB-Id an der Grenze bis ledger-fb961), EntryTransferTargetSetInBb passt, EntryTransferTargetClearedInBb passt, TransferCounterpartAddedInBb passt, ValuationRecorded passt.
- Bekannt, nicht geändert (sonst wäre der Code-Stand neu zu prüfen): die Kommentare an `YnabAccount.OnBudget` und `openOnBudgetAccounts` in `src/Shared/Domain.fs` nennen noch den Split-Picker als Nutzer; Kandidat für die Kann-Sammlung ledger.
- Conductor (nach Verifier-FAIL in Iteration 2): im design-system-Delta **Ziel-Picker (Split-Zeile)** „in Kassenbuch und Import“ zu „im Kassenbuch“ und „(Import)“ hinter `OfferWithout = false` zu den heutigen Aufrufern (Steckbriefe, Regeln, Verschiebungen im Budget) korrigiert, am Code geprüft, `check:readme-delta --bc design-system` Exit 0 (Datei iter-3). Kommentar-Fund in die Kann-Sammlung ledger (ledger-k4n2s).
