---
id: infrastructure-b2d9t
title: "Browser-Tests im Gate ausdünnen: es bleibt, was nur der Browser zeigen kann oder ein täglicher Ablauf ist"
status: doing
type: chore
context: infrastructure
created: 2026-12-08
completed:
depends_on: [infrastructure-mshaf]
blocks: []
tags: [gate, playwright, laufzeit, flackern, doktrin]
related_adrs: []
related_research: []
prior_art: [infrastructure-phadg, infrastructure-mshaf]
---

## Why
Nach infrastructure-mshaf bleiben rund 102 Browser-Tests in `test:scripts` (`[flow]` 38, `[tastatur]` rund 19,
`[fokus]` rund 18, `[fable]` 13, `[scroll]` 7, einzelne `[layout]`), seit dem 2026-11-10 von 97 auf 147 gewachsen
(mit Sweeps). Roman (2026-12-08): wirklich reduzieren. Jeder Browser-Test ist unter Last ein möglicher Timeout.

## What
- Jeder Browser-Test in `test:scripts` wird einzeln beurteilt. Er bleibt, wenn er (a) eine Laufzeitfalle abdeckt, die
  Expecto nicht sieht (Fable-Kompilat, Remoting gegen den echten Server, Fokus, Tastatur oder Scrollen am echten DOM),
  oder (b) einen Ablauf, den Roman täglich nutzt (Erfassen, Durchgehen, Kategorie ändern, Aufteilen, Abrufen, Geld
  zuweisen und verschieben). Er fällt weg, wenn ein anderer Browser-Test oder ein Expecto-Test dieselbe Aussage trifft,
  oder wenn die Aussage keinen Browser braucht (dann zieht sie nach Expecto um, sofern es dort noch keinen Test gibt).
- Erwartung: 60 bis 70 Tests bleiben. Die Zahl ergibt sich aus dem Durchgehen, sie ist kein Ziel für sich.
- Feste Wartezeiten (`waitForTimeout`) in bleibenden Tests werden durch Warten auf eine Bedingung ersetzt (aus dem
  Bündel vom 2026-11-06: `ledger-split-cashback`, `ledger-read-retry`).
- `FLOWS` in `scripts/browser-usage.mjs` und die Zählung je Kennung bleiben stimmig.
- Die Tests ohne Browser laufen bei Umfang `ohne-browser` in einem eigenen Strang mit höherer Parallelität (heute 83 s für 354 Tests, fast nur Prozessstart je Datei bei zwei Strängen); die Browser-Tests bleiben bei zwei Strängen. Dauer vorher und nachher im Outcome.

## Acceptance criteria
- [ ] Im Outcome steht je gestrichenem Test eine Zeile: Name, Datei, Grund, und welcher Test die Aussage jetzt trägt
      (mit `datei:zeile`) oder „bewusst aufgegeben“ mit einem Satz.
- [ ] Kein `[fable]`-Test fällt ohne Ersatz weg; die Laufzeitfallen aus `CLAUDE.md` (neues Pflichtfeld in `src/Shared`,
      Giraffe-Pipeline) sind weiter durch einen Test belegt, im Outcome je Falle genannt.
- [ ] Kein `waitForTimeout` mit fester Frist mehr in einem bleibenden Test, oder die Ausnahme steht mit Grund im Outcome.
- [ ] Zahl der Browser-Tests je Kennung vorher und nachher im Outcome, Dauer von `test:scripts` vorher und nachher.
- [ ] Drei volle `./verify.sh`-Läufe hintereinander enden mit `VERIFY: PASS`; ist einer rot, steht der Test im Outcome.
- [ ] Für die Prüfliste: die „bewusst aufgegebenen“ Aussagen als Liste.

## Notes
- Verfeinert am 2026-12-08 mit Roman. Vor dem Promoten an infrastructure-mshaf nachsehen.
- Am Ergebnis von infrastructure-mshaf und infrastructure-s4w7k nachgesehen (2026-12-08): `test:scripts` hat im Gate
  443 Tests in zwei Strängen (`DEFAULT_CONCURRENCY` in `scripts/run-guards.mjs`), das Gate auf `main` braucht bei
  vollem Umfang rund 366 s. Welche Datei einen Browser nutzt, entscheidet `usesBrowser` in `scripts/gate-scope.mjs`,
  die Auswahl bei Umfang `ohne-browser` trifft `reducedFiles` dort und `planRun` in `scripts/run-guards.mjs`; der
  eigene Strang für Tests ohne Browser setzt an dieser Stelle an. Die Zahl je Kennung meldet `test:scripts` in der
  Zeile „Browser-Tests je Kennung“; der Worker nimmt die Zahl aus einem Lauf vorher, nicht aus dem „Why“ oben.
- Zustände, die Tests über `stateNamed` aus `scripts/layout-states.mjs` holen, dürfen nicht ins Leere zeigen; fällt ein
  solcher Test weg, bleibt der Zustand (er gehört dem Sweep). Die Sweep-Dateien `scripts/*-invariants.test.mjs` sind
  nicht Teil dieser Task.
- Heute stehen vier `waitForTimeout` in Testdateien außerhalb der Sweeps.
- Nachträge aus dem alten Bündel in infrastructure-mshaf, die hierher gehören: `[flow:bank-trennen]` („element not
  stable“ unter Last), `scripts/budget-page.test.mjs` Suche 117 statt 120 px unter Last.
