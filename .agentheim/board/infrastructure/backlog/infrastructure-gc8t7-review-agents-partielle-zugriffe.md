---
id: infrastructure-gc8t7
title: review-backend und review-frontend melden partielle Zugriffe, deren Guard nicht am Zugriff steht
status: backlog
type: chore
context: infrastructure
created: 2026-12-19
completed:
depends_on: []
blocks: []
tags: [captured]
related_adrs: []
related_research: []
prior_art: [infrastructure-hmg3f, infrastructure-wjwqv]
---

## Why
Die Bestandsaufnahme vom 2026-12-19 (Ergebnis: infrastructure-hmg3f für den Server, infrastructure-wjwqv für den
Client) hat partielle Zugriffe gefunden, die durch alle bisherigen Review-Läufe gegangen sind. Die Kriterien in
`.claude/agents/review-backend.md` und `.claude/agents/review-frontend.md` nennen das Thema nicht: review-backend hat
unter „Fehler“ nur „kein ignoriertes `Result` oder `Option`“, review-frontend gar nichts dazu.

## What
Beide Agents bekommen ein eigenes Kriterium „Partielle Zugriffe“ im Abschnitt „Was du beurteilst“:

- Gemeint sind `Option.get`, `.Value` auf einer Option, `List.head`/`List.last`/`List.max`/`List.min`/`List.reduce`
  (und `Seq`/`Array`), `List.find`/`List.pick`, `Map.find`, `List.exactlyOne`, `List.item` im geänderten Code
  außerhalb von `src/Tests/`.
- Ein Befund ist ein solcher Zugriff, wenn der Guard nicht unmittelbar am Zugriff steht: `if x.IsSome then x.Value`,
  `when x.IsSome -> x.Value`, ein Guard in einer anderen Funktion, eine Validierung, nach der derselbe Wert noch einmal
  gesucht wird, oder eine Zusage („nie leer“), die nur ein `failwith` an anderer Stelle hält. Vorschlag ist jeweils das
  Pattern (`match`, `Option.map`, `head :: _`, `Result` in einem Durchgang).
- Kein Befund: Zugriff direkt nach `List.groupBy`, nach einem `| [] ->`-Zweig, hinter einem Guard in derselben Zeile
  oder demselben Ausdruck, `Nullable.Value` nach `HasValue`.
- Kein Befund (nur review-backend): `failwith`/`invalidOp` bei unbekannten DB-Strings, unlesbaren Ereignissen und
  verletzten Invarianten (`.claude/rules/query-safety.md`).
- Als Hilfe ein `grep`-Aufruf im Agent-Text, der die Kandidaten im Diff listet (beide Agents haben Bash).

Ob zusätzlich eine Regel unter `.claude/rules/` entsteht (etwa `total-access.md`, auf `src/**` ohne `src/Tests/`), auf
die beide Agents verweisen, klärt die Verfeinerung. Ein mechanischer Wächter ist ausdrücklich nicht Ziel, weil die
Abgrenzung (Guard am Zugriff oder nicht) Urteil braucht.

## Acceptance criteria
- [ ] `.claude/agents/review-backend.md` und `.claude/agents/review-frontend.md` tragen das Kriterium mit Befund- und
      Nicht-Befund-Fällen wie oben.
- [ ] Gegenprobe: review-backend auf einen Diff angesetzt, der `src/Server/Validation.fs` und
      `src/Server/Ledger/CommandHandlers.fs` im Stand vor infrastructure-hmg3f enthält, meldet die dortigen Stellen;
      review-frontend entsprechend für `src/Client/Components/Ledger/View.fs` und `src/Client/DesignSystem/Button.fs`
      vor infrastructure-wjwqv. Ergebnis im OUTCOME.
- [ ] Dieselbe Gegenprobe meldet die strukturell sicheren Stellen nicht (etwa `src/Server/Ledger/QueryHandlers.fs`
      `monthlyActivity`, `src/Server/OrderIdMatcher.fs`).
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Captured on 2026-12-19, noch nicht verfeinert. Die Gegenprobe ist am einfachsten, solange infrastructure-hmg3f und
infrastructure-wjwqv noch offen sind; sonst gegen den Commit davor.
