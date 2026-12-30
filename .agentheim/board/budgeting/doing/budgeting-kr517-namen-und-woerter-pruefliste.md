---
id: budgeting-kr517
title: "Budget: Historie zeigt überall den heutigen Kategorienamen, „Zu tun“ sagt „überzogen“, Targets anwenden ohne „3 von 3“ und „geschrieben“"
status: doing
type: feature
context: budgeting
created: 2026-12-30
completed:
depends_on: [design-system-001]
blocks: []
tags: [pruefliste, historie, texte]
related_adrs: []
related_research: []
prior_art: [budgeting-nnn6y, budgeting-c6t9m, budgeting-wnkgj, infrastructure-pdp2v]
---

## Why
Roman hat die drei Vorschläge am 2026-12-30 freigegeben: Dasselbe soll überall gleich heißen, und was nichts mehr unterscheidet, fällt weg.

## What
1. **Historie:** Zuweisungen, Verschiebungen und Pausen nennen die Kategorie mit ihrem heutigen Namen, wie Target-Änderungen seit
   `budgeting-nnn6y`. Das gilt für die allgemeine Historie und den Tab Historie, bei Verschiebungen für beide Seiten. Die gespeicherten
   Ereignisse bleiben unverändert, der Name wird beim Lesen ersetzt. Kennt BBs Kategorienliste die Id nicht, bleibt der Name aus dem Ereignis.
2. **„Zu tun“ auf der Übersicht** (`Overview/Types.fs`): „Lotto ist überzogen“ und „2 Kategorien sind überzogen“. „Zu verteilen ist im
   Minus“ bleibt.
3. **Bericht nach „Targets anwenden“** (`doneBody`, `reportLine` in `TargetsView.fs`): Oben steht „3 Targets angewendet“ (bei einem
   „1 Target angewendet“), an den Zeilen nur Kategorie und alter und neuer Betrag, ohne „geschrieben“.

## Acceptance criteria
- [ ] Nach dem Umbenennen von „Reise“ in „Urlaub“ zeigen alle Arten von Einträgen „Urlaub“, auch ältere und beide Seiten einer Verschiebung.
- [ ] Eine Kategorie, die nicht mehr in der Liste steht, behält den Namen aus dem Ereignis.
- [ ] Kein gespeichertes Ereignis wird geändert.
- [ ] „Zu tun“ zeigt bei Kategorien „überzogen“, bei Zu verteilen „im Minus“.
- [ ] Der Bericht zeigt „1 Target angewendet“ bzw. „3 Targets angewendet“ und an keiner Zeile „geschrieben“.

## Notes
Keine Skizze, nur Texte. Prüfliste: `w26-nnn6y-historie-namen`, `w27-c6t9m-minus-oder-ueberzogen`, `w27-pdp2v-targets-bericht`.
