---
id: ADR-0127
title: Erwartete Einnahmen sind Zustand und ändern nur das Urteil über ein Minus, angelegt werden sie aus einer Buchung
scope: budgeting
status: accepted
date: 2027-01-01
supersedes: []
superseded_by: []
related_tasks: [budgeting-sctz7, budgeting-wht0m]
related_adrs: [0037, 0063, 0075, 0083, 0087, 0104, 0107]
related_research: [ynab-funktionen-katalog-2026-12-11]
---
# ADR-0127: Erwartete Einnahmen sind Zustand und ändern nur das Urteil

Von Roman freigegeben am 2027-01-01, mit der Skizze `design/skizzen/budgeting-wht0m/`.

## Context
Am Ersten verteilt Roman mehr, als da ist, weil das Kindergeld sicher Mitte des Monats kommt. BB zeigt das rot wie einen echten
Fehlbetrag. Geplante Buchungen wie in YNAB scheiden aus: Die echte Buchung kommt über den Abruf und wäre dann doppelt da. Die Vision kennt
die „erwartete Einnahme“ seit 2026-10-25 (ADR 0063), offen war, wie sie angelegt, erkannt und gezeigt wird.

## Decision
1. **Eine erwartete Einnahme ist eine Ankündigung für jeden Monat:** Name, Betrag, spätester Tag, Payee. Beliebig viele, je Payee
   höchstens eine. Einmalige gibt es nicht.
2. **Zustand, kein Ereignis** (ADR 0083). Sie bewegt kein Geld und ändert keine Zahl. Zu verteilen, Vortrag, Kette und Historie sind mit
   und ohne sie gleich.
3. **Ob sie offen, gekommen oder ausgeblieben ist, wird bei jedem Lesen aus dem Kassenbuch abgeleitet,** nicht gespeichert. Passend ist ein
   Eingang im laufenden Monat auf einem Konto im Budget mit demselben Payee (getrimmt, Vergleich nach ADR 0037). Der Betrag darf abweichen.
4. **Eine passende Buchung ohne Kategorie zählt weiter als erwartet,** mit ihrem eigenen Betrag. Sie steht noch nicht in Zu verteilen, das
   Minus würde sonst zwischen Abruf und Kategorisieren rot.
5. **Angelegt wird nur aus einer Buchung,** im Kassenbuch („Jeden Monat erwarten“) oder in den Einstellungen nach Auswahl eines der
   letzten Eingänge. Der Payee ist danach fest.
6. **Gelb statt rot gilt nur im laufenden Monat.** Jede Anzeige urteilt über ihren eigenen Betrag: Zu verteilen plus offene Einnahmen
   mindestens 0 ist gelb, beim Budgetstatus dazu die Überziehung. Reicht es nicht, bleibt alles rot.
7. **Überall steht nur die Summe.** Namen und Tage zeigt allein die Liste in den Einstellungen.

## Consequences
### Positive
- Rot heißt wieder, dass etwas zu tun ist.
- Kein zweites Buch: Der Abruf bleibt die einzige Quelle für Buchungen, Abgleich und Duplikate entfallen.
- Der Payee stammt aus einer echten Buchung, eine Mustersprache ist nicht nötig.

### Negative
- Schreibt die Bank den Payee anders, erkennt BB die Buchung nicht. Die Einnahme zählt dann bis zu ihrem Tag doppelt und kann ein echtes
  Minus verdecken. Die Marke in der Liste zeigt das, von selbst meldet es BB nicht.
- Trägt jemand ein Gehalt ein, das für den nächsten Monat gedacht ist, wird fast kein Minus mehr rot. Das Formular weist darauf hin, BB
  sperrt es nicht.

### Neutral
- Auslagen mit unbekanntem Termin gehören nicht hierher, das früh gekommene Gehalt bekommt „Zählt ab“ (ledger-j9a13).

## Alternatives considered
- **Geplante Buchungen wie in YNAB:** doppelt neben dem Abruf, von Roman abgelehnt.
- **Zu verteilen um das erwartete Geld erhöhen:** die Zahl wäre dann falsch, das Geld ist nicht da.
- **Genau eine Einnahme, in den Einstellungen getippt** (erste Fassung der Skizze): zu eng, und ein getippter Payee kann falsch sein.
- **Namen und Tage in Budget und Übersicht** (zweite Fassung): mit mehreren Einnahmen unnötig kompliziert.

## References
- Vision, „Erwartete Einnahme“ (`../vision.md`)
