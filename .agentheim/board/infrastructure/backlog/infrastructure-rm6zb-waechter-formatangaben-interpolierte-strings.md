---
id: infrastructure-rm6zb
title: "Wächter gegen Formatangaben in interpolierten Strings unter src/Client und src/Shared"
status: backlog
type: chore
context: infrastructure
created: 2026-11-11
completed:
depends_on: []
blocks: []
tags: [laufend, fable, waechter]
related_adrs: []
related_research: []
prior_art: [design-system-k6kfw]
---

## Why
Fable übersetzt `$"{x:D2}"` nicht, im Client entsteht `'%P(D2)'`. Die .NET-Tests bleiben grün, Browser-Tests mit
gemockter API merken es nicht. Erstes Vorkommen: Fix af94b183 (der Monat der Übersicht ging nach design-system-k6kfw
als `'%P(D4)-%P(D2)-01'` an den Server, die Karte „Monat“ war in der Produktion kaputt). Heute steht die Regel nur als
Grep in `.claude/rules/fable-pitfalls.md` (Abschnitt „Formatangaben in interpolierten Strings“), niemand muss ihn
laufen lassen. Der Grep erkennt außerdem keine Strings mit `$"""…"""`.

## What
Ein Strukturwächter nach dem Vorbild von `scripts/panel-width-guard.mjs` und `scripts/panel-width-guard.test.mjs`
(Doktrin Punkt 7: repo-weite Invariante ohne Verhaltenszugang, mit eingebautem Gegenbeweis):

- `scripts/interpolation-format-guard.mjs` exportiert eine reine Funktion `findFormatSpecifiers(text)` (Treffer mit
  Zeile und dem Loch, etwa `{x:D2}`) und eine Funktion, die alle `.fs` unter einem Verzeichnis prüft (ohne `bin/`,
  `obj/`, `node_modules/` und Verzeichnisse mit Punkt am Anfang).
- Erkannt werden interpolierte Strings `$"…"`, `$@"…"`, `@$"…"` und `$"""…"""`. Ein Loch `{…}` trägt eine
  Formatangabe, wenn darin auf oberster Ebene ein `:` steht. Oberste Ebene heißt: nicht in `(…)`, `[…]`, `{…}` und
  nicht in einem String- oder Zeichenliteral im Loch. Die Operatoren `::`, `:>`, `:?>`, `:?` und `:=` zählen nicht.
  `{{` und `}}` sind Escapes und kein Loch. Text außerhalb der Löcher (`$"Fehler: {x}"`, `md:min-h-[36px]`) zählt
  nicht, ebenso gewöhnliche Strings ohne `$` und Zeilenkommentare `//`.
- `scripts/interpolation-format-guard.test.mjs` läuft in `npm run test:scripts` (dort laufen alle
  `scripts/*.test.mjs`, kein Eintrag in `package.json` nötig) und prüft den echten Stand von `src/Client` und
  `src/Shared`. Keine Ausnahmeliste: Formatangaben haben im Client keinen erlaubten Fall.
- `.claude/rules/fable-pitfalls.md`: der Grep-Check „Formatangaben in interpolierten Strings“ entfällt, der Abschnitt
  nennt stattdessen den Wächter und den Einzelaufruf.

## Acceptance criteria
1. [ ] GIVEN der heutige Stand von `src/Client` und `src/Shared` WHEN `npm run test:scripts -- scripts/interpolation-format-guard.test.mjs` läuft THEN ist der Test grün und meldet keinen Treffer.
2. [ ] GIVEN Fixtures als Text im Test WHEN `findFormatSpecifiers` sie prüft THEN schlagen genau diese an, je mit richtiger Zeile: `$"{x:D2}"`, `$"{a.B:N2}"`, `$"{today.Year:D4}-{today.Month:D2}-01"` (zwei Treffer), `$"""{x:D2}"""`, `$@"{x:N2}"`, `$"{f (a, b):F1}"`, `$"{d:yyyy-MM-dd}"`.
3. [ ] GIVEN Fixtures als Text im Test WHEN `findFormatSpecifiers` sie prüft THEN gibt es keinen Treffer für: `$"{x}"`, `$"Fehler: {x}"`, `$"{{x:D2}}"` (Escape), `$"""{if a then b else "hover:bg-surface-hover"}"""` (Doppelpunkt in einem String im Loch, Vorlage `src/Client/DesignSystem/Button.fs`), `$"{(x: int)}"`, `$"{x :: xs}"`, `$"{(o :> obj)}"`, `$"md:min-h-[36px] {cls}"`, `"{x:D2}"` (ohne `$`) und `// $"{x:D2}"` (Kommentar).
4. [ ] Gegenbeweis am echten Baum: GIVEN eine Kopie von `src/Client` in einem temporären Verzeichnis mit einer eingepflanzten Zeile `let k = $"{m:D2}"` in einer `.fs` WHEN der Wächter die Kopie prüft THEN meldet er genau diese Datei und Zeile; das temporäre Verzeichnis wird auch bei rotem Test entfernt (Vorbild `panel-width-guard.test.mjs`).
5. [ ] GIVEN der Fix af94b183 lokal zurückgedreht (in `src/Client/Components/Overview/Types.fs` wieder `$"{today.Year:D4}-{today.Month:D2}-01"`) WHEN der Test aus Kriterium 1 läuft THEN ist er rot und nennt Datei und Zeile; danach wiederhergestellt. Das Outcome nennt den Fix-Commit und die rote Meldung (Doktrin Punkt 8).
6. [ ] Testnamen als deutscher Satz (Doktrin Punkt 19), keine Kennung, weil kein Browser startet.
7. [ ] `.claude/rules/fable-pitfalls.md`: der Grep-Check für Formatangaben ist entfernt, der Abschnitt „Formatangaben in interpolierten Strings“ nennt `scripts/interpolation-format-guard.mjs` und `npm run test:scripts -- scripts/interpolation-format-guard.test.mjs`. `scripts/claude-harness-check.test.mjs` bleibt grün (Pfade in Backticks existieren).
8. [ ] README_DELTA für `.agentheim/knowledge/contexts/infrastructure/README.md`: ein Bullet **Formatangaben-Wächter** (was er prüft, wo er läuft, Anlass af94b183), geprüft mit `npm run check:readme-delta -- --bc infrastructure --delta <datei>` mit Exit 0.
9. [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Captured via `quick-capture` am 2026-11-11 (aus `learn`, von Roman freigegeben), verfeinert am 2026-12-02.
- Keine Shared-Records betroffen, keine Fable.Remoting-Fixtures.
- Ausrichtung `{x,5}` und erweiterte Interpolation `$$"""…"""` gibt es im Repo heute nicht; der Wächter muss sie
  nicht erkennen, darf an ihnen aber nicht abstürzen. Ob Fable die Ausrichtung übersetzt, ist ungeprüft (Kandidat
  für die Kann-Sammlung infrastructure, infrastructure-hgbey). Block-Kommentare `(* … *)` ebenso.
- Mehrzeilige `$"""…"""`-Strings gibt es heute nicht; ein Loch über mehrere Zeilen muss der Wächter nicht erkennen.
