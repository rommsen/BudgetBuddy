---
id: design-system-n7q3d
title: „Braucht dich“ in Budget und Kassenbuch gleich, Abschnittskopf wie im Budget, Erledigtes grün wie im Kassenbuch
status: done
type: chore
context: design-system
created: 2026-12-15
completed:
depends_on: [design-system-001-styleguide]
blocks: []
tags: [frontend, panel, uebersicht, budget, kassenbuch]
related_adrs: [0087]
related_research: []
prior_art: []
---

## Why
Die Übersicht im Panel zeigt „Braucht dich“ im Budget (budgeting-me13q) und im Kassenbuch (ledger-rd7gb) verschieden.
Roman hat am 2026-12-15 in der Prüfliste entschieden (`f14d-braucht-dich-einheitlich`): „1. budget, 2. grün“.

## What
- **Kopf:** beide Seiten wie das Budget heute, Mono 10 px halbfett wie ein Gruppenkopf (`ListRoles.groupHeader`). Das gilt
  für jeden Abschnittskopf der Übersicht, im Kassenbuch also auch für „Abruf“.
- **Erledigt:** beide Seiten in `success-soft` wie das Kassenbuch heute, im Budget also „✓ Nichts offen“.

Höhe und Einzug der Zeilen waren nicht gefragt und bleiben je Seite, wie sie sind.

## Acceptance criteria
- [ ] `overviewHeadClass` und `overviewDoneClass` in `src/Client/DesignSystem/Detail.fs` unterscheiden nicht mehr nach
      `OverviewPage`, die Fallunterscheidung ist dort weg.
- [ ] Kassenbuch ohne Auswahl: „Braucht dich“ und „Abruf“ tragen den Kopf des Budgets.
- [ ] Budget ohne offenen Punkt: „✓ Nichts offen“ steht in `success-soft`.
- [ ] Doc-Kommentare in `Detail.fs`, die Karten auf /styleguide und `standards/frontend/styleguide.md` beschreiben den
      gemeinsamen Stand. Der Satz „Roman vereinheitlicht sie später“ ist weg.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`, `npm run test:sweeps` ist grün.
- [ ] Beide Übersichten wirken nebeneinander gleich. [human-eye]

## Notes
Am 2026-12-15 auf Romans Auftrag nach todo/ geschoben, während der Lauf zu den Steckbriefen lief. design-system-hcexn
hat `src/Client/DesignSystem/` und die Styleguide-Seite zuletzt geändert: vor dem Start vom aktuellen `main` aus bauen.

## Outcome

Kopf und Erledigt-Farbe der Übersicht im Panel sind für Budget und Kassenbuch gleich (Entscheid Roman, Prüfliste `f14d-braucht-dich-einheitlich`).

- `src/Client/DesignSystem/Detail.fs`: `overviewHeadClass` ist jetzt der Wert `ListRoles.groupHeader`, `overviewDoneClass` der Wert `Colors.successSoft`, beide ohne Fallunterscheidung nach `OverviewPage` und öffentlich. `overviewSection` nimmt keine Seite mehr (`overviewSection testId title children`), damit tragen im Kassenbuch „Braucht dich“ und „Abruf“ den Kopf des Budgets. `needsYouNothing` („✓ Nichts offen“) und der Erledigt-Stand von `overviewCheckRowWith` nutzen `overviewDoneClass`. `OverviewPage` bestimmt nur noch Höhe und Einzug der Zeilen (`overviewRowExtra`), wie die Task es verlangt. Doc-Kommentare beschreiben den gemeinsamen Stand, „Roman vereinheitlicht sie später“ ist weg.
- Aufrufer angepasst: `src/Client/Components/Ledger/View.fs` (zwei Abschnitte), `src/Client/Components/Styleguide/View.fs` (drei Abschnitte, dazu die Beschreibungen der Karten „Budget: Übersicht im Panel“ und „Kassenbuch: Übersicht im Panel“; die Abweichung (j) mit 11 px ist entfallen).
- `standards/frontend/styleguide.md`: Zeile **Detail** (`overviewSection`, `needsYouSection`, `needsYouNothing`) und die Ausnahme zu den Schriftgrößen (Abschnittskopf jetzt 10 px wie im Budget) beschreiben den gemeinsamen Stand.
- Test: `src/Tests/FarbrollenTests.fs`, Liste „Farbrollen: Übersicht“ mit zwei Tests (Abschnittskopf = `ListRoles.groupHeader`, Erledigt = `success-soft`). Vor der Änderung rot (Kassenbuch-Kopf `text-[11px] … tracking-[0.14em]`, Budget-Erledigt `text-text-secondary`).
- Außerhalb des engeren Umfangs, weil das Gate sonst rot war (auch auf `main`): `.claude/rules/skizze-abgleich.md` hatte `paths` als Komma-String, `scripts/claude-harness-check.test.mjs` meldete „trifft keine Datei“. Jetzt als YAML-Liste mit denselben zwei Pfaden.

Gate: `./verify.sh` VERIFY: PASS (dotnet 7550 grün, node 469 grün). Ein vorheriger Lauf war rot in `[flow:design-system-export]`, weil mein Screenshot-Lauf parallel einen Vite-Preview-Server laufen ließ; allein grün, der Neulauf des ganzen Gates ohne Parallelbetrieb grün. `npm run test:sweeps`: 58 von 58 grün.

Screenshots für Romans Blick (aus der gebauten /styleguide-Route, 1440 px, die echten DS-Bausteine):
- nebeneinander: /private/tmp/claude-501/s/109918918769/scratchpad/shots-n7q3d/side-by-side.png
- Budget: /private/tmp/claude-501/s/109918918769/scratchpad/shots-n7q3d/budget-overview.png
- Kassenbuch: /private/tmp/claude-501/s/109918918769/scratchpad/shots-n7q3d/ledger-overview.png
Das Kriterium „Beide Übersichten wirken nebeneinander gleich“ [human-eye] bleibt offen für Roman.
