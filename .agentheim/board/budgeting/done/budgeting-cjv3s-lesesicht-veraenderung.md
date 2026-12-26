---
id: budgeting-cjv3s
title: "Lesesicht „Ausgabenentwicklung“: vergleicht die Ausgaben je Kategorie in einem Zeitraum mit denselben Monaten davor und nennt, ob öfter oder teurer gebucht wurde"
status: done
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

## Outcome

Neue Lesesicht **Report „Ausgabenentwicklung“** (`BudgetApi.getSpendingTrendReport`), ohne Aufrufer in der Produktion bis budgeting-s0shb. Keine sichtbare UI-Änderung.

Gate: `VERIFY: PASS` (dotnet 7612 grün, 3 übersprungen, node 591 grün), Protokoll `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-cjv3s.gate.log`. Danach keine Datei im Worktree geändert. Es war der zweite volle Lauf: der erste war rot, weil der Wächter gegen DB-Initialisierung auf Modulebene den Hilfsblock zwischen zwei `[<Tests>]`-Listen meldete. Der Block steht jetzt vor der ersten Liste.

**Code**
- `src/Shared/Budgeting.fs`: `SpendingTrendQuery`, `SpendingTrendReport`, `SpendingTrendRow`, `ComparedCategory`, `PeriodSpending`, `PeriodBookings`, `SpendingCause` (`NewCategory`, `EndedCategory`, `MainlyOneBooking`, `TooFewBookings`, `BrokenDown`), `SpendingBreakdown`, `SpendingDriver`. „Ohne Kategorie“ ist eine Zeile mit `Category = None`, sie kann also weder Buchungszahlen noch Ursache tragen. Nur neue Typen, keine Fixture-Änderung.
- `src/Server/Budgeting/Domain.fs` (rein): `comparisonYears`, `comparisonPeriod`, `spendingCause`, `spendingTrendReport`.
- `src/Server/Budgeting/QueryHandlers.fs`: `SpendingTrendPort`, `spendingTrendReportWith`, `liveSpendingTrendPort`.
- `src/Server/Ledger/QueryHandlers.fs`: `getEntrySharesByCategory` (eine Abfrage für alle Kategorien und beide Zeiträume), Typ `CategoryEntryShare` in `src/Server/Ledger/Domain.fs`.
- `src/Server/Validation.fs`: `validateSpendingTrendQuery`. `validateReportMonths` nimmt jetzt Höchstzahl und Ablehnungsgrund des letzten Monats als Parameter, die Meldungen der beiden anderen Reports sind unverändert.

**Kriterien und Tests** (`src/Tests/SpendingTrendReportTests.fs`, wenn nicht anders genannt)
- Inhalt der Antwort: „eine Zeile trägt Gruppe, Summen, Monate, Anzahl, Ø und Erstattungen beider Zeiträume“, „nur Erstattungen …“, „heben sich Ausgabe und Erstattung auf …“, „ohne unkategorisierte Beträge keine Zeile …“.
- Sortierung: „größte Zunahme zuerst, größte Abnahme zuletzt, bei Gleichstand nach Name …“.
- Gleich mit `getIncomeExpenseReport`: SQLite-Test „Summen je Kategorie, „Ohne Kategorie“ und Summe der Ausgaben gleichen …“ für beide Zeiträume, mit Split, Erstattung, gelöschter Buchung und Überträgen über die Budget-Grenze in beide Richtungen, dazu Erwartungen von Hand.
- Differenzen ergeben die Differenz der Summen: Property-Test.
- Drei Teile auf Cent, zusammen D: Property-Test, dazu „die Zerlegung nennt …“ mit festen Zahlen.
- Vergleichszeitraum: Fälle für 1, 12, 13, 24 und 25 Monate und über den Jahreswechsel.
- Ursache: je Regel ein Test; Grenzen genau die Hälfte und 1 Cent darunter (an der Differenz und am anderen Zeitraum), 5 und 6 Ausgaben, genau ein Drittel (auch bei nicht aufgehendem Ø), Jahresbeitrag in beiden Zeiträumen, Abnahme durch großen Kauf davor, D = 0. Die große Buchung aus dem Kassenbuch mit Id, Tag, Payee und Split-Anteil: SQLite-Test.
- Erste Buchung: „beginnt das Kassenbuch nach dem Anfang des Vergleichszeitraums …“.
- Reine Funktionen in `Domain.fs`, heutiger Tag als Parameter: der Tag geht in `validateSpendingTrendQuery`; Anschluss der Berliner Uhr über „der Endpoint misst den laufenden Monat am Berliner Kalendertag“.
- Validierung: Liste „Prüfung des Zeitraums“, Zeile in `RemotingEndpointNegativeTests.fs`, Aufruf in `RemotingPipelineTests.fs`, Zeile in `RequestUserTests.fs`.
- Zahl der Abfragen: „jede Quelle wird einmal gelesen, gleich wie viele Kategorien und Monate“ (zählt Aufrufe des Ports). Dass `getEntrySharesByCategory` selbst eine Abfrage für alle Kategorien stellt, folgt aus `loadCategoriesEntries` und ist nicht eigens gemessen.
- Anschluss der Quellen: `isSpendingTrendPortWired` mit Gegenbeweis in `StructureGuardTests.fs`.

Die Tests entstanden nach dem Code, nicht davor. Gegenprobe mit 15 Mutanten, alle rot: Hälfte `>=` zu `>`, Jahre bei Vielfachen von 12, Vergleich mit dem anderen Zeitraum entfernt, höherer Zeitraum immer „jetzt“, 5 statt 6 Ausgaben, Drittel `>=` zu `>`, Richtung ungeprüft, Vorzeichen der Differenz ignoriert, Folge der Teile, Rest auf Cent nicht zugeteilt, Gleichstand ohne Name, Anteile von 0 als Buchung, erste Buchung `>=`, Budget-Grenze entfernt, laufender Monat erlaubt. Die Aussage gilt nur für diese Liste.

**Entscheidungen** (die Task ließ es offen)
- „Höhere Ausgaben“ in Regel 3 meint die Summe nach Erstattungen, also die Richtung von D. Bei D = 0 gibt es keine eine Buchung, und die Zerlegung nennt keinen Teil als Ursache.
- Bei gleich großen Buchungen nennt Regel 3 die neueste.
- Ein Anteil von 0 € zählt nicht als Buchung, auch nicht für „neu“ und „weggefallen“. Eine Erstattung zählt als Buchung.
- Die Drittel-Grenze rechnet mit Brüchen statt mit gerundetem Ø, damit „genau ein Drittel“ exakt ist. Den Rundungsrest auf Cent trägt der Teil „Betrag je Buchung“.
- `LedgerStartsIn` vergleicht Monate: liegt die erste Buchung im ersten Monat des Vergleichszeitraums, bleibt es leer.
- Ist die erste Buchung nicht lesbar, scheitert der Report mit Meldung (anders als „Einnahmen und Ausgaben“): sonst sähe ein fehlender Vergleichszeitraum wie eine Zunahme aus.
- BBs Reihenfolge der Kategorien und die Inflow-Kategorie liest der Report nicht, er sortiert nach Differenz und zeigt keine Einnahmen.
- Ein Zeitraum ohne Vergleichsjahr im Kalender (Jahr 0001) wird abgelehnt statt zu werfen.

**README**
- budgeting: Delta oben, dazu eine Handänderung (auch in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-cjv3s.hand-budgeting.md`), Eintrag „Übertrag über die Budget-Grenze“:

- ALT: für die Einnahmen je Payee `getPayeeSharesByMonth`). Dort zählt
  NEU: für die Einnahmen je Payee `getPayeeSharesByMonth`); dieselbe Grenze gilt im Report „Ausgabenentwicklung“ (ohne Aufrufer in der Produktion bis budgeting-s0shb). Im Report „Einnahmen und Ausgaben“ zählt

- ledger: eigenes Delta `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-cjv3s.delta-ledger.iter-1.json` (neuer Eintrag „Anteile je Kategorie und Buchung“; „Konto“, „Unkategorisiertes je Monat“ und „Budget-Grenze“ nachgezogen).
- `npm run check:readme-delta` mit `--unwired budgeting-s0shb --task budgeting-cjv3s`: budgeting (mit `--hand`) und ledger Exit 0. „Ganz nachlesen“: ledger, `DepotEinrichten`: passt.

**Kann-Sammlung budgeting** (kein Ticket)
- Der Gleichstand sortiert Namen nach Zeichencode, Umlaute am Wortanfang stehen hinter Z.
