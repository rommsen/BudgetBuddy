---
id: ledger-v7h3c
title: "Übertrag aufheben mit gescheitertem PUT: die andere Seite ist in BB schon weg, erneutes Setzen legt eine dritte Buchung an"
status: backlog
type: bug
context: ledger
created: 2026-12-08
completed:
depends_on: []
blocks: []
tags: [etappe-4, uebertrag, gegenbuchung, aufheben, fehlschlag, server]
related_adrs: ["0113", "0089", "0092"]
related_research: ["ledger-gegenbuchung-in-bb-taktisches-modell-2026-12-07"]
prior_art: [ledger-g6x1m, ledger-qvjvs]
---

## Why
Fund aus dem Review-Lauf über ledger-g6x1m (Gegenbuchung eines Übertrags in BB), review-backend, am Code nachgelesen,
nicht ausgeführt. `clearTransfer` (`src/Server/Ledger/CommandHandlers.fs`) schreibt `EntryTransferTargetClearedInBb`
und `TransferCounterpartRemovedInBb` vor dem PUT. Scheitert der PUT, ist die andere Seite in BB gelöscht, in YNAB lebt
sie weiter. Der Saldo ihres Kontos weicht ab, bis „Erneut senden“ an der handelnden Seite gelingt; der Hinweis steht nur
dort. Das ist derselbe Zwischenzustand wie beim Zielwechsel und beim Memo (ADR 0113, Negative) und für sich hinnehmbar.

Verfälschend ist der Folgefall: Setzt Roman an der handelnden Seite wieder dasselbe Ziel, bevor „Erneut senden“ gelungen
ist, zählt die gelöschte andere Seite nicht als Partner. `targetPairEvents` legt eine neue Gegenbuchung an. YNAB hat den
Übertrag nie aufgehoben, legt also keine neue Gegenbuchung an, und die alte ist mit der in BB gelöschten Buchung
verknüpft. Die neue wartet dauerhaft (`AwaitsCounterpartLink`), ohne Hinweis.

## What
Offen, braucht Modeling. Mögliche Wege:
- Setzen eines Übertrags lehnt ab, solange an der Buchung ein Fehlschlag aus einem Aufheben offen ist („Erst erneut
  senden“).
- Erneutes Setzen desselben Ziels holt die weggenommene andere Seite zurück, statt eine neue anzulegen (nah an
  ledger-r8b3k, Wiederherstellen holt die andere Seite zurück).
- Das Wegnehmen erst nach gelungenem PUT schreiben, wie beim Betrag (ADR 0092). Kostet: das Paar ist in BB dazwischen
  halb verknüpft.

## Acceptance criteria
- [ ] Ein Test stellt den Folgefall nach (Aufheben, PUT scheitert, dasselbe Ziel neu setzen) und zeigt den heutigen
      Stand, bevor ein Weg gewählt wird.
- [ ] Nach dem gewählten Weg gibt es je Konto genau eine Buchung des Übertrags, verknüpft mit YNABs Buchung.

## Notes
Roh erfasst, vor dem Promoten verfeinern. Vor dem Schalter „ohne YNAB“ (Etappe 4 Punkt 7) entscheiden, weil der Fall
ohne Ziel keinen PUT hat und damit entfällt.
