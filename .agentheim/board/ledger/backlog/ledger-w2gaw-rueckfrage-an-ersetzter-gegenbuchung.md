---
id: ledger-w2gaw
title: "Rückfrage und Prüfstand an einer Gegenbuchung, die BB ersetzt oder neu anlegt"
status: backlog
type: bug
context: ledger
created: 2026-12-24
completed:
depends_on: []
blocks: []
tags: [review, rueckfrage, uebertrag]
related_adrs: [0113, 0121, 0122, 0124]
related_research: []
prior_art: [ledger-xbgv2, ledger-p2hd0, ledger-w4r8t, ledger-g6x1m]
---

## Why
BB tauscht Gegenbuchungen aus, die Rückfrage hängt aber an der einzelnen Buchung. Eine offene Frage geht
dabei heute ohne Hinweis verloren.

## What
1. **Der Abruf ersetzt eine Gegenbuchung mit offener Frage:** Die Frage geht auf den Import über (Roman, 2026-12-24).
2. **Übertrag aufheben und „Rückgängig“:** BB holt die eben weggenommene Gegenbuchung zurück, statt eine neue anzulegen. Frage,
   Prüfvermerk und Memo sind damit wieder da.

## Acceptance criteria

**Ersetzen durch den Abruf**
- [ ] Trägt die ersetzte Gegenbuchung eine offene Frage, trägt der Import sie danach: dieselbe `questionId`, derselbe Fragende, Gefragte und Zeitpunkt. Sie steht in Liste, Zähler, „Zu tun“ und „Fragen an dich“ genau einmal.
- [ ] Das geschieht im selben Anhängen wie das Ersetzen, und das Ereignis zur Frage steht am Import vor `EntryTookOverTransferCounterpartOnImport`. Sonst wäre „Rückgängig“ gesperrt.
- [ ] Die Historie des Imports zeigt die Frage.
- [ ] Eine schon gemeldete Frage löst keine zweite Nachricht aus, eine noch nicht gemeldete kommt wie vorgesehen.
- [ ] „Erledigt“ am Import schließt die Frage.
- [ ] Ohne offene Frage entstehen dieselben Ereignisse wie heute. Memo und Prüfvermerk gehen weiter nicht über.

**„Rückgängig“ des Ersetzens**
- [ ] Die Frage ist danach an der Gegenbuchung offen und am Import nicht mehr, auch nachdem der Import mit „Ist neu“ freigegeben ist.
- [ ] Ist die Frage am Import inzwischen erledigt, zurückgenommen oder neu gestellt, lehnt BB das Rückgängig ab wie nach jeder anderen Änderung am Import.

**Übertrag aufheben und „Rückgängig“**
- [ ] Wird ein Übertrag aufgehoben und danach dasselbe Ziel wieder gesetzt, lebt die weggenommene Gegenbuchung mit derselben Id wieder auf (`TransferCounterpartRestoredInBb`), mit offener Frage, Prüfvermerk und Memo. Es entsteht keine zweite.
- [ ] Das gilt nur, wenn die Gegenbuchung durch das Aufheben wegfiel, seitdem kein weiteres Ereignis trägt, im Konto des Ziels steht und ihr Betrag noch der Gegenbetrag ist. Sonst legt BB wie heute eine neue an.
- [ ] Steht im Zielkonto inzwischen eine passende echte Buchung, verbindet BB wie heute diese (ledger-g4d0b).
- [ ] Nach Aufheben und Rückgängig stimmen die Kontostände beider Konten mit denen vor dem Aufheben überein, und beide Seiten verweisen aufeinander.

**Tests und Doku**
- [ ] Regressionstests gegen die In-Memory-DB, vor dem Fix rot, mit Kommentar zum Bug (Doktrin Punkt 8): die Frage beim Ersetzen in `LedgerCounterpartTakeoverTests.fs`, das Rückgängig des Übertrags bei den Übertragstests. Je ein Fall ohne Frage bleibt grün.
- [ ] Ein aus dem Log neu aufgebauter Zustand gleicht dem laufend geführten, für beide Wege.
- [ ] ADR 0122 bekommt einen Nachtrag zum Übergang der Frage. Die ledger-README beschreibt beides unter **Rückfrage**, **Import ersetzt Gegenbuchung** und **Gegenbuchung in BB**.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Quelle: Bestandsreview vom 2026-12-24, G3, `.agentheim/knowledge/reviews/2026-12-24-ledger.md`. Die Befunde:

- src/Server/Ledger/Domain.fs:1730 | ledger-README „Rückfrage“ und „Import ersetzt Gegenbuchung“, ADR 0122, test-doctrine Punkt 4 | mittel | Beim Ersetzen durch den Import die offene Frage im selben Anhängen auf den Import übertragen oder ihr Ende sichtbar machen, mit Test in `LedgerCounterpartTakeoverTests.fs`.
  Roman fragt Lena zu einer Gegenbuchung, der nächste Abruf ersetzt sie: Die Frage verschwindet bei Lena ohne Ereignis und ohne Hinweis, eine noch nicht gesendete Nachricht entfällt. Von zwei Agents gemeldet. Ein Frage-Ereignis am Import muss vor `EntryTookOverTransferCounterpartOnImport` stehen, sonst sperrt es das Rückgängig.
- src/Server/Ledger/CommandHandlers.fs:1358 | ledger-README „Rückfrage“ und „Andere Seite nachführen“ | mittel | Beim erneuten Setzen desselben Ziels die eben weggenommene Gegenbuchung zurückholen (`TransferCounterpartRestoredInBb`), statt eine neue anzulegen.
  Übertrag über die Kategorie aufheben und „Rückgängig“: Die Gegenbuchung ist neu, Frage und Prüfvermerk der alten fehlen. Die Salden stimmen. Dasselbe folgt für Übertragszeilen (`splitCounterpartEvents`, Domain.fs:1861).

- Ein vorhandenes Ereignis passt: `EntryQuestionReopened` trägt Id, Gefragten, Fragenden und Zeitpunkt und setzt die Frage in `apply`. In der Historie heißt es heute „Frage wieder offen“; ob das am Import stimmt oder ein eigenes Ereignis klarer ist, entscheidet der Worker und nennt es im OUTCOME.
- Die weggenommene Gegenbuchung behält ihre Frage im Zustand, sie ist nur ausgeblendet. Beim Rückgängig des Ersetzens reicht deshalb, dass `CounterpartTakeoverRevokedInBb` die Frage am Import wegnimmt.
- Gemeldete Fragen merkt sich `question_notifications` über die `question_id`, dieselbe Id verhindert die zweite Nachricht.
- Actor beim Ersetzen ist der des Imports, Fragender bleibt der Nutzer aus der Frage (ADR 0121).
- Kein sichtbarer neuer Baustein, keine Skizze.
- Nicht Teil der Task, steht in der Kann-Sammlung ledger: dasselbe Rückgängig bei Übertragszeilen einer Aufteilung (Punkt 33), die Frage kurz vor dem Senden neu lesen (Punkt 34), abgeglichene Gegenbuchungen einer Aufteilung („Fragen an Roman“).
