---
id: infrastructure-gc8t7
title: Rule für partielle Zugriffe, auf die review-backend und review-frontend verweisen, damit Worker sie vermeiden und Reviews sie melden
status: done
type: chore
context: infrastructure
created: 2026-12-19
completed:
depends_on: []
blocks: []
tags: []
related_adrs: []
related_research: []
prior_art: [infrastructure-hmg3f, infrastructure-wjwqv]
---

## Why
Die Bestandsaufnahme vom 2026-12-19 (Ergebnis: infrastructure-hmg3f für den Server, infrastructure-wjwqv für den
Client) hat partielle Zugriffe gefunden, die durch alle bisherigen Review-Läufe gegangen sind. Die Kriterien in
`.claude/agents/review-backend.md` und `.claude/agents/review-frontend.md` nennen das Thema nicht: review-backend hat
unter „Fehler“ nur „kein ignoriertes `Result` oder `Option`“, review-frontend gar nichts dazu. Auch keine Rule unter
`.claude/rules/` sagt es, also schreiben Worker solche Zugriffe weiter.

## What
**Neue Rule** `.claude/rules/partielle-zugriffe.md` (Entscheidung Roman, 2026-12-19: Rule plus Verweis, eine Quelle),
Frontmatter `paths` mit `src/Server/**`, `src/Client/**`, `src/Shared/**` (Tests ausgenommen). Inhalt:

- Gemeint sind `Option.get`, `.Value` auf einer Option, `List.head`/`List.last`/`List.max`/`List.min`/`List.reduce`
  (und die `Seq`-/`Array`-Gegenstücke), `List.find`/`List.pick`, `Map.find`, `List.exactlyOne`, `List.item`.
- Verboten ist ein solcher Zugriff, wenn der Guard nicht unmittelbar am Zugriff steht: `if x.IsSome then x.Value`,
  `when x.IsSome -> x.Value`, ein Guard in einer anderen Funktion, eine Validierung, nach der derselbe Wert noch einmal
  gesucht wird, oder eine Zusage („nie leer“), die nur ein `failwith` an anderer Stelle hält. Stattdessen `match`,
  `Option.map`/`Option.defaultValue`, `head :: _` oder ein `Result`, das in einem Durchgang entsteht.
- Erlaubt: direkt nach `List.groupBy` (jede Gruppe ist nicht leer), nach einem `| [] ->`-Zweig desselben Ausdrucks,
  hinter einem Guard im selben Ausdruck (`if List.isEmpty xs then … else List.head xs`), `Nullable.Value` nach
  `HasValue`, `.Value` auf `ref`, `Lazy` und Regex-`Group`.
- Unberührt: `failwith`/`invalidOp` bei unbekannten DB-Strings, unlesbaren Ereignissen und verletzten Invarianten
  (`.claude/rules/query-safety.md`).
- Je ein kurzes Vorher/Nachher-Beispiel aus BB (Validation.fs als Server-Beispiel, Button.fs als Client-Beispiel).
- Ein `grep`-Aufruf, der die Kandidaten im Diff listet (etwa
  `git diff <basis> -- src/Server src/Client src/Shared | grep -nE '^\+.*(Option\.get|\.Value\b|List\.(head|last|find|item|reduce|max|min|exactlyOne)|Map\.find)'`),
  als Hilfe zum Sichten, ausdrücklich kein Urteil.

**Agents**: `review-backend.md` und `review-frontend.md` nehmen die Rule in „Zuerst lesen“ auf und bekommen im Abschnitt
„Was du beurteilst“ den Punkt „Partielle Zugriffe: nach `.claude/rules/partielle-zugriffe.md`, Kandidaten per grep aus
der Rule sichten, je Fund den Ersatz nennen“. Die Abgrenzung steht nur in der Rule, nicht in den Agents.

Prose-only, unenforced (ADR 0059): Ein mechanischer Wächter ist ausdrücklich nicht Ziel, weil die Abgrenzung (Guard am
Zugriff oder nicht) Urteil braucht und ein grep-Wächter bei jedem `List.head` nach `groupBy` anschlagen würde.

## Acceptance criteria
- [ ] `.claude/rules/partielle-zugriffe.md` existiert mit `paths` auf `src/Server/**`, `src/Client/**`,
      `src/Shared/**` und den Abschnitten Verboten, Erlaubt, Unberührt, Beispiele und grep-Hilfe wie oben.
- [ ] `review-backend.md` und `review-frontend.md` verweisen in „Zuerst lesen“ und unter „Was du beurteilst“ auf die
      Rule und wiederholen die Abgrenzung nicht.
- [ ] Gegenprobe Treffer: review-backend auf den Stand von `src/Server/Validation.fs`,
      `src/Server/Ledger/CommandHandlers.fs` und `src/Server/Budgeting/CommandHandlers.fs` vor infrastructure-hmg3f
      angesetzt (als Diff gegen eine leere Fassung der Funktionen oder per Auftrag „prüfe diese Stellen“), meldet die
      drei Stellen aus infrastructure-hmg3f; review-frontend entsprechend die fünf Stellen aus infrastructure-wjwqv. Das
      Protokoll der Gegenprobe (Auftrag, gemeldete Stellen) steht im OUTCOME.
- [ ] Gegenprobe Ruhe: dieselben Läufe melden die strukturell sicheren Stellen nicht, mindestens `monthlyActivity` in
      `src/Server/Ledger/QueryHandlers.fs`, `src/Server/OrderIdMatcher.fs` und `findNextSelectable` in
      `src/Client/DesignSystem/Input.fs`.
- [ ] `scripts/claude-harness-check.mjs` (jedes Glob in `paths:` trifft eine Datei) läuft für die neue Rule grün;
      CLAUDE.md nennt die Rule nicht eigens, Rules werden über `paths` geladen.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Die Gegenprobe ist am einfachsten, solange infrastructure-hmg3f und infrastructure-wjwqv noch nicht integriert sind;
sonst gegen den Commit vor ihrer Integration (`git show <commit>:<pfad>`). Keine Abhängigkeit in `depends_on`, weil
beide Reihenfolgen gehen.

## Outcome

Neue Rule `.claude/rules/partielle-zugriffe.md` mit `paths` auf `src/Server/**`, `src/Client/**`, `src/Shared/**` (Tests liegen unter `src/Tests` und sind damit ausgenommen). Abschnitte: Liste der gemeinten Zugriffe (ergänzt um `List.maxBy`/`List.minBy`, weil `src/Server/OrderIdMatcher.fs` so einen Fall hat), Verboten, Erlaubt (zusätzlich `.Value` auf Record-Feldern namens `Value`, weil der grep `props.Value` trifft), Unberührt (Verweis auf `.claude/rules/query-safety.md`), Beispiele (Server: `validateIngImportAccounts` in `src/Server/Validation.fs`, Client: `src/Client/DesignSystem/Button.fs`), grep-Hilfe für Diff und Bestand, ausdrücklich kein Urteil.

`.claude/agents/review-backend.md` und `.claude/agents/review-frontend.md`: Rule in „Zuerst lesen“, neuer Punkt „Partielle Zugriffe: nach `.claude/rules/partielle-zugriffe.md`, Kandidaten per grep aus der Rule sichten, je Fund den Ersatz nennen“ (Backend Punkt 8, Frontend Punkt 7, Lesbarkeit rückt je eins nach). Die Abgrenzung steht nur in der Rule. CLAUDE.md unverändert.

`node scripts/claude-harness-check.mjs`: „Harness-Prüfung: sauber“. `./verify.sh`: `VERIFY: PASS (dotnet 7823 grün, node 465 grün, Browser-Tests außer [fable] übersprungen, …)`.

### Gegenprobe (Worktree vor infrastructure-hmg3f und infrastructure-wjwqv)

Beide Agents ohne `name` gestartet, mit dem Auftrag, zuerst ihre Definition und die Rules aus dem Worktree zu lesen und nur den Punkt „Partielle Zugriffe“ zu beurteilen, mit dem grep-Muster der Rule (Variante ohne Diff). Der Auftrag nannte Funktionen, ohne zu sagen, welche Stellen Funde sein sollen.

review-backend, Auftrag „prüfe diese Stellen“: `validateIngImportAccounts` (Validation.fs), `changeSplits` (Ledger/CommandHandlers.fs), `applyIn` und `recordAndSend` (Budgeting/CommandHandlers.fs), `monthlyActivity` und `getCategoryMonthlyActivity` (Ledger/QueryHandlers.fs), ganze `src/Server/OrderIdMatcher.fs`.
- Gemeldet (Treffer, alle 3 Stellen aus infrastructure-hmg3f): `src/Server/Validation.fs:145` (`List.find`), `:149` (`(ynabGuid choice).Value`), `:150` (`choice.StartDate.Value`); `src/Server/Ledger/CommandHandlers.fs:4924` (`Option.get updated`, Ersatz `None -> CategoryNotSent`); `src/Server/Budgeting/CommandHandlers.fs:1061` und `:1162` (`(List.head movements).ApplicationId`).
- Nicht gemeldet (Ruhe): `monthlyActivity` QueryHandlers.fs:1126 (nach `groupBy`), `List.min`/`List.max firstDays` :1137/:1138 (nach `| [] ->`), OrderIdMatcher.fs:35 (`List.maxBy` nach `groupBy`), `stopped.Value` Budgeting/CommandHandlers.fs:1118/:1124 (`ref`).

review-frontend, Auftrag „prüfe diese Stellen“: `payeeLabel` und `DetailBottomSheet` (Ledger/View.fs), Button.fs Zeilen 180 bis 215, Zweig `ReviewEntryRefreshed` (Ledger/State.fs), `categoryChangeHint` (Ledger/Types.fs), `findNextSelectable` (DesignSystem/Input.fs).
- Gemeldet (Treffer, alle 5 Stellen aus infrastructure-wjwqv): View.fs:2427, :2439, :2442, :2444 (`rule.Value`, `payeeEdit.Value`, `memoEdit.Value` hinter `when … IsSome`); Button.fs:199 bis :201; View.fs:387 (`entry.Payee.Value`, Guard in `payeeMissing`); State.fs:5542/:5543 (`fresh.Value`, Guard in `reviewSkipsEntry`); Types.fs:3938 (`List.find` nach `shiftAvailable`).
- Nicht gemeldet (Ruhe): Input.fs:1746 und :1751 (`List.head`/`List.last selectableIndices` hinter `if selectableIndices.IsEmpty then -1 else`), dazu Input.fs:1731 (Indexzugriff mit Grenzprüfung im selben Ausdruck).

Kann-Sammlung infrastructure: keine Zeile.
