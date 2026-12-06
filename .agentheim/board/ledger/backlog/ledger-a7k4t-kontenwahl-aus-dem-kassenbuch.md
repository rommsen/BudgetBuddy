---
id: ledger-a7k4t
title: "Kontenwahl aus dem Kassenbuch: Übertragsziele, Neue Buchung und ING-Kontenauswahl lesen `ledger_accounts`, ohne YNAB-Aufruf, mit Schattenvergleich der Konten"
status: backlog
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
