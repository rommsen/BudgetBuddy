---
id: banking-import-t7adz
title: "Ein Abruflauf für beide Banken: „Abrufen“ und „Automatisch abrufen“ holen erst die ING, dann Comdirect, mit Zahlen je Bank"
status: doing
type: feature
context: banking-import
created: 2026-11-22
completed:
depends_on: [banking-import-pf5n2]
blocks: [banking-import-kxjj1, banking-import-n4z2a]
tags: [fints, ing, comdirect, sync, server, remoting]
related_adrs: [0102, 0093, 0083, 0071, 0103]
related_research: []
prior_art: [banking-import-t4raw, banking-import-d0fey]
---

## Why
Teil von banking-import-r28hx (ING per FinTS). Roman (2026-11-22): Takt gemeinsam mit Comdirect. „Abrufen“ und
„Automatisch abrufen“ holen beide Banken nacheinander, ein Schalter, ein Intervall, ein Ergebnis mit Zahlen je Bank. Eine
Bank ohne Einrichtung wird übersprungen.

## What
- Reihenfolge: ING (Girokonto, dann Extra-Konto), danach Comdirect, alles unter einem `ImportPorts.Gate`. Die ING braucht
  keine TAN und ist fertig, bevor Comdirect eventuell auf die TAN wartet. `confirmTan` macht danach nur Comdirect.
- Shared (ADR 0103): `ImportBank = Comdirect | Ing`,
  `BankSkipReason = NotSetUp | NotConnected | LoginBlocked of message`,
  `BankOutcome = BankRan of counts: FetchCounts * problem: string option | BankSkipped of BankSkipReason`,
  `BankFetch = { Bank: ImportBank; Outcome: BankOutcome }`, `SyncSession.Banks: BankFetch list` (neues Pflichtfeld).
  `Counts` bleibt die Summe (reine Funktion `totalCounts`), damit `resultSentence` und die Spalten in `sync_sessions` gelten.
- Persistenz: neue Tabelle `sync_session_banks` (`session_id`, `bank`, `outcome`, Zählspalten, PK `session_id, bank`),
  wiederholbar über `initializeDatabase`; unbekannte Bank ist `failwith`. Ein Lauf bleibt eine Zeile in `sync_sessions`;
  `isAutoFetchDue` und `latestFinishedStartedAt` bleiben.
- Status des Laufs: `Completed`, wenn mindestens eine gelaufene Bank ohne Problem ist; Comdirect braucht eine TAN:
  `AwaitingTan`, die ING steht schon in `Banks`; `Failed` nur, wenn jede gelaufene Bank ein Problem hat. Ohne eingerichtete
  Bank der Fehler vor der Sitzung wie heute.
- `startSyncWith` bricht ohne Comdirect-Zugangsdaten nicht mehr ab, wenn die ING eingerichtet ist (heute
  `BankImport.fs`, Fall `settings.Comdirect = None`).
- `runAutoFetchWith` überspringt je Bank (Comdirect nicht `Connected`, ING gesperrt oder nicht eingerichtet) und schreibt nur,
  wenn mindestens eine Bank lief. Ist Comdirect nicht verbunden, läuft die ING trotzdem (bewusste Verhaltensänderung).
- Schalter und Intervall bleiben `SyncSettings.AutoFetchEnabled` und `AutoFetchIntervalMinutes`; sie gelten für beide Banken.
  Der Text am Schalter („… Eine Push-TAN fragt es nie an.“) bleibt richtig.

## Acceptance criteria
- [ ] 1. GIVEN ING und Comdirect eingerichtet und verbunden WHEN „Abrufen“ THEN ruft BB erst Girokonto, dann Extra-Konto,
      dann Comdirect (Reihenfolge der Fake-Aufrufe im Test), und die Sitzung trägt drei Zahlenblöcke in zwei `BankFetch`
      (ING als Summe beider Konten) und `Counts` als Summe.
- [ ] 2. GIVEN die ING lehnt ab und Comdirect gelingt WHEN „Abrufen“ THEN `Completed`, `Banks` hat ING mit `BankRan` und
      Problem (Meldung aus banking-import-jjwms) und Comdirect mit Zahlen.
- [ ] 3. GIVEN Comdirect braucht eine TAN WHEN „Abrufen“ THEN hat die ING schon gebucht, die Sitzung ist `AwaitingTan`; WHEN
      `confirmTan` THEN fragt BB die ING nicht erneut.
- [ ] 4. GIVEN nur die ING eingerichtet WHEN „Abrufen“ THEN läuft die ING, Comdirect `BankSkipped NotSetUp`. GIVEN keine Bank
      eingerichtet THEN der Fehler vor der Sitzung wie heute.
- [ ] 5. Automatischer Abruf: GIVEN Comdirect `Disconnected` und die ING eingerichtet WHEN fällig THEN läuft die ING, Comdirect
      `BankSkipped NotConnected`, der Lauf steht in der Historie. GIVEN beide übersprungen THEN schreibt er nichts und bleibt
      fällig (wie heute). Der automatische Abruf hebt keine ING-Sperre auf und startet nie eine Challenge.
- [ ] 6. GIVEN ein laufender automatischer Lauf hält das Gate WHEN „Abrufen“ THEN wartet es und fragt keine Bank doppelt
      (Invariante ein Abruf zur Zeit).
- [ ] 7. `sync_session_banks` wird auf einer bestehenden Datenbank angelegt, ohne alte Zeilen zu verändern; alte Sitzungen
      lesen sich mit `Banks = [Comdirect, BankRan Counts]`.
- [ ] 8. Fable.Remoting: `SyncSession.Banks` ist ein neues Pflichtfeld; jede Fixture in `scripts/*.test.mjs` und
      `scripts/layout-states.mjs` mit einer `SyncSession` zieht im selben Schritt mit (Liste im Outcome), `npm run test:scripts` grün.
- [ ] 9. Zustandsfälle über alle Reihenfolgen (Test-Doktrin Punkt 20 sinngemäß auf dem Server): Aufzählung der Kombinationen
      Comdirect {nicht eingerichtet, verbunden, TAN nötig, Fehler} mal ING {nicht eingerichtet, gelingt, Ablehnung, gesperrt,
      nicht erreichbar} gegen ein Orakel für Status und `Banks`.
- [ ] 10. README `banking-import`: **Sync-Sitzung**, **Automatisch abrufen**, **Abruf mit Buchen**, **Invariante ein Abruf zur
      Zeit**, **Invariante automatischer Abruf**, neue **Invariante ein Lauf, alle Banken**; geprüft mit
      `npm run check:readme-delta`, Liste „ganz nachlesen“ im Outcome.
- [ ] 11. `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
- Entschieden (Roman, 2026-11-22): eine Sitzung je Lauf mit Zahlen je Bank, ADR 0103 angenommen.
- Die Anzeige im Client (Sheet, Übersicht, Zu tun) ist banking-import-kxjj1, der Platz des Schalters banking-import-n4z2a.
