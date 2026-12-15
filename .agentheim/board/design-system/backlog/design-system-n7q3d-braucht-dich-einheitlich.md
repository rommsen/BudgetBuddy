---
id: design-system-n7q3d
title: „Braucht dich“ in Budget und Kassenbuch gleich, Abschnittskopf wie im Budget, Erledigtes grün wie im Kassenbuch
status: backlog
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
Fachlich bereit. Am 2026-12-15 im Backlog gelassen, weil ein work-Lauf mit drei Workern lief und `todo/` von selbst
aufnimmt. design-system-hcexn und factsheets-pqk6h ändern zur selben Zeit `src/Client/DesignSystem/` und die
Styleguide-Seite, danach promoten.
