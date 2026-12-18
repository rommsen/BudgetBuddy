---
id: ledger-xk67j
title: "Vermögen gesamt und Verlauf: Summe aller Konten getrennt nach im Budget und außerhalb, Verlauf je Monatsende aus Kontoständen und Depotbeständen"
status: backlog
type: feature
context: ledger
created: 2026-12-18
completed:
depends_on: [design-system-001-styleguide, ledger-nwd34]
blocks: []
tags: [vermoegen, net-worth, verlauf, frontend, skizze]
related_adrs: [0117, 0016]
related_research: [depots-neben-budget-2026-12-18, consors-depot-und-kursquellen-2026-12-18]
prior_art: [ledger-d3p7v]
---

## Why
Roman will das Vermögen auf einen Blick und seinen Verlauf über die Zeit (ADR 0117, Fahrplan „Net Worth“).

## What
Lesesicht Vermögen: Summe aller Konten, getrennt nach im Budget und außerhalb, je Konto mit Stand. Verlauf je Monatsende aus Kontoständen (Buchungen) und Depotbeständen (Schnappschüsse). Den Ort (eigene Seite, Tab in Reports oder Übersicht) entscheidet die Skizze; ein neuer Ort der Navigation braucht nach ADR 0116 ein ADR.

## Acceptance criteria
- [ ] Skizze je Ansicht unter `design/skizzen/ledger-xk67j/` (Handy 412 px und PC), von Roman freigegeben. [human-eye]
- [ ] `npm run skizze:vergleich -- ledger-xk67j` endet mit Exit 0, Abweichungen nur die genannten.
- [ ] Jedes sichtbare Element der freigegebenen Skizze steht als Kriterium in dieser Task (beim Verfeinern nach der Freigabe nachgetragen).
- [ ] Lesesicht ohne N+1, die Rechnung als reine Funktion getestet.
- [ ] Monate vor dem ersten Depotbestand zeigen keinen Depotwert und sind gekennzeichnet.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0117 (Depots als Wertpapierkonten), Spike `ledger-d3p7v`. Keine echten Bestände, ISINs, Depotnummern oder Beträge in Code, Tests, Fixtures oder Doku (Repo öffentlich).
