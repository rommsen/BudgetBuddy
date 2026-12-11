---
id: banking-import-rw1j5
title: "Abruf prüft Duplikate und Order-ID nur gegen das Kassenbuch und bucht auch, wenn YNAB nicht erreichbar ist"
status: done
type: feature
context: banking-import
created: 2026-12-05
completed:
depends_on: [banking-import-sw1zc]
blocks: []
tags: [etappe-4, ohne-ynab, duplikate, kassenbuch, server]
related_adrs: ["0093", "0106", "0021", "0110"]
related_research: []
prior_art: [banking-import-d0fey, banking-import-qyasr, banking-import-pknvp]
---

## Why
Etappe 4 Punkt 3. Mit dem Ende von YNAB am 2. Februar 2027 bucht der Abruf nach ADR 0093 Punkt 8 nichts mehr: er
liest vor jedem Buchen die YNAB-Buchungen des Zielkontos und bricht ab, wenn das scheitert. Die Schattenprüfung aus
banking-import-sw1zc hat gezeigt, dass das Kassenbuch gleich urteilt (Durchsicht unten, d11 am 11.12.). Damit entscheidet
das Kassenbuch allein (ADR 0110 Punkt 3). Roman (2026-12-11): Umstieg jetzt, nicht erst im Januar.

## What
- `bookFetchedInto` (`BankImport.fs` um 512): Regeln, dann `Resolve`, dann die Kandidaten aus dem Kassenbuch
  (`Ledger.Persistence.loadDuplicateCandidates`, Konto des Ziels, ab heute minus `DaysToFetch` + 7, wie heute in der
  Schattenprüfung), `DuplicateDetection.detectDuplicateInLedger` urteilt. Kein Lesen von YNAB im Abruf mehr:
  `ImportTarget.LoadYnabTransactions`, `ynabUnavailableMessage`, `FetchFailure.YnabUnavailable` und ihre Zuleitungen
  (`Api.loadYnabTransactionsOfAccount`, um 865) entfallen. `beforeBooking` läuft nach der Prüfung, wie heute nach dem
  YNAB-Abgleich.
- `planImport` und `markDuplicates` arbeiten auf den Kandidaten statt auf YNAB-Buchungen. Ein sicheres Duplikat
  (Reference im Memo bei Comdirect, `import_id`) wird übersprungen wie heute.
- Wartemarke eines unsicheren Duplikats (`holdOf`): `MatchEntryId` ist immer die Buchung, die das Urteil trägt;
  `MatchYnabTransactionId` ist ihre `ynab`-Verknüpfung oder leer. `Match` (Tag, Betrag, Payee, Kategorie) kommt aus
  dem Kandidaten. Dafür trägt `DuplicateCandidate` zusätzlich Kategorie-Id und Kategoriename (eine Split-Buchung ohne).
  Der Zweig „Treffer nicht wiedergefunden“ entfällt, weil Urteil und Treffer aus einem Aufruf kommen.
- Neuer Grund der Wartemarke (Entscheidung Roman, 2026-12-11), ersetzt `possibleDuplicateReason`:
  „Im Kassenbuch steht schon eine Buchung mit gleichem Betrag am {dd.MM.yyyy} bei {Payee}.“, ohne Payee „… bei ohne
  Payee.“ wie heute; ist der Treffer ein Übertrag (Gegenkonto oder Gegenbuchung): „Im Kassenbuch steht ein Übertrag
  mit gleichem Betrag am {dd.MM.yyyy}.“ Schon geschriebene Wartemarken behalten ihren Satz (er steht im Ereignis).
- „Bei der ING geändert?“ (`IngImport.changedAtIng`) behält den Vorrang vor dem Treffer der Prüfung, wie heute vor dem
  YNAB-Treffer.
- Order-ID-Vorschlag: `OrderIdMatcher` baut seine Tabelle aus den Kandidaten (Kategorie und Order-ID in Payee oder
  Memo), Regel „die jüngste gewinnt“ unverändert. `buildYnabOrderIdMap` entfällt oder heißt nach seiner Quelle.
- Die Schattenprüfung entfällt (`runDuplicateShadow`, `DuplicateShadowPorts`, `shadowCheckLogLine`,
  `Persistence.DuplicateComparisons.record`). Die Tabelle `import_duplicate_comparisons` bleibt in der Datenbank stehen,
  nichts schreibt mehr hinein (Entscheidung Roman, 2026-12-11); sie fällt mit dem Rückbau.
- Kein Spiegel-Lauf vor der Prüfung (ADR 0110 Punkt 4). Push, Fehlschlag und erneutes Senden bleiben wie heute
  (ADR 0093 Punkt 7); der Abruf ohne YNAB-Ziel ohne Push ist `banking-import-m7b3z`.
- Gilt für Comdirect, ING Girokonto und ING Extra-Konto.

## Acceptance criteria
- [ ] GIVEN ein Abruf mit neuen Umsätzen und ein YNAB-Leseport, der wirft, WHEN gebucht wird (Comdirect und ING),
      THEN stehen die Umsätze im Kassenbuch, und kein Aufruf liest YNAB-Buchungen (Handler-Test mit Ports; die
      Zuleitung `loadYnabTransactionsOfAccount` gibt es nicht mehr).
- [ ] GIVEN eine Kassenbuch-Buchung mit `Ref: <Reference>` im Memo, WHEN Comdirect denselben Umsatz liefert, THEN wird
      er als sicheres Duplikat übersprungen; dasselbe über die `import_id`.
- [ ] GIVEN eine nicht mit YNAB verknüpfte Kassenbuch-Buchung mit gleichem Betrag, Tag ±1 und Payee, WHEN der Abruf
      den Umsatz liefert, THEN wartet die neue Buchung mit `MatchEntryId` = jene Buchung, leerer
      `MatchYnabTransactionId` und dem Satz „Im Kassenbuch steht schon eine Buchung mit gleichem Betrag am … bei ….“
- [ ] GIVEN eine verknüpfte Buchung als Treffer, THEN trägt die Wartemarke ihre YNAB-Id als `MatchYnabTransactionId`.
- [ ] GIVEN als einziger Kandidat die Gegenbuchung eines Übertrags (nur `TransferEntryId`, anderer Payee), THEN wartet
      der Umsatz mit dem Satz „Im Kassenbuch steht ein Übertrag mit gleichem Betrag am ….“ (der Fall aus d11).
- [ ] GIVEN eine verworfene, gelöschte oder zusammengelegte Buchung mit gleichem Betrag und Tag, THEN ist sie kein
      Treffer (Kandidatenregel aus ADR 0110 Punkt 1, Test auf `loadDuplicateCandidates` oder bestehender Test genannt).
- [ ] GIVEN eine ING-Buchung, die bei der ING verschwand, und ein Treffer im Kassenbuch für denselben Umsatz, THEN gilt
      der Grund aus `changedAtIng`.
- [ ] GIVEN eine kategorisierte Kassenbuch-Buchung mit Amazon-Order-ID im Memo, WHEN ein Umsatz mit derselben
      Order-ID kommt, THEN schlägt der Abruf deren Kategorie vor; bei zwei Buchungen die jüngere.
- [ ] GIVEN `Resolve` scheitert, THEN endet der Abruf mit dem Satz aus `Resolve`, ohne Kandidaten zu lesen. Die Meldung
      „YNAB ist nicht erreichbar, es wurde nichts gebucht.“ kommt nirgends mehr vor.
- [ ] Nach dem Abruf schreibt nichts in `import_duplicate_comparisons`, und es gibt keine Log-Zeile „Schattenprüfung …“
      mehr; das Schema legt die Tabelle weiter an (bestehende Datenbanken unverändert).
- [ ] Jede Stelle, die einen Live-Port anschließt (`liveImportTargetWith`, `liveImportPorts`, ING-Ziele), steht im
      Outcome mit ihrem Beleg (Test-Doktrin Punkt 3).
- [ ] Nachtrag in ADR 0110: Umstieg am 11.12. nach d11, ADR 0093 Punkt 8 ist aufgehoben, die Tabelle bleibt stehen.
- [ ] README banking-import: **Schattenprüfung** wird zur Duplikatprüfung gegen das Kassenbuch, die YNAB-Abhängigkeit
      des Abrufs und der Satz „YNAB nicht erreichbar“ sind nachgezogen; README ledger, wo es den Grund der Wartemarke
      nennt.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.
- [ ] Eine wartende Buchung im Kassenbuch zeigt in der Historie den neuen Satz, am Handy (412 px) und am PC. [human-eye]

## Notes
- Sichtbar ist nur der neue Satz am Element (Historie der wartenden Buchung, Leiste im Detail), kein Toast. Nach dem
  Bau ein Punkt in der Prüfliste. Die Texte „Möglicherweise doppelt · noch nicht in YNAB“ und „Geht erst nach deiner
  Entscheidung nach YNAB.“ bleiben (`banking-import-m7b3z`, `ynab-sync-hvgyk`).
- `Resolve` braucht weiter die YNAB-Einstellungen; das löst `banking-import-m7b3z` bzw. `ynab-sync-t62zr`. Mit dem Wegfall
  von `loadYnabTransactionsOfAccount` hat `ynab-sync-t62zr` eine rohe Lesestelle weniger.
- Entschieden (Roman, 2026-12-05, ADR 0110): auf den Importkonten wird nichts mehr direkt in der YNAB-App erfasst.
- `OrderIdMatcher` liegt fachlich nah an `categorization`, bleibt aber hier, weil nur der Abruf ihn ruft.
- Kandidaten-Fenster für Order-IDs wie heute das YNAB-Fenster (`DaysToFetch` + 7): kein Wechsel im Verhalten.

## Durchsicht der Schattenprüfung (Conductor mit Roman, 2026-12-11)
- `import_duplicate_comparisons` in der Produktion ist leer: seit dem Deploy von banking-import-sw1zc (06.12.) hat bei
  keinem neuen Umsatz eine Seite ein Duplikat gesehen (rund 80 Comdirect-Umsätze im Dezember). Das Log reicht nur bis
  zum Neustart des Containers am 11.12. 05:22 UTC; die drei Läufe danach hatten keine neuen Umsätze („0 geprüft“).
- Der Fall „echtes Duplikat“ kam nicht vor. Prüflisten-Punkt d11-duplikat-schatten: Roman erfasst eine Kartenzahlung
  vorab in BB und wartet auf den Abruf. Erwartet: beide Urteile unsicher, Klasse „gleich“, Log „1 geprüft, 1 gleich“.
- Am 11.12. neu gefasst: Erfassen auf dem Comdirect-Konto ist gesperrt (ledger-at63w, ADR 0110 Punkt 4). d11 ist jetzt
  ein echter Übertrag ING-Girokonto nach Comdirect, vorher in BB auf dem ING-Konto erfasst. Erwartet je Abruf (ING und
  Comdirect) beide Urteile unsicher, Klasse „gleich“ (Übertrag mit Betrag und Tag ±1).
- d11 erledigt am 11.12. (Übertrag 5 € ING nach Comdirect): Log „Schattenprüfung ING Girokonto: 1 geprüft, 1 gleich“
  (15:48 UTC) und „Schattenprüfung Comdirect: 1 geprüft, 1 gleich“ (16:06 UTC). Zwei Tabellenzeilen, beide Urteile
  „unsicheres Duplikat“, Klasse „gleich“; die Treffer im Kassenbuch sind die beiden Seiten des Übertrags, jede mit
  genau der YNAB-Id verknüpft, die YNAB getroffen hat. Vom Conductor gelesen.
- Verfeinert am 11.12. nach d11 (Roman: Umstieg jetzt).


## Verifier note (iteration 1)
REASONS:
- Test-Doktrin Punkt 7 („keine Rückbau-Wächter“, .claude/rules/test-doctrine.md:40): der neue Strukturtest `duplicateShadowRemnantGuardTests` / `findDuplicateShadowRemnants` (src/Tests/StructureGuardTests.fs) prüft die Abwesenheit alter Namen (`getAccountTransactions`, `loadYnabTransactionsOfAccount`, `LoadYnabTransactions`), des Log-Satzes „Schattenprüfung …“ und des `INSERT INTO import_duplicate_comparisons`. Das ist genau das Muster aus harness-audit/d-test-qualitaet.md:91 und schützt keine echte Invariante (eine neue Funktion unter anderem Namen, die YNAB-Buchungen liest, käme durch).
- Ebenso der Reflection-Fall „ein Ziel des Abrufs hat nur Namen und Auflösen, keinen Leseport für YNAB“ in src/Tests/DuplicateCandidateTests.fs (`GetRecordFields(typeof<ImportTarget>)` = ["Name"; "Resolve"]): prüft eine Record-Form, kein Verhalten (Doktrin Punkt 6/7).
- Damit ist AC10 ohne gültige Abdeckung; „initializeDatabase legt die Tabelle weiter an“ deckt nur die Schema-Hälfte.
- Sonst alles belegt: `./verify.sh` PASS (dotnet 7018, node 392), kein Hänger, beide README-Delta-Gates Exit 0, keine `.agentheim/`- oder `src/Shared`-Pfade, AC 1 bis 9 und 11 mit Handler- oder reinen Tests.
SUGGESTED_FIX: `duplicateShadowRemnantGuardTests`/`findDuplicateShadowRemnants` und den `ImportTarget`-Reflection-Fall entfernen. AC10 mit einem Verhaltenstest abdecken (Abruf mit unsicherem Duplikat gegen die In-Memory-DB: keine Zeile in `import_duplicate_comparisons`, keine Log-Zeile „Schattenprüfung“ im mitgeschnittenen Server-Log), Belege für AC1/AC10 im OUTCOME nachziehen, `./verify.sh` erneut.
ITERATION_HINT: likely-fixable

## Outcome

Der Abruf (Comdirect, ING Girokonto, ING Extra-Konto) urteilt über Duplikate und schlägt Order-ID-Kategorien nur noch aus dem Kassenbuch vor. YNAB-Buchungen liest er nicht mehr. Ist YNAB nicht erreichbar, bucht er trotzdem ins Kassenbuch, der Push scheitert und der nächste Abruf sendet erneut (ADR 0093 Punkt 7). Die Schattenprüfung ist ausgebaut. Die Tabelle `import_duplicate_comparisons` legt das Schema weiter an, es schreibt aber nichts mehr hinein.

- `src/Server/BankImport.fs`: `bookFetchedInto` läuft jetzt so: Regeln, `Resolve`, Kandidaten über den neuen Port `ImportPorts.DuplicateCandidates` (Konto des Ziels, ab heute minus (`DaysToFetch` + 7)), `knownImports`, `planImport`, danach `beforeBooking`, dann wie bisher. Scheitert `Resolve`, endet der Abruf mit dessen Satz (`TargetUnavailable`) und liest keine Kandidaten. Entfallen sind `ImportTarget.LoadYnabTransactions`, `FetchFailure.YnabUnavailable`, `ynabUnavailableMessage`, `DuplicateShadowPorts` sowie der ganze Schattenteil (`compareDuplicateVerdicts`, `shadowCheckLogLine`, `runDuplicateShadow` und die Klassen). `ImportPlan.PossibleDuplicates` trägt je unsicherem Duplikat den Kandidaten, auf dem das Urteil beruht. `holdOf` ist rein und hat keinen Zweig mehr für „Treffer nicht wiedergefunden“: `MatchEntryId` ist immer der Kandidat, `MatchYnabTransactionId` seine `ynab`-Verknüpfung oder leer, `Match` sein heutiger Stand samt Kategorie. Der neue Satz steht in `possibleDuplicateReason`: „Im Kassenbuch steht schon eine Buchung mit gleichem Betrag am {dd.MM.yyyy} bei {Payee}.“ bzw. „… bei ohne Payee.“. Für einen Übertrag (Gegenkonto oder Gegenbuchung) lautet er „Im Kassenbuch steht ein Übertrag mit gleichem Betrag am {dd.MM.yyyy}.“. „Bei der ING geändert?“ (`checkLedger`) überschreibt die Wartemarke wie bisher.
- `src/Server/DuplicateDetection.fs`: `detectDuplicateInLedger` gibt jetzt den Kandidaten zurück, nicht nur seine EntryId. `markDuplicates` arbeitet auf den Kandidaten und liefert Urteil und Treffer. `detectDuplicateWithMatch` und `possibleMatchOf` sind entfallen.
- `src/Server/OrderIdMatcher.fs`: `buildYnabOrderIdMap` heißt jetzt `buildOrderIdMap` und baut die Tabelle aus den Kandidaten. Die Regel „die jüngste gewinnt“ und die Guid-Prüfung (categorization-hz6vj) bleiben unverändert.
- `src/Server/Ledger/Persistence.fs`: `DuplicateCandidate` hat neu `CategoryId` (Text der Spalte), `CategoryName` (bei einer Split-Buchung ohne, `CASE WHEN splits = '[]'`) und `YnabTransactionId` (die nicht abgelöste `ynab`-Verknüpfung). `LinkedToYnab` ist entfallen.
- `src/Server/Api.fs`: `ynabTransactionsOrLogged`, `loadYnabTransactionsOfAccount`, `loadYnabTransactionsForImport` und `liveDuplicateShadow` sind entfallen. `liveImportPortsWithoutIng.DuplicateCandidates = Ledger.Persistence.loadDuplicateCandidates`. `src/Server/YnabClient.fs`: `getAccountTransactions` und `accountTransactionsQuery` sind ohne Aufrufer und entfallen, damit hat ynab-sync-t62zr eine rohe Lesestelle weniger. `src/Server/Persistence.fs`: Das Modul `DuplicateComparisons` ist entfallen, `CREATE TABLE IF NOT EXISTS import_duplicate_comparisons` bleibt.
- Kommentare angepasst: `src/Server/Ledger/Events.fs` (Treffer seit rw1j5 eine Kassenbuch-Buchung), `src/Server/Ing/IngImport.fs`.

Tests (alle Daten erfunden):
- AC1: In `BankImportTests` prüft „YNAB nicht erreichbar: die Umsätze stehen im Kassenbuch, gelesen wird nur das Kassenbuch“ den Push mit `NetworkError`, die Buchung und genau einen Kandidaten-Lesezugriff (Konto des Ziels, 10.10. bei heute 31.10. und 14 Tagen). In `IngImportTests` prüft „YNAB nicht erreichbar: der ING-Abruf (Girokonto/Extra-Konto) bucht ins Kassenbuch“ dasselbe für beide Konten. Beide Handler-Fälle belegen AC1 allein: Das Ziel hat keinen Leseport für YNAB mehr (`ImportTarget` ist nur `Name` und `Resolve`, ein Lesen kompilierte nicht), der Push an YNAB scheitert, und trotzdem stehen die Umsätze im Kassenbuch, gelesen wird genau einmal das Kassenbuch. Den Reflection-Fall auf die Felder von `ImportTarget` und den Struktur-Wächter auf alte Namen habe ich in Iteration 2 entfernt (Test-Doktrin Punkt 6 und 7).
- AC2: Sicheres Duplikat über `Ref:` im Memo und über die `import_id` (`:r1`), beide als Handler-Fälle in `BankImportTests`, dazu `sourceNeutralPlanTests` für das Schema.
- AC3/AC4: „eine nicht verknüpfte Kassenbuch-Buchung als Treffer …“ läuft über das echte In-Memory-Kassenbuch und vergleicht das ganze Payload als Literal. „eine mit YNAB verknüpfte Kassenbuch-Buchung als Treffer …“ prüft die YNAB-Id. `holdTests` hat 4 reine Fälle (Kategorie, verknüpft, ohne Payee, Übertrag über Gegenkonto und über Gegenbuchung).
- AC5 (Fall d11): „die Gegenbuchung eines Übertrags als einziger Kandidat …“ (nur `TransferEntryId`, anderer Payee).
- AC6: Den bestehenden Test nenne ich als Beleg: `DuplicateCandidateTests` „von verworfen, zusammengelegt, wartend, nicht verknüpft und vor dem Fenster zählen genau die wartende und die nicht verknüpfte“. Neu ist der Fall „eine kategorisierte Buchung trägt Kategorie-Id und Name, eine Split-Buchung keine“. Im ING-Fall „Eine verworfene A wird gezählt und ist Treffer“ ist die verworfene A im zweiten Lauf kein Kandidat mehr.
- AC7: Im ING-Fall „Bei der ING geändert? …“ (Bäckerei Beispiel) ist A selbst der Treffer der Duplikatprüfung, der Grund kommt trotzdem aus `changedAtIng`.
- AC8: „drei neue Umsätze …“ und „zwei Kassenbuch-Buchungen mit derselben Order-ID: … die jüngere“. `OrderIdMatcherTests` ist auf Kassenbuch-Kandidaten umgestellt.
- AC9: „scheitert das Auflösen des Ziels, endet der Abruf mit dessen Satz, ohne Kandidaten zu lesen“ (Comdirect) und „Scheitert das Auflösen des Ziels, bucht der ING-Abruf nichts und nennt den Satz“. Die Meldung „YNAB ist nicht erreichbar, es wurde nichts gebucht.“ kommt in `src/` und `scripts/` nicht mehr vor; die Fixtures in `FetchSheetTests` haben einen anderen Satz bekommen.
- AC10: Der Handler-Fall „ein Abruf mit unsicherem Duplikat schreibt nichts in import_duplicate_comparisons und keine Log-Zeile Schattenprüfung“ in `BankImportTests` läuft gegen die In-Memory-DB (`Persistence.initializeDatabase`). Die Buchung wartet, die Zeilenzahl der Tabelle bleibt gleich, und das mitgeschnittene Server-Log (`Console.Error`) enthält „Schattenprüfung“ nicht. Gegenprobe: Mit einer eingefügten Log-Zeile „Schattenprüfung …“ in `bookFetchedInto` war der Fall rot, nach dem Zurücksetzen grün. Die Schema-Hälfte belegt `DuplicateCandidateTests` „initializeDatabase legt die Tabelle weiter an“.
- Gegenprobe von Hand: Ich habe den Übertrags-Zweig, die YNAB-Id im Payload und den Order-ID-Vorschlag gebrochen. Danach waren 4 Handler-Fälle und 2 `holdTests` rot, die Fassung danach wieder zurückgesetzt.
- Entfallen sind die Schattenfälle (`BankImportTests`, `IngImportTests`, `DuplicateShadowTests.fs` ist zu `DuplicateCandidateTests.fs` umbenannt), der YNAB-Fall von `markDuplicates`, `possibleMatchOf`, `ynabTransactionsOrLogged` und `accountTransactionsQuery`.

Live-Anschlüsse (Test-Doktrin Punkt 3):
- `liveImportPorts` / `liveImportPortsWithoutIng`: `DuplicateCandidates = Ledger.Persistence.loadDuplicateCandidates`. Belegt am Verhalten in `DuplicateCandidateTests` „Comdirect und ING lesen die Kandidaten aus dem Kassenbuch des Servers“ (`liveImportPorts.DuplicateCandidates` und `liveIngImportPorts().Import.DuplicateCandidates` liefern die geseedete Buchung). Strukturell belegt im Muster `apiWirings` mit dem Gegenbeweis „Abruf ohne Duplikatprüfung“.
- `liveImportTargetWith` (Comdirect): `Name` und `Resolve`, kein Leseport mehr. Belegt durch den Namensfall in `DuplicateCandidateTests` und die Handler-Fälle in `BankImportTests`, `Resolve` wie bisher durch `adapterTests` in LedgerCashBookingTests und die Bindung in `apiWirings` (`Target = liveImportTargetWith Persistence.Settings.getSetting Ledger.QueryHandlers.importAccountSettingKey`).
- ING-Ziele `liveIngImportTargetWith`: Muster `ingFetchRunWirings` (`Name` vor `Resolve = fun () -> liveResolveTargetOfAccountWith setting accountIdOpt`) mit dem neuen Gegenbeweis „ING bucht in ein anderes Konto“, dazu der Namensfall.

Gate (Iteration 2): `./verify.sh` endet mit `VERIFY: PASS (dotnet 7016 grün, node 392 grün, Browser-Tests außer [fable] übersprungen, …)`, während des Laufs habe ich keine Datei geändert. Iteration 1 endete mit `VERIFY: PASS (dotnet 7018 grün, node 392 grün)`. Ein erster Lauf hing in `scripts/remoting-roundtrip.test.mjs`. Diesen Lauf habe ich auf Bitte des Conductors beendet (nur eigene Prozesse). Wahrscheinliche Ursache: Ich hatte während des Laufs Kommentare in `src/Server` (Events.fs, IngImport.fs) geändert, während der Test-Server per `dotnet run` startete. Einzeln lief die Datei grün (4/4), der neue Gate-Lauf danach ebenfalls ohne Hänger.

README-Deltas:
- banking-import: `README_DELTA` unten (auch als `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-rw1j5.delta-banking-import.iter-2.json`). `npm run check:readme-delta -- --bc banking-import` endet mit Exit 0, „Ganz nachlesen: keine Einträge“. **Schattenprüfung** heißt jetzt **Duplikatprüfung gegen das Kassenbuch** (mit dem neuen Satz), **Invariante YNAB-Abgleich** heißt jetzt **Invariante Abruf ohne YNAB-Lesen** und **Invariante Schattenprüfung** heißt jetzt **Invariante Duplikatprüfung**. Nachgezogen sind auch DuplicateStatus, Abruf mit Buchen, Importschema, Importziel, ING-Abruf, Invariante Fehlertexte, wiederholter Abruf und geändert bei der ING.
- ledger: Das Delta liegt nicht im README_DELTA-Block, weil der Block nur das eigene README trägt. Ich habe es als Datei `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-rw1j5.delta-ledger.iter-2.json` abgelegt; es ersetzt die Bullets **Unsicheres Duplikat („doppelt?“)** und **Schon im Kassenbuch** in `## Ubiquitous language`. Dazu kommt eine Handänderung (auch als `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-rw1j5.hand-ledger.iter-2.md`):
  Handänderung im ledger-README (Abschnitt `## Key events`, Bullet *EntryHeldAsPossibleDuplicate*, per replace nicht erreichbar):
  - ALT: `MatchEntryId` (Option, bei einem Treffer in YNAB über die `ynab`-Verknüpfung aufgelöst, bei „Bei der ING geändert?“ direkt die ING-Buchung, deren Schlüssel im Abruf fehlt; `MatchYnabTransactionId` ist dann ihre YNAB-Id oder leer)
    NEU: `MatchEntryId` (Option; seit banking-import-rw1j5 immer die Kassenbuch-Buchung, die das Urteil der Duplikatprüfung trägt, bei „Bei der ING geändert?“ die ING-Buchung, deren Schlüssel im Abruf fehlt; `MatchYnabTransactionId` ist ihre YNAB-Id oder leer; ältere Ereignisse lösten einen Treffer in YNAB über die `ynab`-Verknüpfung auf)
  `npm run check:readme-delta -- --bc ledger --delta <delta-ledger.json> --hand <hand-ledger.md>` endet mit Exit 0. Aus „Ganz nachlesen“: Key commands *BuchungÜbernehmen (Comdirect-Import-Push)* passt, Key events *EntryHeldAsPossibleDuplicate* ist nachgezogen (Handänderung), *EntryConfirmedAsNewInBb* passt (eine leere Treffer-Id wird `None`). „Transfer : <Konto>“ bleibt im neuen Bullet stehen, weil der Push nach YNAB weiterläuft.

ADR-Nachtrag 0110 (bitte am Ende von `0110-duplikatpruefung-gegen-das-kassenbuch-zuerst-im-schatten.md` anhängen):

```
## Nachtrag 2026-12-11: Umstieg (banking-import-rw1j5)
Umgestiegen am 11.12.2026 nach der Durchsicht der Schattenprüfung mit Roman (Fall d11, Übertrag 5 € ING nach
Comdirect: je Abruf beide Urteile unsicher, Klasse „gleich“; die Tabelle war sonst leer). Roman: Umstieg jetzt, nicht
erst im Januar. Seitdem urteilt der Abruf (Comdirect, ING Girokonto, ING Extra-Konto) nur gegen das Kassenbuch und
liest keine YNAB-Buchungen mehr, auch der Order-ID-Vorschlag liest das Kassenbuch (Punkt 5). ADR 0093 Punkt 8 ist
aufgehoben: Ohne YNAB wird gebucht, der Push scheitert und der nächste Abruf sendet erneut (ADR 0093 Punkt 7). Der
Grund der Wartemarke lautet „Im Kassenbuch steht schon eine Buchung mit gleichem Betrag am <Tag> bei <Payee>.“, bei
einem Übertrag „Im Kassenbuch steht ein Übertrag mit gleichem Betrag am <Tag>.“; schon geschriebene Wartemarken
behalten ihren Satz. Die Schattenprüfung ist ausgebaut. Die Tabelle `import_duplicate_comparisons` bleibt in der
Datenbank stehen (das Schema legt sie weiter an), nichts schreibt mehr hinein; sie fällt mit dem Rückbau.
```

Vom Worker entschieden (für die Prüfliste, Punkt (b)/(c)):
1. Gilt ein Treffer als Übertrag (Gegenkonto oder Gegenbuchung), bekommt er den Übertrags-Satz, auch wenn der Payee zusätzlich passt.
2. `beforeBooking` läuft jetzt nach `Resolve` und der Prüfung. Scheitert `Resolve`, wird die Sitzung nicht mehr vorher auf `ImportingToYnab` gesetzt, sondern endet gleich mit dem Satz.
3. Die Kategorie-Id des Kandidaten bleibt Text, die Guid-Prüfung aus categorization-hz6vj bleibt damit wirksam.
4. Die YNAB-Erkennung (`detectDuplicate`, `matchesBy*`) bleibt im Code. Sie hat in der Produktion keinen Aufrufer mehr und ist mit ihren Tests eine Zeile in der Kann-Sammlung.

Offen: das Kriterium [human-eye]. Eine wartende Buchung soll in der Historie den neuen Satz zeigen, am Handy (412 px) und am PC. Das braucht einen Punkt in der Prüfliste nach dem ersten echten unsicheren Duplikat. Die Layout-Fixture in `scripts/layout-states.mjs` trägt weiter den alten Satz, wie ältere Wartemarken.

Kann-Sammlung banking-import:
- `DuplicateDetection.detectDuplicate` und die YNAB-Matcher (`matchesByReference`, `matchesByImportId`, `matchesByDateAmountPayee`, `matchesTransferByDateAmount`, `matchesPossibly`) samt ihren Tests in `DuplicateDetectionTests` haben in der Produktion keinen Aufrufer mehr. Entfernen, die Payee- und Toleranzfälle vorher auf `detectDuplicateInLedger` übertragen.
- `DuplicateDetectionDetails.ReferenceFoundInYnab` und `ImportIdFoundInYnab` gelten jetzt für den Kassenbuch-Treffer; der Name ist irreführend (Shared-Typ, Remoting-Fixtures mitziehen).

Vom Conductor auf main angewendet: beide README-Deltas, die Handänderung im ledger-README, der Nachtrag in ADR 0110 und die zwei Zeilen der Kann-Sammlung (banking-import-asr13).

## Nachtrag Review-Lauf 2026-12-11
Die Belege oben gelten mit diesen Änderungen aus `/review-agents` (review-backend, review-tests):
- AC5 (d11): der Handler-Fall „die Gegenbuchung eines Übertrags als einziger Kandidat …“ ist gelöscht (doppelt zu `DuplicateDetectionTests` „nur `TransferEntryId`“, `holdTests` und dem Handler-Fall mit echter Abfrage). AC5 belegen diese drei.
- AC10: der Handler-Fall „ein Abruf mit unsicherem Duplikat schreibt nichts in import_duplicate_comparisons …“ ist gelöscht. Er prüfte nur, dass entfernter Code fehlt; keine Produktionszeile macht ihn rot (Test-Doktrin Punkt 6/7, wie der Rückbau-Wächter aus Iteration 1). AC10 ist dadurch belegt, dass `Persistence.DuplicateComparisons` entfallen ist (ein Schreiben kompiliert nicht mehr), dazu „initializeDatabase legt die Tabelle weiter an“.
- `liveImportTargetWith` und `liveIngImportTargetWith`: der Namensfall „die Ziele des Servers heißen …“ ist gelöscht (Namenskonstanten, Punkt 6). Es bleiben `apiWirings`, `ingFetchRunWirings` mit Gegenbeweis und `adapterTests`.
- AC8: der Handler-Fall „zwei Kassenbuch-Buchungen mit derselben Order-ID …“ ist gelöscht (doppelt zu `OrderIdMatcherTests` „newest transaction wins“, Fluss belegt durch „drei neue Umsätze …“).
- Neu: „nach einem Ersatz in YNAB trägt der Kandidat die neue YNAB-Id, nicht die abgelöste“ (AC4, Gegenprobe ohne Filter auf `ynabsuperseded` rot) und „die Kandidaten kommen nach Datum sortiert …“ (vor `ORDER BY le.date, le.id` rot).
- `planImport` scheitert laut bei einem unsicheren Duplikat ohne Treffer, statt es still nach YNAB zu buchen.
