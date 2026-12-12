---
id: banking-import-q3v8k
title: "Kontowahl „YNAB-Konto“ der Importkonten am Handy als Sheet statt Dropdown"
status: backlog
type: feature
context: banking-import
created: 2026-12-09
completed:
depends_on: []
blocks: []
tags: [handy, einstellungen, ing, design-system]
related_adrs: []
related_research: []
prior_art: [banking-import-n4z2a, ledger-d9z3n]
---

## Why
Roman hat am 09.12. in der Prüfliste (Punkt `f03-kontowahl-handy`) „Sheet“ gewählt. In „Konten für den Import“ der
Karte ING ist die Wahl des YNAB-Kontos am Handy heute ein Dropdown (`Input.searchableSelectWithTrailing`, so stand es
in banking-import-n4z2a). Der Styleguide will für eine Kontowahl am Handy ein Sheet mit großen Zeilen, wie das Sheet
„Konto“ im Kassenbuch (§7.5, §7.15).

## What
Am Handy (unter 768 px) öffnet das Feld „YNAB-Konto“ je Importkonto ein Sheet mit den Konten samt Saldo, wie die
Kontowahl im Kassenbuch. Am PC bleibt die heutige Auswahl, außer die Verfeinerung entscheidet anders.

## Acceptance criteria
- [ ] Noch zu verfeinern.

## Notes
- Review-Lauf 2026-12-12 (ynab-sync-hvgyk, review-design): Die neue Karte „Konten“ in den Einstellungen (ohne YNAB) hat zwei weitere native Selects für Konten („Konto für den Comdirect-Import“, „Konto für Neue Buchung“); im selben Schritt als Sheet mitnehmen, damit nicht zwei Muster bleiben (Styleguide §5).
- Offen beim Verfeinern: Wiederverwendung des Sheets „Konto“ aus dem Kassenbuch oder eine DS-Variante; was mit
  „Alle Konten“ und dem eigenen Konto passiert (hier nicht wählbar); Tastatur bleibt offen beim Wechsel aus einem
  Textfeld der Karte (CLAUDE.md, Galaxy bei 412 px).
- Quelle: Prüfliste `f03-kontowahl-handy`, Review banking-import-n4z2a (review-design).
