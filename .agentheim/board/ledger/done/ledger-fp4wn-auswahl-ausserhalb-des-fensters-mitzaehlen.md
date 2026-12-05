---
id: ledger-fp4wn
title: "Auswahl außerhalb des geladenen Fensters: Leiste und Panel zählen gewählte, nicht mehr geladene Buchungen mit"
status: done
type: bug
context: ledger
created: 2026-11-15
completed:
depends_on: []
blocks: []
tags: [frontend, auswahl, daten]
related_adrs: [0096]
related_research: []
prior_art: [ledger-ct3cx, ledger-cnaz3]
---

## Why
Eine gewählte Buchung (`Picked`), die beim Nachladen aus dem geladenen Fenster rutscht, bleibt gewählt. `selectionTotals`
zählt unter `Picked` nur geladene Zeilen, die Leiste zeigt sie also nicht mehr. „Geprüft“ und „Kategorie setzen“ schicken
aber alle Ids aus `Picked` und treffen sie. Man ändert Buchungen, die man nicht sieht und die nicht gezählt sind.
Entschieden (Roman, 2026-11-15, BB Prüfliste q-fenster): mitzählen, nicht aus der Auswahl werfen.

## What
Unter `Picked` zählen Leiste, Summenzeile und Panel jede gewählte Id, auch eine nicht mehr geladene, mit Betrag. Das Panel
sagt, wie viele davon gerade nicht in der Liste stehen. Sammelaktionen treffen genau, was gezählt ist.

## Acceptance criteria
- [ ] GIVEN zwei Buchungen gewählt, eine rutscht beim Nachladen aus dem Fenster, WHEN die Leiste erscheint, THEN zeigt sie
      „2 ausgewählt“ und die Summe beider Beträge (kaputt-Szenario, heute „1“; Regressionstest vor dem Fix rot).
- [ ] Der Betrag einer nicht mehr geladenen gewählten Buchung kommt aus dem Stand beim Wählen (etwa eine Map Id → Betrag
      im Modell, gepflegt bei Wählen, Abwählen, Leeren und bei Treffern aus dem Spiegel-Lauf, wenn die Zeile wieder geladen
      ist); eine in YNAB gelöschte zählt wie heute nicht in die Summe.
- [ ] Die Zusammenfassung im Panel (ADR 0096) listet die geladenen und nennt den Rest als Zeile „und n weitere, gerade nicht
      in der Liste“.
- [ ] `singleSelectedEntry` und die Leiste `SingleSelectionBar` bleiben bei genau einer gewählten, nicht geladenen Buchung
      konsistent: kein Detail, die Leiste zeigt „1 ausgewählt“.
- [ ] `AllExcept` bleibt unverändert (zählt schon gegen `TotalCount`).
- [ ] Sammelaktionen („Geprüft“, „Kategorie setzen“) schicken dieselben Ids, die gezählt sind; ein Test vergleicht Zahl der
      Leiste und Ids der Anfrage im Zustand nach dem Nachladen.
- [ ] Filterwechsel und „Auswahl aufheben“ leeren die Auswahl wie heute samt der gemerkten Beträge.

## Notes
Fundstellen: `selectionTotals`, `selectedEntries`, `singleSelectedEntry` in `src/Client/Components/Ledger/Types.fs`
(um Zeile 1800). Frage aus dem Review 2026-11-15 zu ledger-ct3cx (Liste behält Auswahl nach Spiegel-Lauf).

## Verifier note (iteration 1)

VERDICT: FAIL

REASONS:
- Prüfung 5 (README_DELTA), Op 1 „Auswahl“: Der `body` übernimmt unverändert den Satz „Anzahl und Summe rechnet der Client aus `TotalCount` und `TotalAmount` des Treffers (`selectionTotals`)“. Nach diesem Diff stimmt er für `Picked` nicht mehr. Dort ist die Anzahl `Set.count ids`, und die Summe kommt aus den geladenen Zeilen plus `PickedRows` (Types.fs, `selectionTotals`, Zweig `Picked`). Zwei Sätze weiter widerspricht ihm der neue Satz „Unter `Picked` zählen … ihr Betrag kommt aus dem zuletzt geladenen Stand“. Der Worker weiß das (OUTCOME, Kann-Sammlung Punkt 2) und schiebt es trotzdem auf. Jeder Satz eines README_DELTA beschreibt, was der Code nach dieser Task tut. Weil der Worker genau diesen Bullet neu schreibt, gehört die Korrektur in diese Task und in keine Kann-Sammlung.
- Prüfung 5, kleiner Punkt im selben `body`: „`PickedRows`, nach jeder Nachricht von `rememberPickedRows` gepflegt“. `update` ruft `rememberPickedRows` nur auf, wenn sich `Selection` oder die Referenz von `Entries` geändert hat (State.fs, etwa Zeile 5658). Der Satz sollte sagen, was der Code tut („wenn sich Auswahl oder Zeilen ändern“). Derselbe Wortlaut steht im Doc-Kommentar von `rememberPickedRows` in Types.fs („Läuft nach jeder Nachricht in `update`“). Wer das anpasst, ändert Code, und dann läuft das volle Gate. Lässt man den Kommentar so, fällt das unter die Ausnahme „nur RESULT-Block“.
- Bestanden: Prüfung 1 (jedes Kriterium hat einen Test, Kriterium 5 über die bestehenden `AllExcept`-Tests), Prüfung 2 (eigener Lauf `./verify.sh`: VERIFY: PASS, dotnet 6244, node 461, kein Flake), Prüfungen 3, 4, 6b, 7. Beträge von Hand nachgerechnet (Test 1: −30 + −1000 = −1030; Test 2: −30 + −555 = −585, unter M3 −1030; Test 3: gelöschte zählt mit, Summe −30). Test 6 vergleicht die Zahl der Leiste mit den `BatchPicked`-Ids aus dem Cmd des echten `update`. „Lena fragen“ und „Rückfrage zurücknehmen“ schicken dieselben Ids.
- Für die Kann-Sammlung: `selectionOffersWithdraw` (View.fs um 3998) schaut unter `Picked` nur auf geladene Zeilen. Ist allein eine nicht geladene gewählte Buchung gefragt, fehlt „Rückfrage zurücknehmen“ im Panel.

SUGGESTED_FIX: Nur im README_DELTA, Op „Auswahl“: den Satz zu `TotalCount`/`TotalAmount` auf `AllExcept` beschränken (etwa „Unter `AllExcept` rechnet der Client Anzahl und Summe aus `TotalCount` und `TotalAmount` des Treffers minus die Ausnahmen (`selectionTotals`)“) und „nach jeder Nachricht gepflegt“ durch „gepflegt, wenn sich Auswahl oder Zeilen ändern“ ersetzen. Danach `npm run check:readme-delta` ausführen. Bleibt der Code unverändert, gilt das VERIFY: PASS dieser Iteration weiter.

ITERATION_HINT: likely-fixable

## Outcome

Unter `Picked` zählen Leiste, Summenzeile und Panel jetzt jede gewählte Id, auch eine, die beim Nachladen aus dem geladenen Fenster gerutscht ist. Die Leiste zählt damit dieselben Ids, die „Geprüft“ und „Kategorie setzen“ als `BatchPicked` schicken.

- `src/Client/Components/Ledger/Types.fs`: neues Modellfeld `PickedRows: Map<Guid, LedgerEntryView>` (der zuletzt geladene Stand jeder gewählten Buchung). Neue reine Funktion `rememberPickedRows`: unter `Picked` übernimmt sie den Stand jeder geladenen gewählten Zeile, für nicht geladene behält sie den gemerkten, abgewählte fallen heraus, ohne `Picked` ist die Karte leer. `selectionTotals` zählt unter `Picked` nun `Set.count ids`; der Betrag kommt aus der geladenen Zeile, sonst aus `PickedRows`, in YNAB gelöschte gehen weiter in keine Summe ein. `AllExcept` ist unverändert.
- `src/Client/Components/Ledger/State.fs`: `init` setzt `PickedRows = Map.empty`. `update` ruft nach `updateCore` `rememberPickedRows` auf, aber nur wenn sich `Selection` oder `Entries` (Referenz) geändert haben.
- `src/Client/Components/Ledger/View.fs`: neue reine Funktion `selectionSummaryNote`. Unter `Picked` liefert sie bei fehlenden Zeilen „und n weitere, gerade nicht in der Liste“, sonst die bisherige `selectionPartialNote` („alle“). Die Zusammenfassung im Panel nutzt sie als `Note`.
- `singleSelectedEntry` musste nicht geändert werden: bei genau einer gewählten, nicht geladenen Buchung liefert sie `None` (kein Detail), `desktopBarFor` ergibt jetzt `SingleSelectionBar` mit „1 ausgewählt“ (vorher `KeysBar`, weil die Zahl 0 war).

### Tests (src/Tests/LedgerBackgroundRefreshTests.fs, Liste „Kassenbuch: Auswahl außerhalb des geladenen Fensters“)

Die Auswahl entsteht über das echte `update` (`ClickRowCheckbox`), das Nachladen über `RefreshEntries` und die Antwort-Funktion aus `refreshRequest`. Alle Daten sind erfunden, die erwarteten Werte stehen als Literale im Test.

1. „Zwei gewählt, eine rutscht aus dem Fenster: die Leiste zeigt 2 ausgewählt und die Summe beider“ (Regressionstest, Kriterium 1)
2. „Der Betrag einer nicht geladenen gewählten Buchung kommt aus ihrem letzten geladenen Stand“ (Kriterium 2: Treffer aus dem Spiegel-Lauf mit neuem Betrag, danach wieder draußen)
3. „Eine in YNAB gelöschte gewählte Buchung außerhalb des Fensters zählt mit, aber nicht in die Summe“ (Kriterium 2)
4. „Die Zusammenfassung nennt die nicht geladenen als Zeile unter den geladenen“ (Kriterium 3)
5. „Bleibt nur eine nicht geladene gewählt, gibt es kein Detail und die Leiste zeigt 1 ausgewählt“ (Kriterium 4)
6. „Geprüft und Kategorie setzen schicken genau die gezählten Ids“ (Kriterium 6)
7. „Auswahl aufheben und Filterwechsel leeren die Auswahl samt den gemerkten Beträgen“ (Kriterium 7)

Kriterium 5 (`AllExcept` unverändert) decken die bestehenden Tests „Ist „alle“ gewählt, fällt eine verschwundene Ausnahme weg …“ und „Unter „alle“ bleibt eine Ausnahme …“ in derselben Datei ab. Sie sind weiter grün.

**Roter Lauf vor dem Fix** (Feld `PickedRows` und `selectionSummaryNote` schon vorhanden, `selectionTotals` noch alt, ohne `rememberPickedRows`). Befehl: `cd src/Tests && USE_MEMORY_DB=true TZ=Europe/Berlin dotnet bin/Debug/net10.0/Tests.dll --filter "Kassenbuch: Auswahl außerhalb des geladenen Fensters" --sequenced`. Ergebnis: 7 Tests, 1 grün, 6 rot. Rote Zeile von Test 1: „beide gezählt. String does not match at position 0. Expected char: '2', but got '1'. expected: 2 ausgewählt / actual: 1 ausgewählt“. Test 2 und 3: „expected 2, actual 1“. Test 4: „expected Some "und 1 weitere, gerade nicht in der Liste", actual <null>“. Test 5: „expected SingleSelectionBar, actual KeysBar“. Test 6: „expected 1, actual 2“ (Zahl der Leiste gegen 2 geschickte Ids). Test 7 war vor dem Fix grün, weil es die Karte noch nicht gab; er wird durch Mutation M5 rot.

**Gegenproben** (jede Mutation einzeln eingesetzt, gebaut, Liste laufen lassen, danach wiederhergestellt):
- M2: `sumOf loaded + sumOf remembered` → `sumOf loaded`. Rot: Tests 1, 2, 5.
- M3: `rememberPickedRows` ersetzt einen gemerkten Stand nicht mehr durch die geladene Zeile. Rot: Test 2 (Summe -1030 statt -585).
- M4: gemerkte Beträge ohne den Filter auf gelöschte Buchungen summiert. Rot: Test 3.
- M5: `rememberPickedRows` leert die Karte ohne `Picked` nicht mehr. Rot: Test 7.
- M6: der `Picked`-Zweig in `selectionSummaryNote` entfernt. Rot: Test 4.
- M8: der Aufruf von `rememberPickedRows` in `update` entfernt. Rot: Tests 1, 2, 5.
- Prüfung auf Referenzgleichheit in `update`: ohne diese Prüfung wurde im ersten Gate-Lauf der bestehende Test „Tastaturfokus: Taste G (ledger-rjb8w).bei laufender Auswahl löst G nichts aus“ rot („Modell unverändert“). Er setzt `Picked` direkt im Modell, und jede Nachricht füllte dann `PickedRows` nach. Mit der Prüfung ist er grün, und die Karte wird nicht bei jeder Nachricht neu gerechnet.

**Gate:** `./verify.sh` → `VERIFY: PASS (dotnet 6244 grün, node 461 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`. Log: /private/tmp/claude-501/s/801060468797/scratchpad/ledger-fp4wn-verify.log. Der erste Gate-Lauf war rot (siehe oben), nach der Prüfung auf Referenzgleichheit lief das volle Gate einmal grün. Kein Flake.

README-Delta mit `node scripts/readme-delta-check.mjs --bc ledger --delta …` geprüft: Exit 0, „Ganz nachlesen: keine Einträge“.

### Iteration 2

Nur der RESULT-Block hat sich geändert, keine Datei im Worktree (`git diff --quiet 313324f5 HEAD` endet mit Exit 0, Arbeitsbaum sauber). Das `VERIFY: PASS` aus Iteration 1 gilt weiter. Im README_DELTA, Op „Auswahl“: der Satz zu `TotalCount` und `TotalAmount` gilt jetzt nur für `AllExcept` (Treffer minus die geladenen Ausnahmen), für `Picked` nennt er die gewählten Ids; der spätere Satz sagt, dass der Betrag aus der geladenen Zeile, sonst aus `PickedRows` kommt, und dass `update` `rememberPickedRows` nur aufruft, wenn sich Auswahl oder geladene Zeilen geändert haben. Op „Zusammenfassung der Auswahl“: nennt jetzt „Rückfrage zurücknehmen“ samt Bedingung (`selectionOffersWithdraw`, vorher fehlte die Aktion im Bullet) und sagt, dass unter `Picked` Kopf und „Summe“ alle gewählten zählen, Ausgaben, Einnahmen, „Davon zu prüfen“ und Kategorien nur die geladenen. Beide `expected` unverändert. `npm run check:readme-delta -- --bc ledger --delta /private/tmp/claude-501/s/801060468797/scratchpad/ledger-fp4wn/delta-iter2.json`: Exit 0, „Ganz nachlesen: keine Einträge“, also nichts zu beantworten.

### Vom Worker entschieden

- **Wortlaut und Platz der Panelzeile.** Vorher stand unter `Picked` keine Zeile, unter „alle“ der Satz von `selectionPartialNote`. Jetzt steht unter `Picked` „und n weitere, gerade nicht in der Liste“ im selben Platz (`Note` von `MultiSelect.summaryPanel`, unter „Nach Kategorie“, `FontSizes.xs`, `Colors.textMuted`). Der Wortlaut kommt aus der Task, die Zahl aus `Money.formatCount`, auch bei 1 („und 1 weitere“). Grund: der Styleguide legt für diese Zeile nichts fest, der vorhandene Platz ist schon der Satz für „nicht alle geladen“. So braucht es keine neue DS-Variante.
- **Ausgaben, Einnahmen, Davon zu prüfen, Nach Kategorie** zählen unter `Picked` weiter nur die geladenen; nur „Summe“ und Kopf zählen alle. Das folgt Kriterium 3 („listet die geladenen und nennt den Rest“).
- **Gemerkter Stand bei einem Spiegel-Lauf.** Steht die Buchung in einer Antwort wieder im Fenster, ersetzt ihr neuer Stand den gemerkten (Test 2). Eine Buchung, die außerhalb des Fensters in YNAB gelöscht oder geändert wird, behält ihren alten Betrag, bis sie wieder geladen ist oder eine Antwort den ganzen Treffer umfasst (dann fällt eine gelöschte nach ledger-ct3cx aus der Auswahl). Gemerkt wird die ganze `LedgerEntryView` und nicht nur der Betrag, damit `DeletedInYnab` mitkommt.
- Die Regel in `update`, wann das Detail schließt (ab zwei gewählten), habe ich gelassen. Bei genau einer nicht geladenen ist das Detail schon zu, weil vorher zwei gewählt waren (Test 5).

### Sichtprüfung

Route `/ledger` am PC (ab 1024 px), Panel rechts. Bedingung: ein Konto mit mehr Treffern als geladen sind (über 100). Wähle die letzte geladene Zeile und eine weitere mit Strg- oder Cmd-Klick. Dann muss eine neue Buchung oben dazukommen, etwa per „Jetzt spiegeln“ nach einer neuen Buchung in YNAB oder per „Neue Buchung“. Die letzte Zeile rutscht damit aus dem geladenen Fenster. Zu sehen: die Leiste zeigt weiter „2 ausgewählt“ und die Summe beider. Im Panel stehen „2 Buchungen ausgewählt“, die Summe beider und unter „Nach Kategorie“ der Satz „und 1 weitere, gerade nicht in der Liste“. Einen Screenshot habe ich nicht gemacht: dieser Zustand braucht ein Nachladen mit verschobenem Fenster, und die Fixture-Skripte stellen das nicht ohne eigenen Aufbau her.

### Kann-Sammlung

- Ledger: Unter `Picked` könnten Ausgaben, Einnahmen, „Davon zu prüfen“ und „Nach Kategorie“ im Panel auch die gemerkten Zeilen aus `PickedRows` einrechnen. Dann ergäben die Kategorien zusammen wieder die Summe.
- Ledger: Eine gewählte Buchung, die außerhalb des Fensters in YNAB gelöscht wird, zählt bis zum nächsten Laden mit ihrem alten Betrag.
- Ledger: Der Doc-Kommentar von `rememberPickedRows` in `src/Client/Components/Ledger/Types.fs` sagt „Läuft nach jeder Nachricht in `update`“ (ebenso der Kommentar am Feld `PickedRows`: „nach jeder Nachricht“), `update` ruft sie aber nur auf, wenn sich Auswahl oder Zeilen geändert haben. In dieser Task so gelassen, weil eine Änderung das volle Gate verlangt hätte.
- Ledger (vom Verifier): `selectionOffersWithdraw` (`src/Client/Components/Ledger/View.fs` um Zeile 3998) schaut unter `Picked` nur auf geladene Zeilen. Ist allein eine gewählte, nicht geladene Buchung gefragt, fehlt „Rückfrage zurücknehmen“ im Panel.
