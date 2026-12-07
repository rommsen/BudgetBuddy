---
id: ledger-q5p0v
title: "Probelauf gegen YNAB: was YNAB bei Übertrag setzen, Ziel wechseln, Aufheben und Löschen an beiden Seiten liefert"
status: done
type: feature
context: ledger
created: 2026-12-07
completed:
depends_on: []
blocks: []
tags: [etappe-4, ohne-ynab, uebertrag, gegenbuchung, integrationstest]
related_adrs: ["0112", "0016", "0021", "0089", "0091", "0092", "0106"]
related_research: ["ledger-gegenbuchung-in-bb-taktisches-modell-2026-12-07"]
prior_art: [ledger-a7k4t, ledger-h5d2n]
---

## Why
ledger-g6x1m (Gegenbuchung eines Übertrags in BB) setzt voraus, wie YNAB die Gegenbuchung anlegt, verschiebt und löscht.
Für den PUT-Weg (Übertrags-Payee auf eine bestehende Buchung) gibt es heute keinen Beleg. Ein Irrtum zeigt sich in der
Produktion als doppelte oder verwaiste Buchung im Zielkonto. Der Probelauf klärt die Annahmen, bevor Code entsteht.

## What
Ein Integrationstest hinter `RUN_INTEGRATION_TESTS` im YNAB-Budget „Test“, nach dem Vorbild „Probelauf: YNAB zieht die
Gegenbuchung …“ (`src/Tests/YnabIntegrationTests.fs` um 332). Er legt Buchungen an, beobachtet YNABs Antworten und
Deltas und räumt alles wieder ab. Kein Produktivcode.

## Acceptance criteria
- [ ] Integrationstest hinter `RUN_INTEGRATION_TESTS` im Budget „Test“, räumt alles wieder ab; ohne den Schalter
      übersprungen wie die anderen (zählt nicht als übersprungener Pflichttest).
- [ ] Belegt für PUT mit Übertrags-Payee auf eine bestehende Buchung und für POST einer neuen: `transfer_transaction_id`
      auf beiden Seiten, Datum, Betrag, Payee-Name, Memo, `cleared`, `approved`, Flag und `import_id` der Gegenbuchung.
- [ ] Belegt: Ziel wechseln per PUT, von der ursprünglichen Seite und von der Gegenseite (alte andere Seite gelöscht oder
      verschoben, neue Id oder gleiche; Szenario S5 im Modell).
- [ ] Belegt: Aufheben per PUT mit `category_id` und ohne Payee, von beiden Seiten (andere Seite im Delta gelöscht).
- [ ] Belegt: DELETE von beiden Seiten löscht die andere mit (Risiko M7 im Modell).
- [ ] Belegt: Memo ändern an einer Seite ändert die andere nicht (oder doch).
- [ ] Das Ergebnis steht als Abschnitt „Probelauf 2026-12“ in der Research-Datei des Modells (im OUTCOME als Text,
      der Conductor hängt ihn an) und als Notiz in ledger-g6x1m: jede Annahme des Modells bestätigt oder mit der Folge
      für das Modell widerlegt.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Abgeteilt aus ledger-g6x1m am 2026-12-07 (Teil 0 des Schnitts im Modell).
- Der Lauf braucht Romans YNAB-Token und `RUN_INTEGRATION_TESTS=true` in `.env` und schreibt in das Budget „Test“ des
  echten YNAB-Kontos. Vor dem Promoten Romans Go einholen und klären, ob der Worker den Lauf selbst startet oder Roman.
- Keine Tokens, Konto-Ids oder echten Buchungen in Code, Test oder Outcome (Repo ist öffentlich).
- Modell: `.agentheim/knowledge/research/ledger-gegenbuchung-in-bb-taktisches-modell-2026-12-07.md` (Ist-Befund mit
`datei:zeile`, Ereignisse, Invarianten, Spiegel-Stufe, Szenarien S1 bis S16, Risiken M1 bis M7, Tests in Abschnitt 6).
Der Worker liest es ganz. Zeilennummern gelten für `main` bei 23197a8c, Funktionen per Namen suchen.

Entschieden von Roman am 2026-12-07:
- F1: Die Gegenbuchung sieht aus wie YNABs: Payee „Transfer : <Konto der anderen Seite>“, Memo der Ursprungsbuchung,
  ungeprüft, sie zählt in „Zu prüfen“.
- F2: Weicht YNABs Gegenbuchung beim Verknüpfen in Betrag oder Datum ab, verknüpft BB trotzdem, YNABs Stand gilt, mit
  Beobachtung in der Historie und Log-Zeile.
- F3: An der Gegenbuchung geht alles wie an der Ursprungsbuchung, die andere Seite folgt (wie YNAB). Ein Übertrag ist
  ein Paar gleichrangiger Buchungen. Löschen einer Seite nimmt die andere mit, auch einen Bankimport.
- F4: Nach dem Setzen eines Übertrags stößt BB den Spiegel an.
- R1: Ziel wechseln und Aufheben gehen an beiden Seiten, außer die wegfallende Seite ist ein Bankimport (Comdirect,
  ING). Dann lehnt BB ohne Ereignis ab: „Die andere Seite ist ein Bankimport. Ziel und Kategorie bitte dort ändern.“
  Ausdrückliches Löschen bleibt erlaubt.
- R2: Beim Wiederherstellen kommt die mit weggenommene Seite zurück, mit Bank-Referenz, `import_id`, Payee und
  Prüfvermerk.

## Outcome

Neuer Integrationstest „Probelauf: was YNAB an beiden Seiten eines Übertrags anlegt, verschiebt und löscht (Budget Test)“ in
`src/Tests/YnabIntegrationTests.fs` (Liste „YNAB Integration Tests (requires .env)“, Datensatz `ProbeTransaction` oben in der
Datei). Kein Produktivcode, kein neues Lesefeld im YNAB-Client: Schreibwege sind die der Produktion (`createReplacement` mit der
Übertrags-Payee-Karte, `updateTransfer` mit `MakeTransfer` und `BackToCategory (Some K, None)`, `updateMemo`,
`deleteTransaction`), gelesen wird roh über den Delta-Abruf `GET .../transactions?last_knowledge_of_server=<k>` (alle Felder,
die das Modell braucht).

Ablauf und Schutz:
- Schreibt nur ins Budget „Test“ (per Name gesucht, sonst Abbruch vor dem ersten Schreiben). Das Budget hat nur zwei offene
  Budget-Konten; das dritte Konto für „Ziel wechseln“ ist dort ein offenes Tracking-Konto (C). Zusätzlich belegt der Test den
  Zielwechsel in ein Budget-Konto (Q8, Q9 von C nach B).
- try/finally: Delta-Abruf, DELETE jeder eigenen lebenden Buchung (Rollen aus Erzeugung, `transfer_transaction_id` oder Marke
  im Memo, fremde Buchungen werden nie angefasst), dann Delta seit Start und Abruf seit gestern; der Test verlangt dort null
  eigene lebende Buchungen. Bei 429 Abbruch und Aufräumen.
- Ausgabe nur mit Rollen (Q1 bis Q9, I6, I7, Gegen(…)) und Konten A, B, C; Kontonamen im Payee maskiert, keine Ids.
- Ohne Schalter übersprungen wie die anderen Integrationstests (`./verify.sh`: 6694 grün, 18 opt-in übersprungen, darunter
  dieser; `VERIFY: PASS`).

Gefilterter Lauf (Schalter `RUN_INTEGRATION_TESTS=true` nur in der `.env` des Worktrees, danach entfernt, `grep -c` auf beide
`.env` ergibt 0):
`dotnet src/Tests/bin/Debug/net10.0/Tests.dll --filter-test-case "an beiden Seiten eines Übertrags anlegt" --summary`
Vorab mit Schalter aus derselbe Filter: genau 1 Test ausgewählt (1 ignored). `--list-tests` beachtet in Expecto 10.2.1 den
Filter nicht, deshalb diese Probe.
Läufe: Lauf 1 brach vor dem ersten Schreiben ab (nur zwei Budget-Konten, 2 Anfragen); Lauf 2 beobachtend, grün, 47 Anfragen;
Lauf 3 mit Erwartungen und Q8/Q9, grün, 57 Anfragen. Zusammen 106 YNAB-Anfragen, kein 429. Nach Lauf 2 und Lauf 3 meldete der
Test „0 eigene lebende Buchungen im Delta seit Start, 0 im Abruf seit gestern“: keine Buchung des Probelaufs ist im Budget
„Test“ übrig.

README ledger: leeres Delta. Die Task ändert kein Verhalten der Produktion, und die README sagt zu Überträgen nur „YNAB entfernt
die Gegenbuchung“ beim Aufheben und „ein neues Ziel geht“; beides bestätigt der Lauf. Die widerlegten Annahmen stehen im Modell
(Research-Datei) und in ledger-g6x1m, nicht in der README.

### Abschnitt für die Research-Datei: Probelauf 2026-12

Probelauf ledger-q5p0v am 2026-12-07 im YNAB-Budget „Test“ (`src/Tests/YnabIntegrationTests.fs`, Test „Probelauf: was YNAB an
beiden Seiten eines Übertrags anlegt, verschiebt und löscht (Budget Test)“), zwei Läufe mit gleichem Ergebnis. A und B sind
Budget-Konten, C ein Tracking-Konto (das Budget hat nur zwei offene Budget-Konten); Q8 und Q9 belegen den Zielwechsel in das
Budget-Konto B. Quellen: Datum heute, `cleared`, `approved` true, Flag `purple`, Memo mit Marke; Q1, I6, I7 vorher mit
Kategorie K und Payee; I6 und I7 mit eigener `import_id`. Jede Handlung ist von einem Delta-Abruf
(`last_knowledge_of_server`) gefolgt.

| Handlung | was YNAB lieferte (Delta danach) |
|---|---|
| PUT Übertrags-Payee B auf Q1 (bestehende Buchung in A) | Q1: Payee „Transfer : B“, Kategorie leer, `cleared`, `approved`, Flag und Memo bleiben, `transfer_transaction_id` = neue Gegenbuchung. Gegenbuchung in B: Datum der Quelle, Gegenbetrag, Payee „Transfer : A“, Memo der Quelle, `uncleared`, `approved` true, kein Flag, keine `import_id`, keine Kategorie, `transfer_transaction_id` = Q1. Beide Seiten im Delta. |
| POST Q2 bis Q5 als Übertrag A nach B | Gegenbuchung genau wie beim PUT-Weg (alle Felder gleich). |
| PUT Übertrags-Payee B auf I6, I7 (Quelle mit `import_id`) | wie PUT-Weg; die Quelle behält ihre `import_id`, die Gegenbuchung hat keine. |
| Memo an Q1 (Quelle) geändert | Gegenbuchung trägt danach dasselbe neue Memo; beide Seiten im Delta. |
| Memo an der Gegenbuchung von Q2 geändert | Q2 trägt danach dasselbe neue Memo; beide Seiten im Delta. |
| Ziel wechseln an der Ursprungsseite (PUT Payee C auf Q1, vorher Ziel B) | Gegenbuchung behält ihre Id und liegt jetzt in C; Payee „Transfer : A“, Betrag, Memo, `uncleared` bleiben; nichts gelöscht, nichts neu. Q1: Payee „Transfer : C“, zeigt auf dieselbe Id. |
| Ziel wechseln an der Gegenseite (PUT Payee C auf die Gegenbuchung von Q2 in B) | Q2 behält ihre Id und zieht von A nach C, mit Payee „Transfer : B“, Betrag, Memo, `cleared`, Flag unverändert. Die Gegenbuchung in B: Payee „Transfer : C“. Nichts gelöscht, nichts neu. |
| Ziel wechseln an der Gegenseite einer Quelle mit `import_id` (PUT Payee C auf die Gegenbuchung von I6) | I6 zieht mit Id und `import_id` von A nach C. |
| Ziel wechseln in ein Budget-Konto (Q8: PUT Payee B an der Quelle; Q9: PUT Payee B an der Gegenbuchung in C) | Gegenbuchung von Q8 zieht mit ihrer Id von C nach B; Q9 zieht mit ihrer Id von A nach B. Wie oben. |
| Aufheben an der Ursprungsseite (PUT `category_id` K, `payee_id` und `payee_name` null auf Q1) | Q1: Kategorie K, kein Payee, keine Gegenbuchung. Gegenbuchung `deleted: true` (im Delta ohne Payee und ohne `transfer_transaction_id`). |
| Aufheben an der Gegenseite (dasselbe auf die Gegenbuchung von Q3) | Gegenbuchung lebt mit Kategorie K, ohne Payee, ohne Gegenbuchung. Q3 (die Quelle) `deleted: true`. |
| DELETE Q4 (Ursprungsseite) | beide Seiten `deleted: true`. Q4 ohne `transfer_transaction_id`, die Gegenbuchung zeigt weiter auf Q4. |
| DELETE der Gegenbuchung von Q5 | beide Seiten `deleted: true`. Die Gegenbuchung ohne `transfer_transaction_id`, Q5 zeigt weiter auf sie. |
| DELETE der Gegenbuchung von I7 (Quelle mit `import_id`) | I7 mit gelöscht, `import_id` steht im gelöschten Datensatz. |
| Aufräumen: DELETE auf die schon mit gelöschte andere Seite | 404 „Transaction not found“. |

Jedes Delta enthielt genau die berührten Seiten (beide Seiten eines Paars), keine fremden Einträge.

Annahmen des Modells:
- Abschnitt 1 „Wie die Gegenbuchung vom Spiegel aussieht“ (Payee „Transfer : <Quellkonto>“, Memo, keine Kategorie, keine
  `import_id`; `approved`, `cleared`, Flag „wie YNAB sie liefert, nicht belegt“): bestätigt und jetzt belegt, für PUT und POST
  gleich: `uncleared`, `approved` true, kein Flag (Flag und `cleared` der Quelle werden nicht übernommen). `approved` nur mit
  einer Quelle `approved` true geprüft.
- F1 (Payee „Transfer : <Konto der Ursprungsbuchung>“, Memo der Ursprungsbuchung, ungeprüft) und Teil 1 „Datum der Quelle,
  Gegenbetrag“: bestätigt.
- F2 (Abweichung in Betrag oder Datum beim Verknüpfen): im Lauf keine Abweichung; die Regel bleibt als Schutz.
- Stufe 4, Bedingung 1 (Beobachtung ohne `import_id`, mit `transfer_transaction_id` = s): bestätigt, auch wenn die Quelle eine
  `import_id` trägt.
- Tabelle „Was heute an der Gegenseite geht“, Zeile Ziel wechseln („YNAB entfernt die bisherige andere Seite und legt im neuen
  Konto eine neue an“): widerlegt. Folge für das Modell: YNAB verschiebt die andere Seite mit derselben Id ins neue Konto,
  Payee, Betrag, Memo, Prüfvermerk, Flag und `import_id` bleiben.
- S5: beantwortet, die Variante „YNAB behält die Id und verschiebt“ trifft zu, von der Ursprungsseite und von der Gegenseite,
  in ein Tracking- und in ein Budget-Konto. Folge für das Modell: Ziel wechseln braucht kein Wegnehmen plus Neuanlage, kein
  `AwaitsCounterpartLink` und keine Stufe 4; die andere Seite wechselt in BB das Konto und bleibt mit ihrer YNAB-Id verknüpft
  (Ereignis an der anderen Seite statt `TransferCounterpartRemovedInBb` plus `TransferCounterpartAddedInBb`, Umverknüpfung
  entfällt). Der Spiegel zieht den Kontowechsel heute schon nach (`observe` vergleicht `AccountId`).
- S13 („YNAB löscht die andere Seite und legt eine neue an“): widerlegt, Folge wie bei S5; „Stufe 4 findet Y'“ entfällt für
  den Zielwechsel.
- Aufheben („YNAB entfernt die Gegenbuchung“, Delta mit gelöschter anderer Seite), von beiden Seiten, und Aufheben ohne Payee
  per PUT mit `payee_id` null: bestätigt.
- Löschen (ADR 0092 Punkt 4, bisher nur für eine Seite belegt): bestätigt für beide Seiten, auch mit einer Quelle mit
  `import_id`.
- M7 (YNAB löscht die andere Seite nicht mit): widerlegt, das Risiko tritt nicht ein. Folge für das Modell: S16 entfällt, BB
  pusht an der anderen Seite kein zweites DELETE (YNAB antwortet darauf 404).
- M1 (Löschen an der Gegenbuchung nimmt einen Bankimport mit): bestätigt (Quelle mit `import_id`).
- M2 (Ziel wechseln an der Gegenbuchung, „Import weg“): widerlegt in der Form, bestätigt im Schaden. Folge für das Modell: der
  Bankimport wird nicht gelöscht, sondern samt `import_id` ins neue Zielkonto verschoben; das Bankkonto weicht trotzdem von der
  Bank ab, R1 bleibt richtig, die Begründung lautet „verschoben“ statt „gelöscht“. Gilt heute schon in der Produktion, weil Ziel
  wechseln an der Gegenseite erlaubt ist.
- M3 (Aufheben an der Gegenbuchung nimmt die Quelle weg): bestätigt, belegt mit einer Quelle ohne `import_id`.
- Memo („YNAB führt sie je Seite“, „Memo wird nicht nachgeführt“): widerlegt. Folge für das Modell: YNAB zieht das Memo an der
  anderen Seite nach, von beiden Seiten. BB führt das Memo an der anderen Seite im selben Anhängen nach (wie den Betrag), sonst
  bringt der nächste Spiegel-Lauf es dort als Änderung aus YNAB. Flag und Prüfvermerk einer bestehenden Seite hat der Lauf nicht
  geändert, für sie bleibt „je Seite“ unbelegt.
- S4 (Wegnehmen vor dem Verknüpfen, YNAB löscht seine Gegenbuchung, der Spiegel kennt sie nicht): YNAB liefert die Löschung im
  Delta; der Spiegel muss eine gelöschte, unbekannte Id ohne Ereignis übergehen (wie modelliert).
- Delta-Abruf: nach jeder Handlung beide Seiten. Gelöschte Datensätze tragen `transfer_transaction_id` uneinheitlich (die direkt
  gelöschte oder aufgehobene Seite ohne, die mit gelöschte Seite beim DELETE mit). Folge für das Modell: Spiegel und Stufe 4
  stützen sich bei gelöschten Beobachtungen nicht auf `transfer_transaction_id`.

### Notiz für ledger-g6x1m

Probelauf ledger-q5p0v (2026-12-07), Einzelheiten in der Research-Datei unter „Probelauf 2026-12“:
- Ziel wechseln: YNAB verschiebt die andere Seite mit derselben Id ins neue Konto (S5 „verschiebt“, S13 widerlegt). Umfang: statt
  Wegnehmen plus Neuanlage ein Kontowechsel der anderen Seite in BB, verknüpft bleibend; kein `AwaitsCounterpartLink`, keine
  Stufe 4 für den Zielwechsel. Kriterium „beim Zielwechsel im neuen Konto neu angelegt“ und Test 5 (nur Variante gleiche Id)
  anpassen, Fake-YNAB in Test 11 ebenso.
- Memo: YNAB zieht es an der anderen Seite nach. „Memo wird nicht nachgeführt“ fällt; BB führt das Memo im selben Anhängen nach.
- DELETE löscht beide Seiten, auch einen Bankimport: M7 und S16 entfallen; kein zweites DELETE an der anderen Seite (404).
- Aufheben löscht die andere Seite, von beiden Seiten: wie modelliert.
- Gegenbuchung: `uncleared`, `approved` true, kein Flag, keine `import_id`, keine Kategorie, Datum und Memo der Quelle (F1 belegt).
- R1 bleibt, Begründung: ein Bankimport wird beim Zielwechsel an der Gegenseite samt `import_id` in ein anderes Konto verschoben.
  Das passiert heute schon in der Produktion; R1 früher zu bauen wäre zu erwägen.
