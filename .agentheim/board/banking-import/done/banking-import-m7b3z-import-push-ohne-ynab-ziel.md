---
id: banking-import-m7b3z
title: "Abruf bucht ohne YNAB-Ziel ohne Push: Comdirect und ING schreiben nur ins Kassenbuch, nichts zählt als nicht in YNAB, „Ist neu“ bucht ohne Push"
status: done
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

## Outcome

Ohne YNAB-Ziel (`YnabTarget.readWith`, ADR 0112 Punkt 1, 3 und 8) bucht der Abruf von Comdirect und ING nur ins Kassenbuch, und „Ist neu“ schreibt nur die Entscheidung. Mit YNAB-Ziel bleibt alles wie vorher. Bis zum Schalter (ynab-sync-t62zr) greift der Weg ohne Ziel nur, wenn Token oder Budget fehlen.

Server:
- `src/Server/BankImport.fs`: `ResolvedTarget.Push` und der Push-Parameter von `ImportPorts.BookImports` sind jetzt `option`. `countsOf` zählt den neuen Ausgang `BookedInBbOnly` als gebucht, nicht als `NotInYnab`.
- `src/Server/Ledger/CommandHandlers.fs`: `pushBankImports` nimmt den Push als `option`. Ohne Push wird eine neu geschriebene Buchung `BookedInBbOnly` (neuer Fall in `ImportPushOutcome`). Eine schon gebuchte, nicht verknüpfte Buchung (vorher `SendImportAgain`) wird `SkippedKnownImport`, ohne Ereignis. Es gibt keinen Versand, kein `EntryPushToYnabFailed` und keinen Spiegel-Auslöser. Wartemarken werden wie vorher geschrieben. `confirmEntryIsNew` nimmt `EntryPush option`; ohne Push schreibt es nur `EntryConfirmedAsNewInBb` und liefert `WrittenInBbOnly`.
- `src/Shared/Domain.fs`: `PushToYnabWriteBack` hat den dritten Fall `WrittenInBbOnly`.
- `src/Server/Api.fs`: `importTargetOfAccountWith`/`importTargetWith` liefern jetzt `YnabTarget option * YnabAccountId * LedgerAccount`. Ohne Ziel löst das Konto weiter auf. Fehlt das Import-Konto, gilt ohne Ziel der neue Satz `importAccountMissingText` („Kein Import-Konto eingerichtet. Wähle es in den Settings unter YNAB aus.“), mit Ziel wie bisher `importNotConfiguredText`. `liveResolveTargetOfAccountWith` setzt `Push = target |> Option.map (fun t -> sendPrepared t.Token t.Budget)`. Neu ist `confirmEntryIsNewWith setting create triggerMirror now entryId`: mit Ziel `entryPushWith`, ohne Ziel `None`. Der Endpoint `confirmEntryIsNew` ruft es mit den echten Ports auf.

Client:
- `Ledger/Types.fs`: neuer Text `reviewConfirmedNewInBbText = "Als neu übernommen"`.
- `Ledger/State.fs`: `ReviewConfirmedNew` mit `WrittenInBbOnly` nimmt die Wartemarke weg wie bei `PushToYnabSent` (AwaitsYnab false, kein Fehlschlag, Zeile LastDone, Refresh). Außerhalb des Durchgehens kommt der Toast „Als neu übernommen“ (Erfolg). Bei `applyPushRetryResult` verhält sich `WrittenInBbOnly` wie gesendet. `PushRetried` mit `WrittenInBbOnly` zeigt keinen Toast, „Erneut senden“ liefert den Fall nie.
- `Ledger/View.fs`: Die reine Funktion `heldDuplicateTextsFor awaitsYnab` (Record `HeldDuplicateTexts` mit `CardMeta` und `NoticeReason`) wählt die Texte. Mit `AwaitsYnab = true` bleiben die bisherigen Texte, mit `false` heißt es „Möglicherweise doppelt“ und „Wartet auf deine Entscheidung.“. Die Duplikat-Karte (`reviewDuplicateCard`) und die gelbe Leiste (`PossibleDuplicateNotice`) rufen sie nur auf.

Tests (alle Daten erfunden):
- AC1: `LedgerCashBookingTests` (adapterTests). „ohne YNAB-Ziel (leerer Token | ohne Budget | ohne Token und Budget): Comdirect und ING lösen ins Kassenbuch-Konto auf, ohne Push“ prüft `importTargetWith`, `liveImportTargetWith` und `liveIngImportTargetWith` am Verhalten. Dazu kommen „ohne YNAB-Ziel und ohne Import-Konto: der Satz nennt nur das Konto“ und „ungültige Konto-Id und fehlendes gespiegeltes Konto scheitern wie mit Ziel“. Die beiden bestehenden Ziel-Fälle prüfen zusätzlich, dass mit Token und Budget ein Ziel bzw. ein Push da ist.
- AC2: `BankImportTests` „ohne YNAB-Ziel: neue Umsätze stehen im Kassenbuch, kein Push, kein Fehlschlag, kein Spiegel, NotInYnab 0“ (Comdirect). `IngImportTests` „ohne YNAB-Ziel: der ING-Abruf (Girokonto | Extra-Konto) bucht nur ins Kassenbuch …“. Beide laufen über das echte `pushBankImports`. `BookImports` prüft `push = None`, der Spiegel-Auslöser und der Push der Probe lassen den Test scheitern.
- AC3: `BankImportTests` „ohne YNAB-Ziel: ein unsicheres Duplikat steht mit Wartemarke im Kassenbuch, ohne Push“.
- AC4: `BankImportTests` „ohne YNAB-Ziel: eine schon gebuchte, nicht verknüpfte Buchung wird nicht gesendet, keine zweite, kein Ereignis“. Der Fall deckt sowohl eine Buchung mit altem Fehlschlag als auch eine ohne Versuch ab.
- AC5: `LedgerDuplicateDecisionTests` „Ist neu ohne YNAB-Ziel: nur die Entscheidung …“ (Handler mit `None`) und „Ist neu über den Live-Anschluss: mit leerem Token ohne Push, mit Token und Budget mit Push“ (`Server.Api.confirmEntryIsNewWith`, ein POST, der den Test scheitern lässt, und ein Spiegel, der den Test scheitern lässt).
- AC6: Die bestehenden Erwartungen sind unverändert. Geändert sind nur Aufrufe: der Push als `Some` (die Probes, `recordingPush`, `noPush`, ein lokaler `pushBankImports` mit `Some` in `LedgerTests`, Einzelstellen in LedgerIngImport/Mirror/PushFailure/Payee/YnabMerge), dazu das Tupel-Muster in `LedgerCashBookingTests` von 4 auf 3.
- AC7: `LedgerReviewClientTests` „Ist neu nur in BB: Wartemarke weg, Zeile wie gesendet, außerhalb der Toast Als neu übernommen“. Der Fall prüft auch die Listenzeile: gleich wie nach `PushToYnabSent`.
- AC8: `LedgerHeldDuplicateClientTests` „Karte und Leiste der wartenden Buchung: mit YNAB-Ziel die YNAB-Texte, ohne Ziel ohne YNAB“.
- AC9: Keine Playwright-Fixture unter `scripts/*.test.mjs` beantwortet `confirmEntryIsNew` oder `retryPushToYnab` (`grep` ohne Treffer), es gab also nichts nachzuziehen. Der neue Fall ist zusätzlich, Pflichtfelder sind nicht dazugekommen.
- Struktur-Wächter (`StructureGuardTests`, apiWirings): Das Muster `Push = sendPrepared token budgetId` heißt jetzt `Push = target |> Option.map (fun t -> sendPrepared t.Token t.Budget)`, mit den Gegenbeweisen „Abruf ohne Push“ und „Abruf mit Push auch ohne Ziel“. Neu ist das Muster für `confirmEntryIsNew = fun entryId -> confirmEntryIsNewWith Persistence.Settings.getSetting (YnabClient.createTransactionOn YnabClient.sharedHttpClient) Ledger.CommandHandlers.triggerMirrorInBackground DateTime.UtcNow entryId`, mit den Gegenbeweisen „Ist neu ohne Settings/ohne YNAB/ohne Spiegel“.

Gate: `./verify.sh` endet mit `VERIFY: PASS (dotnet 7028 grün, node 463 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`. Während des Laufs wurde keine Datei geändert.

README-Deltas:
- banking-import: `README_DELTA` oben (auch als `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-m7b3z.delta-banking-import.iter-1.json`), ersetzt **Importziel** und **Invariante Abruf ohne YNAB-Lesen**. `npm run check:readme-delta -- --bc banking-import --delta <datei> --unwired banking-import-m7b3z` endet mit Exit 0, „Ganz nachlesen: keine Einträge“.
- ledger: Das Delta steht nicht im README_DELTA-Block, weil der Block nur das eigene README trägt. Es liegt als `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-m7b3z.delta-ledger.iter-1.json` vor und ersetzt **Unsicheres Duplikat („doppelt?“)** (Leiste ohne Ziel), **Ist neu** und **Duplikat-Karte** in `## Ubiquitous language`. Dazu kommen Handänderungen (auch als `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-m7b3z.hand-ledger.iter-1.md`):
  Handänderungen im ledger-README (Abschnitt `## Key commands`, Bullets *WartendeÜbernehmen* und *BuchungÜbernehmen (Comdirect-Import-Push)*, per replace nicht erreichbar):
  - ALT: `Ledger.CommandHandlers.confirmEntryIsNew` (Ports `EntryPush` und Spiegel-Auslöser), API `LedgerApi.confirmEntryIsNew: Guid -> Async<Result<PushToYnabWriteBack, string>>` mit dem Einzel-Push aus `entryPushWith`.
    NEU: `Ledger.CommandHandlers.confirmEntryIsNew` (Ports `EntryPush option` und Spiegel-Auslöser), API `LedgerApi.confirmEntryIsNew: Guid -> Async<Result<PushToYnabWriteBack, string>>` über `Server.Api.confirmEntryIsNewWith`, mit YNAB-Ziel (`YnabTarget.readWith`) mit dem Einzel-Push aus `entryPushWith`.
  - ALT: Ok nennt `PushToYnabSent` oder `PushToYnabFailed <Grund>`.
    NEU: Ok nennt `PushToYnabSent` oder `PushToYnabFailed <Grund>`. Ohne YNAB-Ziel ist der Push `None` (banking-import-m7b3z, ohne Aufrufer in der Produktion bis zum Schalter „ohne YNAB“ (ynab-sync-t62zr)): nur `EntryConfirmedAsNewInBb`, kein Spiegel-Auslöser, Ok nennt `WrittenInBbOnly`.
  - ALT: verknüpft `AlreadyImported`, sonst erneuter Versand.
    NEU: verknüpft `AlreadyImported`, sonst erneuter Versand. Ohne YNAB-Ziel ist der Push `None` (banking-import-m7b3z, ohne Aufrufer in der Produktion bis zum Schalter „ohne YNAB“ (ynab-sync-t62zr)): `pushBankImports` sendet nichts, eine neue Buchung ist `BookedInBbOnly`, eine schon gebuchte, nicht verknüpfte `SkippedKnownImport`, ohne Fehlschlag und ohne Spiegel-Auslöser.
  `npm run check:readme-delta -- --bc ledger --delta <delta-ledger> --hand <hand-ledger> --unwired banking-import-m7b3z` endet mit Exit 0 (3 Paare angewendet). Aus „Ganz nachlesen“: Key commands *BuchungÜbernehmen (Comdirect-Import-Push)* ist nachgezogen (Handänderung), *WartendeÜbernehmen* ist nachgezogen (Handänderung), *WartendeVerwerfen* passt, Key events *EntryHeldAsPossibleDuplicate* passt.

Vom Worker entschieden (für die Prüfliste, Punkt (b)):
1. Bei einer schon gebuchten, nicht verknüpften Buchung ohne Ziel heißt der Ausgang `SkippedKnownImport`, ein neuer Fall kam dafür nicht dazu. Er zählt in `FetchCounts` nirgends, wie heute eine erneut gesendete Buchung.
2. Der Satz für ein fehlendes Import-Konto ohne Ziel verweist weiter auf „Settings unter YNAB“, weil die Einstellung dort liegt. Mit dem Schalter (ynab-sync-t62zr/hvgyk) ist zu prüfen, ob dieser Bereich ohne YNAB sichtbar bleibt.
3. Wie bisher bei den übrigen Push-Fabriken gilt ein leerer Token jetzt als „kein Ziel“ (`YnabTarget.decide`). Vorher führte er beim Import zu einem Push mit 401.
