---
id: budgeting-wbvzn
title: "Ein Übertrag über die Budget-Grenze wirkt im Budget: ins Konto außerhalb ist eine Ausgabe mit frei wählbarer Kategorie, zurück eine Einnahme nach „Zu verteilen“"
status: done
type: feature
context: budgeting
created: 2026-12-18
completed:
depends_on: [ledger-r1w23]
blocks: []
tags: [budget, uebertrag, budget-achse, backend]
related_adrs: [0117, 0016]
related_research: [depots-neben-budget-2026-12-18, consors-depot-und-kursquellen-2026-12-18]
prior_art: [ledger-d3p7v]
---

## Why
Ein Kauf vom Extra-Konto ins Direkt-Depot verlässt das Budget, ein Verkauf zurück kommt hinein (ADR 0117 Punkt 8, Roman 2026-12-18: Kategorie frei wählbar).

## What
Ein Übertrag von einem Konto im Budget auf eines außerhalb zählt als Ausgabe in der Kategorie der Buchung, frei wählbar wie bei einer Ausgabe. Ein Übertrag von außerhalb ins Budget ist eine Einnahme nach „Zu verteilen“. Ein Übertrag zwischen zwei Budget-Konten bleibt neutral.

## Acceptance criteria
- [ ] Reine Domänentests für die drei Fälle.
- [ ] Ohne Kategorie zählt der Übertrag ins Konto außerhalb als „ohne Kategorie“ und steht in „Zu tun“.
- [ ] „Zu verteilen“ und Aktivität je Monat sind gegen ein Beispiel geprüft.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0117 (Depots als Wertpapierkonten), Spike `ledger-d3p7v`. Keine echten Bestände, ISINs, Depotnummern oder Beträge in Code, Tests, Fixtures oder Doku (Repo öffentlich).

## Verifier note (iteration 1)

**REASONS:**
- Check 5 (README-Abgleich): Die ledger-README bekommt kein Delta und widerspricht nach der Integration der budgeting-README zur selben Abfrage. ledger-README Zeile 320 („Unkategorisiertes je Monat“) beschreibt `getUncategorizedByMonth` als Netto-Summe der Buchungen „ohne Kategorie und ohne Übertrag“ über `uncategorizedShare` und `loadUncategorizedCandidates`. Der Diff ändert alle drei: `budgetUncategorizedShare` zählt einen Abgang aus dem Budget ohne Kategorie und lässt Buchungen auf einem Konto außerhalb weg, `loadUncategorizedCandidates` lädt jetzt auch Überträge.
- ledger-README Zeile 28 (Konto / Budget-Achse) nennt nur das Weglassen von Buchungen außerhalb in `getMonthlyActivityByCategory`. Neu fehlt dort: Ein Zugang von außerhalb fehlt über `budgetCategoryEntries` in `getMonthlyActivityByCategory`, `getCategoryMonthlyActivity` und `getCategoryMonthEntries`, Buchungen außerhalb fehlen im Unkategorisierten.
- Check 4/5: Die neue Sprache in `Ledger.Domain`, `Ledger.QueryHandlers` und `Ledger.Persistence` (`BudgetBoundary`, `BoundaryCrossing` mit `WithinBudget`/`LeavesBudget`/`EntersBudget`, `boundaryCrossing`, `budgetUncategorizedShare`, `inflowFromOutsideShare`, `getInflowFromOutsideByMonth`, `loadTransfersBetween`, `loadBudgetBoundary`) steht nur im budgeting-Delta, nicht in der ledger-README.
- Nebenbei: „Gelesen in der Kette ab dem Anker und in den Bezugssummen eines Ankers“ ist unvollständig. Auch die Kategorie-Details (`getCategoryMonthEntries`, `getCategoryMonthlyActivity`) und der Report „Einnahmen und Ausgaben“ (`liveIncomeExpensePort`) lesen die geänderten Funktionen; dort zählt ein Abgang aus dem Budget als Ausgabe.
- Alles andere bestanden: `./verify.sh` PASS (dotnet 7759, node 465), Geldlogik korrekt nach ADR 0117 Punkt 8, ohne Konto außerhalb unverändert.

**SUGGESTED_FIX:** Ein README_DELTA für ledger ergänzen: „Unkategorisiertes je Monat“ (Zeile 320) auf `budgetUncategorizedShare` umstellen (Abgang ohne Kategorie zählt mit vollem Betrag, Buchungen außerhalb zählen nicht, Kandidaten-SQL samt Überträgen, wirksam erst mit ledger-zjh7n). Den Budget-Achse-Satz in „Konto“ (Zeile 28) um den Zugang von außerhalb in den drei Kategorie-Lesesichten und das Unkategorisierte erweitern, `BudgetBoundary`/`boundaryCrossing` und `getInflowFromOutsideByMonth` dort nennen. Die Liste „Gelesen in“ im budgeting-Delta vervollständigen. `npm run check:readme-delta` für beide BCs. Ändert sich nur der RESULT-Block, gilt das vorige VERIFY: PASS weiter.

**ITERATION_HINT:** likely-fixable

## Verifier note (iteration 2)

**REASONS:**
- Alle Gründe aus Iteration 1 sind behoben (ledger-README „Unkategorisiertes je Monat“, Budget-Achse unter „Konto“, Bullet **Budget-Grenze**, vollständige Liste der Leser). Beide Delta-Gates Exit 0, Ausnahme vom Gate belegt.
- Check 5: Der Satz „einen Zugang von außerhalb zählt der Report nicht als Einnahme“ widerspricht dem Code. Der Report nimmt die Einnahmen aus `port.PayeeShares inflowId` (`incomeExpenseReportWith`, angeschlossen als `Ledger.QueryHandlers.getPayeeSharesByMonth` in `liveIncomeExpensePort`). `getPayeeSharesByMonth` lädt über `loadCategoriesEntries` und filtert weder über `budgetCategoryEntries` noch über `boundaryCrossing`. Ein Übertrag von einem Konto außerhalb mit „Inflow: Ready to Assign“ zählt im Report also als Einnahme.
- Derselbe Grund: „zählt in keiner Kategorie, auch wenn er eine trägt“ gilt für die drei Aktivitäts-Lesesichten, nicht für die Zahlungsempfänger-Anteile einer Kategorie im Report.

**SUGGESTED_FIX:** Den Satz an den Code anpassen und eine Zeile in der Kann-Sammlung, oder `getPayeeSharesByMonth` über `budgetCategoryEntries` filtern (Codeänderung, volles Gate). Beide Delta-Gates neu laufen lassen.

**ITERATION_HINT:** likely-fixable

**Entscheidung des Conductors:** Codeänderung. Der Satz beschreibt das gewollte Verhalten: Ein Zugang von außerhalb ist eigenes Geld und keine Einnahme, Aktivität und Zahlungsempfänger-Anteile müssen übereinstimmen.

## Outcome

Ein Übertrag über die Budget-Grenze wirkt im Budget (ADR 0117 Punkt 8).

- Domäne (`src/Server/Ledger/Domain.fs`): `BudgetBoundary` (Konten außerhalb, YNAB-Konto-Id zum Konto im Kassenbuch, Konten der aufgelösten Gegenbuchungen), `BoundaryCrossing` (`WithinBudget`, `LeavesBudget`, `EntersBudget`), `boundaryCrossing`, `budgetUncategorizedShare`, `inflowFromOutsideShare`. Das Konto auf der anderen Seite kommt zuerst aus der aufgelösten Gegenbuchung, sonst aus YNABs Übertragskonto. So greift die Regel auch für ein BB-eigenes Konto außerhalb, das keine YNAB-Konto-Id hat.
- Lesewege (`src/Server/Ledger/QueryHandlers.fs`): `loadBudgetBoundary` lädt Gegenbuchungen nur, wenn es ein Konto außerhalb gibt, und dann nur für Überträge ohne gespiegeltes Übertragskonto. Ohne Konto außerhalb gibt es keine zusätzliche Abfrage. `budgetCategoryEntries` ersetzt `inBudgetEntries` in `getMonthlyActivityByCategory`, `getCategoryMonthlyActivity` und `getCategoryMonthEntries`: ein Zugang von außerhalb zählt dort nicht, auch nicht mit Kategorie. `getPayeeSharesByMonth` (seit Iteration 3) filtert ebenso über `budgetCategoryEntries`: einziger Aufrufer ist der Report „Einnahmen und Ausgaben“ (`liveIncomeExpensePort`, Einnahmen je Payee auf „Inflow: Ready to Assign“), dort ist der Filter richtig, weil ein Zugang von außerhalb eigenes Geld und keine Einnahme ist; die Anteile stimmen jetzt mit der Aktivität überein. Ohne Konto außerhalb bleibt das Ergebnis gleich; neu ist dabei nur das Laden der Konten (eine Abfrage), Gegenbuchungen werden nicht geladen. `getUncategorizedByMonth` und `getUncategorizedCountByMonth` rechnen mit der Grenze (`...Within`-Varianten, die bisherigen `...With` bleiben für Tests ohne Grenze). Neu ist `getInflowFromOutsideByMonth`.
- Persistenz (`src/Server/Ledger/Persistence.fs`): `loadUncategorizedCandidates` lädt jetzt jede Buchung ohne Kategorie, auch Überträge. Ob sie zählt, entscheidet `budgetUncategorizedShare`. Neu ist `loadTransfersBetween`.
- Budget (`src/Server/Budgeting/`): `LedgerInputPort.InflowFromOutsideByMonth`, `BbMonth.InflowFromOutside`. `inputsOfBbMonthFor` addiert den Wert auf die Zuflüsse, `anchorTotalsWith` addiert ihn auf `AnchorTotals.Inflow`. Angeschlossen in `Api.liveLedgerInputPort`; der Strukturwächter `findMissingApiWirings` prüft die Zeile jetzt mit, inklusive Gegenbeweis („Zu verteilen ohne Überträge von außerhalb“).
- Tests: `src/Tests/BudgetBoundaryTransferTests.fs`, 12 Fälle. Acht reine Fälle: Abgang mit Kategorie, Abgang ohne Kategorie (Summe und Zahl), Zugang auch mit Kategorie, neutral zwischen zwei Budget-Konten, die Gegenseite auf dem Konto außerhalb, Erkennung über die Gegenbuchung samt Gegenprobe, leere Grenze, Split-Zeilen. Ein Beispiel gegen In-Memory-SQLite (Jahr 2063) über `Api.liveLedgerInputPort` und `bbMonthsWith` bis `stepMonth`: Gehalt 1000, Essen -40, Kauf -200 mit Kategorie, Kauf -50 ohne Kategorie, Verkauf +80, Übertrag -30 zum Giro, Kursgewinn +15 auf dem Depot. Ergebnis: Aktivität Kauf -200 und Essen -40, ohne Kategorie -50 bei einer Buchung, Zufluss von außerhalb 80, Zu verteilen 1080, Kontrollsumme der Budget-Konten 790 ohne Lücke. Dazu ein Fall für `anchorTotalsWith` mit Stub-Port. Regressionstest aus Iteration 3 (Verifier-Fund Iteration 2): ein Verkauf von außerhalb mit „Inflow: Ready to Assign“ und eine kategorisierte Buchung auf dem Konto außerhalb zählen nicht in `getPayeeSharesByMonth`, die Anteile von Inflow und Kauf sind gleich der Aktivität. Vor dem Fix rot (geliefert wurden zusätzlich „Depot Wbvzn“ 9 und „Verkauf Wbvzn“ 80), nach dem Fix grün. Gegenprobe gemacht: mit zurückgedrehtem Zufluss in `inputsOfBbMonthFor` und `anchorTotalsWith` und dem alten SQL der Kandidaten werden das Beispiel und der Ankerfall rot. Bestehende Fixtures mit `LedgerInputPort` und `BbMonth` sind mechanisch ergänzt.
- „Zu tun“: eine eigene Zeile für Buchungen ohne Kategorie hat „Zu tun“ nicht. Ein Abgang ohne Kategorie landet dort auf demselben Weg wie jede andere Buchung ohne Kategorie: er zählt zur Offenen Überziehung (mit der Zahl der Buchungen ohne Kategorie im Knopf der Budget-Seite) und senkt im Folgemonat Zu verteilen, was in „Zu tun“ als „Zu verteilen ist im Minus“ erscheint.
- Entscheidungen, die die Task offen ließ: (1) Die Richtung kommt aus dem Vorzeichen: ein Betrag unter 0 auf dem Budget-Konto verlässt das Budget, sonst kommt er herein. (2) Ein Zugang von außerhalb zählt nach Zu verteilen, auch wenn er eine Kategorie trägt; sonst würde er doppelt zählen. (3) Ein Übertrag zwischen zwei Budget-Konten, der eine Kategorie trägt, zählt weiter in dieser Kategorie wie bisher. Heute spiegelt BB YNABs Tracking-Konten als „im Budget“, und deren kategorisierte Überträge sollen weiter wie in YNAB zählen. (4) Übertrags-Zeilen eines Splits bleiben neutral, dazu ein Follow-up. (5) Buchungen auf einem Konto außerhalb zählen nicht mehr ins Unkategorisierte, damit die Kontrollsumme der Budget-Konten aufgeht (passt zu ledger-k4v9p).
- Nicht geändert: der Chip „Ohne Kategorie“ im Kassenbuch (SQL „weder Kategorie noch Übertrag“) zeigt einen Abgang ins Konto außerhalb ohne Kategorie nicht. Kandidat für die Kann-Sammlung ledger, solange es kein Konto außerhalb gibt.
- Kein Konflikt mit ledger-k4v9p: `getAccountBalancesAtMonthEnds` ist unberührt. Fügt ledger-k4v9p in `StructureGuardTests` eine Zeile in der Regex von `liveLedgerInputPort` ein, ist das beim Merge ein Textkonflikt in derselben Zeile, den man durch Zusammenführen löst.
- Gate: Iteration 3 ändert Code, deshalb volles `./verify.sh` im Worktree ohne laufendes `dotnet watch`: `VERIFY: PASS` (dotnet 7760 grün, node 465 grün, Browser-Tests außer [fable] übersprungen, weil der Diff keine Client-Pfade berührt).
- README-Deltas, Iteration 3: zwei Deltas, weil das RESULT-Format nur einen Block `README_DELTA` kennt (der Parser lehnt einen fünften Block ab). Der Block `README_DELTA` hier gehört zum BC budgeting, identisch mit `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-wbvzn.delta-budgeting.iter-3.json` (Bullet **Übertrag über die Budget-Grenze**, jetzt mit allen Lesewegen samt Kategorie-Verlauf, Kategorie-Detail und Report „Einnahmen und Ausgaben“ mit `getPayeeSharesByMonth`, und mit „trägt der Abgang eine Kategorie, zählt er dort“; wie BB die Kategorie setzt, bleibt offen nach ADR 0118 und ledger-zjh7n). Das Delta für den BC ledger (Dokument `README.md` des Kontexts ledger) steht in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-wbvzn.delta-ledger.iter-3.json`, im selben Format wie ein `README_DELTA`: replace **Konto** (Budget-Achse: Zugang von außerhalb fehlt über `budgetCategoryEntries` in den vier Kategorie-Lesesichten samt `getPayeeSharesByMonth`, Buchungen außerhalb fehlen im Unkategorisierten), replace **Unkategorisiertes je Monat** (`budgetUncategorizedShare`, Kandidaten-SQL samt Überträgen, `loadBudgetBoundary`, alle Aufrufer) und append **Budget-Grenze** (`BudgetBoundary`, `BoundaryCrossing`, `boundaryCrossing`, `inflowFromOutsideShare`, `getInflowFromOutsideByMonth`, `loadTransfersBetween`, `loadBudgetBoundary`). Jeder dieser Sätze sagt, dass die Regel erst ab einem Konto außerhalb wirkt (ledger-zjh7n).
- Delta-Gate gegen main, von `/Users/romansachse/src/BudgetBuddy` aus: `node scripts/readme-delta-check.mjs --bc budgeting --delta .worktrees/.results/budgeting-wbvzn.delta-budgeting.iter-3.json` Exit 0, „Ganz nachlesen“ ohne Einträge. `node scripts/readme-delta-check.mjs --bc ledger --delta .worktrees/.results/budgeting-wbvzn.delta-ledger.iter-3.json` Exit 0, „Ganz nachlesen“ ohne Einträge. Prüfung 7 meldete in Iteration 2 im ersten Anlauf „YNAB-Referenz“ aus dem ersetzten Bullet **Unkategorisiertes je Monat** (noch in Zeile 321 und 749): nachgezogen, der neue Text nennt den Ketten-Rücktest im Dienst „YNAB-Referenz“ wieder, ohne `--keep`. Danach keine Treffer, auch in Iteration 3 nicht. Prüffrage je Satz: `getPayeeSharesByMonth` ruft heute nur `liveIncomeExpensePort` (Report), `getCategoryMonthlyActivity` der Verlauf einer Kategorie (`liveHistoryPort`), `getCategoryMonthEntries` das Kategorie-Detail, `getInflowFromOutsideByMonth` nur `Api.liveLedgerInputPort`.
