---
id: ynab-sync-t62zr
title: "Entscheidung „ohne YNAB“: eine Einstellung mit Zeitpunkt, YnabTarget entscheidet daran, jede YNAB-Stelle hört darauf; Spiegel, Übernahme und Referenz stehen dann still (Etappe 4 Punkt 7, Teil 1)"
status: backlog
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
