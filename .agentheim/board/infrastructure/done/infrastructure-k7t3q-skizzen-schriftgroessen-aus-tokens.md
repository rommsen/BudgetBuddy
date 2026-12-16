---
id: infrastructure-k7t3q
title: Skizzen dürfen die Arbitrary-Schriftgrößen der Typografie-Skala aus Tokens.fs tragen
status: done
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

## Outcome

In Skizzen unter `design/skizzen/` lässt `guard:tokens` eine Arbitrary-Schriftgröße jetzt durch, wenn genau diese Klasse in einem Zeichenketten-Literal von `src/Client/DesignSystem/Tokens.fs` steht. Die Liste wird bei jedem Lauf aus der Datei gelesen, gepflegt wird nichts.

- `scripts/token-guard.mjs`: `fsStringLiterals(source)` liefert die Zeichenketten-Literale einer F#-Quelle (normal und triple-quoted), ohne `//`- und `(* … *)`-Kommentare. `tokenScaleSizes(source)` sammelt daraus jede `text-[…px|rem]`-Klasse mit demselben Muster wie `text-arbitrary-size`. Mit der echten Datei sind das heute `text-[10px]`, `text-[11px]`, `text-[13px]`, `text-[15px]`, `text-[17px]`, `text-[22px]` und `text-[28px]` (vom Verifier per grep bestätigt). `findSkizzeViolations(html, { scaleSizes })` lässt einen `text-arbitrary-size`-Treffer in `class` aus, wenn er in der Menge steht; ohne Option bleibt alles verboten. `checkTree` reicht die Menge nur an die Skizzen weiter. Feature-Code und Ausnahmeliste bleiben unverändert.
- Tests in `scripts/token-guard.test.mjs` (3): echte Tokens.fs (`text-[15px]` erlaubt, `text-[14px]` Treffer); Größen nur in Kommentaren bleiben Treffer (auch `//` in einer URL im Literal), triple-quoted zählt; `run` mit Fixture-Tokens.fs Exit 0 und 1 samt Pfad und Zeile. Gegenproben: leere Menge, ohne Überspringen der `//`-Kommentare, „alles erlauben, sobald die Skala nicht leer ist“, jeweils rot.
- Doku: CLAUDE.md (Absatz zu Skizzen), `.claude/rules/skizze-abgleich.md` und das README-Bullet „Skizzen im Repo“ nennen die Ausnahme.
- `./verify.sh`: `VERIFY: PASS` (dotnet 7623, node 525), vom Verifier bestätigt.
- Kann-Sammlung: eine Zeile in infrastructure-hgbey (keine Verbatim-Strings und Char-Literale in `fsStringLiterals`).
