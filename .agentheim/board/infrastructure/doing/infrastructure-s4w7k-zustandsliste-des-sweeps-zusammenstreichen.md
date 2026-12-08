---
id: infrastructure-s4w7k
title: "Zustandsliste des Layout-Sweeps auf rund ein Drittel zusammenstreichen: je Lage ein Zustand, Varianten fallen weg"
status: doing
type: chore
context: infrastructure
created: 2026-12-08
completed:
depends_on: [infrastructure-mshaf]
blocks: []
tags: [gate, sweep, layout, playwright, laufzeit]
related_adrs: []
related_research: []
prior_art: [infrastructure-nx14s, infrastructure-mshaf]
---

## Why
`scripts/layout-states.mjs` hat rund 165 Zustände (4220 Zeilen, am 2026-11-10 waren es 1100 Zeilen), der Sweep rund 300
Browser-Läufe und 167 s. Allein das Kassenbuch hat 62 Zustände. Roman (2026-12-08): zusammenstreichen auf rund ein
Drittel. Der Sweep läuft seit infrastructure-mshaf nur noch auf Aufruf und vor dem Deploy, soll dort aber kurz bleiben.

## What
- Es bleiben Zustände, die eine eigene Lage zeigen: je Seite der Grundzustand, je Art von Ebene (Sheet, Dialog,
  Popover, Panel) ein offener je Seite, dazu Zustände, die laut Kommentar oder Task-Id einen Fehler gefunden haben, den
  kein bleibender Zustand zeigt. Varianten derselben Lage (anderer Inhalt, gleiche Geometrie) fallen weg.
- Ziel: höchstens 60 Zustände. Wird das Ziel verfehlt, steht je Zustand über 60 der Grund im Outcome.
- Jeder Gegenbeweis und jeder Test, der einen gestrichenen Zustand über `stateNamed` nutzt, zieht auf einen bleibenden
  um; Zustände, die der Tasten-Sweep (`key-invariants.mjs`) braucht, bleiben.
- Die Obergrenze aus infrastructure-mshaf sinkt auf die erreichte Zahl.

## Acceptance criteria
- [ ] Die Zustandsliste hat höchstens 60 Zustände, die Konstante der Obergrenze steht auf der erreichten Zahl.
- [ ] Im Outcome steht eine Tabelle: gestrichener Zustand, bleibender Zustand mit derselben Lage, und ob der
      gestrichene eine Task-Id oder einen Bug im Kommentar trug (dann mit einem Satz, warum der bleibende ihn zeigt).
- [ ] Für jede der 15 Invarianten gibt es weiter mindestens einen Zustand, in dem sie greift, und ihr Gegenbeweis ist
      grün. Invarianten 13 und 15 behalten jeden Zustand mit `oneRow` bzw. `stays`, oder der Grund fürs Streichen steht
      im Outcome.
- [ ] `npm run test:sweeps` ist grün, Dauer vorher und nachher im Outcome.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.
- [ ] Für die Prüfliste: die fünf gestrichenen Zustände mit dem größten Risiko, je mit einem Satz.

## Notes
- Verfeinert am 2026-12-08 mit Roman. Der Preis ist hingenommen: Mit einem Drittel der Zustände findet der Sweep weniger.
- Am Ergebnis von infrastructure-mshaf nachgesehen (2026-12-08): Der Sweep läuft über `npm run test:sweeps` (300 s,
  48 Tests in `scripts/layout-invariants.test.mjs` und `scripts/key-invariants.test.mjs`), nicht mehr in `./verify.sh`.
  Die Obergrenze ist `MAX_LAYOUT_STATES = 165` in `scripts/gate-scope.mjs`, geprüft in `scripts/gate-scope.test.mjs`
  (läuft im Gate).
- Tests im Gate holen Zustände über `stateNamed` aus `scripts/layout-states.mjs` (`durchgehen`, `navigation`,
  `kategorie-anpinnen`, `regel-aus-buchung`, `regeln-tab`, `sync-start`, `uebersicht`, `minus-ausgleichen`, je
  `.test.mjs`), fest benannt sind `uebersicht`, `kassenbuch`, `kassenbuch-detail`, `uebersicht-zu-tun-minus`,
  `kassenbuch-erfassen-panel`, `kassenbuch-erfassen-panel-feldfehler` und `abrufen-tan`. Diese bleiben oder der Test
  zieht um; `key-invariants.mjs` nennt weitere über `list.state` und `dialog.state`.
- Der Diff berührt `scripts/`, das Gate läuft also mit vollem Umfang. Der Worker lässt `npm run test:sweeps` selbst
  laufen (vorher und nachher), nie gleichzeitig mit `./verify.sh`.
