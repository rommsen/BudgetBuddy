---
id: design-system-r7kfe
title: Ungültige Betragsfelder bekommen den roten Rand wie Textfelder, ein Sweep-Wächter prüft den Rand jedes Felds mit aria-invalid
status: done
type: bug
context: design-system
created: 2026-11-30
completed:
depends_on: [design-system-001]
blocks: []
tags: [input, fehler, betrag]
related_adrs: []
related_research: []
prior_art: [budgeting-q8m4z, banking-import-n4z2a]
---

## Why
Styleguide §2 und §5: Ein Fehler an einer Eingabe steht rot am Feld. Ohne roten Rand fällt ein Feldfehler nur über den
Text darunter auf. Roman (Prüfliste f30-input-error, 2026-12-05): leerer Betrag in „Neue Buchung“, „Kein roter Rand
da“.

## What
Ursprünglicher Fund (Review-Lauf zu budgeting-q8m4z): `border-error` im Tailwind-Layer verliert gegen `.input-field`
ohne Layer in `src/Client/styles.css`. Für Textfelder ist das seit banking-import-n4z2a (de10daf5, deployt) behoben:
`Input.text` und alles mit `State = Error` (auch `DateField`) bekommen `input-invalid-edge`.

Offen sind die Betragsfelder. `Input.amountFieldClass` (`src/Client/DesignSystem/Input.fs`) setzt bei ungültiger
Eingabe nur `input-invalid` (Ziffern rot). Nur `amountFieldEndClass` (Sheet „Minus ausgleichen“) hängt
`input-invalid-edge` an. Der Styleguide beschreibt das heute so („ein einzelnes großes Betragsfeld bleibt
`amountFieldClass true`“, ohne Rand). Roman erwartet den Rand, also ändert sich der Styleguide mit.

- `amountFieldClass hero true` hängt `input-invalid-edge` an: rote Ziffern **und** roter Rand, auch mit Fokus. Damit
  haben alle Aufrufer den Rand. Heute sind das: Neue Buchung im Kassenbuch (`Ledger/View.fs` ~2161 und ~4383, Hero),
  das Betragsfeld in der Liste (~3305), der Split-Editor (`DesignSystem/SplitEditor.fs` ~166), Zuweisen sowie Holen und
  Abgeben (`Budget/MovesView.fs` ~66 und ~310) und das Target-Formular (`Budget/TargetFormView.fs` ~279).
  `amountFieldEndClass` braucht danach kein eigenes `edge` mehr.
- Kein Schütteln dazu: Die Betragsfelder melden den Fehler teils schon beim Tippen (wie `amountFieldEndClass`).
- Styleguide §5, Zeile **Input**: `amountFieldClass` „ungültig mit roten Ziffern und rotem Rand, auch mit Fokus“. Der
  Halbsatz „ein einzelnes großes Betragsfeld bleibt `amountFieldClass true`“ bleibt nur als Unterscheidung zur
  rechtsbündigen Reihe stehen. `/styleguide` zeigt ein ungültiges Hero-Betragsfeld.
- **Regressionstest als Invariante im Layout-Sweep** (Test-Doktrin Punkt 8): Jedes sichtbare Feld mit
  `aria-invalid="true"` hat als berechnete `border-color` die Fehlerfarbe (`--color-error`), mit und ohne Fokus. Dazu ein
  Gegenbeweis mit absichtlich kaputter Seite (ein Feld mit `aria-invalid` ohne roten Rand). Damit der Sweep den Zustand
  besucht, braucht `scripts/layout-states.mjs` mindestens einen Zustand mit ungültigem Betrag in „Neue Buchung“ (Handy
  und PC) und einen mit ungültigem Textfeld, etwa die Karte ING oder Regeln mit leerem Pflichtfeld.
- Setzt ein Betragsfeld bei ungültiger Eingabe kein `aria-invalid`, wird das im selben Schritt nachgezogen. Die
  Invariante soll jedes ungültige Feld finden.

## Acceptance criteria
- [ ] Neue Invariante im Sweep: Ein Feld mit `aria-invalid="true"` hat die Fehlerfarbe als Randfarbe, auch mit Fokus.
      Der Gegenbeweis zeigt, dass sie bei einem Feld ohne roten Rand anschlägt.
- [ ] Der Sweep besucht „Neue Buchung“ mit ungültigem Betrag bei 412 px und 1440 px. Vor dem Fix ist die Invariante
      dort rot, danach grün. Das Outcome nennt den roten Lauf.
- [ ] Der Sweep besucht mindestens einen Zustand mit ungültigem Textfeld (`State = Error`). Er ist grün und belegt
      den Fix aus de10daf5.
- [ ] Alle ungültigen Betragsfelder (Aufrufer von `amountFieldClass` mit `invalid = true`) tragen `aria-invalid="true"`.
- [ ] Styleguide §5 (Zeile Input) und `/styleguide` zeigen den roten Rand am ungültigen Betragsfeld.
- [ ] Prüfliste: Punkt nach (a), „Neue Buchung“ mit leerem Betrag am Handy und am PC, roter Rand sichtbar. [human-eye]
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Erfasst per `quick-capture` am 2026-11-30, verfeinert am 2026-12-05 nach Romans Befund in der Prüfliste.

## Verifier note (iteration 1)

**REASONS:**
- Prüfung 5 (das README_DELTA beschreibt, was der Code tut): Der angehängte Bullet „Roter Rand am ungültigen Feld“ sagt, der rote Rand komme „(`input-invalid-edge`, auch mit Fokus, ohne Schütteln), bei allen Aufrufern: … Betragsfilter, …“. Für den Betragsfilter stimmt das nicht. `src/Client/Components/Ledger/View.fs:3303` setzt dort `State = (if invalid then Input.Error …)`. Über `stateToClass` (`src/Client/DesignSystem/Input.fs:41`) kommt `animate-shake` dazu, dieses ungültige Feld schüttelt also. Sein roter Rand kam auch schon vorher über `State = Error` aus `Input.text` (seit banking-import-n4z2a).
- Alles andere hat bestanden, am Code ist nichts zu ändern: Kriterien 1 bis 5, beide Gegenbeweise können rot werden, `kassenbuch-erfassen-feldfehler` läuft bei 412 px, der neue Zustand bei 1440 px, alle Aufrufer setzen `AriaInvalid`, Styleguide und `/styleguide` sind nachgezogen, die Invariante stellt den Fokus wieder her und wartet auf Animationen mit einer Grenze von 2 s. Gate vom Verifier selbst: `VERIFY: PASS (dotnet 6145, node 456)`. `npm run check:readme-delta` Exit 0.

**SUGGESTED_FIX:** Nur den Text des README_DELTA ändern. Entweder „ohne Schütteln“ aus der Aussage über alle Aufrufer nehmen oder ausdrücklich sagen, dass der Betragsfilter zusätzlich `State = Error` trägt, deshalb schüttelt und den roten Rand schon vorher hatte. Code und Tests bleiben, damit gilt die Ausnahme für eine Änderung nur am RESULT-Block (`git diff --quiet cb96036c HEAD` plus `npm run check:readme-delta`, kein volles Gate).

**ITERATION_HINT:** likely-fixable

## Outcome

Ungültige Betragsfelder haben jetzt rote Ziffern und einen roten Rand, auch mit Fokus. `amountFieldClass` selbst schüttelt nicht. Ohne Schütteln sind deshalb alle Aufrufer bis auf einen: den Betragsfilter „Betrag von/bis“ im Kassenbuch (`src/Client/Components/Ledger/View.fs`, um Zeile 3303). Er setzt zusätzlich `State = Input.Error`, schüttelt darüber per `animate-shake` und hatte den roten Rand über `Input.text` schon vor dieser Task (banking-import-n4z2a). Das Schütteln beim Tippen steht schon als Zeile 173 in der Kann-Sammlung ledger, diese Task ändert daran nichts. Kein anderer Aufrufer setzt `State`. Die Ursache war dieselbe wie bei banking-import-n4z2a: `.input-field` steht ohne Layer und schlug die Fehlerfarbe. `Input.amountFieldClass` hängt bei `invalid = true` jetzt `input-invalid input-invalid-edge` an (`src/Client/DesignSystem/Input.fs`). Damit hat jeder Aufrufer den Rand. `amountFieldEndClass` braucht kein eigenes `edge` mehr. Den Kommentar zur Regel in `src/Client/styles.css` habe ich angepasst, die CSS-Regel selbst blieb gleich.

**aria-invalid:** Alle Aufrufer von `amountFieldClass` mit `invalid = true` setzen `AriaInvalid` schon heute auf denselben Ausdruck: `Ledger/View.fs` (Sheet „Betrag“, Betragsfilter, „Neue Buchung“), `SplitEditor.fs`, `Budget/MovesView.fs` (zwei Felder), `Budget/TargetFormView.fs`, über `amountFieldEndClass` auch `Budget/BalanceView.fs`. Ich musste nichts nachziehen. Nur der Betragsfilter setzt dazu noch `State = Input.Error` (siehe oben: Schütteln, Rand schon vorher). Bei ihm ändert der Fix nichts Sichtbares, die Klasse `input-invalid-edge` kam schon über `Input.text`.

**Neue Invariante 14** (`measureInvalidEdge` in `scripts/layout-invariants.mjs`, eingehängt in `runState`, Teil der Standardliste): Jedes sichtbare Element mit `aria-invalid="true"`, das nicht in einer zugefahrenen Ebene liegt, hat an allen vier Seiten einen Rand in der Fehlerfarbe. Die Fehlerfarbe kommt aus `var(--color-error)` am Ort des Felds, beide Werte laufen über die Leinwand nach sRGB. Gemessen wird erst im jetzigen Fokuszustand, dann im anderen, jeweils erst nach dem Ende des Übergangs der Randfarbe. Danach steht der Fokus wieder wie vorher. Die Prüfung der Ausnahmen lässt jetzt die Invarianten 1 bis 14 zu.

**Neuer Zustand** `kassenbuch-erfassen-panel-feldfehler` (`scripts/layout-states.mjs`, 1440 px): „Neue Buchung“ im Panel, Betrag leer, „Buchung anlegen“, Fehler am Feld. Bei 412 px besucht der vorhandene Zustand `kassenbuch-erfassen-feldfehler` denselben Fall.

**Roter Lauf vor dem Fix** (Invariante 14 über alle 262 Läufe gegen das Bundle vor dem Fix, `/private/tmp/claude-501/s/738755980063/scratchpad/r7kfe/r7kfe-red.txt`):
- `kassenbuch-erfassen-feldfehler @ 412 px, Invariante 14: [data-testid="capture-amount"] input "Betrag": ohne Fokus: Randfarbe rgb(106, 108, 134), erwartet rgb(253, 79, 117)`, dasselbe „mit Fokus: Randfarbe rgb(40, 214, 223)“
- `kassenbuch-erfassen-panel-feldfehler @ 1440 px`, dieselben zwei Meldungen
- Dieselbe Ursache meldete der Lauf auch dort, wo die Task es nicht nennt: `kassenbuch-betrag-eingabefehler @ 412` (Sheet „Betrag“, `amount-input`) und `kassenbuch-aufteilen-ungueltig @ 412` (Split-Editor, `split-amount-1`). Der Fix in `amountFieldClass` behebt alle vier.

Nach dem Fix meldet Invariante 14 in allen 262 Läufen nichts (`/private/tmp/claude-501/s/738755980063/scratchpad/r7kfe/green-14.txt`).

**Bestand der besuchten Felder mit aria-invalid** (Lauf, der jedem solchen Feld per CSS einen grünen Rand gibt): `budget-ausgleichen` (390, 412, 1280), `einstellungen-fehler` (`select`, 412, 1440), `einstellungen-ing-fehler` (Textfeld Passwort mit `State = Error`, 412, 1280), `kassenbuch-aufteilen-ungueltig`, `kassenbuch-betrag-eingabefehler`, `kassenbuch-erfassen-feldfehler`, `kassenbuch-filter-betrag` (412) und `kassenbuch-erfassen-panel-feldfehler` (1440). Damit ist das dritte Kriterium erfüllt: `einstellungen-ing-fehler` ist ein Zustand mit ungültigem Textfeld, er war schon vor dem Fix grün und belegt de10daf5. `kassenbuch-filter-betrag` war vor dem Fix ebenfalls grün, weil der Betragsfilter den Rand über `State = Input.Error` schon hatte. Zuweisen, Holen und Abgeben und das Target-Formular besucht der Sweep nicht mit ungültigem Betrag. Sie hängen an derselben Klasse.

**Gegenbeweise** (`scripts/layout-invariants.test.mjs`): (1) Im gültigen Zustand `kassenbuch-erfassen-panel` bekommt das Betragsfeld `aria-invalid="true"` ohne Fehlerklasse. Gemeldet werden „ohne Fokus“ und „mit Fokus“, ohne das Attribut bleibt der Zustand grün. (2) Im Zustand `kassenbuch-erfassen-panel-feldfehler` setzt CSS nur mit Fokus den Akzentrand. Gemeldet wird nur „mit Fokus“, ohne das CSS bleibt der Zustand grün.

**Styleguide:** §5, Zeile Input: `amountFieldClass` ist „ungültig mit roten Ziffern und rotem Rand, auch mit Fokus“, mit Verweis auf Invariante 14. Der Halbsatz „ein einzelnes großes Betragsfeld bleibt `amountFieldClass true`“ steht nur noch zur Unterscheidung bei `amountFieldEndClass`. `/styleguide` zeigt unter dem Hero-Betrag ein ungültiges Hero-Betragsfeld (`styleguide-amount-invalid`, leer, „Betrag fehlt“ darunter, `src/Client/Components/Styleguide/View.fs`).

**Gate:** `./verify.sh` endet mit `VERIFY: PASS` (dotnet 6145 grün, node 456 grün, beide Wächter grün), ohne Expecto-Abbruch. Iteration 2 ändert nur den RESULT-Block. Der Worktree steht unverändert auf dem wip-Commit cb96036c, `git status` ist leer, deshalb gilt das `VERIFY: PASS` aus Iteration 1 weiter. `npm run check:readme-delta -- --bc design-system` mit dem neuen Delta endet mit Exit 0.

**Screenshots** (`/private/tmp/claude-501/s/738755980063/scratchpad/r7kfe/`):
- vorher: `/private/tmp/claude-501/s/738755980063/scratchpad/r7kfe/vorher-neue-buchung-412.png`, `/private/tmp/claude-501/s/738755980063/scratchpad/r7kfe/vorher-neue-buchung-1440.png` (leerer Betrag nach „Buchung anlegen“, Rand im Akzent bzw. grau)
- nachher: `/private/tmp/claude-501/s/738755980063/scratchpad/r7kfe/nachher-neue-buchung-412.png`, `/private/tmp/claude-501/s/738755980063/scratchpad/r7kfe/nachher-neue-buchung-1440.png` (roter Rand)
- Styleguide: `/private/tmp/claude-501/s/738755980063/scratchpad/r7kfe/nachher-styleguide-hero-ungueltig.png`, `/private/tmp/claude-501/s/738755980063/scratchpad/r7kfe/nachher-styleguide-hero-ungueltig-fokus.png`

### Prüfliste
- (a) Route `/ledger`, Handy 412 px und PC: „Neue Buchung“ öffnen (am Handy das runde +, am PC „+ Buchung“), Betrag leer lassen, „Buchung anlegen“. Zu sehen ist das Betragsfeld mit rotem Rand und roten Ziffern, auch solange der Cursor im Feld steht, darunter „Betrag fehlt“. Bilder: die vier Neue-Buchung-Bilder oben. Frage zum Eindruck: Wirkt der rote Rand zusammen mit dem roten Text darunter zu laut?
- (a) Auch sichtbar und gleich gebaut: Sheet „Betrag“ im Kassenbuch, Split-Editor, Zuweisen, Holen und Abgeben, Target-Formular. Bei einem ungültigen Betrag steht jetzt der rote Rand.
- Entscheidungen, die die Task offen ließ: keine.
