---
id: budgeting-baw01
title: Leiste Monatserster zeigt bei Minus in Zu verteilen den Betrag rot mit „ausgleichen“ und öffnet das Sheet „Minus ausgleichen“
status: done
type: bug
context: budgeting
created: 2026-12-05
completed:
depends_on: [design-system-001]
blocks: []
tags: [budget, monatserster, ausgleichen]
related_adrs: [0104]
related_research: []
prior_art: [budgeting-m3x7f, budgeting-q8m4z]
---

## Why
Ist Zu verteilen negativ, zeigt Feld 4 „verteilen“ der Leiste Monatserster ein ✓, als wäre nichts zu tun
(budgeting-m3x7f, `monthStartFields` in `src/Client/Components/Budget/MonthStart.fs`). Roman (Prüfliste
f30-monatserster, 2026-12-05): „Ausgleichen“.

## What
Entschieden (Roman, 2026-12-05):

- **Anzeige bei Minus:** Feld 4 zeigt den Betrag (`fieldAmountText`, ohne €, etwa „-182,90“) in Rot und die
  Bezeichnung „ausgleichen“. Die Kachel hat eine rote Kante wie `Button.alertFigure` im Kopf (`bg-error/10`, Rand
  `border-error`, beim Darüberfahren `bg-error/20`). Dafür bekommt `Button.tile` einen vierten Zustand, etwa
  `TileAlert`, und `FieldState` einen passenden, etwa `FieldAlert`. Der Zustand steht in `/styleguide` und in der
  Zeile `tile` im Styleguide §5. Bei 0 bleibt „✓“ (erledigt), bei Plus bleibt der Betrag wie heute.
- **Wirkung:** Ein Tipp öffnet das Sheet „Minus ausgleichen“ wie der Kopf-Knopf (`OpenBalance`, budgeting-q8m4z).
  Gilt in jedem Monat, in dem die Leiste steht (laufend und kommend; im vergangenen steht sie nie). Während eines
  Monatswechsels tut der Tipp nichts, wie `openBalance`. `fieldMsg` hängt heute nur am Feld. Es braucht dafür den
  Zustand oder Zu verteilen, etwa `fieldMsg panel (f: MonthStartFieldView)`.
- **Screenreader:** Bei Minus nennt `AriaLabel` den Betrag mit Aufforderung wie der Kopf-Knopf („Zu verteilen
  -182,90 €, ausgleichen“).
- **Die Leiste steht weiter nach der alten Regel:** Ein Minus blendet sie nicht von selbst ein. `anyFieldOpen` zählt
  weiter nur die Felder 1 bis 3 (Roman: „Regel bleibt“). Das Minus zeigen schon der Kopf-Knopf und der Eintrag in
  „Zu tun“.
- Aktiv (Teal-Rand) wird Feld 4 nie. Solange das Sheet offen ist, bleibt es rot.

Abweichung von der Skizze zu budgeting-m3x7f: Dort ist „verteilen“ nur Anzeige und zeigt bei 0 oder darunter ✓.
Grund ist Romans Entscheidung vom 2026-12-05.

## Acceptance criteria
- [ ] `monthStartFields` mit Zu verteilen < 0: Feld 4 hat den Wert `fieldAmountText` des Betrags, die Bezeichnung
      „ausgleichen“, den neuen Alarmzustand und ein `AriaLabel` mit Betrag und „ausgleichen“. Bei 0 erledigt mit „✓“,
      bei Plus offen mit Betrag (Tests in `src/Tests/MonthStartClientTests.fs`).
- [ ] Der Tipp auf Feld 4 bei Minus öffnet das Sheet „Minus ausgleichen“ (dasselbe Ergebnis wie `OpenBalance`), am
      Handy und am PC. Bei Plus oder 0 setzt er weiter den Filter Alle (Test über das echte `update`).
- [ ] `anyFieldOpen` ändert sich nicht: Ein Minus allein blendet die Leiste im laufenden Monat nicht ein (Test).
- [ ] `Button.tile` hat den Alarmzustand. `/styleguide` zeigt ihn neben offen, erledigt und aktiv. Die Zeile `tile` im
      Styleguide §5 nennt ihn mit Verwendung.
- [ ] Der Layout-Sweep (`scripts/layout-states.mjs`) hat einen Zustand Leiste Monatserster mit Minus bei 390 px und
      1440 px. Die vier Felder bleiben in einer Zeile, nichts wird abgeschnitten, auch mit fünfstelligem Minus.
- [ ] Prüfliste: Punkt nach (a) mit Screenshot der Leiste mit Minus am Handy und am PC. [human-eye]
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
`Button.alertFigure` und `Button.tile` liegen in `src/Client/DesignSystem/Button.fs`. Die Farben kommen aus den
vorhandenen Tokens. Neue Werte nicht erfinden (`.claude/rules/design-tokens.md`).

## Outcome

Feld 4 „verteilen“ der Leiste Monatserster zeigt bei Zu verteilen im Minus den Betrag ohne € in Rot (`fieldAmountText`, etwa „-182,90“) mit der Bezeichnung „ausgleichen“ im neuen Alarmzustand. Ein Tipp öffnet das Sheet „Minus ausgleichen“ (`OpenBalance`), am Handy und am PC, im laufenden und im kommenden Monat; während eines Monatswechsels tut er nichts (`openBalance`). Bei 0 bleibt „✓“ (erledigt), bei Plus der Betrag mit Filter Alle. `anyFieldOpen` ist unverändert: ein Minus allein blendet die Leiste nicht ein.

Dateien:
- `src/Client/Components/Budget/MonthStart.fs`: `FieldState.FieldAlert`; `monthStartFields` baut Feld 4 bei Minus mit Betrag, „ausgleichen“, `FieldAlert` und `AriaLabel` aus `Balance.toBeBudgetedButtonLabel` („Zu verteilen -182,90 €, ausgleichen“, derselbe Text wie der Kopf-Knopf). `fieldMsg panel (f: MonthStartFieldView)` nimmt jetzt das Feld samt Zustand: `DistributeField, FieldAlert -> OpenBalance`.
- `src/Client/DesignSystem/Button.fs`: `TileState.TileAlert` (`border-error bg-error/10 text-error hover:bg-error/20`, `data-state="alert"`). Das Hover `bg-surface-hover` steht jetzt je Zustand in `tileStateClass` statt in der Grundklasse, damit Alarm sein eigenes Hover hat; für offen, erledigt und aktiv ändert sich nichts.
- `src/Client/Components/Budget/MonthView.fs`: `tileState` bildet `FieldAlert` auf `TileAlert` ab, `fieldMsg` bekommt das Feld.
- `src/Client/Components/Styleguide/View.fs`: vierte Kachel `styleguide-tile-alert` („-182,90“, „ausgleichen“) neben offen, erledigt und aktiv, Raster auf vier Spalten, Notiz ergänzt.
- `standards/frontend/styleguide.md` §5, Zeile `tile`: Zustand Alarm mit Verwendung.
- `scripts/layout-states.mjs`: Zustand `budget-monatserster-minus` (fünfstelliges Minus „-12.345,67“ aus dem vorhandenen Mock, wartet auf `data-state="alert"`, `oneRow` über die vier Felder).
- `src/Tests/MonthStartClientTests.fs`: Feld 4 bei Plus, 0 und Minus (ganzer Record, laufend und kommend, fünfstellig); `fieldMsg` je Zustand; Tipp durch das echte `update` ergibt dasselbe Modell wie `OpenBalance` (panel true und false, laufend und kommend); Plus und 0 setzen Filter Alle ohne Sheet; Monatswechsel öffnet nichts; Minus allein blendet die Leiste nicht ein.

Regressionstest rot vor dem Fix: Mit zurückgedrehtem Verhalten in `MonthStart.fs` (Feld 4 bei Minus erledigt, Tipp nur Filter Alle) scheiterten 3 Tests: „Verteilen zeigt Zu verteilen bei Plus, erledigt bei 0, bei Minus den Betrag mit ausgleichen“, „Jedes Feld schickt seine Nachricht …“ und „Verteilen bei Minus öffnet das Sheet Minus ausgleichen wie der Kopf …“. Danach wiederhergestellt, alle 37 grün.

Gate: `./verify.sh` im Worktree `VERIFY: PASS` (dotnet 6136 grün, node 451 grün, guard:classes, guard:tokens), im ersten Lauf, ohne Neustart.

Abweichung von der Task: Der Sweep-Zustand läuft bei 412 px und 1440 px (`HANDY_WIDTH`, `PC_WIDTH`) statt 390 und 1440 px. Grund: der Sweep läuft seit 2026-11-20 nur noch bei 412 und 1440 px (Entscheidung Roman). Einzellauf des Zustands über `runState`: keine Verletzung bei beiden Breiten, die vier Felder stehen in einer Zeile, „-12.345,67“ wird nicht abgeschnitten.

README-Delta: `npm run check:readme-delta -- --bc budgeting --delta <datei>` Exit 0, „Ganz nachlesen: keine Einträge“. Ersetzt sind die Bullets „Leiste Monatserster“ (der alte Satz „nur Anzeige … ✓ bei 0 oder darunter“) und „Ausgleichen“ (dritter Weg hinein).

Für die design-system-README (vom Conductor einzutragen, fremder BC): „`Button.tile` hat vier Zustände: offen, erledigt, aktiv (Rand im Akzent) und Alarm (`TileAlert`: rote Kante auf `bg-error/10`, Wert in `text-error`, beim Darüberfahren `bg-error/20` wie `alertFigure`; Feld verteilen der Leiste Monatserster bei Zu verteilen im Minus, budgeting-baw01).“

### Prüfliste

(a) Sichtprüfung: Route `/budget`, Handy 412 px und PC 1440 px. Bedingung: Zu verteilen im Minus und die Leiste Monatserster steht (von selbst nur, wenn Felder 1 bis 3 offen sind, sonst über den Kopfknopf Monatserster). Zu sehen: Feld 4 mit rotem Betrag ohne €, darunter „ausgleichen“ gedämpft, rote Kante auf rot getöntem Grund wie der Kopf-Knopf; ein Tipp öffnet „Minus ausgleichen“. Frage zum Eindruck: wirkt die rote Kachel neben dem roten Kopf-Knopf doppelt laut?
Screenshots (Mock, fünfstelliges Minus):
- /private/tmp/claude-501/s/738755980063/scratchpad/baw01/leiste-minus-412.png
- /private/tmp/claude-501/s/738755980063/scratchpad/baw01/leiste-minus-1440.png
- /private/tmp/claude-501/s/738755980063/scratchpad/baw01/seite-minus-412.png
- /private/tmp/claude-501/s/738755980063/scratchpad/baw01/seite-minus-1440.png
- nach dem Tipp: /private/tmp/claude-501/s/738755980063/scratchpad/baw01/nach-tipp-412.png, /private/tmp/claude-501/s/738755980063/scratchpad/baw01/nach-tipp-1440.png
- `/styleguide`: /private/tmp/claude-501/s/738755980063/scratchpad/baw01/styleguide-kachel.png

(b) Vom Worker entschieden, weil die Task es offen ließ:
- Name der Zustände: `FieldAlert` und `TileAlert` (Task: „etwa“). Vorher drei Zustände, nachher vier. Grund: die Task schlug die Namen vor, `data-state="alert"` passt zu den übrigen.
- Klassen: `border-error bg-error/10 text-error hover:bg-error/20`, aus den Tokens `Borders.error`, `Backgrounds.errorSubtle`, `Colors.error` wie `alertFigure`. Die Bezeichnung „ausgleichen“ bleibt gedämpft (`text-secondary`), nur der Wert ist rot. Grund: Task nennt „den Betrag in Rot“; die Bezeichnung ist in allen Kacheln gedämpft.
- Raster der Kacheln in `/styleguide` von drei auf vier Spalten, damit die vier Zustände in einer Zeile stehen.

Kann-Sammlung budgeting: keine neue Zeile.
