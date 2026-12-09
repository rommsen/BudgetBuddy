---
id: banking-import-xg30v
title: "Der Abruf holt bei Comdirect den Saldo des Girokontos mit und legt ihn als Bankstand des Kassenbuch-Kontos ab (Zustand, mit Zeitpunkt)"
status: done
type: feature
context: banking-import
created: 2026-12-09
completed:
depends_on: []
blocks: [banking-import-hgnck, ledger-bvw57]
tags: [etappe-4, abgleich, bankstand, comdirect, server]
related_adrs: ["0114", "0106", "0083", "0102"]
related_research: [comdirect-kreditkarten-transaktionen-2026-08-04]
prior_art: [banking-import-d0fey, banking-import-qtta4]
---

## Why
Etappe 4 Punkt 5 (ADR 0114). Ohne YNAB fehlt der Abgleich mit der Bank. Roman will keinen Abgleich-Schritt, nur den
Vergleich von Kontostand und Bankstand. Heute holt BB keinen Saldo.

## What
- Quellneutral im Abruf (`BankImport.fetchAndBook`, ADR 0102 Punkt 7): eine Quelle kann zu ihren Umsätzen einen Saldo
  liefern (Betrag, Währung). Nach dem Buchen übergibt der Abruf ihn per Befehl ans Kassenbuch, an das aufgelöste
  Kassenbuch-Konto (`ResolvedTarget`). Zeitpunkt ist die Uhr des Abrufs (Parameter, keine eigene Uhr).
- Kassenbuch: neuer Befehl, Vorschlag `recordBankBalance` (*BankstandBeobachten*), schreibt den Bankstand als Zustand
  (ADR 0083, kein Ereignis): je Kassenbuch-Konto eine Zeile mit Betrag, Währung und Zeitpunkt, neue Tabelle über
  `initializeDatabase` (`CREATE TABLE IF NOT EXISTS`). Ein neuer Stand ersetzt den alten.
- Comdirect: Saldo des Importkontos in derselben Sitzung, ohne zusätzliche TAN. Endpunkt laut REST-Doku
  `GET /api/banking/clients/user/v2/accounts/balances` (Feld `balance`, gebuchter Saldo, nicht `availableCashAmount`);
  der Worker prüft Pfad und Feld gegen die offizielle Doku oder Postman-Collection, bevor er baut.
- Scheitert der Saldoabruf, läuft der Abruf normal zu Ende: keine Fehlermeldung an Roman, eine Log-Zeile ohne Secrets,
  der alte Bankstand bleibt stehen. Scheitert der Abruf der Umsätze, wird kein Saldo abgelegt.
- Kein Client, kein Feld in `src/Shared/`. Gelesen wird der Bankstand erst mit ledger-bvw57.

## Acceptance criteria
- [ ] Ein Comdirect-Abruf mit Saldo legt Betrag, Währung und Zeitpunkt des Abrufs für das Kassenbuch-Konto des Imports ab;
      ein zweiter Abruf ersetzt den Stand (Handler-Test mit Ports, Uhr als Parameter).
- [ ] Scheitert der Saldoabruf (Fehler, 4xx, unbekanntes Konto in der Antwort), endet der Abruf wie ohne Saldo, Buchungen
      und Zähler unverändert, der alte Bankstand bleibt (Test).
- [ ] Scheitert der Umsatzabruf, wird kein Saldo abgelegt (Test).
- [ ] Der Decoder liest den gebuchten Saldo des Importkontos aus der Comdirect-Antwort und wählt das richtige Konto aus
      mehreren (Decoder-Test mit Fixture ohne echte Daten).
- [ ] Die Tabelle entsteht auf einer bestehenden Datenbank wiederholbar (bestehender Schema-Test oder neuer Fall).
- [ ] Kein echter Aufruf in normalen Tests; ein Integrationstest hinter `RUN_INTEGRATION_TESTS` ist erlaubt, nicht Pflicht.
- [ ] README-Delta (banking-import und ledger) sagt, dass der Bankstand bis ledger-bvw57 und ledger-j7ke3 nur abgelegt und
      nirgends gezeigt wird.

## Notes
- Prüfung der Konto-Zuordnung: Comdirect-`accountId` aus den Einstellungen (`configuredAccountId`) gegen
  `account.accountId` in der Saldo-Antwort.
- ING folgt mit banking-import-hgnck über denselben quellneutralen Weg.
- Kreditkarte: `allbalances` liefert eventuell ihren Saldo (Research). Nicht Teil dieser Task.

## Outcome

Der Comdirect-Abruf legt den Bankstand des Importkontos im Kassenbuch ab (ADR 0114 Punkt 1 und 2). `./verify.sh` im Worktree: VERIFY: PASS (dotnet 6802 grün, node 391 grün, Browser-Tests außer [fable] übersprungen, Diff ohne Client-Pfade).

**Comdirect-Endpunkt, geprüft an der offiziellen Doku**
- Quelle: das offizielle PDF „comdirect REST API Schnittstellenspezifikation“ (https://kunde.comdirect.de/cms/media/comdirect_REST_API_Dokumentation.pdf), Text lokal aus dem PDF gezogen, kein Live-Aufruf. Kapitel 4.1.1: `GET /banking/clients/{clientId}/v2/accounts/balances`, `clientId` als Literal `user` („Mittels der Angabe von "clientId" können Sie alle Ihre Konten abrufen“), Antwort `paging` plus `values: AccountBalance[]`. Kapitel 4.2.2 `AccountBalance`: `account`, `accountId`, `balance` „Aktueller Kontostand (Saldo)“, `availableCashAmount` „Aktueller Kontostand+Kreditlinie-Summe aller bereits disponierten, aber nicht gebuchten Geldbeträge: =maximaler Verfügungsrahmen“. Beträge als `AmountValue` (`value` als Text, `unit`), wie bei den Umsätzen.
- Pfad und Feld der Task stimmen damit. Die Konto-Id kommt aus `accountId` auf oberster Ebene (laut Doku immer da), ersatzweise aus `account.accountId` (das Objekt lässt sich per `without-attr=account` abschalten).

**Code**
- `src/Server/ComdirectClient.fs`: `ComdirectAccountBalance`, `accountBalancesDecoder` (ein unlesbarer Eintrag fällt weg, ein fremdes Konto verhindert den Saldo des Importkontos nicht), `balanceOfAccount` (rein), `getAccountBalancesWith` und `getAccountBalances` (live).
- `src/Server/ComdirectAuthSession.fs`: Port `FetchBalances` in `ConnectionPorts`, `fetchBalancesWith`. Bewusst ohne `withConnection`: kein Refresh, keine Wiederholung, eine 401/403 auf den Saldo trennt die Verbindung nicht. Sonst könnte ein abgelehnter Saldoabruf nach einem gelungenen Umsatzabruf über `ReloginRequired` die Verbindung kosten und den nächsten Abruf eine TAN.
- `src/Server/BankPort.fs`: `BankPort.FetchBalances`, `comdirectFetchBalance` (Saldo des Kontos aus `FetchRequest.AccountId` oder Log-Detail aus `bankErrorLogDetail`, bzw. `balanceAccountMissingDetail`).
- `src/Server/BankImport.fs`: `ImportSource.FetchBalance` (Option, quellneutral), `BankBalancePorts { Record; Log }` als `ImportPorts.BankBalance`, `comdirectSource` mit `Some (comdirectFetchBalance …)`. `fetchAndBook` fragt den Saldo direkt nach gelungenem Umsatzabruf (gleiche Momentaufnahme wie die Umsätze) und legt ihn nur nach `Some (Ok _)` aus dem Buchen ab. `bookFetched` hat Signatur und Verhalten behalten, intern `bookFetchedInto` mit dem Kassenbuch-Konto des Ziels. Ausnahmen in Saldoabruf und Ablegen landen nur mit Typnamen im Log.
- `src/Server/Ledger/Domain.fs`: `BankBalance { Amount: Money; ObservedAt }`. `src/Server/Ledger/Persistence.fs`: Tabelle `ledger_bank_balances` (Primärschlüssel `account_id`, `amount` als Dezimal-Text wie alle Kassenbuch-Beträge, `currency`, `observed_at`) in `createLedgerSchemaOn`, `saveBankBalance` (Upsert), `loadBankBalance` (nur Tests bis ledger-bvw57). `src/Server/Ledger/CommandHandlers.fs`: `recordBankBalance` (*BankstandBeobachten*).
- `src/Server/Api.fs`: `BankBalance = { Record = Ledger.CommandHandlers.recordBankBalance; Log = eprintfn "%s" }` in `liveImportPortsWithoutIng`.

**Entscheidung des Workers (nicht in der Task festgelegt)**
- Abgelegt wird nur nach gelungenem Buchen. Scheitert das Buchen (Regeln ungültig, YNAB nicht erreichbar, Ziel fehlt, Kassenbuch-Schreiben, Abbruch), bleibt der alte Stand. Sonst stünde ein frischer Bankstand neben einem Kassenbuch, dem die Umsätze dieses Abrufs fehlen, und ledger-bvw57 zeigte eine Differenz, die nur der Fehlschlag erzeugt hat. Test „bucht der Abruf nicht (YNAB nicht erreichbar), wird kein Saldo abgelegt“.

**Tests (Kriterien)**
- Kriterium 1: `BankImportTests` „ein Abruf mit Saldo legt Betrag, Währung und Zeitpunkt des Abrufs fürs Kassenbuch-Konto ab, ein zweiter ersetzt ihn“ (über `startSyncWith`, Uhr `ports.Clock`, fremdes Konto steht vorn).
- Kriterium 2: dieselbe Liste, je Fall Netzfehler, 404, 401 und unbekanntes Konto: Sitzung `Completed`, Zähler wie ohne Saldo, Buchung gepusht, alter Stand bleibt, ein Saldoabruf, Verbindung bleibt, eine Log-Zeile ohne Token, Secret, Passwort oder Konto-Id. Dazu „scheitert das Ablegen …“ (nur Typ der Ausnahme im Log). `BankConnectionTests`: Saldoabruf mit den Tokens der Verbindung, 401/403 ohne Refresh und ohne Verlust, ohne Verbindung kein Bankkontakt.
- Kriterium 3: „scheitert der Umsatzabruf, wird kein Saldo gefragt und keiner abgelegt“.
- Kriterium 4: `ComdirectHttpTests` „Comdirect-Client gegen Fake-Bank: Saldo“: Fixture in der Form der Doku mit drei Konten (Importkonto in der Mitte, `availableCashAmount` weicht ab, ein Eintrag ohne Saldo), Ersatz über `account.accountId`, Pfad `/api/banking/clients/user/v2/accounts/balances` gegen Fake-Handler, Fehlerstatus ohne Antwortrumpf.
- Kriterium 5: `LedgerTests` „das Schema legt ledger_bank_balances auf einer bestehenden Datenbank wiederholbar an“.
- Kriterium 6: kein echter Aufruf, alle Bankzugriffe über Fake-Ports oder Fake-Handler. `StructureGuardTests`: `livePorts` muss `FetchBalances = getAccountBalances` tragen (Gegenbeweis „Saldo ohne Bank“), `Api.fs` muss `BankBalance = { Record = Ledger.CommandHandlers.recordBankBalance;` tragen (Gegenbeweis „Abruf ohne Bankstand“).
- Gegenprobe von Hand: Ablegen in `fetchAndBook` entfernt (2 rot), `availableCashAmount` statt `balance` gelesen (3 rot), erstes Konto statt Konto-Id (5 rot), Saldoabruf über `withConnection` (3 rot). Danach alles zurückgesetzt.
- Angepasste Fixtures ohne neues Verhalten: `FetchRunTests` (Bank kennt das Importkonto nicht, `BankBalance` ohne Wirkung), `IngImportTests` (`Record` schlägt fehl, falls der ING-Abruf je einen Bankstand ablegte).

**README**
- banking-import: `README_DELTA` oben, `npm run check:readme-delta -- --bc banking-import` Exit 0, Prüfung 8 für ledger-bvw57 und ledger-j7ke3 erfüllt, nichts ganz nachzulesen.
- ledger: Delta als Datei (gleiche Form, Dokument `README.md` des BC ledger): `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-xg30v.delta-ledger.json` (neuer Bullet **Bankstand** unter `## Ubiquitous language`, *BankstandBeobachten* unter `## Key commands`). `npm run check:readme-delta -- --bc ledger` Exit 0, Prüfung 8 erfüllt, nichts ganz nachzulesen. Keine Handänderungen.

**Für die Kann-Sammlung banking-import (Hinweis, kein Ticket)**
- Der Saldoabruf schickt keine Paging-Parameter. Bei sehr vielen Konten käme das Importkonto vielleicht nicht in der ersten Seite und es gäbe still keinen Saldo (eine Log-Zeile). Bei Romans Kontenzahl kein Thema.
- Prüfliste: keine sichtbare Änderung, kein Punkt.
