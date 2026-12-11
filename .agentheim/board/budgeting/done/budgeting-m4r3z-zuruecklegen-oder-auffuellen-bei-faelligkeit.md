---
id: budgeting-m4r3z
title: "Target mit Fälligkeit: „Zurücklegen“ oder „Auffüllen bis“ in BB wählbar, und der Fehlbetrag rechnet nach dieser Wahl"
status: done
type: bug
context: budgeting
created: 2026-12-11
completed:
depends_on: [design-system-001-styleguide]
blocks: []
tags: [budget, target, fehlbetrag, frontend]
related_adrs: [0084, 0072]
related_research: []
prior_art: [budgeting-ejezq]
---

## Why
BB und YNAB sind sich beim Fehlbetrag eines Targets mit Fälligkeit nicht einig. Beobachtet im Dezember 2026 an
„Grundsteuern, Abfall, Abwasser“: NEED „Set Aside Another 365 € alle 3 Monate, fällig 1.2.2027“, Übertrag
175,16 €, im Dezember zugewiesen 63,28 €.

- BB: ceil((365 − 175,16) / 3) − 63,28 = 0, also erfüllt.
- YNAB: 365 / 3 − 63,28 = 58,39, also unterfinanziert.

YNAB zeigt insgesamt 143,30 € Underfunded, BB keinen Fehlbetrag. Die restlichen 84,91 € kommen vermutlich aus
anderen Kategorien mit derselben Art Target (Set Aside, Rhythmus, Datum, Übertrag aus der vorigen Periode).
Weil „Targets anwenden“ denselben Fehlbetrag nutzt, weist BB diesen Kategorien zu wenig zu.

Ursachen im Code:
- `underfundedRuleOf` (`src/Server/Budgeting/Domain.fs`) wertet `NeedsWholeAmount` nur bei Targets ohne Datum
  aus. Mit Datum gilt immer `DueDateRule`, und die zählt Übertrag plus Ausgaben der Periode als gedeckt, also wie
  „Auffüllen bis“. YNAB zählt bei „Zurücklegen“ (`goal_needs_whole_amount = true`) nur die Zuweisungen der Periode.
- Das Target-Formular hat keine Wahl zwischen „Zurücklegen“ und „Auffüllen bis“. `targetAfter`
  (`src/Shared/Budgeting.fs`) übernimmt den Wert beim Ändern, ein neues Target bekommt `NeedsWholeAmount = None`.
- BB führt das Target nach der Übernahme. Eine Umstellung in YNAB übernimmt BB nicht (`planTargetTakeover`
  überspringt geführte Kategorien), und `planGoalWrite` (`src/Server/Budgeting/TargetRules.fs`) schreibt beim
  nächsten Schreiben aus BB `goal_needs_whole_amount` mit BBs Wert zurück.

Roman will für Grundsteuer „Auffüllen bis“ (am Stichtag 365 € in der Kategorie). Bis diese Task gebaut ist, stellt
er das Target in YNAB auf „Refill up to“ um und ändert es in BB nicht.

## What

### 1. Fehlbetrag nach der Wahl (Domain)
`underfundedRuleOf` unterscheidet bei NEED mit Datum nach `NeedsWholeAmount`:

| Wahl | gedeckt | Fehlbetrag |
|---|---|---|
| `Some false` „Auffüllen bis“ | Übertrag + Ausgaben der Periode (wie heute) | ceil((Betrag − gedeckt) / verbleibende Monate) − Zugewiesen |
| `Some true` „Zurücklegen“ | Zuweisungen der Periodenmonate vor dem gelesenen Monat; der Übertrag zählt nicht | ceil((Betrag − gedeckt) / verbleibende Monate) − Zugewiesen |
| `None` | wie heute (Übertrag + Ausgaben der Periode) | wie heute |

- TBD (Zielsaldo mit Datum) bleibt wie heute.
- Die Periodenmonate kommen aus `periodMonthsOf` wie heute. Der Beginn bleibt BBs Regel: der Monat nach der vorigen
  Fälligkeit, frühestens der Anlegemonat (ADR 0084, Nachtrag 2026-12-04). So entschieden von Roman am 2026-12-11,
  für beide Varianten gleich. Eine Zuweisung im Fälligkeitsmonat zählt also für den abgeschlossenen Zyklus, bei
  YNAB schon für den neuen. Diese Abweichung ist bekannt und gewollt.
- Die Zuweisungen je Periodenmonat sind das Zugewiesen der Kategorie aus BBs Monatsfaltung (`foldMonth` in
  `src/Server/Budgeting/Assignments.fs`, Verschiebungen sind dort schon eingerechnet). Sie werden wie die Ausgaben
  der Periode (`CommandHandlers.fs`, `periodMonthsNeeded`) vor dem Monatsmodell geladen und als Parameter an
  `underfunded` gegeben (Domain bleibt rein). Gelesen wird mit einer Abfrage über alle Streams der Periodenmonate,
  nicht je Monat oder Kategorie (Query-Safety, kein N+1).
- Hat ein Periodenmonat keine Faltung (kein Ereignis im Monats-Stream, also nie gelesen oder übernommen), rechnet
  BB nicht und nennt den Grund, analog zu `PeriodActivityMissingText`. Es gibt keine stille 0.

### 2. Wahl im Target-Formular (Client, Shared)
- In `TargetFormView.fs` steht unter „Rhythmus“ ein zweites `Segmented` mit dem Feld „Art“ und den Segmenten
  „Zurücklegen“ und „Auffüllen bis“. Es nutzt denselben DS-Baustein wie der Rhythmus und hat keine eigene Skizze.
  So entschieden von Roman am 2026-12-11, weil der Baustein schon im Formular steht.
- Das Feld ist nur bei NEED sichtbar (auch bei einem Rhythmus, den BB nicht herstellen kann, etwa alle 3 Monate).
  Es ist gesperrt wie Rhythmus, Betrag und Datum (`formFieldsLocked`).
- Vorbelegt ist der Wert der Regel. Bei `None` ist kein Segment aktiv, und Speichern ohne Wahl lässt `None` stehen.
  Beim Anlegen ist „Zurücklegen“ aktiv (YNABs Voreinstellung für ein neues NEED-Ziel).
- Im Formular ersetzt das Feld die Textangabe `refillFact` („Art: Auffüllen bis“). An anderen Stellen bleibt
  `refillText`, wie es ist.
- `TargetDraft` (`src/Shared/Budgeting.fs`) bekommt das optionale Feld `NewNeedsWholeAmount: bool option`
  (`None` heißt: bleibt). Es ist optional, damit ein älterer Client weiter sendet. Die Playwright-Fixtures in
  `scripts/*.test.mjs` ziehen im selben Schritt mit (Laufzeitfalle Fable.Remoting).
- `targetAfter` setzt das Flag aus dem Entwurf. Ein Wechsel der Art auf NEED nimmt den Wert aus dem Entwurf.
- Validierung an der API-Grenze (`src/Server/Validation.fs`): `NewNeedsWholeAmount` mit einem Wert bei einer Art
  außer NEED ist ein Fehler mit konkreter Meldung.

### 3. Schreiben zu YNAB
`planGoalWrite` schickt schon heute `goal_needs_whole_amount`, wenn BBs Wert von YNABs abweicht, auch ohne
`goal_frequency`, wenn Art und Rhythmus gleich sind. Hier ändert sich nichts, abgesichert wird es mit einem Test.
`goalGaps` vergleicht das Flag weiterhin nicht. So entschieden von Roman am 2026-12-11, entsprechend ADR 0072: eine
Lücke gibt es nur für Felder, die BB nicht schreiben kann.

### 4. ADR 0084
Nachtrag zu Punkt 7: Die Formeltabelle trennt „NEED mit Fälligkeit“ nach der Wahl (Tabelle oben). Er nennt den
gemeinsamen Periodenbeginn und die bekannte Abweichung zu YNAB im Fälligkeitsmonat.

## Acceptance criteria
- [ ] Regressionstest kaputt (Domain, vor dem Fix rot, Kommentar nennt den Bug): NEED „Zurücklegen“ 365 € alle
      3 Monate, Datum 2027-02-01, gelesener Monat 2026-12-01, Übertrag 175,16, Zugewiesen 63,28, keine
      früheren Periodenmonate → Fehlbetrag 58,39.
- [ ] Intakt-Test: dasselbe Target mit „Auffüllen bis“ → Fehlbetrag 0.
- [ ] Intakt-Test: dasselbe Target mit `None` → Fehlbetrag wie heute (0).
- [ ] „Zurücklegen“ mit Zuweisungen in früheren Periodenmonaten: Beispiel Gelesen 2027-01-01, Zuweisung im
      Dezember 121,67, Zugewiesen im Januar 0 → ceil((365 − 121,67) / 2) = 121,67. Ausgaben und Übertrag
      ändern das Ergebnis nicht (zweiter Fall mit Übertrag und Ausgaben ≠ 0, gleiches Ergebnis).
- [ ] „Zurücklegen“, wenn einem Periodenmonat die Faltung fehlt → nicht gerechnet, mit Grund.
- [ ] Zuweisungen im Fälligkeitsmonat der vorigen Fälligkeit zählen nicht zur neuen Periode (Test mit einer
      Zuweisung im November bei voriger Fälligkeit 2026-11-01).
- [ ] Handler-Test (In-Memory-SQLite): Ein Monat mit einem „Zurücklegen“-Target und gefalteten früheren
      Periodenmonaten zeigt den Fehlbetrag aus den Zuweisungen. „Targets anwenden“ weist für dieses Target den
      Fehlbetrag zu.
- [ ] Die Zuweisungen der Periodenmonate liest BB mit einer Abfrage für alle Kategorien und Monate (Review am
      Code, kein N+1).
- [ ] `targetAfter`: `NewNeedsWholeAmount = Some false` an einem bestehenden NEED-Target ergibt die Regel mit
      `Some false`; `None` lässt den Wert stehen; Anlegen übernimmt den Entwurf.
- [ ] Validierung: `NewNeedsWholeAmount` bei einem TB- oder MF-Target wird abgelehnt (Zeile in der
      Endpoint-Negativtabelle, falls der Endpoint dort steht).
- [ ] Handler-Test: Speichern mit „Auffüllen bis“ legt ein `TargetSet` mit `NeedsWholeAmount = Some false` an.
      `planGoalWrite` schickt bei gleichem Rhythmus (alle 3 Monate) einen Aufruf nur mit
      `goal_needs_whole_amount: false`, ohne `goal_frequency`.
- [ ] Client-`update` unter .NET: Die Wahl im Formular landet im Entwurf; Vorbelegung bei `Some true`,
      `Some false`, `None` und beim Anlegen nach der Beschreibung oben (reine Funktion, Vorbild
      `targetRhythmValue`).
- [ ] Fixtures in `scripts/*.test.mjs` mit dem neuen Feld; `./verify.sh` endet mit `VERIFY: PASS`.
- [ ] Nachtrag zu ADR 0084 mit der getrennten Formel und dem Periodenbeginn.
- [ ] Das Feld „Art“ sitzt im Formular unter „Rhythmus“ und sieht aus wie dieser (Handy 412 px und PC).
      [human-eye]

## Notes
- Verfeinert am 2026-12-11 mit Roman. Entschieden: Periodenbeginn wie heute in BB, Formular ohne Skizze (zweites
  `Segmented`), keine Lücke für das Flag in `goalGaps`.
- Ein bestehender Zustand in `scripts/layout-states.mjs` mit offenem Target-Formular reicht für den Sweep. Der
  Worker erweitert ihn um ein NEED-Target, damit das neue Feld sichtbar ist, und legt keinen neuen Zustand an.
- Nach dem Bau stellt Roman das Grundsteuer-Target in BB auf „Auffüllen bis“. Danach meldet YNAB dort keinen
  Fehlbetrag mehr.

## Entscheidung Roman (2026-12-11, während des Baus)
Mit dem Feld „Art“ lag „Target speichern“ am Handy (412 px) im 500-px-Sheet rund 40 px unter dem Rand (Sweep
Invariante 7 rot). Entschieden: „Target speichern“ steht am Handy im festen Fuß des Sheets, der Inhalt darüber scrollt.
Am PC bleibt das Panel unverändert.

## Verifier note (iteration 1)
REASONS:
- Check 5 (README-Abgleich): Der README_DELTA lässt den zentralen Eintrag **Fehlbetrag** (README Zeile 56) veraltet:
  (a) „eine Formel je Target-Art: Mit Fälligkeit, …“ nennt nicht die Trennung nach Zurücklegen/Auffüllen bis
  (`SetAsideDueRule` gegen `DueDateRule`); (b) die Eingaben von `toBudgetMonthWith` nennen die **Zuweisungen der
  Periode** (`periodAssigned`) nicht; (c) die Liste der Gründe für „nicht gerechnet“ fehlt `PeriodAssignedMissingText`
  und der Fall, dass die Seite die Zuweisungen nicht lesen kann.
SUGGESTED_FIX: Nur den RESULT-Block ändern: eine `replace`-Op auf dem Eintrag **Fehlbetrag** mit diesen drei Punkten,
dann `npm run check:readme-delta` erneut. Kein Codepfad ändert sich, das VERIFY: PASS dieser Iteration gilt nach der
RESULT-only-Ausnahme weiter.
ITERATION_HINT: likely-fixable

## Outcome

BB rechnet den Fehlbetrag bei NEED mit Fälligkeit nach der Wahl „Zurücklegen“ oder „Auffüllen bis“, und die Wahl ist im Target-Formular setzbar.

**Domain** (`src/Server/Budgeting/Domain.fs`): neue Formel `SetAsideDueRule` für NEED mit Datum und `NeedsWholeAmount = Some true`. Gedeckt sind nur die Zuweisungen der Periodenmonate vor dem gelesenen Monat (`setAsideMonthsOf`, Periodenbeginn unverändert `periodMonthsBefore`), der Übertrag zählt nicht: ceil((Betrag − gedeckt) / verbleibende Monate) − Zugewiesen. `Some false` und `None` bleiben bei `DueDateRule` (Übertrag + Ausgaben der Periode). `underfunded` bekommt `earlierAssigned`, `toBudgetMonthWith` den Parameter `periodAssigned`. Fehlt einem Periodenmonat die Faltung: `NotComputed PeriodAssignedMissingText` („Zuweisungen der Periode fehlen“). Neu: `setAsideMonthsNeeded`, `setAsideCategoriesNeeded`.

**Laden** (`Assignments.periodAssignedOf`, `CommandHandlers.loadPeriodAssigned`): eine Abfrage über alle Monats-Streams der Periodenmonate (`loadMonthsEventsWith`, `InStreams`), gefaltet je Monat mit `foldMonth`, Zugewiesen je Kategorie; ein Monat ohne Ereignis fehlt (keine stille 0). Angeschlossen an: Lesen der Budget-Seite (`QueryHandlers.pageMonthOf`, Lesefehler: diese Targets nicht gerechnet), Vorschau (`previewIn`) und Targets anwenden (`preparedMonth`, `preparedMonthIn` mit Ledger): Lesefehler lehnen mit `PeriodAssignedUnreadableText` ab. Kein N+1.

**Shared/Validation**: `TargetDraft.NewNeedsWholeAmount: bool option` (optional, `None` = bleibt). `targetAfter` setzt die Wahl aus dem Entwurf, `None` lässt sie stehen, Anlegen und Wechsel der Art nehmen den Entwurf, eine Wahl an einem Ergebnis ohne NEED ist `Error TargetSetAsideKindText`. `validateTargetChange` lehnt eine Wahl bei TB/MF ab (Zeile in der Endpoint-Negativtabelle ergänzt).

**Client** (`TargetFormCore.fs`, `TargetFormView.fs`, `TargetEdit.fs`, `TargetCheck.fs`, `State.fs`, `Types.fs`): zweites `Segmented` „Art“ („Zurücklegen“, „Auffüllen bis“) unter „Rhythmus“, nur bei NEED nach dem Speichern (`targetNeedAfter`, auch bei alle 3 Monate), gesperrt wie der Rhythmus (`targetSetAsideField`). Vorbelegung `targetSetAsideValue`: Wahl der Regel, bei `None` kein Segment, beim Anlegen und beim Wechsel von einer anderen Art „Zurücklegen“. Speichern ohne Wahl lässt `None`, eine Wahl gleich der Regel ist keine Änderung. Im Formular entfällt `refillFact`, die lesende Anzeige (`TargetEditView.readOnlyTarget`) zeigt ihn weiter. Nachrichten `TargetSetAsideChanged`, `CheckSetAsideChanged`.

**YNAB**: `planGoalWrite` und `goalGaps` unverändert, abgesichert mit Test.

**Fixtures**: Kein `scripts/*.test.mjs` baut einen `TargetDraft` (die Mocks liefern nur Antworten, `target-change.test.mjs` und `target-check.test.mjs` lesen `Wanted.NewGoal`), deshalb keine Fixture-Änderung nötig. `scripts/layout-states.mjs`: Zustand `budget-target` (Essen, NEED monatlich) wartet zusätzlich auf das Feld „Art“, kein neuer Zustand.

**Tests** (16 neu):
- `src/Tests/UnderfundedTests.fs`, Liste „Zurücklegen oder Auffüllen bis mit Fälligkeit“: Regressionstest (Kommentar nennt den Bug) Zurücklegen 365 € alle 3 Monate, Dezember, Übertrag 175,16, Zugewiesen 63,28 → 58,39, vor dem Fix rot (Ist 0); intakt Auffüllen bis → 0 und `None` → 0; Januar mit Dezember-Zuweisung 121,67 → 121,67, auch mit Übertrag 200 und Ausgaben; fehlende Faltung → `NotComputed PeriodAssignedMissingText` (vor dem Fix rot mit „Aktivität der Periode fehlt“); Zuweisung im November bei voriger Fälligkeit 2026-11-01 zählt nicht. Vor dem Fix waren 4 von 6 rot (die zwei intakt-Fälle grün).
- Handler (In-Memory-SQLite, ebd. Liste „Vorschau und Targets anwenden“): Dezember 2045 gelesen mit 121,67, Januar 2046 zeigt auf der Seite 121,67, Vorschau 121,67, Targets anwenden schreibt 121670 Milliunits; zweiter Fall: Periodenmonat nie gelesen → Seite ohne Fehlbetrag.
- `src/Tests/TargetChangeTests.fs`: `targetAfter` (Some false setzt, None bleibt, Anlegen und Wechsel von TB nehmen den Entwurf, TB mit Wahl ist Fehler); Grenze TB und MF abgelehnt, Wechsel auf NEED und NEED gehen; Handler: Speichern mit Auffüllen bis hält ein `TargetSet` mit `Some false` fest.
- `src/Tests/TargetToYnabTests.fs`: alle 3 Monate gleiche Art, nur `NeedsWholeAmount = Some false`, ohne `goal_frequency`, keine Lücke.
- `src/Tests/TargetChangeClientTests.fs`, Liste „Zurücklegen oder Auffüllen bis“: Vorbelegung (Some true, Some false, None, Anlegen), Feld nur bei NEED und gesperrt beim Speichern, Wahl landet über `update` im Entwurf, gleiche Wahl ist keine Änderung, ohne Wahl bleibt `None`. Bestehende Erwartungen beim Anlegen auf `NewNeedsWholeAmount = Some true` angepasst.

**Gate**: `./verify.sh` endet mit `VERIFY: PASS` (dotnet 7015 grün, 18 opt-in übersprungen „(requires .env)“, node 460 grün), nach dem Fuß erneut gelaufen.

**Speichern im festen Fuß am Handy** (Entscheidung Roman 2026-12-11, nach dem roten Sweep in der ersten Fassung: mit dem Feld „Art“ lag „Target speichern“ im 500-px-Sheet rund 40 px unter dem Rand, Invariante 7 bei 412 px). `TargetFormView.saveSection` (Zeile über dem Hauptknopf, „Target speichern“/„Target anlegen“ mit Warte- und „Inzwischen geändert“-Hinweis, am Handy an seiner Stelle die Warnung vor dem Wechsel der Art) steht am PC weiter im Fluss des Formulars und am Handy über `TargetFormView.sheetFooter` im `Footer` von `BottomSheet.inspector` (der Baustein hatte `Footer` und `rule-sheet-footer` schon, keine DS-Änderung nötig). Angeschlossen im Tab Target (`TargetEditView.sheetFooter`, nur bei `TargetTab` mit Formular und nicht am PC; `InspectorView.inspectorSheet`) und im Sheet „Anpassen …“ auf Targets prüfen (`TargetCheckView`); „Target entfernen“, Pause und „Abbrechen“ bleiben im Fluss, weil der Styleguide sie nicht als Hauptknopf führt. Die anderen Tabs haben keinen Fuß. Fokus-Rückgabe unverändert: `saveButtonSelector` (`[data-testid='target-save'] button`) findet den Knopf im Fuß, die Warnung steht im Fuß an seiner Stelle. Styleguide: Eintrag BottomSheet um `inspector` mit `Footer` ergänzt. `scripts/layout-invariants.test.mjs`: der Gegenbeweis zu Invariante 7 schiebt jetzt den Fuß statt des Inhalts nach unten (sonst träfe er den Knopf nicht mehr).

**Sweeps**: `npm run test:sweeps` grün (56 bestanden, 0 rot), ohne neuen Zustand und ohne Ausnahme; `budget-target` und `budget-target-anlegen` halten Invariante 7 auch mit offener Tastatur. Screenshots: /private/tmp/claude-501/s/891252646762/scratchpad/shot/budget-target-412.png (Handy, Fuß mit „Target speichern“) und /private/tmp/claude-501/s/891252646762/scratchpad/shot/budget-target-1440.png (PC, Panel unverändert).

**Prüfliste** (sichtbar, für Roman): Tab Target einer Kategorie mit NEED-Target am Handy (412 px): Feld „Art“ unter „Rhythmus“ und „Target speichern“ fest unten im Sheet; am PC das Feld „Art“ im Panel.

**Iteration 2 (Verifier-FAIL nur wegen README_DELTA)**: Geändert ist nur der RESULT-Block, kein Code und keine Datei im Worktree; das `VERIFY: PASS` und die grünen Sweeps aus Iteration 1 gelten nach der RESULT-only-Ausnahme weiter. Das README_DELTA hat eine zusätzliche `replace`-Op auf **Fehlbetrag**: Trennung von „Mit Fälligkeit“ nach Zurücklegen (`SetAsideDueRule`) oder Auffüllen bis/ohne Wahl (`DueDateRule`), die **Zuweisungen der Periode** (`periodAssigned`) als Eingabe von `toBudgetMonthWith` neben den Ausgaben der Periode, und in „nicht gerechnet“ der Periodenmonat ohne Faltung (`PeriodAssignedMissingText`) sowie die Seite, die die Zuweisungen nicht lesen kann.

**README-Delta** (mit dem Satz zum festen Fuß und dem Eintrag **Fehlbetrag**) mit `npm run check:readme-delta -- --bc budgeting --delta <datei>` erneut geprüft: Exit 0, „Ganz nachlesen: keine Einträge“. Keine Handänderungen (kein ALT/NEU).

Nachtrag zu ADR 0084 vom Conductor angehängt (Abschnitt „Nachtrag 2026-12-11“).
