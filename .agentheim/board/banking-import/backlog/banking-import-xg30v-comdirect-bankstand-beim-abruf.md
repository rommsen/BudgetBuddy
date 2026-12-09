---
id: banking-import-xg30v
title: "Der Abruf holt bei Comdirect den Saldo des Girokontos mit und legt ihn als Bankstand des Kassenbuch-Kontos ab (Zustand, mit Zeitpunkt)"
status: backlog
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
