---
id: ledger-zjh7n
title: "Depot einrichten und Positionen zuordnen: Depot als Zustand mit seinen Wertpapierkonten, Zuordnung ISIN zu Konto, Auffangkonto für unbekannte ISIN, Position umhängen"
status: backlog
type: feature
context: ledger
created: 2026-12-18
completed:
depends_on: [ledger-fb961, ledger-r1w23, budgeting-wbvzn]
blocks: []
tags: [kassenbuch, depot, wertpapierkonto, zuordnung, backend]
related_adrs: [0117, 0016]
related_research: [depots-neben-budget-2026-12-18, consors-depot-und-kursquellen-2026-12-18]
prior_art: [ledger-d3p7v]
---

## Why
Ein Bank-Depot speist zwei Konten; welche ISIN zum Budget gehört, entscheidet Roman (ADR 0117 Punkt 2 und 3).

## What
Zustand Depot (Bank, Depotnummer maskiert, Name), seine Wertpapierkonten (BB-eigen, Anfangssaldo 0, Budget-Achse) und genau ein Auffangkonto außerhalb des Budgets. Zuordnung ISIN→Konto; eine unbekannte ISIN kommt ins Auffangkonto mit Marke „neu“. Befehl „Position umhängen“: mit Bestand schreibt er einen Übertrag zwischen den Konten in Höhe des letzten Positionswerts, ohne Bestand nur Zustand. Die Oberfläche zum Umhängen kommt mit `ledger-qj7tk`.

## Acceptance criteria
- [ ] Invarianten getestet: eine ISIN gehört genau einem Konto, genau ein Auffangkonto je Depot, alle Konten eines Depots gehören derselben Bank.
- [ ] Umhängen mit Bestand erzeugt ein Übertragspaar mit Budget-Wirkung nach `budgeting-wbvzn`, ohne Bestand nur Zustand.
- [ ] Die Validierung an der API-Grenze sammelt alle Fehler.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0117 (Depots als Wertpapierkonten), Spike `ledger-d3p7v`. Keine echten Bestände, ISINs, Depotnummern oder Beträge in Code, Tests, Fixtures oder Doku (Repo öffentlich).

Offene Frage (Roman 2026-12-19: später entscheiden): Käufe ins Direkt-Depot (außerhalb des Budgets) brauchen einen Übertrag mit Kategorie (ADR 0117 Punkt 8); das gibt es weder im Befehl noch in der Oberfläche, und keine Task baut es. Vor dem Bau von Käufen als Übertrag entscheiden, ob dafür eine eigene Task mit Skizze entsteht.
