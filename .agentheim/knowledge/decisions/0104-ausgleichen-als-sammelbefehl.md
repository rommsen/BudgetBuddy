---
id: 0104
title: Ausgleichen als ein Sammelbefehl mit mehreren Zuweisungen nach Zu verteilen
scope: budgeting
status: accepted
date: 2026-11-30
supersedes: []
superseded_by: []
related_tasks: [budgeting-q8m4z, budgeting-y1kkr, budgeting-qm5x9, budgeting-h2zfn]
related_adrs: [0050, 0055, 0069, 0083, 0084, 0099]
related_research: []
---

# ADR 0104: Ausgleichen als ein Sammelbefehl mit mehreren Zuweisungen nach Zu verteilen

## Context

Ist „Zu verteilen“ im Minus, nimmt Roman im Sheet „Minus ausgleichen“ Geld aus mehreren Kategorien auf einmal zurück
(budgeting-q8m4z, Skizze freigegeben am 2026-11-30). Fachlich ist jede Zeile ein Zuweisen mit negativem Betrag, Gegenseite
Zu verteilen (ADR 0069). Heute gibt es dafür nur `moveMoney` mit einer Kategorie je Aufruf. Jeder Aufruf liest den Monat
frisch aus YNAB, hält eine eigene Entscheidung fest und hat eine eigene Befehls-Id (ADR 0084 Punkt 8).

Das Entscheidungsereignis `AssignmentChangedInBb` trägt genau eine Zeile (`AssignmentChange.Line`,
`Persistence.fs` lehnt bei `MoneyAssigned` mehr als eine Zeile ab). Die `ApplicationId` eines Laufs ist die `event_id`
der Entscheidung; Bericht, „Erneut senden“ (`retryFailedTargets`) und Historie hängen daran.

Verworfen: der Client schickt N einzelne `moveMoney`. Das kostet N volle Monats-Lesungen gegen das YNAB-Limit (etwa 200
Anfragen je Stunde), braucht N Befehls-Ids, und nach einem Netzabbruch mitten im Lauf ist unklar, was geschrieben ist.
Rückgängig und „Erneut senden“ müssten N Berichte zusammenführen.

## Decision

1. **Ein Befehl `assignMany`** (Monat, `AssignManyRequest`): eine Befehls-Id, eine Monatssperre (`MonthGuard`), ein
   frisches Lesen, ein Entscheidungsereignis, eine `ApplicationId` für alle Zeilen. Der Auftrag trägt eine Richtung
   (`ToToBeBudgeted` oder `FromToBeBudgeted`) und Zeilen aus Kategorie und Betrag ohne Vorzeichen.
2. **`AssignmentChangedInBb` Schema-Version 2 mit `Lines`.** Version 1 wird beim Lesen zu einer Liste mit einem Eintrag,
   geschrieben wird nur noch Version 2. Die Herkunft bleibt `MoneyAssigned`: Historie, Zuletzt verwendet und Erneut senden
   laufen ohne neuen Fall weiter. (Alternative: ein neuer Ereignistyp mit eigener Herkunft. Verworfen, weil Roman „jede
   Zeile ist ein Zuweisen“ freigegeben hat und die Historie sonst ein neues Etikett bekäme.)
3. **Relativ geplant** zum frisch gelesenen Monat (ADR 0069). Ungültige Zeilen lehnen den ganzen Lauf ab, alle Gründe
   gesammelt (leere Liste, doppelte Kategorie, Betrag kleiner gleich 0 oder neben dem 10-Milliunits-Raster, Kategorie
   fehlt im Monat). Dann ist nichts festgehalten und nichts gesendet.
4. **Gesendet mit `sendAll`:** jede Zeile steht für sich, es gibt keine Quelle, ohne die ein Ziel stiege. 429 bricht den
   Rest ab („Rate-Limit“). Erneut senden über `retryFailedTargets`.
5. **Kein Riegel am Server gegen Verfügbar unter 0** (wie `planMove`). Die Grenze „höchstens Verfügbar“ gilt am Feld im
   Client. Eine Ausgabe zwischen Anzeige und Lesen kippt so nicht den ganzen Lauf.
6. **Rückgängig für den ganzen Lauf** (Erweiterung von ADR 0099 Punkt 4): derselbe Befehl mit gedrehter Richtung, denselben
   Zeilen, frischer Befehls-Id, an den Monat des Originals, nur wenn jede Zeile des ersten Berichts `Written` ist. Einzelne
   Zeilen lassen sich nicht zurücknehmen; ein Rückgängig des Rückgängig gibt es nicht.
7. **Wiederholung mit derselben Id** antwortet aus dem Stream (budgeting-qm5x9). `belongsTo` vergleicht die Kategorien des
   Auftrags in Reihenfolge und die Richtung (Vorzeichen von Neu minus Alt); weicht etwas ab, gilt die Id als fremd.

## Consequences

- Ein Lauf mit acht Zeilen kostet ein GET und acht PATCHes statt acht GETs und acht PATCHes.
- Teilfehler sind normal: Geschriebenes bleibt, gescheiterte Zeilen sind über die `ApplicationId` erneut sendbar.
- Das Ereignisschema ändert sich: Codec, Decoder für Version 1, `categoriesOf`, `Assignments.fs`, `EventMigration.fs`
  und die Historie lesen `Lines`. Tests mit alten Version-1-Zeilen in der Datenbank sind Pflicht.
- Spätere Sammelwege (etwa „verteilen“ in der Leiste Monatserster) können `assignMany` mit `FromToBeBudgeted` nutzen.

## Entschieden

- Punkt 2: Roman hat am 2026-11-30 Version 2 des bestehenden Ereignisses mit `Lines` gewählt.

## Umsetzung (budgeting-q8m4z)

- Die Schema-Version steht je Ereignis (`Events.schemaVersionOf`): `AssignmentChangedInBb` 2, alle übrigen 1. Die
  Startmigration schreibt Zuweisungen aus den früheren Tabellen ebenfalls in Version 2.
- Die Richtung einer Wiederholung (Punkt 7) prüft der Handler an jeder Zeile des festgehaltenen Ereignisses: nach Zu
  verteilen ist jedes neue Zugewiesen kleiner als das alte, aus Zu verteilen größer. Die Id eines Zuweisens mit einer
  Zeile gilt für `assignMany` derselben Kategorie in der anderen Richtung als fremd.
- Die Grenze (`validateAssignManyRequest`) prüft zusätzlich EUR, eine leere Kategorie und die Obergrenze wie
  Verschieben; `planAssignMany` prüft Raster und Kategorien noch einmal, weil sie relativ zum gelesenen Monat rechnet.
