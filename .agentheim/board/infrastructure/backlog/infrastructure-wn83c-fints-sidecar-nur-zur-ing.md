---
id: infrastructure-wn83c
title: "Der FinTS-Sidecar erreicht ausgehend nur fints.ing.de, per Regel auf dem Host statt nur per fester URL im Code"
status: backlog
type: chore
context: infrastructure
created: 2026-11-22
completed:
depends_on: [infrastructure-kdrft]
blocks: []
tags: [fints, ing, netz, sicherheit]
related_adrs: [0102]
related_research: []
prior_art: []
---

## Why
ADR 0102 sagt, der Sidecar spricht nur mit der ING. Compose sperrt ausgehenden Verkehr nicht, heute schützt nur die feste URL
im Code. Roman (2026-11-22) will dafür eine eigene Task statt einer Zeile in der Kann-Sammlung.

## What
Eine Regel auf dem Produktions-Host (oder ein Egress-Proxy im Netz `fints`), die dem Container `budgetbuddy-fints` nur
HTTPS zu `fints.ing.de` erlaubt.

## Acceptance criteria
- [ ] To be defined during refinement: Mittel (nftables/iptables auf dem Host, Proxy-Container, Docker-Netzoption), Beleg,
      dass ein Aufruf an ein anderes Ziel scheitert, und wie die Regel einen Deploy übersteht.

## Notes
Captured raw. Hängt an infrastructure-kdrft (Sidecar im Compose und Deploy).
