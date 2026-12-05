---
id: ledger-mmh7k
title: "Kassenbuch zeigt nach einer Änderung den alten Stand: Prüfstand im Detail, Summenzeile, Filter"
status: done
type: bug
context: ledger
created: 2026-12-05
completed:
depends_on: []
blocks: []
tags: [bestandsreview, kassenbuch-liste, summenzeile, filter]
related_adrs: [0050, 0051, 0055, 0092, 0096]
related_research: []
prior_art: []
---

## Why
Bestandsreview ledger vom 2026-12-05, Gruppe G1. Roman hat die Gruppe als Task gewählt.

## What
Alle Befunde der Gruppe in Befundform, wörtlich aus dem Bericht `.agentheim/knowledge/reviews/2026-12-05-ledger.md`:

### G1 Kassenbuch zeigt nach einer Änderung den alten Stand: Prüfstand im Detail, Summenzeile, Filter (hoch, 7 Befunde, ledger)
Die Einzel- und Sammelwege tragen ihr Ergebnis verschieden in den Zustand ein. Kategorie und Flag schreiben `DetailFor`
fort und wenden `applyFilterEffect` an, Prüfvermerk, Betrag, Memo und Payee nicht oder nur teilweise. Dazu fehlen
Lade-Nummern an drei Antworten.

- src/Client/Components/Ledger/State.fs:390 | README ledger, Buchungs-Detail (Prüfstand „zu prüfen“/„geprüft“), standards/frontend/overview.md „Gelerntes“ | hoch | `applyReviewMarkResult` sucht die Buchung nur in `Entries` und gibt bei fehlender Zeile das Modell unverändert zurück. Bei einem Detail über `#/ledger/entry/<id>` (Sprung aus dem Budget) für eine Buchung außerhalb der geladenen Seiten setzt „Geprüft“ den Vermerk auf dem Server, Kopf und Knopf zeigen weiter „zu prüfen“; ebenso bei `ReviewMarkRetried` und Rückgängig. Über `findEntry` und `replaceEntry` gehen wie bei Kategorie, Memo, Betrag und Payee.
- src/Client/Components/Ledger/State.fs:1280 | ADR 0096 (Panel am PC zeigt die Auswahl), README ledger (Auswahl) | hoch | `applyReviewMarkBatch` nimmt bei aktivem Chip „Zu prüfen“ die geprüften Zeilen aus `Entries`, schreibt aber `DetailFor` nie fort. Bei genau einer gewählten Buchung am PC bleibt das Panel offen und zeigt „zu prüfen“ samt Knopf „Geprüft“ für eine schon geprüfte Buchung. `DetailFor` fortschreiben wie in `applyCategoryBatch` und `applyFlagBatch`.
- src/Client/Components/Ledger/State.fs:874 | README ledger, Summenzeile („die sichtbare Liste summiert sich zum Kontostand“), ADR 0055 Nachtrag 2026-10-24 (Treffer und Summe gehen sofort mit) | hoch | `applyAmountResult` ersetzt nur die Zeile. `TotalAmount` bleibt auf dem alten Betrag, `applyFilterEffect` läuft nicht: Nach „Betrag bearbeiten“ zeigt die Summenzeile (und unter `AllExcept` die Summe der Auswahl) bis zum nächsten Nachladen den alten Wert, und eine Zeile, die aus dem Betrags- oder Richtungsfilter fällt, bleibt Treffer. Differenz in `TotalAmount` buchen, danach `applyFilterEffect`, auch für Gegenbuchung und Rückgängig.
- src/Client/Components/Ledger/State.fs:830 | ADR 0055 Nachtrag 2026-10-24, README ledger (Auswahl, `applyFilterEffect`) | mittel | `applyMemoResult` und `applyPayeeResult` (Zeile 906) rufen `applyFilterEffect` nicht auf, obwohl die Suche über Payee und Memo prüft. Eine Zeile, die nicht mehr zur Suche passt, bleibt gewählt und zählt im Treffer. Nach `replaceEntry` `applyFilterEffect` anwenden.
- src/Client/Components/Ledger/State.fs:4646 | standards/frontend/overview.md „Gelerntes“ (späte Antworten) | mittel | `TotalsRefreshed` prüft nur `EntriesGeneration`. Zwei schnelle Kategorie-Änderungen bei Sortierung nach Kategorie starten zwei `RunRefreshTotals` in derselben Generation, die ältere Antwort kann Trefferzahl, Summe und Zähler überschreiben. Eigene Zählnummer je Summenabfrage.

## Acceptance criteria

Detail und Prüfstand (`src/Client/Components/Ledger/State.fs`):

- [ ] „Geprüft“, „Ungeprüft“, Erneut senden und Rückgängig am Prüfvermerk schreiben Kopf und Knopf des offenen Details fort, auch wenn die Buchung nur über `#/ledger/entry/<id>` offen ist und auf keiner geladenen Seite steht oder die Liste noch lädt. `applyReviewMarkResult` sucht über `findEntry` und schreibt über `replaceEntry`. Der Zähler „Zu prüfen“ folgt dabei, wenn die Buchung zum gewählten Konto gehört („Alle Konten“ oder ihr Konto, Umfang wie `NeedsReviewCount`); eine Buchung eines anderen Kontos (Durchgehen) lässt ihn stehen.
- [ ] „Geprüft“ für die Auswahl schreibt das offene Detail fort: Ist bei aktivem Chip „Zu prüfen“ genau eine Buchung gewählt und steht sie am PC im Panel, zeigt das Panel nach der Antwort „geprüft“ und keinen Knopf „Geprüft“ mehr. Das gilt auch für eine Buchung, die unter `AllExcept` nie geladen war, aber in der Antwort steht. „Kategorie setzen“ für die Auswahl schreibt das Detail ebenso unabhängig davon fort, ob die Zeile geladen ist (wie `applyFlagBatch`).

Summenzeile, Treffer und Auswahl nach einer Einzeländerung:

- [ ] Nach „Betrag bearbeiten“, seinem Rückgängig und „Betrag und Aufteilung“ zeigt die Summenzeile sofort den neuen Wert: `TotalAmount` ändert sich um die Differenz aus neuem und altem Betrag, wenn die Zeile geladen, nicht ausgegraut und nicht in YNAB gelöscht ist. Unter `AllExcept` folgt die Summe der Auswahl. Fällt die Zeile aus dem Betrags- oder Richtungsfilter, steht sie ausgegraut mit „passt nicht mehr zum Filter“, Trefferzahl und Summe gehen mit, unter `Picked` verlässt sie die Auswahl. Ein Rückgängig macht sie wieder zum Treffer.
- [ ] Zieht der Server die Gegenbuchung mit, gilt dasselbe für ihre geladene Zeile. Ist die Gegenbuchung nicht geladen, aber im Umfang des Filters („Alle Konten“ oder ihr Konto), holt der Client Trefferzahl und Summe neu (`RunRefreshTotals`), ohne Hinweisleiste.
- [ ] Nach Memo, Payee und ihrem Rückgängig gilt die Suche neu: Passt die Zeile nicht mehr, steht sie ausgegraut, Trefferzahl und Summe sinken, unter `Picked` verlässt sie die Auswahl. Ein Rückgängig kehrt alles um.
- [ ] Ein Übertrag (und sein Rückgängig) gilt für den Filter wie eine Kategorieänderung: Bei aktivem Chip „Ohne Kategorie“ oder Kategorie-Filter steht die Zeile danach ausgegraut. Bei Sortierung nach Kategorie erscheint die Leiste „Reihenfolge oder Treffer haben sich geändert. Neu laden“.
- [ ] Ändert ein neuer Betrag den Schlüssel bei Sortierung nach Betrag oder ein neuer Payee den Schlüssel bei Sortierung nach Payee, bleibt die Zeile an ihrem Platz, und die Leiste „Neu laden“ erscheint (`OrderStale`, ADR 0051 Punkt 7). Weitere Seiten lädt der Client erst nach „Neu laden“.
- [ ] Holt der Client eine Buchung neu (`EntryRefreshed`), gilt für Summe und Filter dasselbe wie bei einer Einzeländerung.
- [ ] Eine Buchung, die nur im Detail steht und auf keiner geladenen Seite, ändert durch keine Einzeländerung Trefferzahl, Summe, `FilteredOut` oder `LocallyRemoved` (heute bei Kategorie, Split und Flag falsch). Die nächste Seite lädt danach ohne Lücke und ohne doppelte Zeile.
- [ ] Alle Einzelwege laufen über eine gemeinsame reine Funktion (Zeile und Detail ersetzen, Summe fortschreiben, Filter, Auswahl, Sortierschlüssel). Kein Weg baut die Schritte selbst nach.

Späte Antworten:

- [ ] Jede Summenabfrage (`RunRefreshTotals`) trägt eine eigene Nummer, `TotalsRefreshed` übernimmt nur die Antwort der zuletzt gestarteten. Schreibt eine Einzeländerung Trefferzahl oder Summe fort, nachdem die Abfrage gestartet ist, gilt die Antwort als veraltet (Muster `CategoriesGeneration`, README ledger „Available frisch halten“).

Tests (reines Client-`update` unter .NET, Doktrin Punkt 1):

- [ ] Regressionstests, vor dem Fix rot, je Befund ein Kaputt-Szenario: Prüfvermerk am Detail einer nicht geladenen Buchung (Set, Retried, Rückgängig); „Geprüft“ für die Auswahl mit Chip und offenem Detail; Betrag mit Summe, Betragsfilter, Gegenbuchung und Summe der Auswahl unter `AllExcept`; Memo und Payee bei aktiver Suche; zwei Summenabfragen, deren Antworten in umgekehrter Reihenfolge kommen; Übertrag bei Chip „Ohne Kategorie“; Split mit Betrag; Sortierung nach Betrag und nach Payee; Kategorie am Detail einer nicht geladenen Buchung bei aktivem Kategorie-Filter (Trefferzahl und Versatz bleiben). Der Kommentar jedes Tests nennt den Bug.
- [ ] Intakt-Szenarien bleiben grün: Kategorie, Flag und Split an geladenen Zeilen wie heute; Prüfvermerk an einer geladenen Zeile mit und ohne Chip; Betrag ohne aktiven Filter (Summe geht mit, nichts wird ausgegraut); Memo, das weiter zur Suche passt; eine Summenabfrage ohne Konkurrenz wirkt wie heute.
- [ ] Ein Test über alle Einzelwege (Aufzählung, Vorbild `rowLockWays` in `src/Tests/LedgerRowLockWaysTests.fs`): je Weg (Kategorie, Übertrag, Split, Split mit Betrag, Flag, Memo, Betrag, Payee, Prüfvermerk, jedes Rückgängig) mal Buchung geladen oder nur im Detail mal Filter passt danach oder nicht. Nach der Antwort stimmen Detail, Summenzeile, Trefferzahl, `FilteredOut` und `Picked` mit einem Orakel überein, das die Werte unabhängig vom Code aus den Zeilen rechnet.
- [ ] Reihenfolgen später Antworten (Doktrin Punkt 20): Zwei Änderungen verschiedener Sperrgruppen an derselben Buchung (etwa Memo und Betrag) und zwei Summenabfragen, alle Antworten in jeder Reihenfolge durch das echte `update`. Das Orakel prüft den Endstand von Detail, Summe und Treffer.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes

Refinement 2026-12-05: Die fünf Befunde am Code auf `main` (8651c6d5) nachgelesen, sie gelten. Die Befunde zu den Lade-Nummern der Konten und der Übersicht (`State.fs:2035`, `Overview/State.fs:22`) sind in eine eigene Task abgespalten (siehe `blocks`/Verweis unten), weil sie einen anderen Mechanismus und andere Dateien betreffen. Keine Frage an Roman offen: README und ADRs regeln das Verhalten (Quellen am Ende).

Beim Nachlesen gefundene Nachbarwege mit derselben Lücke, sie gehören zur Task:

- N1 `applyFilterEffect` wirkt heute auch auf eine Buchung, die nur in `DetailFor` steht (Kategorie, Flag, Split über `findEntry`): `TotalCount` sinkt für eine Buchung, die vielleicht nie im Treffer war, `LocallyRemoved` steigt, der Versatz der nächsten Seite stimmt nicht mehr. Die Funktion darf nur auf Zeilen in `Entries` wirken, sonst verbreitet die Task den Fehler auf Memo, Payee und Betrag.
- N2 Übertrag (`applyTransferResult`, `State.fs:757`): weder `applyFilterEffect` noch `OrderStale`.
- N3 Split mit Betrag (`SplitsWithAmountSaved`, `State.fs:4468`): `applySplitResult` ruft `applyFilterEffect` mit dem alten Betrag, erst danach setzt `replaceEntry` den neuen; die Summe bekommt keine Differenz.
- N4 Sortierschlüssel: neuer Betrag bei `SortByAmount`, neuer Payee bei `SortByPayee` setzen kein `OrderStale`.
- N5 `EntryRefreshed` (`State.fs:4539`): nur `replaceEntry`.
- N6 `applyCategoryBatch` schreibt `DetailFor` nur für geladene Buchungen, `applyFlagBatch` immer.

Matrix heute (Detail = `DetailFor` fortgeschrieben, Summe = `TotalAmount`/`TotalCount`, Filter = `applyFilterEffect`, Sort = `OrderStale`):

| Weg | Detail | Summe | Filter | Picked | Sort |
|---|---|---|---|---|---|
| Kategorie einzeln, Rückgängig | ja | über den Filter | ja (N1) | ja | ja |
| Übertrag | ja | nein | nein (N2) | nein | nein |
| Split, Rückgängig | ja | über den Filter | ja (N1) | ja | ja |
| Split mit Betrag | ja | nein (N3) | alter Betrag | ja | nein |
| Flag einzeln, Rückgängig | ja | über den Filter | ja (N1) | ja | entfällt |
| Memo, Rückgängig | ja | nein | nein | nein | entfällt |
| Payee, Rückgängig | ja | nein | nein | nein | nein (N4) |
| Betrag, Rückgängig, Gegenbuchung | ja | nein | nein | nein | nein (N4) |
| Prüfvermerk einzeln (Set, Retried, Wisch, Rückgängig, „Passt“) | nur geladen | bei Chip, nur geladen | Chip-Logik | ja | entfällt |
| `EntryRefreshed` | ja | nein | nein (N5) | nein | nein |
| Prüfvermerk für die Auswahl | nein | ja | Chip-Logik | Auswahl endet | entfällt |
| Kategorie für die Auswahl | nur geladen (N6) | ja | ja | Auswahl endet | ja |
| Flag für die Auswahl | ja | ja | ja | über den Filter | entfällt |

Für den Worker:

- Eine reine Funktion wie `applyEntryChange (before) (after) model` übernimmt `replaceEntry`, Summen-Differenz, `applyFilterEffect` und `OrderStale` bei geändertem Schlüssel der aktiven Sortierung. `applyCategoryResult`, `applySplitResult` und `applyFlagResult` stellen auf sie um, damit N1 an einer Stelle behoben ist.
- Reihenfolge: erst die Differenz in `TotalAmount` buchen, dann `applyFilterEffect` mit dem neuen Betrag (es zieht beim Ausgrauen den neuen Betrag ab).
- Eine in YNAB gelöschte Buchung trägt 0 zur Summe bei, wie in `applyFilterEffect` und `selectionTotals`. Die Abweichung zur README (`IncludeDeleted`, gelöschte zählen mit) gibt es heute schon und gehört nicht in diese Task.
- `AllExcept`: `selectionTotals` rechnet aus `TotalAmount` minus geladene Ausnahmen, die Summe der Auswahl stimmt also, sobald `TotalAmount` stimmt. `Picked` summiert aus den Zeilen und `PickedRows`; `rememberPickedRows` muss danach laufen.
- Nicht geladene Buchungen: prüfen über `Entries`, nicht über `findEntry`. Detail und Zähler ja; Treffer, Summe, `FilteredOut`, `LocallyRemoved` nein. Im Durchgehen ist `DetailFor` die Karte; `LedgerReviewClientTests.fs` und `LedgerReviewStateTests.fs` müssen grün bleiben.
- Große Listen: keine zusätzliche Schleife über `Entries` je Einzeländerung, `rowMatchesFilters` nur für die geänderte Zeile.
- Gegenbuchung: die alte Zeile vor dem Ersetzen merken. Die Summenabfrage nur starten, wenn sie nicht geladen ist und der Filter „Alle Konten“ ist oder auf ihr Konto zeigt.
- `TotalsRefreshed`: die neue Nummer ergänzt die Bindung an `EntriesGeneration`. Der Wächter `model.OrderStale` darf der stillen Summenabfrage nach der Gegenbuchung nicht im Weg stehen. Nach der Antwort `HasMoreEntries` neu rechnen.
- Testdateien: `LedgerReviewMarkClientTests.fs`, `LedgerReviewMarkBatchClientTests.fs`, `LedgerAmountClientTests.fs`, `LedgerMemoClientTests.fs`, `LedgerPayeeClientTests.fs`, `LedgerCategoryChangeClientTests.fs`, `LedgerSplitEditorClientTests.fs`, `LedgerSortClientTests.fs`, `LedgerSelectionTests.fs`; für die Aufzählung über alle Wege eine neue Datei (etwa `LedgerEntryChangeWaysTests.fs`, in `Tests.fsproj` eintragen).
- `src/Shared` bleibt unverändert, die Fixtures in `scripts/*.test.mjs` sind nicht betroffen.
- README_DELTA ledger nötig: Bullet **Auswahl** („Fällt eine gewählte Buchung durch eine Bearbeitung aus dem Filter“ gilt für alle Einzelwege), die Summenzeile bekommt einen Satz zu Betrag und Gegenbuchung. Vorher `npm run check:readme-delta -- --bc ledger --delta <datei>`.
- Kein neues ADR. Die Task wendet ADR 0051 Punkt 7 und den Nachtrag von ADR 0055 auf Betrag, Payee, Memo und Übertrag an.

Entschieden aus den Quellen, ohne Frage an Roman:

- Das Panel bleibt nach „Geprüft“ für die Auswahl offen und zeigt „geprüft“, wie das Einzeldetail, wenn eine Zeile die Liste verlässt (ADR 0096 Punkt 2).
- Ausgegraut statt Leiste bei Filter-Nichttreffer, Leiste nur bei geändertem Sortierschlüssel (ADR 0055 Nachtrag 2026-10-24, ADR 0051 Punkt 7).
- Summe nach nicht geladener Gegenbuchung still neu holen, ohne Leiste (ADR 0055 Nachtrag: Leiste ohne Wechsel der Reihenfolge ist Lärm).
- Zähler „Zu prüfen“ für nicht geladene Buchungen nur im Umfang des Kontos (README ledger, `NeedsReviewCount`).

Läuft parallel zu ledger-rjzht (Speichern im Kassenbuch) und der abgespaltenen Task zu den Lade-Nummern: gleiche Dateien `Ledger/State.fs` und `Ledger/Types.fs`, andere Stellen, also nur mögliche Merge-Konflikte.

## Outcome

Alle Einzelwege an einer Buchung laufen im Client über die reine Funktion `applyEntryChange` in
`src/Client/Components/Ledger/State.fs`: Kategorie, Übertrag (auch zurück zur normalen Buchung), Split, Split mit
Betrag, Flag, Memo, Betrag samt Gegenbuchung, Payee, Prüfvermerk, jedes Rückgängig, die Erneut-senden-Wege und
die Neuholung (`EntryRefreshed`, `ReviewEntryRefreshed`). Die Funktion ersetzt Zeile und Detail in einer Schleife. Nur für
eine geladene Zeile bucht sie die Betragsdifferenz in `TotalAmount` (ausgegraut oder in YNAB gelöscht: 0), ruft danach
`applyFilterEffect` mit dem neuen Betrag auf und setzt `OrderStale`, wenn sich der Schlüssel der aktiven Sortierung
ändert (`sortKeyChanged`: Kategorie, Aufteilung oder Übertrag, Betrag, Payee). Eine Buchung, die nur im Detail steht,
ändert Treffer, Summe, `FilteredOut` und `LocallyRemoved` nicht mehr (N1).

- Prüfvermerk: `applyReviewMarkResult` sucht über `findEntry`. Das Detail einer nicht geladenen Buchung oder einer
  Buchung während des Ladens geht mit. Der Zähler „Zu prüfen“ folgt dann nur im Umfang des Kontos (`inAccountScope`).
  Die Chip-Logik (Zeile verlässt die Liste) bleibt für geladene Zeilen bestehen; eine dabei schon ausgegraute Zeile
  wird nicht doppelt abgezogen.
- `applyReviewMarkBatch` schreibt `DetailFor` fort, auch für eine unter `AllExcept` nie geladene Buchung.
  `applyCategoryBatch` schreibt das Detail unabhängig vom Laden fort (N6).
- Betrag: `applyAmountResult` gibt jetzt `Model * Cmd` zurück. Ist die Gegenbuchung geladen, geht sie über denselben
  Weg. Ist sie nicht geladen und im Umfang der Liste (Konto über `TransferAccountId` zu `LedgerAccountView.YnabAccountId`,
  unbekannt zählt als im Umfang), folgt `RunRefreshTotals` ohne Hinweisleiste.
- Split mit Betrag: `applySplitResult` bekommt den neuen Betrag (`amount: Money option`), damit Filter und Summe mit
  ihm rechnen (N3).
- Summenabfragen: neues Feld `TotalsGeneration` in `Model` (`Types.fs`). `startTotalsRefresh` zählt es beim Start
  weiter, `TotalsRefreshed` trägt die Nummer (`generation * totals * Result`). Der Wrapper `update` zählt weiter, sobald
  eine Nachricht `TotalCount` oder `TotalAmount` lokal ändert. Der Wächter `OrderStale` bei `TotalsRefreshed` entfällt,
  `HasMoreEntries` wird nach der Antwort neu gerechnet.

Tests: neue Datei `src/Tests/LedgerEntryChangeWaysTests.fs` (in `Tests.fsproj`).
- `entryChangeWays`: 19 Wege mal „geladen/nur im Detail“ mal „ohne Filter/Filter passt danach nicht“ (74 Fälle). Das
  Orakel rechnet Detail, Zeilen, Treffer, Summe, `FilteredOut`, `LocallyRemoved`, `Picked` und den Zähler „Zu prüfen“
  aus den erwarteten Zeilen und einer eigenen Filterregel je Fall.
- `lateAnswers`: Memo, Betrag und zwei Summenabfragen in allen 24 Reihenfolgen durch das echte `update`, mit eigenem
  Orakel.
- `regressions`: 30 Kaputt- und Intakt-Szenarien je Befund, jeder Kommentar nennt den Bug.

Gegenprobe: das alte `State.fs` von HEAD, nur um die neue Schnittstelle ergänzt (`TotalsGeneration`,
`startTotalsRefresh`, dreistelliges `TotalsRefreshed`). Darauf waren 49 der 105 neuen Tests rot, darunter alle 24
Regressionsfälle ohne die Intakt-Szenarien und die Reihenfolgen-Aufzählung. Angepasst wurden zwei bestehende Tests an die
neue Nachricht: `LedgerCategoryChangeClientTests.fs` („… nur für die zuletzt gestartete Abfrage“, statt „nur im
Stale-Zustand“) und `LedgerPageTests.fs`.

Gate: `VERIFY: PASS (dotnet 6388 grün, node 462 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`.
`npm run check:readme-delta -- --bc ledger` Exit 0, „Ganz nachlesen: keine Einträge“.

Keine Screenshots: Es ändert sich nur der angezeigte Stand (Detail, Summenzeile, Ausgrauen), kein Layout. Die Tests unter
.NET belegen das Verhalten.

Vom Worker entschieden:
- Rückgängig nach dem Ausgrauen: vorher hat Kategorie/Flag eine Zeile unter `Picked` nicht wieder gewählt, nachher gilt
  dasselbe für alle Wege. Ausgrauen, Treffer und Summe gehen zurück, das Häkchen kommt nicht zurück. Grund: so steht es
  im bestehenden `applyFilterEffect`, und eine Sammelaktion soll keine Buchung treffen, die der Nutzer nicht sieht.
- Gegenbuchung nicht geladen, ihr Konto unbekannt (keine Kontenliste): Der Client holt die Summe trotzdem neu. Grund: eine
  überflüssige stille Abfrage schadet nicht, eine fehlende lässt die Summe falsch stehen.
- Sortierschlüssel nach Kategorie umfasst jetzt auch den Wechsel zum Übertrag (`IsTransfer`).
- Summenabfrage nach einer nicht geladenen Gegenbuchung: wird sie durch eine spätere Einzeländerung alt, bleibt die
  Summe ohne die Gegenbuchung, bis neu geladen wird (Regel der Task: lokale Fortschreibung macht die Antwort alt).

Für die Kann-Sammlung:
- `HasMoreEntries` wird in `applyReviewMarkResult` (ohne `FilteredOut`) und `applyFilterEffect` (mit) verschieden
  gerechnet.
- `ReviewConfirmedNew` (Duplikat bestätigen) ersetzt die Zeile weiter direkt über `replaceEntry`. Der Weg ändert keine
  gefilterten Felder, gehört aber nicht zu den Einzelwegen dieser Task.
