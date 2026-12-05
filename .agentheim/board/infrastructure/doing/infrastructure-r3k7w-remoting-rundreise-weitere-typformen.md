---
id: infrastructure-r3k7w
title: "Remoting-Rundreise gegen den echten Server für Liste in der Anfrage, Map, Set, Result und int64 im Fable-5-Kompilat"
status: doing
type: chore
context: infrastructure
created: 2026-12-05
completed:
depends_on: []
blocks: []
tags: [fable, remoting, tests]
related_adrs: ["0108"]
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
