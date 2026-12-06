---
id: ledger-a7k4t
title: "Kontenwahl aus dem Kassenbuch: Übertragsziele, Neue Buchung und ING-Kontenauswahl lesen `ledger_accounts`, ohne YNAB-Aufruf, mit Schattenvergleich der Konten"
status: done
type: feature
context: ledger
created: 2026-12-06
completed:
depends_on: []
blocks: []
tags: [etappe-4, ohne-ynab, stammdaten, konten, uebertrag, schattenvergleich, server]
related_adrs: ["0111", "0016", "0106", "0107", "0110"]
related_research: []
prior_art: [ledger-at63w, ledger-t4rk8, ledger-ea70s]
---

## Why
Etappe 4 Punkt 2 (ADR 0111 Punkt 11). Kontenliste und Salden laufen schon ohne YNAB. Die Liste der Übertragsziele im
Detail, die Kontowahl in „Neue Buchung“, die Prüfung eines Übertragsziels und die Auswahl der ING-Importkonten in den
Einstellungen lesen aber live aus YNAB (`budgetAccounts()` mit 5-Minuten-Cache, `fetchTransferAccounts`,
`resolveTransferTarget`) und fallen ohne YNAB aus.

## What
- Der Spiegel schreibt je Konto die `transfer_payee_id` aus YNABs Kontenliste nach `ledger_accounts` (neue Spalte,
  wiederholbar angelegt). Sie dient nur dem Push bis Etappe 4 Punkt 4.
- `getBudgetAccounts` und der Port `BudgetAccounts` für „Neue Buchung“ liefern die offenen Konten aus
  `ledger_accounts`, ohne YNAB-Aufruf. Alle Konten gelten als Budget-Konten (ADR 0107 Nachtrag Punkt 2: kein Konto
  außerhalb des Budgets).
- `checkTransferTarget`, `resolveTransferTarget` und `Validation.resolveLedgerBookingAccounts` prüfen gegen die
  Kassenbuch-Konten. Ein geschlossenes Konto ist kein Ziel.
- Der Cache `budgetAccounts` und `withTrackingLocks` entfallen. Die Sperre für Überträge mit einem Tracking-Konto
  bleibt als Regel bestehen, greift aber bei keinem Konto mehr, weil es keines gibt; ob Code und Texte dazu
  entfallen, entscheidet der Worker nach Fundlage und nennt es im Outcome.
- Der Push eines Übertrags nimmt die `transfer_payee_id` aus `ledger_accounts`. Fehlt sie (Konto seit dem Bau noch
  nicht gespiegelt), gilt der heutige Weg über `YnabClient.getPayees` als Rückfall.
- Schattenvergleich je Spiegel-Lauf: YNABs Kontenliste gegen `ledger_accounts` (fehlt in BB, fehlt in YNAB, Name
  weicht ab, geschlossen weicht ab). Zeilen in einer Tabelle und eine Log-Zeile, ohne Anzeige (Muster ADR 0110).
- Sichtbar ändert sich nichts: gleiche Konten, gleiche Reihenfolge, gleiche Texte.

Nicht in dieser Task: Übertragsziele bleiben als `YnabAccountId` typisiert, die Einstellungen zeigen weiter auf
YNAB-Konto-Ids, Buchungen auf `BbOwned` bleiben abgelehnt (alles Punkt 4). Konto anlegen und schließen in BB
(Zeile im Fahrplan, nach Punkt 4).

## Acceptance criteria
- [ ] GIVEN drei Konten in `ledger_accounts`, eines geschlossen, und ein YNAB-Port, der bei jedem Aufruf scheitert,
      WHEN `getBudgetAccounts` gerufen wird, THEN kommen die zwei offenen in der heutigen Reihenfolge, und der Port
      wurde nicht gerufen (Handler-Test mit Zähler).
- [ ] GIVEN derselbe scheiternde Port, WHEN eine neue Buchung als Übertrag auf ein offenes Konto erfasst wird, THEN
      steht sie im Kassenbuch (der Push scheitert wie heute mit „noch nicht in YNAB“); auf ein geschlossenes oder
      unbekanntes Konto lehnt BB mit dem heutigen Satz ab.
- [ ] GIVEN derselbe scheiternde Port, WHEN im Detail ein Übertragsziel gesetzt wird, THEN prüft BB das Ziel gegen
      `ledger_accounts`.
- [ ] GIVEN YNABs Kontenliste mit `transfer_payee_id`, WHEN der Spiegel läuft, THEN steht sie je Konto in
      `ledger_accounts`; ein zweiter Lauf ändert nichts (In-Memory-SQLite).
- [ ] GIVEN ein Konto mit `transfer_payee_id` in `ledger_accounts`, WHEN ein Split mit Übertrags-Zeile gepusht wird,
      THEN trägt der Body dieselbe `payee_id` wie heute, ohne Aufruf von `getPayees`; fehlt sie, läuft der Rückfall.
- [ ] GIVEN je ein Fall je Klasse (fehlt in BB, fehlt in YNAB, Name, geschlossen), WHEN verglichen wird, THEN entsteht
      je Fall genau eine Zeile, für gleiche Konten keine (reine Funktion, Literale). Wirft der Vergleich, läuft der
      Spiegel wie ohne ihn.
- [ ] Die ING-Kontenauswahl in den Einstellungen lädt mit scheiterndem YNAB-Port.
- [ ] Im Code gibt es den Cache `budgetAccounts` und `withTrackingLocks` nicht mehr (`grep` im Outcome).
- [ ] Ändert sich ein Record in `src/Shared` (`YnabAccount`), sind die Playwright-Fixtures im selben Schritt
      nachgezogen; `npm run test:scripts` ist grün.
- [ ] README ledger nennt `ledger_accounts` als Quelle der Kontenwahl, die Spalte und den Schattenvergleich; ADR 0016
      hat den Nachtrag.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Echte Daten (Produktion, gelesen 2026-12-06): sieben Konten, alle `BankAccount`, alle YNAB-gespiegelt.
- Fundstellen: `Api.fs` (`budgetAccounts` um Zeile 1248, `withTrackingLocks` 1270, `BudgetAccounts` 496),
  `Validation.fs:774-805`, `Ledger/CommandHandlers.fs` (`syncAccounts` um 165, `resolveTransferTarget` um 2453),
  `YnabClient.fs` (`resolveTransferPayees`, `transferPayeesFor`), Client `Ledger/State.fs:4507`,
  `Settings/State.fs:238`.
- Gemeinsame Dateien mit budgeting-c4t7k (Spiegel-Lauf in `Ledger/CommandHandlers.fs`): nicht in derselben Welle,
  oder der Conductor prüft die Überschneidung vorher.
- Ungeprüfte Annahme aus dem Bericht: YNABs API kann Konten anlegen, aber weder umbenennen noch schließen. Für diese
  Task ohne Belang.

## Verifier note (iteration 1)

**REASONS:**
- Check 1, Kriterium 1 („kommen die zwei offenen in der heutigen Reihenfolge“) und die Zeile „Sichtbar ändert sich nichts: gleiche Konten, gleiche Reihenfolge, gleiche Texte“ sind nicht erfüllt. Vor der Änderung lieferte `getBudgetAccounts` (`budgetAccounts` → `YnabClient.fetchBudgetAccounts`) die Konten in der Reihenfolge von YNABs Antwort, unsortiert. Der Client sortiert auch nicht: `openOnBudgetAccounts` in `src/Shared/Domain.fs:432` filtert nur, die Ziele in Detail und Split-Editor kommen aus `src/Client/Components/Ledger/View.fs:1544`, die ING-Auswahl nutzt `IngYnabAccounts` wie geliefert. Das neue `Ledger.QueryHandlers.getBudgetAccounts` / `ReadModel.budgetAccountsOf` liefert nach Name sortiert. Die Task lässt das nicht offen. Der Test „die offenen gespiegelten Konten nach Name mit dem Stand aus dem Kassenbuch, ohne YNAB“ (`src/Tests/LedgerAccountSourceTests.fs:325`) prüft die Namensfolge, kein Test deckt „heutige Reihenfolge“. Die Kontenliste für das Erfassen in „Neue Buchung“ (`bookingAccounts`) ist nicht betroffen.
- Geprüft und in Ordnung (kein Grund für dieses FAIL): Kriterium 1 „Port nicht gerufen“ trägt (Endpoint ohne YNAB-Port, ohne Token jetzt `Ok`); Kriterien 2 bis 6 belegt, auch Wurf-Fall und Live-Anschluss über `liveMirrorFetchers`; die Ablehnung ohne Payee bis zum ersten Spiegel-Lauf passt zum bisherigen Satz, der Rückfall über `getPayees` beim Split-Push ist wie verlangt gebaut; die entfernten Tests betreffen nur Entfallenes; Migration wiederholbar; grep-Kriterium erfüllt; ADR-0016-Nachtrag auf main deckt das Kriterium; README-Delta-Gate Exit 0; `./verify.sh` im Worktree `VERIFY: PASS` (dotnet 6553, node 465).

**SUGGESTED_FIX:** YNABs Reihenfolge behalten, ohne YNAB zu rufen. Der Spiegel hält je Konto die Position in YNABs Kontenliste in `ledger_accounts` fest (etwa Spalte `ynab_position`, gesetzt von `saveAccountWithTransferPayee`), `getBudgetAccounts` sortiert danach, und der Test zu Kriterium 1 nutzt eine YNAB-Folge, die nicht alphabetisch ist (etwa [B, A] hinein, [B, A] heraus). Den Satz „nach Name“ im README-Delta anpassen. Will Roman ausdrücklich die Namensfolge, muss das als freigegebene Abweichung in die Task; der Worker kann das nicht entscheiden.

**ITERATION_HINT:** likely-fixable

## Outcome

Die Kontenwahl kommt aus dem Kassenbuch (ADR 0111 Punkt 11). `./verify.sh` endet mit `VERIFY: PASS (dotnet 6555 grün, node 465 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`. In Iteration 1 war der erste Lauf rot: drei Migrationstests riefen `migrateLedgerEntryColumns` auf einer Verbindung ohne `ledger_accounts` auf. Die Migration der Spalten steht deshalb in `createLedgerSchemaOn`. Kein Expecto-Abbruch. Auf 5081/5181 lief nichts.

**Nachbesserung nach Verifier-FAIL (Iteration 2)**: `getBudgetAccounts` lieferte die Konten nach Name, die Task verlangt die heutige Reihenfolge, also die Folge von YNABs Kontenliste. Jetzt schreibt der Spiegel je Konto die Stelle in YNABs Kontenliste in die neue Spalte `ledger_accounts.ynab_position` (`syncAccounts` mit `List.indexed`, `Ledger.Persistence.saveMirroredAccount`; frisch im `CREATE TABLE`, für bestehende Tabellen per `ALTER TABLE` in `createLedgerSchemaOn`, wiederholbar). `ReadModel.budgetAccountsOf` sortiert nach dieser Stelle (`Ledger.Persistence.loadYnabPositions`). Ein Konto ohne Stelle (seit dem Bau noch nicht gespiegelt) steht hinter den Konten mit Stelle, untereinander nach Name. Die Übertragsziele aus `loadTransferAccounts` dienen nur der Prüfung, sichtbar wird ihre Folge nirgends; sie bleiben unverändert. Die Kontenliste des Kassenbuchs (`loadAccounts ... ORDER BY name`) und die Kontowahl beim Erfassen bleiben, wie sie sind. Eine geänderte Stelle löst im Schattenvergleich nichts aus, `compareAccounts` kennt keine Klasse Reihenfolge. Neue oder geänderte Tests: der Test zu Kriterium 1 mit der YNAB-Folge B, geschlossenes C, A (Erwartung B, A, dann E und G ohne Stelle nach Name). Gegenprobe ausgeführt: ohne die Sortierung nach `ynab_position` ist er rot. Dazu „der Spiegel schreibt die Stelle in YNABs Kontenliste und zieht sie bei geänderter Folge nach, ohne Vergleichszeile“ (live angeschlossener Vergleich: nur die Zeilen „fehlt in BB“ des ersten Laufs), „eine andere Folge in YNABs Kontenliste ergibt keine Zeile“ (rein) und die Migrationsprüfung um `ynab_position` erweitert.

**Was gebaut ist**
- Spalten `ledger_accounts.transfer_payee_id` und `ynab_position`, frisch im `CREATE TABLE`, für bestehende Tabellen per `ALTER TABLE` in `createLedgerSchemaOn` (wiederholbar). `YnabAccountObservation.TransferPayeeId` liest YNABs `transfer_payee_id`. `syncAccounts` schreibt beide über `Ledger.Persistence.saveMirroredAccount` (`None` lässt einen gespeicherten Wert stehen; `saveAccountWithTransferPayee` ohne Stelle für Tests). `loadTransferPayees` und `Ledger.CommandHandlers.loadKnownTransferPayees` lesen sie.
- `getBudgetAccounts` ist `Ledger.QueryHandlers.getBudgetAccounts`: die offenen gespiegelten Konten aus `ledger_accounts` in der Folge von YNABs Kontenliste (ohne Stelle dahinter nach Name), mit dem Stand aus dem Kassenbuch, `OnBudget = true` (`ReadModel.budgetAccountsOf`). Kein YNAB-Aufruf, das `Result` im Vertrag bleibt. `src/Shared` ändert keinen Record (`YnabAccount` ist gleich geblieben), deshalb brauchen die Playwright-Fixtures keine Änderung. Geändert ist nur der Doc-Kommentar in `src/Shared/Api.fs`.
- `Ledger.CommandHandlers.loadTransferAccounts` (rein: `transferAccountsOf`) baut die Übertragsziele aus `ledger_accounts`. `resolveTransferTarget` (beim Setzen und beim Erneut senden) und `addLedgerBooking` (Werkzeug `LedgerBookingTools.TransferAccounts`, angeschlossen in `Api.addLedgerBookingWith`) prüfen dagegen mit `Validation.checkTransferTarget` bzw. `resolveLedgerBookingAccounts`. Damit entfallen `TransferWriteTools.Accounts` und `LedgerBookingPorts.BudgetAccounts`, außerdem `YnabClient.fetchTransferAccounts`, `parseTransferAccountsResponse` und `bookingAccountsFailedText`.
- Push: `YnabClient.transferPayeesWith`, `splitBodyWith` und `replacementBodyWith` nehmen die Payees aus dem Kassenbuch. Nur wenn ein Ziel fehlt, rufen sie `getPayees` als Rückfall. `updateSplits`, `createReplacement` und `replaceSplitTransaction` haben dafür den Parameter `known`. In `Api.fs` laden `PutSplits` und `createReplacementWithLedgerPayees` (Split-Ersatz und Wiederherstellen nach Löschen) die Payees per `loadKnownTransferPayees`.
- Schattenvergleich: `Ledger.Domain.compareAccounts`, `accountComparisonLogLine` und `accountComparisonsDifferFromLastRecorded` sind rein. `Ledger.Persistence.recordAccountComparisonsOn` schreibt die Tabellen `ledger_account_comparisons` (Index auf `recorded_at`) und `ledger_account_comparison_runs`, beides in einer Transaktion und nur bei geänderter Menge. `Ledger.CommandHandlers.compareAccountsInShadow` mit `liveAccountShadowPort` schreibt das Log nach stderr. Angeschlossen ist der Vergleich über das neue Feld `MirrorFetchers.CompareAccounts` in `liveMirrorFetchers`. `runMirrorWith` ruft ihn nach dem Konten-Abruf und vor `syncAccounts` auf, ein Wurf geht nur mit dem Typnamen ins Log.
- Entfernt: `budgetAccountsCache`, `budgetAccounts` und `withTrackingLocks` in `Api.fs`, dazu im Lesepfad `ReadModel.withTrackingLock`, `withTransferTrackingLock`, `trackingLedgerAccounts` und `trackingYnabAccounts` samt ihrer Tests (`LedgerSplitReadTests`, `LedgerAmountTests`).

**Kriterien und Tests** (neu: `src/Tests/LedgerAccountSourceTests.fs`)
- AC1 und ING-Auswahl: „die offenen gespiegelten Konten in der Folge von YNABs Kontenliste, ungespiegelte dahinter nach Name, mit Stand, ohne YNAB“. Der Test ruft `Server.Api.ledgerApi.getBudgetAccounts` auf einer Testdatenbank ohne Token auf; vorher kam dort `Error`. Einen YNAB-Port, den man zählen könnte, hat der Endpoint nicht mehr. Die Zeile in `RemotingEndpointNegativeTests` erwartet jetzt `Ok`. Die ING-Kontenauswahl ruft denselben Endpoint (`Settings/State.fs`), ein eigener Test dafür ist nicht nötig.
- AC2: „API-Adapter: mit scheiterndem YNAB steht ein Übertrag auf ein offenes Konto im Kassenbuch, geschlossen und unbekannt lehnt BB ab“ (`LedgerBookingCaptureTests`). Der Push scheitert, die Buchung steht als „noch nicht in YNAB“ im Kassenbuch. YNAB wird nur für den Push gefragt.
- AC3: Die Übertragstests (`LedgerTransferTests`) legen die Ziele jetzt nur noch in `ledger_accounts` an, die Probe hat keine Konten mehr. Abgelehnt werden geschlossen, unbekannt und ohne Payee. Der Regressionstest „Erneut senden ... ein inzwischen geschlossenes geht nicht hinaus“ schließt das Ziel in `ledger_accounts`.
- AC4: „der Spiegel schreibt YNABs transfer_payee_id je Konto, ein zweiter Lauf ändert nichts“, dazu „eine bestehende Kontentabelle bekommt die Spalten transfer_payee_id und ynab_position ...“.
- AC5: „Übertrags-Payees beim Push“, drei Tests mit zählendem Payee-Port (aus dem Kassenbuch 0 Aufrufe, Rückfall genau 1 Aufruf, Neuanlage eines ganzen Übertrags). Der Anschluss in `Api.fs` lässt sich ohne Netz nicht per Verhalten belegen. Er steht deshalb im Strukturwächter `apiWirings` (zwei neue Muster) mit drei Gegenbeweisen (`async.Return Map.empty` statt `loadKnownTransferPayees`, `updateSplits Map.empty`).
- AC6: rein „je Fall einer Klasse genau eine Zeile ...“ mit Literalen, „die Log-Zeile ordnet jede Zahl ihrer Klasse zu“ (1, 2, 3, 4), Festhalte-Regel und Tabellen. Im Lauf: „wirft der Vergleich, läuft der Spiegel wie ohne ihn und das Log nennt nur den Typnamen“, „der Vergleich sieht BBs Stand vor dem Nachziehen ...“ mit exakten Log-Literalen. Den Live-Anschluss belegt „der Live-Anschluss hält die Abweichungen in ledger_account_comparisons fest und schreibt ins Server-Log“. Mit einem No-op in `liveMirrorFetchers` wird genau dieser Test rot. Dabei kam ein Fehler ans Licht: `Log = eprintfn "%s"` band den stderr-Writer beim Start. Jetzt steht dort `fun line -> eprintfn "%s" line`.
- AC8 `grep -rn "budgetAccounts\b\|budgetAccountsCache\|withTrackingLocks\|withTrackingLock\b\|fetchTransferAccounts" src scripts` findet nur noch die lokale Fixture-Variable `budgetAccounts` in `src/Tests/LedgerCategoryChangeClientTests.fs:696` (Client-Testdaten, nicht der Cache).
- AC9 `npm run test:scripts`: 465 grün.

**Vom Worker entschieden**
- Reihenfolge (Iteration 2): die Folge von YNABs Kontenliste beim letzten Spiegel-Lauf, wie vorher. Ein Konto ohne Stelle (seit dem Bau noch nicht gespiegelt) steht hinter den Konten mit Stelle, untereinander nach Name. Nach dem ersten Spiegel-Lauf nach dem Deploy haben alle gespiegelten Konten eine Stelle.
- Stand in der ING-Kontenauswahl: Er kommt jetzt aus dem Kassenbuch (wie in der Kontenliste) statt aus YNABs `balance`. Bei gespiegelten Konten sollte das derselbe Wert sein.
- Fehlt die `transfer_payee_id` eines Ziels (Konto seit dem Bau noch nicht gespiegelt), lehnen Setzen und Erfassen eines Übertrags mit dem heutigen Satz „Für das Zielkonto gibt es in YNAB keinen Übertrags-Payee“ ab. Einen Rückfall über `getPayees` gibt es dort nicht, weil das Ereignis die Payee trägt. Der erste Spiegel-Lauf nach dem Deploy füllt die Spalte. Den Rückfall über `getPayees` gibt es nur beim Push von Split und Neuanlage.
- Tracking-Sperre: Im Lesepfad ist sie samt Funktionen und Tests entfernt. Im Befehl bleibt die Live-Prüfung (`IsTrackingAccount` beim Aufteilen und beim Betrag eines Übertrags), ebenso die Texte `trackingSplitReason` und `amountTrackingTransferReason`, weil der Befehl sie noch nutzt. Ohne Tracking-Konto in YNAB greift sie nicht. Sichtbare Texte fallen keine weg.
- BB-eigene Konten (heute keine) fehlen in der Kontenwahl und im Schattenvergleich, weil sie keine YNAB-Konto-Id haben.
- Der Comdirect-Import-Push (`YnabClient.resolveTransferPayees`) holt seine Übertrags-Payees weiter über `getPayees`. Die Task nennt nur den Übertrags- und Split-Push.

**README-Delta** (nach Iteration 2 neu geprüft): `npm run check:readme-delta -- --bc ledger --delta <datei>` endet mit Exit 0, ohne `--keep`. Die Liste „ganz nachlesen“ nennt `## Key commands: BetragSetzen (gemeinsam: IsTrackingAccount)`: passt (der Befehl prüft weiter live über den Port).

**Handänderung README (Key commands, per replace nicht erreichbar)**: Der Abschnitt `## Key commands` hat keinen Bullet mit fettem Kopf. Das Gate meldet Prüfung 6 (Exit 1), deshalb fehlt der Abschnitt im README_DELTA. Bitte die beiden Bullets von Hand vollständig ersetzen:
- `- *ÜbertragSetzen*: ...` durch:
- *ÜbertragSetzen*: `Ledger.CommandHandlers.setEntryTransfer` (eine Buchung, `YnabAccountId`, ledger-qvjvs), API `setEntryTransfer` (Validierung `Server.Validation.validateTransferRequest`). Das Ziel prüft der Befehl gegen die Kassenbuch-Konten (`loadTransferAccounts`: `ledger_accounts` mit der `transfer_payee_id` aus dem Spiegel, ohne YNAB-Aufruf, ledger-a7k4t); Werkzeug als Port `TransferWriteTools` nur noch `Push`: `YnabClient.updateTransfer`. Abgelehnt werden (Fehler, kein Ereignis, kein PUT): unbekannte oder in YNAB gelöschte Buchung, Split-Buchung oder Split-Baseline im offenen Fehlschlag (wie `setEntryCategory`), nicht mit YNAB verknüpft, das eigene Konto, ein Konto, das in `ledger_accounts` fehlt oder geschlossen ist („Das Zielkonto ist kein offenes Budget-Konto“), ein Konto ohne Übertrags-Payee (der Spiegel hat sie noch nicht geschrieben). Ziel gleich Ist: `CategoryUnchanged`. Sonst zuerst `EntryTransferTargetSetInBb`, dann der PUT mit `payee_id` = `transfer_payee_id` des Ziels und ohne `category_id` (`TransferWrite.MakeTransfer`; ein 200 ohne `transfer_account_id` gilt als Fehlschlag). Der Weg zurück läuft über `setEntryCategory`: bei einem Übertrag zwischen Budget-Konten schreibt es `EntryTransferTargetClearedInBb` und sendet `category_id`, `payee_id` = null und `payee_name` = Payee aus BB (`TransferWrite.BackToCategory`); `setEntryCategory` lehnt einen solchen Übertrag damit nicht mehr ab. "Erneut senden" (`retryCategorizationOrSplitWriteBack`) sendet bei einem Übertrags-Fehlschlag den BB-Stand über dieselben Wege. Beide laufen unter der Schreib-Sperre.
- `- *BuchungErfassen*: ...` durch:
- *BuchungErfassen*: `Ledger.CommandHandlers.addLedgerBooking` (ledger-at63w), API `addLedgerBooking` über `Server.Api.addLedgerBookingWith` (Ports `LedgerBookingPorts`, live `liveLedgerBookingPorts`; Prüfung `Validation.validateLedgerBooking`), Werkzeuge `LedgerBookingTools` (Kassenbuch-Konten, Import-Konto, Übertrags-Ziele `TransferAccounts` aus `ledger_accounts` über `loadTransferAccounts` ohne YNAB-Aufruf (ledger-a7k4t), Kategorie-Auflösung, Einzel-Post `YnabClient.createTransactionFor`). Lesen: `getLedgerBookingDefaults` (`QueryHandlers.getLedgerBookingDefaultsWith`) und `getBookingCategoryForPayee` (`getBookingCategoryForPayeeWith`).

### Nachtrag für ADR 0016

Auf `main` steht schon der Nachtrag „Nachtrag 2026-12-06, Kontenwahl aus dem Kassenbuch (ADR 0111 Punkt 11)“ (Kontenwahl liest `ledger_accounts`, Spiegel schreibt die `transfer_payee_id`). Er deckt das Kriterium. Als Ergänzung, direkt darunter anzuhängen:

#### Nachtrag 2026-12-06, nach dem Bau (ledger-a7k4t)
Die Kontenwahl kennt keine Tracking-Konten: jedes gespiegelte Konto gilt als Budget-Konto (ADR 0107 Nachtrag Punkt 2), die On-Budget-Eigenschaft liest BB nicht mehr aus YNAB. Ein BB-eigenes Konto steht nicht in der Kontenwahl, weil es keine YNAB-Konto-Id hat. Jeder Spiegel-Lauf vergleicht YNABs Kontenliste mit `ledger_accounts` im Schatten (fehlt in BB, fehlt in YNAB, Name, geschlossen; Tabelle `ledger_account_comparisons`, eine Log-Zeile), ohne Anzeige.

**Follow-ups** (Kann-Sammlung ledger)
- `Server.Budgeting.CategoryList.livePort.Log = eprintfn "%s"` bindet stderr beim Start wie der hier behobene Fall. In der Produktion ändert sich stderr nicht, ein Test mit `Console.SetError` sähe die Zeile aber nicht.
- `YnabClient.resolveTransferPayees` (Comdirect-Import-Push) könnte die Payees ebenfalls aus `ledger_accounts` nehmen.
- Die Live-Prüfung `IsTrackingAccount` in den Split- und Betrags-Befehlen fragt YNAB weiter. Nach Etappe 4 Punkt 4 kann sie samt Texten entfallen.
