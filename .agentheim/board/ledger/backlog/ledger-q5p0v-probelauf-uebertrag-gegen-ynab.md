---
id: ledger-q5p0v
title: "Probelauf gegen YNAB: was YNAB bei Übertrag setzen, Ziel wechseln, Aufheben und Löschen an beiden Seiten liefert"
status: backlog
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
