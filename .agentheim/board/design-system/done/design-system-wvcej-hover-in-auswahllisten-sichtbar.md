---
id: design-system-wvcej
title: "Hover und Tastaturmarkierung in den Auswahllisten am PC sichtbar machen (Kategorie, Payee, Mehrfachauswahl)"
status: done
type: bug
context: design-system
created: 2026-12-30
completed:
depends_on: [design-system-001]
blocks: []
tags: [design-system, hover]
related_adrs: []
related_research: []
prior_art: [design-system-r7e1m, design-system-gffps]
---

## Why
In der Kategorie-Auswahl am PC sieht man kaum, welche Zeile unter der Maus liegt: `surface-hover` (#1e1e3c) auf `surface-elevated`
(#1a1a36) hat 1,05:1 (an den Farbwerten gerechnet). Roman hat die nächsthellere Stufe am 2026-12-30 freigegeben (Prüfliste
`w18b-picker-hover`).

## What
Im Popover nutzen Hover und Pfeiltasten-Markierung `surface-hover-strong` (#2a2a50, 1,24:1), es gibt kein neues Token. Betroffen:
`CategoryPicker.rowClassFor`, `PayeePicker.rowClassFor` und die Zeilen in `FilterPopover.fs` (Mehrfachauswahl). Weitere Listen auf
`surface-elevated` prüft der Worker und nennt sie im OUTCOME. Hover auf Karten (`surface-card`) bleibt, wie es ist.

## Acceptance criteria
- [ ] Zeilen unter der Maus und per Pfeiltaste markierte Zeilen tragen in den drei Listen `surface-hover-strong`.
- [ ] Jeder Text auf einer markierten Zeile hat mindestens 4,5:1, auch gedämpfte Zusätze und Beträge.
- [ ] Der Styleguide (`standards/frontend/styleguide.md` und `/styleguide`) nennt die Stufe für Listen im Popover.
- [ ] Am PC erkennt man die Zeile unter der Maus sofort, ohne dass sie wie ausgewählt aussieht. [human-eye]

## Notes
`surface-hover-strong` trägt laut `styles.css` Text in `text-primary`. Gedämpfte Texte deshalb nachmessen und bei Bedarf eine Stufe heller setzen.

## Outcome

Die Zeile unter der Maus und die per Pfeiltaste markierte Zeile liegen in `CategoryPicker`, `PayeePicker` und `CategoryMultiSelect` auf `surface-hover-strong` (#2a2a50). Kein neues Token. Die Klassen kommen aus einer Stelle: `RowHover.popoverRow` in `src/Client/DesignSystem/Tokens.fs`. Maus und Pfeiltaste sehen gleich aus.

**Task und Code weichen an einer Stelle ab:** Die Zeilen in `FilterPopover.fs` sind das kleine Aktionsmenü (`menuItem`), heute nur in `/styleguide` zu sehen. Die Zeilen der Mehrfachauswahl stehen in `CategoryMultiSelect.fs`. Beide sind umgestellt.

**Kontrast je Text auf der markierten Zeile** (WCAG 2, aus den Tokenwerten; mindestens 4,5:1)

| Text | Token in Ruhe | auf #2a2a50 ohne Umsetzung | Token markiert | markiert |
|---|---|---|---|---|
| Name, positiver Betrag | `text-primary` | 11,15 | `text-primary` | 11,15 |
| 0,00 €, Zahl der Buchungen, „Payee entfernen“ | `text-muted` | 3,91 | `text-secondary` | 5,52 |
| Minusbetrag | `error` | 4,24 | `text-primary` | 11,15 |
| Haken der gewählten Zeile (Symbol) | `accent` | 7,62 | `accent` | 7,62 |
| Rand des leeren Kästchens (mindestens 3:1) | `border-strong` | 2,65 | `text-secondary` | 5,52 |

Fläche zum Hintergrund: 1,24:1 auf `surface-elevated` (vorher 1,05:1), 1,36:1 auf `surface-card`. Die Payee-Auswahl steht am PC im Dialog auf `surface-card`, dort galt vorher 1,15:1.

**Entschieden, weil die Task es offen ließ (Punkte für die Prüfliste):**
1. Ein Minusbetrag steht auf der markierten Zeile in `text-primary` statt in Rot, das Vorzeichen bleibt. Rot kommt dort nur auf 4,24:1, ein helleres Rot gibt es nicht als Token. Vorbild ist die Summe im Gruppenkopf des Budgets, die auch im Minus neutral ist. Bilder: `vorher-kategorie-maus-minus.png` und `kategorie-maus-minus.png`, die Zeile „Nebenkosten“ bleibt rot.
2. Die Mehrfachauswahl hatte gar kein Hover, nur die Markierung per Pfeiltaste. Weil sich nun die ganze Zeile hebt, schaltet auch ein Klick auf den Betrag oder die Lücke daneben (vorher nur Kästchen und Name), auch am Handy.
3. Die Zeilen der Mehrfachauswahl haben seitlich 8 px Innenabstand wie der Kategorie-Picker, sonst schnitte die Rundung das Kästchen an.

**Handy:** Dieselben Zeilen stehen im Sheet, dessen Fläche ebenfalls #1a1a36 ist. Tailwinds `hover:` gilt nur unter `@media (hover: hover)`; bei 412 px mit Touch ist das falsch, ein Tipp hinterlässt keine Fläche (am Kategorie-Sheet gemessen). Die Markierung per Pfeiltaste erscheint nur mit angeschlossener Tastatur, dann mit denselben Farben.

**Weitere Listen auf `surface-elevated`, nicht geändert** (Hover weiter `surface-hover`, 1,05:1):
- `Detail.fs`, Auswahl des Nutzers beim Fragen (`ask-menu`): Popover über der Auswahl-Leiste am PC, gerahmt auch im Detail
- `Report.periodOption`: Zeitraum-Menü der Reports, Popover am PC und Sheet
- `Report.categoryFilter`: Kategorienauswahl der Reports, Popover am PC und Sheet
- `Explanation.cause`: Ursachen der Überziehung im Budget-Kopf, Popover am PC und Sheet
- `Input.valueRow`: Filter-Sheet des Kassenbuchs, nur im Sheet
- `PickerParts.shortChoiceRow`: nur die gewählte Zeile steht auf `surface-elevated`, die Liste selbst auf `surface-card`
`Input.searchableSelect` hebt Zeilen in eigenem Ton (Akzent 10 %) und liegt auf `surface-input`. Kein eigenes Ticket, Zeile für die Kann-Sammlung design-system: „Hover in Zeitraum-Menü, Kategorienauswahl der Reports, Fragen-Menü und Erklärung zur Überziehung auf `surface-hover-strong` heben“.

**Styleguide:** `standards/frontend/styleguide.md` nennt die Stufe in §2 „Auswahl“ (eigene Tabellenzeile), im Absatz Kontrast und bei der Hover-Regel der Karten. `/styleguide` zeigt die Farbe unter „Backgrounds“ und in der Karte „Auswahl“ eine markierte Zeile mit Erklärung. Die Kommentare zu `--color-surface-hover-strong` in `styles.css` und `Tokens.fs` nennen den neuen Einsatz.

**Tests:**
- `src/Tests/FarbrollenTests.fs`: 7 Tests, vor dem Fix alle rot. Je Liste die Fläche für Maus und Pfeiltaste und gleiche Farbumsetzung auf beiden Wegen, dazu das Aktionsmenü.
- `scripts/contrast-guard.test.mjs`: 3 Tests. Sie lesen die Klassen aus `Tokens.fs` und prüfen Fläche mindestens 1,2:1, jeden Text 4,5:1, Rand 3:1. Die Gegenprobe zeigt, dass `surface-hover` und die Farben ohne Umsetzung durchfallen. Diese Tests entstanden zusammen mit den Tokens, der rote Zustand ist nur über die Gegenprobe belegt.
- `scripts/ledger-filter-bar.test.mjs`: `[layout]`, ein Klick auf Betrag, Name oder Kästchen schaltet genau einmal. Ohne den Klick-Handler rot.

**Gate:** `VERIFY: PASS` (dotnet 7682, node 599), Protokoll `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/design-system-wvcej.gate.log`, danach keine Datei geändert. Sweeps nicht gelaufen (gehören zum Endstand). README-Delta mit `check:readme-delta` geprüft, Exit 0.

**Bilder** in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/design-system-wvcej-shots/` (erfundene Daten, aus dem Kassenbuch mit gemockter API):
- Kategorie: `kategorie-maus-neben-gewaehlter.png`, `kategorie-maus-auf-gewaehlter.png`, `kategorie-pfeiltaste.png`, `kategorie-maus-minus.png`, `kategorie-maus-null.png`
- Mehrfachauswahl: `mehrfach-maus-neben-gewaehlter.png`, `mehrfach-pfeiltaste.png`, `mehrfach-maus-minus.png`, `mehrfach-maus-ohne-verfuegbar.png`
- Payee: `payee-maus.png`, `payee-pfeiltaste.png`, `payee-maus-entfernen.png`, `payee-markiert-neben-maus.png`. Diese Liste kennzeichnet keine gewählte Zeile, das letzte Bild zeigt deshalb Markierung und Maus auf zwei Zeilen zugleich.
- Vorher: `vorher-*.png`, Galerie: `styleguide-auswahl.png`

**Offen für Romans Blick** ([human-eye]): Erkennt man die Zeile unter der Maus sofort, ohne dass sie wie ausgewählt aussieht? In den Bildern trägt nur die gewählte Zeile den Haken im Akzent, die Zeile unter der Maus nur die Fläche.
