---
id: ADR-0116
title: Steckbriefe als eigener Kontext factsheets und fünfter Ort der Navigation
scope: global
status: accepted
date: 2026-12-14
supersedes: []
superseded_by: []
related_tasks: []
related_adrs: [0115, 0111, 0087, 0086, 0083, 0068]
related_research: []
---
# ADR-0116: Steckbriefe als eigener Kontext factsheets und fünfter Ort der Navigation

## Context
Roman will an einem Ort sehen, welche Verträge und Finanzdinge er hat (Anbieter, Vertragsnummer, Laufzeit,
Kündigungsfrist, Portal). Heute liegen die Angaben verstreut in Anbieterportalen und bei Check24. Der Brainstorm
begann als eigenes Projekt „ContractBuddy“ und endete am 2026-12-14 bei BudgetBuddy: Die Kategorien sind fast 1:1 die
Verträge (die Gruppen „Versicherungen“ und „Medien + Software“ bestehen praktisch nur aus Verträgen), und das Target
trägt Kosten und Zahlungsrhythmus schon. Eine eigene App müsste Kategorien, Targets und Buchungen spiegeln.

ADR 0115 Punkt 3 verlangt für einen fünften Ort der Navigation eine neue ADR.

## Decision
1. **Steckbriefe gehören zu BB**, als eigener Bounded Context `factsheets`. Er besitzt nur den Steckbrief. Kategorie
   und Target liest er aus `budgeting` (BBs Kategorienliste, ADR 0111), Buchungen aus `ledger`. Er schreibt in keinen
   der beiden.
2. **Der Anker ist die Kategorie**, nicht die Buchung. Eine Kategorie kann mehrere Steckbriefe tragen, jeder mit
   eigenem Zustand (läuft, gekündigt, beendet). Der Normalfall ist einer.
3. **Kosten und Rhythmus kommen aus dem Target** der Kategorie. Der Steckbrief pflegt sie nicht ein zweites Mal.
4. **Steckbriefe ist der fünfte Ort der Navigation**, nach Übersicht, Kassenbuch, Budget und Reports. Route, Symbol
   und Beschriftung legt die Skizze der Seite fest. Ein sechster Ort braucht wieder eine ADR.
5. **Ein Steckbrief ist Zustand, kein Ereignis** (ADR 0083): Er beschreibt einen Vertrag und bewegt kein Geld.
6. **Sprache:** „Vertrag“ meint die Fachseite (der Handyvertrag). Für Absprachen zwischen Diensten heißt es
   „Schnittstelle“. Im Code ist „Vertrag“ für JSON-Verträge belegt, der Kontext heißt deshalb nicht `contracts`.

## Consequences
### Positive
- Keine zweite App, die Kategorien, Targets und Buchungen spiegelt.
- Die Liste „Kategorien ohne Steckbrief“ ersetzt eine Erkennung wiederkehrender Abbuchungen.

### Negative
- Die Leiste unten am Handy hat fünf Einträge, bei 412 px rund 82 px je Spalte. Die Beschriftung „Steckbriefe“ ist
  lang und muss in der Skizze geprüft werden.
- Dinge ohne Kategorie (Depots, Hauskredit) passen erst, wenn der Anker auch fehlen darf.
- Im Sammeltopf mit mehreren Steckbriefen gibt es keinen Betrag je Steckbrief (offene Frage in der Vision).

### Neutral
- Styleguide §7.4 („Vier Orte und Navigation“) wird mit der Task nachgezogen, die den Ort baut.
- `factsheets` liest zwei Kontexte, bekommt aber keinen eigenen Stack und keine eigene Datenbank.
- Eine Abfrage durch Bob wäre der erste Leseweg unter `/bot/` und braucht eine eigene Entscheidung neben ADR 0068.

## Alternatives considered
- **Eigenes Projekt „ContractBuddy“**: müsste Kategorien, Targets und Buchungen spiegeln.
- **Felder an der Kategorie in `budgeting`**: trägt weder mehrere Steckbriefe je Kategorie noch den Anbieterwechsel
  mit erhaltenem alten Vertrag, und es mischt Vertragsdaten in den Kern des Budgets.
- **Unterseite des Budgets** statt eigener Ort: Roman hat sich für die eigene Übersicht entschieden (2026-12-14).
- **Anker an der Buchung** mit Erkennung wiederkehrender Abbuchungen: unnötig, die Kategorien bilden die Verträge
  schon ab.

## References
ADR 0115 (Reports als vierter Ort), ADR 0111 (BB führt die Stammdaten), ADR 0083 (Ereignis oder Zustand),
Vision Revision 2026-12-14, `contexts/factsheets/README.md`.
