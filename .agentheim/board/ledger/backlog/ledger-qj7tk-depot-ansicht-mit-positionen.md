---
id: ledger-qj7tk
title: "Depot-Ansicht im Kassenbuch: Positionen eines Wertpapierkontos mit Stückzahl, Kurs und Kurszeitpunkt, Wert, Einstand, Gewinn oder Verlust, Marke „neu“ und Position umhängen"
status: backlog
type: feature
context: ledger
created: 2026-12-18
completed:
depends_on: [design-system-001-styleguide, banking-import-rrvwj, ledger-zjh7n, ledger-nwd34]
blocks: []
tags: [kassenbuch, depot, frontend, skizze]
related_adrs: [0117, 0016]
related_research: [depots-neben-budget-2026-12-18, consors-depot-und-kursquellen-2026-12-18]
prior_art: [ledger-d3p7v]
---

## Why
Roman will je Wertpapier Stückzahl, Kurs, Einstand und Gewinn oder Verlust sehen (ADR 0117 Punkt 7).

## What
Im Kassenbuch bei einem Wertpapierkonto die Positionen des letzten Depotbestands: Name, WKN, Stück, Kurs mit Kurszeitpunkt, Wert, Einstand, Gewinn oder Verlust absolut und in Prozent, Summe. Dazu Marke „neu“, der Dialog „Neues Papier im Depot“ (Budget-Geld oder Vermögen; Budget-Geld legt ein neues Konto im Budget an, ADR 0117 Nachtrag 2026-12-19) und der Hinweis „Kauf oder Verkauf nicht zugeordnet“ mit Sprung zur Buchung. Entscheidungen Roman 2026-12-19 zur Skizze: Kopf und Panel wie heute in BB („n durchgehen“ nur auf dem Tab Buchungen; Eingänge/Ausgaben, Zu prüfen, Ohne Kategorie, Gelöschte im Panel); ein nicht zugeordneter Kauf oder Verkauf zeigt eine echte Abweichung wie „weicht ab“ (`Card.bankDeviation`, Kursänderung als eigene Zeile), sonst bleibt die Lücke zwischen zwei Bewertungen neutral grau; die Seitenleiste trennt die Konten in „Budget“ und „Vermögen“ (gilt auf jeder Seite, „Alle im Budget“ summiert nur Budget-Konten, die Kontenwahl am Handy trennt genauso); ein Klick auf eine Position öffnet ihr Detail im Panel, am Handy als Sheet, mit „In ein neues Budget-Konto“ bzw. „Zurück ins Vermögen“.

## Acceptance criteria
- [ ] Skizze je Ansicht unter `design/skizzen/ledger-qj7tk/` (Handy 412 px und PC), von Roman freigegeben. [human-eye]
- [ ] `npm run skizze:vergleich -- ledger-qj7tk` endet mit Exit 0, Abweichungen nur die genannten.
- [ ] Jedes sichtbare Element der freigegebenen Skizze steht als Kriterium in dieser Task (beim Verfeinern nach der Freigabe nachgetragen).
- [ ] Ein Kurs älter als ein Handelstag ist sichtbar gekennzeichnet.
- [ ] Browser-Test mit Kennung im Namen.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0117 (Depots als Wertpapierkonten), Spike `ledger-d3p7v`. Keine echten Bestände, ISINs, Depotnummern oder Beträge in Code, Tests, Fixtures oder Doku (Repo öffentlich).
