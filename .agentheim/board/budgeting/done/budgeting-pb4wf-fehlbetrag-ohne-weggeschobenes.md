---
id: budgeting-pb4wf
title: "Fehlbetrag ohne Weggeschobenes: Geld, das Roman aus einer Kategorie in eine andere verschiebt, erhöht bei Monatlich und Wöchentlich den Fehlbetrag nicht"
status: done
type: feature
context: budgeting
created: 2026-12-01
completed: 2026-12-01
depends_on: []
blocks: []
tags: [targets, fehlbetrag, verschieben]
related_adrs: [0084]
related_research: []
prior_art: [budgeting-hbhzf, budgeting-v7kfw, budgeting-afd8h, budgeting-dgrp7, budgeting-y1kkr]
---

## Why
Roman hat im November 606,75 € von „Beate“ (Rücklagen, Target 60 €/Monat) in eine andere Kategorie
verschoben. Zugewiesen steht danach bei −606,75 €, und BB zeigt „fehlt 666,75 €“, weil die Formel
Monatlich `Target − Zugewiesen` rechnet (`Domain.underfunded`, `MonthlyRule`, `src/Server/Budgeting/Domain.fs:579`).
Das entspricht YNABs Verhalten, passt aber nicht zu Romans Lesart: Das Target heißt „jeden Monat 60 € dazu“.
Verschobenes Geld ist verwendet wie eine Ausgabe, und eine Ausgabe erhöht den Fehlbetrag auch nicht. Targets
anwenden würde heute 666,75 € aus Zu verteilen zurück zu Beate legen und die Verschiebung fast ganz rückgängig
machen.

Entscheidung von Roman (2026-12-01): Weggeschobenes zählt bei Monatlich und Wöchentlich nicht, BB weicht hier
bewusst von YNAB ab. Abgeben an Zu verteilen zählt weiter wie heute. Festgehalten als Nachtrag 2026-12-01 zu
ADR 0084 Punkt 7.

## What
- **Weggeschoben** je Monat und Kategorie: Summe der Beträge aus `MoneyMoved` mit der Kategorie als Quelle minus
  Summe mit der Kategorie als Ziel, nur Verschiebungen zwischen zwei Kategorien im Monats-Stream ab der Übernahme.
  Gezählt wird `max 0` davon.
- `AssignmentState` (`src/Server/Budgeting/Domain.fs:66-74`) bekommt `MovedAway: int64` (Soll-Seite, netto, mit
  Vorzeichen) und `ConfirmedMovedAway: int64` (bestätigt). `unassigned` (`:77`) setzt beide auf 0. Invariante wie
  beim Soll: `MovedAway` ungleich `ConfirmedMovedAway` nur mit offener Rückschreibung.
- Die Faltung (`Assignments.applyEvent`, `src/Server/Budgeting/Assignments.fs:42-82`) führt die beiden Felder:
  - `BudgetTakenOverFromYnab`: beide 0.
  - `MoneyMoved`: Quelle `MovedAway + Amount`, Ziel `MovedAway − Amount`; Soll und Open wie heute.
  - `AssignmentChangedInBb`, `TargetsApplied`: unverändert.
  - `AssignmentWrittenBackToYnab`, nur wenn Open passt: `ConfirmedMovedAway := MovedAway`.
  - `AssignmentWriteBackWithdrawn`, nur wenn Open passt: `MovedAway := ConfirmedMovedAway`.
  - `AssignmentChangeObservedInYnab`: `MovedAway := ConfirmedMovedAway`, `ConfirmedMovedAway` bleibt. Der Fall
    baut heute einen frischen Record (`:66`) und muss auf `update ... (fun s -> { s with ... })` umgestellt werden,
    sonst ginge `ConfirmedMovedAway` verloren.
  - Alle übrigen Ereignisse: nichts.
- `Domain.underfunded` bekommt den Parameter `movedAway: Money` direkt nach `assigned`. Bei `MonthlyRule`:
  `Betrag − (Zugewiesen + max 0 movedAway)`. Bei `WeeklyRule`: `Anzahl Wochentag × Betrag − (Zugewiesen + max 0
  movedAway)`. Mit Fälligkeit, Auffüllen bis und Zielstand rechnen unverändert mit Zugewiesen. Ergebnis wie heute
  nicht unter 0.
- `toBudgetCategory` (`Domain.fs:631-673`) gibt `euroOfMilliunits state.MovedAway` hinein, ohne Faltung (`None`) 0.
  Damit gilt die Regel überall, wo der Fehlbetrag gilt: Fehlt, Frei, Angepinnt, Leiste Monatserster, Vorschau und
  Targets anwenden. Keine Signatur von `toBudgetMonthWith` ändert sich, alle drei Aufrufer
  (`QueryHandlers.fs:144`, `CommandHandlers.fs:514`, `CommandHandlers.fs:586`) übergeben die Faltung schon.
- README `budgeting` (als README_DELTA): neuer Begriff **Weggeschoben** nach **Fehlbetrag**, Eintrag **Fehlbetrag**
  um die Regel ergänzen, im Eintrag **Targets anwenden** „BBs Fehlbetrag wie YNABs "Underfunded"“ durch „BBs
  **Fehlbetrag**“ ersetzen. Vorschlag für den Wortlaut unter Notes.
- ADR 0084 hat den Nachtrag schon (beim Verfeinern geschrieben). Der Worker meldet kein weiteres ADR.

## Acceptance criteria
- [ ] GIVEN Beate mit Target Monatlich 60 €, Übernahme mit Zugewiesen 0, WHEN ein `MoneyMoved` 606,75 € von Beate
      in eine andere Kategorie folgt, THEN ergibt `foldMonth` und `toBudgetMonthWith` für Beate Zugewiesen
      −606,75 € und Fehlbetrag 60 € (heute 666,75 €). Regressionstest, vor dem Fix rot, Kommentar nennt
      budgeting-pb4wf.
- [ ] GIVEN derselbe Monat, WHEN `planTargetApplication` plant, THEN steht Beate mit altem Zugewiesen −606,75 € und
      neuem −546,75 € in der Vorschau (60 €, nicht 666,75 €).
- [ ] GIVEN 60 € zugewiesen, WHEN 666,75 € weggeschoben werden, THEN ist der Fehlbetrag 0.
- [ ] GIVEN Roman schiebt 100 € weg und mit Rückgängig (Verschiebung, ein `MoneyMoved` in Gegenrichtung) zurück,
      THEN ist der Fehlbetrag wie ohne beide Verschiebungen.
- [ ] GIVEN Target Monatlich 60 €, WHEN 50 € in die Kategorie verschoben werden, THEN fehlen 10 € (wie heute).
- [ ] GIVEN Target Monatlich 60 € und 60 € zugewiesen, WHEN Roman 100 € an Zu verteilen abgibt
      (`AssignmentChangedInBb`), THEN fehlen 100 € (wie heute).
- [ ] Wöchentlich verhält sich wie Monatlich: Anzahl Wochentag × Betrag − (Zugewiesen + Weggeschoben), nicht unter 0.
- [ ] Mit Fälligkeit, Auffüllen bis und Zielstand: je Art ein Fall in `underfunded`, in dem ein Weggeschoben über 0
      das Ergebnis nicht ändert.
- [ ] Faltung, je ein reiner Test in `src/Tests/BudgetAssignmentsTests.fs`:
      - GIVEN eine Verschiebung mit offener Rückschreibung, WHEN `AssignmentWriteBackWithdrawn` für sie folgt,
        THEN ist Weggeschoben von Quelle und Ziel wieder der bestätigte Wert.
      - GIVEN eine Verschiebung, auf die eine Zuweisung derselben Kategorie folgt (Zurückziehen der Verschiebung
        im selben Append), THEN zählt die Verschiebung weiter.
      - GIVEN eine geschriebene Verschiebung, WHEN YNAB die Kategorie danach ändert
        (`AssignmentChangeObservedInYnab`), THEN zählt die Verschiebung weiter.
      - GIVEN eine offene Verschiebung, WHEN die Echo-Regel eine Beobachtung samt
        `AssignmentWriteBackSupersededInYnab` anhängt, THEN zählt sie nicht.
      - GIVEN eine fehlgeschlagene Rückschreibung (`AssignmentWriteBackFailed`), THEN zählt die Verschiebung.
- [ ] Handler-Ebene (Vorbild `FakeYnab` und `moveMoneyWith` in `src/Tests/BudgetLeadTests.fs`): GIVEN Beate wie
      oben, eine Verschiebung über `moveMoneyWith` festgehalten und geschrieben, WHEN `previewWithLedger` und danach
      `applyWithLedger` mit genau dieser Vorschau laufen, THEN zeigt die Vorschau 60 € für Beate, und Anwenden endet
      mit `Applied` (nicht `PreviewChanged`) und schreibt −546,75 €.
- [ ] README-Delta besteht `npm run check:readme-delta`; `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- **Abgeben an Zu verteilen** ist in BB ein `AssignmentChangedInBb` (Fehlbetrag-Knopf, Zuweisen, Ausgleichen,
  Zurücknehmen) und zählt weiter wie heute. Grund: Wer zu viel zugewiesen hat und zurückgibt, hat das Target in
  diesem Monat nicht erfüllt. Anders gewünscht ist eine eigene Task.
- **Nur BB-Verschiebungen zählen.** Eine Verschiebung direkt in YNAB sind zwei Beobachtungen ohne Herkunft. Vor
  der Übernahme eines Monats liegt alles in YNABs Zugewiesen und zählt nicht.
- **Ein anderer Monat** zählt nicht, weil jeder Monat seinen eigenen Stream hat (`MonthStream`). Dafür gibt es
  keinen eigenen Test, er bliebe auch ohne den Fix grün.
- **YNAB** zeigt für dieselbe Kategorie weiter den alten Fehlbetrag. Das ist gewollt, BB führt (ADR 0084).
  „Target nach YNAB“ vergleicht nur Art, Rhythmus, Wochentag und Tag (`goalGaps`), dort entsteht keine Lücke.
- **Mit Fälligkeit** bleibt draußen. Dort verteilt sich der Betrag auf Monate bis zur Fälligkeit, und ob
  Weggeschobenes wie eine Ausgabe der Periode zählt, hat Roman nicht entschieden. Auffüllen bis und Zielstand
  messen einen Bestand, Wegschieben senkt ihn wirklich.
- **Keine Kappung** außer `max 0` auf das netto Weggeschobene. `Zugewiesen + max 0 Weggeschoben` ist die Summe
  der Zuweisungen ohne Verschiebungen, unabhängig von der Reihenfolge.
- **Vorschau vor dem Deploy:** Eine Vorschau, die vor dem Deploy geöffnet und danach angewendet wird, bekommt
  einmal „Stand hat sich geändert“. Das ist hingenommen.
- **Fallen:**
  - Kein neues Feld in `src/Shared`: `AssignmentState` ist server-only, `BudgetCategory.Underfunded` gibt es
    schon. Keine Fixture in `scripts/*.test.mjs` betroffen.
  - Keine Persistenz und kein Dapper: die Faltung läuft im Speicher über die gespeicherten Ereignisse.
    `MoneyMove.Amount` steht schon in der Payload, kein neuer Ereignistyp, keine neue Schema-Version.
  - Record-Literale von `AssignmentState` brechen beim Bauen: `Assignments.fs:48` und `:66`, `Domain.fs:77`,
    `src/Tests/BudgetAssignmentsTests.fs:55`, `src/Tests/UnderfundedTests.fs:388`,
    `src/Tests/YnabMonthSnapshotTests.fs:35`. Aufrufe von `underfunded` mit neuem Parameter:
    `src/Tests/UnderfundedTests.fs:30` und `:34`, `src/Tests/TargetChangeTests.fs:129` und `:134`. Das Orakel
    in `src/Tests/BudgetLeadTests.fs` (um `:161`) prüfen, falls es ganze `AssignmentState` vergleicht.
  - Die Echo-Regel (`Assignments.echoOf`) und `derivedToBeBudgeted` bleiben unverändert, sie lesen nur Soll und
    bestätigten Stand.
  - Testebenen nach der Doktrin: Formel und Faltung pur, die Zeile über `toBudgetMonthWith` pur, Vorschau und
    Anwenden ein Handler-Test mit eigener Aussage (beide Wege falten aus der Datenbank gleich). Kein Browser-Test.
  - Reihenfolge: zuerst den Regressionstest (Faltung plus `toBudgetMonthWith`, Beate) schreiben und rot sehen,
    dann Felder und Faltung, dann `underfunded`, dann die übrigen Tests.
  - README-Delta: Prüfung 7 sucht Begriffe in Backticks aus ersetzten Bullets. Beim Eintrag **Fehlbetrag**
    `Domain.underfunded` und `Domain.toBudgetMonthWith` im neuen Text behalten. Jeden Eintrag der Liste „ganz
    nachlesen“ im OUTCOME mit „passt“ oder „nachgezogen“ nennen. Auch **Offene Rückschreibung** sagt
    „zurückgezogen fällt das Soll auf den bestätigten Stand“: Weggeschoben folgt, das steht im neuen Eintrag.
- **Vorschlag README, neuer Eintrag nach Fehlbetrag:** „**Weggeschoben** (budgeting-pb4wf, ADR 0084 Punkt 7
  Nachtrag 2026-12-01): was Roman in BB im Monat aus einer Kategorie in andere Kategorien verschoben hat, netto:
  Beträge aus `MoneyMoved` mit der Kategorie als Quelle minus die mit ihr als Ziel, gezählt nicht unter 0. Abgeben
  an Zu verteilen ist eine Zuweisung und zählt nicht, eine Verschiebung direkt in YNAB (zwei Beobachtungen) auch
  nicht. BB faltet es mit dem Soll (`AssignmentState.MovedAway`, bestätigt `ConfirmedMovedAway`): ab der Übernahme
  0, eine zurückgezogene Verschiebung zählt nicht mehr, eine in YNAB ersetzte auch nicht, eine bestätigte zählt
  auch nach einer späteren Beobachtung derselben Kategorie weiter. Rückgängig (Verschiebung) hebt sich netto auf.
  Wirkt nur im Fehlbetrag bei Monatlich und Wöchentlich.“
- **Vorschlag README, Zusatz im Eintrag Fehlbetrag** nach der Liste der Formeln: „Bei Monatlich und Wöchentlich
  zählt zum Zugewiesen das **Weggeschoben** des Monats (budgeting-pb4wf): Geld, das Roman in eine andere Kategorie
  verschiebt, erhöht den Fehlbetrag nicht. Hier weicht BB bewusst von YNAB ab (ADR 0084 Punkt 7, Nachtrag
  2026-12-01).“
- **Nach dem Deploy prüft der Conductor mit Roman** im Tab Historie von Beate, ob die 606,75 € als Verschieben mit
  Kürzel „BB“ stehen. Steht dort „YNAB“ (Verschiebung direkt in YNAB), wirkt der Fix für genau diesen Fall nicht.
  Das ist dann die Regel „nur BB-Verschiebungen zählen“, kein Fehler.

## Outcome

Weggeschobenes erhöht bei Monatlich und Wöchentlich den Fehlbetrag nicht mehr (ADR 0084 Punkt 7, Nachtrag 2026-12-01).

- `AssignmentState` hat `MovedAway` (Soll-Seite, netto, mit Vorzeichen) und `ConfirmedMovedAway`; `unassigned` setzt beide auf 0 (`src/Server/Budgeting/Domain.fs`).
- Die Faltung (`Assignments.applyEvent`, `src/Server/Budgeting/Assignments.fs`): Übernahme 0, `MoneyMoved` Quelle plus, Ziel minus Betrag; geschrieben bestätigt den Wert, zurückgezogen fällt er auf den bestätigten; eine Beobachtung in YNAB setzt `MovedAway` auf `ConfirmedMovedAway` und baut den Record jetzt über `update`, damit der bestätigte Wert erhalten bleibt.
- `Domain.underfunded` hat den Parameter `movedAway` nach `assigned`; Monatlich und Wöchentlich rechnen mit `Zugewiesen + max 0 movedAway`, die übrigen Arten unverändert. `toBudgetCategory` gibt das Weggeschoben der Faltung hinein, ohne Faltung 0. Keine Signatur von `toBudgetMonthWith` geändert, kein Feld in `src/Shared`.
- Tests: Regressionstest Beate (vor dem Fix rot, 666,75 € statt 60 €) und Vorschau in `src/Tests/BudgetAssignmentsTests.fs` (Liste „Weggeschoben (pb4wf)“, dazu 0 bei 666,75 € weg, Rückgängig netto 0, 50 € herein, Abgeben an Zu verteilen, fünf Faltungsfälle); Formel je Art in `src/Tests/UnderfundedTests.fs` (Liste „Weggeschoben“); Handler-Test Vorschau plus Anwenden endet mit `Applied` und schreibt −546,75 € in `src/Tests/BudgetLeadTests.fs`. Der bestehende Test „Verschieben wirkt je Seite“ erwartet jetzt auch `MovedAway`.
- Nebenbei, ohne Bezug zur Task: zwei Tests in `src/Tests/LedgerReviewClientTests.fs` („die Kategorie auf der Karte meldet Name und Verfügbares“, „Kategorie auf der Karte: Feld leuchtet …“) waren seit dem 1. Dezember rot, auch auf dem Build von `main` vom 30.11. Ursache: die Karte trug ein festes Novemberdatum, `shiftAvailable` verschiebt Verfügbares nur im laufenden Monat. Die beiden Tests nehmen jetzt `cardBThisMonth` mit `DateTime.Today`. Reiner Testfix, nötig für das Gate.
- README-Delta: `npm run check:readme-delta` Exit 0, kein `--keep`. Liste „ganz nachlesen“: keine Einträge. **Offene Rückschreibung** (zurückgezogen fällt das Soll auf den bestätigten Stand) passt, der neue Eintrag **Weggeschoben** nennt, dass Weggeschoben dem folgt.
- Gate: `./verify.sh` endet mit `VERIFY: PASS` (dotnet 5715 grün, node 360 grün).
- Zeile für „Kann-Sammlung budgeting“: weitere Client-Tests mit festem Datum gegen `DateTime.Today` prüfen (dieselbe Falle wie in `LedgerReviewClientTests`), etwa eine geteilte Uhr für die Client-Logik.