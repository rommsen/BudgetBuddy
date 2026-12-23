---
id: banking-import-q3v8k
title: "Kontowahl in den Einstellungen am Handy als Sheet statt Dropdown"
status: backlog
type: feature
context: banking-import
created: 2026-12-09
completed:
depends_on: []
blocks: []
tags: [handy, einstellungen, design-system]
related_adrs: []
related_research: []
prior_art: [banking-import-n4z2a, ledger-d9z3n]
---

## Why
Roman hat am 2026-12-09 in der Prüfliste (Punkt `f03-kontowahl-handy`) „Sheet“ gewählt. Der Styleguide verlangt es für eine Kontowahl am Handy (§7.5).

## What
Drei Felder in `Components/Settings/View.fs` öffnen unter 768 px ein Sheet mit Konten und Saldo wie im Kassenbuch (`Money.accountChoiceRow` im `BottomSheet`, ohne „Alle im Budget“):
- „Konto für den Comdirect-Import“ und „Konto für Neue Buchung“ (Karte „Konten“, heute native Selects),
- „Konto“ je ING-Importkonto (heute Ausklappfeld mit Suche).

Am PC bleibt die heutige Auswahl.

## Acceptance criteria
- [ ] Alle drei Felder öffnen am Handy dasselbe Sheet, die Wahl schließt es und steht im Feld.
- [ ] Ist das gespeicherte Konto geschlossen, steht es mit „(geschlossen)“ da statt „Konto wählen“.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`, Sweeps einmal am Endstand.

## Notes
Frage an Roman (2026-12-23): Diese Felder stellt man bei der Einrichtung einmal ein. Vorschlag des Conductors: streichen. Bis zu seiner Antwort bleibt die Task liegen.
