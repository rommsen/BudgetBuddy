---
id: ledger-bvw57
title: "Lesesicht Bankvergleich: je Konto mit Bankstand der von der Bank bestätigte Saldo, „noch nicht bei der Bank“, Bankstand mit Zeitpunkt und Differenz"
status: done
type: feature
context: ledger
created: 2026-12-09
completed:
depends_on: [banking-import-xg30v]
blocks: [ledger-j7ke3]
tags: [etappe-4, abgleich, bankstand, lesesicht, server]
related_adrs: ["0114", "0083", "0050", "0032"]
related_research: []
prior_art: [ledger-b1xwe]
---

## Why
Etappe 4 Punkt 5 (ADR 0114 Punkt 3). Der Vergleich soll nur dann eine Differenz zeigen, wenn die Bank etwas anderes hat.
Importe kommen in BB als `Uncleared` und zählen trotzdem als von der Bank bestätigt.

## What
- Neue Abfrage, Vorschlag `getBankComparison` (*Bankvergleich*), eigener Remoting-Endpoint statt eines Pflichtfelds in
  `LedgerAccountBalanceView` (sonst brechen die Fixtures in `scripts/*.test.mjs`).
- Je Kassenbuch-Konto mit Bankstand: bestätigter Saldo, „noch nicht bei der Bank“, Bankstand, Zeitpunkt des Bankstands,
  Differenz (Bankstand minus bestätigter Saldo). Konten ohne Bankstand fehlen.
- Bestätigt ist eine zählende Buchung (dieselbe Auswahl wie `ledgerBalancesByAccount`), die eine Verknüpfung `comdirect`,
  `ing` oder `importid` trägt oder `Cleared`/`Reconciled` ist. Die Rechnung ist eine reine Funktion in `Shared.Domain` oder
  `Ledger.Domain`, ein Lesezugriff ohne N+1.
- Prüfen beim Bau: steht `importid` in der Produktion nur an Buchungen aus einem Bankimport? Wenn nicht, die Regel auf
  `comdirect` und `ing` plus `Cleared`/`Reconciled` beschränken und im Outcome begründen.

## Acceptance criteria
- [ ] Bestätigt plus „noch nicht bei der Bank“ ergibt den Kontostand aus `getLedgerAccountBalances` (Property- oder
      Tabellentest über gemischte Buchungen).
- [ ] Eine importierte, ungeprüfte Buchung zählt als bestätigt; eine erfasste, ungeprüfte als noch nicht bei der Bank; eine
      erfasste, geprüfte als bestätigt; eine gelöschte zählt nirgends (Domain-Test je Fall).
- [ ] Die Differenz ist Bankstand minus bestätigter Saldo, Konten ohne Bankstand fehlen (Handler-Test).
- [ ] Zeile in `RemotingEndpointNegativeTests.fs`; Pipeline-Test unverändert grün.
- [ ] README-Delta sagt, dass die Abfrage bis ledger-j7ke3 ohne Aufrufer im Client ist.

## Notes
- Hängt nur an banking-import-xg30v (Tabelle und Befehl). banking-import-hgnck bringt weitere Konten, ändert die Abfrage
  nicht.

## Outcome

Neue Lesesicht **Bankvergleich** (ADR 0114 Punkt 3). `./verify.sh` im Worktree: VERIFY: PASS (dotnet 6813 grün, 18 übersprungen wie üblich in den Listen „(requires .env)“, node 456 grün). Keine sichtbare UI-Änderung, kein Punkt für die Prüfliste.

**Code**
- `src/Shared/Domain.fs`: `BankComparisonView` (`AccountId`, `ConfirmedBalance`, `NotYetAtBank`, `BankBalance`, `BankBalanceObservedAt`, `Difference`). Eigener Typ, `LedgerAccountBalanceView` bleibt unverändert.
- `src/Shared/Api.fs`, `src/Server/Api.fs`: Endpoint `getBankComparison: unit -> Async<BankComparisonView list>`. Kein Aufrufer im Client bis ledger-j7ke3. Die Playwright-Fixtures routen nur einzelne Endpoints per `page.route`, keine bildet das Interface vollständig nach, daher keine Fixture-Änderung.
- `src/Server/Ledger/Domain.fs`: `BankComparisonInput`, `isConfirmedByBank` (Bankimport `comdirect`/`ing` oder `Cleared`/`Reconciled`), `bankComparisons` (rein: zählend heißt nicht `DeletedInYnab` wie in `ledgerBalancesByAccount`, Summen per `sumMoney`, Konten ohne Bankstand fallen weg, Reihenfolge der Kontenliste).
- `src/Server/Ledger/Persistence.fs`: `loadBankBalances` (alle Bankstände, eine Abfrage), `loadBankComparisonInputs` (eine Abfrage über `ledger_entries` der Konten mit Bankstand, `EXISTS` auf `ledger_entry_links` mit System `comdirect` oder `ing` als Parameter). Kommentar an `loadBankBalance` nachgezogen (nur Tests rufen ihn).
- `src/Server/Ledger/QueryHandlers.fs`: `getBankComparison` mit drei Abfragen (`loadAccounts`, `loadBankBalances`, `loadBankComparisonInputs`), kein N+1.

**Tests** (`src/Tests/LedgerBankComparisonTests.fs`, neu)
- Kriterium 1: `testProperty` „bestätigt plus noch nicht bei der Bank ergibt den Kontostand“ über zufällig gemischte Buchungen zweier Konten (gelöscht, Import, `cleared` in allen drei Werten) gegen `ledgerBalancesByAccount`; dazu im Handler-Test der Abgleich gegen `getLedgerAccountBalances`.
- Kriterium 2: je ein Domain-Test für importiert ungeprüft (bestätigt), erfasst ungeprüft (offen), erfasst geprüft (bestätigt, `Cleared` und `Reconciled`), gelöscht (zählt nirgends, auch als Import oder geprüft).
- Kriterium 3: Domain-Test zur Differenz und zum fehlenden Konto; Handler-Test `getBankComparison` gegen In-Memory-SQLite mit Comdirect-Import, ING-Import, ungeprüfter Erfassung mit `BB:`-`importid`, geprüfter Erfassung, gelöschter Spiegel-Buchung und einem Konto ohne Bankstand (fehlt).
- Kriterium 4: Zeile `LedgerApi.getBankComparison` in `RemotingEndpointNegativeTests.fs` (schwach: Abfrage ohne Absturz, wie `getLedgerAccountBalances`). Pipeline-Test unverändert grün.
- Gegenprobe von Hand: `isConfirmedByBank` ohne `Cleared`-Zweig und die SQL-Abfrage mit `importid` statt `ing`: 2 Tests rot. Danach zurückgesetzt.

**Entscheidung: enge Regel ohne `importid`** (die Task ließ das offen)
- Geprüft am Code, nicht an der Produktion (kein Zugriff) und nicht an der Dev-Datenbank. `Ledger.Domain.linksFrom` stiftet eine `importid`-Verknüpfung bei `EntryImportedFromComdirect` und `EntryImportedFromIng` (Bankimport), aber auch bei `CashExpenseAdded` (feste `import_id` `BB:<EntryId>` jeder in BB erfassten Barbuchung), bei `EntryObservedInYnab` (jede `import_id` aus YNAB, darunter die alter BB-Barbuchungen), bei `EntryReplacedInYnab`, `EntryReplacementSentToYnab`, `EntryRestoreSentToYnab` und `EntryRestoredInBb` (Ersatz-`import_id`, auch vom Stamm `BB:` einer Erfassung). `importid` steht also nicht nur an Bankimporten. Deshalb gilt die enge Regel aus der Task: `comdirect` oder `ing` plus `Cleared`/`Reconciled`. Comdirect- und ING-Importe tragen immer zusätzlich ihre eigene Verknüpfung, gehen also nicht verloren.
- Folge: eine alte, vor dem BB-Import über YNAB hereingekommene Bankbuchung ohne `comdirect`/`ing`-Verknüpfung zählt nur als bestätigt, wenn sie in YNAB `Cleared` oder `Reconciled` ist. Bei Bankimporten über YNAB ist sie das in der Regel.

**Weitere Entscheidungen**
- Reihenfolge der Ergebnisliste: die von `loadAccounts`. Ein Bankstand zu einem Konto, das nicht in `ledger_accounts` steht, fällt weg.
- Differenz in der Währung des Bankstands; alle Beträge sind EUR, eine Prüfung auf abweichende Währung gibt es nicht.
- `loadBankBalance` (einzelnes Konto) bleibt für die Tests aus banking-import-xg30v bestehen; die Abfrage nutzt `loadBankBalances`.

**README**: Delta oben, `npm run check:readme-delta -- --bc ledger --delta <datei>` Exit 0, Prüfung 8 für ledger-j7ke3 erfüllt, „Ganz nachlesen: keine Einträge“. Keine Handänderungen.

**Kann-Hinweis (kein Ticket)**
- Die Negativzeile für `getBankComparison` ist schwach (Endpoint ohne Argument); einen echten Negativfall gibt es nicht.
