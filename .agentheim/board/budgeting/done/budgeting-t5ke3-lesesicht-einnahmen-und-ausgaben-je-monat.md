---
id: budgeting-t5ke3
title: Lesesicht „Einnahmen und Ausgaben“ liefert je Monat eines Zeitraums die Einnahmen nach Payee und die Aktivität je Kategorie nach Gruppe, mit Durchschnitt über die vollen Monate
status: done
type: feature
context: budgeting
created: 2026-12-10
completed:
depends_on: []
blocks: [budgeting-jjy6p]
tags: [report, aktivitaet, etappe-4]
related_adrs: ["0101", "0107"]
related_research: [reports-apps-im-vergleich-2026-12-10, reports-muster-handy-nutzerstimmen-2026-12-10]
prior_art: []
---

## Why
Der Report „Einnahmen und Ausgaben“ (budgeting-jjy6p, Etappe 4 Punkt 6) braucht seine Zahlen aus BBs eigener
Historie, ohne YNAB. Erst die Lesesicht, dann die Seite, wie beim Bankvergleich (ledger-bvw57, dann ledger-j7ke3).

## What
Eine neue Abfrage `getIncomeExpenseReport` (Remoting, Lesen über `QueryHandlers.fs`) mit Eingabe erster und letzter
Monat (Monatserste, aufsteigend, höchstens 120 Monate) und dem heutigen Berliner Tag als Parameter. Sie liefert:

- **Monate:** jeder Monat des Zeitraums, je Monat das Kennzeichen „läuft“ für den Monat des Berliner Kalendertags.
- **Einnahmen:** je Payee eine Zeile mit dem Betrag je Monat: Buchungen und Split-Anteile auf der Kategorie
  „Inflow: Ready to Assign“ (`internal`, `Budgeting.Domain.InflowCategoryName`), ohne Überträge, ohne gelöschte.
  Buchungen ohne Payee in einer Zeile „ohne Payee“. Sortiert nach Summe im Zeitraum, größte zuerst.
- **Ausgaben:** je Kategoriegruppe die Kategorien mit ihrer Aktivität je Monat, als Ausgabe positiv (Aktivität mit
  umgekehrtem Vorzeichen; eine Kategorie mit mehr Erstattung als Ausgabe steht im Minus). Quelle ist dieselbe Aktivität
  wie auf der Budget-Seite (`Ledger.QueryHandlers.getMonthlyActivityByCategory`: Split-Anteil, ohne Überträge, ohne
  gelöschte). Gruppen in YNABs Reihenfolge, Kategorien in BBs Reihenfolge wie auf der Budget-Seite. Ausgeblendete und
  in BB deaktivierte Kategorien stehen in ihrer Gruppe, wenn sie im Zeitraum Aktivität haben. Kategorien ohne jede
  Aktivität im Zeitraum fehlen. `internal`-Kategorien fehlen, Unkategorisiertes steht als eigene Zeile „Ohne
  Kategorie“ am Ende der Ausgaben, wenn es im Zeitraum Beträge hat (`getUncategorizedByMonth`).
- **Summen:** je Monat Summe Einnahmen, Summe je Gruppe, Summe Ausgaben und Netto (Einnahmen minus Ausgaben).
- **Durchschnitt** je Zeile über die vollen Monate des Zeitraums (alle außer dem laufenden), Monate ohne Buchung zählen
  mit 0, dazu die Zahl der vollen Monate. Ohne vollen Monat gibt es keinen Durchschnitt (`None`).
- **Summe** je Zeile über alle Monate des Zeitraums, der laufende eingeschlossen.
- **Ausreißer** je Kategorie und vollem Monat: Betrag mindestens das 1,5-Fache des Durchschnitts der Kategorie und
  mindestens 50 € darüber, nur bei Durchschnitt über 0. Der laufende Monat ist nie ein Ausreißer.

Beträge als `Money`. Die Rechenregeln (Durchschnitt, Ausreißer, Summen, Netto) liegen rein in `Domain.fs` und werden
dort getestet. Entschieden von Roman am 2026-12-10 (siehe budgeting-jjy6p).

## Acceptance criteria
- [ ] `getIncomeExpenseReport` liefert für einen Zeitraum Monate mit Kennzeichen „läuft“, Einnahmen je Payee, Ausgaben je
      Kategorie nach Gruppe, Summen je Monat, Durchschnitt und Summe je Zeile, Netto und Ausreißer wie oben.
- [ ] Einnahmen zählen nur Buchungen und Split-Anteile auf „Inflow: Ready to Assign“, ohne Überträge und gelöschte;
      eine Buchung ohne Payee landet in „ohne Payee“.
- [ ] Die Aktivität je Kategorie gleicht `getMonthlyActivityByCategory` für denselben Monat (Test gegen dieselben
      Buchungen), mit umgekehrtem Vorzeichen.
- [ ] Durchschnitt über die vollen Monate, Nullmonate zählen mit; der laufende Monat zählt nicht mit; ohne vollen
      Monat kein Durchschnitt. Grenzfälle getestet: Zeitraum nur aus dem laufenden Monat, Zeitraum ganz in der
      Vergangenheit, Monat ohne Buchung.
- [ ] Ausreißer genau an der Grenze: 1,5-fach und 50 € darüber ist Ausreißer, 1 Cent weniger nicht; Durchschnitt 0
      ergibt keinen Ausreißer; der laufende Monat nie.
- [ ] Kategorien ohne Aktivität im Zeitraum fehlen; ausgeblendete und deaktivierte mit Aktivität stehen in ihrer
      Gruppe; Unkategorisiertes als „Ohne Kategorie“, wenn vorhanden.
- [ ] „Laufender Monat“ ist der Monat des Berliner Kalendertags, die Uhr kommt als Parameter.
- [ ] Validierung an der API-Grenze (`Validation.fs`): erster Monat nach letztem, mehr als 120 Monate oder kein
      Monatserster werden konkret abgelehnt. Zeile in `RemotingEndpointNegativeTests.fs`, Aufruf in
      `RemotingPipelineTests.fs`.
- [ ] Kein YNAB-Aufruf.

## Notes
- Bausteine: `Ledger.QueryHandlers.getMonthlyActivityByCategory`, `getUncategorizedByMonth`, Kategorien und Gruppen wie
  die Budget-Seite sie ordnet, `Budgeting.Domain.InflowCategoryName`.
- Neues Pflichtfeld in `src/Shared`: Fixtures in `scripts/*.test.mjs` im selben Schritt mitziehen, falls betroffen.
- Ohne Aufrufer in der Produktion bis budgeting-jjy6p; das README_DELTA sagt das ausdrücklich.

## Outcome

Neue Lesesicht **Report „Einnahmen und Ausgaben“** (`BudgetApi.getIncomeExpenseReport`), ohne Aufrufer in der Produktion bis budgeting-jjy6p. `./verify.sh` im Worktree: VERIFY: PASS (dotnet 6856 grün, 18 übersprungen wie üblich in den Listen „(requires .env)“, node 456 grün). Keine sichtbare UI-Änderung, kein Punkt für die Prüfliste.

**Code**
- `src/Shared/Budgeting.fs`: `IncomeExpenseQuery`, `ReportMonth` (`IsRunning`), `ReportFigures` (`ByMonth`, `Total`, `Average`), `IncomeRow` (`Payee: string option`, `None` = „ohne Payee“), `ExpenseRow` (`CategoryId: Guid option`, `None` = „Ohne Kategorie“, `Outliers` als Monatserste), `ExpenseGroup`, `IncomeExpenseReport` (`Months`, `FullMonths`, `Income`, `IncomeSum`, `Expenses`, `Uncategorized`, `ExpenseSum`, `Net`). Nur neue Typen, kein neues Pflichtfeld in bestehenden Records.
- `src/Shared/Api.fs`, `src/Server/Api.fs`: Endpoint `getIncomeExpenseReport: IncomeExpenseQuery -> Async<Result<IncomeExpenseReport, string>>` in `BudgetApi`; `Api.incomeExpenseReportWith` prüft an der Grenze und liest dann, `today` ist der Berliner Tag aus `budgetApiWith` (Uhr als Parameter). Kein YNAB-Port, keine Settings. Die Playwright-Fixtures routen nur einzelne Endpoints, keine bildet `BudgetApi` vollständig nach, daher keine Fixture-Änderung.
- `src/Server/Validation.fs`: `validateIncomeExpenseQuery` (kein Monatserster je Monat, erster nach letztem, mehr als 120 Monate; alle Fehler zugleich).
- `src/Server/Budgeting/Domain.fs` (rein): `MaxReportMonths`, `reportMonths`, `reportFigures` (Durchschnitt über volle Monate, Nullmonate zählen, auf Cent gerundet, ohne vollen Monat `None`), `isOutlier`, `outlierMonths`, `IncomeExpenseInputs`, `incomeExpenseReport` (Payee-Zeilen, Vorzeichenumkehr, leere Kategorien und Gruppen fallen weg, Summen, Netto).
- `src/Server/Ledger/QueryHandlers.fs`: `payeeShares` (rein, gleicher Anteil wie `monthlyActivity` über `categoryShare`) und `getPayeeSharesByMonth` (eine Abfrage über `loadCategoriesEntries`).
- `src/Server/Budgeting/QueryHandlers.fs`: `IncomeExpensePort`, `reportGroupsOf` (Gruppen und Kategorien aus BBs Kategorienliste in BBs Reihenfolge), `incomeExpenseReportWith`, `liveIncomeExpensePort`.

**Tests** (`src/Tests/IncomeExpenseReportTests.fs`, neu; 19 Fälle, dazu eine Zeile Negativtabelle und ein Pipeline-Fall)
- Kriterium 1 und 4: Domain-Tests zu Monaten mit „läuft“, Durchschnitt (laufender Monat zählt nicht, Nullmonat zählt, Zeitraum nur laufender Monat, ganz vergangen, Rundung), Summen, Netto.
- Kriterium 2: SQLite-Test mit Inflow-Buchung, Inflow-Split-Anteil, Split mit Übertrags-Zeile, Übertrag ohne Kategorie, gelöschter Inflow-Buchung, Buchung ohne Payee; Domain-Test leerer Payee gleich „ohne Payee“.
- Kriterium 3: SQLite-Test vergleicht jede Zeile mit `getMonthlyActivityByCategory` derselben Buchungen (mit Split und Erstattung), negiert.
- Kriterium 5: `isOutlier` genau an der Grenze (Durchschnitt 100, 40, 200 je mit 1 Cent darunter), Durchschnitt 0 und negativ, laufender Monat nie (`outlierMonths`).
- Kriterium 6: SQLite-Test mit ausgeblendeter, in BB deaktivierter und Kategorie ohne Buchung, `OtherInternal`, BBs Reihenfolge (Tanken vor Lebensmittel), „Ohne Kategorie“.
- Kriterium 7: `berlinToday` um 23:30 UTC am 31. März ergibt April als laufenden Monat.
- Kriterium 8: `validationTests` (vier Fälle), Zeile `BudgetApi.getIncomeExpenseReport` in `RemotingEndpointNegativeTests.fs`, Fall „getIncomeExpenseReport antwortet über Api.webApp mit fachlicher Meldung“ in `RemotingPipelineTests.fs`.
- Kriterium 9: die Negativzeile läuft über `budgetApiWith` mit einem Port, der bei jedem Aufruf wirft; `IncomeExpensePort` hat keinen YNAB-Zugang.
- Gegenprobe von Hand (Mutanten in `Domain.fs`, je danach zurückgesetzt): `>=` zu `>` beim 1,5-Fachen, laufender Monat im Durchschnitt, Vorzeichenumkehr entfernt, Payee ohne Trim/Leer-Prüfung: alle vier rot. Liste gilt nur für diese Mutanten.

**Entscheidungen** (die Task ließ es offen)
- Quelle der Gruppen und Kategorien ist BBs Kategorienliste (ADR 0111) mit BBs Reihenfolge aus `budget_category_layout` (`flatCategoryOrder`), wie Picker und Rahmen der Budget-Seite. Gruppen in der Folge der Liste (YNABs Folge). Ist die Reihenfolge nicht lesbar, gilt YNABs Folge (Log-Zeile).
- „Inflow: Ready to Assign“ ist die Kategorie der Art `ReadyToAssign` in der Liste (`internal` mit `InflowCategoryName`, `CategoryList.assignKinds`). Fehlt sie, kommt die Meldung `InflowCategoryMissingText` statt leerer Einnahmen.
- „Ohne Überträge“ bei den Einnahmen heißt wie bei `monthlyActivity`: Übertrags-Split-Zeilen zählen nicht; Überträge ohne Kategorie fallen von selbst heraus. So stimmen die Einnahmen mit den Zuflüssen überein, die die Kette (ADR 0107) über `getMonthlyActivityByCategory` auf der Inflow-Kategorie zählt.
- Payee je Buchung (auch für Split-Anteile), getrimmt; leer zählt als „ohne Payee“. Gleiche Summe: nach Payee-Name, „ohne Payee“ zuletzt.
- Kategorien ohne bekannte Gruppe in der Liste stehen mit Beträgen in einer Gruppe „Ohne Gruppe“ nach den übrigen, damit kein Geld verschwindet.
- Durchschnitt auf Cent gerundet (Hälften weg von 0); Ausreißer vergleicht gegen diesen gerundeten Durchschnitt, damit die Grenze zu den gezeigten Zahlen passt.
- Ausreißer auch für die Zeile „Ohne Kategorie“ nach derselben Regel; Einnahmen- und Summenzeilen haben keine.

**README**: Delta oben, `npm run check:readme-delta -- --bc budgeting --delta <datei> --unwired budgeting-jjy6p` Exit 0, Prüfung 8 für budgeting-jjy6p erfüllt, „Ganz nachlesen: keine Einträge“. Keine Handänderungen.

**Kann-Sammlung budgeting** (kein Ticket)
- Eine Kategorie mit Buchungen im Kassenbuch, die in BBs Kategorienliste gar nicht steht, fehlt im Report (die Liste wird beim Start aus `ledger_categories` befüllt, der Fall sollte nicht auftreten).
