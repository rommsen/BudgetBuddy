---
id: ledger-r8b3k
title: "Wiederherstellen einer Seite eines Übertrags holt die mit weggenommene andere Seite zurück, mit Bank-Referenz und import_id"
status: backlog
type: feature
context: ledger
created: 2026-12-07
completed:
depends_on: [ledger-g6x1m]
blocks: []
tags: [etappe-4, ohne-ynab, uebertrag, gegenbuchung, wiederherstellen, spiegel, server]
related_adrs: ["0112", "0016", "0021", "0089", "0091", "0092", "0106"]
related_research: ["ledger-gegenbuchung-in-bb-taktisches-modell-2026-12-07"]
prior_art: [ledger-a7k4t, ledger-h5d2n]
---

## Why
Mit ledger-g6x1m (Gegenbuchung eines Übertrags in BB) nimmt das Löschen einer Seite die andere mit, auch einen
Bankimport (Roman, F3). Stellt Roman die gelöschte Buchung wieder her, soll die andere Seite so zurückkommen, wie sie
war (R2). Sonst gingen Bank-Referenz, `import_id`, Payee und Prüfvermerk eines Imports verloren, und spätere Abgleiche
fänden die Bankbuchung nicht (Risiko M4 im Modell).

## What
- `EntryRestoredInBb` Version 3 mit `CounterpartEntryId`; ältere Versionen lesen sich unverändert.
- `TransferCounterpartRestoredInBb`: BB holt die mit weggenommene andere Seite zurück, dieselbe Buchung, mit
  Bank-Referenz, `import_id`, Payee und Prüfvermerk.
- Mit YNAB-Ziel legt YNAB beide Seiten neu an. Die Spiegel-Stufe aus ledger-g6x1m verknüpft die zurückgeholte Seite mit
  YNABs neuer Buchung; ihre alte YNAB-Id ist abgelöst.
- Nicht hier: der Fall ohne YNAB-Ziel (ledger-n2c7d).

## Acceptance criteria
- [ ] GIVEN eine Seite eines Übertrags wurde mit YNAB-Ziel gelöscht und die andere mit weggenommen, WHEN Roman
      „Rückgängig“ wählt, THEN stehen beide Seiten wieder da, die andere mit Bank-Referenz, `import_id`, Payee und
      Prüfvermerk, und nach dem nächsten Spiegel-Lauf ist jede mit genau einer YNAB-Buchung verknüpft, ohne Dublette.
- [ ] GIVEN die POST-Antwort geht verloren, THEN entsteht keine Dublette (M6 im Modell, im ADR-Nachtrag dokumentiert).
- [ ] GIVEN die Lösch-Beobachtung der alten YNAB-Id der zurückgeholten Seite, THEN ändert sie nichts.
- [ ] GIVEN ein Übertrag, der vor ledger-g6x1m gelöscht wurde (keine mit weggenommene Seite in BB bekannt), THEN
      verhält sich Wiederherstellen wie heute.
- [ ] Die Historie beider Buchungen nennt das Zurückholen. ADR-Nachtrag, README ledger nachgezogen.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Abgeteilt aus ledger-g6x1m am 2026-12-07 (Teil 2 des Schnitts im Modell). Eigener Teil, weil R2 in der Produktion
  eine YNAB-Buchung neu zuordnet (Szenario S14 im Modell). Vor dem Promoten an den Zeilen nach ledger-g6x1m nachsehen.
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
