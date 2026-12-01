---
id: budgeting-pb4wf
title: "Fehlbetrag ohne Weggeschobenes: Geld, das Roman aus einer Kategorie in eine andere verschiebt, erhöht bei Monatlich und Wöchentlich den Fehlbetrag nicht"
status: todo
type: feature
context: budgeting
created: 2026-12-01
completed:
depends_on: []
blocks: []
tags: [targets, fehlbetrag, verschieben]
related_adrs: [0084, 0074]
related_research: []
prior_art: [budgeting-hbhzf, budgeting-v7kfw, budgeting-afd8h]
---

## Why
Roman hat im November 606,75 € von „Beate“ (Rücklagen, Target 60 €/Monat) in eine andere Kategorie
verschoben. Zugewiesen steht danach bei −606,75 €, und BB zeigt „fehlt 666,75 €“, weil die Formel
Monatlich `Target − Zugewiesen` rechnet (`Domain.underfunded`, `MonthlyRule`). Das entspricht YNABs
„Set aside another“, passt aber nicht zu Romans Lesart: Das Target heißt „jeden Monat 60 € dazu“.
Verschobenes Geld ist verwendet, genau wie eine Ausgabe, und eine Ausgabe erhöht den Fehlbetrag auch
nicht. Targets anwenden würde heute 666,75 € aus Zu verteilen zurück zu Beate legen und die Verschiebung
fast ganz rückgängig machen.

Entscheidung von Roman (2026-12-01): Weggeschobenes zählt nicht, BB weicht hier bewusst von YNAB ab.

## What
- Für die Formeln Monatlich (`MonthlyRule`) und Wöchentlich (`WeeklyRule`) rechnet `Domain.underfunded`
  mit Zugewiesen plus dem **netto Weggeschobenen** des Monats: `max 0 (aus der Kategorie verschoben −
  in die Kategorie verschoben)`, nur aus `MoneyMoved` (Kategorie zu Kategorie) im gelesenen Monat.
- Die Zahl kommt aus BBs Ereignissen, rein in `Domain.fs` gerechnet, als Parameter hinein (wie die
  Ausgaben der Periode). Gilt überall, wo der Fehlbetrag gilt: Fehlt, Frei, Vorschau und Targets anwenden.
- README `budgeting`: Eintrag **Fehlbetrag** um die Regel ergänzen, neuer Begriff **Weggeschoben**.
- ADR 0084 Punkt 7 bekommt einen Nachtrag: bei Monatlich und Wöchentlich weicht BBs Fehlbetrag von YNAB ab.

## Acceptance criteria
- [ ] GIVEN Beate mit Target Monatlich 60 €, im Monat nichts zugewiesen, WHEN Roman 606,75 € aus Beate in
      eine andere Kategorie verschiebt, THEN ist der Fehlbetrag 60 € (heute 666,75 €). Regressionstest,
      vor dem Fix rot.
- [ ] GIVEN 60 € zugewiesen, WHEN Roman 666,75 € wegschiebt, THEN ist der Fehlbetrag 0.
- [ ] GIVEN Roman schiebt 100 € weg und dieselben 100 € zurück, THEN ist der Fehlbetrag wie ohne beide
      Verschiebungen (netto 0).
- [ ] GIVEN Target Monatlich 60 €, WHEN 50 € in die Kategorie verschoben werden, THEN fehlen 10 € (wie heute).
- [ ] GIVEN Target Monatlich 60 €, WHEN Roman 100 € an Zu verteilen abgibt (Zuweisung, kein `MoneyMoved`),
      THEN steigt der Fehlbetrag wie heute.
- [ ] Wöchentlich verhält sich wie Monatlich (Fehlbetrag = Anzahl Wochentage × Betrag − Zugewiesen −
      netto Weggeschobenes, nicht unter 0).
- [ ] Auffüllen bis, Zielstand und Mit Fälligkeit rechnen unverändert (Test je Art, dass Weggeschobenes
      dort nichts ändert).
- [ ] Targets anwenden legt im Fall aus dem ersten Kriterium 60 € auf Beate, nicht 666,75 € (Test auf der
      Ebene der Vorschau oder des Befehls-Handlers).
- [ ] Eine Verschiebung in einem anderen Monat zählt im gelesenen Monat nicht.
- [ ] README-Delta besteht `npm run check:readme-delta`; `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Abgrenzung „Abgeben an Zu verteilen“: Das ist in BB eine Zuweisung (`AssignmentChangedInBb`) und nimmt
  eine Zuweisung zurück. Sie zählt weiter wie heute. Grund: Wer zu viel zugewiesen hat und zurückgibt,
  hat das Target in diesem Monat wirklich nicht erfüllt. Will Roman das anders, ist es eine eigene Task.
- Nur BB-Verschiebungen zählen. Eine Änderung, die BB aus YNAB beobachtet
  (`AssignmentChangeObservedInYnab`), hat keine Herkunft und senkt Zugewiesen wie heute.
- YNAB zeigt für dieselbe Kategorie weiter den alten Fehlbetrag (666,75 €). Das ist gewollt, BB führt
  (ADR 0084). Ob „Target nach YNAB“ (budgeting-e2z7v) das als Lücke meldet, prüft der Worker; eine
  neue Meldung braucht es nicht.
- Mit Fälligkeit rechnet ebenfalls `… − Zugewiesen`, ist hier aber bewusst draußen: Dort verteilt sich der
  Betrag auf Monate bis zur Fälligkeit, und Weggeschobenes ist Teil des Gesparten. Bei Bedarf eigene Task.
- Ort der Formel: `src/Server/Budgeting/Domain.fs` (`underfunded`, `toBudgetMonthWith`). Die Verschiebungen
  je Kategorie und Monat liegen als `MoneyMoved` im Monats-Stream (`src/Server/Budgeting/Events.fs`).
