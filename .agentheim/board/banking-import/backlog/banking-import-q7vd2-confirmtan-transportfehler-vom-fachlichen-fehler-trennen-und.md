---
id: banking-import-q7vd2
title: "confirmTan: Transportfehler vom fachlichen Fehler trennen und den Serverzustand bis zum Ende nachlesen"
status: backlog
type: bug
context: banking-import
created: 2026-10-31
completed:
depends_on: [banking-import-cyg94]
blocks: []
tags: [etappe-3, sync]
related_adrs: [0071, 0093, 0103]
related_research: []
prior_art: [banking-import-cyg94, banking-import-d0fey, banking-import-t7adz]
---

## Why
Der ursprüngliche Befund (SyncFlow machte aus einer verlorenen Antwort von `confirmTan` ein `TanTimeout`) ist mit
banking-import-d0fey erledigt: das Sheet „Abrufen“ (`src/Client/Components/Fetch/State.fs`) trennt
`TanConfirmed (Error _)` (fachlicher Fehler, Meldung) von `TanConfirmInterrupted` (Transportfehler, Nachlesen über
`recoverFrom` mit `StartRecovery` und `InterruptedStartReadDue`, Frist 40 Pausen). Keine Sitzung und Fristablauf
enden dort mit Fehler.

Offen ist ein Rest auf dem Server, der das Nachlesen nach verlorener TAN-Antwort täuscht: `confirmTanWith`
(`src/Server/BankImport.fs`) lässt die Sitzung während `Bank.CompleteAuth` (Aktivierung der Push-TAN und
Token-Tausch bei Comdirect, mehrere HTTP-Aufrufe) auf `AwaitingTan` stehen und setzt `FetchingTransactions` erst
danach. Liest der Client in diesem Fenster nach, sieht er `AwaitingTan`, hält das für „Bestätigung kam nicht an“
(`recover` behandelt `AwaitingTan` als fertig) und zeigt die TAN wieder. Dann:
- Tippt Roman nichts, liest das Sheet nicht weiter und zeigt die TAN, obwohl der Server abruft und bucht. Das
  Ergebnis sieht er erst nach erneutem „Abrufen“.
- Tippt Roman „Ich habe bestätigt“, wartet das zweite `confirmTan` am Gate und scheitert nach dem ersten mit
  `InvalidSessionState`: „Der Abruf steht nicht mehr an dieser Stelle. Bitte neu abrufen.“, obwohl gebucht wurde.

## What
- `confirmTanWith` setzt die Sitzung direkt nach der gelungenen Prüfung `ValidateAwaitingTan` (innerhalb des Gates,
  vor `Bank.CompleteAuth`) auf `FetchingTransactions`. Der Client zeigt in dieser Phase schon heute „Rufe ab…“
  (er setzt `FetchingTransactions` beim Tipp selbst), sichtbar ändert sich nichts.
- Damit heißt `AwaitingTan` beim Nachlesen nach verlorener TAN-Antwort: die Bestätigung hat den Abruf nicht
  begonnen. Jeder andere laufende Zustand wird bis zum Ende oder bis zur Frist weiter gelesen (heutiges `recover`).
- Client: kein neuer Code nötig. Ein Test hält fest, dass das Nachlesen nach verlorener TAN-Antwort bis zum Ende
  des Laufs weiterliest (bisher nur für `startSync` geprüft).
- Abbruch während `CompleteAuth`: `cancelRunWith` sieht die Sitzung nun nicht mehr bei `AwaitingTan` und schreibt
  keinen Eintrag; den schreibt `confirmTanWith` über seinen Zweig `SessionNotFound` mit den Banken von vor der TAN
  (heute schreiben ihn beide mit gleichem Inhalt). Das Ergebnis in `sync_sessions` bleibt gleich.

## Acceptance criteria
1. [ ] Kaputt (Regressionstest, vor dem Fix rot): GIVEN eine Sitzung bei `AwaitingTan` und eine Bank-Attrappe, deren
   `CompleteAuth` beim Aufruf den Status der Sitzung festhält (Probe in `src/Tests/BankImportTests.fs`,
   `probe.DuringConfirm`) WHEN `confirmTanWith` läuft THEN war der Status während `CompleteAuth`
   `FetchingTransactions`. Vor dem Fix ist er `AwaitingTan`, der Test ist rot. Kommentar nennt den Bug.
2. [ ] Intakt: GIVEN die Sitzung steht nicht bei `AwaitingTan` WHEN `confirmTanWith` läuft THEN
   `InvalidSessionState`, `CompleteAuth` wird nicht gerufen und der Status bleibt unverändert (bestehender Test
   „falscher Sitzungszustand: nichts geht zur Bank“ bleibt grün, er bekommt die Prüfung „Status unverändert“ dazu).
3. [ ] Intakt: GIVEN `CompleteAuth` liefert einen Fehler (`TanRejected`) WHEN `confirmTanWith` läuft THEN
   `ComdirectAuthFailed`, kein Abruf, die Sitzung endet `Failed` (bestehender Test „gescheiterte TAN“, ergänzt um
   den Endstatus).
4. [ ] Intakt: GIVEN `cancelSync` nimmt die Sitzung während `CompleteAuth` aus dem Speicher WHEN `confirmTanWith`
   endet THEN `SessionNotFound`, kein Abruf, und in der Historie steht genau ein Eintrag dieser Sitzung mit `Failed`
   „Abruf abgebrochen.“ und den Banken von vor der TAN (Handler-Test mit `cancelRunWith` und
   `RecordChanged`-Zähler; Vorbild „Abbrechen während Comdirect nach der TAN abruft“ in
   `src/Tests/FetchRunTests.fs`, dessen Bank-Attrappe dafür einen Haken in `CompleteAuth` bekommt).
5. [ ] Client (`src/Tests/FetchSheetTests.fs`, echtes `updateWith` mit Port-Attrappen): GIVEN „Ich habe bestätigt“
   lief und die Antwort ging verloren (`TanConfirmInterrupted`) WHEN die Lesantworten `FetchingTransactions`, dann
   nach `InterruptedStartReadDue` `ImportingToYnab`, dann `Completed` liefern THEN zeigt das Sheet bis dahin
   `RunningScreen`, danach `DoneScreen` mit den Zahlen, `ExternalMsg` ist `FetchFinished`, und `confirmTan` wurde
   genau einmal gerufen.
6. [ ] Client: GIVEN die TAN-Antwort ging verloren WHEN die Lesantwort keine Sitzung liefert (`Ok None`) THEN
   `ErrorScreen (interruptedStartMessage reason)`, kein weiteres `confirmTan`, kein `startSync`.
7. [ ] Bestehende Tests bleiben grün, besonders „scheitert die TAN-Bestätigung, zeigt das Sheet die Meldung“
   (fachlicher Fehler bleibt Meldung des Servers) und die Aufzählung in `src/Tests/SyncStartOrderTests.fs`.
8. [ ] Neue Listen auf der geteilten In-Memory-DB stehen in `testSequencedGroup TestGroups.InMemoryDb` mit Kommentar
   (Doktrin Punkt 16); neue Fälle in bestehenden Listen erben deren Gruppe.
9. [ ] Keine Änderung an Records in `src/Shared/`, damit keine Fable.Remoting-Fixtures betroffen. Ändert der Worker
   doch einen Shared-Record, zieht er `scripts/*.test.mjs` im selben Schritt nach.
10. [ ] README_DELTA für `.agentheim/knowledge/contexts/banking-import/README.md`: **Invariante verlorene Antwort**
    bekommt den Satz, dass `confirmTan` die Sitzung vor dem Abschluss der Anmeldung auf `FetchingTransactions` setzt
    und eine beim Nachlesen gelesene `AwaitingTan` deshalb heißt, dass die Bestätigung den Abruf nicht begonnen hat.
    **Invariante Sitzungsende** wird geprüft (Satz „Wartete die Sitzung auf die TAN, schreibt ihn `cancelSync`“ gilt
    weiter nur für die wartende TAN; während der Bestätigung schreibt ihn `confirmTan`) und nachgezogen, wenn nötig.
    `npm run check:readme-delta -- --bc banking-import --delta <datei>` endet mit Exit 0, jeder Eintrag aus „ganz
    nachlesen“ steht im OUTCOME mit „passt“ oder „nachgezogen“.
11. [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Ablauf nach Doktrin Punkt 9: Kriterium 1 schreiben und rot sehen, fixen, alle grün, `./verify.sh`.
- Verbleibendes Fenster (Kann-Sammlung banking-import, kein Kriterium): `confirmTan` wartet am Gate, solange ein
  automatischer Lauf es hält (`runAutoFetchWith` startet auch bei wartender TAN). In dieser Zeit steht die Sitzung
  weiter bei `AwaitingTan`; geht dann die Antwort verloren, zeigt das Sheet die TAN wieder. Selten (automatischer
  Lauf und Verbindungsabbruch zugleich), Buchungen bleiben richtig.
- Die Aufzählung in `SyncStartOrderTests.fs` modelliert „TAN verloren“ mit sofort beendetem Server. Einen
  Zwischenstand „Server ruft noch ab“ dort aufzunehmen ist optional (Kann-Sammlung), Kriterium 5 deckt den Weg.
- Seit banking-import-t7adz (ADR 0103) läuft die ING vor der TAN; `confirmTanWith` ruft nur Comdirect ab und endet
  über `finishRun`. Daran ändert diese Task nichts.
