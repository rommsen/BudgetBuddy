---
id: categorization-xy7vk
title: "Regeln prüfen: eigene Seite mit gerechneten Vorschlägen „Neue Regel?“, „Anpassen?“ und „Löschen?“, erreichbar über eine Zeile auf der Seite „Regeln“"
status: backlog
type: feature
context: categorization
created: 2027-01-02
completed:
depends_on: [design-system-001, categorization-k57rh]
blocks: []
tags: [frontend, regeln, skizze]
related_adrs: [0082, 0128]
related_research: []
prior_art: []
---

## Why
Eine Regel, die nicht mehr wirkt oder oft korrigiert wird, fällt heute niemandem auf (Vision „Regeln · Sehen, was sie tun“, Punkt 5).

## What
Eine Seite wie „Targets prüfen“, gerechnet und ohne LLM. BB schlägt vor, Roman übernimmt, passt an oder lässt es.

## Skizze
`design/skizzen/categorization-xy7vk/`: `zeile` (Zeile über der Liste der Regeln mit der Zahl der Vorschläge), `seite` (die Seite). Alle Daten erfunden.

## Entschieden (Roman, 2027-01-02)
- Ort: eine Zeile über der Liste und eine eigene Seite, kein Bereich oben auf der Seite „Regeln“.
- „Lassen“ bleibt gemerkt, bis sich am Grund des Vorschlags etwas ändert. „Zeigen“ holt Gelassenes zurück.
- „Löschen?“ rechnet die Muster auch an alten Buchungen nach. Aus den Ereignissen allein wäre „seit mehr als 13 Monaten“ erst ab dem
  20.11.2027 zu sagen.

## Acceptance criteria
- [ ] Wird nach `categorization-k57rh` verfeinert, mit jedem sichtbaren Element der Skizze als Kriterium.
- [ ] `npm run skizze:vergleich -- categorization-xy7vk` endet mit Exit 0, Abweichungen nur die genannten.

## Notes
- Regeln für die Vorschläge und die Gegenprobe stehen in der Vision, Punkt 5. Amazon und PayPal nur mit Betrag.
- Buchungen von vor `categorization-sr0zs` tragen im Memo noch Zeilennummern der Bank. Beim Nachrechnen beachten.
