---
id: budgeting-m4r3z
title: "Target mit Fälligkeit: „Zurücklegen“ oder „Auffüllen bis“ in BB wählbar, und der Fehlbetrag rechnet nach dieser Wahl"
status: backlog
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
