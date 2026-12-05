---
id: infrastructure-r3k7w
title: "Remoting-Rundreise gegen den echten Server für Liste in der Anfrage, Map, Set, Result und int64 im Fable-5-Kompilat"
status: done
type: chore
context: infrastructure
created: 2026-12-05
completed:
depends_on: []
blocks: []
tags: [fable, remoting, tests]
related_adrs: ["0108", "0109"]
related_research: []
prior_art: [infrastructure-v8f6m, infrastructure-vp308]
---

## Why
Mit infrastructure-v8f6m läuft der Client auf Fable 5.21 und fable-library-js 2.9.0. Fable.SimpleJson 3.24.0 hielt
dort Liste und Option für Unions, ein Patch im Bau (`scripts/simplejson-list-fix.mjs`, ADR 0108) behebt das.
`scripts/remoting-roundtrip.test.mjs` belegt gegen den echten Server nur Record, Option, `decimal` und `DateTime` in
der Anfrage und Listen in der Antwort. Der Verifier nennt als nicht belegt: Liste in der Anfrage, `Map`, `Set`,
`Result` und `int64`. Ein Fehler dort verfälscht Daten oder lässt Befehle scheitern (Splits, Sammelzuweisung
`assignMany`, Kategorie-Zuordnungen). Die übrigen Browser-Tests laufen gegen Fixtures, nicht gegen den Server.

## What
`scripts/remoting-roundtrip.test.mjs` um die Typformen erweitern, die die Verträge in `src/Shared/Api.fs` wirklich
über die Leitung schicken. Jede Form bekommt mindestens einen Aufruf aus dem echten Kompilat gegen den echten Server
mit leerem temporären `DATA_DIR`. Der Test bleibt ein Wächter für die Serialisierung, er prüft kein Fachverhalten.

Vorarbeit des Conductors (2026-12-05, `grep` über `src/Shared/Api.fs`, 107 Funktionen), zu prüfen und zu ergänzen:
- **Liste in der Anfrage:** `reorderRules: RuleId list`, `saveIngImportAccounts: IngImportAccountChoice list`,
  `setEntrySplits: Guid -> TransactionSplit list`, `restoreReviewMarkBatch: ReviewMarkRestoreItem list`, dazu
  Records mit Listenfeld (`CategoryOrderSave.CategoryIds`).
- **Tupel in der Anfrage:** `testRule: string * PatternType * TargetField * string`, `ruleCategoryFor: string * string`.
- **Mehrere Argumente (curried):** `setEntryCategory: Guid -> YnabCategoryId option`, `setReviewMark: Guid -> ReviewMarkTarget`.
- **Option ganz außen:** Anfrage `saveLenaFlagColor: string option`, Antwort `getLedgerEntry: … LedgerEntryView option`,
  `getCurrentSession`.
- **`Result` in der Antwort:** `Ok` und `Error`, auch `Result<unit, string>` und `SettingsResult`/`RulesResult`.
- **Unions:** Fälle ohne Feld (`PatternType`), mit Feld (`ReviewMarkTarget`), Einzelfall-Unions als Id
  (`RuleId`, `YnabCategoryId`, `YnabBudgetId`).
- **`Map` und `Set`:** `CategoryLayout` (`Set<Guid>`, `Map<Guid, Guid list>`) in `src/Shared/Budgeting.fs`; ob es
  über die Leitung geht, klärt die Bestandsaufnahme.
- **Zahlen und Zeit:** `int` (`getSyncHistory: int`, `Rule.Priority`), `decimal`, `DateTime`, `Guid`, `bool`,
  `unit` als Anfrage und Antwort. `int64` steht in `src/Shared` nur in Rechenfunktionen (`toMilliunits`); ob es in
  einem Vertrag vorkommt, klärt die Bestandsaufnahme.

Ohne YNAB und ohne Bank erreichbar ist die Regel-API (`createRule`, `getAllRules`, `reorderRules`, `testRule`,
`deleteRule`, `restoreRule`): sie deckt Liste in der Anfrage, Tupel, `Result`, Unions und `int` und schreibt in die
lokale Datenbank. Für Splits (`setEntrySplits`) gilt: Der Server muss die Liste richtig lesen. Geprüft wird, was der
Server daraus im Kassenbuch festhält; dass der Push zu YNAB ohne Token scheitert, ist erwartet und kein Fehler des
Tests.

## Acceptance criteria
- [ ] Bestandsaufnahme im Outcome: Tabelle der Typformen aus `src/Shared/Api.fs` samt der Records und Unions, die
      sie tragen, getrennt nach Anfrage und Antwort, je Form mit einer Beispielfunktion und dem Vermerk „geprüft
      durch <Testname>“ oder „nicht benutzt“. Grundlage ist der Code, nicht die Liste oben.
- [ ] Jede benutzte Form hat mindestens einen Aufruf aus dem echten Kompilat gegen den echten Server, dessen Wert
      nachgeprüft wird: bei Anfragen am Zustand des Servers (Datenbank oder eine zweite Abfrage), bei Antworten im
      Client (DOM oder Wert im Browser-Kontext). Eine bloße Antwort mit Status 200 reicht nicht.
- [ ] Liste in der Anfrage ist zweimal belegt: einmal über die Regel-API (`reorderRules` mit mindestens drei Regeln,
      geprüft wird die Reihenfolge in der Datenbank) und einmal über einen Befehl des Kassenbuchs mit
      Record-Liste (`setEntrySplits` mit zwei Zeilen, geprüft werden Kategorien und Beträge der Zeilen, die der
      Server festhält). Beträge im Test mit Nachkommastellen, die als `float` nicht exakt sind (etwa 0,10 und 0,20).
- [ ] Tupel in der Anfrage (`testRule` oder `ruleCategoryFor`) und ein Aufruf mit zwei Argumenten
      (`setEntryCategory` mit `Some` und mit `None`) sind belegt, je mit geprüftem Ergebnis.
- [ ] `Result`: je ein Aufruf mit `Ok` und einer mit `Error`, der Fehlertext kommt im Client an.
- [ ] `Map` und `Set`: belegt, falls sie über die Leitung gehen, mit mindestens zwei Einträgen und einem leeren
      Wert. Gehen sie nicht über die Leitung, steht das mit der Fundstelle im Outcome.
- [ ] Gegenprobe im Outcome: Bau ohne `simpleJsonListFix()` in `vite.config.js`, die Fälle mit Liste und Option
      sind rot. Welche Fälle rot wurden, steht im Outcome. Danach ist `vite.config.js` unverändert.
- [ ] Der Test ruft die API so auf, wie der Client es tut: über die Oberfläche oder über den Remoting-Proxy aus dem
      Bündel. Ein von Hand geschriebenes `fetch` mit eigenem JSON zählt nicht, weil es die Serialisierung des
      Clients umgeht. Welcher Weg gewählt ist, steht im Kommentar der Testdatei.
- [ ] Kein Aufruf an YNAB, Comdirect oder die ING, keine echte Datenbank, keine echten Daten im Test (das Repo ist
      öffentlich). Der Server läuft wie im bestehenden Test mit eigenem leeren `DATA_DIR`.
- [ ] Findet der Test einen echten Fehler im Kompilat (eine Form geht falsch über die Leitung), wird er in dieser
      Task behoben, mit dem roten Fall als Regressionstest. Verlangt die Behebung eine Entscheidung (anderes Paket,
      weiterer Patch im Bau), kommt die Task mit dem Befund zurück ins Backlog.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`. Die neuen Fälle tragen die Kennung `[fable]`. Laufzeit des Gates und Zahl
      der `[fable]`-Tests vorher und nachher im Outcome (vorher dotnet 6132, node 447).

## Notes
- Empfehlung des Conductors: vor dem ersten Deploy nach infrastructure-v8f6m bauen. Roman hat die Task am 2026-12-05 zur Verfeinerung aufgerufen; ob der Deploy darauf wartet, entscheidet er.
- Bis dahin stützt sich die Aussage „alle `/api`-Aufrufe gehen“ auf die Docker-Probe im Outcome von
  infrastructure-v8f6m mit leerer Datenbank und auf den Verifier, der den Patch im rekursiven Klassifizierer
  `createTypeInfo` gefunden hat.
- Hintergrund: ADR 0108. In fable-library-js 2.9.0 haben nur `option_type` und `list_type` neu Union-Fälle bekommen
  (Verifier, `Reflection.js`), `Map` und `Set` sind weiter `class_type`.
- Fable.Remoting-Falle aus CLAUDE.md: ein Tupel ist ein Parameter (`.claude/rules/fable-pitfalls.md`).
- Der Wächter soll schnell bleiben: ein Server- und ein Browser-Start für alle Fälle, wie im bestehenden Test.

## Verifier note (iteration 1)

**REASONS:**
- Prüfung 6c (mechanisieren oder streichen, ADR 0059) schlägt an, weil der Block `adrs` nicht leer ist und die Task eine Regel für spätere Tasks aufstellt. ADR 0109 (provisorisch), Consequences: „Eine neue Typform in einem Vertrag braucht einen Aufruf in `RemotingProbe.fs` und einen Fall im Wächter.“ Das README_DELTA wiederholt es: „Eine neue Typform in einem Vertrag bekommt dort einen Aufruf.“ Nichts erzwingt das. Kein Lint und kein Test bemerkt eine Typform eines Vertrags ohne Aufruf in der Sonde. Vergleich: Test-Doktrin Punkt 10, dort erzwingt `RemotingPipelineTests` dieselbe Art Regel. Weder die Task noch der OUTCOME-Block tragen einen Vermerk „nur Prosa, nicht erzwungen“.
- Alle anderen Prüfungen bestanden (1, 2, 3, 4, 5, 6, 6b, 7; 8 entfällt). Gate vom Verifier selbst: `VERIFY: PASS (dotnet 6132, node 454)`. Kriterien einzeln belegt. Grenzfall, angenommen: eine Liste in einem Anfrage-Record ist nur als leere Liste belegt (`LedgerEntryPageQuery.CategoryIds = []`). `RemotingProbe.fs` ist ohne Schalter inert, ruft kein Secret-Endpoint und enthält keine echten Daten.

**SUGGESTED_FIX:** Eines von beiden. Entweder eine mechanische Prüfung, dass jede Typform eines Vertrags in `src/Shared/Api.fs` einen Aufruf in der Sonde hat, oder ein ausdrücklicher Vermerk „nur Prosa, nicht erzwungen (ADR 0059)“ für die Regel „neue Typform braucht Aufruf in RemotingProbe.fs und Fall im Wächter“ im OUTCOME-Block, mit Grund. Ändert sich nur der RESULT-Block, gilt nach CLAUDE.md das `VERIFY: PASS` dieser Iteration weiter.

**ITERATION_HINT:** likely-fixable

## Outcome

`scripts/remoting-roundtrip.test.mjs` hat drei neue `[fable]`-Fälle. Sie laufen im selben Server- und Browser-Start
wie der bestehende Fall und rufen den Remoting-Proxy aus dem Bündel über `src/Client/RemotingProbe.fs` auf. Der
Zugang ist nur aktiv, wenn vor dem Start `window.__bbRemotingProbe === true` gesetzt ist (Begründung in ADR 0109,
provisorische Nummer). Der Kommentar am Kopf der Testdatei beschreibt den gewählten Weg. Ein Fehler im Kompilat kam
nicht zutage, eine Behebung war nicht nötig.

Abweichung von der Vorarbeit in der Task: `createRule` ist ohne YNAB nicht erreichbar (`lookupCategoryName` fragt YNAB
nach der Kategorie). Regeln legt der Test deshalb über `restoreRule` an; diese Anfrage trägt den ganzen `Rule`-Record.
`setEntrySplits` hält die Zeilen nur fest, wenn die Kontoart-Prüfung entfällt. Die Testbuchungen liegen deshalb auf
der BB-eigenen Barkasse, mit einer `ynab`-Verknüpfung (`ynabAccountOf` ergibt `None`, YNAB wird nicht gefragt). Den
Push lehnt `splitWriteTools`/`categoryPush` ohne Token vor jedem Netzaufruf ab. Das ist erwartet.

Seed: alle Ids sind erfunden. Zwei verknüpfte Augustbuchungen (-5,00 und -0,30), zwei Kategorien in
`ledger_categories` mit verschiedenen Gruppen, `serverKnowledge` des Spiegel-Laufs als `"9007199254740993"` (2^53+1).

Testnamen (Kurzform):
- T0 = „[fable] Ein Remoting-Aufruf mit Record, Option, decimal und DateTime geht gegen den echten Server hin und zurück“ (Bestand, über die Kassenbuch-Seite)
- T1 = „[fable] Record mit Option, Unions, int, bool und DateTime, Liste und Tupel in Anfragen der Regel-API kommen beim echten Server richtig an“
- T2 = „[fable] Record-Liste mit Beträgen und Aufrufe mit zwei Argumenten kommen beim echten Server richtig an, die Map der Gruppen kommt zurück“
- T3 = „[fable] Result mit Error, Option ganz außen in der Anfrage und int64 kommen zwischen echtem Server und Client richtig an“

### Bestandsaufnahme

Grundlage ist ein Reflection-Lauf über die sieben Vertrags-Records in `src/Shared/Api.fs` (alle Felder, rekursiv
durch Records, Unions und generische Argumente). Das Skript lag im Scratchpad und ist nicht im Repo.

Anfrage:

| Form | Beispiel (Träger) | Beleg |
|---|---|---|
| `unit` als Argument | `getAllRules`, `getLastMirrorRun` | geprüft durch T1 (Antwort = DB-Reihenfolge), T3 |
| Record | `restoreRule` (`RuleRestore`, `Rule`), `getLedgerEntriesPage` (`LedgerEntryPageQuery`) | geprüft durch T1 (Zeilen in `rules`), T0 |
| Option im Record | `Rule.PayeeOverride` Some und None, `LedgerEntryPageQuery.AmountMin` | geprüft durch T1 (`payee_override`), T0 |
| Option ganz außen | `saveLenaFlagColor: string option`, `setEntryCategory … YnabCategoryId option` | geprüft durch T3 (Some/None in `settings`), T2 (Some/None in `ledger_entries.category_id`) |
| Liste | `reorderRules: RuleId list` (3 Einträge) | geprüft durch T1 (Reihenfolge in `rules`) |
| Liste von Records | `setEntrySplits … TransactionSplit list` (2 Zeilen, -0,10 und -0,20) | geprüft durch T2 (`ledger_entries.splits`: Kategorien, Beträge als Text `-0.10`/`-0.20`, Memo) |
| Liste im Record | `LedgerEntryPageQuery.CategoryIds`, `CategoryOrderSave.CategoryIds` | Form durch T2/T1 belegt; diese Felder selbst nicht aufgerufen |
| Tupel als ein Parameter | `testRule: string * PatternType * TargetField * string`, `ruleCategoryFor: string * string` | geprüft durch T1 (Ergebnis hängt von PatternType und Payee ab) |
| Mehrere Argumente (curried) | `setEntryCategory`, `setEntrySplits` | geprüft durch T2 |
| Union ohne Feld | `PatternType`, `TargetField` (in `Rule`, im Tupel) | geprüft durch T1 (`pattern_type`, `target_field`; Exact statt Regex ändert das Ergebnis) |
| Union mit Feld | `SplitTarget.ToCategory (id, name)` | geprüft durch T2 |
| Einzelfall-Union | `RuleId`, `YnabCategoryId` | geprüft durch T1, T2 |
| `string`, `int`, `bool`, `DateTime`, `Guid`, `decimal` | `Rule.Name`, `RuleRestore.Position`, `Rule.Enabled`, `Rule.CreatedAt`, Buchungs-Id, Split-Betrag | geprüft durch T1 (DB, `created_at` gleich dem gesendeten UTC-Zeitpunkt), T2, T0 |
| `int64` | kein Vertrag | nicht benutzt |
| `Map`, `Set`, Array | kein Vertrag | nicht benutzt |

Antwort:

| Form | Beispiel (Träger) | Beleg |
|---|---|---|
| `Result` mit `Ok` | `reorderRules` (`Result<unit, RulesError>`), `setEntryCategory`, `restoreRule` | geprüft durch T1, T2 |
| `Result` mit `Error` als string | `setEntryCategory` mit unbekannter Id: „Buchung nicht gefunden“ | geprüft durch T3 |
| `Result` mit `Error` als Union | `testRule` „(“ → `InvalidPattern ("(", Grund)`, `saveLenaFlagColor "Türkis"` → `SettingsError.DatabaseError ("validation", "Unbekannte Flag-Farbe: Türkis")` | geprüft durch T3 |
| `unit` im Ergebnis | `Ok ()` von `reorderRules`, `saveLenaFlagColor` | geprüft durch T1, T3 |
| Option ganz außen | `getLedgerEntry` (Some und None), `ruleCategoryFor` (Some und None), `getLastMirrorRun` | geprüft durch T2, T1, T3 |
| Option im Record | `Rule.PayeeOverride`, `TransactionSplit.Memo`, `LedgerEntryView.Memo` | geprüft durch T1, T2, T0 |
| Liste | `getAllRules`, `restoreRule` (`Rule list`), `LedgerEntryView.Splits` | geprüft durch T1, T2 |
| `Map` | `LedgerEntryView.SplitCategoryGroupNames` (2 Einträge und leer) | geprüft durch T2 |
| `int64` | `MirrorRunSummary.ServerKnowledge` in `getLastMirrorRun` (2^53+1) | geprüft durch T3 (BigInt `9007199254740993` im Browser) |
| Union ohne Feld | `PatternType`, `CategoryChange.CategoryChanged` | geprüft durch T1, T2 |
| Union mit Feld | `MirrorRunOutcome.MirrorRunSucceeded`, `SplitTarget.ToCategory`, `RulesError.InvalidPattern` | geprüft durch T3, T2 |
| Einzelfall-Union | `RuleId`, `YnabCategoryId` | geprüft durch T1 |
| `decimal`, `DateTime`, `int`, `bool`, `string`, `Guid` | `Money.Amount` (`-0.1`, `-5`), `Rule.Enabled`, `MirrorRunSummary.NewEntries` | geprüft durch T2, T1, T3, T0 |
| `Set`, Array, Tupel | kein Vertrag | nicht benutzt |

`Set` und `Map` in `CategoryLayout` (`src/Shared/Budgeting.fs:1843`) gehen nicht über die Leitung. Den Typ nutzen nur
der Server (`src/Server/Budgeting/Categories.fs`, `Budgeting.Persistence.loadCategoryLayout`) und reine Funktionen in
Shared, kein Vertragsfeld. `int64` steht in Verträgen nur in `MirrorRunSummary.ServerKnowledge`
(`src/Shared/Domain.fs:998`), erreichbar über `mirrorYnabBudget` und `getLastMirrorRun`.

### Gegenprobe

`simpleJsonListFix()` in `vite.config.js` auskommentiert, `npm run build`, Wächter gegen dieses Bündel: alle vier Fälle
rot (T0 ohne Kassenbuch-Zeilen, T1/T2/T3 jeweils beim ersten Aufruf, Fehler `sw` bzw. `u` aus dem minifizierten
SimpleJson). Ein Einzellauf gegen dasselbe Bündel zeigt die Ursachen: Liste in der Anfrage (`reorderRules`,
`setEntrySplits`), Option in der Anfrage (`setEntryCategory` Some und None, `saveLenaFlagColor "purple"`, `restoreRule`
mit Option im Record) und jede Antwort mit Liste oder Option (`getAllRules`, `ruleCategoryFor`, `getLastMirrorRun`,
`getLedgerEntry`) scheitern. `saveLenaFlagColor None` geht als `"None"` an den Server, der lehnt mit „Unbekannte
Flag-Farbe: None“ ab (T3 erwartet `Ok ()` und wäre rot). Grün blieb nur `testRule` (Tupel ohne Option und Liste).
Danach `vite.config.js` aus der Sicherung zurück, `git diff --quiet vite.config.js` mit Exit 0, Bündel neu gebaut.

### Gate

`./verify.sh`: `VERIFY: PASS (dotnet 6132 grün, node 454 grün, …)`, Laufzeit 7:35 min. Vorher laut Protokoll dotnet 6132,
node 451 (in der Task steht 447; auf main waren es zuletzt 451). `[fable]`-Tests vorher 9, nachher 12 (Zeile
„Browser-Tests je Kennung“). Der erste Gate-Lauf scheiterte an `RetryTests` „im Client steht kein Aufruf der
Lena-Flag-Farbe ohne den Helfer“: `RemotingProbe.fs` rief `getLenaFlagSettings` ohne `Retry.reading`. Der Aufruf ist
entfernt, die Lena-Farbe prüft T3 nur noch in der Datenbank. Einen Lauf habe ich vor dem Ende selbst abgebrochen
(Kommentar in `App.fs` geändert), kein Port- oder Lastproblem. Parallel lief das Gate von ledger-k7e3s; `test:scripts`
wartete darauf, ohne Folgen.

Dateien: `scripts/remoting-roundtrip.test.mjs`, `src/Client/RemotingProbe.fs` (neu), `src/Client/App.fs`
(`RemotingProbe.install ()`), `src/Client/Client.fsproj`.

### Nicht erzwungen (ADR 0059)

Regel: Eine neue Typform in einem Vertrag (`src/Shared/Api.fs`) braucht einen Aufruf in `src/Client/RemotingProbe.fs`
und einen Fall in `scripts/remoting-roundtrip.test.mjs`. Sie ist nur Prosa (ADR 0109, README-Bullet „Remoting-Rundreise“)
und wird von keinem Test und keinem Lint geprüft. Grund: welche Typformen die Verträge tragen, ergibt erst ein
Reflection-Lauf rekursiv über alle Vertragsfelder (für diese Task im Scratchpad), und welche Form ein Fall abdeckt,
steht nur in den Aufrufen und Prüfungen des Wächters. Eine billige mechanische Prüfung, die beides abgleicht, gibt es
nicht. Der Wächter bemerkt nur Formen, für die er einen Fall hat. Anders als bei Test-Doktrin Punkt 10
(`RemotingPipelineTests` je Interface) bleibt eine neue Form ohne Fall also unbemerkt.

Grenzfall (vom Verifier angenommen): eine Liste in einem Anfrage-Record ist nur als leere Liste belegt
(`LedgerEntryPageQuery.CategoryIds = []` in T0). Gefüllte Listen sind als Argument belegt (`reorderRules`,
`setEntrySplits` in T1 und T2), eine gefüllte Liste als Record-Feld einer Anfrage nicht.

Kann-Sammlung infrastructure: keine neuen Zeilen.
