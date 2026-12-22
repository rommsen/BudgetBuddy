---
id: ledger-k4d2r
title: "„Alle im Budget“: Liste und Monatssummen nur aus Konten im Budget"
status: done
type: feature
context: ledger
created: 2026-12-21
completed:
depends_on: [ledger-qj7tk, ledger-hhgab]
blocks: []
tags: [kassenbuch, depot]
related_adrs: [0117]
related_research: []
prior_art: [ledger-qj7tk]
---

## Why
Seit ledger-qj7tk heißt die Gesamtsicht „Alle im Budget“, und ihr Stand summiert nur die Konten im Budget. Die
Buchungsliste, die Trefferzahl und die Kacheln „Eingänge/Ausgaben im <Monat>“ dieser Sicht kommen aber weiter aus allen
Konten (`AccountId = None`), auch aus dem Direkt-Depot außerhalb des Budgets. Name und Inhalt passen nicht zusammen.

## What
Entscheidung Roman 2026-12-21: „Alle im Budget“ listet und summiert nur Buchungen auf Konten im Budget. Konten
außerhalb erreicht Roman einzeln unter „Vermögen“ in der Seitenleiste. Eine eigene Sicht „Alle Konten“ gibt es nicht.

Die Seitenanfrage (`LedgerEntryPageQuery`) und die Monatsanfrage (`LedgerMonthFlowQuery`) bekommen einen
ausdrücklichen Umfang „nur im Budget“. Ein fehlendes Konto bedeutet nicht still „nur im Budget“: Übersicht
(`src/Client/Components/Overview/State.fs`) und Reports (`src/Client/Components/Reports/State.fs`) fragen ebenfalls
ohne Konto ab und behalten ihr Verhalten. Ein alter Client ohne das Feld (Null) gilt als „alle Konten“ wie heute (Muster
`AmountDirection.orDefault`). Der Filter gilt in `entryFilterOfPageQuery`, also gleich für Liste, Payee-Vorschläge und
die Auflösung einer Auswahl `AllExcept` im Stapel-Befehl (ledger-nhwrt): alle drei meinen dieselben Treffer.

Der Filter „Ohne Kategorie“ und seine Anzahl zählen heute auch Buchungen auf Konten außerhalb des Budgets
(`withoutCategoryClause` und `countWithoutCategoryEntries` in `src/Server/Ledger/Persistence.fs`, `rowMatchesFilters` im
Client). Seit ledger-hhgab zeigen diese Zeilen „außerhalb des Budgets“, jede Bewertung des Depots bliebe trotzdem ein
Treffer. Solche Buchungen sind kein offener Fall (ADR 0117), also nehmen Filter und Anzahl sie überall aus, auch am
einzelnen Konto außerhalb.

Nicht Teil dieser Task: Zähler und Warteschlange „zu prüfen“ (`NeedsReviewCount`, `getReviewQueue`) und die Übersicht.

## Acceptance criteria
- [ ] `LedgerEntryPageQuery` und `LedgerMonthFlowQuery` tragen den Umfang „nur Konten im Budget“; Null von einem alten
      Client gilt als alle Konten. Fable.Remoting-Fixtures in `scripts/*.test.mjs` im selben Schritt mitgezogen.
- [ ] Server: mit dem Umfang liefern `getLedgerEntriesPage` (Buchungen und Trefferzahl), `getLedgerPayeeSuggestions`
      und `getLedgerMonthFlow` nur Buchungen auf Konten im Budget; ein Konto ohne Zeile in `ledger_accounts` zählt wie
      eines im Budget (README **Konto**). Tests über die Persistenz mit einem Konto im Budget und einem außerhalb.
- [ ] Eine Auswahl `AllExcept` in „Alle im Budget“ löst im Stapel-Befehl nur Buchungen auf Konten im Budget auf; Test.
- [ ] Der Client setzt den Umfang in der Gesamtsicht „Alle im Budget“ für Liste, Nachladen, Payee-Vorschläge und die
      Kacheln „Eingänge/Ausgaben“; mit gewähltem Konto (auch außerhalb) gilt wie heute nur dieses Konto. Test der
      Anfrage im Client (reine Funktion).
- [ ] Der Filter „Ohne Kategorie“ und seine Anzahl enthalten keine Buchung auf einem Konto außerhalb des Budgets, auf dem
      Server und in `rowMatchesFilters` gleich; Regressionstest vor dem Fix rot. Buchungen im Budget bleiben Treffer.
- [ ] Übersicht und Reports schicken den Umfang nicht und zeigen dieselben Zahlen wie vorher (Ausnahme:
      „ohne Kategorie“ ohne Buchungen auf Konten außerhalb); bestehende Tests grün.
- [ ] README ledger: die Bullets zur Gesamtsicht und zum Monatsfluss beschreiben Liste, Trefferzahl und Summen nur aus
      Konten im Budget.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Folgt ledger-hhgab, weil beide `View.fs`, `State.fs` und die README ledger ändern. Unbewertete oder neue Buchungen
außerhalb (Bewertungen des Depots) bleiben über das Konto unter „Vermögen“ sichtbar.

## Outcome

„Alle im Budget“ zeigt nur noch Buchungen auf Konten im Budget. `./verify.sh` endet mit `VERIFY: PASS` (6793 .NET-Tests,
542 Tests in `test:scripts`). Die Sweeps habe ich nicht laufen lassen.

**Umfang.** Neuer Typ `LedgerAccountScope` (`EveryAccount | OnlyBudgetAccounts`, `src/Shared/Domain.fs`) als Feld `Scope`
in `LedgerEntryPageQuery`, `LedgerPayeeSuggestionQuery` und `LedgerMonthFlowQuery`. Null von einem alten Client gilt als
`EveryAccount` (`LedgerAccountScope.orDefault`).

**Server.** `buildFilterClause` (`src/Server/Ledger/Persistence.fs`) wertet den Umfang aus, damit gilt er für Liste,
Payee-Vorschläge und `AllExcept`. `loadEntriesBetween` bekommt ihn für die Monatssummen. Ein Konto ohne Zeile in
`ledger_accounts` zählt wie eines im Budget. „Ohne Kategorie“ nimmt Konten außerhalb in jedem Umfang aus.

**Felder von `getLedgerEntriesPage`:** Buchungen, `TotalCount`, `TotalAmount`, `DeletedCount` und `AskLenaCount` folgen dem
Umfang. `WithoutCategoryCount` zählt in jedem Umfang nur Konten im Budget. `NeedsReviewCount` zählt weiter alle Konten
(laut Task nicht Teil).

**Client.** `accountScopeOf` setzt den Umfang für Seite, Nachladen, Summen-Abfrage, Auswahl und Kacheln. `rowMatchesFilters`
kennt die Budget-Achse. Eine neue Buchung kommt nur über das Nachladen vom Server in die Liste, eine auf dem Depot also nicht.

**Rot vor dem Fix.** Tests in `src/Tests/LedgerBudgetScopeTests.fs`, zuerst nur mit den Typen und Signaturen gebaut: 14 von 18
rot, danach alle grün (der 19. Test, die Übersicht fragt ohne Umfang, kam später dazu und war nie rot). Zum Bug:
„„Ohne Kategorie“ trifft keine Buchung auf einem Konto außerhalb, in jedem Umfang und am Konto selbst“, „Die Anzahl „Ohne
Kategorie“ steigt mit einer Buchung im Budget, nicht mit einer außerhalb“ und „„Ohne Kategorie“ passt nie zu einer Buchung
außerhalb, zu einer im Budget weiter“. Vorab grün waren die Fälle, die gleich bleiben (alle Konten und alter Client,
gewähltes Konto, Sprung im Budget, Payees im Durchgehen).

**Übersicht und Reports** schicken `EveryAccount`, je mit Test.

**Fixtures.** Keine Playwright-Fixture baut eine Anfrage selbst. Nachgezogen sind `scripts/depot-fixture.mjs` (Antwort nach
`Scope`) und das Messskript `scripts/measure-ledger-sort.fsx`, das eine Seitenanfrage baut (nicht ausgeführt).

**Bilder** in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-k4d2r-shots/`, Daten erfunden:
`handy-alle-im-budget.png`, `handy-direkt-depot.png` (412 px), `pc-alle-im-budget.png`, `pc-direkt-depot.png`,
`pc-alle-im-budget-ohne-kategorie-leer.png`, `pc-direkt-depot-ohne-kategorie-leer.png` (1440 px). Den Umfang der Anfragen
habe ich dort im Browser mitgelesen.

### Entscheidungen
- **Sprung zu einer Buchung außerhalb aus „Alle im Budget“:** vorher blieb die Sicht, jetzt wechselt sie auf das Konto der
  Buchung, auch wenn die Buchung vor der Kontenliste ankommt. Grund: sonst fehlte die Zeile in der Liste. Das gilt auch am PC
  nach „Buchung anlegen“ auf dem Depot. Die gemerkte Sicht bleibt. Bei jedem solchen Wechsel laden jetzt auch die
  Monatssummen neu, vorher standen dort die des alten Kontos.
- **Zahl an „Lena“:** vorher alle Konten, in „Alle im Budget“ jetzt nur Konten im Budget. Grund: Chip und Liste passen zusammen.
- **Payee-Auswahl im Detail:** in „Alle im Budget“ nur Payees aus Konten im Budget, mit gewähltem Konto und im Durchgehen wie
  bisher alle. Wechselt der Umfang, lädt die Auswahl beim nächsten Öffnen neu.
- **Texte der leeren Liste:** „In allen Konten …“ heißt „In allen Konten im Budget …“ („Alles geprüft“, „Alles kategorisiert“),
  die Summenzeile am PC nennt „alle Konten im Budget“. Grund: die alten Sätze stimmten nicht mehr.
- **„Ohne Kategorie“ an einem Konto außerhalb:** vorher „In <Konto> hat jede Buchung eine Kategorie.“, jetzt „Nichts zu
  kategorisieren“ mit „<Konto> steht außerhalb des Budgets, dort hat keine Buchung eine Kategorie.“ Grund: der alte Satz
  wäre dort immer erschienen und falsch.

### Kann-Sammlung ledger
- „Rückfragen an Lena offen“ in der Übersicht zählt alle Konten, der Klick öffnet „Alle im Budget“. Eine Rückfrage auf dem Depot
  fehlt dann in der Liste.
- Der Chip „Zu prüfen“ zählt in „Alle im Budget“ alle Konten, die Liste nur die im Budget. Bewertungen entstehen geprüft,
  betroffen ist nur eine von Hand erfasste oder auf ungeprüft gesetzte Buchung außerhalb.

- Selten: Kommt nach einem Sprung zu einer Buchung außerhalb ein Abruf dazwischen, während die Konten laden, nimmt
  `AccountsRefreshed` in `State.fs` die Abkürzung ohne `filterForEntry`; die Sicht bleibt „Alle im Budget“, das Detail ist
  offen, die Zeile fehlt.

### README
Der Diff ändert in budgeting und factsheets nur Kommentare und die Abfrage der Reports, ihre READMEs nannten aber den Sprung ins
Kassenbuch „über alle Konten“. Weitere Deltas, je Exit 0:
`/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-k4d2r.delta-budgeting.iter-1.json` und
`/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-k4d2r.delta-factsheets.iter-1.json`.
Ledger: `check:readme-delta` mit `--hand` endet mit Exit 0, 17 Paare. „Ganz nachlesen“ ist bei allen drei leer.

- ALT: Konto (optional, `None` heißt alle Konten) plus Seitenzeiger
  NEU: Konto (optional, `None` heißt die Konten aus `Scope`: alle oder nur die im Budget, **Gesamtsicht**) plus Seitenzeiger
- ALT: die Payee-Auswahl im Detail auf (**Payee ändern**, `payeeChoicesQuery`).
  NEU: die Payee-Auswahl im Detail auf (**Payee ändern**, `payeeChoicesQuery` mit dem Umfang aus `payeeChoicesScope`).
- ALT: gebündelt in `Ledger.Persistence.EntryFilter`/`buildFilterClause`.
  NEU: gebündelt in `Ledger.Persistence.EntryFilter`/`buildFilterClause`; der Umfang `Scope` (**Gesamtsicht**) steht im selben `EntryFilter` und wirkt auf dieselben Lesewege.
- ALT: Filter und Anzahl sehen die Budget-Achse nicht: eine Buchung ohne Ziel auf einem Konto außerhalb des Budgets ist ein Treffer, ihre Zeile zeigt „außerhalb des Budgets“ (ledger-hhgab).
  NEU: Eine Buchung auf einem Konto außerhalb des Budgets trifft „Ohne Kategorie“ nie und zählt nicht in der Anzahl, in jedem Umfang und auch am Konto selbst, weil dort keine Kategorie hingehört (ADR 0117, ledger-k4d2r; Server `buildFilterClause`, Client `rowMatchesFilters`).
- ALT: `countWithoutCategoryEntries`: Konto oder alle, ohne gelöschte,
  NEU: `countWithoutCategoryEntries`: Konto oder alle im Budget, ohne gelöschte,
- ALT: Suche, Betrag, Richtung). Ist die Liste leer und nur ein Chip aktiv, steht dort Alles geprüft bzw. Alles kategorisiert, als
  NEU: Suche, Betrag, Richtung; die Gesamtsicht heißt dort „alle Konten im Budget“). Ist die Liste leer und nur ein Chip aktiv, steht dort Alles geprüft bzw. Alles kategorisiert, in der Gesamtsicht mit „In allen Konten im Budget …“, bei „Ohne Kategorie“ an einem Konto außerhalb des Budgets stattdessen „Nichts zu kategorisieren“ mit „<Konto> steht außerhalb des Budgets, dort hat keine Buchung eine Kategorie.“ (`allCategorizedTexts`, ledger-k4d2r), als
- ALT: „Alles geprüft“ und „Alles kategorisiert“ ohne Aktion.
  NEU: „Alles geprüft“, „Alles kategorisiert“ und „Nichts zu kategorisieren“ ohne Aktion.
- ALT: Und-Verknüpfung mit den übrigen Filtern, n unabhängig vom Chip.
  NEU: Und-Verknüpfung mit den übrigen Filtern, n unabhängig vom Chip und in „Alle im Budget“ nur aus Konten im Budget (`countAskLenaEntries`, ledger-k4d2r).
- ALT: 4 das Kassenbuch über alle Konten mit Filter Lena (`PresetQuickFilter`)
  NEU: 4 das Kassenbuch in „Alle im Budget“ mit Filter Lena (`PresetQuickFilter`; die Übersicht zählt über alle Konten, die Liste zeigt nur die im Budget, ledger-k4d2r)
- ALT: darunter die Payees des ganzen Kassenbuchs (`getLedgerPayeeSuggestions` ohne Filter, häufigste zuerst)
  NEU: darunter in „Alle im Budget“ die Payees der Konten im Budget, bei einem gewählten Konto und im Durchgehen die des ganzen Kassenbuchs (`getLedgerPayeeSuggestions` ohne Filter, häufigste zuerst; `payeeChoicesScope`, ein anderer Umfang lädt beim nächsten Öffnen neu, ledger-k4d2r)
- ALT: eines Kontos oder (`AccountId = None`) aller Konten in einem Kalendermonat
  NEU: eines Kontos oder (`AccountId = None`) der Konten aus `Scope`, in „Alle im Budget“ nur der Konten im Budget (ledger-k4d2r), in einem Kalendermonat
- ALT: (`LedgerMonthFlowQuery` mit Konto und Monat „YYYY-MM-01“
  NEU: (`LedgerMonthFlowQuery` mit Konto, `Scope` und Monat „YYYY-MM-01“
- ALT: `Ledger.QueryHandlers.ledgerMonthFlow` prüft
  NEU: `Ledger.QueryHandlers.getLedgerMonthFlow` prüft
- ALT: über `LoadMonthFlow` für das gewählte Konto und den laufenden
  NEU: über `LoadMonthFlow` für das gewählte Konto oder „Alle im Budget“ und den laufenden
- ALT: beim Kontowechsel (`SelectFilter`) und wenn die Konten
  NEU: beim Kontowechsel (`SelectFilter`), beim Sprung zu einer Buchung, der das Konto wechselt (`RouteEntryLoaded`), und wenn die Konten
- ALT: oder `BatchAllExcept` mit Treffer-Anfrage und Ausnahmen, auch nie geladene Buchungen).
  NEU: oder `BatchAllExcept` mit Treffer-Anfrage und Ausnahmen, auch nie geladene Buchungen; in „Alle im Budget“ nur Buchungen auf Konten im Budget, weil die Anfrage `Scope` trägt, ledger-k4d2r).
- ALT: Der Konto-Filter bleibt bei „Alle im Budget“ und beim eigenen Konto, sonst springt er auf das Konto der Buchung;
  NEU: Der Konto-Filter bleibt beim eigenen Konto und bei „Alle im Budget“, wenn die Buchung auf einem Konto im Budget steht, sonst springt er auf das Konto der Buchung, auch aus „Alle im Budget“ auf ein Konto außerhalb (`filterForEntry`, ledger-k4d2r; kommt die Buchung vor der Kontenliste, wechselt er mit ihr);
- ALT: ihre Liste zeigt weiter die Buchungen aller Konten.
  NEU: ihre Liste zeigt seit ledger-k4d2r nur Buchungen auf Konten im Budget (**Gesamtsicht**).
- ALT: Kassenbuch zeigt Buchungen und Stände pro Konto und in der Gesamtsicht, auch für Konten,
  NEU: Kassenbuch zeigt Buchungen und Stände pro Konto und, für Konten im Budget, in der Gesamtsicht, auch für Konten,
