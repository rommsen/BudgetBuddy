---
id: ledger-bvrw9
title: "Einzelübertrag intern auf Kassenbuch-Konto-Id: neue Ereignisversionen, Upcaster für alte, einmalige Umschlüsselung von transfer_account_id, Platzhalter für verwaiste YNAB-Ziele, Spiegel schlüsselt beim Beobachten um"
status: done
type: refactor
context: ledger
created: 2026-12-19
completed:
depends_on: []
blocks: []
tags: [kassenbuch, uebertrag, migration, upcaster, backend]
related_adrs: [0118, 0117, 0013, 0113]
related_research: []
prior_art: [ledger-fb961, ledger-r1w23]
---

## Why
`apply` kennt keine Abbildung, deshalb ziehen Zustand und Ereignisse gemeinsam um (ADR 0118). Grundlage für BB-eigene Übertragsziele.

## What
- `Entry.TransferAccountId` und alle Felder auf oberster Ebene der betroffenen Ereignisse (ohne Split-Zeile; Liste in ADR 0118 Context, im Code verifizieren) tragen `LedgerAccountId`. Neue Schema-Versionen, alte Decoder mit Parameter `resolveYnabAccount` (ADR 0118 Punkt 2), Abbildung einmal je Ladevorgang aus `ledger_accounts`.
- Einmalige Umschlüsselung der Spalte `transfer_account_id` samt Platzhalter-Konten (Punkt 4), idempotent hinter einer Marke.
- Der Spiegel schlüsselt das beobachtete YNAB-Ziel nach `syncAccounts` um.
- An der Remoting-Grenze bleibt in diesem Schritt die YNAB-Id: der Befehl übersetzt beim Eingang, `PreviousTransferAccountId` wird beim Ausgang zurückgerechnet; `BbOwned` weiter abgelehnt. Nicht sichtbar.

## Acceptance criteria
- [ ] Decoder-Tests: altes JSON je betroffenem Typ ergibt mit Abbildung die erwartete Kassenbuch-Id, ohne Abbildung `Error`.
- [ ] Replay-Test (`replayAll` gegen `loadAllEntries`) nach der Migration grün; Vorher-Nachher-Probe mit alten Ereignissen ergibt denselben fachlichen Zustand.
- [ ] Ein verwaistes YNAB-Ziel bekommt ein geschlossenes Platzhalter-Konto; ein zweiter Migrationslauf ändert nichts.
- [ ] Regressionstests gespiegelter Ziele (Übertrag setzen, Ziel wechseln, Gegenbuchung, Paar, Löschen, Rückgängig, Spiegel-Lauf) grün ohne fachliche Änderung.
- [ ] Keine Änderung an `scripts/*.test.mjs` nötig (Remoting-Vertrag bleibt).
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0118 (Übertragsziel ist die Kassenbuch-Konto-Id), ADR 0117. Keine echten Daten in Code, Tests, Fixtures oder Doku (Repo öffentlich). Zählung Produktion 2026-12-19: kein Übertragsziel ohne Konto im Zustand.

## Outcome

Schritt 1 von 4 aus ADR 0118: Zustand und Ereignisse tragen beim Einzelübertrag das Kassenbuch-Konto (`LedgerAccountId`).

- Ereignisse (`src/Server/Ledger/Events.fs`): die Liste aus ADR 0118 im Code geprüft, betroffen sind auf oberster Ebene neun Typen: `EntryObservedInYnab` (V3), `EntryCategorizationWriteBackFailed` (V2), `EntryTransferTargetSetInBb` (V3), `EntryTransferTargetClearedInBb` (V2), `EntryDeletedInBb` (V3), `TransferCounterpartAddedInBb`, `EntryTookOverTransferCounterpartOnImport`, `TransferCounterpartLinkedInBb` (je V2, Feld `PartnerYnabAccountId` heißt jetzt `PartnerAccountId`, JSON `partnerAccountId`), `TransferCounterpartUnlinkedInBb` (V2). `EntryRestoredInBb` trägt kein Ziel. Neuer Typ `YnabAccountResolution`, `decodePayload` nimmt ihn als ersten Parameter; alte Versionen lesen das Ziel über `Codec.ynabTargetVia` (ohne Abbildung `Error` mit der YNAB-Konto-Id). `noYnabAccountResolution` für Aufrufer ohne Abbildung (ING-Leser, Tests).
- Abbildung (`src/Server/Ledger/Persistence.fs`): `ynabAccountResolutionOn` / `ynabAccountResolution` lesen `ledger_accounts` höchstens einmal je Ladevorgang und nur, wenn ein altes Ziel sie braucht (lazy). Alle Ladewege (`loadAllEventsOn`, `loadEventsForEntry`, Read Models in `appendAndApply`, Backfills, Probe der Log-Migration, `loadEntryOrigin`, `loadOpenCounterpartTakeovers`, Bob-Summen) bekommen sie.
- Umschlüsselung: `migrateTransferTargetsOn` läuft in `createLedgerSchemaOn` nach der Log-Migration und vor `migrateLedgerEntryColumns` (deren Backfills lesen das Log schon mit Abbildung), hinter der Marke `transfer-target-ledger-account-id` in der neuen Tabelle `ledger_migrations`, in einer Transaktion, unter einer Prozess-Sperre. Platzhalter-Konto: `BankAccount`, `YnabMirrored` mit der verwaisten YNAB-Id, geschlossen, im Budget, Name aus `EntryTransferTargetSetInBb`/`PartnerAccountName`, sonst `Unbekanntes YNAB-Konto`. Danach `transfer_account_id` per Join, der Kategorie-Fehlschlag in F# neu geschrieben; ein Wert, der schon ein Kassenbuch-Konto ist, bleibt (zweiter Lauf auch ohne Marke folgenlos); ein Ziel ohne Konto danach bricht den Start ab. Split-Index und Split-Zeilen bleiben YNAB (ledger-pjqs6).
- Domäne (`src/Server/Ledger/Domain.fs`): `Entry.TransferAccountId` und `CategorizationWriteBackFailure.BaselineTransferAccountId` sind `LedgerAccountId option`; `ObservationContext` hat das Feld `TransferAccountId` (vom Spiegel umgeschlüsselt), `observe` nimmt es; `matchesOpenCapture` vergleicht das umgeschlüsselte Ziel, `planOpenCaptureLinks` löst es über `resolution` auf. `BudgetBoundary` verliert `MirroredAccounts`, das Konto der anderen Seite ist die Gegenbuchung, sonst `TransferAccountId`; `loadBudgetBoundary` lädt Gegenbuchungen nur für Überträge ohne Ziel. Neu `ynabAccountIdsOf`.
- Spiegel (`CommandHandlers.fs`, `runMirror`): nach `syncAccounts` wird `obs.TransferAccountId` über `resolution` umgeschlüsselt; ein Ziel, das der Konten-Abruf nicht kennt, beendet den Lauf wie ein unbekanntes Konto (YNAB liefert die volle Kontenliste, auch gelöschte Konten).
- Remoting-Grenze unverändert (keine Änderung in `src/Shared`, keine in `scripts/`): `setEntryTransfer` (beide Zweige) und „Neue Buchung“ übersetzen das YNAB-Ziel über `ledgerAccountOfYnab`; `PreviousTransferAccountId` über `ynabTransferTargetOf`; `LedgerEntryView.TransferAccountId` setzt der neue Schritt `ReadModel.withYnabTransferTarget` in allen vier Lesewegen; `bookingTemplateOf`/`bookingDefaultsOf` bekommen die Abbildung. Push: `restoreRequestOf` bekommt die YNAB-Id des Ziels als Parameter, „Erneut senden“ eines Übertrags-Fehlschlags rechnet sie zurück. `BbOwned` bleibt abgelehnt (`checkTransferTargetInLedger` unverändert).
- Bewusst ohne fachliche Änderung: die andere Seite eines Übertrags von einem BB-eigenen Konto bekommt weiter kein Übertragsziel (`counterpartTransferTargetOf` liefert `None` bei `BbOwned`, wie vorher die fehlende YNAB-Id), damit der Zustand nach dem Replay gleich bleibt; ledger-fb961 kann das ändern. Ein Ziel ohne Kassenbuch-Konto an den Befehls-Eingängen (nicht erreichbar, weil Ziele und Kassenbuch-Konten aus derselben Tabelle kommen) lehnt mit `transferTargetNotBudgetText` ab statt still ein YNAB-Ziel zu schreiben.
- Tests: neu `src/Tests/LedgerTransferTargetLedgerIdTests.fs` (Decoder je Typ und alter Version mit Abbildung und ohne `Error`, neue Versionen ohne Abbildung; Umschlüsselung auf eigener In-Memory-DB mit einem Log von vor ADR 0118: Zustand gleich dem alten Zustand mit übersetzten Zielen, `replayAllOn` gleich `loadAllEntriesOn`, Platzhalter mit Name aus dem Log und ohne, zweiter Lauf mit und ohne Marke folgenlos, frisches Kassenbuch nur Marke) und in `LedgerMirrorTests.fs` der Lauf-Abbruch bei unbekanntem Ziel. Bestehende Tests mechanisch auf `LedgerAccountId` gezogen; die Regressionen gespiegelter Ziele (Übertrag setzen, Ziel wechseln, Gegenbuchung, Paar, Löschen, Rückgängig mit Übertrags-Ziel an YNAB, Spiegel-Lauf) sind grün und prüfen an der Grenze weiter die YNAB-Konto-Id. Die Test-Kontenlisten der Spiegel-Läufe (`LedgerMirrorTests`, `LedgerYnabMergeTests`) enthalten jetzt auch die Übertragsziele, wie YNABs Kontenliste. Neue interne Helfer `loadAllEntriesOn`, `replayAllOn`.
- Gate: `./verify.sh` endet mit `VERIFY: PASS` (dotnet 7812 grün, node 465 grün). README-Delta-Gate: `node scripts/readme-delta-check.mjs --bc ledger --delta <delta> --hand <outcome>` Exit 0, 4 Handänderungen angewendet, „Ganz nachlesen“ ohne Einträge.

Handänderungen:
- ALT: `PartnerYnabAccountId` (wird `TransferAccountId`)
  NEU: `PartnerAccountId` (das Kassenbuch-Konto der Partnerseite, seit Version 2, ADR 0118; wird `TransferAccountId`)
- ALT: Geschrieben wird Version 2; Version 1 liest sich mit `CounterpartEntryId = None`
  NEU: Geschrieben wird Version 3 (ADR 0118: Ziele als Kassenbuch-Konto); Version 1 und 2 lösen ihre YNAB-Ziele beim Laden auf, Version 1 liest sich mit `CounterpartEntryId = None`
- ALT: Kategorie), `OldPayee`, `NewPayee` (der Payee aus BB vor dem Übertrag, ohne ihn `None`, „ohne Payee“). Schema-Version 1, Actor `UserInBb`.
  NEU: Kategorie), `OldPayee`, `NewPayee` (der Payee aus BB vor dem Übertrag, ohne ihn `None`, „ohne Payee“). Schema-Version 2 (ADR 0118, Version 1 mit YNAB-Ziel bleibt lesbar), Actor `UserInBb`.
- ALT: <Konto der Partnerseite>“), `Memo`, `Cleared` (`Uncleared`), `Approved` (`true`). Schema-Version 1, Actor `UserInBb`.
  NEU: <Konto der Partnerseite>“), `Memo`, `Cleared` (`Uncleared`), `Approved` (`true`). Schema-Version 2 (ADR 0118, Version 1 mit `PartnerYnabAccountId` bleibt lesbar), Actor `UserInBb`.

Verifier-Hinweis (Iteration 1): Die Aussage oben, YNABs Kontenliste enthalte auch gelöschte Konten, ist nicht belegt. `GET /accounts` ohne `last_knowledge` liefert gelöschte Konten wahrscheinlich nicht. Folge: Ein beobachtetes Übertragsziel auf ein gelöschtes YNAB-Konto beendet den Spiegel-Lauf laut, wie ein unbekanntes Konto, ohne Daten zu verfälschen. YNAB ist aus (ADR 0118), der Fall ist heute nicht erreichbar.
