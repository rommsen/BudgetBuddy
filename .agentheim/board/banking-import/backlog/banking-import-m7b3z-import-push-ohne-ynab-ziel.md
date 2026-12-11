---
id: banking-import-m7b3z
title: "Abruf bucht ohne YNAB-Ziel ohne Push: Comdirect und ING schreiben nur ins Kassenbuch, nichts zählt als nicht in YNAB, „Ist neu“ bucht ohne Push"
status: backlog
type: feature
context: banking-import
created: 2026-12-06
completed:
depends_on: [ledger-t8k2h, banking-import-rw1j5]
blocks: [ynab-sync-t62zr]
tags: [etappe-4, ohne-ynab, import, server, client]
related_adrs: ["0112", "0110", "0093", "0021"]
related_research: []
prior_art: [banking-import-sw1zc, banking-import-rw1j5]
---

## Why
Etappe 4 Punkt 4 (ADR 0112 Punkt 8). Seit `banking-import-rw1j5` prüft der Abruf Duplikate nur gegen das Kassenbuch,
pusht neue Buchungen aber weiter zu YNAB. Das Importziel verlangt Token und Budget (`importTargetOfAccountWith` in
`src/Server/Api.fs`): ohne YNAB-Ziel scheitert `Resolve` mit „YNAB ist nicht vollständig eingerichtet …“, und der
Abruf bucht gar nichts. „Ist neu“ an einer wartenden Buchung pusht ohne Blick auf das Ziel (`confirmEntryIsNew` über
`entryPushWith`) und meldet „Als neu übernommen. Noch nicht in YNAB: No YNAB token configured“. Ohne diese Task kann
ynab-sync-t62zr (Schalter „ohne YNAB“) den Abruf nicht mitnehmen.

## What
Die Entscheidung „YNAB-Ziel aktiv“ ist `Server.YnabTarget.readWith` (ADR 0112 Punkt 1). Bis zum Schalter heißt das:
Token und Standard-Budget gesetzt.

**Server, Abruf (Comdirect und ING)**
- Das Ziel eines Abrufs löst ohne YNAB-Ziel trotzdem auf: das YNAB-Konto (Comdirect: Einstellung unter
  `Ledger.QueryHandlers.importAccountSettingKey`, ING: aus dem Importkonto) führt wie heute über
  `findAccountByYnabAccountId` zum Kassenbuch-Konto. Nur der Push fehlt: `BankImport.ResolvedTarget.Push` wird
  `option` (ohne Ziel `None`), `ImportPorts.BookImports` und `pushBankImports` nehmen den Push als `option`.
- Fehlt ohne Ziel das Import-Konto, ist die Id keine Guid oder fehlt das gespiegelte Kassenbuch-Konto, scheitert
  `Resolve` wie heute (`TargetUnavailable`). Der Satz für ein fehlendes Import-Konto nennt ohne Ziel nur das Konto,
  nicht Token und Budget (eigener Satz neben `importNotConfiguredText`).
- `pushBankImports` ohne Push: schreibt neue Buchungen samt Wartemarke ins Kassenbuch wie heute, sendet nichts,
  schreibt kein `EntryPushToYnabFailed`, ruft `triggerMirror` nicht. Eine schon gebuchte, nicht verknüpfte Buchung zur
  selben `import_id` (heute `SendImportAgain`) wird ohne Push nicht gesendet und zählt als schon gebucht, ohne
  Ereignis. Neue Buchungen bekommen einen eigenen Ausgang (etwa `WrittenInBbOnly`), der in `FetchCounts` als gebucht
  zählt und nicht in `NotInYnab`.
- Mit YNAB-Ziel ändert sich am Abruf nichts.

**Server, „Ist neu“**
- `confirmEntryIsNew` bekommt den Einzel-Push als `option` (ohne Ziel `None`, Live-Anschluss in `Api.fs` über
  `YnabTarget.readWith`). Ohne Push schreibt es `EntryConfirmedAsNewInBb` und sonst nichts, kein Spiegel-Auslöser.
- `Shared.Domain.PushToYnabWriteBack` bekommt einen dritten Fall für „nur in BB geschrieben“ (etwa
  `WrittenInBbOnly`), den `confirmEntryIsNew` ohne Push liefert. Die Ablehnungen (`duplicateDecisionRefusal`) gelten
  ohne Ziel unverändert.

**Client (Entscheidung Roman 2026-12-11: Texte in dieser Task, nicht erst in ynab-sync-hvgyk)**
- „Ist neu“ mit dem neuen Ausgang: Toast „Als neu übernommen“ (Erfolg), ohne „geht nach YNAB“.
- Wartende Buchung ohne YNAB-Ziel (erkennbar an `LedgerEntryView.AwaitsYnab = false`, ledger-w3r9d): die
  Duplikat-Karte im Durchgehen zeigt „Möglicherweise doppelt“ statt „Möglicherweise doppelt · noch nicht in YNAB“, die
  gelbe Leiste im Detail „Wartet auf deine Entscheidung.“ statt „Geht erst nach deiner Entscheidung nach YNAB.“. Mit
  Ziel bleiben beide Texte. Die Wahl des Textes steht in einer reinen Funktion (Vorbild `assignKeyAction`), die View
  ruft sie nur auf.

## Acceptance criteria
- [ ] GIVEN kein YNAB-Ziel (Token oder Budget fehlt) und ein eingetragenes Import-Konto mit gespiegeltem
      Kassenbuch-Konto, WHEN `importTargetOfAccountWith` (bzw. das Ziel aus `liveResolveTargetOfAccountWith`) aufgelöst
      wird, THEN ist das Ergebnis das Kassenbuch-Konto ohne Push. Ohne Import-Konto scheitert es mit dem neuen Satz,
      der weder Token noch Budget nennt.
- [ ] GIVEN kein YNAB-Ziel und neue Umsätze, WHEN ein Comdirect-Abruf und ein ING-Abruf laufen (ImportPorts mit
      Fakes, ein YNAB-Port, der bei jedem Aufruf den Test scheitern lässt), THEN stehen die Buchungen im Kassenbuch,
      es gibt kein `EntryPushToYnabFailed`, keinen YNAB-Aufruf und keinen Spiegel-Auslöser, und das Ergebnis nennt
      die neuen Buchungen mit `NotInYnab = 0`.
- [ ] GIVEN kein YNAB-Ziel und ein Umsatz, der ein unsicheres Duplikat ist, WHEN der Abruf läuft, THEN steht die
      Buchung mit Wartemarke im Kassenbuch, ohne Push.
- [ ] GIVEN kein YNAB-Ziel und eine schon gebuchte, nicht verknüpfte Buchung mit derselben `import_id`, WHEN der
      Abruf sie wieder sieht, THEN wird sie nicht gesendet, es entsteht keine zweite Buchung und kein Ereignis.
- [ ] GIVEN kein YNAB-Ziel und eine wartende Buchung, WHEN „Ist neu“ bestätigt wird (`confirmEntryIsNew` ohne Push,
      dazu der Live-Anschluss in `Api.fs` mit leerem Token), THEN steht `EntryConfirmedAsNewInBb`, kein
      `EntryPushToYnabFailed`, kein Push, kein Spiegel-Auslöser, und das Ergebnis ist der neue Fall „nur in BB“.
- [ ] GIVEN ein YNAB-Ziel, THEN verhalten sich Abruf und „Ist neu“ wie vor der Task (die bestehenden Tests in
      `LedgerDuplicateDecisionTests.fs` und den Abruf-Tests bleiben grün, ohne Änderung ihrer Erwartungen).
- [ ] Client-`update` unter .NET: „Ist neu“ mit dem neuen Ausgang zeigt den Toast „Als neu übernommen“ und nimmt die
      Wartemarke weg wie bei `PushToYnabSent`.
- [ ] Reine Funktion für Karte und Leiste der wartenden Buchung: mit `AwaitsYnab = true` die heutigen Texte, mit
      `false` „Möglicherweise doppelt“ und „Wartet auf deine Entscheidung.“; Test für beide Fälle.
- [ ] Der neue Fall in `PushToYnabWriteBack` ist in den Playwright-Fixtures unter `scripts/*.test.mjs` nachgezogen,
      wo sie `confirmEntryIsNew` beantworten (CLAUDE.md, Laufzeitfalle Fable.Remoting).
- [ ] README banking-import beschreibt beide Fälle (**Invariante Abruf ohne YNAB-Lesen** und Ziel des Abrufs), README
      ledger den Ausgang von „Ist neu“ ohne Ziel. Der Fall ohne Ziel trägt „ohne Aufrufer in der Produktion“ bis
      ynab-sync-t62zr (Schalter); `npm run check:readme-delta` mit `--unwired banking-import-m7b3z` endet mit Exit 0.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Verfeinert am 2026-12-11 nach rw1j5. Erledigt durch rw1j5: Duplikatprüfung und Order-ID-Vorschlag lesen nur das
  Kassenbuch, die Schattenprüfung ist ausgebaut. Die alten Zeilenangaben gelten nicht mehr; Fundstellen:
  `importTargetOfAccountWith`, `liveResolveTargetOfAccountWith`, `liveIngImportTargetWith` (`Api.fs`),
  `ResolvedTarget` und der Aufruf von `resolved.Push` (`BankImport.fs`), `pushBankImports` und `confirmEntryIsNew`
  (`Ledger/CommandHandlers.fs`), `reviewConfirmedNewText` (`Ledger/Types.fs`), `possibleDuplicateNoticeReason` und
  `reviewDuplicateCard` (`Ledger/View.fs`).
- Vorbild für den Push als `option`: `ynabPushWith` in `Api.fs` (ADR 0112 Punkt 3, die übrigen Kassenbuch-Befehle).
- „Erneut senden“ (`retryPushToYnab`) ohne Ziel ist nicht Teil dieser Task: ohne Ziel zeigt BB keine Buchung als
  „nicht in YNAB“ (ledger-w3r9d), der Knopf erscheint dort nicht.
- Sichtbar wird die Änderung erst ohne YNAB-Ziel, also nach dem Schalter. Kein Punkt für die Prüfliste, solange
  Token und Budget gesetzt sind; die Texte prüft der Test der reinen Funktion.
- Test-Doktrin: Handler-Tests mit Ports als Funktionswerte (Vorbild `LedgerDuplicateDecisionTests.fs`), jede Stelle
  mit Live-Port (`liveResolveTargetOfAccountWith`, `liveIngImportTargetWith`, `confirmEntryIsNew` in `Api.fs`) per
  Verhalten belegt.
