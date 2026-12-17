---
id: design-system-mwbje
title: "Klickbares zeigt am PC den Hand-Cursor, Sprung-Zeilen (JumpRow) bekommen ein Hover wie die Zeilen in „Braucht dich“; ein Sweep-Invariant hält den Cursor für alle Seiten fest"
status: done
type: bug
context: design-system
created: 2026-12-17
completed:
depends_on: []
blocks: []
tags: [design-system, hover, cursor, sweep]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Roman, 2026-12-17: Die Sprung-Zeilen im Detail eines Steckbriefs („Kategorie „X“ im Budget ›“, „Buchungen der
Kategorie ›“) und die Zeile zum Steckbrief im Kategorie-Detail des Budgets reagieren am PC weder mit Hover noch mit
anderem Cursor. Erwartet ist das Verhalten der Zeilen in „Braucht dich“ (Panel des Kassenbuchs/Budgets): Fläche hebt
sich beim Darüberfahren, Hand-Cursor. „Sollte wahrscheinlich generell mal geprüft werden.“

Ursache für den Cursor: Tailwind 4 setzt in seinem Preflight für `button` kein `cursor: pointer` mehr. BB hat keine
globale Regel dafür (`src/Client/styles.css` setzt `cursor: pointer` nur für einzelne Klassen), also zeigt jeder
Knopf ohne eigenes `cursor-pointer` den Pfeil. Das ist ein Fehler in jeder Ansicht, nicht nur bei den Steckbriefen.

## What
1. **Cursor global:** in `src/Client/styles.css` (Base-Layer) eine Regel, die aktivierten Knöpfen, `[role="button"]`
   und Links mit `href` den Hand-Cursor gibt; gesperrte (`:disabled`, `aria-disabled="true"`) behalten ihren heutigen
   Cursor (`cursor-not-allowed`/`cursor-default` laut Styleguide §4, Button-Eintrag). Bestehende Einzelregeln mit
   `cursor: pointer` bleiben oder fallen weg, wenn die globale Regel sie abdeckt.
2. **Hover an `JumpRow`:** beide Varianten (`JumpRow.inspector` mit Single/Several/Create und die Sprung-Zeilen unter
   den Feldern eines Steckbriefs) bekommen am PC ein Hover wie die Zeilen in „Braucht dich“: dieselbe Hover-Klasse aus
   dem DS (dort nachschlagen, nicht erfinden; vermutlich `bg-surface-hover` über ein Token), mit Tailwinds `hover:`
   (am Handy also ohne Wirkung), Übergang wie dort.
3. **Prüfung für alle Seiten:** eine neue Invariante im Layout-Sweep (`scripts/layout-invariants.mjs`): jedes sichtbare,
   nicht gesperrte `button`, `[role="button"]` und `a[href]` hat am PC (`(hover: hover)`, also bei den PC-Breiten)
   `getComputedStyle(el).cursor === "pointer"`. Mit Gegenbeweis (absichtlich kaputte Seite mit `cursor: default`, der
   Detektor schlägt an) wie bei den anderen Invarianten. Kein neuer Layout-Zustand nötig; die Invariante läuft über alle
   bestehenden Zustände.
4. **Hover der übrigen Zeilen-Knöpfe sichten:** der Worker listet im OUTCOME jeden DS-Baustein, der als ganze Zeile
   oder Fläche klickbar ist und am PC kein Hover hat (Suche in `src/Client/DesignSystem/` nach `Html.button` ohne
   `hover:`), mit `datei:zeile`. Behoben werden in dieser Task nur `JumpRow` und Bausteine, deren Hover der Styleguide
   schon vorschreibt; der Rest kommt als Liste in den Prüflisten-Punkt, Roman entscheidet.

## Acceptance criteria
- [ ] Am PC zeigen alle aktivierten Knöpfe, `[role="button"]` und Links den Hand-Cursor; gesperrte nicht. Belegt durch
      die neue Sweep-Invariante samt Gegenbeweis, `npm run test:sweeps` grün.
- [ ] `JumpRow` (Zeile im Kategorie-Detail in allen drei Ausprägungen und die Sprung-Zeilen im Steckbrief) hat am PC
      ein Hover mit derselben Klasse wie die Zeilen in „Braucht dich“; am Handy keins (Tailwind `hover:`).
- [ ] Styleguide (`standards/frontend/styleguide.md`) nennt den Hand-Cursor als Regel für Klickbares (§4) und das Hover
      von `JumpRow` im Komponenten-Inventar (Eintrag hinter einem abgeschlossenen Eintrag, `.claude/rules/skizze-abgleich.md`).
- [ ] OUTCOME listet die gesichteten Zeilen-Knöpfe ohne Hover mit `datei:zeile` (Punkt 4 im What).
- [ ] Regressionstest: die neue Invariante ist vor dem Fix rot (mindestens auf den Zuständen mit Steckbrief-Detail und
      Kategorie-Detail), danach grün (Test-Doktrin Punkt 8, Layoutbug im Sweep).
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Roman, 2026-12-17, Screenshots: Sprung-Zeilen im Steckbrief ohne Hover, Zeile zum Steckbrief im Budget ohne Hover,
  als Vorbild die Zeile „Tagesgeld ING weicht ab“ in „Braucht dich“ (Fläche heller, Hand-Cursor).
- Sichtbare Änderung: nach dem work-Lauf ein Punkt in der Prüfliste (Hover der Sprung-Zeilen, Liste aus Punkt 4).

## Outcome

Klickbares zeigt am PC den Hand-Cursor, die Sprung-Zeilen haben ein Hover, und eine neue Sweep-Invariante prüft den Cursor auf allen Seiten.

**Cursor global** (`src/Client/styles.css`, nach `body`): `@layer base { button:not(:disabled):not([aria-disabled="true"]), [role="button"]:not([aria-disabled="true"]), a[href]:not([aria-disabled="true"]) { cursor: pointer; } }`. Die Regel steht im Layer `base`, damit `cursor-not-allowed` und `cursor-default` der Bausteine (Utilities) gewinnen. Die bestehenden Einzelregeln mit `cursor: pointer` und die `cursor-pointer`-Klassen bleiben stehen (kein Aufräumen über die Task hinaus).

**Hover an JumpRow** (`src/Client/DesignSystem/JumpRow.fs`): privates `rowHover = "hover:bg-surface-hover transition-colors"`, dieselbe Klasse wie `Detail.overviewRowButton` („Braucht dich“), der Übergang wie in der Budget-Variante dort (`transition-colors` aus `overviewRowExtra BudgetOverview`). Gilt für `inspector` (Single, Several, Create; Pending ist kein Knopf) und `detail`. Tailwinds `hover:` greift nur unter `(hover: hover)`, am Handy also nicht. Die Hover-Regel schlägt `lg:bg-surface-elevated` auch über die Spezifität (Klasse plus `:hover`). Hinweis für die Prüfliste: im Panel ab 1024 px liegt die Inspektor-Zeile schon auf `surface-elevated` (#1a1a36), das Hover `surface-hover` (#1e1e3c) ist dort nur eine kleine Stufe heller; die Zeilen in „Braucht dich“ stehen ohne eigene Fläche, dort ist der Sprung größer. Die Task schreibt dieselbe Klasse vor, deshalb unverändert übernommen; ob das am PC reicht, entscheidet Roman.

**Invariante 17** (`scripts/layout-invariants.mjs`, Kopfkommentar und `measureInPage`): wenn `matchMedia("(hover: hover)")` zutrifft (im Sweep jede Breite ohne Touch), hat jedes sichtbare, nicht geparkte, nicht gesperrte (`:disabled` oder `aria-disabled="true"` am Element oder darüber) `button`, `[role="button"]` und `a[href]` ohne `pointer-events: none` den berechneten `cursor: pointer`. Sie gehört zur Standardliste von `runState` und `measure`. Kein neuer Layout-Zustand.

**Gegenbeweis** (`scripts/layout-invariants.test.mjs`, „[layout] Gegenbeweis Invariante 17: …“): `steckbriefe-gewaehlt` @ 1440 mit `cursor: default` auf `factsheet-jump-budget` meldet „cursor default“ (über `brokenFinds`, ohne CSS grün); dieselbe kaputte Seite mit `aria-disabled` meldet die Zeile nicht; bei 412 px (Touch) meldet sie nichts.

**Rot vor dem Fix** (Invariante 17 auf dem Stand ohne CSS-Regel und ohne JumpRow-Hover, alle Zustände bei Breiten ab 768 px, Messung nur Invariante 17 bzw. 9 und 17): 63 Läufe, 1764 Verletzungen, je Zustand 11 bis 117 (etwa `kassenbuch @ 1440` 72, `steckbriefe-gewaehlt @ 1440` 31, `budget @ 1440` 15). Darunter die beiden gemeldeten Stellen:
- `steckbriefe-gewaehlt @ 1440 px, Invariante 17: button[data-testid="factsheet-jump-budget"] "Kategorie „Haftpflicht“ im Budget›": cursor default` (ebenso `factsheet-jump-entries`, Steckbrief-Detail)
- `budget-buchungen @ 1440 px, Invariante 17: button[data-testid="inspector-factsheet"] "Steckbrief: Lindwurm Versicherung mit ei…": cursor default` (Kategorie-Detail; die Zeile kommt dort erst mit dem verzögerten Lesemodell, deshalb mit Invariante 9 zusammen gemessen, wie im vollen Sweep)
Nach dem Fix: dieselben 63 Läufe, 0 Verletzungen, 0 Fehler.

**Ergebnisse**: `npm run test:sweeps` 63/63 grün (Layout-Sweep über alle Zustände, alle Gegenbeweise samt Invariante 17, Tasten-Sweep). `./verify.sh`: `VERIFY: PASS (dotnet 7654 grün, node 530 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`.

**Styleguide** (`standards/frontend/styleguide.md`): §4 neuer Punkt „Hand-Cursor für Klickbares“ (Regel, Ort der Regel, gesperrte behalten ihren Cursor, Invariante 17). Komponenten-Inventar, Zeile JumpRow: neuer Eintrag hinter dem abgeschlossenen `detail`-Eintrag („Hover beider Varianten am PC wie die Zeilen in „Braucht dich“ …“), per `git diff --word-diff` geprüft, keine Einfügung vor dem Anwendungsfall eines anderen Eintrags.

**Gesichtete Zeilen-Knöpfe ohne Hover** (Punkt 4; Suche nach `Html.button` in `src/Client/DesignSystem/`, aufgelöste Klassen und CSS-Klassen geprüft; Zeilen und Flächen, die als Ganzes klickbar sind und am PC kein Hover haben). Für keinen schreibt der Styleguide ein Hover vor, deshalb nicht behoben, Entscheidung bei Roman:
- `src/Client/DesignSystem/Button.fs:471` `budgetGroupHead` (Gruppenkopf der Budget-Liste am Handy, ganze Zeile 48 px)
- `src/Client/DesignSystem/Button.fs:492` `budgetGroupToggle` (Pfeil und Name im Gruppenkopf der Budget-Tabelle am PC)
- `src/Client/DesignSystem/Button.fs:1237` `orderNameRow` (Name als Knopf über die Zeilenbreite, Seite Kategorien)
- `src/Client/DesignSystem/Input.fs:1104` `valueRow` (Zeile „Kategorie  alle ›“ im Filter-Sheet des Kassenbuchs)
- `src/Client/DesignSystem/Report.fs:330` `toggle` mit `report-fold` (Kopf eines Abschnitts bzw. einer Gruppe im Report, ganze Zeile; zweite Ausprägung Zeile 365)
- `src/Client/DesignSystem/CategoryMultiSelect.fs:179` und `src/Client/DesignSystem/CategoryPicker.fs:685` (Kopfzeile „Ausgeblendet“ zum Aufklappen, ganze Breite)
Geprüft und mit Hover (nicht in der Liste): `Detail.overviewRowButton`, `Button.disclosureRow` (ListRow mit `hover:bg-surface-hover`, SectionHead mit Textfarbe), `checkRow`, `selectableListRow`/`listRow`, `sideRow`, `BottomSheet.optionRow` (`.category-item:hover` in `styles.css`), `Card.factsheet` und die Gruppenmitglieder (`Lift.card`), Optionen der Auswahlfelder (`hover:bg-accent/10`).

Keine Abweichung von der Task.