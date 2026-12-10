---
id: budgeting-t5ke3
title: Lesesicht „Einnahmen und Ausgaben“ liefert je Monat eines Zeitraums die Einnahmen nach Payee und die Aktivität je Kategorie nach Gruppe, mit Durchschnitt über die vollen Monate
status: backlog
type: feature
context: budgeting
created: 2026-12-10
completed:
depends_on: []
blocks: [budgeting-jjy6p]
tags: [report, aktivitaet, etappe-4]
related_adrs: ["0101", "0107"]
related_research: [reports-apps-im-vergleich-2026-12-10, reports-muster-handy-nutzerstimmen-2026-12-10]
prior_art: []
---

## Why
Der Report „Einnahmen und Ausgaben“ (budgeting-jjy6p, Etappe 4 Punkt 6) braucht seine Zahlen aus BBs eigener
Historie, ohne YNAB. Erst die Lesesicht, dann die Seite, wie beim Bankvergleich (ledger-bvw57, dann ledger-j7ke3).

## What
Eine neue Abfrage `getIncomeExpenseReport` (Remoting, Lesen über `QueryHandlers.fs`) mit Eingabe erster und letzter
Monat (Monatserste, aufsteigend, höchstens 120 Monate) und dem heutigen Berliner Tag als Parameter. Sie liefert:

- **Monate:** jeder Monat des Zeitraums, je Monat das Kennzeichen „läuft“ für den Monat des Berliner Kalendertags.
- **Einnahmen:** je Payee eine Zeile mit dem Betrag je Monat: Buchungen und Split-Anteile auf der Kategorie
  „Inflow: Ready to Assign“ (`internal`, `Budgeting.Domain.InflowCategoryName`), ohne Überträge, ohne gelöschte.
  Buchungen ohne Payee in einer Zeile „ohne Payee“. Sortiert nach Summe im Zeitraum, größte zuerst.
- **Ausgaben:** je Kategoriegruppe die Kategorien mit ihrer Aktivität je Monat, als Ausgabe positiv (Aktivität mit
  umgekehrtem Vorzeichen; eine Kategorie mit mehr Erstattung als Ausgabe steht im Minus). Quelle ist dieselbe Aktivität
  wie auf der Budget-Seite (`Ledger.QueryHandlers.getMonthlyActivityByCategory`: Split-Anteil, ohne Überträge, ohne
  gelöschte). Gruppen in YNABs Reihenfolge, Kategorien in BBs Reihenfolge wie auf der Budget-Seite. Ausgeblendete und
  in BB deaktivierte Kategorien stehen in ihrer Gruppe, wenn sie im Zeitraum Aktivität haben. Kategorien ohne jede
  Aktivität im Zeitraum fehlen. `internal`-Kategorien fehlen, Unkategorisiertes steht als eigene Zeile „Ohne
  Kategorie“ am Ende der Ausgaben, wenn es im Zeitraum Beträge hat (`getUncategorizedByMonth`).
- **Summen:** je Monat Summe Einnahmen, Summe je Gruppe, Summe Ausgaben und Netto (Einnahmen minus Ausgaben).
- **Durchschnitt** je Zeile über die vollen Monate des Zeitraums (alle außer dem laufenden), Monate ohne Buchung zählen
  mit 0, dazu die Zahl der vollen Monate. Ohne vollen Monat gibt es keinen Durchschnitt (`None`).
- **Summe** je Zeile über alle Monate des Zeitraums, der laufende eingeschlossen.
- **Ausreißer** je Kategorie und vollem Monat: Betrag mindestens das 1,5-Fache des Durchschnitts der Kategorie und
  mindestens 50 € darüber, nur bei Durchschnitt über 0. Der laufende Monat ist nie ein Ausreißer.

Beträge als `Money`. Die Rechenregeln (Durchschnitt, Ausreißer, Summen, Netto) liegen rein in `Domain.fs` und werden
dort getestet. Entschieden von Roman am 2026-12-10 (siehe budgeting-jjy6p).

## Acceptance criteria
- [ ] `getIncomeExpenseReport` liefert für einen Zeitraum Monate mit Kennzeichen „läuft“, Einnahmen je Payee, Ausgaben je
      Kategorie nach Gruppe, Summen je Monat, Durchschnitt und Summe je Zeile, Netto und Ausreißer wie oben.
- [ ] Einnahmen zählen nur Buchungen und Split-Anteile auf „Inflow: Ready to Assign“, ohne Überträge und gelöschte;
      eine Buchung ohne Payee landet in „ohne Payee“.
- [ ] Die Aktivität je Kategorie gleicht `getMonthlyActivityByCategory` für denselben Monat (Test gegen dieselben
      Buchungen), mit umgekehrtem Vorzeichen.
- [ ] Durchschnitt über die vollen Monate, Nullmonate zählen mit; der laufende Monat zählt nicht mit; ohne vollen
      Monat kein Durchschnitt. Grenzfälle getestet: Zeitraum nur aus dem laufenden Monat, Zeitraum ganz in der
      Vergangenheit, Monat ohne Buchung.
- [ ] Ausreißer genau an der Grenze: 1,5-fach und 50 € darüber ist Ausreißer, 1 Cent weniger nicht; Durchschnitt 0
      ergibt keinen Ausreißer; der laufende Monat nie.
- [ ] Kategorien ohne Aktivität im Zeitraum fehlen; ausgeblendete und deaktivierte mit Aktivität stehen in ihrer
      Gruppe; Unkategorisiertes als „Ohne Kategorie“, wenn vorhanden.
- [ ] „Laufender Monat“ ist der Monat des Berliner Kalendertags, die Uhr kommt als Parameter.
- [ ] Validierung an der API-Grenze (`Validation.fs`): erster Monat nach letztem, mehr als 120 Monate oder kein
      Monatserster werden konkret abgelehnt. Zeile in `RemotingEndpointNegativeTests.fs`, Aufruf in
      `RemotingPipelineTests.fs`.
- [ ] Kein YNAB-Aufruf.

## Notes
- Bausteine: `Ledger.QueryHandlers.getMonthlyActivityByCategory`, `getUncategorizedByMonth`, Kategorien und Gruppen wie
  die Budget-Seite sie ordnet, `Budgeting.Domain.InflowCategoryName`.
- Neues Pflichtfeld in `src/Shared`: Fixtures in `scripts/*.test.mjs` im selben Schritt mitziehen, falls betroffen.
- Ohne Aufrufer in der Produktion bis budgeting-jjy6p; das README_DELTA sagt das ausdrücklich.
