---
id: ledger-s5ytq
title: "Verbundenes Paar: Verwerfen einer Erfassung löst die Verbindung statt die vorhandene Buchung wegzunehmen, und das Memo folgt nicht auf eine vorhandene Buchung (ohne YNAB-Ziel)"
status: done
type: bug
context: ledger
created: 2026-12-13
completed:
depends_on: [ledger-g4d0b, ledger-xbgv2]
blocks: []
tags: [uebertrag, gegenbuchung, ohne-ynab, memo, verwerfen]
related_adrs: ["0113", "0091", "0062"]
related_research: []
prior_art: [ledger-g4d0b, ledger-xbgv2, ledger-g6x1m, ledger-n2c7d]
---

## Why
Zwei Funde aus `/code-review 6af28b74..HEAD` (2026-12-13), beide nach ledger-g4d0b und ledger-xbgv2. Seitdem kann die
andere Seite eines Übertrags eine Buchung sein, die schon vorher im Kassenbuch stand (verbunden beim Setzen, oder ein
Import, der BBs Gegenbuchung ersetzt hat). Zwei Wege behandeln sie noch wie BBs eigene Gegenbuchung:

1. **Verwerfen nimmt eine echte Buchung mit (Geld).** `discardCapturedBooking` (`src/Server/Ledger/CommandHandlers.fs`
   um Zeile 3554) gibt der anderen Seite immer `CounterpartRemoved PartnerDiscarded`. Beispiel: Tagesgeld hat einen
   importierten Eingang +200 €. Roman erfasst −200 € auf dem Girokonto, setzt „Übertrag auf Tagesgeld“, BB verbindet den
   Import. Roman verwirft die Erfassung: der Bankimport ist weg, der Tagesgeld-Saldo 200 € zu niedrig.
2. **Memo überschreibt den Verwendungszweck.** `setEntryMemo` (um Zeile 5689) gibt der anderen Seite immer
   `MemoFollowed newMemo`. Bei einer verbundenen vorhandenen Buchung oder einem Import überschreibt das ihr Memo (etwa
   den Verwendungszweck der Bank), und nach dem Aufheben kommt es nicht zurück.

Roman hat am 2026-12-13 beide Fixes freigegeben, für 2 den Vorschlag „Memo folgt nur auf BBs eigene Gegenbuchung“.
Damit ändert sich die Festlegung aus ledger-g4d0b („danach wie bei jedem Paar“) für das Memo.

## What
Ohne YNAB-Ziel unterscheiden Verwerfen und Memo-Folge, ob die andere Seite **BBs eigene Gegenbuchung** ist (erstes
Ereignis `TransferCounterpartAddedInBb`) oder eine **vorhandene Buchung** (verbunden über `TransferCounterpartLinkedInBb`
oder ein Import, der eine Gegenbuchung ersetzt hat):

- **Verwerfen** einer Erfassung, deren andere Seite eine vorhandene Buchung ist, löst die Verbindung
  (`TransferPairChange.CounterpartUnlinked`, `TransferCounterpartUnlinkedInBb`, mit der Kategorie von vor dem Verbinden,
  wie Aufheben in ledger-g4d0b) statt sie wegzunehmen. Die vorhandene Buchung lebt weiter, ist kein Übertrag mehr, trägt
  ihren Payee, ihr Memo und ihre Kategorie von davor. Bei BBs eigener Gegenbuchung bleibt es beim Wegnehmen.
- **Memo-Folge** (`MemoFollowed`) gibt es nur noch, wenn die andere Seite BBs eigene Gegenbuchung ist. Eine vorhandene
  Buchung behält ihr Memo, egal an welcher Seite Roman das Memo ändert.
- Löschen bleibt wie heute (F3). Mit YNAB-Ziel ändert sich nichts.

## Acceptance criteria
- [ ] Regressionstest, vor dem Fix rot: Erfassung (Bargeld) mit Übertrag, verbunden mit einem Bankimport im Zielkonto;
      Verwerfen schreibt an der Erfassung das Verwerfen und an der anderen Seite `TransferCounterpartUnlinkedInBb`, kein
      `TransferCounterpartRemovedInBb`; der Import lebt, ist kein Übertrag, Payee, Memo und Kategorie von davor; Saldo des
      Zielkontos unverändert. Test im CommandHandler gegen die Speicher-Datenbank.
- [ ] Dasselbe, wenn die andere Seite eine Erfassung ist (verbunden, kein Bankimport), und wenn sie ein Import ist, der
      eine Gegenbuchung ersetzt hat (ledger-xbgv2).
- [ ] Verwerfen einer Erfassung, deren andere Seite BBs eigene Gegenbuchung ist, nimmt sie weiter weg (bestehender Test
      bleibt grün, sonst einer dazu).
- [ ] Regressionstest, vor dem Fix rot: Memo ändern an einer Seite eines verbundenen Paars lässt das Memo der vorhandenen
      Buchung unverändert, von beiden Seiten aus; nach dem Aufheben steht ihr ursprüngliches Memo noch da.
- [ ] Memo ändern an einer Seite, deren andere Seite ein Import ist, der eine Gegenbuchung ersetzt hat: das Memo des
      Imports bleibt (Test).
- [ ] Memo ändern an einer Seite, deren andere Seite BBs eigene Gegenbuchung ist: die Gegenbuchung trägt das neue Memo wie
      bisher (bestehender Test bleibt grün).
- [ ] Die Unterscheidung „BBs eigene Gegenbuchung oder vorhandene Buchung“ ist eine reine Funktion im Domain-Modul mit
      eigenem Test, und beide Wege nutzen sie.
- [ ] Gibt die Antwort des Verwerfens dem Client die andere Seite zurück (wie `OtherSideEntryId` in ledger-g4d0b), lädt
      der Client sie neu, wenn sie geladen ist; sonst ein Test, der zeigt, dass die Liste nach dem Verwerfen den neuen
      Stand der anderen Seite zeigt.
- [ ] README ledger: **Andere Seite nachführen**, **Erfasste Buchung verwerfen (Rückgängig)** und **Übertrag (Paar)**
      nennen beide Regeln; Nachtrag in ADR 0113 (Memo-Folge nur auf BBs eigene Gegenbuchung, Verwerfen löst bei einer
      vorhandenen Buchung). Delta durch `npm run check:readme-delta` mit `--unwired ledger-s5ytq` (ohne Aufrufer in der
      Produktion bis zum Schalter „ohne YNAB“).

## Notes
- Code-Orte: `discardCapturedBooking` und `setEntryMemo` in `src/Server/Ledger/CommandHandlers.fs`,
  `transferPairEvents`, `linkedPairCategoryOnUnlink`, `TransferPairChange` in `src/Server/Ledger/Domain.fs`.
- Dritter Fund aus demselben Review (Lösen bei Konten, die nur in BB geführt werden) steht schon in der Kann-Sammlung
  ledger und gehört nicht hierher.
- Keine sichtbare Oberfläche neu: Verwerfen meldet wie heute (Rückgängig an „✓ Angelegt“).

## Verifier note (iteration 1)
REASONS:
- Check 5 (README sync): README_DELTA lässt den Key-commands-Eintrag *ErfassteBuchungVerwerfen* (README ledger um Zeile 449) veraltet: dort steht ohne Ausnahme, dass ohne YNAB-Ziel bei einem ganzen Übertrag `TransferCounterpartRemovedInBb` die andere Seite wegnimmt; nach dem Diff schreibt `discardCapturedBooking` bei `WithExistingEntry` `TransferCounterpartUnlinkedInBb`. Die Liste „zusätzlich abgelehnt werden …“ nennt `discardUnlinkAccountUnknownText` nicht.
- Alles andere PASS: `BB_VERIFY_FULL=1 ./verify.sh` VERIFY: PASS (dotnet 7286, node 465), check:readme-delta Exit 0, jedes Kriterium mit Test, Regressionstests wären auf altem Code rot.
SUGGESTED_FIX: Eine vierte Op im README_DELTA (oder ein ALT/NEU-Paar) für *ErfassteBuchungVerwerfen*: vorhandene andere Seite (`transferPairOrigin`) bekommt `TransferCounterpartUnlinkedInBb` statt Wegnehmen, Ablehnungsliste um `discardUnlinkAccountUnknownText` ergänzt, beides mit „ledger-s5ytq, ohne Aufrufer in der Produktion bis zum Schalter „ohne YNAB““. check:readme-delta mit `--unwired ledger-s5ytq` neu laufen lassen. Quellcode unverändert lassen (Ausnahme aus CLAUDE.md für reine RESULT-Block-Wiederholung).
ITERATION_HINT: likely-fixable

## Outcome

Ohne YNAB-Ziel unterscheiden Verwerfen und Memo jetzt, ob die andere Seite eines Übertrags BBs eigene Gegenbuchung ist oder eine vorhandene Buchung. Vorhanden heißt: beim Setzen verbunden (ledger-g4d0b) oder ein Import, der die Gegenbuchung ersetzt hat (ledger-xbgv2). Ist sie vorhanden, löst Verwerfen einer Erfassung die Verbindung, statt die Buchung wegzunehmen. Sie lebt dann weiter, ist kein Übertrag mehr und trägt Payee, Memo und Kategorie von davor; der Saldo ihres Kontos bleibt. Das Memo folgt in so einem Paar in keine Richtung. Bei BBs eigener Gegenbuchung bleibt beides wie bisher. Löschen (F3) und der Weg mit YNAB-Ziel ändern sich nicht. Bis zum Schalter „ohne YNAB“ hat das in der Produktion keinen Aufrufer.

Gebaut:
- Domäne (`src/Server/Ledger/Domain.fs`): die reine Funktion `transferPairOrigin` mit dem Typ `TransferPairOrigin` (`WithOwnCounterpart` oder `WithExistingEntry of categoryOnUnlink`). „Verbunden“ erkennt sie über `linkedPairCategoryOnUnlink` und übernimmt dessen Kategorie. „Ersetzt“ heißt: das jüngste paarbildende Ereignis einer Seite ist `EntryTookOverTransferCounterpartOnImport` und zeigt auf die andere Seite. Ist die andere Seite der Import, ist die Kategorie danach keine, denn ein Import entsteht ohne. Alles andere zählt als `WithOwnCounterpart`, auch ein zurückgenommenes Ersetzen und Paare aus der Zeit mit YNAB-Ziel, damit diese sich wie bisher verhalten. Die beiden privaten Hilfen `lastTransferPairShaping` und `categoryBeforeTransferSet` sind aus `linkedPairCategoryOnUnlink` herausgezogen, ohne dass sich dort etwas am Verhalten ändert. Dazu der neue Satz `discardUnlinkAccountUnknownText`.
- Befehle (`src/Server/Ledger/CommandHandlers.fs`): Die Hilfe `transferPairOriginOf` lädt die Ereignisse beider Seiten.
  - `discardCapturedBooking` ohne Ziel: bei `WithExistingEntry` stehen `EntryDiscardedInBb` und `CounterpartUnlinked` (`TransferCounterpartUnlinkedInBb` mit der Kategorie von davor) in einem Anhängen. Fehlt das Konto der Erfassung im Kassenbuch, lehnt der Befehl ohne Ereignis ab.
  - `setEntryMemo` ohne Ziel: `MemoFollowed` nur noch bei `WithOwnCounterpart`.
- Client: keine Änderung. Die Antwort des Verwerfens bleibt `unit`. Nach `CapturedDiscarded Ok` lädt der Client die Liste und die Kontostände neu (`RefreshEntries`, `LoadBalances`, belegt in `LedgerBackgroundRefreshTests` „Nachladen nach eigenen Aktionen“). Der neue Test „Liste des Zielkontos nach dem Verwerfen“ zeigt, dass diese Lesesicht danach den neuen Stand der anderen Seite liefert.

Tests (`src/Tests/LedgerLinkedPairDiscardMemoTests.fs`, 14):
- rein: `transferPairOrigin` für BBs eigene Gegenbuchung (von beiden Seiten), verbunden (von beiden Seiten, mit Kategorie), Import ersetzt (von beiden Seiten), Ersetzen zurückgenommen und ein Paar aus der YNAB-Zeit.
- Handler gegen die In-Memory-DB:
  - Verwerfen, wenn die andere Seite ein verbundener Bankimport, eine verbundene Erfassung oder ein Import ist, der die Gegenbuchung ersetzt hat: an der anderen Seite steht `TransferCounterpartUnlinkedInBb`, kein `TransferCounterpartRemovedInBb`. Sie lebt, ist kein Übertrag, Payee, Memo und Kategorie sind die von davor, der Saldo des Zielkontos bleibt.
  - Verwerfen bei BBs eigener Gegenbuchung nimmt sie weiter weg.
  - Ablehnung, wenn das Konto fehlt.
  - Lesesicht der Liste nach dem Verwerfen.
  - Memo im verbundenen Paar von beiden Seiten aus, danach Aufheben: das ursprüngliche Memo steht noch da.
  - Memo bei einem Import, der ersetzt hat, von beiden Seiten aus.
  - Memo bei BBs eigener Gegenbuchung folgt von beiden Seiten aus.
- Bestehende Tests sind unverändert grün, darunter „eine von BB angelegte Gegenbuchung: … Memo …“ (`LedgerTransferPairWithoutYnabTests`) und die Verwerfen-Tests in `LedgerEntryDeletionTests` und `LedgerSplitTransferWithoutYnabTests`.
- Rot vor dem Fix: Die Tests liefen zuerst gegen einen Platzhalter (`transferPairOrigin` lieferte immer `WithOwnCounterpart`, die Handler waren unverändert). Rot waren dabei 9 von 14: die drei Verwerfen-Fälle mit vorhandener Buchung (an der anderen Seite stand `TransferCounterpartRemovedInBb`), die Lesesicht, beide Memo-Fälle (das Memo der vorhandenen Buchung war überschrieben), die Ablehnung bei fehlendem Konto und zwei reine Fälle. Grün waren schon die drei Fälle, die das bisherige Verhalten festhalten.

Vom Worker entschieden (die Task ließ es offen), Prüflisten-Punkt (b):
- Die Memo-Regel gilt je Paar und nicht je Richtung. Mit Gegenbuchung folgt das Memo in beide Richtungen, auch von der Gegenbuchung zur Quelle (bestehender Test „Memo an der Quelle nachgeführt“). Mit vorhandener Buchung folgt es in keine Richtung, auch nicht vom Import zur Partnerseite. Nach dem Wortlaut „Memo folgt nur auf BBs eigene Gegenbuchung“ hätte die Quelle ein Memo von der Gegenbuchung nicht mehr bekommen. Das hätte das Verhalten jedes normalen Übertrags geändert, und das war nicht Teil der Task.
- Ein Paar aus der Zeit mit YNAB-Ziel (vom Spiegel beobachtet, ohne `TransferCounterpartAddedInBb`) zählt als Paar mit Gegenbuchung, verhält sich also wie bisher. Erkannt wird nur, was eindeutig eine vorhandene Buchung ist.
- Neuer Satz bei fehlendem Konto der Erfassung: „Das Konto dieser Buchung fehlt im Kassenbuch. Die Buchung lässt sich so nicht verwerfen.“ (nach dem Muster von `transferUnlinkAccountUnknownText`).

Gate: `BB_VERIFY_FULL=1 ./verify.sh` im Worktree ergab `VERIFY: PASS` (dotnet 7286 grün, 17 opt-in übersprungen, node 465 grün). Keine sichtbare UI-Änderung, Sweeps nicht nötig.

README-Gate: `npm run check:readme-delta -- --bc ledger --delta <datei> --unwired ledger-s5ytq --hand <datei>` endet mit Exit 0 (2 Handänderungen angewendet). Der Bullet **Übertrag (Paar)** ist per replace nicht erreichbar (der Anker „Übertrag“ trifft einen früheren Bullet), und der Key-commands-Eintrag *ErfassteBuchungVerwerfen* hat keinen fetten Kopf. Beide stehen deshalb als Handänderung unten. Liste „ganz nachlesen“:
- KategorieÄndern (Key commands): passt.
- ÜbertragSetzen (Key commands): passt.
- ErfassteBuchungVerwerfen (Key commands): nachgezogen (Handänderung unten, nach Verifier-FAIL in Iteration 1): Lösen statt Wegnehmen bei einer vorhandenen anderen Seite, dazu `discardUnlinkAccountUnknownText` in der Liste der Ablehnungen.
- TransferCounterpartLinkedInBb (Key events): passt.
- EntryImportedFromIng (Ereignisse): passt.
- Von Hand nachgelesen, weil sie Verwerfen oder Memo nennen: *BuchungÄndern* (Key commands), *EntryMemoChangedInBb* und *TransferCounterpartAddedInBb* / *TransferCounterpartRemovedInBb* (Key events), `EntryMemoChangedInBb` und `TransferCounterpartRemovedInBb` (Ereignisse): passt. Sie beschreiben das Ereignis oder den Befehl, nicht, wann die andere Seite folgt.

Handänderungen README ledger:
- ALT: und Aufheben löst ein so verbundenes Paar immer (ledger-g4d0b, ohne Aufrufer in der Produktion bis zum Schalter „ohne YNAB“).
  NEU: und Aufheben löst ein so verbundenes Paar immer (ledger-g4d0b, ohne Aufrufer in der Produktion bis zum Schalter „ohne YNAB“). Ist die andere Seite eine vorhandene Buchung (verbunden beim Setzen oder ein Import, der BBs Gegenbuchung ersetzt hat), löst Verwerfen ohne YNAB-Ziel die Verbindung, statt sie wegzunehmen, und das Memo folgt in keine Richtung; beides gilt nur bei BBs eigener Gegenbuchung wie bisher (`transferPairOrigin`, ledger-s5ytq, ohne Aufrufer in der Produktion bis zum Schalter „ohne YNAB“).
- ALT: bei einem ganzen Übertrag nimmt `TransferCounterpartRemovedInBb` die andere Seite im selben Anhängen weg (ledger-n2c7d, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7); zusätzlich abgelehnt werden ein offener Ersatz (`replacementPendingWithoutYnabReason`), ein ganzer Übertrag ohne bekannte andere Seite (`transferPartnerUnknownReason`)
  NEU: bei einem ganzen Übertrag nimmt `TransferCounterpartRemovedInBb` die andere Seite im selben Anhängen weg (ledger-n2c7d, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7), ist sie eine vorhandene Buchung (verbunden oder ein Import, der die Gegenbuchung ersetzt hat, `transferPairOrigin`), löst `TransferCounterpartUnlinkedInBb` mit ihrer Kategorie von davor stattdessen die Verbindung (ledger-s5ytq, ohne Aufrufer in der Produktion bis zum Schalter „ohne YNAB“); zusätzlich abgelehnt werden ein offener Ersatz (`replacementPendingWithoutYnabReason`), ein ganzer Übertrag ohne bekannte andere Seite (`transferPartnerUnknownReason`), eine vorhandene andere Seite, wenn das Konto der Erfassung im Kassenbuch fehlt (`discardUnlinkAccountUnknownText`, ledger-s5ytq, ohne Aufrufer in der Produktion bis zum Schalter „ohne YNAB“)

Nachtrag zu ADR 0113 (bitte als Abschnitt anhängen):

## Nachtrag 2026-12-13 (ledger-s5ytq): Verwerfen und Memo bei einer vorhandenen Buchung als anderer Seite
Ohne YNAB-Ziel unterscheidet `Ledger.Domain.transferPairOrigin`, ob ein Paar BBs eigene Gegenbuchung hat oder eine vorhandene Buchung. Eine vorhandene Buchung ist entweder beim Setzen verbunden (`linkedPairCategoryOnUnlink` erkennt das Paar) oder ein Import, der die Gegenbuchung ersetzt hat (das jüngste paarbildende Ereignis einer Seite ist `EntryTookOverTransferCounterpartOnImport` auf die andere). Alle anderen Paare zählen als Paare mit eigener Gegenbuchung, auch nach einem zurückgenommenen Ersetzen und aus der Zeit mit YNAB-Ziel. Verwerfen einer Erfassung, deren andere Seite eine vorhandene Buchung ist, löst die Verbindung (`TransferCounterpartUnlinkedInBb` mit der Kategorie von davor; ein Import, der ersetzt hat, bleibt ohne Kategorie), statt sie wegzunehmen. Sie lebt weiter, ist kein Übertrag mehr und behält Payee und Memo. Fehlt das Konto der Erfassung im Kassenbuch, lehnt Verwerfen ohne Ereignis ab. Das Memo folgt nur im Paar mit BBs eigener Gegenbuchung, dort in beide Richtungen; im Paar mit einer vorhandenen Buchung folgt es in keine Richtung. Damit gilt für das Memo nicht mehr der Satz aus dem Nachtrag ledger-g4d0b, nach dem Verbinden verhalte sich das Paar wie jedes andere (Entscheidung Roman 2026-12-13). Löschen bleibt wie in F3, mit YNAB-Ziel ändert sich nichts. In der Produktion hat der Fall ohne Ziel bis zum Schalter „ohne YNAB“ keinen Aufrufer.

Vorschläge für die Kann-Sammlung ledger: keine.
