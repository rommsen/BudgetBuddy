---
id: banking-import-rw1j5
title: "Abruf prüft Duplikate und Order-ID nur gegen das Kassenbuch und bucht auch, wenn YNAB nicht erreichbar ist"
status: backlog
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

