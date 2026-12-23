---
id: ADR-0122
title: Rückfrage an einen Nutzer als Ereignis der Buchung, alte Lena-Flags werden gedeutet
scope: ledger
status: accepted
date: 2026-12-23
supersedes: [0056, 0061, 0064]
superseded_by: []
amends: [0083, 0087]
related_tasks: [ledger-p2hd0, ledger-g6jy5, ledger-g47hp]
related_adrs: [0013, 0056, 0061, 0064, 0083, 0087, 0093, 0119, 0121]
related_research: []
---

# ADR-0122: Rückfrage an einen Nutzer als Ereignis der Buchung, alte Lena-Flags werden gedeutet

## Context

„Lena fragen“ setzte ein Flag mit dem Namen „Lena“ und einer Farbe aus den Einstellungen (ADR 0056, 0061, 0064). Das kam aus
YNAB, das seit ADR 0119 ausgebaut ist. Das Flag kennt genau eine Person und sagt nicht, wer gefragt hat. Seit ADR 0121 gibt
es Nutzer, und Lena entscheidet selbst in BB. Eine Rückfrage soll von jedem an jeden gehen können, ohne Fragetext und Antwort.

Im Log stehen Lena-Flags in vier Ereignistypen: `EntryObservedInYnab`, `EntryImportedFromComdirect`,
`EntryFlagChangeObservedInYnab` und `EntryFlagChangedInBb`. Das Log ist append-only.

## Decision

1. **Die Rückfrage steht als Ereignis im Strom der Buchung**, obwohl sie kein Geld bewegt. Das ist eine Ausnahme von
   ADR 0083: Die Lena-Fragen stehen schon dort, eine Historie mit alten und ohne neue Fragen wäre falsch. Vier Ereignisse:
   `EntryQuestionAsked` (`questionId`, `askedUserId`), `EntryQuestionWithdrawn` und `EntryQuestionResolved` (`questionId`),
   `EntryQuestionReopened` (`questionId`, `askedUserId`, `askedByUserId`, `askedAt`).
2. **Die Payload nennt nur Ids.** ADR 0083 verlangt Name und Id. Nutzer werden nie gelöscht (ADR 0121), deshalb reicht die Id
   wie bei `actor_ref`, und eine Umbenennung wirkt auf alte Einträge.
3. **`Reopened` trägt Fragenden und Zeitpunkt**, sonst würde die Gefragte durch ihr eigenes Rückgängig zur Fragenden. Die
   `questionId` bleibt gleich, damit eine wieder geöffnete Frage nicht als neue zählt (für die Nachricht aus ledger-g47hp).
4. **Höchstens eine offene Frage je Buchung** (`Entry.OpenQuestion`). Einen anderen zu fragen ersetzt sie in einem Ereignis,
   denselben zu fragen schreibt nichts, sich selbst zu fragen wird abgelehnt.
5. **„Erledigt“ nur durch den Gefragten, „Zurücknehmen“ durch alle anderen.** Eine Fachregel, kein Schutz (ADR 0121).
6. **Schließen und Rückgängig nennen die erwartete `questionId`.** Ist inzwischen eine andere offen, wird abgelehnt. Das
   Rückgängig nennt nur die frühere Id, Fragenden und Zeitpunkt liest der Server aus dem Log.
7. **Alte Flags deutet `apply`, es entstehen keine neuen Ereignisse.** Ein neuer Flag-Name „Lena“ (ohne Rand, ohne Groß- und
   Kleinschreibung) ist eine Frage von Roman an Lena mit dem Zeitpunkt des Ereignisses und der Id der Buchung als
   `questionId`. Ein vorher gesetztes anderes Flag bleibt daneben stehen. Jeder andere neue Flag-Stand ist das Flag und beendet
   diese Frage. Wechselt bei „Lena“ nur die Farbe, behält die Frage ihr erstes Datum. `FlagColor` und `FlagName` tragen nur noch
   *Markiert*.
8. **Der Zustand wird beim Start einmal aus dem Log neu geschrieben**: Log falten, Flag- und Frage-Spalten abweichender
   Buchungen schreiben, gegen das Replay vergleichen, Marke `lena-flags-to-questions`, alles in einer Transaktion. Eine
   Abweichung bricht den Start ab.
9. **Die Farbe ist das feste Token `--color-question`**, nur im Flag-Symbol und im Block der offenen Frage. `lena_flag_color`
   wird einmal gelöscht. Das ändert ADR 0087 Punkt 8.

## Consequences

### Positive
- Jeder kann jeden fragen, die Historie nennt beide. Ein weiterer Nutzer braucht keinen Code.
- Eine inzwischen geänderte Frage wird nicht überschrieben, das alte `restoreFlag` prüfte das nicht.
- Prüfvermerk, Kategorie und *Markiert* bleiben von einer Frage unberührt.

### Negative
- Älterer Code kennt die neuen Ereignistypen nicht. Vor dem Deploy braucht es eine Sicherung der Datenbank, ein Rückbau geht
  nur mit ihr.
- `apply` und die Sätze der Historie behalten die Deutung des Namens „Lena“, solange die alten Ereignisse im Log stehen.
- Der erste Start faltet das ganze Log einmal zusätzlich.

### Neutral
- Offene Fragen an gelöschten oder wartenden Buchungen bleiben im Zustand, Liste und Zähler blenden sie aus.

## Alternatives considered

- **Rückfrage als Zustand (streng nach ADR 0083):** Die alten Fragen blieben in der Historie, die neuen fehlten.
- **SQL-UPDATE der Spalten:** Ein *Markiert* unter „Lena“ und das Datum der Frage stehen nur im Log, und SQL-`trim` nimmt
  weniger Leerraum weg als .NET. Replay und Zustand liefen auseinander.
- **Neue Ereignisse beim Start:** Das jüngste Ereignis am Import entscheidet, ob eine ersetzte Gegenbuchung zurückgeholt werden
  kann. Ein Ereignis der Umstellung sperrte das. Dazu käme ein falsches Fragedatum.
- **Name und Id in der Payload:** Schützt nur gegen gelöschte Nutzer, die es nicht gibt.
