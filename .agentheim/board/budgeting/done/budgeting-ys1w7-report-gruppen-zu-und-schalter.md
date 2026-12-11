---
id: budgeting-ys1w7
title: Report „Einnahmen und Ausgaben“ startet am PC wie am Handy (Einnahmen und Gruppen zu), dazu ein Schalter im Kopf, der alle Gruppen auf- oder zuklappt
status: done
type: feature
context: budgeting
created: 2026-12-11
completed:
depends_on: []
blocks: []
tags: [report, klappen, etappe-4]
related_adrs: []
related_research: []
prior_art: [budgeting-jjy6p, budgeting-rp097]
---

## Why
Roman (2026-12-11): Am PC ist beim Start des Reports alles offen, die Tabelle wird lang und die Gruppen (Alltag und
Wohnen, Lebensqualität usw.) verdecken den Überblick. Am Handy gefällt ihm der Start mit zugeklappten Gruppen. Er will
das auf beiden Geräten, dazu einen Schalter, der alle Gruppen auf einmal auf- oder zuklappt. Die zwei Abschnitte
(Einnahmen, Ausgaben) klappt er selbst, das sind nur zwei Tipps.

## What
Heute (`src/Client/Components/Reports/Types.fs`, `openByDefault`): am PC alles offen, am Handy nur der Abschnitt
„Ausgaben“. Neu gilt der Stand des Handys auf beiden Geräten. Dazu kommt im Kopf des Reports ein Schalter für alle
Gruppen unter „Ausgaben“, am PC und am Handy.

Entschieden mit Roman (2026-12-11):
- Am PC wie am Handy: „Einnahmen“ zu, „Ausgaben“ offen, jede Gruppe zu (eine Zeile mit Summe).
- Der Schalter steht auf PC und Handy und wirkt nur auf die Gruppen, nicht auf die Abschnitte.

Vom Conductor festgelegt (Punkt für die Prüfliste nach (b)):
- Form: leiser Textknopf im Kopf (`Button.quietText`, am Handy 48 px Trefferfläche), Text nach Stand:
  „Alle Gruppen aufklappen“, solange mindestens eine Gruppe zu ist, sonst „Alle Gruppen zuklappen“. Lage im Kopf neben
  oder unter Zeitraum und Kategorienfilter, so dass er am Handy bei 412 px nicht umbricht. Passt keine bestehende
  DS-Form, wird es eine Variante in `DesignSystem/Report.fs` mit Eintrag im Styleguide.
- „Aufklappen“ bei zugeklapptem Abschnitt „Ausgaben“ öffnet auch den Abschnitt, sonst hätte der Knopf keine sichtbare
  Wirkung. „Zuklappen“ lässt den Abschnitt offen.
- Der Stand des Schalters gilt für jede Gruppe, auch für Gruppen, die erst nach einem Wechsel von Zeitraum oder Filter
  erscheinen. Ein Tipp auf eine einzelne Gruppe danach kehrt nur diese um. Wie heute gilt das Klappen, solange die
  Seite offen ist (nichts wird gespeichert).

## Acceptance criteria
- [ ] Beim Betreten der Seite ist am PC (ab `md`) und am Handy „Einnahmen“ zu (Kopfzeile mit Summe), „Ausgaben“ offen
      und jede Gruppe zu (Zeile mit Summe, keine Kategoriezeilen darunter). Unit-Test auf `openByDefault`/`tableRows`
      für beide Werte von `desktop`.
- [ ] Im Kopf steht auf PC und Handy der Knopf „Alle Gruppen aufklappen“; ein Druck öffnet jede Gruppe (und den
      Abschnitt „Ausgaben“, falls er zu war), danach heißt er „Alle Gruppen zuklappen“ und ein Druck schließt jede
      Gruppe, der Abschnitt bleibt offen. Browser-Test `[flow:report-gruppen]`.
- [ ] Sind alle Gruppen einzeln aufgeklappt, heißt der Knopf „Alle Gruppen zuklappen“; ist danach eine einzeln
      zugeklappt, wieder „Alle Gruppen aufklappen“. Unit-Test.
- [ ] Nach „Alle Gruppen aufklappen“ und einem Wechsel des Zeitraums, der eine weitere Gruppe bringt, ist auch diese
      offen. Unit-Test.
- [ ] Der Knopf ist per Tastatur erreichbar, trägt `aria-expanded` passend zum Stand (oder einen Namen, der den Stand
      sagt) und hat am Handy 48 px Trefferfläche. Browser-Test `[tastatur]` oder im Flow-Test.
- [ ] Bestehende Tests und Zustände, die am PC offene Gruppen annehmen, sind nachgezogen: `scripts/reports.test.mjs`,
      der Zustand „reports“ in `scripts/layout-states.mjs` (klickt heute „Freizeit“), `scripts/key-invariants.test.mjs`
      falls betroffen. Gate `VERIFY: PASS`, `npm run test:sweeps` grün.
- [ ] README budgeting: der Satz „Am PC sind beim Start alle Abschnitte und Gruppen offen, am Handy nur „Ausgaben“ …“
      beschreibt den neuen Start und den Schalter. Styleguide-Zeile **Report** nennt den Schalter.
- [ ] Bei 412 px und am PC bricht der Kopf mit dem Knopf nicht unschön um und der Knopf wirkt neben Zeitraum und
      Kategorien nicht laut. [human-eye]

## Notes
- Keine Skizze; Form des Knopfs vom Conductor gesetzt, deshalb Punkt (b) in der Prüfliste nach dem Lauf.
- Heutiges Modell: `Toggled: Set<Fold>` kehrt den Startstand um. Für den Schalter braucht es einen Stand „alle Gruppen
  auf/zu“ plus Abweichungen je Gruppe; wie, entscheidet der Worker. Kein Server, kein Shared-Typ betroffen.
- Kein Pflichtfeld in `src/Shared/`, also keine Fixture-Falle mit Fable.Remoting.

## Outcome

Der Report „Einnahmen und Ausgaben“ beginnt am PC wie am Handy mit „Einnahmen“ zu (Kopfzeile mit Summe), „Ausgaben“ offen und jeder Gruppe zu (Zeile mit Summe). Im Kopf steht auf beiden Geräten der Schalter für alle Gruppen.

Wichtige Dateien:
- `src/Client/Components/Reports/Types.fs`: neuer Stand `Folds = { AllGroups; Toggled }` (ersetzt das Feld `Toggled` im Modell durch `Folds`), `initialFolds`, `openByDefault` ohne Gerät (Einnahmen zu, Ausgaben offen, Gruppe nach dem Schalter), `isOpen`, `toggleFold`, `setAllGroups` (setzt den Schalter, verwirft einzelne Tipps auf Gruppen, „Aufklappen“ öffnet einen zugeklappten Abschnitt „Ausgaben“), `allGroupsOpen` (alle gezeigten Gruppen offen und „Ausgaben“ offen; ohne gelesenen Report gilt der Schalter), `groupsToggleText`, `shownGroupNames` (Gruppen nach dem Kategorienfilter). Neue Nachricht `SetAllGroups of opened: bool`. `tableRows` nimmt `Folds` statt `Set<Fold>`.
- `src/Client/Components/Reports/State.fs`: `ToggleFold` und `SetAllGroups`.
- `src/Client/Components/Reports/View.fs`: Schalter im Kopf, am PC in der Reihe hinter dem Kategorien-Knopf, am Handy rechts neben dem Kategorien-Knopf (der Knopf wird schmaler, der Kopf nicht höher).
- `src/Client/DesignSystem/Report.fs`: neue Variante `groupsToggle` (leiser Textknopf wie `Button.quietText`, 12 px `text-secondary`, bricht nicht um, `aria-expanded` nach dem Stand, am Handy 48 × 48 px). `Button.quietText` trägt kein `aria-expanded`, deshalb die Variante. Eintrag in der Styleguide-Zeile **Report** (`standards/frontend/styleguide.md`) und Beispiel auf `/styleguide` (Karte „Report“).

Tests:
- `src/Tests/ReportsClientTests.fs`: Start für `desktop` true und false über `tableRows` (Einnahmen zu mit Summe, Ausgaben offen, nur Gruppenzeilen mit Summe), ein Tipp kehrt nur einen Teil um, Schalter auf und zu (öffnet auch „Ausgaben“, Zuklappen lässt den Abschnitt offen, „Einnahmen“ bleibt), Text nach einzelnem Auf- und Zuklappen, eine Gruppe aus einem anderen Zeitraum folgt dem Schalter, Betreten setzt `initialFolds`. Bestehende Fälle, die am PC offene Gruppen annahmen, nutzen den Stand `allOpen`; ebenso `src/Tests/ReportsDrillClientTests.fs`.
- `scripts/reports.test.mjs`: neuer `[flow:report-gruppen]` bei 412 px mit Touch (Tab vom Kategorien-Knopf auf den Schalter, Enter klappt alle Gruppen auf, `aria-expanded`, Text, Enter klappt sie zu, „Ausgaben“ bleibt offen), Zeile in `FLOWS` (`scripts/browser-usage.mjs`). `[flow:report]` klappt „Wohnen“ jetzt auf und wieder zu, `[flow:report-buchungen]` klappt vorher „Alltag“ auf.
- `scripts/layout-states.mjs`: Zustand `reports` am PC drückt den Schalter (ganze Tabelle unter dem Popover), beide Breiten messen den Kopf mit dem Schalter; `reports-buchungen` klappt am PC „Alltag“ auf. Kein neuer Zustand. `scripts/key-invariants.mjs` (T10 „Reports: Buchungen“) klappt in `ready` „Alltag“ auf.

Belege: `./verify.sh` VERIFY: PASS (dotnet 6970 grün, node 460 grün; Log `/private/tmp/claude-501/s/864010876574/scratchpad/ys1w7/verify.log`). `npm run test:sweeps` ohne `--test-name-pattern`: 56 Tests, 56 grün, 0 rot (Log `/private/tmp/claude-501/s/864010876574/scratchpad/ys1w7/sweeps.log`). `npm run check:readme-delta -- --bc budgeting --delta /private/tmp/claude-501/s/864010876574/scratchpad/ys1w7-delta.json` Exit 0, „Ganz nachlesen: keine Einträge“.

Screenshots (gemockte Daten wie im Zustand `reports`) für die Prüfliste (Punkt (b), Form des Knopfs vom Conductor gesetzt):
- Handy 412 px beim Start: `/private/tmp/claude-501/s/864010876574/scratchpad/ys1w7/reports-handy-412-start.png`
- Handy 412 px nach „Alle Gruppen aufklappen“: `/private/tmp/claude-501/s/864010876574/scratchpad/ys1w7/reports-handy-412-aufgeklappt.png`
- PC 1440 px beim Start: `/private/tmp/claude-501/s/864010876574/scratchpad/ys1w7/reports-pc-1440-start.png`
- PC 1440 px nach „Alle Gruppen aufklappen“: `/private/tmp/claude-501/s/864010876574/scratchpad/ys1w7/reports-pc-1440-aufgeklappt.png`

Vom Worker entschieden: Lage am Handy rechts neben dem Kategorien-Knopf (statt einer eigenen Zeile darunter), damit der Kopf nicht höher wird; am PC hinter dem Kategorien-Knopf in derselben Reihe. Kriterium [human-eye] (wirkt der Knopf leise genug, bricht der Kopf nicht unschön um) bleibt Romans Blick.
