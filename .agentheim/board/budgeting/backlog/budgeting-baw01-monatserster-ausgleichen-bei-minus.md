---
id: budgeting-baw01
title: Leiste Monatserster zeigt bei Minus in Zu verteilen den Betrag rot mit „ausgleichen“ und öffnet das Sheet „Minus ausgleichen“
status: backlog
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
