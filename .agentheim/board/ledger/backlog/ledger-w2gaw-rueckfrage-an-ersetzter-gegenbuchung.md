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
tags: [captured, review]
related_adrs: []
related_research: []
prior_art: []
---

## Why
BB tauscht Gegenbuchungen aus, die Rückfrage hängt aber an der einzelnen Buchung. Vor dem Bau muss Roman entscheiden, was mit einer
offenen Frage geschieht: mit auf den Import übertragen oder sichtbar beenden.

## What
Befunde der Gruppe G3 aus dem Bestandsreview vom 2026-12-24, Bericht: `.agentheim/knowledge/reviews/2026-12-24-ledger.md`.

Offene Entscheidung für Roman, vor dem Bau: Geht eine offene Frage mit auf den Import über, oder endet sie sichtbar?
- src/Server/Ledger/Domain.fs:1730 | ledger-README „Rückfrage“ und „Import ersetzt Gegenbuchung“, ADR 0122, test-doctrine Punkt 4 | mittel | Beim Ersetzen durch den Import die offene Frage im selben Anhängen auf den Import übertragen oder ihr Ende sichtbar machen, mit Test in `LedgerCounterpartTakeoverTests.fs`.
  Roman fragt Lena zu einer Gegenbuchung, der nächste Abruf ersetzt sie: Die Frage verschwindet bei Lena ohne Ereignis und ohne Hinweis, eine noch nicht gesendete Nachricht entfällt. Von zwei Agents gemeldet. Ein Frage-Ereignis am Import muss vor `EntryTookOverTransferCounterpartOnImport` stehen, sonst sperrt es das Rückgängig.
- src/Server/Ledger/CommandHandlers.fs:1358 | ledger-README „Rückfrage“ und „Andere Seite nachführen“ | mittel | Beim erneuten Setzen desselben Ziels die eben weggenommene Gegenbuchung zurückholen (`TransferCounterpartRestoredInBb`), statt eine neue anzulegen.
  Übertrag über die Kategorie aufheben und „Rückgängig“: Die Gegenbuchung ist neu, Frage und Prüfvermerk der alten fehlen. Die Salden stimmen. Dasselbe folgt für Übertragszeilen (`splitCounterpartEvents`, Domain.fs:1861).
- src/Server/Ledger/CommandHandlers.fs:1128 | ledger-README „Betrag bearbeiten“, ADR 0092 Punkt 3 | mittel | In `planSplitCounterparts` eine abgeglichene Gegenbuchung ablehnen, wie `amountNotChangeableReason` beim ganzen Übertrag.
  Nur Altbestand aus YNAB. Gehört zur offenen Frage „Abgeglichene andere Seite eines alten Übertrags“ in der Kann-Sammlung, zusammen entscheiden.
- src/Server/NotificationWorker.fs:104 | ledger-README „Nachricht bei neuen Fragen“ | niedrig | Direkt vor dem Senden die offenen Fragen neu lesen, wie `LossStillCurrent` beim Bankverlust.
  Hängt der Push-Dienst bei einem früheren Gerät, kann das nächste eine schon erledigte Frage gemeldet bekommen.

## Acceptance criteria
- [ ] Wird im Refinement festgelegt.

## Notes
Erfasst über `quick-capture` am 2026-12-24 nach Romans Auswahl, roh und nicht verfeinert. Die Task ist bewusst groß, kleiner geschnitten wird im Refinement.
