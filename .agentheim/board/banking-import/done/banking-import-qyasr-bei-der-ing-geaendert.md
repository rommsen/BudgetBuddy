---
id: banking-import-qyasr
title: "Netz „Bei der ING geändert?“: eine neue ING-Buchung mit Tag und Betrag einer verschwundenen wartet als unsicheres Duplikat, jeder Abruf zählt verschwundene Schlüssel"
status: done
type: feature
context: banking-import
created: 2026-11-22
completed:
depends_on: [banking-import-pf5n2]
blocks: []
tags: [fints, ing, money, duplicates, server]
related_adrs: [0102, 0093]
related_research: []
prior_art: [banking-import-d0fey]
---

## Why
Teil von banking-import-r28hx (ING per FinTS). ADR 0102 Punkt 4: Ändert die ING Text, Gegenseite oder Valuta einer schon
gebuchten Buchung, entsteht ein neuer Schlüssel und BB hielte sie für neu. Das YNAB-Netz fängt die erste Fassung meist;
dieses Netz prüft zusätzlich gegen das Kassenbuch, rein und ohne YNAB. Die Zahl der verschwundenen Schlüssel zeigt, ob die
ING Texte ändert. Weil YNABs ING-Verbindung ohne Probezeit wegfällt, ist dieses Netz das einzige Signal dafür.

## What
- Reine Funktion (in `src/Server/Ing/IngImport.fs` oder eigener reiner Datei):
  `changedAtIng (checkDays: DateRange) (booked: IngBookedEntry list) (fetchedKeys: Set<string>) (fresh: SyncTransaction list)
  : { Holds: Map<TransactionId, EntryHeldAsPossibleDuplicatePayload>; VanishedKeys: int }`.
- Lesesicht `IngBookedEntry = { EntryId; ImportId; BookingDate; Amount; Payee; YnabTransactionId: string option }`: die
  ING-Buchungen eines Kassenbuch-Kontos im Fenster, Buchungstag und Betrag aus `EntryImportedFromIng` (nicht aus dem heutigen
  Stand, Roman oder YNAB können sie geändert haben). Eine Abfrage je Konto, kein N+1.
- Prüfbereich: Tage ab `max(Stichtag, ältester Tag des Fensters + 1)` bis heute.
- Verschwunden ist ein Schlüssel einer Buchung im Prüfbereich, der im Abruf fehlt; gezählt werden alle, auch gelöschte,
  verworfene und wartende.
- Treffer: jede verschwundene Buchung außer einer in YNAB zusammengelegten. Je verschwundene höchstens eine neue Buchung mit
  gleichem Buchungstag und Betrag, gepaart in fester Reihenfolge (Buchungstag, dann Schlüssel).
- Vorrang vor dem YNAB-Treffer: `MatchEntryId = Some`, `MatchYnabTransactionId` = YNAB-Id der alten oder leer.
- Grund: „Bei der ING geändert? Die ING liefert die Buchung vom <dd.MM.yyyy> über <Betrag> (<Payee>) nicht mehr, diese hier
  hat denselben Tag und Betrag.“
- `FetchCounts.VanishedKeys` (Shared) und Spalte `vanished_key_count` in `sync_sessions` bzw. `sync_session_banks`, dazu eine
  Log-Zeile mit der Zahl. Nicht im Ergebnissatz (die Wartenden zählt schon `Held`).

## Acceptance criteria
- [ ] 1. GIVEN eine gebuchte ING-Buchung am 10.11. über -12,30 € mit Schlüssel A WHEN der Abruf A nicht mehr, aber B mit
      gleichem Tag und Betrag und anderem Text liefert THEN wartet B als unsicheres Duplikat mit der alten als Treffer und dem
      Grund-Satz, `VanishedKeys = 1`.
- [ ] 2. GIVEN die verschwundene Buchung liegt am ältesten Tag des Fensters THEN kein Treffer und keine Zählung (Teilabschnitt
      bei 3010). GIVEN sie liegt vor dem Stichtag THEN ebenso.
- [ ] 3. GIVEN zwei verschwundene und eine neue Buchung mit gleichem Tag und Betrag THEN wartet die neue genau einmal, gepaart
      nach der festen Reihenfolge; `VanishedKeys = 2`.
- [ ] 4. GIVEN eine verschwundene, in YNAB zusammengelegte Buchung THEN kein Treffer, aber gezählt. GIVEN eine verschwundene
      gelöschte oder verworfene Buchung THEN gezählt, Treffer erlaubt.
- [ ] 5. GIVEN Roman hat Betrag oder Datum der alten Buchung in BB geändert THEN zählt für den Vergleich der Stand aus
      `EntryImportedFromIng` (Test mit geändertem Betrag).
- [ ] 6. GIVEN kein Schlüssel verschwunden THEN keine Änderung am Plan gegenüber banking-import-pf5n2 (intakt-Szenario).
- [ ] 7. Die Lesesicht liest ein Konto mit einer Abfrage (Test zählt die Aufrufe des Ports oder prüft die Abfrage mit `IN`).
- [ ] 8. Fable.Remoting: `FetchCounts.VanishedKeys` ist ein neues Pflichtfeld; alle Fixtures mit `FetchCounts` ziehen im
      selben Schritt mit, `npm run test:scripts` grün. Die Spalte wird auf einer bestehenden Datenbank ergänzt, alte Zeilen
      lesen sich mit 0.
- [ ] 9. README `banking-import`: **Invariante geändert bei der ING**, `FetchCounts` in **Sync-Sitzung**; geprüft mit
      `npm run check:readme-delta`.
- [ ] 10. `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
- Hängt am ING-Abruf, blockiert ihn aber nicht; soll in derselben Auslieferung kommen.
- Wo `vanished_key_count` steht, hängt an banking-import-t7adz (eine Zeile je Lauf oder je Bank). Landet t7adz zuerst, in
  `sync_session_banks`, sonst in `sync_sessions`.
- Zeigt sich oft ein verschwundener Schlüssel, wird die Feldliste in einer neuen Version verengt (eigenes ADR, ADR 0102 Punkt 4).

## Verifier note (Iteration 1, FAIL)
Code korrekt und getestet, `./verify.sh` PASS. Nur der RESULT-Block ist unvollständig (CLAUDE.md README-Deltas):
- ledger-README: Zeile 344 *EntryHeldAsPossibleDuplicate* nennt `MatchEntryId` nur „über die `ynab`-Verknüpfung aufgelöst“; im Netz ist es die verschwundene ING-Buchung direkt, `MatchYnabTransactionId` kann leer sein. Zeile 290 **Schon im Kassenbuch** ebenso. Zeile 285 **Unsicheres Duplikat** nennt nur die YNAB-Auslöser, „Bei der ING geändert?“ fehlt. Als Delta-Datei für ledger (Zusatz des Conductors) plus Handänderungen im OUTCOME, geprüft mit `--bc ledger`.
- banking-import-README: **Abruf mit Buchen** (Zeile 34) ohne den Schritt `checkLedger` nach `Resolve` mit Vorrang vor der YNAB-Wartemarke und ohne `noLedgerCheck` für Comdirect. **DuplicateStatus** (Zeile 21) ohne Verweis auf **Invariante geändert bei der ING**. Kleiner: **ING-Abruf** (Zeile 52) ohne Prüfung und Port `IngImportPorts.BookedOf`.

## Outcome

Das Netz „Bei der ING geändert?“ (ADR 0102 Punkt 4) läuft im ING-Abruf in „Abrufen“ und im automatischen Abruf. `./verify.sh`: VERIFY: PASS (dotnet 5973 grün, node 384 grün). Die Dev-Server liefen nicht und mussten nicht gestoppt werden.

**Code**
- `src/Shared/Domain.fs`: neues Pflichtfeld `FetchCounts.VanishedKeys`, dazu in `emptyFetchCounts` und `addFetchCounts`. Damit summiert `totalCounts` es mit.
- `src/Server/BankImport.fs`: `LedgerCheck = { Holds; VanishedKeys }`, `CheckLedger` (Kassenbuch-Konto des Ziels und `ImportPlan.ToBook`) und `noLedgerCheck`. `bookFetched` bekommt `checkLedger` als neuen Parameter und ruft ihn nach `Resolve`. Seine Wartemarken überschreiben die aus `holdOf` (Vorrang vor YNAB), seine Zahl steht in `VanishedKeys`. Comdirect (`fetchAndBook`) übergibt `noLedgerCheck` und hat deshalb immer 0.
- `src/Server/Ing/IngImport.fs`: `DateRange`, `checkDaysOf` (ab `max(Stichtag, ältester Fenstertag + 1)` bis heute), rein `changedAtIng` und `changedAtIngReason`. Den Betrag schreibt die Datei selbst deutsch („-12,30 €“), ohne Kulturdaten, weil der Container kein ICU hat. Neuer Port `IngImportPorts.BookedOf`. In `bookAccount` liest der Lauf je Konto genau einmal das Kassenbuch und schreibt die Log-Zeile „ING-Abruf <Konto>: <n> verschwundene Schlüssel, <m> wartet als „Bei der ING geändert?““. Sie enthält nur Zahlen.
- `src/Server/Ledger/Persistence.fs`: Lesesicht `IngBookedEntry` (`EntryId`, `ImportId`, `BookingDate`, `Amount`, `Payee`, `YnabTransactionId`, dazu `MergedInYnab`, das Kriterium 4 braucht) und `loadIngBookedEntries accountId fromDay toDay`. Das ist eine SQL-Abfrage: `ledger_entries` des Kontos mit `events` vom Typ `EntryImportedFromIng` verbunden, der Stream-Präfix kommt aus `EventStore.streamIdOf`. Die YNAB-Id ist die nicht abgelöste `ynab`-Verknüpfung. Tag und Betrag stammen aus dem Payload. Das Fenster fällt in F#, weil ADR 0013 Punkt 8 SQLite-JSON-Funktionen verbietet.
- `src/Server/Persistence.fs`: Spalte `vanished_key_count` in `sync_session_banks`. Sie steht im CREATE und wird auf bestehenden Datenbanken per ALTER ergänzt, alte Zeilen bekommen 0. Gelesen und geschrieben wird sie je Bank. `sync_sessions` bekommt keine Spalte. `Counts.VanishedKeys` einer gelesenen Sitzung ist die Summe ihrer Zeilen je Bank, eine Sitzung von vor ADR 0103 liest sich mit 0.
- `src/Server/Api.fs`: `liveIngImportPorts` mit `BookedOf = fun account days -> Ledger.Persistence.loadIngBookedEntries account days.From days.To`.

**Stellen mit Live-Port (Test-Doktrin Punkt 3)**
- `BookedOf` in `liveIngImportPorts`: Der Strukturwächter `ingFetchRunWiringGuardTests` in `src/Tests/StructureGuardTests.fs` hat das Muster erweitert. Zwei neue Ersetzungen dienen als Gegenbeweis: `BookedOf = fun _ _ -> async.Return []` und ein Bereich nur am heutigen Tag. Die Probe hat 6 Muster, die Prüfung „nur im Kommentar“ bleibt bei 4.
- `loadIngBookedEntries` selbst ist per Verhalten belegt, gegen die In-Memory-DB (Lesesicht-Test und die Abruf-Tests über `Probe.BookedOf`).

**Tests** (14 neu)
- `src/Tests/IngImportTests.fs`, Liste „Bei der ING geändert? (rein)“, 8 Fälle:
  - Kriterium 1: A fehlt, B mit gleichem Tag und Betrag. Geprüft werden Treffer, YNAB-Id, der genaue Grund-Satz, der Schnappschuss und `VanishedKeys = 1`.
  - Ohne YNAB-Id ist der Treffer leer, ohne Payee steht „ohne Payee“.
  - Anderer Tag oder Betrag ist kein Treffer, der Schlüssel wird trotzdem gezählt.
  - Kriterium 2: ältester Fenstertag, der Tag danach, der Tag vor dem Stichtag und der Stichtag selbst.
  - Kriterium 3: zwei verschwundene und eine neue Buchung, dazu zwei und zwei in fester Reihenfolge.
  - Kriterium 4: zusammengelegt heißt gezählt, ohne Treffer.
  - Kriterium 6 (intakt): Fehlt kein Schlüssel, wartet auch eine neue Buchung mit gleichem Tag und Betrag nicht.
- `src/Tests/IngImportTests.fs`, Liste „Bei der ING geändert? im ING-Abruf“, 5 Fälle mit dem echten `runIngFetchWith`, dem gefälschten FinTS-Dienst und dem In-Memory-Kassenbuch:
  - Kriterium 1 Ende zu Ende: zwei Läufe. Ereignisse `EntryImportedFromIng` und `EntryHeldAsPossibleDuplicate`, Treffer A. Das gilt auch, wenn YNAB eine ähnliche, unverknüpfte Buchung hat (Vorrang). Im Log stehen nur Zahlen.
  - Kriterium 5: Der Betrag von A wird in BB per `EntryAmountChangedInBb` geändert, B wartet trotzdem. Der Schnappschuss trägt den importierten Betrag.
  - Kriterium 4: Eine verworfene A (über `discardDuplicateEntry`) wird gezählt und ist Treffer. Eine zusammengelegte C (`EntryMergedIntoOtherObservedInYnab`) wird gezählt, D wird ohne Warten gebucht.
  - Kriterium 7: Zwei Konten mit je 5 Buchungen ergeben je Lauf genau 2 Aufrufe von `BookedOf`.
  - Lesesicht: nur Buchungen des Kontos und im Bereich, Stand aus dem Import, die YNAB-Id aus der Verknüpfung. Ein anderes Konto liefert nichts.
- `src/Tests/FetchRunTests.fs`: neuer Fall „Auf einer bestehenden sync_session_banks entsteht vanished_key_count, alte Zeilen lesen sich mit 0“. Er läuft auf einer isolierten DB mit der Tabelle im Stand von t7adz und ruft `initializeDatabaseOn` zweimal (Kriterium 8). Die Rundreise aller Ergebnisarten trägt jetzt `VanishedKeys = 2`.
- Kriterium 6 deckt zusätzlich der bestehende Fall „Derselbe Abruf zweimal bucht keine Buchung doppelt“. Er erwartet `emptyFetchCounts`, jetzt einschließlich `VanishedKeys = 0`.
- Angepasst wurden: `BankImportTests` (`bookFetched … noLedgerCheck`), `PersistenceTypeConversionTests` (Literal), die Ports in `IngImportTests.Probe`, `FetchRunTests` und der Live-Sonde (`BookedOf`).
- Mutationsgegenprobe. Jeder Mutant wurde lokal angewendet und danach zurückgedreht:
  - M1: Wartemarken des Netzes verworfen, 3 Fälle rot.
  - M4: YNAB-Wartemarke vor dem Netz, 1 rot.
  - M2: Prüfbereich ab dem ältesten Fenstertag, 1 rot.
  - M3: zusammengelegte als Treffer, 2 rot.
  - M5: `VanishedKeys` nicht übernommen, 2 rot.

  Die Aussage gilt nur für diese fünf Mutanten.

**Fable.Remoting-Fixtures (Kriterium 8)**: `scripts/layout-states.mjs`. Sowohl `counts` in `syncSession` als auch `FETCH_RESULT` haben jetzt `VanishedKeys: 0`. Andere Fixtures mit `FetchCounts` gibt es nicht. Gesucht wurde nach `FutureDated` in `scripts/`, die Treffer zu `NewEntries` sind `MirrorRunSummary`. Der Client kompiliert unverändert und zeigt die Zahl nicht an.

**Entscheidungen beim Bau** (innerhalb ADR 0102 Punkt 4, kein eigenes ADR)
- Der Haken liegt als Parameter `checkLedger` an `bookFetched`. Das Kassenbuch-Konto ist erst nach `Resolve` bekannt, deshalb geht es nicht als Feld im konstanten `ingScheme`.
- `fetchedKeys` sind die Schlüssel nach dem Stichtag. Gleichwertig, weil der Prüfbereich nie vor dem Stichtag beginnt.
- Neue Kandidaten sind `ImportPlan.ToBook`: neue Buchungen ohne sichere YNAB-Duplikate. Eine Buchung, die YNAB schon sicher kennt, wartet nicht.
- Der Schnappschuss des Treffers trägt keine Kategorie (`CategoryName = None`), weil die Lesesicht nur den Importstand liest.
- Bei mehreren nicht abgelösten `ynab`-Verknüpfungen (nur nach Ersatz denkbar) nimmt die Lesesicht den kleinsten Wert.

**README (Kriterium 9)**: `README_DELTA` unten. Ersetzt wird **Sync-Sitzung** (`VanishedKeys`, `vanished_key_count`, Summe beim Lesen), neu ist **Invariante geändert bei der ING** unter `## Aggregates`. Seit Iteration 2 ersetzt das Delta zusätzlich **Abruf mit Buchen**, **DuplicateStatus** und **ING-Abruf**, Einzelheiten im Abschnitt zu Iteration 2. `npm run check:readme-delta -- --bc banking-import`: Exit 0, „Ganz nachlesen: keine Einträge“. Prüffrage je Satz: Wer ruft das heute in der Produktion auf? „Abrufen“ (`startSyncWith liveImportPorts`) und `AutoFetchWorker` (`runAutoFetch`) gehen über `ingFetchPortWith`, `runIngFetchWith` und `bookAccount` zu `bookFetched` mit `checkLedger` und `liveIngImportPorts.BookedOf`. Comdirect geht über `fetchAndBook` mit `noLedgerCheck`. Die Anzeige im Client fehlt bewusst, das sagt der Satz. Zur ledger-README siehe Iteration 2.

**Kann-Sammlung banking-import** (kein eigenes Ticket)
- `loadIngBookedEntries` liest alle ING-Importe eines Kontos und filtert das Fenster in F#. Grund ist ADR 0013 Punkt 8 (kein `json_extract`). Beim Extra-Konto wächst die Menge mit den Jahren. Eine Spalte mit dem Importtag in einem Read-Model wäre der Weg, falls es je langsam wird.

**Iteration 2 (Verifier-FAIL in Iteration 1: README-Deltas unvollständig)**
- Code unverändert. `git -C /Users/romansachse/src/BudgetBuddy/.worktrees/banking-import-qyasr diff --quiet 885e3c84 HEAD` endet mit Exit 0, `git status --short` ist leer. Damit gilt das `VERIFY: PASS` aus Iteration 1 weiter (CLAUDE.md, Ausnahme für eine Wiederholung). Ein neues `./verify.sh` lief nicht.
- banking-import `README_DELTA`, neu ersetzt:
  - **Abruf mit Buchen**: Nach `Resolve` folgt die Prüfung `checkLedger` (`CheckLedger`). Ihre Wartemarken gehen der aus der YNAB-Erkennung vor, ihre Zahl steht in `VanishedKeys`. Comdirect übergibt `noLedgerCheck`.
  - **DuplicateStatus**: Eine ING-Buchung mit `NotDuplicate` kann über **Invariante geändert bei der ING** warten, diese Wartemarke geht der aus `PossibleDuplicate` vor.
  - **ING-Abruf**: `bookFetched` läuft mit der Prüfung, je Konto eine Abfrage über `IngImportPorts.BookedOf`, im Server `Ledger.Persistence.loadIngBookedEntries`.
  - `npm run check:readme-delta -- --bc banking-import --delta <Datei>`: Exit 0, „Ganz nachlesen: keine Einträge“.
- ledger (anderer BC):
  - Das Delta liegt in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-qyasr.delta-ledger.json` und ersetzt unter `## Ubiquitous language` zwei Bullets.
  - **Unsicheres Duplikat („doppelt?“)**: „Comdirect-Buchung“ wird „Comdirect- oder ING-Buchung“ (die ING bucht seit banking-import-t7adz in der Produktion). Dazu kommt der dritte Auslöser „Bei der ING geändert? …“ mit Vorrang vor YNAB.
  - **Schon im Kassenbuch**: `MatchEntryId` kommt bei einem YNAB-Treffer über die `ynab`-Verknüpfung, bei „Bei der ING geändert?“ ist es direkt die verschwundene ING-Buchung, `MatchYnabTransactionId` ist dann ihre YNAB-Id oder leer.
- **Vor dem Delta von Hand** auf der ledger-README von main, ein Treffer, *EntryHeldAsPossibleDuplicate* unter `## Key events` (Zeile 344). Als JSON auch in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-qyasr.delta-ledger-hand.json`:
  - alt: „`MatchEntryId` (Option, über die `ynab`-Verknüpfung aufgelöst)“
  - neu: „`MatchEntryId` (Option, bei einem Treffer in YNAB über die `ynab`-Verknüpfung aufgelöst, bei „Bei der ING geändert?“ direkt die ING-Buchung, deren Schlüssel im Abruf fehlt; `MatchYnabTransactionId` ist dann ihre YNAB-Id oder leer)“
  - Unter `## Ereignisse` steht keine Stelle mit `EntryHeldAsPossibleDuplicate` oder `MatchEntryId`.
- Geprüft auf einer Kopie der ledger-README im Scratchpad, mit der Handänderung angewendet: `node scripts/readme-delta-check.mjs --bc ledger --delta <Datei>` endet mit Exit 0.
- Liste „ganz nachlesen“ (ledger):
  - `## Key events` EntryHeldAsPossibleDuplicate (Zeile 344): nachgezogen (Handänderung).
  - `## Key events` EntryConfirmedAsNewInBb / EntryDiscardedAsDuplicateInBb (Zeile 345): passt. Eine leere Treffer-Id aus dem Netz wird beim Verwerfen wie beschrieben `None`, `MatchedEntryId` ist die verschwundene ING-Buchung.
  - `## Key commands` BuchungÜbernehmen (Comdirect-Import-Push) (Zeile 421): passt. Der Kandidat trägt `Hold`, den jetzt auch das Netz setzt, quellneutral über `bookFetched`.
- Prüffrage je Satz der neuen Deltas: Wer ruft das heute in der Produktion auf?
  - Abrufen und automatischer Abruf setzen über `bookAccount` und `bookFetched` die Wartemarke mit `MatchEntryId` der verschwundenen ING-Buchung und schreiben `EntryHeldAsPossibleDuplicate` mit Actor `IngImport`.
  - Die Duplikat-Karte zeigt den Treffer aus diesem Payload. Comdirect übergibt `noLedgerCheck`.