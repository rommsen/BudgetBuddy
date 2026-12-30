---
id: budgeting-kr517
title: "Budget: Historie zeigt überall den heutigen Kategorienamen, „Zu tun“ sagt „überzogen“, Targets anwenden ohne „3 von 3“ und „geschrieben“"
status: done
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

## Verifier note (iteration 1)

**REASONS:** README-Sync: Der Bullet **Anwendung** in der budgeting-README sagt weiter, im Dialog stehe an jeder Zeile „geschrieben“. Die Task entfernt genau das, das Delta fasst den Bullet nicht an. Alle fünf Kriterien sind belegt.
**SUGGESTED_FIX:** Im budgeting-Delta ein `replace` für **Anwendung** ergänzen. Am Code ist nichts zu ändern.
**ITERATION_HINT:** likely-fixable
**Behoben:** vom Conductor im Delta (`budgeting-kr517.delta-budgeting.iter-2.json`), Code unverändert.

## Outcome

**Historie.** `queryMovements`, `queryPauseEvents` und `queryAllPauseEvents` (`src/Server/Budgeting/Persistence.fs`) setzen beim Lesen den heutigen Namen aus BBs Kategorienliste, über dieselbe Funktion wie die Target-Änderungen (`currentCategoryName`). Das gilt auch für die Gegenseite einer Verschiebung sowie für Übernahmen und Beobachtungen aus der Zeit mit YNAB. Im Tab Historie ist der Name nur als Gegenseite zu sehen („nach Urlaub“).

**„Zu tun“.** „Lotto ist überzogen“ und „2 Kategorien sind überzogen“ (`Overview/Types.fs`). „Zu verteilen ist im Minus“ bleibt.

**Bericht.** `appliedCountText` in `Budget/Targets.fs` liefert „1 Target angewendet“ und „3 Targets angewendet“. An den Zeilen stehen nur Kategorie und Beträge. Einen Teilerfolg gibt es nicht: Seit infrastructure-pdp2v ist jede Zeile des Berichts geschrieben, Ablehnung und fehlende Antwort haben eigene Zeilen. Der gelbe Satz „Ob etwas geschrieben wurde, ist unklar“ bleibt.

**Kriterien und Belege**
- Umbenennen: „Nach dem Umbenennen steht überall der heutige Name, bei einer Verschiebung auf beiden Seiten“ (`BudgetGeneralHistoryTests.fs`, `movementNameTests`), allgemeine Historie und Tab Historie, je Art ein Ereignis. Vorher rot. Target-Änderungen decken die Tests aus budgeting-nnn6y.
- Kategorie fehlt in der Liste: „Fehlt die Kategorie in der Liste, steht der Name aus dem Ereignis“. Vorher rot, aber nur, weil die andere Kategorie noch alt hieß. Der Name aus dem Ereignis stand schon vorher da.
- Kein Ereignis geändert: Der erste Test vergleicht Id und Payload aller Ereignisse vor dem Umbenennen und nach dem Lesen.
- „Zu tun“: vier angepasste Tests in `OverviewTodoTests.fs`, vorher rot. Der Test zu „Zu verteilen ist im Minus“ ist unverändert grün.
- Bericht: „Der Bericht nennt die Zahl der angewendeten Targets“ (`TargetsApplyClientTests.fs`), vorher rot. Ohne „geschrieben“: `scripts/targets-apply.test.mjs` prüft im Browser den ganzen Text der ersten Zeile. Diese Prüfung lief erst nach der Änderung, nicht rot gesehen.

**Zu wissen:** Ist die Kategorienliste nicht lesbar, melden jetzt auch Bewegungen und Pausen „nicht lesbar“, wie die Target-Änderungen seit budgeting-nnn6y. Nicht eigens getestet.

**Gate:** `VERIFY: PASS` (dotnet 7678, node 595), Protokoll `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-kr517.gate.log`. Danach keine Datei geändert. Sweeps nicht gelaufen, sie stehen am Endstand aus.

**Bilder** (412 und 1440 px, erfundene Daten, vor dem Gate auf demselben Stand aufgenommen) in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-kr517-shots/`: `uebersicht-*.png`, `targets-bericht-*.png`, `historie-*.png`. Der gelbe Hinweis „weicht von der Vorschau ab“ im Bericht kommt aus den Testdaten. `historie-*.png` zeigt gemockte Namen und belegt das Umbenennen nicht, das tun die Tests.

**README:** budgeting im Block `README_DELTA` (auch `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-kr517.delta-budgeting.iter-1.json`), ledger als `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-kr517.delta-ledger.iter-1.json` (Zu tun). Beide `check:readme-delta` Exit 0, „Ganz nachlesen: keine Einträge“, keine Handänderungen, kein `--keep`.
