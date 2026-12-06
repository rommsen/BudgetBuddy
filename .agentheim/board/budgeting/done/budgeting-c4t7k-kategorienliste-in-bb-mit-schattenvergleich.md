---
id: budgeting-c4t7k
title: "Kategorienliste in BB: Gruppen und Kategorien als eigener Zustand, gefüllt aus YNAB, mit Schattenvergleich je Spiegel-Lauf"
status: done
type: feature
context: budgeting
created: 2026-12-06
completed:
depends_on: []
blocks: [budgeting-h5n8x, ledger-b3q6w, budgeting-w6s2a]
tags: [etappe-4, ohne-ynab, stammdaten, kategorien, schattenvergleich, server]
related_adrs: ["0111", "0106", "0088", "0083", "0110"]
related_research: []
prior_art: [budgeting-nyx75, budgeting-sn2sn, banking-import-sw1zc]
---

## Why
Etappe 4 Punkt 2 (ADR 0106, ADR 0111). Ab dem 2. Februar 2027 gibt es YNAB nicht mehr. Heute liegen Kategorien und
Gruppen in drei Kopien, keine ist vollständig: `ledger_categories` (ohne Gruppen-Id und Zustand),
`ynab_category_catalog_placements` (ohne Namen), `ynab_month_snapshot_categories` (je Monat). BB braucht eine Liste, die
allein trägt. Solange YNAB läuft, lässt sich prüfen, dass ihr nichts fehlt.

## What
- Zwei Tabellen in budgeting, Zustand nach ADR 0083, wiederholbar angelegt. Gruppen: Id, Name, Position, „in YNAB
  ausgeblendet“, „in YNAB gelöscht“. Kategorien: Id, Gruppen-Id, Name, Art (`Normal`, `ReadyToAssign`, `Uncategorized`,
  `OtherInternal`), Position, „in YNAB ausgeblendet“, „in YNAB gelöscht“. Die Ids sind YNABs Ids (ADR 0111 Punkt 2).
  „Deaktiviert“ und BBs eigene Reihenfolge bleiben in `budget_category_layout` und `budget_category_group_layout`; die
  Liste dupliziert sie nicht.
- Einmalige Befüllung beim Start aus dem, was BB schon hält (`ynab_month_snapshot_categories` des jüngsten Monats,
  `ynab_category_catalog_placements`, `ledger_categories` für Kategorien, die im Snapshot fehlen).
- Je Lauf des Kategorie-Spiegels (dort, wo heute `ledger_categories` und die Placements nachgezogen werden): Upsert in
  die Liste. Neue Ids kommen dazu; Name, Gruppe, Position, ausgeblendet und gelöscht werden nachgezogen. Keine Zeile
  wird gelöscht.
- Die Art kommt aus YNABs `internal` und dem Namen: „Inflow: Ready to Assign“ ist `ReadyToAssign`, „Uncategorized“ ist
  `Uncategorized`, jede andere interne `OtherInternal`.
- Schattenvergleich im selben Lauf, vor dem Upsert: YNABs Liste gegen BBs Liste. Klassen: fehlt in BB, fehlt in YNAB,
  Name weicht ab, Gruppe weicht ab, ausgeblendet weicht ab, Reihenfolge weicht ab. Zeilen in einer Tabelle (Muster
  `import_duplicate_comparisons`, ADR 0110) und eine Zeile im Server-Log mit den Zahlen je Klasse. Keine Anzeige.
- Ein Lesezugriff für die späteren Leser (budgeting-h5n8x, ledger-b3q6w): Gruppen mit ihren Kategorien in der
  Reihenfolge der Liste, dazu die Art. Er hat in dieser Task keinen Aufrufer außer Tests und dem Schattenvergleich.

Nicht in dieser Task: Kein Leser stellt um (budgeting-h5n8x, ledger-b3q6w). Kein Schreibweg ändert sich
(budgeting-w6s2a). Die Budget-Seite und die Kette lesen weiter Snapshot und Placements (Punkt 1 Stufe 2).

## Acceptance criteria
- [ ] GIVEN eine leere Datenbank, WHEN die Tabellen zweimal angelegt werden, THEN gibt es keinen Fehler und keinen
      doppelten Eintrag (In-Memory-SQLite).
- [ ] GIVEN ein Snapshot mit drei Gruppen, einer ausgeblendeten und den drei internen Kategorien sowie eine Kategorie,
      die nur in `ledger_categories` steht, WHEN die einmalige Befüllung läuft, THEN stehen alle Kategorien mit
      Gruppen-Id und Position in der Liste, die nur im Kassenbuch bekannte am Ende ihrer Gruppe oder ohne Gruppe, und
      ein zweiter Lauf ändert nichts.
- [ ] GIVEN YNABs Liste mit „Inflow: Ready to Assign“, „Uncategorized“ und „Deferred Income SubCategory“, WHEN der
      Upsert läuft, THEN tragen sie `ReadyToAssign`, `Uncategorized` und `OtherInternal`, alle anderen `Normal`, und
      `ReadyToAssign` und `Uncategorized` gibt es je genau einmal (reine Funktion, Domain-Test).
- [ ] GIVEN eine Kategorie, die in YNAB umbenannt, in eine andere Gruppe verschoben und ausgeblendet wurde, WHEN der
      Spiegel läuft, THEN trägt die Liste den neuen Namen, die neue Gruppe und das Merkmal.
- [ ] GIVEN eine Kategorie, die YNAB nicht mehr liefert, WHEN der Spiegel läuft, THEN bleibt ihre Zeile in der Liste.
- [ ] GIVEN BBs Liste und eine YNAB-Liste mit je einem Fall je Klasse (fehlt in BB, fehlt in YNAB, Name, Gruppe,
      ausgeblendet, Reihenfolge), WHEN verglichen wird, THEN entsteht je Fall genau eine Zeile mit der richtigen
      Klasse, und für gleiche Einträge keine (reine Funktion, erwartete Zeilen als Literale).
- [ ] GIVEN ein Spiegel-Lauf mit Abweichungen, THEN nennt eine Log-Zeile die Zahl je Klasse, ohne Token und ohne Betrag.
- [ ] GIVEN der Schattenvergleich wirft, WHEN der Spiegel läuft, THEN läuft der Upsert trotzdem, das Ergebnis des
      Spiegel-Laufs ist dasselbe wie ohne Vergleich, und das Log nennt den Typnamen (Handler-Test mit Fake-Port).
- [ ] GIVEN YNAB ist nicht erreichbar, WHEN der Spiegel läuft, THEN bleibt die Liste unverändert und es entsteht keine
      Vergleichszeile.
- [ ] `ledger_categories`, Placements und Snapshot werden weiter gefüllt wie heute; kein bestehender Test ändert sein
      erwartetes Ergebnis.
- [ ] README budgeting nennt die Liste, ihre Felder, die Art und den Schattenvergleich, und sagt ausdrücklich, dass
      bis budgeting-h5n8x kein Leser sie nutzt.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Deploy-Ziel 22.12.2026, damit der Vergleich über den Jahreswechsel läuft.
- Echte Daten (Produktion, gelesen 2026-12-06, ohne Namen): 168 Kategorien in 12 Gruppen, 36 ausgeblendet, 3 intern,
  kein Name doppelt in einer Gruppe, `budget_category_layout` leer, eine deaktivierte Gruppe.
- Unkategorisierte Buchungen tragen im Kassenbuch keine Kategorie-Id, nie die Id von „Uncategorized“.
- Bestandsaufnahme mit Fundstellen: `Ledger/Persistence.fs` (`ledger_categories`, `upsertCategories`),
  `Ledger/CommandHandlers.fs` (`refreshCategories`), `Budgeting/Persistence.fs` (Snapshot, Placements, Layout).
- Gemeinsame Dateien mit ledger-a7k4t (Kontenwahl aus dem Kassenbuch): beide hängen am Spiegel-Lauf in
  `Ledger/CommandHandlers.fs`. Nicht in derselben Welle bauen, oder der Conductor prüft die Überschneidung vorher.

## Verifier note (iteration 1)

**REASONS:**
- Check 1, Kriterium „GIVEN ein Spiegel-Lauf mit Abweichungen, THEN nennt eine Log-Zeile die Zahl je Klasse, ohne Token und ohne Betrag“: Kein Test deckt die Log-Zeile im Spiegel-Lauf. Der einzige Test ist der reine Test „die Log-Zeile nennt die Zahl je Klasse und sonst nichts“ (`src/Tests/CategoryListTests.fs:190`), er prüft das Format von `comparisonLogLine`. Nichts prüft, dass `mirrorWith` die Zeile schreibt. `port.Log (comparisonLogLine rows)` in `src/Server/Budgeting/CategoryList.fs:599` lässt sich löschen, und alle Tests bleiben grün. `quiet.Logs` im Handler-Test „wirft der Schattenvergleich, läuft der Upsert trotzdem …“ wird nie geprüft (nur `quiet.Calls`), der Live-Test „eine in YNAB umbenannte …“ sieht das Log nicht an. Das verletzt die Gegenprobe der Test-Doktrin Punkt 6. Vorbild: `BankImportTests.fs:1878` prüft genau eine Log-Zeile im Lauf (Muster ADR 0110).
- Alle anderen Prüfungen bis dahin waren sauber: `./verify.sh` im Worktree `VERIFY: PASS` (dotnet 6538, node 465), README-Delta-Gate Exit 0, Fixtures in `LedgerMirrorTests.fs` nur in der Form angepasst, Vergleich vor dem Upsert, bei YNAB-Fehler kein Zugriff auf den Port, Live-Anschluss verdrahtet, Log ohne Namen, Token, Beträge.

**SUGGESTED_FIX:** Im Handler-Test (oder in einem neuen Spiegel-Lauf-Fall mit Abweichungen) die Logs der nicht werfenden `PortProbe` exakt prüfen, etwa `quiet.Logs = [ "Kategorienliste im Schatten: fehlt in BB 2, fehlt in YNAB 0, Name 0, Gruppe 0, ausgeblendet 0, Reihenfolge 0" ]` für den Lauf mit einer Gruppe und einer Kategorie gegen eine leere Liste. Dann wird der Test rot, wenn der Aufruf `port.Log` in `mirrorWith` gelöscht wird. `./verify.sh` neu laufen lassen. Das README-Delta kann bleiben.

**ITERATION_HINT:** likely-fixable

## Outcome

BB hat eine eigene Kategorienliste (ADR 0111 Punkt 1 bis 4). Beim Start wird sie einmal gefüllt, jeder Spiegel-Lauf zieht sie per Upsert nach, und davor vergleicht BB sie im Schatten mit YNABs Liste. Bis budgeting-h5n8x und ledger-b3q6w liest sie außer dem Schattenvergleich niemand.

- `src/Server/Budgeting/CategoryList.fs` (neu, steht im Projekt vor `Ledger/CommandHandlers.fs`, weil der Spiegel-Lauf es aufruft): Typen `CategoryKind`, `ListedGroup`, `ListedCategory`, `CategoryList`, Vergleichsklassen. Reine Funktionen `assignKinds`, `listOfYnab`, `seedList`, `compareLists` und `comparisonLogLine`. Persistenz `createSchemaOn` (Tabellen `budget_category_list_groups`, `budget_category_list_categories`, `category_list_comparisons`, alle `CREATE TABLE IF NOT EXISTS`), `upsertOn` (eine Transaktion, `ON CONFLICT DO UPDATE`, nie `DELETE`), `loadOn` (der Lesezugriff), `recordComparisonsOn` und `seedOn` (nur bei leerer Liste; fehlt eine Quelltabelle, gilt sie als leer). Dazu der Port `MirrorPort` mit `inertPort` und `livePort` sowie `mirrorWith`: Vergleich in `try/with` (Log nur mit Typnamen), danach der Upsert.
- `src/Server/YnabClient.fs`: `YnabListedGroup`, `YnabListedCategoryEntry`, `MirroredCategories`, `categoryListDecoder` und `getMirroredCategoriesWith`/`getMirroredCategories`. Ein Aufruf von `GET /categories` liefert die flache Liste wie `interpretCategoriesResponse` (für `ledger_categories` unverändert) und die Gruppen mit allen Kategorien. „Intern“ heißt: YNABs Merkmal `internal` oder die Gruppe „Internal Master Category“.
- `src/Server/Ledger/CommandHandlers.fs` (örtlich begrenzt, wegen ledger-a7k4t): `MirrorFetchers.FetchCategories` liefert jetzt `MirroredCategories`, neues Feld `CategoryList: MirrorPort` (in `emptyMirrorFetchers` der `inertPort`). `refreshCategories now fetchers` schreibt `ledger_categories` wie bisher und ruft danach `CategoryList.mirrorWith`. Neu ist `liveMirrorFetchers token budgetId`, das `mirrorYnabBudget` jetzt nutzt.
- `src/Server/Budgeting/Persistence.fs`: `initializeBudgetingSchema` legt die Liste an und füllt sie (`createSchemaOn`, `seedOn`), nachdem YNAB-Stand und Platzierung angelegt sind.
- Live-Anschlüsse: `liveMirrorFetchers` → `CategoryList.livePort` (Test „die Live-Abrufe des Spiegels schließen den Live-Port der Kategorienliste an“, Referenzgleichheit). `livePort` selbst (Load, Record, Upsert auf der Standard-Verbindung) ist im Handler-Test „eine in YNAB umbenannte, verschobene und ausgeblendete Kategorie …“ über `runMirror` auf der geteilten In-Memory-DB belegt. `mirrorYnabBudget` ruft `liveMirrorFetchers` in einer Zeile auf. Diese Zeile ist nicht durch einen Test belegt, weil der Weg Token und Budget aus den Einstellungen liest und YNAB live aufruft. `getMirroredCategories` ist ein Einzeiler über `getMirroredCategoriesWith`.
- Tests: `src/Tests/CategoryListTests.fs` mit 15 Fällen: Art und Zeilen rein (3), Vergleich und Log-Zeile rein mit Literalen (4), Decoder (2), Anlage und Befüllung auf eigener In-Memory-DB (2), Spiegel-Lauf (4, davon 2 mit Fake-Port `PortProbe`, Gruppe `TestGroups.InMemoryDb`). In `src/Tests/LedgerMirrorTests.fs` liefern die zwei bestehenden Fake-Abrufe jetzt `{ Categories = categories; Groups = [] }`. Die erwarteten Ergebnisse dort sind unverändert.
- Gate: `./verify.sh` endete mit `VERIFY: PASS (dotnet 6538 grün, node 465 grün)`, ohne Abbruch und ohne Flake.
- Nachbesserung nach Verifier-FAIL in Iteration 1: Ein Test belegte nicht, dass `mirrorWith` die Log-Zeile schreibt. Jetzt prüft der Spiegel-Lauf-Test „wirft der Schattenvergleich, läuft der Upsert trotzdem …“ auch die Logs der nicht werfenden `PortProbe` exakt als Literal („Kategorienliste im Schatten: fehlt in BB 2, fehlt in YNAB 0, Name 0, Gruppe 0, ausgeblendet 0, Reihenfolge 0“). Gegenprobe: `port.Log (comparisonLogLine rows)` durch `ignore (comparisonLogLine rows)` ersetzt, der Test wurde rot (14 von 15 grün). Danach habe ich die Zeile wiederhergestellt; `src/Server` ist unverändert gegenüber dem wip-Commit. Der Wurf-Fall prüfte die Log-Zeile mit dem Typnamen schon vorher exakt als Literal. Das erneute Gate: `VERIFY: PASS (dotnet 6538 grün, node 465 grün)`.
- README-Delta mit `npm run check:readme-delta -- --bc budgeting` geprüft: Exit 0, „Ganz nachlesen“ ohne Einträge.

Vom Worker entschieden, wo die Task nichts festlegte (für die Prüfliste, Punkt (b)/(c)):
1. Die Reihenfolge wird je Behälter verglichen: eine Zeile für die Folge der Gruppen, je Gruppe eine Zeile für die Folge ihrer Kategorien. Dabei zählen nur Einträge, die auf beiden Seiten in derselben Gruppe stehen. Grund: Ein Vergleich je Position hätte bei jeder neuen Kategorie alle folgenden als verschoben gemeldet.
2. Gruppen werden mitverglichen (fehlt in BB, fehlt in YNAB, Name, ausgeblendet). Die Klasse „Gruppe weicht ab“ gibt es nur für Kategorien.
3. Die Art wird nicht verglichen, „in YNAB gelöscht“ auch nicht, weil die Task diese Klassen nicht nennt.
4. Die Log-Zeile kommt in jedem Lauf, auch wenn alle Zahlen 0 sind. So sieht man im Log, dass der Vergleich lief.
5. Beim Befüllen gelten „ausgeblendet“ und „gelöscht“ einer Gruppe als `false`, denn der Monat kennt sie nicht. Der erste Spiegel-Lauf trägt sie nach und meldet sie dabei als „ausgeblendet weicht ab“. Eine Gruppe ohne Namen im jüngsten Monat (eine Gruppe, die dort keine Kategorie hat) fehlt nach der Befüllung, und der erste Lauf meldet sie als „fehlt in BB“.
6. Als intern gilt eine Kategorie auch, wenn sie in YNABs Gruppe „Internal Master Category“ steht. Grund: Es ist nicht geprüft, ob `GET /categories` das Merkmal `internal` mitliefert. Ohne diese Regel bekämen die internen Kategorien beim ersten Upsert die Art `Normal`.

Follow-ups (für die Kann-Sammlung budgeting):
- YNAB liefert gelöschte Kategorien im vollen Abruf vermutlich gar nicht mit, nur in Delta-Abfragen. Dann setzt der Upsert „in YNAB gelöscht“ praktisch nie, und eine gelöschte Kategorie erscheint in jedem Lauf als „fehlt in YNAB“. Bei der Durchsicht im Januar klären, ob der Upsert solche Zeilen als gelöscht markieren soll.
- `category_list_comparisons` bekommt in jedem Spiegel-Lauf neue Zeilen für alles, was nur BB kennt. Für die Durchsicht gibt es keine Leseabfrage; der Conductor liest die Tabelle direkt per sqlite, wie bei `import_duplicate_comparisons`.
- Der Name „Uncategorized“ steht als Literal in `CategoryList.fs` und noch einmal in `Budgeting/Domain.fs` (`UncategorizedCategoryName`), weil `Budgeting/Domain.fs` erst später übersetzt wird.
