---
id: budgeting-cjv3s
title: "Lesesicht „Ausgabenentwicklung“: vergleicht die Ausgaben je Kategorie in einem Zeitraum mit denselben Monaten davor und nennt, ob öfter oder teurer gebucht wurde"
status: doing
type: feature
context: budgeting
created: 2026-12-26
completed:
depends_on: []
blocks: [budgeting-s0shb]
tags: [report, aktivitaet, vergleich]
related_adrs: ["0115", "0117"]
related_research: [reports-apps-im-vergleich-2026-12-10, reports-muster-handy-nutzerstimmen-2026-12-10]
prior_art: [budgeting-t5ke3, budgeting-rp097, ledger-xk67j]
---

## Why
„Einnahmen und Ausgaben“ sagt, wie viel wofür weggeht. Er sagt nicht, was sich gegenüber früher verändert hat und warum.
Roman will das sehen (2026-12-26). Die Lesesicht liefert die Zahlen für die Seite (budgeting-s0shb).

## What
Eine neue Abfrage in `BudgetApi` mit erstem und letztem Monat des Zeitraums. Sie liefert Zeitraum, Vergleichszeitraum, die
Summe der Ausgaben in beiden und je Kategorie eine Zeile mit Differenz und Ursache. Einnahmen gehören nicht dazu.

**Entscheidungen Roman 2026-12-26:** freier Zeitraum, beide Richtungen (mehr und weniger ausgegeben), ein einzelner
großer Kauf zählt mit und wird benannt.

**Vergleichszeitraum:** dieselben Kalendermonate, um ganze Jahre zurück, um so wenige Jahre, dass sich beide Zeiträume nicht
überschneiden. Bis 12 Monate also ein Jahr, 13 bis 24 Monate zwei Jahre. So verzerren Weihnachten und Jahresbeiträge nicht.

**Nur volle Monate:** der letzte Monat liegt vor dem laufenden Monat (Berliner Kalendertag als Parameter). Höchstens 60
Monate, damit beide Zeiträume zusammen in 120 Monaten bleiben.

**Beträge:** dieselbe Quelle und dieselben Regeln wie „Einnahmen und Ausgaben“ (Split-Anteil, ohne Gelöschte, Budget-Grenze,
Erstattungen mindern, Ausgaben positiv, „Ohne Kategorie“ als eigene Zeile).

**Begriffe je Kategorie und Zeitraum:** Eine Ausgabe ist ein negativer Anteil einer Buchung an der Kategorie, mehrere
Split-Zeilen derselben Kategorie in einer Buchung zählen als eine. Eine Erstattung ist ein positiver Anteil. Ø ist die Summe
der Ausgaben ohne Erstattungen, geteilt durch ihre Anzahl.

**Zerlegung der Differenz D** (n Anzahl, a Ø ungerundet, e Erstattungen; 0 davor, 1 jetzt), geht ohne Rest auf:
- Anzahl: (n1 − n0) · (a0 + a1) / 2
- Betrag je Buchung: (a1 − a0) · (n0 + n1) / 2
- Erstattungen: e0 − e1

**Ursache**, die erste zutreffende Regel gilt:
1. „Ohne Kategorie“: keine Ursache.
2. Neu: davor keine Buchung. Weggefallen: jetzt keine Buchung.
3. Vor allem eine Buchung: die größte Ausgabe des Zeitraums mit den höheren Ausgaben macht mindestens die Hälfte von |D| aus,
   und im anderen Zeitraum gibt es keine Ausgabe von mindestens der Hälfte ihres Betrags. Ein Jahresbeitrag in beiden
   Zeiträumen fällt damit nicht darunter. Die Zeile trägt Betrag, Tag, Payee und Id der Buchung.
4. Weniger als 6 Ausgaben in einem der Zeiträume: keine Ursache, nur Anzahl und Ø.
5. Sonst jeder Teil der Zerlegung, der in die Richtung von D geht und mindestens ein Drittel von |D| ausmacht, größter zuerst.

## Acceptance criteria
- [ ] Die Abfrage liefert beide Zeiträume, beide Summen und je Kategorie mit Ausgaben oder Erstattungen in einem der Zeiträume:
      Gruppe, Name, Summe davor und jetzt, Differenz, Anzahl und Ø davor und jetzt, Erstattungen davor und jetzt, Ursache,
      Summe je Monat in beiden Zeiträumen.
- [ ] Sortiert nach Differenz, größte Zunahme zuerst, größte Abnahme zuletzt; bei Gleichstand nach Name.
- [ ] Für denselben Zeitraum gleichen Summe je Kategorie, „Ohne Kategorie“ und Summe der Ausgaben denen aus
      `getIncomeExpenseReport`. Test gegen dieselben Buchungen, mit Split, Erstattung, gelöschter Buchung und Übertrag über die
      Budget-Grenze.
- [ ] Die Differenzen aller Zeilen ergeben zusammen die Differenz der Summen. Property-Test.
- [ ] Greift Regel 5, trägt die Zeile die drei Teile der Zerlegung in Euro, auf Cent gerundet und so, dass sie zusammen D
      ergeben. Property-Test.
- [ ] Vergleichszeitraum: Tests für 1, 12, 13, 24 und 25 Monate und über einen Jahreswechsel.
- [ ] Jede Regel der Ursache hat einen Test, dazu ihre Grenzen: genau die Hälfte und 1 Cent darunter, 5 und 6 Ausgaben,
      genau ein Drittel, Jahresbeitrag in beiden Zeiträumen, Abnahme durch einen großen Kauf im Vergleichszeitraum, D = 0.
- [ ] Beginnt das Kassenbuch erst nach dem Anfang des Vergleichszeitraums, nennt die Antwort den Monat der ersten Buchung.
- [ ] Zerlegung, Ursache und Vergleichszeitraum sind reine Funktionen in `Domain.fs`, der heutige Tag kommt als Parameter.
- [ ] Validierung in `Validation.fs`, alle Fehler zugleich: kein Monatserster, erster nach letztem, mehr als 60 Monate, letzter
      Monat nicht vor dem laufenden. Zeile in `RemotingEndpointNegativeTests.fs`, Aufruf in `RemotingPipelineTests.fs`.
- [ ] Die Zahl der Abfragen hängt nicht von der Zahl der Kategorien oder Monate ab.
- [ ] README budgeting nachgezogen, mit „ohne Aufrufer in der Produktion“ bis budgeting-s0shb; README ledger, falls dort eine Abfrage
      dazukommt.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Vorlage der Seite: `design/skizzen/budgeting-s0shb/`. Alles, was Liste und Panel dort zeigen, kommt aus dieser Antwort.
- Bausteine: `Ledger.QueryHandlers.getMonthlyActivityByCategory` liefert nur Monatssummen. Für Anzahl und Ø fehlen Anteile je
  Buchung; das Vorbild ist `getPayeeSharesByMonth`, geladen über `loadCategoriesEntries` und `loadBudgetCategoryEntries`.
  Gruppen und Reihenfolge aus `reportGroupsOf`.
- Bei „Ohne Kategorie“ nur Summen aus `getUncategorizedByMonth`.
- Payees fehlen bei den meisten Buchungen vor Dezember 2025. Darum keine Ursache nach Händler, und der Payee der großen
  Buchung darf fehlen.
- Probelauf auf einer lokalen Kopie (Stand 2026-11-08, 12 gegen 12 Monate, einfachere Regel 3 ohne Vergleich mit dem anderen
  Zeitraum): Anzahl und Betrag überwogen etwa gleich oft, rund die Hälfte der größeren Differenzen hatte zu wenige Buchungen
  für eine Zerlegung.
- Wird eine Kategorie aufgeteilt oder durch eine neue ersetzt, erscheinen „weggefallen“ und „neu“ nebeneinander. BB deutet das
  nicht.
