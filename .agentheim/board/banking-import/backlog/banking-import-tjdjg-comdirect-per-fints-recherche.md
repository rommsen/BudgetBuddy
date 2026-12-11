---
id: banking-import-tjdjg
title: "Recherche: Comdirect per FinTS statt REST-API? Liefert FinTS dieselbe Reference wie die REST-API, und wie oft verlangt Comdirect per FinTS eine TAN?"
status: backlog
type: spike
context: banking-import
created: 2026-12-11
completed:
depends_on: []
blocks: []
tags: [comdirect, fints, recherche]
related_adrs: ["0071", "0102", "0114"]
related_research: [ing-fints-anbindung-2026-11-06, comdirect-kreditkarten-transaktionen-2026-08-04]
prior_art: []
---

## Why
Die ING läuft schon über den FinTS-Dienst (ADR 0102). Liefe Comdirect über denselben Weg, fiele der eigene REST-Code weg
(OAuth, Refresh-Kette, Wiederaufnahme, ADR 0071), und Umsätze und Saldo kämen in einem Dialog. Niedrige Dringlichkeit:
die TANs bei Comdirect stören Roman nicht (2026-12-11), der REST-Weg läuft.

## What
Recherche, kein Bau. Zwei Fragen entscheiden, ob sich eine Umstellung lohnt:

1. Liefert Comdirect per FinTS (MT940 oder CAMT) für einen Umsatz dieselbe Reference wie die REST-API
   (`reference`, im Memo als „Ref: …“, heute Dedup-Schlüssel `BB:<reference>` für rund 10 800 verknüpfte Buchungen)?
   Wenn nein: gibt es eine stabile Zuordnung, oder bräuchte es einen Inhaltsschlüssel wie bei der ING?
2. Wie oft verlangt Comdirect per FinTS eine TAN für Umsatz- und Saldoabruf (90-Tage-Ausnahme?), welches Verfahren
   (pushTAN decoupled), und kann python-fints das?

Dazu kurz: Stabilität des FinTS-Zugangs bei Comdirect fürs Girokonto (die bekannten Ausfälle betrafen die Kreditkarte).

## Acceptance criteria
- [ ] Bericht unter `.agentheim/knowledge/research/` mit Antwort auf Frage 1 und 2, je mit Quelle.
- [ ] Empfehlung in einem Absatz: umstellen, nicht umstellen, oder was vorher geprüft werden muss.

## Notes
Stop-Loss: Ist mitten in der Recherche klar, dass Frage 1 mit nein beantwortet ist und keine billige Zuordnung existiert,
das festhalten und aufhören; dann lohnt sich die Umstellung nicht.
