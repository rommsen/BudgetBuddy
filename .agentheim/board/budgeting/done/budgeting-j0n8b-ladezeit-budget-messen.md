---
id: budgeting-j0n8b
title: Ladezeit des Budgets je Schritt ins Server-Log schreiben (Messung für die Entscheidung Readmodel)
status: done
type: chore
context: budgeting
created: 2026-12-14
completed:
depends_on: []
blocks: []
tags: [budget, ladezeit, readmodel, ohne-ynab, server-log]
related_adrs: [0083, 0107]
related_research: []
prior_art: [budgeting-vksa6, budgeting-mz7gg, budgeting-q2h9k, budgeting-f9m2x]
---

## Why
Roman am 14.12.2026: Das Budget brauche gefühlt immer länger zum Laden. YNAB lade beim Start lange, sei
danach aber sofort da; in BB müsse das Budget jedes Mal neu geladen werden. Er fragt, ob Readmodels Sinn
ergeben. Gemessen ist nichts, und die lokale Datenbank (8. November, noch mit YNAB) taugt nicht zum Messen.

Entscheidung Roman, 14.12.2026: Gemessen wird im Server-Log der Produktion. Der Server schreibt dauerhaft die
Zeit je Schritt für das Lesen des Budgets ins Log. Eine Kopie der Produktions-Datenbank wird nicht gezogen.

Diese Task ist Schritt 1 (Messung bauen). Schritt 2 ist der Spike, der nach ein paar Tagen Alltag die Zahlen
liest und die Abhilfe wählt (eigene Task mit `depends_on: [budgeting-j0n8b]`).

## What
Je Anfrage `getBudgetMonth`, `getTargetCheck` und `getBudgetFrame` schreibt der Server genau eine Zeile ins
Server-Log (stderr wie alle Server-Logs, `eprintfn`) mit der Gesamtzeit, der Zeit je Schritt der Kette ab dem
Anker und einigen Anzahlen. Kein Betrag, kein Name, keine Id.

### Warum diese drei Anfragen
- Beim Kaltstart der Seite laufen `getBudgetFrame` und `getTargetCheck` parallel (`PageEntered` in
  `src/Client/Components/Budget/State.fs`: `frameCmd ()` und `checkCmd` aus `rereadMonthStartCheck`), danach
  `getBudgetMonth` (`FrameLoaded` mit `MonthFollows`). Ohne YNAB-Ziel rechnet `getTargetCheck` die ganze Kette
  ab dem Anker ebenfalls (`bbTargetCheckPort` → `bbMonthOrStandWith` → `bbMonthWith` → `loadRunningChain`).
  Je Betreten werden also zwei Ketten gerechnet, gleichzeitig auf derselben SQLite-Datei.
- `syncBudgetMonth` wird nicht gemessen: ohne YNAB-Ziel antwortet `syncBudgetMonthFor` sofort mit
  `MonthUnchanged`, ohne Datenbankzugriff.
- `getBudgetMonth` ruft auch die Übersicht (`Overview/State.fs`). Der Server kann die beiden nicht
  unterscheiden; das ist für die Messung hingenommen.

### Was es im Code wirklich gibt (Stand 14.12.2026)
`getBudgetMonth` ohne YNAB-Ziel: `Api.budgetMonthFor` → `QueryHandlers.budgetMonthWithoutYnab` →
`bbMonthWith` (Kategorienliste über `monthCategoriesWith`, dann `loadRunningChain`) → Stand, Targets,
`foldForPage`, `pageMonthOf` (Pausen, erste Buchung, Ausgaben der Periode, Zuweisungen der Periode, Aktivität
des Monats, Deaktivieren). `loadRunningChain` ruft über `RunningChainPort`:
- `LoadAnchor` (`Persistence.loadLatestAnchorWith`),
- `LoadTotals` (`anchorTotalsWith`): `loadMonthEventsUntilWith` (Ereignisse aller übernommenen Monate bis zum
  Ankermonat), dann aus `LedgerInputPort` `KnownCategories`, `FirstEntryDate`, `MonthlyActivity` (alle Monate
  von der ersten Buchung bis zum Ankermonat), `UncategorizedByMonth`,
- `LoadBbMonths` (`bbMonthsWith`): `loadMonthsEventsWith` (Ereignisse der Monate der Kette), dann
  `KnownCategories`, `MonthlyActivity`, `EntriesNotInYnab`, `UncategorizedByMonth`, `BalancesAtMonthEnds`,
- danach die reine Rechnung `runningChain` (keine eigene Messung, steckt im Rest).

### Kleinster Eingriff
- Neues Modul `src/Server/Budgeting/ReadTiming.fs`, in `Server.fsproj` vor `Budgeting/QueryHandlers.fs`. Eine
  Klasse `ReadTimer(ticks: unit -> int64, ticksPerSecond: int64)` je Anfrage:
  - `Time (step: string) (work: unit -> Async<'T>) : Async<'T>` misst und addiert je Schrittname (zwei Aufrufe
    desselben Schritts summieren sich),
  - `Count (name: string) (n: int)` addiert eine Anzahl,
  - eine reine Funktion, die aus Anfrage, Monat, Weg, Ergebnis, Gesamtzeit und den gesammelten Werten die
    Zeile baut (Form unten).
  - Ein `ReadTimer.Off` (misst nichts, kostet nichts) für alle Aufrufer, die nicht messen.
  - In der Produktion `ticks = Stopwatch.GetTimestamp`, `ticksPerSecond = Stopwatch.Frequency`. Eine Uhr im
    Sinne der Doktrin Punkt 17 ist das nicht (keine Tageszeit, nur Dauer); injiziert wird sie trotzdem, damit
    der Test feste Millisekunden prüfen kann.
  - Innerhalb einer Anfrage laufen alle Schritte nacheinander (`let!`), ein nicht threadsicherer Speicher je
    Instanz genügt. Eine Instanz gehört genau einer Anfrage.
- Wrapper ohne Logik in `QueryHandlers.fs` neben den Port-Typen: `timedLedgerInput (timer) (port:
  LedgerInputPort) : LedgerInputPort` misst jedes Feld unter eigenem Namen und zählt bei `EntriesNotInYnab`
  die Buchungen. `runningChainPortWith connect ledger` wird zu `runningChainPortTimedWith ReadTimer.Off connect
  ledger`; die gemessene Variante misst `LoadAnchor`, `LoadTotals`, `LoadBbMonths`, die beiden
  Ereignis-Loader (Zeit und Zahl der Ereignisse) und zählt Monate und Kategorien aus den Argumenten von
  `LoadBbMonths`. Es bleibt eine einzige Verdrahtung der Kette, keine Kopie.
- Keine Signatur der `*With`-Funktionen in `QueryHandlers.fs` ändert sich (`bbMonthWith`,
  `budgetMonthWithoutYnab`, `anchorTotalsWith`, `bbMonthsWith`, `pageMonthOf` bleiben, wie sie sind).
  Domain.fs bleibt unberührt.
- In `Api.budgetApiWith` legt jedes der drei Record-Felder einen `ReadTimer` an, baut für `getBudgetMonth` und
  `getTargetCheck` die Kette dieser Anfrage aus `runningChainPortTimedWith timer Persistence.getConnection
  (timedLedgerInput timer liveLedgerInputPort)` (statt `bbChainSource day` aus dem modulweiten
  `liveRunningChainPort`), ruft den bisherigen Handler und schreibt danach die Zeile. Wirft der Handler, wird
  die Zeile mit `ergebnis=ausnahme` geschrieben und die Ausnahme weitergeworfen. Die Signatur von
  `budgetApiWith` bleibt.
- `getBudgetFrame` misst nur die Gesamtzeit: seine Abfragen (Fenster, Kategorienliste, Reihenfolge, Leiste)
  wachsen nicht mit der Historie. Eine feinere Messung käme erst, wenn Schritt 2 es verlangt.
- Was nicht einzeln gemessen wird, steht im Rest: Kategorienliste des Monats, Stand, Targets, `foldForPage`,
  `pageMonthOf` samt seinen Kassenbuch-Abfragen und die reine Rechnung `runningChain`. Grund: sie einzeln zu
  messen hieße, den Timer durch `budgetMonthWithoutYnab` und `pageMonthOf` zu reichen. Ist der Rest in Schritt 2
  groß, wird dort nachgemessen.

### Form der Zeile
Eine Zeile je Anfrage, Präfix `Budget-Ladezeit:`, danach Paare `schlüssel=wert` mit Leerzeichen, in fester
Reihenfolge, jede Zeit in ganzen Millisekunden. Ein Schritt, der nicht lief (etwa ohne Anker), steht mit `0`,
damit jede Zeile einer Anfrage dieselben Spalten hat. Beispiel `getBudgetMonth`:

```
Budget-Ladezeit: anfrage=getBudgetMonth monat=2026-12-01 ynab=nein ergebnis=ok gesamt_ms=812 anker_ms=2 summen_ms=410 ereignisse_bis_anker_ms=120 monate_ms=250 ereignisse_monate_ms=30 kb_kategorien_ms=5 kb_erste_buchung_ms=1 kb_aktivitaet_ms=300 kb_nicht_in_ynab_ms=80 kb_unkategorisiert_ms=40 kb_salden_ms=60 rest_ms=150 kette_monate=2 kategorien=85 ereignisse_bis_anker=3400 ereignisse_monate=120 buchungen_nicht_in_ynab=450
```

- `rest_ms = gesamt_ms - anker_ms - summen_ms - monate_ms` (nur die oberste Ebene; `ereignisse_*` und `kb_*`
  liegen innerhalb von `summen_ms` und `monate_ms`), nie negativ.
- `kb_*` sind Summen über beide Aufrufer (Summen und Monate).
- `getTargetCheck` hat dieselben Schlüssel, `monat` ist der laufende Monat.
- `getBudgetFrame`: `anfrage`, `ynab`, `ergebnis`, `gesamt_ms`.
- `ynab=ja|nein` aus dem YNAB-Ziel der Anfrage. Gemessen wird auf beiden Wegen; nur der Weg ohne YNAB ist in der
  Produktion in Gebrauch.
- `ergebnis=ok|fehler|ausnahme`. Kein Fehlertext: die Ursache steht schon in den bestehenden Zeilen von
  `logBestEffortFailure` und `logReadFailure`.
- `monat` nur nach `Validation.validateMonthKey`; ist der Schlüssel ungültig, `monat=ungültig`. Nie der rohe
  Text vom Client in die Zeile.
- Nie in die Zeile: Beträge, Kategorie-, Gruppen- oder Kontonamen, Ids (Guids), Payees, Memos, Tokens,
  Fehlertexte.

### Wie die Zahlen gelesen werden
Der Container heißt `budgetbuddy-app` (`compose.yaml`), der Host `docker-host` (`scripts/backup-db.sh`,
`scripts/deploy-build.sh`). stderr landet im Container-Log:

```
ssh docker-host "docker logs budgetbuddy-app 2>&1 | grep 'Budget-Ladezeit:'"
```

`compose.yaml` setzt keinen Log-Treiber; jeder Deploy erzeugt den Container neu, das Log davor ist dann weg. Vor
einem Deploy während der Messtage muss der Auszug gesichert werden (siehe Schritt 2).

## Acceptance criteria
- [ ] `getBudgetMonth`, `getTargetCheck` und `getBudgetFrame` aus `Api.budgetApiWith` schreiben je Anfrage genau
      eine Zeile mit Präfix `Budget-Ladezeit:` ins Server-Log, auch bei `ergebnis=fehler`; wirft der Handler,
      steht `ergebnis=ausnahme` und die Ausnahme geht weiter.
- [ ] Schlüssel und Reihenfolge wie unter „Form der Zeile“; ein nicht gelaufener Schritt steht mit `0`.
- [ ] Für `getBudgetMonth` und `getTargetCheck` sind die Kettenschritte je Anfrage gemessen: die Kette dieser
      Anfrage wird mit `runningChainPortTimedWith` und `timedLedgerInput` gebaut, nicht über
      `liveRunningChainPort`.
- [ ] `runningChainPortWith` ist `runningChainPortTimedWith ReadTimer.Off`; es gibt eine Verdrahtung der Kette.
- [ ] Keine Signatur in `QueryHandlers.fs` außer den neuen Wrappern ändert sich, `Domain.fs` ist unverändert,
      `budgetApiWith` behält seine Signatur.
- [ ] Test rein (`ReadTimer` mit Fake-Ticks, die je Aufruf um einen festen Wert steigen): zwei Aufrufe desselben
      Schritts summieren sich, ein nicht gelaufener Schritt steht mit `0`, `rest_ms` ist Gesamt minus oberste
      Ebene, die Zeile ist ein fester erwarteter Text. Gegenprobe: Summe durch Überschreiben ersetzt, dann rot.
- [ ] Handler-Test auf eigener In-Memory-DB nach dem Muster von `bbDb`, `ledgerOf`, `sourceOf` in
      `src/Tests/BudgetWithoutYnabTests.fs`: Anker, zwei Monate Kette, Ereignisse und Buchungen mit
      auffälligem Betrag (etwa 4711,23 €) und erfundenem Kategorienamen; `Api.budgetMonthFor` ohne Ziel mit der
      gemessenen Kette und Fake-Ticks. Geprüft: `kette_monate`, `ereignisse_monate`, `buchungen_nicht_in_ynab`
      und `kategorien` haben die Werte aus dem Aufbau; die Zeile enthält weder den Betrag (in keiner
      Schreibweise: `4711`, `4711,23`, `4711.23`, Milliunits) noch den Namen noch eine Guid, und jedes Paar passt
      auf `^[a-z_]+=([0-9]+|[0-9]{4}-[0-9]{2}-[0-9]{2}|ok|fehler|ausnahme|ja|nein|ungültig|get[A-Za-z]+)$`.
- [ ] Test über `Api.budgetApiWith` (Gruppe `TestGroups.InMemoryDb`, Server-Log über `Console.SetError` wie in
      `src/Tests/BudgetLeadTests.fs`, ohne YNAB-Ziel über `setting`): je eines der drei Felder genau eine Zeile
      mit seiner `anfrage`; `getBudgetMonth` mit ungültigem Monat schreibt `monat=ungültig ergebnis=fehler`.
      Nur Präsenz und Form, keine Anzahlen (die geteilte DB hat fremde Anker und Buchungen). Gegenprobe je Feld:
      Zeile im Feld auskommentiert, dann rot. Das ist der Beleg für die Live-Anschlüsse nach Doktrin Punkt 3
      (`getBudgetMonth`, `getTargetCheck`, `getBudgetFrame` in `budgetApiWith`).
- [ ] Kein Test für Konstanten oder den Präfix allein. Kein Client-Code, kein Browser-Test.
- [ ] README_DELTA für `.agentheim/knowledge/contexts/budgeting/README.md`: ein Bullet **Ladezeit im
      Server-Log** in „Ubiquitous language“ (welche Anfragen, welche Schlüssel, nie Beträge oder Namen, Lesen per
      `docker logs`), geprüft mit `npm run check:readme-delta`.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Client-Messung: nicht in dieser Task. Eine Zeit im Browser zu messen ist billig, sie zu sehen nicht: am
  Handy gibt es keine Konsole, und sie zum Server zu schicken bräuchte einen neuen Remoting-Endpoint (Pipeline-
  Test, Negativtabelle, Fixtures). Die Zeit im Browser misst Schritt 2 einmal von Hand (DevTools am PC, Netzwerk:
  Start bis Antwort `getBudgetMonth`) und vergleicht mit `gesamt_ms`.
- Nach dem Merge braucht die Messung einen Deploy. Den löst nur Roman aus.
- Beobachtungen beim Lesen des Codes, für Schritt 2, hier nicht bauen:
  1. Kaltstart: Rahmen und Monat nacheinander (`MonthFollows`), parallel dazu `getTargetCheck` mit einer
     zweiten vollen Kette.
  2. Doppelte Abfragen je `getBudgetMonth`: `KnownCategories` (`loadCategoryNames`) in Summen und Monaten,
     `FirstEntryDate` in Summen und in `firstEntryForPage`, `MonthlyActivity` in Summen, Monaten, Aktivität des
     Monats und Ausgaben der Periode; die Ereignisse des gezeigten Monats in `LoadBbMonths` und nochmals in
     `foldForPage`; die Kategorienliste im Rahmen und im Monat.
  3. Wachstum mit der Zeit ohne YNAB: `EntriesNotInYnab` lädt alle Buchungen mit `linked_to_ynab = 0`, seit
     14.12.2026 also jede neue; `bbMonthsWith` geht danach für jede Kategorie über diese ganze Liste
     (Kategorien × Buchungen im Speicher). Ohne YNAB vergleicht dieser Anteil gegen nichts mehr.
     `BalancesAtMonthEnds` lädt alle Beträge bis zum letzten Monat. `anchorTotalsWith` liest die Aktivität aller
     Monate von der ersten Buchung bis zum Ankermonat und alle Ereignisse bis dahin, bei jedem Lesen neu.
     `getMonthlyActivityByCategory` faltet je Kategorie über alle geladenen Buchungen.
  4. Die Zahl der Monate der Kette wächst nur um einen je Monat; die Buchungen wachsen schneller.

## Verifier note (iteration 1)
REASONS:
- Der neue API-Test in `src/Tests/BudgetReadTimingTests.fs` (`apiTests`, „Monat, Targets prüfen und Rahmen schreiben je Anfrage genau eine Zeile …“) leitet das prozessweite stderr per `Console.SetError` um und verlangt genau eine Zeile `Budget-Ladezeit:`. Drei bestehende Listen rufen außerhalb von `TestGroups.InMemoryDb` parallel `budgetApiWith` auf und schreiben seit diesem Diff ebenfalls solche Zeilen: `TargetCheckQueryTests.endpointTests` (Zeile 470, `api.getTargetCheck ()`), `TargetsApplyTests.nextMonthRetryTests` (Zeile 692, `api.getBudgetFrame ()`), `TargetsApplyTests.wiringTests` (Zeile 746, `api.getBudgetFrame ()`, `api.getBudgetMonth "2019-03-01"`). Laufen sie während der Umleitung, landet ihre Zeile im Puffer und „genau eine Zeile“ wird rot: ein Rennen, das dieser Diff einführt. Doktrin Punkt 16 verlangt die Gruppe für Listen, die die geteilte DB nutzen oder prozessweiten Zustand umleiten.
SUGGESTED_FIX: Die drei Listen in `testSequencedGroup TestGroups.InMemoryDb` legen, je mit Kommentar, was sie teilen (sie nutzen die geteilte DB ohnehin). Alternativ den Zähltest so bauen, dass fremde Zeilen ihn nicht treffen können. Danach `./verify.sh` erneut.
ITERATION_HINT: likely-fixable

## Outcome

Je Anfrage `getBudgetMonth`, `getTargetCheck` und `getBudgetFrame` schreibt der Server jetzt genau eine Zeile `Budget-Ladezeit: …` ins Server-Log (stderr, `eprintfn`). Die Form entspricht „Form der Zeile“. Nach dem Merge braucht die Messung einen Deploy, den nur Roman auslöst.

**Code**
- `src/Server/Budgeting/ReadTiming.fs` (neu, in `Server.fsproj` vor `Budgeting/QueryHandlers.fs`): `ReadTimer(ticks, ticksPerSecond)` mit `Time` (summiert je Schrittname, zählt die Dauer auch, wenn die Arbeit wirft), `Count`, `Start`/`MillisSince`, `ReadTimer.Off` (misst und speichert nichts, geteilt). Reine Funktion `lineOf` baut die Zeile (feste Reihenfolge, nicht gelaufener Schritt `0`, `rest_ms = gesamt − anker − summen − monate`, nie negativ). `timedRead write timer request shape ynab work` misst die ganze Anfrage und schreibt danach genau eine Zeile: `ok` bei `Ok`, `fehler` bei `Error`, `ausnahme` bei einer Ausnahme (per `try … finally`, die Ausnahme geht unverändert weiter).
- `src/Server/Budgeting/QueryHandlers.fs`: `timedLedgerInput timer port` (jedes Feld unter `kb_*`, zählt bei `EntriesNotInYnab` die Buchungen) und `runningChainPortTimedWith timer connect ledger` (misst `anker`, `summen`, `monate`, die beiden Ereignis-Loader mit Zeit und Zahl der Ereignisse, zählt `kette_monate` und `kategorien` aus den Argumenten von `LoadBbMonths`). `runningChainPortWith connect ledger` ist jetzt `runningChainPortTimedWith ReadTimer.Off connect ledger`; die Kette hat eine Verdrahtung. Keine bestehende Signatur geändert, `Domain.fs` unberührt.
- `src/Server/Api.fs`: `timedBbChainSource timer today` (Kette auf `Persistence.getConnection` mit `timedLedgerInput timer liveLedgerInputPort`). In `budgetApiWith` legen `getBudgetMonth`, `getTargetCheck` und `getBudgetFrame` je Anfrage einen `ReadTimer` an (`Stopwatch.GetTimestamp`, `Stopwatch.Frequency`) und laufen durch `ReadTiming.timedRead (eprintfn "%s")`. `getBudgetMonth` und `getTargetCheck` bauen ihre Kette über `timedBbChainSource timer day`. `monat` kommt nur aus `Validation.validateMonthKey`, sonst `ungültig`; bei `getTargetCheck` ist es der laufende Monat. Die Signatur von `budgetApiWith` bleibt. `syncBudgetMonth` liest weiter über `runningChain day` (ungemessen). Kommentare zu `liveRunningChainPort` und `runningChain` nennen jetzt nur noch das Nachziehen.

**Tests** (5 neu)
- `src/Tests/BudgetReadTimingTests.fs` (rein, Fake-Ticks +5 je Aufruf): feste erwartete Zeile mit zwei Aufrufen von `monate` (summiert 10), `anker` 5, alle anderen Schritte 0, `rest_ms=20`, `kette_monate=3` aus zwei `Count`. „Der Rest ist nie negativ“. `fehler`, `ausnahme` (Ausnahme geht weiter) und Rahmen nur mit Gesamtzeit.
- Dieselbe Datei, Gruppe `TestGroups.InMemoryDb`: über `Api.budgetApiWith` ohne YNAB-Ziel (`setting` ohne Token) schreibt jedes der drei Felder genau eine Zeile mit seiner `anfrage`. Jedes Paar passt auf das Muster der Task, und `getBudgetMonth "2031-13-77 Miete"` ergibt `monat=ungültig ergebnis=fehler`.
- `src/Tests/BudgetWithoutYnabTests.fs` (`sharedTests`): `Api.budgetMonthFor` ohne Ziel mit gemessener Kette auf eigener DB (`bbDb`, `ledgerOf`), Anker Oktober, drei Entscheidungen in November und Dezember (eine mit 4711,23 €), zwei Buchungen nicht in YNAB mit Name „Zauberwald-Kasse“ als Payee, Memo und Kategoriename. Geprüft: `kette_monate=14` (die Kette lädt vom Monat nach dem Anker bis zwölf Monate nach dem laufenden, `runningChainMonths`, nicht 2 wie die Beispielzeile vermuten lässt), `ereignisse_monate=3`, `buchungen_nicht_in_ynab=2`, `kategorien` = Inflow, Anker-Kategorie und die Kategorienliste der Anwendungs-DB, distinct. Letzteres liest der Test aus `CategoryList.loadWith`, weil `budgetMonthFor` die Kategorienliste aus der geteilten DB liest. In der Zeile steht weder `4711`, `4711,23`, `4711.23`, `4711230` noch der Name noch eine Guid, und jedes Paar passt auf das Muster.
- `src/Tests/StructureGuardTests.fs`: Muster für `getBudgetMonth` auf die gemessene Kette umgestellt, neu: Definition von `timedBbChainSource` (DB und Kassenbuch der Anwendung, Timer der Anfrage) und `bbTargetCheckPort (timedBbChainSource timer day)`. Neue Gegenbeweise: Lesen ohne Messung der Kette, gemessene Kette mit `ReadTimer.Off`, auf fremder DB, mit fremdem Kassenbuch, Kassenbuch ohne Messung, Targets prüfen ohne Messung. Bestehende Gegenbeweise „Lesen ohne Kette“ und „Lesen mit zweitem Uhr-Aufruf für den Tag“ an den neuen Text angepasst.

**Gegenproben (einmal lokal ausgeführt, danach zurückgedreht):**
1. `ReadTimer.add` überschreibt statt zu summieren: der reine Zeilen-Test wird rot.
2. `timer.Count "buchungen_nicht_in_ynab"` entfernt: der Handler-Test wird rot (erwartet 2, kam 0).
3. `ereignisse_monate` ungemessen (Loader direkt): der Handler-Test wird rot (erwartet 3, kam 0).
4. Je Feld `getBudgetFrame`, `getBudgetMonth`, `getTargetCheck` den Handler direkt statt über `timedRead` aufgerufen: der API-Test wird jeweils rot („genau eine Zeile: []“).

**Fix nach Verifier-FAIL (Iteration 1):** Der API-Test zählt Zeilen im prozessweit umgeleiteten stderr. Drei bestehende Listen riefen `budgetApiWith` (`getTargetCheck`, `getBudgetFrame`, `getBudgetMonth`) parallel außerhalb von `TestGroups.InMemoryDb` und schrieben seit diesem Diff ebenfalls `Budget-Ladezeit:`-Zeilen, das war ein Rennen. Sie stehen jetzt in `testSequencedGroup TestGroups.InMemoryDb`, je mit Kommentar, was sie teilen (geteilte DB und Server-Log): `TargetCheckQueryTests.endpointTests`, `TargetsApplyTests.nextMonthRetryTests`, `TargetsApplyTests.wiringTests`. Alle übrigen Aufrufer der drei Felder in `src/Tests` (`BudgetBalanceChainTests.apiTests`, `RemotingEndpointNegativeTests.negativeTests`, `WithoutYnabSwitchTests.databaseTests`, `TargetChangeTests.takeoverFlowTests`, `YnabMonthSnapshotTests.apiTests`) waren schon in der Gruppe, geprüft per Suche.

**Gate:** `./verify.sh` endet mit `VERIFY: PASS` (dotnet 7316 grün, node 394 grün, Browser-Tests außer [fable] übersprungen, weil der Diff keine Client-Pfade hat), in Iteration 2 erneut gelaufen. README-Delta: `npm run check:readme-delta -- --bc budgeting` endet mit Exit 0, „ganz nachlesen“: keine Einträge.

**Selbst entschieden (Task offen):**
- `getTargetCheck` mit YNAB-Ziel misst ebenfalls (Zeile mit `ynab=ja`, Kettenschritte dann `0`), wie „Gemessen wird auf beiden Wegen“.
- Die Beispielzeile der Task zeigt `kette_monate=2`. Tatsächlich lädt `LoadBbMonths` bis zwölf Monate nach dem laufenden Monat (`MaxMonthsAfterCurrent`), in der Produktion also heute etwa 13 bis 14 Monate. Das ist für Schritt 2 wichtig: `monate_ms` wächst mit diesem Fenster, nicht nur mit den Monaten seit dem Anker.
