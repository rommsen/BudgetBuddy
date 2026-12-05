---
topic: YNAB-API: Zu verteilen eines Monats, wenn spätere Monate zuweisen, überziehen oder ins Minus gehen
date: 2026-12-05
requested_by: work
related_tasks: [budgeting-t6w3b, budgeting-r6c4t, budgeting-f9m2x, budgeting-j5v7a, budgeting-q2h9k]
related_adrs: [0106, 0107]
---

# Research: Zu verteilen über Monatsgrenzen in YNAB

## Frage
Der Ein-Schritt-Rücktest (budgeting-r6c4t) fand in der Produktion in jedem Monat genau eine abweichende Zeile,
`to-be-budgeted`: YNAB meldet abgeschlossene Monate als 0, nur der laufende Monat trägt einen Wert. Die Deutung
lautete: YNAB meldet je Monat nur, was auch kein späterer Monat verbraucht. Drei Fragen:

1. Nach welcher Regel bildet YNAB `to_be_budgeted` eines Monats aus der fortlaufenden Kette
   C(M) = C(M−1) + Zuflüsse(M) − Summe Zugewiesen(M) + Überziehungen(M−1)?
2. Lässt sich der Stand am Monatsende C(A) aus YNABs Antworten gewinnen, durch Zurückrechnen und über die
   Kontrollsumme (Salden minus Summe Verfügbar, ADR 0107 Punkt 2)?
3. Stimmt die Kontrollsumme in jedem Stand mit der Kette überein?

## Methode
Echte Aufrufe mit `YNAB_TOKEN` gegen das Wegwerf-Budget „Test“. Die Id kam aus `GET /budgets` über den Namen; das
Skript prüfte vor jedem schreibenden Aufruf, dass der Pfad zu diesem Budget gehört, und las sonst nur die Liste der
Budgets. Romans Budget wurde weder gelesen noch beschrieben. Skripte und Rohdaten liegen im Scratchpad
(`t6w3b/raw/s1.json` bis `s11.json`, `log.json`, `log2.json`), nicht im Repo. 76 Aufrufe (56 GET, 3 POST, 14 PATCH,
3 DELETE), kein 429. Alle Werte in Milliunits.

Monate: A = 2026-11 (Vormonat), B = 2026-12 (laufender Monat), C = 2027-01. Je Stand gelesen:
`GET /budgets/{id}/months/{m}` für A, B und C, `GET /budgets/{id}/months` (Übersicht aller Monate) und
`GET /budgets/{id}/accounts`. Konto der Probe: „Checking 2“ (Budget-Konto). Kategorien: „Groceries“ (Gro),
„Dining out“ (Din), „Inflow: Ready to Assign“ (RTA).

Ausgangslage: wie am 2026-12-04 stehen im Oktober Überziehungen aus früheren Proben (Summe −131500), Zu verteilen ist
ab November −131500. Damit die Schritte lesbar sind, beginnt die Probe mit einem Zufluss von 500000, der Zu
verteilen in A, B und C ins Plus hebt. Die Erwartungen der Task gelten als Änderung gegenüber dem Stand nach diesem
Zufluss. Zusätzlich zu den Schritten der Task prüft Stand 8 die Fälle „Minus in B bei Plus in C“ und „Plus in A bei
Minus in einem späteren Monat“, Stand 10 einen Zwischenmonat mit kleinerem Plus.

Die Kette C(M) ist in jedem Stand aus YNABs Eingaben gerechnet (`income` und `budgeted` der Übersicht, Überziehungen
aus den Kategorien des Vormonats), Startwert C(2026-10) = 0 (Kontrollsumme Oktober: Salden −131500, Summe Verfügbar
−131500). „Salden“ ist die Summe der Budget-Konten aus `GET /accounts`; das Tracking-Konto des Test-Budgets
(80000, `on_budget: false`) zählt nicht.

## Ergebnis in Kürze
- **Regel:** gemeldet(M) = min(C(M), max(0, C(L))), L = der letzte Monat, den YNAB führt (letzter Eintrag von
  `GET /months`, im Test-Budget 2027-02). In allen elf Ständen und in jedem Monat von 2026-10 bis 2027-02 erfüllt.
- Lesart: Ein Monat mit C(M) < 0 zeigt sein eigenes Minus. Ein Monat mit C(M) ≥ 0 zeigt C(M), gedeckelt durch das,
  was am Ende der Kette noch frei ist; ist das Ende 0 oder im Minus, zeigt er 0. Nur dieser letzte Wert zählt, ein
  tieferer Zwischenmonat nicht (Stand 10), und ein Minus in einem Zwischenmonat wirkt nicht zurück (Stand 8).
- Die Deutung aus der Task („nur, was kein späterer Monat verbraucht“, als min über alle späteren Monate) trifft
  Stand 8 und Stand 10 nicht. Sie gilt nur, solange die Kette nach M nicht wieder steigt.
- Die Kette selbst ist der Stand am Monatsende: Die Kontrollsumme (Salden bis Monatsende − Summe Verfügbar ohne
  RTA) ergibt in jedem Stand und Monat genau C(M), auch im Minus.
- Zurückrechnen aus dem laufenden Monat B ergibt C(A) nur, wenn YNAB in B den vollen Wert meldet (Stände 1 bis 3, 8,
  9, 10); in den Ständen 4 bis 7 ergibt es 100000 statt 368500. Zurückrechnen aus dem letzten Monat L ergibt in jedem
  Stand C(A), weil L immer seinen vollen Wert meldet (gemeldet(L) = C(L)).
- `GET /months` liefert in jedem Stand dieselben `to_be_budgeted`, `income`, `budgeted` und `activity` wie die
  Einzelaufrufe.
- Neu gegenüber der Probe vom 2026-12-04: Die Kategorie „Inflow: Ready to Assign“ trägt die Zuflüsse als `balance`
  und gibt sie als Vortrag weiter (500000 in A, B und C). Sie darf nicht in die Summe Verfügbar, sonst verfehlt die
  Kontrollsumme um die Summe aller Zuflüsse. Ein negatives `budgeted` nimmt die API an (Stand 8).

## Die Stände der Probe
„TBB“ ist `to_be_budgeted`, Kategorien als budgeted / activity / balance, Kategorien ohne Werte stehen auf 0 und
fehlen. „C“ ist die Kette, „Kontrolle“ die Kontrollsumme des Monats, „Salden“ die Summe der Budget-Konten laut
`GET /accounts`. Die Übersicht nennt `to_be_budgeted` für 2026-10 bis 2027-02.

### Stand 1: Ausgangszustand
Anfragen: `GET /budgets`, die drei Monate, `GET /months`, `GET /accounts`, `GET /transactions`.

| Monat | TBB | income | budgeted | activity | Kategorien | C | Kontrolle |
|---|---|---|---|---|---|---|---|
| A 2026-11 | −131500 | 0 | 0 | 0 | | −131500 | −131500 |
| B 2026-12 | −131500 | 0 | 0 | 0 | | −131500 | −131500 |
| C 2027-01 | −131500 | 0 | 0 | 0 | | −131500 | −131500 |

Übersicht: 2026-10 0, ab 2026-11 −131500 bis 2027-02. Salden −131500 (Checking 1 −151500, Checking 2 20000). Alle
12 Buchungen des Budgets tragen das Datum 2026-10-24.

### Stand 2: Zufluss in A
Anfrage: `POST /budgets/{id}/transactions` mit
`{"transaction":{"account_id":"<Checking 2>","date":"2026-11-10","amount":500000,"category_id":"<Inflow: Ready to Assign>","cleared":"cleared","approved":true,"memo":"Probe t6w3b"}}`,
201.

| Monat | TBB | income | budgeted | activity | Kategorien | C | Kontrolle |
|---|---|---|---|---|---|---|---|
| A | 368500 | 500000 | 0 | 0 | RTA 0 / 500000 / 500000 | 368500 | 368500 |
| B | 368500 | 0 | 0 | 0 | RTA 0 / 0 / 500000 | 368500 | 368500 |
| C | 368500 | 0 | 0 | 0 | RTA 0 / 0 / 500000 | 368500 | 368500 |

Übersicht 2027-02: 368500. Salden 368500. Erwartung der Task bestätigt: A, B und C zeigen den Betrag (hier
368500 = 500000 − 131500).

### Stand 3: Teil in B zuweisen
Anfrage: `PATCH /budgets/{id}/months/2026-12-01/categories/<Groceries>` mit `{"category":{"budgeted":100000}}`, 200.

| Monat | TBB | income | budgeted | activity | Kategorien | C | Kontrolle |
|---|---|---|---|---|---|---|---|
| A | **268500** | 500000 | 0 | 0 | | 368500 | 368500 |
| B | 268500 | 0 | 100000 | 0 | Gro 100000 / 0 / 100000 | 268500 | 268500 |
| C | 268500 | 0 | 0 | 0 | Gro 0 / 0 / 100000 | 268500 | 268500 |

Erwartung bestätigt: A sinkt um den zugewiesenen Teil, obwohl am Ende von A 368500 bereitlagen.

### Stand 4: Rest in C zuweisen
Anfrage: `PATCH …/months/2027-01-01/categories/<Dining out>` mit `budgeted: 268500`, 200.

| Monat | TBB | income | budgeted | activity | Kategorien | C | Kontrolle |
|---|---|---|---|---|---|---|---|
| A | **0** | 500000 | 0 | 0 | | 368500 | 368500 |
| B | **0** | 0 | 100000 | 0 | Gro 100000 / 0 / 100000 | 268500 | 268500 |
| C | 0 | 0 | 268500 | 0 | Din 268500 / 0 / 268500, Gro 0 / 0 / 100000 | 0 | 0 |

Erwartung bestätigt: A, B und C zeigen 0. Das ist das Bild aus Romans Budget.

### Stand 5: In C mehr zuweisen, als da ist
Anfrage: `PATCH …/months/2027-01-01/categories/<Dining out>` mit `budgeted: 318500`, 200.

| Monat | TBB | income | budgeted | activity | Kategorien | C | Kontrolle |
|---|---|---|---|---|---|---|---|
| A | 0 | 500000 | 0 | 0 | | 368500 | 368500 |
| B | 0 | 0 | 100000 | 0 | Gro 100000 / 0 / 100000 | 268500 | 268500 |
| C | **−50000** | 0 | 318500 | 0 | Din 318500 / 0 / 318500, Gro 0 / 0 / 100000 | −50000 | −50000 |

Übersicht 2027-02: −50000. Antwort auf die offene Frage: Nur C (und der Monat danach) zeigt das Minus, A und B
zeigen 0.

### Stand 6: In B überziehen
Anfrage: `POST …/transactions` mit `account_id` Checking 2, `date` 2026-12-03, `amount` −150000, `category_id`
Groceries, 201.

| Monat | TBB | income | budgeted | activity | Kategorien | C | Kontrolle |
|---|---|---|---|---|---|---|---|
| A | 0 | 500000 | 0 | 0 | | 368500 | 368500 |
| B | 0 | 0 | 100000 | −150000 | Gro 100000 / −150000 / −50000 | 268500 | 268500 |
| C | **−100000** | 0 | 318500 | 0 | Din 318500 / 0 / 318500 | −100000 | −100000 |

Salden ab B 218500. Die Überziehung von Groceries in B (−50000) geht in Zu verteilen von C; Groceries beginnt C mit
Vortrag 0. A und B ändern sich nicht.

### Stand 7: Zuweisung in C zurück auf den Rest
Anfrage: `PATCH …/months/2027-01-01/categories/<Dining out>` mit `budgeted: 268500`, 200. Damit stammt das Minus in
C allein aus der Überziehung in B.

| Monat | TBB | income | budgeted | activity | Kategorien | C | Kontrolle |
|---|---|---|---|---|---|---|---|
| A | 0 | 500000 | 0 | 0 | | 368500 | 368500 |
| B | **0** | 0 | 100000 | −150000 | Gro 100000 / −150000 / −50000 | 268500 | 268500 |
| C | −50000 | 0 | 268500 | 0 | Din 268500 / 0 / 268500 | −50000 | −50000 |

Die Überziehung in B zeigt sich als Minus nur in C, B selbst bleibt bei 0.

### Stand 8: Minus in B, Plus in C (Sonderfall)
Anfragen: `PATCH …/months/2026-12-01/categories/<Groceries>` mit `budgeted: 600000` (200, balance 450000),
`PATCH …/months/2027-01-01/categories/<Dining out>` mit `budgeted: 0` (200),
`PATCH …/months/2027-01-01/categories/<Groceries>` mit `budgeted: −450000` (200, balance 0).

| Monat | TBB | income | budgeted | activity | Kategorien | C | Kontrolle |
|---|---|---|---|---|---|---|---|
| A | **218500** | 500000 | 0 | 0 | | 368500 | 368500 |
| B | **−231500** | 0 | 600000 | −150000 | Gro 600000 / −150000 / 450000 | −231500 | −231500 |
| C | **218500** | 0 | −450000 | 0 | Gro −450000 / 0 / 0 | 218500 | 218500 |

Übersicht 2027-02: 218500. B zeigt sein eigenes Minus. A zeigt den Wert am Ende der Kette. Das widerlegt „min über alle späteren Monate“: danach zeigte A 0.

### Stand 9: Rückbau
Anfragen: `PATCH` Groceries 2026-12 auf 0, Dining out 2027-01 auf 0, Groceries 2027-01 auf 0 (je 200),
`DELETE …/transactions/{id}` für beide Probebuchungen (je 200, `deleted: true`), dann alle drei Monate, Übersicht,
Konten und Buchungen gelesen.

| Monat | TBB | income | budgeted | activity | Kategorien |
|---|---|---|---|---|---|
| A | −131500 | 0 | 0 | 0 | |
| B | −131500 | 0 | 0 | 0 | |
| C | −131500 | 0 | 0 | 0 | |

Maschinell verglichen mit Stand 1: gleich in allen drei Monaten über TBB, income, budgeted, activity und jede
Kategorie (budgeted, activity, balance, hidden, deleted, internal); Übersicht 2026-10 bis 2027-02 gleich; Konten
samt Saldo gleich; 12 Buchungen wie vorher.

### Stand 10: Zwischenmonat mit kleinerem Plus (Zusatzlauf)
Um „min(C(M), C(L))“ von „min über alle K ≥ M“ zu trennen, ein zweiter kurzer Lauf. Anfragen: `POST` Zufluss 500000
auf RTA am 2026-11-10 (201), `PATCH …/months/2026-12-01/categories/<Groceries>` mit `budgeted: 268500` (200),
`PATCH …/months/2027-01-01/categories/<Groceries>` mit `budgeted: −200000` (200), dann nur `GET /months`.

| Monat | TBB | income | budgeted | activity | C |
|---|---|---|---|---|---|
| A | **300000** | 500000 | 0 | 0 | 368500 |
| B | 100000 | 0 | 268500 | 0 | 100000 |
| C | 300000 | 0 | −200000 | 0 | 300000 |

Übersicht 2027-02: 300000. A zeigt 300000; der tiefere Zwischenwert 100000 von B wirkt nicht. Die Kette ist hier ohne
Kategorie-Lesung gerechnet (keine Überziehung möglich: Groceries C hat 268500 − 200000 = 68500).

### Stand 11: Rückbau des Zusatzlaufs
Anfragen: `PATCH` Groceries 2026-12 und 2027-01 auf 0, `DELETE` der Buchung, dann die drei Monate, Übersicht und
Konten. Maschinell verglichen mit Stand 1: Monate, Übersicht und Konten gleich.

## Die Regel als Formel
Kette (Stand am Monatsende, ADR 0107 Punkt 1, unverändert):

C(M) = C(M−1) + Zuflüsse auf „Inflow: Ready to Assign“(M) − Summe Zugewiesen(M) + Überziehungen(M−1)

YNABs gemeldeter Wert:

**gemeldet(M) = min(C(M), max(0, C(L)))**, L = letzter Monat, den YNAB führt.

Gleichwertig: Ist C(M) < 0, meldet YNAB C(M). Sonst meldet YNAB min(C(M), C(L)), mindestens 0. Für L selbst gilt
immer gemeldet(L) = C(L).

Beleg je Stand (C für 2026-10 / A / B / C / 2027-02, daneben gemeldet):

| Stand | C | C(L) | gemeldet laut Formel | gemeldet von YNAB |
|---|---|---|---|---|
| 1 | 0 / −131500 / −131500 / −131500 / −131500 | −131500 | 0 / −131500 / −131500 / −131500 / −131500 | gleich |
| 2 | 0 / 368500 / 368500 / 368500 / 368500 | 368500 | 0 / 368500 / 368500 / 368500 / 368500 | gleich |
| 3 | 0 / 368500 / 268500 / 268500 / 268500 | 268500 | 0 / 268500 / 268500 / 268500 / 268500 | gleich |
| 4 | 0 / 368500 / 268500 / 0 / 0 | 0 | 0 / 0 / 0 / 0 / 0 | gleich |
| 5 | 0 / 368500 / 268500 / −50000 / −50000 | −50000 | 0 / 0 / 0 / −50000 / −50000 | gleich |
| 6 | 0 / 368500 / 268500 / −100000 / −100000 | −100000 | 0 / 0 / 0 / −100000 / −100000 | gleich |
| 7 | 0 / 368500 / 268500 / −50000 / −50000 | −50000 | 0 / 0 / 0 / −50000 / −50000 | gleich |
| 8 | 0 / 368500 / −231500 / 218500 / 218500 | 218500 | 0 / 218500 / −231500 / 218500 / 218500 | gleich |
| 9 | wie Stand 1 | −131500 | wie Stand 1 | gleich |
| 10 | 0 / 368500 / 100000 / 300000 / 300000 | 300000 | 0 / 300000 / 100000 / 300000 / 300000 | gleich |

Die Deutung aus der Task als Formel, gemeldet(M) = max(0, min über K ≥ M von C(K)) mit eigenem Minus für C(M) < 0,
trifft die Stände 1 bis 7 und 9, verfehlt aber Stand 8 (A: 0 statt 218500) und Stand 10 (A: 100000 statt 300000).

**Welcher Monat ein Minus zeigt:** genau jeder Monat mit C(M) < 0, mit seinem eigenen C(M). Eine Zuweisung über das
Verfügbare in C zeigt das Minus ab C (Stand 5), eine Überziehung in B ab C (Stand 6, 7), eine Zuweisung über das
Verfügbare in B ab B (Stand 8). Kein Monat mit C(M) ≥ 0 zeigt je ein Minus; er zeigt 0, solange C(L) ≤ 0.

Offen, weil die Probe es nicht prüft: In allen Ständen war C(2027-02) = C(2027-01), C hatte keine Überziehung. Ob
YNAB eine Überziehung im letzten Monat schon in C(L) einrechnet, bleibt ungeprüft. Im Test-Budget reicht die
Übersicht bis 2027-02, wohl weil frühere Proben in 2027-01 geschrieben haben; der Bericht `budgeting-k7wmd` (README)
nennt für Romans Budget den Folgemonat des laufenden als Grenze.

**Abgleich mit der Produktion:** Die Formel erklärt Romans Befund (alle abgeschlossenen Monate 0, der laufende mit
Wert, der laufende gleich der Kette), wenn Romans Wert für den laufenden Monat im Minus liegt: Dann ist C(L) < 0, jeder
abgeschlossene Monat mit C(M) ≥ 0 meldet 0, und der laufende meldet sein C. Läge der laufende Wert im Plus, müssten
abgeschlossene Monate mit C(M) > 0 nach der Formel ein Plus zeigen. Das ist am gespeicherten Referenzlauf ohne neuen
YNAB-Aufruf zu prüfen (Vorzeichen von `to-be-budgeted` im laufenden Monat), bevor budgeting-f9m2x gebaut wird.

## Abgleich mit dem Bericht vom 2026-10-25, Abschnitt 3
Dort sank Zu verteilen im November nach einer Zuweisung von 7000 im November von −131500 auf −138500, der Oktober
blieb 0. Das passt zur Formel: C(Okt) = 0, C(L) = −138500, gemeldet(Okt) = min(0, 0) = 0. Der Oktober konnte nicht
sinken, weil er schon bei 0 stand. Allgemein senkt eine Zuweisung in einem späteren Monat jeden früheren Monat mit
C(M) > max(0, C(L)) (Stand 3: A von 368500 auf 268500; Stand 4: A und B auf 0). Die Zeile „Eine Zuweisung in einem
künftigen Monat ändert nur dessen Zu verteilen“ stimmt für die Kette C, nicht für YNABs gemeldeten Wert.

## Der Stand am Monatsende C(A) für den Anker
Zwei Wege, an jedem Stand nachgerechnet (Sollwert C(A) aus der Kette):

**(a) Zurückrechnen.**
- Aus dem laufenden Monat B: C(A) = gemeldet(B) − Zuflüsse(B) + Summe Zugewiesen(B) − Überziehungen(A). Richtig in
  den Ständen 1, 2, 3, 8, 9 und 10; falsch in den Ständen 4 bis 7 (100000 statt 368500), weil YNAB dort in B nicht C(B),
  sondern 0 meldet. Für den Anker untauglich.
- Aus dem letzten Monat L: C(A) = gemeldet(L) − Σ für K von A+1 bis L (Zuflüsse(K) − Summe Zugewiesen(K)) −
  Σ für K von A bis L−1 Überziehungen(K). Richtig in jedem Stand (1 bis 10), weil gemeldet(L) = C(L) immer gilt.
  Braucht `GET /months` (Zuflüsse, Zugewiesen, gemeldet(L)) und die Kategorien jedes Monats von A bis L−1 für die
  Überziehungen. Bei L = B oder L = A+1 sind das zwei Aufrufe, bei L = B+1 drei.

**(b) Kontrollsumme.** C(A) = Salden der Budget-Konten bis Ende A − Summe Verfügbar(A), Summe Verfügbar mit
Uncategorized und ohne „Inflow: Ready to Assign“. Richtig in jedem Stand, auch für B und C und im Minus (Tabelle
oben, Spalte „Kontrolle“). Die Salden bis Monatsende kommen aus den Buchungen: `GET /accounts` liefert nur den
heutigen Saldo; im Test-Budget stimmt er mit der Summe der Buchungen überein (heute B, keine Buchung nach B). Gerechnet
ist die Summe aller Buchungen auf Budget-Konten mit Datum bis Monatsende (12 Buchungen vom 2026-10-24 plus die
Probebuchungen). In BB kommt diese Summe aus dem Kassenbuch (ledger-w3n8d), nicht aus YNAB. Braucht einen Aufruf
(`GET /months/A`) für die Summe Verfügbar.

Beide Wege ergeben in jedem Stand denselben Wert, und beide treffen die Kette.

**Empfehlung für den Anker:** Weg (a) aus dem letzten Monat L. Er hängt nur an YNABs Zahlen und erfüllt damit den
Zweck aus ADR 0107 („Lücken im Kassenbuch vor dem Anker wirken nicht auf die Rechnung danach“). Die Kontrollsumme (b)
hängt an den Salden aus dem Kassenbuch seit Beginn und erbt jede alte Lücke; sie bleibt die Selbstprüfung daneben
(budgeting-f9m2x, budgeting-q2h9k). Weicht (b) vom Anker ab, liegt der Befund beim Kassenbuch. Für die Zuflüsse je Monat ist die Aktivität der Kategorie „Inflow: Ready to Assign“ sicherer als `income` der
Übersicht: in dieser Probe waren beide gleich, ob `income` auch unkategorisierte Zuflüsse zählt, ist nicht geprüft.
Dann braucht (a) die Monate A+1 bis L einzeln; im Normalfall (L = B) sind das `GET /months/A`, `GET /months/B` und
`GET /months` für L.

## Was sich in den Tasks ändert
**budgeting-r6c4t** (Ein-Schritt-Rücktest, in der Produktion)
- `balanceOfYnabMonth` setzt als Zu verteilen des Vormonats YNABs gemeldeten Wert ein. Für abgeschlossene
  Monate ist das der gedeckelte Wert. Deshalb weicht `to-be-budgeted` jeden Monat ab.
- Änderung: Zu verteilen des Vormonats ist C(M−1) aus der Rückrechnung ab dem letzten Referenzmonat (Weg a). Die
  Zeile `to-be-budgeted` vergleicht YNABs Wert mit min(C(M), max(0, C(L))). Weil C aus denselben Eingaben
  rückwärts gerechnet ist, prüft die Zeile damit die Lesart; die Schrittformel prüft die Kontrollsumme in
  budgeting-f9m2x.
- Voraussetzung: L ist YNABs letzter Monat. Liest die Referenz nur bis zum laufenden Monat und führt YNAB schon einen
  Folgemonat mit Eingaben, fehlt L. Dann einen Aufruf `GET /months` je Lauf ergänzen (27 statt 26).
- Neues Kriterium: In einem Referenzlauf ohne echte Abweichung meldet der Rücktest `to-be-budgeted` in keinem Monat
  als abweichend.

**budgeting-f9m2x** (Ketten-Rücktest und Kontrollsumme)
- Startwert der Kette für Zu verteilen ist C(ältester Referenzmonat) aus der Rückrechnung ab L, nicht
  `to_be_budgeted` dieses Monats.
- Der Vergleich am Zu verteilen rechnet BBs Kette erst in YNABs Lesart um: min(C_BB(M), max(0, C_BB(L))), dann gegen
  YNAB.
- `controlSumGap` vergleicht die Kontrollsumme mit C(M), nicht mit YNABs Wert. Belegt: Kontrollsumme = C(M) in jedem
  Stand dieser Probe, auch im Minus.
- `totalAvailable` lässt „Inflow: Ready to Assign“ weg; die Probe zeigt, dass diese Kategorie die Summe der Zuflüsse
  als `balance` trägt (500000), der Ausschluss ist also tragend, kein Randfall.
- Kriterien je Fall der Probe: Zuweisung über das Verfügbare in einem späteren Monat (Stand 5), Überziehung im
  laufenden Monat (Stand 7), Minus im laufenden bei Plus im Folgemonat (Stand 8), tieferer Zwischenmonat (Stand 10).

**budgeting-j5v7a** (Anker)
- Das Ereignis trägt C(A), den Stand am Monatsende, aus der Rückrechnung ab L (Weg a), dazu YNABs gemeldeten Wert
  von A für Anzeige und Vergleich.
- „Höchstens ein `FetchMonth` je Tag“ wird zu: `GET /months` und die Monate A bis L−1, im Normalfall drei Aufrufe je
  Tag. Ob ein neuer Anker nötig ist, entscheidet der Vergleich von C(A) und den Werten je Kategorie, nicht von YNABs
  gemeldetem Wert (der ändert sich mit jeder Zuweisung im laufenden Monat).
- `balanceOfAnchor` setzt C(A) als Zu verteilen des Startwerts.
- Kriterium aus der Probe: GIVEN YNAB meldet für A 0, C(L) im Minus und am Ende von A lagen 368500 bereit (Stand 5),
  THEN trägt der Anker 368500.

**budgeting-q2h9k** (laufender Vergleich und Hinweise)
- BBs Zu verteilen eines vergangenen Monats wird nach der Formel angezeigt: min(C(M), max(0, C(L))), L = der letzte
  Monat, den BB führt. Der laufende Monat (und jeder Monat im Minus) zeigt C(M).
- Der Vergleich am Zu verteilen und der Hinweis „BB rechnet: x“ stellen BBs Wert in dieser Lesart neben YNABs.
- Folge für die Anzeige: Eine Zuweisung in einem späteren Monat ändert die gezeigten Werte früherer Monate. Die
  Budget-Seite muss frühere Monate nach jeder Zuweisung neu lesen, sonst zeigt sie den alten Wert.

## Quellen
- Probe gegen das YNAB-Budget „Test“, 2026-12-05, Rohdaten im Scratchpad `t6w3b/raw/`.
- `research/ynab-unkategorisiert-am-monatsende-2026-12-04.md` (gleiches Test-Budget, Ausgangslage).
- `research/ynab-api-targets-zuweisung-2026-10-25.md`, Abschnitt 3.
- YNAB API v1, Endpunkte `GET /budgets/{id}/months`, `GET /budgets/{id}/months/{month}`,
  `GET /budgets/{id}/accounts`, `POST`/`DELETE /budgets/{id}/transactions`,
  `PATCH /budgets/{id}/months/{month}/categories/{category_id}`.
