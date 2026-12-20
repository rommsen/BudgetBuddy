---
id: ledger-fb961
title: "Ein BB-eigenes Konto kann Übertragsziel und Konto einer erfassten Buchung sein: Befehle und Remoting des Einzelübertrags auf Kassenbuch-Konto-Id, Prüfung über die Id, Sperre für BB-eigene Konten beim Erfassen entfällt, Detail-Picker und „Neue Buchung“ aus der Sicht „Übertragsziele“"
status: done
type: feature
context: ledger
created: 2026-12-18
completed:
depends_on: [ledger-pjqs6, ledger-cmd1j]
blocks: []
tags: [kassenbuch, uebertrag, bb-eigen, konto, backend, frontend]
related_adrs: [0119, 0118, 0117, 0016]
related_research: [depots-neben-budget-2026-12-18, consors-depot-und-kursquellen-2026-12-18]
prior_art: [ledger-d3p7v]
---

## Why
Käufe und das Glattziehen sind Überträge in BB-eigene Depot-Konten (ADR 0117 Punkt 8). Heute sucht
`Validation.checkTransferTargetInLedger` das Ziel über `YnabMirrored`, BB-eigene Konten haben keine YNAB-Id und können
deshalb kein Ziel sein.

## What
Schritt 3 von 4 aus ADR 0118 (Schritt 1 `ledger-bvrw9` erledigt, Schritt 2 `ledger-pjqs6`, Schritt 4 `ledger-zhcmq`).
Nach Schritt 1 und 2 tragen Zustand, Ereignisse und die Split-Zeile schon die Kassenbuch-Id, und die Sicht
„Übertragsziele“ gibt es. Hier ziehen Befehle und Remoting des Einzelübertrags nach, und `BbOwned` wird als Ziel
zulässig. Seit `ledger-cmd1j` gibt es keinen Push und keinen Zweig „mit YNAB-Ziel“ mehr (ADR 0119).

- `setEntryTransfer` (`src/Shared/Api.fs`), `BookAsTransfer`, `PreviousTransferAccountId` und
  `LedgerEntryView.TransferAccountId` tragen die Kassenbuch-Konto-Id.
- `checkTransferTargetInLedger` sucht über die Kassenbuch-Id und lässt `BbOwned` zu; Regeln: nicht das eigene Konto,
  Konto bekannt, offen, im Budget (`BudgetAxis = InBudget`). Die Split-Übertragszeile
  (`checkSplitTransferTargetInLedger`) nimmt `BbOwned` ebenfalls an (in `ledger-pjqs6` noch abgelehnt) und lehnt ein
  Konto außerhalb des Budgets ab wie der Einzelübertrag. Beide Prüfungen gleichen damit der Sicht „Übertragsziele“
  (Entscheidung Roman 2026-12-20: nur Budget-Konten, bis die Frage „Übertrag mit Kategorie“ aus `ledger-zjh7n`
  entschieden ist; Kann-Zeile aus dem Review zu `ledger-pjqs6`).
- `resolveLedgerBookingAccounts`: Ziel und Konto einer erfassten Buchung dürfen `BbOwned` sein. Die Sperre
  `bookingAccountBbOwnedText` entfällt samt Text (Entscheidung Roman 2026-12-20: ihre Gründe, Push nach YNAB und
  ADR 0016 Nachtrag 2026-12-06, sind mit ADR 0119 und ADR 0117 Punkt 11 weg). `LedgerBookingAccount` verliert die
  Pflicht-YNAB-Id. Die Sperre auf das Import-Konto (`bookingImportAccountText`) bleibt.
- Die Sicht trägt das Ziel direkt als Kassenbuch-Id: `ReadModel.withYnabTransferTarget`, `ynabAccountIdsOf` und
  `loadYnabAccountIds` entfallen; `bookingTemplateOf` (Zuletzt-Chips) trägt die Kassenbuch-Id. Import- und
  Quick-Add-Konto bleiben als YNAB-Id-Einstellung, aufgelöst über `ledger_accounts` (ADR 0119 Punkt 7).
- Detail-Picker und „Neue Buchung“ wählen ihr Ziel aus der Sicht „Übertragsziele“ aus `ledger-pjqs6`. Im Client gibt es
  danach ein Feld für die Sicht statt zwei (`TransferTargets` mit `getBudgetAccounts` und `SplitTransferTargets` mit
  `getTransferTargets` werden eins); das Kassenbuch ruft `getBudgetAccounts` nicht mehr auf, die ING-Kontenauswahl in
  den Settings weiter. Die Konto-Auswahl von „Neue Buchung“ (`captureAccounts`, heute über `bookingAccounts` aus der
  YNAB-Kontenliste) zeigt dieselben Konten wie heute (offene gespiegelte Budget-Konten ohne Import-Konto), gespeist aus
  Kontenliste und Sicht. Sichtbar ändert sich nichts: die BB-eigenen Konten nimmt erst `ledger-zhcmq` auf, bis dahin
  sind `BbOwned`-Ziel und -Konto nur über die API erreichbar.
- `CategoryPicker.PickerAccount.Id` und `ChoseAccount` tragen `LedgerAccountId` statt einer nackten `Guid` (Kann-Zeile
  aus dem Review zu `ledger-pjqs6`); die Übersetzung je Aufrufer entfällt.

## Acceptance criteria
- [ ] Übertrag setzen, Ziel wechseln und eine Split-Übertragszeile auf ein `BbOwned`-Konto erzeugen die Gegenbuchung
      dort (Handler-Test mit Ports).
- [ ] Ablehnung je Regel mit eigenem Fall, für Einzelübertrag und Split-Zeile: eigenes Konto, geschlossen, unbekannt,
      außerhalb des Budgets (gespiegelt und `BbOwned`); an der API-Grenze werden alle Fehler gesammelt.
- [ ] Der Wechsel gespiegelt, dann `BbOwned`, dann gespiegelt hält das Paar konsistent und lässt keine als gelöscht
      markierte Gegenbuchung zurück.
- [ ] Regressionstests gespiegelter Ziele grün; Rückgängig nach einem Zielwechsel stellt das alte Ziel per
      Kassenbuch-Id wieder her (Client-`update` unter .NET).
- [ ] Eine Buchung mit `BbOwned`-Ziel verliert ihr Ziel an der Remoting-Grenze nicht: Detailsicht und Zuletzt-Chip
      tragen die Kassenbuch-Id (heute setzen `withYnabTransferTarget` und `bookingTemplateOf` still `None`,
      Review-Fund aus `ledger-bvrw9`).
- [ ] Erfassen auf einem offenen `BbOwned`-Konto im Budget geht, mit Kategorie und als Übertrag (Handler-Test);
      geschlossenes Konto und Import-Konto bleiben abgelehnt, `bookingAccountBbOwnedText` gibt es nicht mehr.
- [ ] Anfangsbuchung für `ledger-tfcyr`: eine Buchung ohne Ziel (`Target = None`) auf einem offenen `BbOwned`-Konto
      außerhalb des Budgets geht durch und hat keinen Anteil an „ohne Kategorie“ (`budgetUncategorizedShare` liefert
      `None`; Handler-Test). Den Weg über die Oberfläche öffnet `ledger-zhcmq`.
- [ ] Das Kassenbuch im Client lädt die Übertragsziele einmal über `getTransferTargets`; `getBudgetAccounts` kommt in
      `src/Client/Components/Ledger/` nicht mehr vor (Grep im Test oder Wächter), die Konto-Auswahl von „Neue Buchung“
      zeigt dieselben Konten wie vorher (Client-Test unter .NET).
- [ ] `PickerAccount.Id` ist `LedgerAccountId` (der Compiler belegt es, `CategoryPickerTests` angepasst).
- [ ] Fable.Remoting-Fixtures mitgezogen (alle, die `TransferAccountId` und `PreviousTransferAccountId` tragen, und die
      Ledger-Fixtures, die `getBudgetAccounts` für das Kassenbuch mocken); `settings-secrets.test.mjs`
      (ING-Kontenauswahl) unverändert grün.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0117 (Depots als Wertpapierkonten), Spike `ledger-d3p7v`. Keine echten Bestände, ISINs, Depotnummern oder Beträge in Code, Tests, Fixtures oder Doku (Repo öffentlich).

## Worker note

Offen ist das Modell hinter dem Zielschlüssel. (1) Entry.TransferAccountId und die Split-Zeile ToTransfer tragen heute YNABs transfer_account_id; Umzug auf LedgerAccountId braucht Upcaster oder Datenmigration, Umschlüsseln im Spiegel, rund 80 Testdateien. (2) Alternative: ein Übertragsschlüssel je Konto (YNAB-Id bei gespiegelten, Kassenbuch-Konto-Id bei BB-eigenen) in den bestehenden Feldern, ohne Migration; widerspricht dem Wortlaut von ADR 0117 Punkt 8, braucht Nachtrag. (3) Offen: Kontenwahl im Client (getBudgetAccounts, Split-Editor, PreviousTransferAccountId) auf Kassenbuch-Konten, und was bei aktivem YNAB-Ziel mit BB-eigenem Ziel gilt. Mit Roman entscheiden; bei (1) in Schritte teilen.

## Entscheidung Roman (2026-12-18, nach dem Bounce)
- Zielschlüssel: überall die Kassenbuch-Konto-Id (Variante 1 aus dem Worker note), in Schritten. Beim Verfeinern
  teilen in: Zustand und Migration (alte Ereignisse mit YNAB-Id, Upcaster oder Datenmigration klärt der Architect),
  Befehle und Ereignisse, Kontenwahl im Client.
- Kontenwahl für Überträge (auch Split-Editor, Rückgängig) aus den Kassenbuch-Konten. Bei aktivem YNAB-Ziel geht ein
  Übertrag auf ein BB-eigenes Konto in BB durch; YNAB sieht nur die Seite auf dem gespiegelten Konto als normale
  Buchung (BB-eigene Konten werden nie gepusht, ADR 0016).

## Neuer Zuschnitt (2026-12-19)
Romans Dreiteilung (Zustand und Migration, Befehle und Ereignisse, Kontenwahl) ging nicht, weil `apply` rein ist und
keine Abbildung kennt; Zustand und Ereignisse ziehen gemeinsam um (Schritt 1 und 2). Roman hat den Schnitt in vier
Schritte am 2026-12-19 freigegeben, ADR 0118. Korrektur am alten What-Text: `TransferCounterpartMovedInBb` trägt schon
die Kassenbuch-Id.

### Verfeinert 2026-12-20 gegen `main` (728ae694)
Rückbau-Notiz eingearbeitet und am Code geprüft: der Titelteil „mit aktivem YNAB-Ziel abgelehnt“, der Punkt dazu
samt Kriterium und die Kriterien „wird nie gepusht“, „bekommt nie eine YNAB-Verknüpfung“, „gilt nie als offene
Erfassung“ sind entfallen; `transferAccountsOf` und `VAL.checkTransferTarget` gibt es nicht mehr. Neu nach Romans
Entscheidung zu `ledger-pjqs6` (2026-12-20): die Sicht „Übertragsziele“ entsteht dort, hier hängen Detail-Picker und
„Neue Buchung“ daran.

### Sperre für BB-eigene Konten (Roman 2026-12-20)
Die Sperre beim Erfassen auf `BbOwned` stammt aus `ynab-sync-hvgyk` (kein Push-Ziel ohne YNAB-Id, keine BB-eigenen
Konten bis Februar 2027). Beides gilt nicht mehr; Roman hat entschieden, dass sie hier ganz entfällt statt einer
eigenen Task für die Anfangsbuchung.

### Verfeinert 2026-12-20 abends gegen `main` (bc818e26)
Am Code geprüft: `checkTransferTargetInLedger` sucht über `YnabMirrored`, `checkSplitTransferTargetInLedger` lehnt
`BbOwned` ab, keine der beiden prüft die Budget-Achse; `transferTargetsOf` filtert auf `InBudget` und lässt `BbOwned`
weg. Das Kassenbuch lädt zwei Listen (`getBudgetAccounts` für Detail und „Neue Buchung“, `getTransferTargets` für den
Split-Editor). `captureAccounts` hängt über `bookingAccounts` an der YNAB-Id, deshalb bietet die Oberfläche BB-eigene
Konten auch nach dem Wegfall der Sperre nicht an. Eine Buchung ohne Ziel ist heute schon zulässig
(`LedgerBookingTarget option`), eine Buchung auf einem Konto außerhalb zählt nie ins Budget (`BudgetBoundary`).
Entscheidungen Roman: Übertragsziele nur im Budget (beide Prüfungen); die Konto-Auswahl von „Neue Buchung“ mit allen
offenen BB-eigenen Konten kommt mit `ledger-zhcmq`. Beide Kann-Zeilen aus dem Review zu `ledger-pjqs6` gehen hier auf.

## Verifier note (iteration 1)
REASONS:
- Check 5 (README-Sync): `.agentheim/knowledge/contexts/ynab-sync/README.md` Zeile 75 (Bullet **Oberfläche ohne YNAB**) sagt weiter: „bei „Neue Buchung“ auf einem Konto nur in BB sagt er seit ledger-cmd1j immer, ohne den Schalter zu lesen, „Auf einem Konto, das nur in BB steht, erfasst BB noch nicht.“ (`bookingAccountBbOwnedText`)“. Der Diff entfernt Regel, Text und Konstante; das ynab-sync-Delta ersetzt nur die Bullets `YnabBudget / YnabAccount / …` und `Transfer-Ziel-Filter`. `check:readme-delta --bc ynab-sync` endet mit Exit 0, weil Prüfung 7 nur die ersetzten Bullets betrachtet.
- Bestanden: Check 1 bis 4; `./verify.sh` im Worktree `VERIFY: PASS` (dotnet 6528, node 538, 0 übersprungen); ledger-, design-system- und banking-import-README ohne weiteren falschen Satz.
SUGGESTED_FIX: Im ynab-sync-Delta eine `replace`-Op für das Bullet **Oberfläche ohne YNAB**, die den Halbsatz zu `bookingAccountBbOwnedText` streicht oder neu fasst (etwa: seit ledger-fb961 nimmt „Neue Buchung“ auch ein Konto nur in BB an, die Oberfläche bietet es erst ab ledger-zhcmq an). `npm run check:readme-delta -- --bc ynab-sync` neu laufen lassen. Code und Tests bleiben; nach der CLAUDE.md-Regel für RESULT-only-Wiederholungen gilt das `VERIFY: PASS` weiter.
ITERATION_HINT: likely-fixable

## Outcome

Schritt 3 von 4 aus ADR 0118: ein BB-eigenes Konto kann Übertragsziel und Konto einer erfassten Buchung sein.

- Remoting (`src/Shared/Api.fs`, `src/Shared/Domain.fs`): `setEntryTransfer: Guid -> LedgerAccountId -> …`, `LedgerBookingTarget.BookAsTransfer of LedgerAccountId`, `CategoryChangeOutcome.PreviousTransferAccountId: LedgerAccountId option`, `LedgerEntryView.TransferAccountId: LedgerAccountId option` (vorher `Guid option` mit YNAB-Id). `Shared.Domain.bookingAccounts` nimmt statt der YNAB-Kontenliste die Sicht (`TransferTargetView list`); `openOnBudgetAccounts` hatte danach keinen Aufrufer mehr und ist samt seinen Tests (`SplitTransactionTests`) entfallen.
- Prüfung (`src/Server/Validation.fs`): `checkTransferTargetInLedger accounts own target` über Kassenbuch-Ids; Regeln: nicht das eigene Konto, bekannt, offen, `BudgetAxis = InBudget`, gespiegelt oder BB-eigen. `checkSplitTransferTargetInLedger` ist entfallen, die Split-Zeile (`planSplitCounterparts`) nutzt dieselbe Funktion. `resolveLedgerBookingAccounts` lässt `BbOwned` als Konto zu (auch außerhalb des Budgets, für die Anfangsbuchung von ledger-tfcyr), `bookingAccountBbOwnedText` ist weg, die Import-Konto-Sperre bleibt; `LedgerBookingAccount` hat keine YNAB-Id mehr; der Fehler am Konto und der am Ziel kommen zusammen zurück (`Result<_, string list>`, `addLedgerBooking` verbindet sie mit Leerzeichen wie `validateLedgerBooking`).
- Befehle (`src/Server/Ledger/CommandHandlers.fs`): `setEntryTransfer`/`setTransferInLedger` nehmen `LedgerAccountId`; `ynabAccountIn` und `ynabTransferTargetOf` entfallen, `PreviousTransferAccountId` ist das alte Kassenbuch-Ziel. `counterpartTransferTargetOf` gibt jetzt immer das eigene Konto zurück: die Gegenbuchung eines Übertrags von einem BB-eigenen Konto (Erfassen auf `BbOwned` als Übertrag) zeigt auf dieses Konto, vorher blieb sie ohne Ziel (Folge von ADR 0118 Punkt 1, nötig für das Kriterium „Erfassen auf BbOwned als Übertrag“).
- Lesesicht (`src/Server/Ledger/QueryHandlers.fs`, `Domain.fs`): `toEntryView` setzt `TransferAccountId = entry.TransferAccountId`; `withYnabTransferTarget`, `loadYnabAccountIds` und `Domain.ynabAccountIdsOf` entfallen; `bookingTemplateOf entry` und `bookingDefaultsOf` ohne Abbildung, der Zuletzt-Chip trägt die Kassenbuch-Id (Review-Fund aus ledger-bvrw9 behoben). `transferTargetsOf` unverändert (BB-eigene erst mit ledger-zhcmq).
- Client: ein Feld `Model.TransferTargets: RemoteData<TransferTargetView list>` statt `TransferTargets` (YNAB) und `SplitTransferTargets`; `RunLoadTransferTargets`/`TransferTargetsLoaded` rufen `getTransferTargets`, `RunLoadSplitTransferTargets` und `getBudgetAccounts` kommen in `src/Client/Components/Ledger/` nicht mehr vor (Settings lesen `getBudgetAccounts` weiter für die Karte „Konten“ und die ING-Auswahl). `View.transferTargetsFor` (Detail und Split-Zeile, `splitTransferTargetsFor` entfällt), `transferTargetsExcluding` über `LedgerAccountId`, `pickerAccountOfTarget` für alle drei Picker. `StartSetEntryTransfer`/`RunSetEntryTransfer`/`EntryTransferSet`/`RetryTransfer`/`UndoTransfer` tragen `LedgerAccountId`; `transferAccountName` sucht in Sicht und Kassenbuch-Konten über die Kassenbuch-Id. Die Konto-Auswahl von „Neue Buchung“ (`captureAccounts`) ist `bookingAccounts` aus Kontenliste und Sicht und zeigt dieselben Konten wie vorher. `CategoryPicker.PickerAccount.Id`, `ChoseAccount` und `CurrentAccount` sind `LedgerAccountId`, `pickerAccountOfYnab` entfällt. Sichtbar ändert sich nichts.
- Tests: `ValidationTests` (je Regel ein Fall, gespiegelt und BB-eigen, außerhalb des Budgets neu), `LedgerTransferPairWithoutYnabTests` (Übertrag auf ein BB-eigenes Konto mit Gegenbuchung dort, Detailsicht und Rückgängig-Ziel als Kassenbuch-Id; Wechsel gespiegelt, BB-eigen, gespiegelt ohne zurückgebliebene oder gelöschte Gegenbuchung; Ablehnung außerhalb des Budgets), `LedgerSplitTransferWithoutYnabTests` (Zeilenziel BB-eigen mit Gegenbuchung, Ablehnung gespiegelt und BB-eigen außerhalb), `LedgerBookingCaptureTests` (Erfassen auf `BbOwned` mit Kategorie und als Übertrag samt Gegenbuchung, Anfangsbuchung ohne Ziel auf `BbOwned` außerhalb mit `budgetUncategorizedShare = None`, geschlossenes `BbOwned` abgelehnt, Ziel außerhalb abgelehnt, beide Fehler gesammelt, `bookingAccounts` aus der Sicht, Chip mit Kassenbuch-Id), `LedgerCategoryChangeClientTests` (Rückgängig nach Zielwechsel stellt das alte Ziel per Kassenbuch-Id wieder her), `LedgerCaptureClientTests` (Konto-Auswahl wie vorher ohne BB-eigenes und Konto außerhalb; Quell-Grep: kein `getBudgetAccounts` im Kassenbuch, `Api.ledger.getTransferTargets` genau einmal; einmal laden). `LedgerTransferTests` zeigt die Kassenbuch-Id auf allen vier Lesewegen. Übrige Tests mechanisch auf `LedgerAccountId`, Retry-Inventar ohne `getBudgetAccounts`.
- Fixtures: `getBudgetAccounts`-Mock für das Kassenbuch entfernt in `scripts/ledger-capture-fixture.mjs` und `mockApp` in `scripts/layout-states.mjs`; das Tor des Zustands `kassenbuch-erfassen-feldfehler` hält jetzt `getTransferTargets`. In `scripts/nach-ohne-ynab.test.mjs` bleibt der Mock für die Settings-Karte „Konten“ (Iteration ohne ihn war rot). Kein Fixture trug `TransferAccountId` mit Wert, `PreviousTransferAccountId` steht nur als `null`. `settings-secrets.test.mjs` unverändert grün.
- Gate: `./verify.sh` endet mit `VERIFY: PASS` (dotnet 6528 grün, node 538 grün). Sweeps nicht gelaufen (keine sichtbare Änderung).
- README-Deltas: ledger im Block `README_DELTA` (Split-Schreibweg, Split-Editor, Übertrag in BB setzen, Buchung erfassen, Kontenwahl, Übertragszeile im Split ohne YNAB-Ziel, Übertragsziel, Übertragsziele), `npm run check:readme-delta -- --bc ledger --delta <delta> --hand <outcome>` Exit 0. Weitere Deltas als Dateien: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-fb961.delta-design-system.iter-2.json` (Ziel-Picker: `PickerAccount` mit `LedgerAccountId`), `check:readme-delta --bc design-system` Exit 0; `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-fb961.delta-ynab-sync.iter-2.json` (YnabAccount und Transfer-Ziel-Filter: `openOnBudgetAccounts` entfallen, Detail und „Neue Buchung“ aus der Sicht; seit Iteration 2 auch **Oberfläche ohne YNAB**: der Satz zu `bookingAccountBbOwnedText` ist ersetzt, der Server nimmt „Neue Buchung“ auf einem offenen BB-eigenen Konto seit ledger-fb961 an, die Oberfläche bietet es erst mit ledger-zhcmq an), `check:readme-delta --bc ynab-sync` Exit 0. banking-import (ING-Auswahl über `getBudgetAccounts`) passt.
- Handänderungen (Key commands, Bullet ohne fetten Kopf):
- ALT: (eine Buchung, `YnabAccountId`, ledger-qvjvs)
  NEU: (eine Buchung, Ziel als `LedgerAccountId` seit ledger-fb961, ledger-qvjvs)
- ALT: (`Validation.checkTransferTargetInLedger`: das eigene Konto, ein unbekanntes oder geschlossenes lehnen ab, keine Übertrags-Payee nötig)
  NEU: (`Validation.checkTransferTargetInLedger`: das eigene Konto, ein unbekanntes, geschlossenes oder außerhalb des Budgets lehnen ab, ein BB-eigenes Konto im Budget ist seit ledger-fb961 zulässig, keine Übertrags-Payee nötig)
- Ganz nachlesen (ledger): BuchungÜbernehmen passt, KategorieÄndern passt, SplitSetzen passt, ÜbertragSetzen nachgezogen (Handänderungen oben), BuchungErfassen passt, EntryTransferTargetSetInBb passt, EntryTransferTargetClearedInBb passt, TransferCounterpartAddedInBb passt (`PartnerAccountId` ist jetzt auch für ein BB-eigenes Partnerkonto gesetzt, der Satz „wird `TransferAccountId`“ stimmt), ValuationRecorded passt.
- Iteration 2 (nach Verifier-FAIL, README-Sync ynab-sync): nur der RESULT-Block und die Delta-Dateien ändern sich, kein Pfad im Worktree (`git status` unverändert gegenüber Iteration 1); das `VERIFY: PASS` aus Iteration 1 gilt nach der CLAUDE.md-Regel für RESULT-only-Wiederholungen weiter. Alle READMEs unter `.agentheim/knowledge/contexts/` erneut nach `bookingAccountBbOwnedText`, „nur in BB steht“, `openOnBudgetAccounts`, `checkSplitTransferTargetInLedger`, `withYnabTransferTarget`, `ynabAccountIdsOf`, `loadYnabAccountIds`, `SplitTransferTargets`, `splitTransferTargetsFor`, `pickerAccountOfYnab`, `ynabTransferTargetOf` und „bis ledger-fb961“ durchsucht: jeder Treffer liegt in einem Bullet, das eines der Deltas ersetzt (ledger: Split-Schreibweg, Split-Editor, Buchung erfassen, Übertragszeile im Split ohne YNAB-Ziel, Übertragsziel; design-system: Ziel-Picker; ynab-sync: Transfer-Ziel-Filter, Oberfläche ohne YNAB), `migrateSplitTransferTargetsOn` ist ein anderer Begriff. `check:readme-delta` für ledger (mit `--hand`), design-system und ynab-sync je Exit 0.
- Kann-Kandidaten (keine eigenen Tickets): `Scene.SavingsYnab` in `src/Tests/LedgerLinkedPairDiscardMemoTests.fs` wird nicht mehr gelesen; `scripts/measure-ledger-sort.fsx` setzte schon vorher `TransferAccountId` mit einer YNAB-Id und ist veraltet.