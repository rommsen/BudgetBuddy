---
id: ynab-sync-hvgyk
title: "Ohne YNAB verschwindet YNAB aus der Oberfläche: Texte, Knöpfe, Einstellungen und Hinweise (Etappe 4 Punkt 7)"
status: backlog
type: feature
context: ynab-sync
created: 2026-12-10
completed:
depends_on: [ynab-sync-t62zr, ynab-sync-f21nv, ledger-k2p9w]
blocks: []
tags: [etappe-4, ohne-ynab, client, microcopy]
related_adrs: [0106]
related_research: []
prior_art: []
---

## Why
Roman (2026-12-10): mit dem Schalter `ynab-sync-t62zr` verschwinden alle sichtbaren YNAB-Texte sofort, der Code
erst danach.

## What
Bei „ohne YNAB“ zeigt BB nichts mehr zu YNAB, grob nach der Bestandsaufnahme vom 2026-12-10:
- Kassenbuch: „Noch nicht in YNAB“, „… nicht in YNAB“ (Kategorie, Flag, Memo, Payee, Betrag), „Spiegeln“
  (Ledger/View.fs, Types.fs). „in YNAB gelöscht“ ist mit `ledger-k2p9w` schon nach Ursache benannt.
- Budget: „Targets nach YNAB schreiben“ (Budget/View.fs um 169), Hinweise „Vortrag BB: x, YNAB: y“ und
  „Kassenbuch: x, YNAB: y“, TargetEdit.fs, „Name wird nach YNAB übertragen“ (CategoriesView.fs um 339, 355).
- Übersicht: „X noch nicht in YNAB“ (Overview/Types.fs).
- Einstellungen: Token, Budget, Import- und Quick-Add-Konto als YNAB-Konto, Verbindungstest; Karte ING „nach
  <YNAB-Konto>“ und Feld „YNAB-Konto“ der Importkonten (dazu `banking-import-q3v8k`, Kontowahl am Handy als Sheet).

## Acceptance criteria
- [ ] To be defined during refinement.

## Notes
Beim Verfeinern eine vollständige Liste per Suche nach „YNAB“ in `src/Client` und in den Nutzersätzen des Servers.
Ob die Kontowahl der Importkonten (q3v8k) hier aufgeht, entscheidet die Verfeinerung.
