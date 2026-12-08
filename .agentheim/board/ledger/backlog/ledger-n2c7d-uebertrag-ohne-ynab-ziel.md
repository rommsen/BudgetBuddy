---
id: ledger-n2c7d
title: "Überträge ohne YNAB-Ziel: BB führt beide Seiten allein, die Ablehnungen „ohne YNAB noch nicht“ für ganze Überträge fallen"
status: backlog
type: feature
context: ledger
created: 2026-12-07
completed:
depends_on: [ledger-g6x1m]
blocks: []
tags: [etappe-4, ohne-ynab, uebertrag, gegenbuchung, server]
related_adrs: ["0112", "0016", "0021", "0089", "0091", "0092", "0106"]
related_research: ["ledger-gegenbuchung-in-bb-taktisches-modell-2026-12-07"]
prior_art: [ledger-a7k4t, ledger-h5d2n]
---

## Why
Etappe 4 Punkt 4 (ADR 0112). Seit ledger-p4n7c, ledger-t8k2h und ledger-h5d2n lehnt ohne YNAB-Ziel alles ab, was einen
ganzen Übertrag anfasst, weil die Gegenbuchung fehlte. Mit ledger-g6x1m führt BB beide Seiten selbst.
Diese Task hebt die Ablehnungen auf.

## What
- Ohne YNAB-Ziel schreiben Übertrag setzen, Ziel wechseln, Aufheben, Betrag ändern, „Neue Buchung“ als Übertrag,
  Verwerfen, Löschen und Wiederherstellen die Ereignisse beider Seiten in einem Anhängen, ohne YNAB-Aufruf, ohne
  Fehlschlag, ohne Spiegel-Auslöser. `TransferPayeeId = None`. Der Betrag der anderen Seite folgt im selben Anhängen.
- Die Sätze `transferTargetWithoutYnabReason`, `transferClearWithoutYnabReason`, `amountTransferWithoutYnabReason`,
  `bookingTransferWithoutYnabReason`, `discardTransferWithoutYnabReason`, `deleteTransferWithoutYnabReason` und
  `restoreTransferWithoutYnabReason` entfallen für ganze Überträge.
- Kennt BB die andere Seite nicht (Alt-Übertrag ohne Verweis), lehnen Ziel wechseln, Aufheben, Löschen und Verwerfen
  ohne Ziel mit festem Satz ab.
- Wiederherstellen ohne Ziel holt die mit weggenommene andere Seite zurück (übernommen aus ledger-r8b3k am
  2026-12-08, R2): `EntryRestoredInBb` Version 3 mit `CounterpartEntryId`, ältere Versionen lesen sich unverändert;
  `TransferCounterpartRestoredInBb` bringt dieselbe Buchung zurück, mit Bank-Referenz, `import_id`, Payee und
  Prüfvermerk.
- Mit YNAB-Ziel bleibt Wiederherstellen beim Stand nach ledger-g6x1m: YNAB legt die andere Seite neu an, der Spiegel
  bringt sie als neue Buchung, die Bank-Referenz eines mit weggenommenen Imports geht dabei verloren (hingenommen bis
  zum Schalter, Roman 2026-12-08). Beim Verfeinern am Code prüfen.
- R1 gilt auch ohne Ziel. Übertragszeilen im Split lehnen weiter ab (ledger-s2f8v).

## Acceptance criteria
- [ ] GIVEN kein YNAB-Ziel, WHEN Roman an einer Seite einen Übertrag setzt, das Ziel wechselt, aufhebt, löscht,
      verwirft, wiederherstellt oder den Betrag ändert, THEN schreibt BB die Ereignisse beider Seiten in einem Schritt,
      ohne YNAB-Aufruf, ohne Fehlschlag, ohne Spiegel-Auslöser; die Salden beider Konten stimmen sofort.
- [ ] GIVEN kein YNAB-Ziel und eine Seite, deren andere Seite BB nicht kennt, THEN lehnen Ziel wechseln, Aufheben,
      Löschen und Verwerfen mit festem Satz ab, ohne Ereignis.
- [ ] GIVEN kein YNAB-Ziel und die wegfallende Seite ist ein Bankimport, THEN lehnen Ziel wechseln und Aufheben wie mit
      Ziel ab (R1).
- [ ] GIVEN kein YNAB-Ziel, eine Seite eines Übertrags wurde gelöscht und die andere mit weggenommen, WHEN Roman
      „Rückgängig“ wählt, THEN stehen beide Seiten wieder da, die andere mit Bank-Referenz, `import_id`, Payee und
      Prüfvermerk; die Historie beider Buchungen nennt das Zurückholen.
- [ ] GIVEN ein Übertrag, der vor ledger-g6x1m gelöscht wurde (keine mit weggenommene Seite in BB bekannt), THEN
      verhält sich Wiederherstellen wie heute.
- [ ] Übertragszeilen im Split lehnen weiter ab.
- [ ] Mit YNAB-Ziel ändert sich nichts (bestehende Tests nur im Aufbau geändert).
- [ ] README ledger nachgezogen, jeder Satz zum Fall ohne Ziel mit „ohne Aufrufer in der Produktion bis Etappe 4
      Punkt 7“. Nachträge in ADR 0112 und im ADR aus ledger-g6x1m.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- 2026-12-08 (Roman): Neue Fähigkeiten werden nur noch für den Fall ohne YNAB-Ziel gebaut, mit Ziel bleibt der heutige
  Stand (ADR 0112, Nachtrag 2026-12-08). ledger-r8b3k (Wiederherstellen mit Ziel samt Spiegel-Verknüpfung) ist deshalb
  gestrichen, sein BB-Teil steht hier. Vor dem Promoten verfeinern und an den Zeilen nach ledger-g6x1m nachsehen.
- Abgeteilt aus ledger-g6x1m am 2026-12-07 (Teil 3 des Schnitts im Modell). Risiko niedrig, der Fall ohne Ziel hat bis
  Etappe 4 Punkt 7 keinen Aufrufer in der Produktion.
- Aus dem Review-Lauf über ledger-p4n7c: `setEntryAmount` lehnt den Betrag eines ganzen Übertrags ohne YNAB-Ziel ab,
  weil `followTransferCounterpart` nur bei `AmountSent` läuft. Hier: ohne Ziel zieht der Betrag die andere Seite in BB
  nach.
- Bekannt und hingenommen (ADR 0112): Rückweg nach einem Probelauf ohne YNAB (S11 im Modell).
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
