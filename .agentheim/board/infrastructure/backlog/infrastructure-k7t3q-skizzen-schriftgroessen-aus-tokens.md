---
id: infrastructure-k7t3q
title: Skizzen dürfen die Arbitrary-Schriftgrößen der Typografie-Skala aus Tokens.fs tragen
status: backlog
type: feature
context: infrastructure
created: 2026-12-16
completed:
depends_on: [infrastructure-wva2t]
blocks: []
tags: [skizze, werkzeug, design-system]
related_adrs: []
related_research: []
prior_art: [infrastructure-wva2t]
---

## Why
Mit infrastructure-wva2t prüft `guard:tokens` auch Skizzen unter `design/skizzen/`, ohne Ausnahmeliste. Die
Typografie-Skala in `src/Client/DesignSystem/Tokens.fs` (`FontSizes`, `ListRoles`) besteht zu einem guten Teil aus
Arbitrary-Schriftgrößen (`text-[15px]`, `text-[13px]`, `text-[11px]` und weitere, 20 Treffer in der Ausnahmeliste).
Feature-Code nutzt sie über den Token-Namen (`FontSizes.body`). Eine Skizze kann keinen Token-Namen schreiben, nur die
Klasse, und `guard:tokens` meldet dort `text-[15px]` als `text-arbitrary-size`. Eine Skizze, die einen Baustein
1:1 abbildet (etwa einen Fließtext mit `FontSizes.body`), lässt sich so nicht durch den Wächter bringen. Das blockiert
den ersten Einsatz (factsheets-zpdet), sobald eine Ansicht eine dieser Größen braucht.

## What
In Skizzen gilt eine Arbitrary-Schriftgröße als erlaubt, wenn genau diese Klasse in einem String-Literal von
`Tokens.fs` steht (also ein Token der Skala ist). Andere Arbitrary-Schriftgrößen bleiben verboten. Die Ausnahmeliste
gilt weiter nicht für Skizzen. Roman hat das am 2026-12-16 so entschieden; es lockert die Vorgabe aus
infrastructure-wva2t („Arbitrary-Werte mit Schriftgröße“ in Skizzen ohne Ausnahme verboten) genau für die Klassen der
Skala.

Die Liste erlaubter Klassen wird aus den String-Literalen in `src/Client/DesignSystem/Tokens.fs` gelesen (nicht
gepflegt): ändert sich die Skala, folgt der Wächter von selbst. Die Beschreibung in CLAUDE.md (Absatz zu Skizzen im
Repo), in `.claude/rules/skizze-abgleich.md` und im README-Bullet „Skizzen im Repo“ wird nachgezogen, wo sie das
Verbot ohne Ausnahme nennt.

## Acceptance criteria
- [ ] `guard:tokens` lässt in einer Skizze `text-[15px]` (steht in `FontSizes.body`) durch und meldet `text-[14px]`
      (in keinem Token) weiter als `text-arbitrary-size` (je ein Test).
- [ ] Eine Arbitrary-Schriftgröße, die in `Tokens.fs` nur in einem Kommentar steht, bleibt in einer Skizze ein Treffer
      (Test).
- [ ] Im Feature-Code unter `src/Client/` ändert sich nichts: dort gilt weiter die Ausnahmeliste (bestehende Tests
      bleiben grün).
- [ ] CLAUDE.md, `.claude/rules/skizze-abgleich.md` und das README-Bullet „Skizzen im Repo“ nennen die Ausnahme.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.
