---
id: ynab-sync-t62zr
title: "Entscheidung „ohne YNAB“: eine Einstellung mit Zeitpunkt, YnabTarget entscheidet daran, jede YNAB-Stelle hört darauf; Spiegel, Übernahme und Referenz stehen dann still (Etappe 4 Punkt 7, Teil 1)"
status: done
type: feature
context: ynab-sync
created: 2026-12-10
completed:
depends_on: [budgeting-mz7gg, banking-import-m7b3z]
blocks: [ynab-sync-f21nv, ynab-sync-hvgyk]
tags: [etappe-4, ohne-ynab, schalter, server]
related_adrs: [0106, 0112, 0083]
related_research: []
prior_art: []
---

## Why
Etappe 4 Punkt 7. YNAB ist ab dem 2. Februar 2027 nicht mehr nutzbar. `YnabTarget.decide` gilt heute nur für die
Schreibwege von Kassenbuch, Kategorien, Bob, Übernahme und Referenz. Spiegel, Budget-Seite, Import, `entryPushWith`,
`getBudgets` und der Verbindungstest lesen Token und Budget selbst; einen Schalter gibt es nicht.

Roman (2026-12-10): umschalten, sobald alles gebaut ist, **kein Rückweg** in BB (YNAB bleibt bis zum 1. Februar
Nachschlagewerk, BB holt nichts nach). Diese Task baut die Entscheidung und hängt alle Stellen daran. Das Umschalten
selbst (Knopf, letzter Vollabruf, Bestätigung) ist `ynab-sync-f21nv`; bis dahin hat der Zustand „ohne YNAB“ in der
Produktion keinen Aufrufer.

## What
- Eine Einstellung „ohne YNAB seit <Zeitpunkt UTC>“ in `settings` (Zustand nach ADR 0083, kein Geld), einmal gesetzt,
  nie zurückgesetzt. Kein Endpoint setzt sie in dieser Task; Tests setzen sie direkt.
- `YnabTarget.decide` bekommt den Schalter als dritten Wert: ist er gesetzt, gibt es kein Ziel, egal was in Token und
  Budget steht. `readWith`, `activeWith` und `Api.ynabAccessWith` (Übernahme, Referenz) folgen damit von selbst.
- Jede Stelle, die heute Token und Budget roh liest oder `decide` mit beiden Werten selbst ruft, läuft über die eine
  Entscheidung (Stand 2026-12-11 spät, nach `banking-import-m7b3z`, Zeilen in `src/Server/Api.fs`, wenn nicht anders
  genannt):
  - Spiegel: `Ledger.CommandHandlers.mirrorYnabBudget` (CommandHandlers.fs um 1981) und damit
    `triggerMirrorInBackground` und `retryPushToYnab`.
  - Budget-Seite: `budgetApiWith` liest `ynabSettingsWith` (um 1906, 1952, 2113) und ruft `YnabTarget.decide` mit
    Token und Budget selbst (um 1504, 1528, 1572, 1603, 1857, 2017), dazu `withYnabPort` und `withYnabPortText`
    (um 1440 bis 1475) und `Budgeting.Categories.ynabTarget` (Categories.fs um 31). Vorschlag: diese Stellen lesen das
    Ziel (`readWith`) statt Token und Budget, dann braucht kein Aufrufer den dritten Wert von `decide`.
  - Kassenbuch: `entryPushWith` (um 1070, liest die Schlüssel noch als Zeichenkette). `loadYnabTransactionsOfAccount`
    gibt es seit `banking-import-rw1j5` nicht mehr.
  - Import: `importTargetOfAccountWith` (um 574) liest seit `banking-import-m7b3z` über `YnabTarget.readWith` und folgt
    damit von selbst; der Test je Stelle gilt trotzdem.
  - Einstellungen: `getBudgets` (um 706), `getBudgetDetails` (um 714) und `testYnabConnection` (um 355).
  - `YnabTarget.settingsWith` bleibt nur für Stellen, die beide Werte zum Anzeigen brauchen; jede Nutzung ist im
    Outcome einzeln begründet.
- Ohne YNAB: `mirrorYnabBudget` ruft YNAB nicht und meldet den festen Satz „BB läuft ohne YNAB.“ als Ergebnis (kein
  Lauf-Status „fehlgeschlagen“). Öffnen des Kassenbuchs, PWA im Vordergrund, ein Push und Bob lösen keinen Lauf aus.
  `getBudgets` und `testYnabConnection` antworten mit demselben Satz ohne YNAB-Aufruf.
- `TakeoverWorker` und `ReferenceWorker` stehen ohne YNAB still, ohne Log-Zeile je Takt.
- Der Client lädt die Kategorien für Regeln und Kassenbuch-Filter auch ohne YNAB-Budget (Client/State.fs um 529,
  766, 845, 910: heute nur mit `DefaultBudgetId`). `ledgerCategoriesSetupGap` meldet ohne YNAB keine Lücke. Der Server
  liest `getCategories` schon aus BB (`categoryPickerWith`) und übergeht die `YnabBudgetId`; ändert sich die Signatur
  in `src/Shared/Api.fs`, die Playwright-Fixtures im selben Schritt nachziehen.
- Zielkonten von Bob und Abruf bleiben in dieser Task als YNAB-Konto-Id in den Einstellungen gespeichert. Sie lösen
  sich schon heute allein über `ledger_accounts` auf (`findAccountByYnabAccountId`, `resolveQuickAddAccountWith`,
  ING `mirroredYnabAccountsWith`), ohne YNAB-Aufruf. Abweichung von der Fassung vom 2026-12-10 („aus
  `ledger_accounts` statt als YNAB-Konto-Id“), Grund: die gespiegelten Konten behalten ihre YNAB-Id, der Umbau auf
  Kassenbuch-Konto-Ids wird erst nötig, wenn ein Konto in BB angelegt wird (Zeile „Konto anlegen“ im Fahrplan,
  Punkt 7) und gehört zur Kontowahl in den Einstellungen (`ynab-sync-hvgyk`, `banking-import-q3v8k`).

## Acceptance criteria
- [ ] GIVEN Token und Budget gesetzt und „ohne YNAB“ gesetzt, WHEN `YnabTarget.decide` entscheidet, THEN gibt es kein
      Ziel; ohne „ohne YNAB“ entscheidet es wie vorher (reine Tests, alle Kombinationen).
- [ ] GIVEN „ohne YNAB“ und YNAB-Ports, die werfen, WHEN je Stelle der Liste in „What“ aufgerufen wird (Spiegel,
      Budget-Seite lesen und jeder Budget-Befehl, Import-Ziel, `entryPushWith`, `getBudgets`, `getBudgetDetails`,
      `testYnabConnection`), THEN ruft keine YNAB, und jede verhält sich wie ohne YNAB-Ziel bzw. antwortet mit „BB
      läuft ohne YNAB.“. Ein Test je Stelle auf Handler- oder Adapter-Ebene.
- [ ] GIVEN „ohne YNAB“, WHEN eine Buchung in BB erfasst wird, Bob bucht oder `retryPushToYnab` läuft, THEN startet
      kein Spiegel-Lauf und kein Lauf-Status „fehlgeschlagen“ wird gespeichert.
- [ ] GIVEN „ohne YNAB“, WHEN `TakeoverWorker` und `ReferenceWorker` einen Takt laufen, THEN rufen sie YNAB nicht und
      schreiben keine Log-Zeile.
- [ ] GIVEN Einstellungen ohne YNAB-Budget, WHEN die Seite Regeln oder das Kassenbuch öffnet, THEN lädt der Client
      die Kategorien (Client-`update` unter .NET), und `ledgerCategoriesSetupGap` meldet keine Lücke.
- [ ] GIVEN „ohne YNAB“, WHEN Bob eine Vorschau anlegt und ein Abruf bucht, THEN lösen sich Quick-Add-Konto und
      Importkonto über `ledger_accounts` auf, ohne YNAB-Aufruf.
- [ ] GIVEN „ohne YNAB“ nicht gesetzt, THEN ist das Verhalten aller Stellen unverändert (bestehende Tests grün).
- [ ] Jede Stelle, die einen Live-Port oder `Persistence.Settings.getSetting` an die neue Entscheidung anschließt,
      steht im Outcome mit ihrem Beleg (Test-Doktrin Punkt 3).
- [ ] Nachtrag in ADR 0112 Punkt 1: das Ziel hängt am Schalter, die Liste der Stellen.
- [ ] README ynab-sync (und budgeting, ledger, wo Sätze das Ziel beschreiben) nennt die Entscheidung; der Zustand
      „ohne YNAB“ ist als ohne Aufrufer in der Produktion bis `ynab-sync-f21nv` gekennzeichnet.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Der Spiegel-Fall aus Etappe 4 Punkt 7 (eine nur in BB angelegte Kategorie würde als in YNAB gelöscht markiert,
  `CategoryList.rowsAfterFetch`) tritt ohne Rückweg nicht ein: mit aktivem Ziel geht jede neue Kategorie nach YNAB,
  nach dem Schalter läuft kein Spiegel mehr. Beim Verfeinern am 2026-12-11 bestätigt, keine eigene Task.
- Der Token bleibt beim Umschalten gespeichert und wird nur nicht mehr gelesen; er fällt mit dem Rückbau weg
  (Roman, 2026-12-11).
- Sichtbare YNAB-Texte bleiben in dieser Task unverändert; sie verschwinden mit `ynab-sync-hvgyk`.
- `budgeting-mz7gg` (Budget ohne YNAB) und `banking-import-m7b3z` (Abruf ohne Ziel ohne Push) sind erledigt; der
  Abruf liest seit `banking-import-rw1j5` keine YNAB-Buchungen mehr. Stellenliste am 2026-12-11 spät am Code
  nachgezogen.
- Export aus YNAB (ohne Targets und Notizen) macht Roman vor dem 2. Februar von Hand.

## Verifier note (iteration 1)
REASONS:
- Kriterium 2 (mit „ohne YNAB“ je Stelle der Liste in „What“, „Budget-Seite lesen und jeder Budget-Befehl“, ein Test auf Handler- oder Adapter-Ebene mit werfenden YNAB-Ports) ist nicht ganz gedeckt. Der Test der Budget-Seite in src/Tests/WithoutYnabSwitchTests.fs („die Budget-Seite liest und schreibt ohne YNAB wie ohne YNAB-Ziel, die YNAB-Befehle melden den Satz“) vergleicht die Seite mit Schalter mit der Seite ohne Einrichtung für getBudgetFrame, getBudgetMonth, syncBudgetMonth, previewTargets, retryFailedTargets, moveMoney, assignMoney, assignMany, setTargetPause, changeCategoryTarget, getTargetCheck, retryTargetToYnab und writeAllTargetsToYnab. `applyTargets` („Targets anwenden“, ein Budget-Befehl, der mit Ziel nach YNAB schreibt, `applyTargetsWith target …` in src/Server/Api.fs) wird nicht aufgerufen. Auch sonst prüft kein Test applyTargets mit gesetztem Schalter: TargetsApplyTests hat nur die mechanische Änderung `decide … None` bekommen. Das Outcome sagt „Budget-Seite jeder Endpoint gegen dieselbe Seite ohne Einstellungen“, für applyTargets stimmt das nicht.
- Kriterium 3 (mit „ohne YNAB“: WHEN eine Buchung in BB erfasst wird, Bob bucht oder retryPushToYnab läuft, THEN startet kein Spiegel-Lauf und kein Lauf-Status „fehlgeschlagen“ wird gespeichert): Bob ist gedeckt (BotApiTests, „Token und Budget gesetzt, ohne YNAB“, Push und Spiegel-Auslöser werfen). retryPushToYnab ist gedeckt („Erneut senden antwortet ohne YNAB mit dem Satz, ohne Push und ohne Spiegel“). Für die Erfassung in BB („Neue Buchung“, LedgerBookingPorts oder addCashExpenseWith) gibt es keinen Test mit gesetztem Schalter. LedgerBookingCaptureTests hat nur seine Fakes so geändert, dass sie für `without_ynab_since` None liefern; das hält den alten Weg fest und deckt den Weg mit Schalter nicht. Der allgemeine Test „Spiegel im Hintergrund“ ruft den Spiegel-Lauf direkt auf. Er zeigt nie, dass eine Erfassung mit gesetztem Schalter den Auslöser überspringt.
- Alles andere stimmt (VERIFY: PASS im Worktree, check:readme-delta Exit 0 für alle vier BCs, der Nachtrag zu ADR 0112 passt zum Code, die Anschlüsse an Live-Ports sind über Strukturwächter mit Gegenbeweisen belegt).
SUGGESTED_FIX: `applyTargets` in den Vergleich „gleich“ im Test der Budget-Seite in WithoutYnabSwitchTests.fs aufnehmen, mit einem künftigen Monat und einer TargetPreview mit CommandId, damit die Validierung durchgeht und das Ziel gebaut wird. Einen Test ergänzen, in dem die Erfassung („Neue Buchung“ über LedgerBookingPorts) mit Token, Budget und `without_ynab_since` läuft, mit werfendem Push und werfendem Spiegel-Auslöser, und prüft, dass kein Spiegel-Lauf startet und kein Lauf-Status „fehlgeschlagen“ gespeichert wird. Danach `./verify.sh` neu laufen lassen.
ITERATION_HINT: likely-fixable

## Outcome

Die eine Entscheidung „YNAB-Ziel“ hängt am Schalter „ohne YNAB“ (Etappe 4 Punkt 7, Teil 1). Kein Endpoint setzt ihn; „ohne YNAB“ ist ohne Aufrufer in der Produktion bis ynab-sync-f21nv.

**Schalter und Entscheidung** (`src/Server/YnabTarget.fs`): Einstellung `without_ynab_since` (`WithoutYnabSettingKey`, Zeitpunkt in UTC, jeder nicht leere Wert gilt als gesetzt), fester Satz `WithoutYnabText` = „BB läuft ohne YNAB.“. `decide token budget withoutYnabSince` (dritter Wert) liefert mit Schalter nie ein Ziel; `explain` nennt den Grund (`NoTarget.WithoutYnab | TokenMissing | BudgetMissing`), `resolveWith` liest die drei Einstellungen, `readWith`/`activeWith` folgen, `tokenWith` für Stellen ohne Budget. `settingsWith` ist jetzt privat: außerhalb liest keine Stelle Token und Budget roh, um selbst zu entscheiden (die einzige verbleibende Rohlesung ist `loadAppSettingsFrom` für die Anzeige der Einstellungen, sie entscheidet nichts).

**Stellen** (jede über die eine Entscheidung):
- Spiegel: `Ledger.CommandHandlers.mirrorYnabBudgetWith` (neu), `mirrorYnabBudget` nutzt es; ohne Ziel kein Lauf, kein Lauf-Status, mit Schalter Ergebnis „BB läuft ohne YNAB.“. Damit auch `triggerMirrorInBackground` und der Spiegel vor „Erneut senden“.
- Erneut senden: `Api.retryPushToYnabWith` bekommt `withoutYnab`; mit Schalter der Satz ohne Push, Spiegel, Ereignis. `entryPushWith` liest `resolveWith` statt `"ynab_token"`/`"ynab_default_budget_id"` als Zeichenkette.
- Budget-Seite: `budgetApiWith` liest je Anfrage `YnabTarget.readWith setting`; `budgetFrameFor`, `budgetMonthFor`, `syncBudgetMonthFor`, `destinationWith`/`destinationFor`, `previewTargetsWith`, `applyTargetsWith`, `retryFailedTargetsWith`, `moveMoneyWith`, `assignMoneyWith`, `assignManyWith`, `setTargetPauseWith`, `targetCheckWith` tragen `target: YnabTarget option` statt Token und Budget, kein Aufrufer ruft `decide` mehr selbst. `withYnabPort`/`withYnabPortText` nehmen `Result<YnabTarget, NoTarget>` (`noYnabTargetText`); `retryTargetToYnab` und `writeAllTargetsToYnab` fragen `resolveWith`. `ynabSettingsWith` ist entfallen.
- Kategorien: `Budgeting.Categories.ynabTarget` nimmt das Ziel aus `readWith`.
- Übernahme, Referenz, Anker: Port-Feld `Settings` liefert `Result<YnabAccess, NoTarget>` (`Api.ynabAccessWith` über `resolveWith`); neuer Fall `TakeoverOutcome.WithoutYnab` (`TakeoverWorker.noAccessOutcome`), keine Log-Zeile, Takt 6 Stunden.
- Einstellungen: `Api.withYnabToken` (getBudgets, getBudgetDetails) und `Api.testYnabConnectionWith` (neu, aus dem Endpoint gezogen) über `tokenWith`; mit Schalter der Satz ohne YNAB-Aufruf.
- Import-Ziel (`importTargetOfAccountWith`), Bob, Schreibwege des Kassenbuchs: lasen schon `readWith`, folgen von selbst.
- Client (`src/Client/State.fs`): Regeln und Kassenbuch laden die Kategorien bei jeden gelesenen Einstellungen, auch ohne YNAB-Budget (Port `GetCategories: unit -> …`, Live-Port übergibt eine leere Budget-Id, der Server liest sie nicht; Vertrag in `src/Shared` unverändert, keine Fixtures betroffen). `ledgerCategoriesSetupGap`, `categoriesNoYnab`, `categoriesNoBudget` und `isCategoriesSetupGap` sind entfallen (ohne Erzeuger).

**Tests**: neu `src/Tests/WithoutYnabSwitchTests.fs` (Spiegel, Spiegel im Hintergrund, Erneut senden, Einzel-Push, Budget-Liste/Details, Verbindungstest, Import-Ziel und Quick-Add-Konto über `ledger_accounts`, Budget-Seite: jeder Endpoint der BudgetApi, auch `applyTargets` mit Befehls-Id in einem künftigen Monat (Validierung geht durch, das Schreibziel entsteht und plant auf BBs Monat), gegen dieselbe Seite ohne Einstellungen, mit werfenden Ports, Übernahme/Referenz/Anker je ein Takt ohne Log-Zeile); `YnabTargetTests` alle Kombinationen aus Token, Budget und Schalter, `explain`, `tokenWith`; Fall „ohne YNAB“ in CategoryAdminTests und BotApiTests (Liste, Vorschau, Commit ohne Push und Spiegel); in LedgerBookingCaptureTests „API-Adapter mit Token, Budget und „ohne YNAB“: die Buchung steht im Kassenbuch, kein Push, kein Spiegel-Lauf“ (Neue Buchung über `addLedgerBookingWith` und `LedgerBookingPorts`, Push und Spiegel-Auslöser werfen; einen Lauf-Status „fehlgeschlagen“ speichert nur der Lauf im Hintergrund, den der Auslöser startet, also keiner; der Code zog den Auslöser schon nicht, keine Codeänderung); Client-Tests in LedgerCategoriesAwaitSettingsTests, LedgerCategoriesSyncTests, RulesListTests. Testfälschungen, die für jeden Schlüssel denselben Wert lieferten, geben für `without_ynab_since` jetzt `None`. Gegenprobe: `isWithoutYnab` fest auf `false` gesetzt macht 9 Tests rot (YnabTargetTests, WithoutYnabSwitchTests, BudgetTakeoverTests „Settings“, CategoryAdminTests, BotApiTests). Ohne Schalter bleibt alles unverändert: alle bestehenden Tests grün.

**Live-Anschlüsse (Test-Doktrin Punkt 3)**:
- `mirrorYnabBudget` = `mirrorYnabBudgetWith Core.Settings.getSetting` mit `liveMirrorFetchers`: neuer Strukturwächter `isMirrorOnLiveSettings` mit Gegenbeweis (StructureGuardTests).
- `ledgerApi.retryPushToYnab` (`YnabTarget.withoutYnabWith Persistence.Settings.getSetting`), `settingsApi.testYnabConnection`, `ynabApi.getBudgets`, `ynabApi.getBudgetDetails`: neue Muster in `apiWirings` (`findMissingApiWirings`) mit Mutanten (Schalter fest `false`, leerer Schalter, fremde Einstellungen, fremder Client).
- `budgetApiWith` → `YnabTarget.readWith setting`: Verhalten über `budgetApiWith` (WithoutYnabSwitchTests); `liveBudgetApi Persistence.Settings.getSetting` unverändert. Die Muster für `destinationWith`, `budgetMonthFor`, `syncBudgetMonthFor` in `apiWirings` auf `target` nachgezogen.
- `categoryApiWith` → `readWith`: CategoryAdminTests; `categoryApi` mit `Persistence.Settings.getSetting` unverändert im Wächter.
- `liveTakeoverPort`/`liveReferencePort` über `ynabAccessWith Persistence.Settings.getSetting`: bestehende Muster und Mutanten in `apiWirings`; `ynabAccessWith` per Verhalten in BudgetTakeoverTests „Settings“ (mit Fall „ohne YNAB“).
- `entryPushWith Persistence.Settings.getSetting …`: bestehendes Muster.

**Gate**: `./verify.sh` endet mit `VERIFY: PASS (dotnet 7042 grün, node 463 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`. Sweeps nicht gelaufen (sichtbar ändert sich nur der Fall ohne YNAB-Budget, den es in der Produktion nicht gibt).

**Iteration 2** (Verifier-FAIL in Iteration 1, likely-fixable): zwei Tests ergänzt, `applyTargets` im Vergleich der Budget-Seite (WithoutYnabSwitchTests) und die Erfassung „Neue Buchung“ mit Schalter (LedgerBookingCaptureTests). Die Fälle mit Datenbank in WithoutYnabSwitchTests legen ihre Schemata jetzt selbst an (Kassenbuch, Budget, Einstellungen), damit sie auch allein laufen. Kein Produktionscode geändert, keine README-Sätze geändert: die Delta- und Hand-Dateien aus Iteration 1 (`*.iter-1.*`) gelten weiter.

**ADR**: Nachtrag „2026-12-11 (ynab-sync-t62zr)“ in `0112-schreibwege-ohne-ynab-ein-ynab-ziel-fuers-kassenbuch.md` (ganzer Text im ADRS-Block, `related_tasks` ergänzt).

**README-Deltas**:
- ynab-sync: README_DELTA oben (auch `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ynab-sync-t62zr.delta-ynab-sync.iter-1.json`), neuer Bullet **Ohne YNAB (Schalter)**. `npm run check:readme-delta -- --bc ynab-sync --delta <datei>`: Exit 0, Prüfung 8 für ynab-sync-f21nv, „Ganz nachlesen: keine Einträge“.
- budgeting: nicht im Block (der Block trägt nur das eigene README), Delta `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ynab-sync-t62zr.delta-budgeting.iter-1.json` ersetzt **Budget ohne YNAB-Ziel**, **Übernahme im Hintergrund**, **YNAB-Referenz** und in Key commands **TargetErneutSenden**; Handänderungen `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ynab-sync-t62zr.hand-budgeting.iter-1.md` (unten). Check mit `--hand`: Exit 0, 4 Paare angewendet, „Ganz nachlesen: keine Einträge“.
- ledger: Delta `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ynab-sync-t62zr.delta-ledger.iter-1.json` ersetzt **YNAB-Ziel** und **Kategorien warten auf Settings**; Handänderungen `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ynab-sync-t62zr.hand-ledger.iter-1.md`. Check mit `--hand`: Exit 0, 5 Paare angewendet. Ganz nachlesen: Key commands *BuchungÜbernehmen* passt (Handänderung zieht den Satz zum Schalter nach), *KategorieÄndern* passt, *ÜbertragSetzen* passt, *BetragSetzen* passt.
- banking-import: kein Delta (`[]`), Handänderungen `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ynab-sync-t62zr.hand-banking-import.iter-1.md`. Check mit `--hand`: Exit 0, 2 Paare angewendet.
Die Handänderungen ersetzen jede Stelle „bis zum Schalter „ohne YNAB“ (ynab-sync-t62zr)“ und „bis ynab-sync-t62zr (Schalter „ohne YNAB“)“: der Schalter ist jetzt gebaut, angeschlossen wird er erst mit ynab-sync-f21nv.

Handänderungen budgeting:
- ALT: ohne YNAB-Ziel planen sie auf BBs Monat, ohne Aufrufer in der Produktion bis ynab-sync-t62zr (Schalter „ohne YNAB“)
  NEU: ohne YNAB-Ziel planen sie auf BBs Monat, ohne Aufrufer in der Produktion bis ynab-sync-f21nv (Umschalten „ohne YNAB“)
- ALT: Ohne YNAB-Ziel ist nichts offen (`Assignments.withoutOpenWriteBacks`: bestätigt auf Soll und Weggeschoben, keine **Offene Rückschreibung**, kein Zurückziehen), ohne Aufrufer in der Produktion bis ynab-sync-t62zr (Schalter „ohne YNAB“)
  NEU: Ohne YNAB-Ziel ist nichts offen (`Assignments.withoutOpenWriteBacks`: bestätigt auf Soll und Weggeschoben, keine **Offene Rückschreibung**, kein Zurückziehen), ohne Aufrufer in der Produktion bis ynab-sync-f21nv (Umschalten „ohne YNAB“)
- ALT: Den Weg ohne Ziel nimmt die Produktion erst ohne Token oder Budget, ohne Aufrufer in der Produktion bis ynab-sync-t62zr (Schalter „ohne YNAB“)
  NEU: Den Weg ohne Ziel nimmt die Produktion erst ohne Token oder Budget, ohne Aufrufer in der Produktion bis ynab-sync-f21nv (Umschalten „ohne YNAB“)
- ALT: ein ungültiger Monat wird an der Grenze abgelehnt, ohne YNAB-Ziel antwortet es `MonthUnchanged` ohne YNAB-Aufruf, ohne Aufrufer in der Produktion bis ynab-sync-t62zr (Schalter „ohne YNAB“)
  NEU: ein ungültiger Monat wird an der Grenze abgelehnt, ohne YNAB-Ziel antwortet es `MonthUnchanged` ohne YNAB-Aufruf, ohne Aufrufer in der Produktion bis ynab-sync-f21nv (Umschalten „ohne YNAB“)

Handänderungen ledger:
- ALT: Wartet auf deine Entscheidung.“, `heldDuplicateTextsFor`, banking-import-m7b3z, ohne Aufrufer in der Produktion bis zum Schalter „ohne YNAB“ (ynab-sync-t62zr)
  NEU: Wartet auf deine Entscheidung.“, `heldDuplicateTextsFor`, banking-import-m7b3z, ohne Aufrufer in der Produktion bis zum Umschalten „ohne YNAB“ (ynab-sync-f21nv)
- ALT: Ohne YNAB-Ziel (banking-import-m7b3z, ADR 0112 Punkt 3, ohne Aufrufer in der Produktion bis zum Schalter „ohne YNAB“ (ynab-sync-t62zr)
  NEU: Ohne YNAB-Ziel (banking-import-m7b3z, ADR 0112 Punkt 3, ohne Aufrufer in der Produktion bis zum Umschalten „ohne YNAB“ (ynab-sync-f21nv)
- ALT: - **Duplikat-Karte** (ledger-v6s7c, ADR 0093): die Karte einer wartenden Buchung im Durchgehen, mit gelbem Rand: „Möglicherweise doppelt · noch nicht in YNAB“ (ohne YNAB-Ziel, `AwaitsYnab = false`, nur „Möglicherweise doppelt“, Text aus der reinen Funktion `heldDuplicateTextsFor`, banking-import-m7b3z, ohne Aufrufer in der Produktion bis zum Schalter „ohne YNAB“ (ynab-sync-t62zr)
  NEU: - **Duplikat-Karte** (ledger-v6s7c, ADR 0093): die Karte einer wartenden Buchung im Durchgehen, mit gelbem Rand: „Möglicherweise doppelt · noch nicht in YNAB“ (ohne YNAB-Ziel, `AwaitsYnab = false`, nur „Möglicherweise doppelt“, Text aus der reinen Funktion `heldDuplicateTextsFor`, banking-import-m7b3z, ohne Aufrufer in der Produktion bis zum Umschalten „ohne YNAB“ (ynab-sync-f21nv)
- ALT: Eine schon vorhandene Buchung zur ImportId entscheidet `knownImportDecision`: wartend oder verworfen `SkippedKnownImport` (kein Ereignis, kein Versand), verknüpft `AlreadyImported`, sonst erneuter Versand. Ohne YNAB-Ziel ist der Push `None` (banking-import-m7b3z, ohne Aufrufer in der Produktion bis zum Schalter „ohne YNAB“ (ynab-sync-t62zr)
  NEU: Eine schon vorhandene Buchung zur ImportId entscheidet `knownImportDecision`: wartend oder verworfen `SkippedKnownImport` (kein Ereignis, kein Versand), verknüpft `AlreadyImported`, sonst erneuter Versand. Ohne YNAB-Ziel ist der Push `None` (banking-import-m7b3z, ohne Aufrufer in der Produktion bis zum Umschalten „ohne YNAB“ (ynab-sync-f21nv)
- ALT: Ok nennt `PushToYnabSent` oder `PushToYnabFailed <Grund>`. Ohne YNAB-Ziel ist der Push `None` (banking-import-m7b3z, ohne Aufrufer in der Produktion bis zum Schalter „ohne YNAB“ (ynab-sync-t62zr)
  NEU: Ok nennt `PushToYnabSent` oder `PushToYnabFailed <Grund>`. Ohne YNAB-Ziel ist der Push `None` (banking-import-m7b3z, ohne Aufrufer in der Produktion bis zum Umschalten „ohne YNAB“ (ynab-sync-f21nv)

Handänderungen banking-import:
- ALT: Ohne YNAB-Ziel löst das Ziel trotzdem über das YNAB-Konto zum gespiegelten Kassenbuch-Konto auf, nur ohne Push (`None`, banking-import-m7b3z, ADR 0112 Punkt 8, ohne Aufrufer in der Produktion bis zum Schalter „ohne YNAB“ (ynab-sync-t62zr)
  NEU: Ohne YNAB-Ziel löst das Ziel trotzdem über das YNAB-Konto zum gespiegelten Kassenbuch-Konto auf, nur ohne Push (`None`, banking-import-m7b3z, ADR 0112 Punkt 8, ohne Aufrufer in der Produktion bis zum Umschalten „ohne YNAB“ (ynab-sync-f21nv)
- ALT: Ohne YNAB-Ziel (banking-import-m7b3z, ADR 0112 Punkt 3 und 8, ohne Aufrufer in der Produktion bis zum Schalter „ohne YNAB“ (ynab-sync-t62zr)
  NEU: Ohne YNAB-Ziel (banking-import-m7b3z, ADR 0112 Punkt 3 und 8, ohne Aufrufer in der Produktion bis zum Umschalten „ohne YNAB“ (ynab-sync-f21nv)

**Vom Worker entschieden** (für die Prüfliste, Punkt (b)):
1. Schlüssel `without_ynab_since`; jeder nicht leere Wert zählt als gesetzt (ein kaputter Zeitstempel schaltet YNAB nicht wieder ein).
2. „Verbindung testen“ meldet den Satz als `SettingsError.DatabaseError ("validation", …)`, damit die Seite genau „BB läuft ohne YNAB.“ zeigt, ohne neuen Fall in `src/Shared`.
3. „Erneut senden“ lehnt nur mit dem Schalter vorab ab; ohne Token bleibt es wie bisher (der Spiegel scheitert zuerst).
4. Ein Token oder Budget nur aus Leerzeichen gilt jetzt auch für Spiegel, Einzel-Push und die beiden YNAB-Befehle der Budget-Seite als fehlend (wie schon in `decide`); vorher ging ein Aufruf mit leerem Token zu YNAB.
5. Übernahme, Referenz und Anker prüfen mit dem Schalter alle 6 Stunden neu.
6. Die Sätze „YNAB ist in den Settings nicht eingerichtet“ und „Kein Standard-Budget in den Settings gewählt“ im Kategorie-Picker entfallen, weil die Kategorien ohne YNAB laden; die übrigen sichtbaren YNAB-Texte bleiben für ynab-sync-hvgyk.

**Kann-Sammlung ledger** (eine Zeile): Das Kassenbuch wartet beim Laden der Kategorien noch auf die Einstellungen (`CategoriesAwaitSettings`), obwohl der Abruf sie seit ynab-sync-t62zr nicht mehr braucht; das Warten ließe sich ablösen.
