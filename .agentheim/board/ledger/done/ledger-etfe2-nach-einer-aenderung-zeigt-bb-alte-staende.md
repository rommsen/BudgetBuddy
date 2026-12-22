---
id: ledger-etfe2
title: "Nach einer Änderung zeigt BB alte Stände: Kontostände, Listen und Übersicht laden nicht überall nach"
status: done
type: bug
context: ledger
created: 2026-12-22
completed:
depends_on: [ledger-t7ghn]
blocks: [ledger-t0na2]
tags: [client, kassenbuch, uebersicht, bestandsreview]
related_adrs: [0055, 0014]
related_research: []
prior_art: [ledger-g6x1m, ledger-s2f8v, ledger-s1weh, ledger-ct3cx, ledger-rd7gb, ynab-sync-km6rx]
---

## Why
Gruppe G1 aus dem Bestandsreview ledger vom 2026-12-22 (Bericht: `.agentheim/knowledge/reviews/2026-12-22-ledger.md`). Die gespeicherten Daten stimmen, die Anzeige nicht: Jede Antwort zählt ihre Folgeabfragen von Hand auf, und an acht Stellen fehlen die Kontostände.

## What
Entscheidung Roman, 2026-12-22: gezielte Reparatur, kein Umbau. Dass der Server die geänderten Buchungen fertig zurückgibt, steht in der Kann-Sammlung ledger.

### 1. Eine Stelle für die Folgen einer Änderung
Eine Funktion neben `afterEntryChange` (`src/Client/Components/Ledger/State.fs:1088`) nennt die Folgen einer gelungenen Änderung, alle Antworten rufen sie:
- Ändern sich Beträge, Konten oder Gegenbuchungen (Übertrag setzen, wechseln und lösen, auch über die Kategorie; Aufteilung; Betrag; Anlegen, Verwerfen, Löschen, Wiederherstellen; Dubletten; Gegenbuchung zurückholen): `LoadBalances`, `RefreshEntries` und `LoadCategories`.
- Ändert sich nur Kategorie oder Memo: die Buchung selbst neu lesen. So verschwinden „aus Bestellnummer“ nach eigener Wahl und „Ersetzt die Gegenbuchung …“, sobald es kein Rückgängig mehr gibt.

Heute fehlen die Kontostände an State.fs:3388, 3452, 3505, 4688, 4758, 5640, 5685, 5733.

### 2. Übersicht nach „Rückgängig“
`src/Client/State.fs:1184`: Auch `CapturedDiscarded (_, Ok ())` lädt die Übersicht neu.

### 3. App kommt in den Vordergrund
`VisibilityChanged` (`src/Client/State.fs:854`) lädt Kassenbuch, Übersicht und Budget still nach, wenn der Stand älter als zwei Minuten ist (gleiche Grenze wie bei den Kategorien). Die Übersicht rechnet mit dem neuen Tag. Seit ynab-sync-km6rx (Client ohne YNAB) laden nur noch die Kategorien.

### 4. Abruf endet auf einer anderen Seite
`FetchFinished` (`src/Client/State.fs:683`): Auf dem Tab „Regeln“ laden Liste und Kontostände wie auf „Buchungen“, auf der Budget-Seite liest BB den Monat still neu.

### 5. Monatssummen beim Kontowechsel
`PresetFilter` (State.fs:2670) und `presetWith` (1997) setzen `MonthFlow` über `monthFlowAfterSelect`.

## Acceptance criteria
- [ ] Regressionstests, vor dem Fix rot: Nach jedem der acht genannten Wege schickt der Client `LoadBalances`. Eine Tabelle zählt alle Antworten auf ändernde Befehle auf, damit eine neue auffällt.
- [ ] „Übertrag auf Konto B“ ohne passende Buchung dort: In „Alle im Budget“ steht danach die Gegenbuchung, der Stand von B stimmt. Test.
- [ ] Betrag ändern und sofort danach umbuchen: Die Karte „Budget nach dem Wechsel“ rechnet mit dem neuen Betrag. Test, vor dem Fix rot.
- [ ] Nach eigener Kategoriewahl auf der Karte des Durchgehens steht „aus Bestellnummer“ nicht mehr da. Regressionstest, vor dem Fix rot.
- [ ] „Rückgängig“ nach „+ Buchung“ auf der Übersicht schickt `ReloadRequested`. Regressionstest, vor dem Fix rot.
- [ ] Vordergrund mit altem Stand: Kassenbuch, Übersicht und Budget laden still nach, mit frischem Stand nicht. Über Mitternacht zeigt die Übersicht den neuen Tag. Die Uhrzeit kommt als Parameter. Die heutigen Tests in `LedgerPageTests.fs` (Liste „PWA-Vordergrund“) sind an die neue Regel angepasst.
- [ ] Stilles Nachladen lässt Auswahl, Scrollstand, offenes Detail, angefangene „Neue Buchung“ und eine laufende oder angefangene Zuweisung im Budget stehen. Tests je Seite.
- [ ] Abruf endet auf „Regeln“: Zurück auf „Buchungen“ stehen die neuen Buchungen da. Abruf endet auf der Budget-Seite: Der Monat liest neu. Je ein Regressionstest, vor dem Fix rot.
- [ ] Sprung aus einer anderen Seite auf Konto B zeigt nie die Monatssummen von Konto A. Regressionstest, vor dem Fix rot.
- [ ] README „Available frisch halten“ sagt, wann die Kategorien laden: beim Betreten des Kassenbuchs immer, im Vordergrund ab zwei Minuten, nach einer Änderung am Geld.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`; die ledger-README beschreibt den neuen Stand (`npm run check:readme-delta`).

## Notes
Verfeinert am 2026-12-22. Zeilennummern gelten für Stand 457cb440.
Kein neues sichtbares Element. Beim Durchgehen mit vielen Karten auf die Zahl der Abfragen je Karte achten: Eine reine Kategorieänderung lädt keine Kontostände.

## Verifier note (iteration 2)

(Iteration 1 hat der Conductor vor dem Verifier nachbessern lassen: Zeilen, die nach Übertrag, Aufteilung oder Betrag aus dem Filter fallen, verschwanden beim stillen Nachladen, gegen ADR 0055 Punkt 9.)

**VERDICT: FAIL**

REASONS:
- Übertrag über die Kategorie lösen: die Liste springt um oder verliert die Zeile (ADR 0055 Punkt 9 samt Nachtrag). Ort: `afterTransferCleared` mit `afterCategoryChange` und `afterBookingChange MoneyMoved` in `src/Client/Components/Ledger/State.fs`. Der Server setzt den Payee auf `PayeeBeforeTransfer` zurück, der Client kennt ihn nicht: `sortKeyChanged SortByPayee` und `rowMatchesFilters` (Suche) schlagen nicht an, `OrderStale` bleibt `false`, `RefreshEntries` geht sofort raus. Nachgestellt: Sortierung nach Payee, die Zeile springt ohne Leiste „Neu laden“; Suche „transfer“, die Zeile verschwindet ganz. Mit offenem Detail ein Wettlauf, mit geschlossenem immer. Derselbe Code: `EntryCategoryRestored` mit `fromTransfer`; die gelöste andere Seite (`refreshOtherSide` ohne `LinkedCounterpartDate`) hat dem Code nach dasselbe Problem.
- README_DELTA ledger, „Zeile bleibt stehen“: gilt in diesem Fall nicht, mit dem Fix richtig.
- README_DELTA ledger, „Available frisch halten“: „jede Fortschreibung erhöht die Lade-Nummer `CategoriesGeneration`“ stimmt nicht mehr, `applyAmountResult` ändert `Categories` ohne sie.

SUGGESTED_FIX: Die Liste erst nachladen, wenn der neue Payee lokal bekannt ist (Buchung zuerst lesen, oder den neuen Payee in `CategoryChangeOutcome` mitgeben, dann Fixtures mitziehen). Dasselbe für die gelöste andere Seite prüfen. Regressionstests, vor dem Fix rot: Lösen bei Sortierung nach Payee und bei Suche „Transfer“, Listenantwort zuerst, mit offenem und geschlossenem Detail. `CategoriesGeneration` im Code oder Satz angleichen.

ITERATION_HINT: likely-fixable

## Outcome

**Folgen einer Änderung.** `afterBookingChange` in `src/Client/Components/Ledger/State.fs` nennt die Folgen, alle Antworten rufen sie. `MoneyMoved` (Übertrag, auch gelöst über die Kategorie; Aufteilung; Betrag) und `EntriesMoved` (Anlegen, Verwerfen, Löschen, Wiederherstellen; Dubletten; Gegenbuchung zurückholen) laden `LoadBalances`, `RefreshEntries` und `LoadCategories`, im Detail und auf der Karte dazu die Buchung. `OnlyThisEntry` (Kategorie, Memo) liest nur die Buchung neu, ohne Kontostände und Liste. Eine Antwort ohne Änderung lädt nichts, auch keine Historie.

**Ausgegraute Zeilen und Sortierung (Nachbesserung, ADR 0055 Punkt 9 samt Nachtrag).** Eine Zeile, die aus dem Filter fällt, bleibt auch nach dem stillen Nachladen ausgegraut an ihrem Platz (`withFilteredOutPlaced` in `applyEntriesRefresh`), bis die Antwort sie wieder als Treffer bringt. Trefferzahl, Summe und `HasMoreEntries` kommen aus der Antwort, die nächste Seite rechnet ohne sie. Bringt „Weitere laden“ eine geladene Zeile noch einmal, steht sie nur einmal da. Verschiebt Übertrag, Aufteilung oder Betrag den Sortierschlüssel oder steht die Leiste „Neu laden“ schon, lädt die Liste nicht still nach, stattdessen die Buchung und `RunRefreshTotals`. Dasselbe gilt, wenn die Leiste während eines laufenden Nachladens kommt.

**Stand des Servers vor dem Nachladen (Iteration 3).** `CategoryChangeOutcome.ChangedEntries` nennt nach Setzen, Wechseln, Lösen, Aufteilen und Aufheben die Buchung und jede andere Seite von davor und danach mit ihrem neuen Stand (`Ledger.QueryHandlers.withChangedEntries`, angeschlossen in `src/Server/Api.fs`). Der Client trägt ihn mit `applyChangedEntries` ein, bevor `afterBookingChange` entscheidet, ob die Liste nachlädt. Der Wettlauf zwischen Buchung und Liste entfällt, mit offenem und mit geschlossenem Detail. Das Feld ersetzt `OtherSideEntryId` (samt `refreshOtherSide`), das danach keinen Leser mehr hatte. Nur den Payee mitzugeben hätte nicht gereicht: die Tabelle zeigt auch Konto, Betrag und Memo von Gegenbuchungen, die der Client nicht kennt. Der Umbau „jeder Befehl gibt die Buchungen zurück“ aus der Kann-Sammlung ist das nicht, es betrifft nur diese vier Befehle.

Was der Server ändert und was der Client vor dem Nachladen weiß (vorher: Iteration 2; jetzt überall aus der Antwort):

| Weg | Buchung | andere Seite | Lücke vorher |
|---|---|---|---|
| Übertrag setzen, neue Gegenbuchung | Übertrag, Kategorie weg, Payee „Transfer : …“ | neu, noch nicht geladen | keine |
| Übertrag setzen, vorhandene verbunden | wie oben | Übertrag, Kategorie weg; Payee bleibt | keine |
| Ziel wechseln | Ziel, Payee | Konto | Konto der anderen Seite (Sortierung nach Konto) |
| Lösen, eigene Gegenbuchung | kein Übertrag, Kategorie, Payee von davor | weggenommen | Payee der Buchung; ausgegraute Gegenbuchung blieb stehen |
| Lösen, verbundenes Paar oder Import | wie oben | kein Übertrag, Kategorie und Payee von davor | Payee der Buchung, ganze andere Seite |
| Rückgängig des Setzens | wie Lösen | wie Lösen | wie Lösen |
| Rückgängig des Lösens oder Wechselns | wie Setzen, Wechseln | wie Setzen, Wechseln | Konto der anderen Seite |
| Aufteilen, Zeilen ändern, Rückgängig davon | Zeilen, Kategorie | je Übertragszeile neu, Konto, Betrag, Memo oder weggenommen | Konto, Betrag, Memo, Wegfall der Gegenbuchungen |
| Aufheben der Aufteilung | Zeilen weg, Kategorie | weggenommen | ausgegraute Gegenbuchung blieb stehen |
| Betrag und Aufteilung | dazu Betrag | wie Aufteilen | wie Aufteilen |
| Betrag, auch mit Gegenbuchung | Betrag | Betrag mit umgekehrtem Vorzeichen | keine, der Client rechnet beide |

Das Datum ändert keiner dieser Wege, das Memo der Buchung auch nicht. Damit gilt für jede geladene Zeile: Filter (Kategorie, Ohne Kategorie, Suche, Betrag) und Sortierung (Kategorie, Betrag, Payee, jetzt auch Konto) prüft der Client mit dem Stand des Servers. Zieht eine Gegenbuchung aus dem gewählten Konto weg oder nimmt BB sie weg, geht ihre Zeile mit dem Nachladen: das ist kein Filter, sie steht dort nicht mehr.

**Betrag ändern und sofort umbuchen.** Der neue Betrag geht sofort in Available der Kategorie und zählt `CategoriesGeneration` hoch, die Antwort eines laufenden Abrufs fällt weg. Startet eine Kategorieänderung während eines Kategorien-Abrufs, läuft der Abruf neu: die Fortschreibung verwirft sonst seine Antwort.

**Übersicht, Vordergrund, Abruf.** `CapturedDiscarded (_, Ok ())` lädt die Übersicht neu. `VisibilityChanged` trägt Uhrzeit und Berliner Tag; `foregroundReloadDue` (`src/Client/Types.fs`, zwei Minuten, gemeinsam mit den Kategorien als `dataFreshness`) entscheidet je Seite über den Zeitpunkt der letzten Antwort (`EntriesLoadedAt`, `MonthLoadedAt`). `FetchFinished` lädt auch auf „Regeln“ Liste und Stände, auf der Budget-Seite `QuietReloadRequested` (Monat und Rahmen).

**Monatssummen.** `PresetFilter` und die Vorbelegungen setzen `MonthFlow` über `monthFlowAfterSelect` und verwerfen eine noch laufende Antwort zum alten Konto.

**Tests:** `src/Tests/LedgerChangeFollowUpsTests.fs`. Die Tabelle `changeAnswers` führt alle Antworten auf ändernde Befehle; ein Abgleich per Reflection wird rot, wenn eine neue Nachricht mit `Result` fehlt. Angepasst: die Listen „PWA-Vordergrund“ in `LedgerPageTests.fs`, `LedgerCategoriesFreshnessTests.fs` und `LedgerCategoriesSyncTests.fs`, dazu Erwartungen in `LedgerCategoryChangeClientTests.fs`, `LedgerReviewClientTests.fs` und `LedgerSplitEditorClientTests.fs`. Der Mock in `scripts/ledger-split-editor.test.mjs` merkt sich die gespeicherte Aufteilung, weil die Liste jetzt nachlädt.

**Rot vor dem Fix** (Lauf mit den neuen Typen ohne Verhalten, 38 rot):
- Übertrag, Aufteilung, Dubletten, Gegenbuchung: „LoadBalances genau einmal, expected 1, actual 0“.
- Übertrag auf Konto B: „die Gegenbuchung steht in „Alle im Budget““, sie fehlte.
- Betrag und Umbuchen: erwartet 100,00 € und 160,00 €, war 120,00 € und 180,00 €.
- Übersicht nach „Rückgängig“: „Sequence did not contain OverviewMsg ReloadRequested“.
- Vordergrund, Abruf auf „Regeln“ und Budget, Monatssummen beim Sprung: je rot.
- „aus Bestellnummer“: der erste Testaufbau war versehentlich grün (die Karte trug das Merkmal nicht). Berichtigt und mit abgeschaltetem Neulesen rot gesehen: erwartet `false`, war `true`. Diesen Fall habe ich also am Fix mit einer ausgeschalteten Zeile gezeigt, nicht am alten Stand.

**Entschieden, weil die Task es offen ließ:**
- Ausgegraute Zeilen überstehen jedes Nachladen der Liste, auch nach Abruf, Vordergrund und Anlegen: eine Regel statt zwei. Eine ausgegraute Buchung, die gelöscht oder verworfen wird, geht.
- Die Leiste „Neu laden“ endet wie vorher mit einem Nachladen nach Abruf, Vordergrund, Anlegen, Löschen und Dubletten, die Liste sortiert sich dann neu.
- Prüfvermerk und Flag aus `ChangedEntries` trägt der Client nicht ein: läuft an der Buchung gerade ein Aufruf dazu, zählt seine eigene Antwort.
- Scheitert das Lesen nach dem Schreiben, bleibt die Antwort ein Erfolg ohne `ChangedEntries`, das Server-Log nennt den Grund.
- Vordergrund auf „Regeln“ lädt die geladene Liste dahinter nach, weil der Rückweg auf „Buchungen“ sie nicht neu lädt.
- „Dublette ist neu“ zählt wie in der Task zu „Dubletten“ und lädt Geld nach, obwohl sich der Kontostand dadurch nicht ändert.
- Läuft an der Buchung ein Prüfvermerk oder „Lena fragen“, verfällt die Antwort des Neulesens in Liste und Detail. Sie kann das Ergebnis schon kennen, der Zähler zählte es dann nicht mehr. Test vorhanden.
- `SecurityClassified` blieb unverändert: Konten und Stände laden dort schon, die Liste mit den Konten.

**Rot vor der Nachbesserung** (gemergter Stand 943aa8c2, 7 rot): Übertrag bei „Ohne Kategorie“ („an ihrem Platz zwischen 1 und 3“, die Zeile fehlte), Betrag bei Sortierung nach Betrag („die Liste lädt nicht still nach“, sie tat es), dazu mehrere Zeilen am Ende, „Weitere laden“ nach Rückgängig, Leiste während des Nachladens und die verbundene andere Seite. „Gelöschte ausgegraute Buchung“ war dort grün und sichert die neue Regel ab. In `LedgerEntryChangeWaysTests.fs` prüft „Die zuletzt gestartete Summenabfrage scheitert“ den fehlenden Neustart jetzt mit einem Memo statt einem Betrag: ein Betrag fragt bei stehender Leiste selbst nach der Summe.

**Rot vor Iteration 3** (alles gebaut, nur das Eintragen in `applyChangedEntries` abgeschaltet, 8 rot): Lösen und „Rückgängig“ des Setzens bei Sortierung nach Payee („Leiste „Neu laden“, war false“) und bei Suche „Transfer“ („steht noch da“, die Liste war leer), je mit offenem und geschlossenem Detail und der Listenantwort zuerst; gelöste andere Seite; Zielwechsel bei Sortierung nach Konto; Betrag der Gegenbuchung einer Übertragszeile; weggenommene Gegenbuchung; zwei angepasste Tests zur verbundenen anderen Seite. `CategoriesGeneration` und die Tests am Server waren in diesem Lauf schon grün, weil ihr Code stand. Die Endpoints prüft `LedgerTransferLinkTests.fs` über `Server.Api.ledgerApi` (Verbinden, Lösen, Setzen, Wechseln, Aufteilen, Aufheben, reine Kategorie ohne Feld). `setEntrySplitsWithAmount` nutzt dieselbe Funktion, ist dort aber nicht eigens geprüft.

**Läufe:** ganze Expecto-Suite 6973 grün, 4 übersprungen (requires .env); 37 Browser-Tests zu Kassenbuch, Aufteilung, Durchgehen, Regel aus der Buchung und Remoting grün. Kein volles Gate auf diesem Stand. Das Protokoll `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-etfe2.gate.log` (`VERIFY: PASS`) gilt für Iteration 1. Die Sweeps liefen hier nicht, `scripts/layout-states.mjs` ist an das neue Feld angepasst.

**README:** Delta ledger im Block, Delta budgeting in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-etfe2.delta-budgeting.iter-3.json`, beide gegen den gemergten Stand geprüft, Exit 0. „Ganz nachlesen“ ledger: KategorieÄndern passt, SplitSetzen passt, ÜbertragSetzen passt, WartendeVerwerfen passt, EntryReplacedInYnab passt, EntryHeldAsPossibleDuplicate passt, EntryMergedIntoOtherObservedInYnab passt, CashExpenseAdded passt. KategorieÄndern, SplitSetzen und ÜbertragSetzen beschreiben Ablehnungen, Ereignisse und „Die Antwort nennt das Ziel davor“, das gilt weiter; `ChangedEntries` steht unter **Folgen einer Änderung** und **Übertrag in BB setzen**. Die übrigen beschreiben Ereignisse, die der Diff nicht ändert. Budgeting: keine Einträge.

Kann: Nach einem Abruf auf der Budget-Seite liest der Monat neu, ein offener Tab „Buchungen“ der Kategorie zeigt die neuen Buchungen erst nach erneutem Öffnen.
Kann: `RunRefreshTotals` läuft in zwei Fällen doppelt oder überflüssig: bei einem Betrag mit nicht geladener Gegenbuchung neben dem Nachladen der Liste, bei Aufteilung und gelöstem Übertrag mit Sortierung nach Kategorie zweimal.
