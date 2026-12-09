---
id: banking-import-hgnck
title: "Der ING-Abruf holt im selben FinTS-Dialog per HKSAL den Saldo jedes Importkontos und legt ihn als Bankstand ab"
status: done
type: feature
context: banking-import
created: 2026-12-09
completed:
depends_on: [banking-import-xg30v]
blocks: [ledger-bvw57]
tags: [etappe-4, abgleich, bankstand, ing, fints, sidecar, server]
related_adrs: ["0114", "0102", "0103"]
related_research: [ing-fints-anbindung-2026-11-06]
prior_art: [banking-import-xhvs8, banking-import-pf5n2]
---

## Why
Etappe 4 Punkt 5 (ADR 0114). ING-Girokonto und ING-Tagesgeld sollen wie das Comdirect-Girokonto einen Bankstand haben.
Die ING bietet HKSAL laut UPD an (`fints-sidecar/contract/accounts-ok.json`), ohne TAN (Research ing-fints-anbindung).

## What
- Sidecar (`fints-sidecar/bank.py`, `statements`): im selben Dialog nach den CAMT-Auszügen den Saldo des Kontos holen
  (python-fints `get_balance`), Betrag, Währung und Buchungsdatum des Saldos mitgeben. Kein zweiter Dialog, keine zweite
  PIN-Abfrage. Vertrag (`contract.py`, `contract/`) um das optionale Feld erweitern.
- Server: der ING-Adapter reicht den Saldo an den quellneutralen Weg aus banking-import-xg30v weiter, je Importkonto.
- Liefert die Bank keinen Saldo oder scheitert HKSAL, laufen die Auszüge normal; kein Bankstand, alter bleibt.

## Acceptance criteria
- [ ] Sidecar-Test: ein Dialog mit HKSAL-Antwort liefert Auszüge und Saldo; ohne HKSAL oder mit Ablehnung nur die Auszüge,
      der Dialog gilt als gelungen.
- [ ] Vertragstest Sidecar und Server: das neue Feld ist optional, eine Antwort ohne Feld bleibt gültig.
- [ ] Server-Test: ein ING-Abruf mit Saldo legt den Bankstand für das Kassenbuch-Konto des jeweiligen Importkontos ab.
- [ ] Keine echten Kontodaten in Fixtures.

## Notes
- Bankstand und Abrufzeit: der Zeitpunkt bleibt die Uhr des Abrufs wie bei Comdirect; das Saldodatum der Bank nur, wenn
  der Worker es für die Anzeige braucht, sonst weglassen.

## Outcome

Der ING-Abruf legt je Importkonto den Bankstand im Kassenbuch ab (ADR 0114 Punkt 1 und 2). `./verify.sh` im Worktree: VERIFY: PASS (dotnet 6812 grün, node 391 grün, Browser-Tests außer [fable] übersprungen, Diff ohne Client-Pfade). Sidecar-Tests (`docker build --target test fints-sidecar/`, ohne Netz): 60 grün, vorher 50.

**Sidecar** (`fints-sidecar/`)
- `bank.py`: `FintsBank.statements` ruft nach `get_transactions_xml` im offenen Dialog `client.get_balance(account)` (python-fints nutzt den stehenden Dialog, keine zweite Anmeldung). `_balance_of` nimmt nur einen `mt940`-Saldo mit Decimal-Betrag (Vorzeichen aus Soll/Haben), Währung aus drei Großbuchstaben und Datum; `None`, eine verlangte TAN (`NeedTANResponse`) oder ein Saldo ohne Währung ergeben keinen Saldo. Jede Ausnahme im Saldoabruf (HKSAL nicht angeboten, abgelehnt) ergibt keinen Saldo, die Auszüge gelten.
- `FeedbackRecorder.balance_section`: Rückmeldungen auf HKSAL landen in `balance_feedback`, nicht in `order`. Sonst machte eine 9xxx auf HKSAL beim Server aus dem ganzen Umsatzabruf `IngOrderRejected`.
- `contract.py`: `Balance(amount, currency, date)`, `StatementsResult.balance`, `statements_response` schreibt `balance` nur, wenn es einen Saldo gibt (`amount` als Text per `format(…, "f")`, ohne Exponent). Neue Vertragsdatei `contract/statements-mit-saldo.json` (erfundener Saldo -87,65 EUR), `statements-ok.json` bleibt ohne Feld. README des Sidecars: Saldo-Absatz und Zeile in der Vertragstabelle.

**Server**
- `src/Server/Ing/FintsSidecarClient.fs`: `IngBalanceAnswer` (`IngBalanceOf of Money`, `IngNoBalance`, `IngBalanceUnreadable`), `IngStatements { Documents; Balance }`. `judgeStatements` und `fetchStatementsWith` liefern `IngStatements`. `balance` ist optional (`null` gilt wie fehlend); ein unlesbarer Saldo macht die Antwort nicht unlesbar.
- `src/Server/BankImport.fs`: neu `bookFetchedWithBalance` (öffentlich) über das gemeinsame private `bookAndRecordBalance`, das jetzt auch `fetchAndBook` nutzt; `balanceOrLog` schreibt dieselbe Log-Zeile wie bei Comdirect („Bankstand <Ziel> nicht abgerufen (<Detail>), der alte Stand bleibt.“). `recordBalance` nimmt das Ziel statt der Quelle. Verhalten von Comdirect unverändert.
- `src/Server/Ing/IngImport.fs`: `fetchIngWith` liefert `IngFetched { Transactions; BeforeStartDate; Balance }`, `balanceOfAnswer` macht daraus Betrag oder Log-Detail (`ingBalanceMissingDetail`, `ingBalanceUnreadableDetail`), `bookAccount` bucht über `bookFetchedWithBalance`. Live-Anschluss: `Api.liveIngImportPorts` nutzt `liveImportPortsWithoutIng` mit `BankBalance = { Record = Ledger.CommandHandlers.recordBankBalance; … }` (seit xg30v, unverändert), also erreicht der Saldo in der Produktion das Kassenbuch.

**Entscheidungen des Workers (nicht in der Task festgelegt)**
- Zeitpunkt ist `FetchRequest.Now` (Uhr des Abrufs) wie bei Comdirect. Das Saldodatum der Bank schickt der Sidecar mit (Task), der Server liest es nicht: die Anzeige (ledger-j7ke3) zeigt laut ADR 0114 den Zeitpunkt des Abrufs.
- Abgelegt wird nur nach gelungenem Buchen, wie in der Vorlage xg30v (sonst eine Differenz, die nur der Fehlschlag erzeugt).
- Die HKSAL-Rückmeldungen gehen nicht in die Antwort und nicht ins Sidecar-Log. Grund: kleinste Vertragsänderung; der Server loggt fehlenden Saldo ohnehin.
- Betrag als Text statt JSON-Zahl, damit kein Leser ihn als Gleitkommazahl rundet; der Server nimmt nur Vorzeichen und Punkt, keinen Exponenten.
- Ein Verbindungsfehler während HKSAL wird im Sidecar geschluckt; das Dialogende danach meldet ihn wie bisher.

**Tests (Kriterien)**
- Kriterium 1 (Sidecar): `test_bank.py` „balance_comes_after_the_statements_in_the_same_dialog“ (ein Client, Reihenfolge HKCAZ dann HKSAL, Saldo -87.65 EUR), „a_credit_balance_is_positive“, „hksal_feedback_stays_out_of_the_order_feedback“, „without_balance_the_statements_still_count_and_the_dialog_succeeds“ (ohne HKSAL, abgelehnt mit 9210, ohne HISAL, TAN verlangt, ohne Währung), unbekannte IBAN ruft kein HKSAL; `BalanceSectionTests` (Trennung, keine Ablehnung, danach zählt `order` wieder).
- Kriterium 2: Sidecar `test_contract.py` (ohne Saldo kein Feld, Betrag als Text ohne Exponent), `test_endpoints.py` (Antwort ohne Feld; mit Saldo gleich `statements-mit-saldo.json`, eine Anmeldung). Server `FintsSidecarContractTests`: neue Datei mit Urteil, ohne Feld oder `null` gleich `IngNoBalance` (auch `statements-ok.json` und `statements-3010-mit-daten.json`), sieben unlesbare Formen ergeben `IngBalanceUnreadable` mit erhaltenem Dokument.
- Kriterium 3: `IngImportTests` Liste „ING-Abruf: Saldo als Bankstand je Importkonto“: Girokonto und Extra-Konto mit je eigenem Saldo landen auf ihrem eigenen Kassenbuch-Konto (echtes `recordBankBalance`, gelesen per `loadBankBalance`), Zeitpunkt die Uhr des Abrufs, je Konto ein Aufruf, kein Betrag, keine IBAN im Log. Ohne Saldo und mit unlesbarem Saldo: gebucht, genau eine Log-Zeile mit dem Detail, alter Stand bleibt. YNAB nicht erreichbar: kein Bankstand. Ablegen wirft: gebucht, nur Typname im Log. Die Platzhalter-Ports `BankBalance` in der Probe sind durch echte Prüfungen ersetzt.
- Kriterium 4: alle Werte erfunden (Beispiel-IBANs der bestehenden Fixtures, Saldo -87,65 / 1234,50).
- Gegenprobe von Hand: Sidecar ohne `balance_section`-Trennung und ohne Saldoabruf (3 rot); ING-Abruf mit festem `Error ingBalanceMissingDetail` statt des Saldos (3 von 4 rot, der vierte prüft „kein Bankstand“). Danach zurückgesetzt.

**README**
- banking-import: `README_DELTA` oben (auch als Datei `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-hgnck.delta-banking-import.json`), `npm run check:readme-delta -- --bc banking-import` Exit 0, Prüfung 8 für ledger-bvw57 und ledger-j7ke3 erfüllt, nichts ganz nachzulesen. Neben **Bankstand beim Abruf**, **FinTS-Sidecar** und **ING-Abruf** sind **Abruf mit Buchen** und **Invariante geändert bei der ING** (Abschnitt Aggregates) nachgezogen, weil die ING nicht mehr über `bookFetched` bucht.
- ledger: Delta als Datei `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-hgnck.delta-ledger.json` (Bullet **Bankstand**: Comdirect und die ING-Importkonten bekommen einen Bankstand). Dazu eine Handänderung am Bullet *BankstandBeobachten* unter `## Key commands` (per replace nicht erreichbar) als Datei `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-hgnck.hand-ledger.md`. `npm run check:readme-delta -- --bc ledger --delta <delta-ledger> --hand <hand-ledger>` Exit 0, nichts ganz nachzulesen.

**Für die Kann-Sammlung banking-import (Hinweis, kein Ticket)**
- `BankImport.bookFetched` hat nach dieser Task keinen Aufrufer in der Produktion mehr, nur noch `BankImportTests`. Entfernen oder die Tests auf `bookFetchedWithBalance` umstellen.
- Ob die ING HKSAL im selben Dialog wirklich beantwortet, belegt nur ein Live-Lauf; ohne Saldo steht im Server-Log „die ING lieferte keinen Saldo“.
- Prüfliste: keine sichtbare Änderung, kein Punkt.

**Bei der Integration (Conductor):** ledger-bvw57 lag inzwischen auf `main`. Das ledger-Delta wurde auf den neuen Bullet **Bankstand** angewandt (Satz zu ING-Konten), im banking-import-Delta liest jetzt der **Bankvergleich** den Bankstand statt „nirgends“. Beide mit `check:readme-delta` Exit 0.
