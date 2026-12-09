---
id: ledger-j7ke3
title: "Kassenbuch zeigt bei gewähltem Konto den Bankvergleich im Kopf und am PC an der Kontozeile der Seitenleiste, Form nach freigegebener Skizze"
status: backlog
type: feature
context: ledger
created: 2026-12-09
completed:
depends_on: [ledger-bvw57]
blocks: []
tags: [etappe-4, abgleich, bankstand, client, skizze]
related_adrs: ["0114"]
related_research: []
prior_art: [ledger-cnaz3, ledger-d9z3n]
---

## Why
Etappe 4 Punkt 5 (ADR 0114 Punkt 5). Roman sieht nach jedem Abruf, ob ein Konto zur Bank passt.

## What
- Kassenbuch bei gewähltem Konto: im Kopf bestätigter Saldo, Bankstand mit Zeitpunkt, „noch nicht bei der Bank“; bei
  Differenz ungleich 0 die Differenz in der Warnfarbe des Styleguides.
- Am PC an der Kontozeile der Seitenleiste ein Hinweis bei Differenz.
- Form, Texte und Farben nach einer Skizze (claude.ai-Artifact), die Roman freigibt. Ohne Freigabe bleibt die Task im
  Backlog.

## Acceptance criteria
- [ ] Noch zu schärfen mit der Skizze: jedes sichtbare Element der Skizze wird ein Kriterium (CLAUDE.md, Ablauf).
- [ ] Seite neben der Skizze verglichen, Abweichungen nur die genannten, Screenshot-Vergleich im Outcome.

## Notes
- Skizze (Entwurf 2026-12-09, noch nicht freigegeben): https://claude.ai/artifact/DqkUoMViVBeHUhsUJZkFCS mit A (eine Zeile im
  Kopf), B (Block mit drei Zahlen) und C (Handy 412 px, Variante A). Vorlage für den Vergleich: Screenshots des heutigen
  Kassenbuchs (PC 1440, Handy 390) vom 2026-12-09.
- Wartet auf die Freigabe der Skizze. Der Conductor legt Skizze und Screenshot je Ansicht in den Scratchpad und gibt die Pfade mit.
