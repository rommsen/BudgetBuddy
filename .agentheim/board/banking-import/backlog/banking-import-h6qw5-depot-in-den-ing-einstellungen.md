---
id: banking-import-h6qw5
title: "Depot in der Karte ING der Einstellungen wählen: Block „Depots“ mit den Depots aus der Kontenliste, Depotnummer maskiert"
status: backlog
type: feature
context: banking-import
created: 2026-12-18
completed:
depends_on: [design-system-001-styleguide, ledger-zjh7n]
blocks: []
tags: [einstellungen, ing, depot, frontend, skizze]
related_adrs: [0117, 0016]
related_research: [depots-neben-budget-2026-12-18, consors-depot-und-kursquellen-2026-12-18]
prior_art: [ledger-d3p7v]
---

## Why
Roman wählt das Direkt-Depot, nicht die Junior-Depots (ADR 0117 Punkt 3).

## What
`IngBankAccount.HoldingsAllowed` (aus HKWPD in der UPD), Tabelle `ing_depots` mit Depotnummer und Verweis auf das Depot aus `ledger-zjh7n`. Block „Depots“ in der Karte ING, höchstens drei, vorbelegt ohne Häkchen. `ingIsSetUpWith` gilt mit Importkonto oder Depot.

## Acceptance criteria
- [ ] Skizze je Ansicht unter `design/skizzen/banking-import-h6qw5/` (Handy 412 px und PC), von Roman freigegeben. [human-eye]
- [ ] `npm run skizze:vergleich -- banking-import-h6qw5` endet mit Exit 0, Abweichungen nur die genannten.
- [ ] Jedes sichtbare Element der freigegebenen Skizze steht als Kriterium in dieser Task (beim Verfeinern nach der Freigabe nachgetragen).
- [ ] Die Depotnummer geht nur maskiert an den Client.
- [ ] Fixtures in `scripts/*.test.mjs` im selben Schritt mitgezogen.
- [ ] Eingaben mit Touch bei 412 px geprüft. [human-eye]
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0117 (Depots als Wertpapierkonten), Spike `ledger-d3p7v`. Keine echten Bestände, ISINs, Depotnummern oder Beträge in Code, Tests, Fixtures oder Doku (Repo öffentlich).

Review-Lauf 2026-12-20 (ledger-zjh7n, review-backend): `Ledger.CommandHandlers.setUpDepot` gibt den Server-Typ `Ledger.Depot.Depot` mit ungekürzter Depotnummer zurück. Über Remoting geht nur eine View mit maskierter Nummer („····<letzte vier>“), nie der Server-Typ; der Endpoint bringt einen Test mit, dass die volle Depotnummer den Client nicht erreicht (Security-Falle, Repo öffentlich), und eine Zeile in der Endpoint-Negativtabelle.
