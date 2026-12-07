---
id: 0092
title: Buchung löschen und Betrag ändern in BB, YNAB zuerst, Rückgängig per Neuanlage
scope: ledger
status: accepted
date: 2026-11-09
supersedes: []
superseded_by: []
related_tasks: [ledger-z6sya, ledger-m7mye, ledger-m7a9q, ledger-t4rk8, ledger-f8bjm, ledger-ay81j, ledger-t8k2h]
related_adrs: [0021, 0053, 0055, 0058, 0083, 0086, 0091]
related_research: []
---

# ADR 0092: Buchung löschen und Betrag ändern in BB

## Context
Etappe 2 des Fahrplans (ADR 0086) verlangt, dass nichts mehr zu YNAB zwingt außer Reports. Löschen und
den Betrag ändern geht heute nur in YNAB. Der freigegebene Prototyp (Version 15 und neuer, "BB Prototyp
Handy") zeigt beides im Buchungs-Detail (ADR 0053): einen Knopf "Buchung löschen" mit Toast "Buchung
gelöscht, auch in YNAB" und Rückgängig, und einen antippbaren Betrag mit einem Sheet "Betrag" (Ausgabe oder
Einnahme, Betrag ohne Vorzeichen), Toast "Betrag geändert · …" mit Rückgängig und Historie-Eintrag.
ADR 0091 hat für das Verwerfen einer gerade erfassten Buchung "YNAB zuerst" festgelegt. ADR 0058 hält fest,
dass YNAB den Betrag einer Split-Buchung still ignoriert und dass eine gelöschte Buchung ihre `import_id`
weiter sperrt.

## Decision
Entschieden von Roman am 2026-11-09.

1. **Löschen** geht für jede Buchung außer abgeglichenen (`Reconciled`) und in YNAB schon gelöschten:
   Barbuchungen, Comdirect-Importe und Buchungen aus YNAB. Reihenfolge wie ADR 0091: unter der
   Schreib-Sperre zuerst das YNAB-DELETE, nur bei Erfolg danach ein eigenes Ereignis der
   Entscheidungs-Familie (ADR 0083), Actor `UserInBb`. Die Buchung gilt danach als gelöscht wie heute nach
   einer Löschung in YNAB. Scheitert das DELETE, schreibt BB nichts.
2. **Rückgängig nach dem Löschen** legt die Buchung in YNAB neu an, mit allen Feldern des Stands vor dem
   Löschen (Datum, Betrag, Konto, Payee, Kategorie oder Split, Memo, Flag, `cleared`, `approved`). Sie
   bekommt eine neue YNAB-Id (die alte wird `ynabsuperseded`, ADR 0058 Punkt 5) und, wenn sie eine hatte,
   die Ersatz-`import_id` (ADR 0058 Punkt 2 mit Nachtrag 2026-11-09). Danach ein Ereignis, das die Löschung
   aufhebt. Rückgängig gibt es nur im Toast direkt nach dem Löschen.
3. **Betrag ändern** geht für jede Buchung außer abgeglichenen, gelöschten und Überträgen, auch für
   Comdirect-Importe (die Bank-Referenz und die `import_id` bleiben). Eine gewöhnliche Buchung schreibt den
   Betrag per Update nach YNAB. Eine aufgeteilte Buchung: nach dem Speichern des Betrags öffnet der
   Split-Editor mit dem neuen Betrag; erst mit gültiger Aufteilung geht beides zusammen als ein Ersatz
   (DELETE und POST, ADR 0058 Punkt 2) nach YNAB. Eigenes Ereignis der Entscheidungs-Familie mit altem und
   neuem Betrag; Rückgängig im Toast schreibt den alten Betrag auf demselben Weg zurück.
4. **Überträge** (eine Buchung mit Übertrags-Gegenbuchung, ganz oder als Split-Zeile) bleiben beim Betrag
   vorerst gesperrt: ob YNAB die Gegenbuchung beim Update des Betrags mitzieht, ist nicht geprüft. Löschen
   eines Übertrags ist erlaubt; YNAB löscht die Gegenbuchung mit (ADR 0058 Probelauf 5), Rückgängig legt
   eine neue an.

## Consequences
- BB und Bankbetrag können bei einem Import auseinanderlaufen. Ein späterer Abgleich (ledger-nb4tv) muss
  einen in BB geänderten Betrag erkennen und darf ihn nicht still zurückdrehen.
- Der Spiegel sieht die Löschung später als `EntryDeletionObservedInYnab`; wie nach ADR 0091 darf das den
  Zustand nicht verändern, nur die Herkunft ist schon in BB festgehalten.
- Ein Probelauf gegen das Test-Budget klärt später, ob der Betrag eines Übertrags per Update geändert
  werden kann; dann fällt Punkt 4 für den Betrag.

## Alternatives considered
- **Nur eigene Buchungen löschbar:** abgelehnt, Roman will auch Importe und YNAB-Buchungen in BB löschen.
- **Bestätigungsdialog statt Rückgängig:** abgelehnt, der Prototyp zeigt Rückgängig im Toast.
- **Betrag bei Importen sperren:** abgelehnt, Roman folgt dem Prototyp.
- **Betrag bei Splits sperren:** abgelehnt, der Prototyp führt nach dem Speichern in den Split-Editor.

## Nachtrag 2026-11-10, Probelauf Betrag eines Übertrags (ledger-m7a9q)

Probelauf gegen das Budget "Test" (Integrationstest "Probelauf: YNAB zieht die Gegenbuchung beim
Betrag eines Übertrags mit (Budget Test)" in `src/Tests/YnabIntegrationTests.fs`, hinter
`RUN_INTEGRATION_TESTS`):

- PUT `amount` auf einen Übertrag zwischen zwei Budget-Konten: 200, YNAB zieht die Gegenbuchung mit
  (Betrag mit umgekehrtem Vorzeichen, gleiche Id, Verknüpfung bleibt). Das gilt von beiden Seiten.
- Ersatz (DELETE und POST, ADR 0058 Punkt 2) einer Split-Buchung mit Übertrags-Zeile und neuem
  Betrag: die alte Gegenbuchung ist gelöscht, die neue trägt den neuen Zeilenbetrag und eine neue Id
  (wie ADR 0058 Probelauf 5).
- PUT `amount` auf die Gegenbuchung einer Split-Übertrags-Zeile: 400 "the amount or date cannot be
  changed because the payee or category is not valid"; nichts ändert sich.

Entscheidung: Punkt 4 fällt für den Betrag. `amountTransferReason` fällt für einen ganzen Übertrag
(BB schreibt den Betrag per Update und zieht den Eintrag der Gegenbuchung in BB mit), außer für die
Gegenbuchung einer Split-Übertrags-Zeile: deren Betrag ändert sich nur über die Aufteilung der
Ursprungsbuchung, die Sperre bleibt dort mit eigenem Grund. `amountSplitTransferReason` fällt: der
Betrag einer Split-Buchung mit Übertrags-Zeile geht wie jeder Split als Ersatz, die Verknüpfung der
Split-Überträge (ledger-h6mer) läuft danach neu. Umsetzung in ledger-t4rk8.

## Nachtrag 2026-11-12, Wiederherstellen mit offenem Ersatz (ledger-f8bjm)

Zu Punkt 2 und 3. Rückgängig schreibt vor dem POST `EntryRestoreSentToYnab` mit der Ersatz-`import_id`. Das ergänzt „YNAB zuerst“ für das DELETE und kehrt es nicht um. Geht die Antwort verloren oder kommt ein 409, bleibt die Buchung gelöscht, bis der Spiegel die neue Buchung über die `import_id` findet und `EntryRestoredInBb` mit Actor `YnabMirror` schreibt (Historie „In BB wiederhergestellt“ mit Herkunft Spiegel, darüber „Wiederherstellen an YNAB gesendet“ mit Herkunft BB). Ein zweites Rückgängig mit 409 (vom Adapter als `ImportIdAlreadyInYnab` gemeldet) meldet Erfolg und stößt den Spiegel an; ein 400 lässt das Wiederherstellen offen, ein weiteres Rückgängig nimmt dieselbe `import_id`. Für den Betrags-Ersatz einer aufgeteilten Buchung (Punkt 3) gilt die Sperre aus dem Nachtrag zu ADR 0058: bei offenem Ersatz kein anderer Betrag.

## Nachtrag 2026-11-13 (ledger-ay81j, Roman)

Ersatz und Wiederherstellen einer in BB erfassten Buchung gehen ohne Ersatz-`import_id`. Bei einer verlorenen Antwort gilt
das Verhalten für Buchungen ohne `import_id`: Der Spiegel legt eine Buchung „YNAB-Spiegel“ an (Roman: angenommen,
Kann-Punkt). Ein schon offener Ersatz sendet mit seiner Ersatz-`import_id` weiter.

## Korrektur 2026-11-13 (Review ledger-ay81j, Roman)

Der Nachtrag oben gilt nicht mehr. Ohne Ersatz-`import_id` schickt ein Wiederholen nach verlorener Antwort das POST
noch einmal und legt in YNAB eine zweite echte Buchung an. Ersatz und Wiederherstellen einer in BB erfassten Buchung gehen
deshalb wieder mit Ersatz-`import_id`: Hat die Buchung keine eigene `import_id`, rechnet BB vom Stamm `BB:<EntryId>`
(`replacementBaseImportId`), mit Sende-Ereignis vor dem POST, und ein 409 heißt angekommen. Restrisiko angenommen: YNAB
kann die Ersatzbuchung im Abgleichfenster mit einer Handbuchung gleichen Betrags abgleichen. Nur der erste Push und das
Erneut senden einer Erfassung gehen ohne `import_id` (ADR 0004 Nachtrag 2026-11-13).

## Nachtrag 2026-12-07 (ledger-t8k2h)
Ohne YNAB-Ziel (ADR 0112 Punkte 3 und 4) laufen Löschen und Wiederherstellen allein in BB: `EntryDeletedInBb` mit `YnabTransactionId = None` (bei halbem Split-Ersatz, dessen DELETE in YNAB schon gelungen ist, mit der schon gelöschten Id, ohne YNAB-Aufruf, damit ein späteres Wiederherstellen mit Ziel die Buchung per POST neu anlegt), `EntryRestoredInBb` mit `OldYnabTransactionId = None` und `NewYnabTransactionId = None` (beide Schema-Version 2, Version 1 liest sich als `Some`), ohne DELETE, ohne POST, ohne `EntryRestoreSentToYnab`, ohne Verknüpfungszwang und ohne Spiegel-Auslöser. Ein Wiederherstellen ohne neue Id setzt nur `DeletedInYnab` zurück; Gegenbuchung, Split-Gegenbuchungen und Fehlschläge bleiben, die bisherige `ynab`-Verknüpfung bleibt die aktuelle. Gesperrt bleiben abgeglichen, schon gelöscht, wartend und offener Ersatz (ohne Ziel mit „Der Ersatz ist in YNAB noch nicht bestätigt. Das geht erst wieder mit YNAB.“, auch beim Wiederherstellen), dazu jede Buchung mit Übertrag, ganz oder als Zeile einer Aufteilung, beim Wiederherstellen auch nach dem Ziel im Lösch-Ereignis („Eine Buchung mit Übertrag lässt sich ohne YNAB noch nicht löschen.“, „Eine Buchung mit Übertrag lässt sich ohne YNAB noch nicht wiederherstellen.“, bis ledger-g6x1m). Mit YNAB-Ziel bleiben Punkt 1 und 2 unverändert, mit einer Ergänzung: trägt das Lösch-Ereignis keine YNAB-Id, stellt BB nur in BB wieder her, ohne POST und ohne Spiegel-Auslöser, denn YNAB hat die Buchung nie gelöscht; ein solches Lösch-Ereignis entsteht in der Produktion heute nicht, weil dort nur mit YNAB-Ziel gelöscht wird. Rückweg: YNAB erfährt vom Löschen und Wiederherstellen ohne Ziel nichts. Schaltet Roman zurück, steht eine so gelöschte, verknüpfte Buchung in YNAB weiter, in BB bleibt sie gelöscht, und die Salden weichen ab, bis Roman sie in YNAB löscht; eine ohne Ziel wiederhergestellte Buchung, die YNAB schon gelöscht hatte, fehlt in YNAB. In der Produktion hat der Fall ohne YNAB-Ziel bis Etappe 4 Punkt 7 keinen Aufrufer.
