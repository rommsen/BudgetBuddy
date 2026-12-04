---
topic: YNAB-API: Unkategorisierte Buchung am Monatsende, Vortrag und Zu verteilen vor und nach dem Kategorisieren
date: 2026-12-04
requested_by: work
related_tasks: [budgeting-n4k8s, budgeting-r6c4t, budgeting-j5v7a, budgeting-q2h9k, budgeting-f9m2x]
related_adrs: [0107]
---

# Research: Unkategorisiertes am Monatsende in YNAB

## Frage
ADR 0107 Punkt 1 nimmt an: Unkategorisierte Buchungen zählen wie eine interne Kategorie mit Überziehungsregel, und
YNAB rechnet nach dem Kategorisieren beide Monate neu. Der Rücktest (budgeting-r6c4t) kann das nicht prüfen, weil
vergangene Monate in Romans Budget kategorisiert sind. Drei Fragen:

1. Welche `internal`-Kategorien liefert `GET /months/{m}`?
2. Wie wirkt eine unkategorisierte Buchung im Vormonat und im Folgemonat (Zu verteilen, Vortrag)?
3. Rechnet YNAB nach dem Kategorisieren beide Monate neu?

## Methode
Echte Aufrufe mit `YNAB_TOKEN` gegen das Wegwerf-Budget „Test“ (Id per `GET /budgets` am Namen ermittelt, Name vor
jedem Schreibaufruf erneut geprüft). Romans Budget wurde weder gelesen noch beschrieben. Skripte und Rohdaten liegen
im Scratchpad (`n4k8s/raw/s1.json`, `s2.json`, `s3a.json` bis `s3e.json` und `s4.json`), nicht im Repo. Alle Werte in Milliunits.

Gelesen wurde je Stand `GET /budgets/{id}/months/{m}` für 2026-11 (Vormonat), 2026-12 (laufender Monat) und 2027-01.
Konto der Probe: „Checking 2“ (Budget-Konto). Kategorie für das Kategorisieren: „Groceries“.

Ausgangslage der Testdaten: Im Oktober 2026 stehen schon Überziehungen aus früheren Proben (Uncategorized −80000,
Rent/Mortgage −38500, Phone & Internet −13000). Deshalb ist Zu verteilen ab November −131500. Das ist nicht Folge
dieser Probe.

## Ergebnis in Kürze
- `GET /months/{m}` liefert genau zwei Kategorien mit `internal: true`: „Inflow: Ready to Assign“ und
  „Uncategorized“, beide in der Gruppe „Internal Master Category“.
- Unkategorisiertes verhält sich wie eine gewöhnliche Kategorie ohne Zuweisung: Ein Minus am Monatsende bleibt nicht
  stehen und senkt Zu verteilen des Folgemonats (Überziehungsregel). Ein Plus am Monatsende wird als Vortrag in den
  Folgemonat getragen und erhöht Zu verteilen nicht.
- Die Buchung wirkt im Monat ihres Datums, auch wenn sie später kategorisiert wird.
- YNAB rechnet nach dem Kategorisieren und nach dem Zurücksetzen sofort alle folgenden Monate neu (Zu verteilen und
  Vortrag).
- Abweichung von ADR 0107: Für die Summe Verfügbar (Kontrollsumme) muss Unkategorisiertes mitzählen, mit Vorzeichen.
  Die Regel „`internal` zählt nicht in die Summe Verfügbar“ stimmt nur für „Inflow: Ready to Assign“.

## Die Stände der Probe

Nur relevante Felder. „TBB“ ist `to_be_budgeted` (Zu verteilen), „Unkat“ die Kategorie „Uncategorized“, „Gro“ die
Kategorie „Groceries“. Je Kategorie: budgeted / activity / balance. Kategorien ohne Werte stehen auf 0.

### Stand 1: Ausgangszustand
Anfragen: `GET /budgets`, `GET /budgets/{id}/months/2026-11-01`, `…/2026-12-01`, `…/2027-01-01`.

| Monat | TBB | activity | Unkat | Gro | Inflow: RTA |
|---|---|---|---|---|---|
| 2026-11 | −131500 | 0 | 0 / 0 / 0 | 0 / 0 / 0 | 0 / 0 / 0 |
| 2026-12 | −131500 | 0 | 0 / 0 / 0 | 0 / 0 / 0 | 0 / 0 / 0 |
| 2027-01 | −131500 | 0 | 0 / 0 / 0 | 0 / 0 / 0 | 0 / 0 / 0 |

Felder einer Monatskategorie enthalten `internal` (bool). „Uncategorized“ und „Inflow: Ready to Assign“ tragen
`internal: true`, alle anderen `false`. In `GET /categories` tragen dagegen alle Gruppen `internal: true`, auch
„Bills“, „Needs“, „Wants“. Das Gruppenfeld taugt nicht zur Erkennung, das Feld je Kategorie schon.

### Stand 2: unkategorisierte Ausgabe im Vormonat
Anfrage: `POST /budgets/{id}/transactions` mit
`{"transaction":{"account_id":"<Checking 2>","date":"2026-11-15","amount":-25000,"category_id":null,"cleared":"cleared","approved":true}}`.
Antwort 201, `category_name: "Uncategorized"`, `category_id: null`.

| Monat | TBB | activity | Unkat | Gro |
|---|---|---|---|---|
| 2026-11 | −131500 | −25000 | 0 / −25000 / −25000 | 0 / 0 / 0 |
| 2026-12 | −156500 | 0 | 0 / 0 / **0** | 0 / 0 / 0 |
| 2027-01 | −156500 | 0 | 0 / 0 / 0 | 0 / 0 / 0 |

Im November steht das Minus in Unkat, TBB des Novembers bleibt. Im Dezember ist Unkat wieder 0 (kein negativer
Vortrag), TBB sinkt um 25000.

### Stand 3: Kategorisieren
Anfrage 3a: `PUT /budgets/{id}/transactions/{tid}` mit `{"transaction":{"category_id":"<Groceries>"}}`, Antwort 200.

| Monat | TBB | activity | Unkat | Gro |
|---|---|---|---|---|
| 2026-11 | −131500 | −25000 | 0 / 0 / 0 | 0 / −25000 / −25000 |
| 2026-12 | −156500 | 0 | 0 / 0 / 0 | 0 / 0 / 0 |

Die Buchung wandert in den November von Groceries. Weil Groceries nichts zugewiesen hatte, ist das Ergebnis gleich
wie unkategorisiert: Überziehung, TBB Dezember −25000. Um die Neuberechnung sichtbar zu machen, folgten drei
Zwischenschritte mit Deckung in Groceries:

- 3b: `PATCH /budgets/{id}/months/2026-11-01/categories/<Groceries>` mit `{"category":{"budgeted":30000}}`, 200.
- 3c: `PUT …/transactions/{tid}` mit `{"transaction":{"category_id":null}}`, 200, wieder „Uncategorized“.
- 3d: `PUT …/transactions/{tid}` mit `{"transaction":{"category_id":"<Groceries>"}}`, 200.

| Schritt | Monat | TBB | Unkat | Gro |
|---|---|---|---|---|
| 3b zugewiesen | 2026-11 | −161500 | 0 / 0 / 0 | 30000 / −25000 / 5000 |
| | 2026-12 | −161500 | 0 / 0 / 0 | 0 / 0 / 5000 |
| 3c unkategorisiert | 2026-11 | −161500 | 0 / −25000 / −25000 | 30000 / 0 / 30000 |
| | 2026-12 | **−186500** | 0 / 0 / 0 | 0 / 0 / **30000** |
| | 2027-01 | −186500 | 0 / 0 / 0 | 0 / 0 / 30000 |
| 3d kategorisiert | 2026-11 | −161500 | 0 / 0 / 0 | 30000 / −25000 / 5000 |
| | 2026-12 | **−161500** | 0 / 0 / 0 | 0 / 0 / **5000** |
| | 2027-01 | −161500 | 0 / 0 / 0 | 0 / 0 / 5000 |

In 3c nimmt die unkategorisierte Buchung Groceries nichts weg: Groceries trägt 30000 in den Dezember, und TBB
Dezember sinkt um die vollen 25000. Nach dem Kategorisieren (3d) ist der Dezember sofort neu gerechnet: TBB steigt um
25000, der Vortrag von Groceries sinkt um 25000, auch der Januar folgt.

Zusatz 3e, unkategorisierter Zufluss: `POST …/transactions` mit `amount: 10000`, Datum 2026-11-16,
`category_id: null`, 201. Danach gelesen, dann per `DELETE …/transactions/{id}` gelöscht (200, `deleted: true`).

| Monat | TBB | activity | Unkat | Gro |
|---|---|---|---|---|
| 2026-11 | −161500 | −15000 | 0 / 10000 / 10000 | 30000 / −25000 / 5000 |
| 2026-12 | −161500 | 0 | 0 / 0 / **10000** | 0 / 0 / 5000 |
| 2027-01 | −161500 | 0 | 0 / 0 / 10000 | 0 / 0 / 5000 |

Ein Plus in Unkat bleibt in Unkat stehen und wandert als Vortrag in die Folgemonate. TBB ändert sich nicht, auch
nicht im Folgemonat. Ein unkategorisierter Zufluss ist also kein Zufluss auf „Inflow: Ready to Assign“.

### Stand 4: Rückbau
Anfragen: `PATCH …/months/2026-11-01/categories/<Groceries>` mit `budgeted: 0` (200), `DELETE …/transactions/{tid}`
(200, `deleted: true`), dann die drei Monate gelesen.

| Monat | TBB | activity | Unkat | Gro |
|---|---|---|---|---|
| 2026-11 | −131500 | 0 | 0 / 0 / 0 | 0 / 0 / 0 |
| 2026-12 | −131500 | 0 | 0 / 0 / 0 | 0 / 0 / 0 |
| 2027-01 | −131500 | 0 | 0 / 0 / 0 | 0 / 0 / 0 |

Maschinell verglichen: Stand 4 gleicht Stand 1 in allen drei Monaten, über TBB, income, budgeted, activity und jede
Kategorie (budgeted, activity, balance, hidden, deleted, internal). `GET /months` zeigt Oktober 0, ab November
−131500 wie vorher.

Eine Auffälligkeit: Vor der Probe meldete `GET /accounts` für „Checking 2“ einen Saldo von 35000, obwohl die
Buchungen des Kontos zusammen 20000 ergeben. Nach der Probe steht der Saldo auf 20000. Beide Probebuchungen sind
gelöscht, die Differenz von 15000 stammt nicht aus der Probe. Wahrscheinlich hat YNAB einen veralteten Kontosaldo
beim Schreiben neu gerechnet. Mit 20000 geht die Kontrollsumme in jedem Stand auf (siehe unten), mit 35000 in keinem.

## Antworten auf die drei Fragen

1. **Welche `internal`-Kategorien?** Genau zwei: „Inflow: Ready to Assign“ und „Uncategorized“, beide mit
   `internal: true` je Kategorie, in der Gruppe „Internal Master Category“ (Stand 1). Erkennung über das Feld der
   Kategorie, nicht der Gruppe.
2. **Wirkung im Vormonat und im Folgemonat?** Wie eine gewöhnliche Kategorie ohne Zuweisung:
   - Im Monat des Buchungsdatums steht die Buchung in `activity` und `balance` von Uncategorized; TBB dieses Monats
     ändert sich nicht (Stand 2, 3c, 3e).
   - Ein Minus am Monatsende wird nicht vorgetragen, Uncategorized beginnt den Folgemonat mit 0, und TBB des
     Folgemonats sinkt um das Minus (Stand 2: −25000; Stand 3c: −25000 trotz Deckung in Groceries).
   - Ein Plus am Monatsende wird vorgetragen (Vortrag 10000 im Dezember und Januar) und erhöht TBB nicht (Stand 3e).
3. **Neuberechnung nach dem Kategorisieren?** Ja, sofort und für alle Folgemonate: Nach 3d stieg TBB Dezember von
   −186500 auf −161500, der Vortrag von Groceries im Dezember sank von 30000 auf 5000, der Januar folgte. Die Buchung
   wirkt dabei im Monat ihres Datums (November), nicht im Monat des Kategorisierens.

## Kontrollsumme (ADR 0107 Punkt 2)
Mit dem Saldo der Budget-Konten aus den Buchungen (Checking 1 −151500, Checking 2 20000 plus Probebuchungen) gilt
in jedem Stand TBB = Salden bis Monatsende − Summe Verfügbar, wenn Uncategorized mit Vorzeichen in der Summe
Verfügbar steht:

| Stand | Monat | Salden | Summe Verfügbar | TBB |
|---|---|---|---|---|
| 2 | 2026-11 | −156500 | Unkat −25000 | −131500 |
| 3c | 2026-11 | −156500 | Unkat −25000 + Gro 30000 = 5000 | −161500 |
| 3c | 2026-12 | −156500 | Gro 30000 | −186500 |
| 3e | 2026-11 | −146500 | Unkat 10000 + Gro 5000 = 15000 | −161500 |
| 3e | 2026-12 | −146500 | Unkat 10000 + Gro 5000 = 15000 | −161500 |

Ohne Uncategorized ginge die Summe in Stand 2, 3c (November) und 3e nicht auf. „Inflow: Ready to Assign“ stand in
allen Ständen auf 0; ob es je einen Wert ungleich 0 trägt, zeigt diese Probe nicht.

## Abgleich mit ADR 0107 Punkt 1
- „Unkategorisierte Buchungen auf Budget-Konten zählen wie eine interne Kategorie mit Überziehungsregel“: belegt für
  das Minus. Genauer: Uncategorized ist eine Kategorie ohne Zuweisung mit eigenem Verfügbar und eigenem Vortrag; ein
  Plus wird vorgetragen, ein Minus geht als Überziehung in Zu verteilen des Folgemonats.
- „`internal` zählt nicht in die Summe Verfügbar“: korrigiert. Uncategorized zählt mit Vorzeichen, nur „Inflow:
  Ready to Assign“ zählt nicht.
- Die Formel für Zu verteilen bleibt: Ein unkategorisierter Zufluss ist kein Zufluss auf „Inflow: Ready to Assign“,
  das Minus von Uncategorized gehört in „Summe der Überziehungen des Vormonats“.

## Was sich in den Tasks ändert
**budgeting-r6c4t** (Kette und Ein-Schritt-Rücktest)
- Kriterium „Ausgeblendete und gelöschte Kategorien zählen in die Summe Verfügbar, `internal` zählt nicht“ wird zu
  „… `Inflow: Ready to Assign` zählt nicht, Uncategorized zählt mit Vorzeichen“.
- Kriterium „Unkategorisiertes zählt wie eine interne Kategorie mit Überziehungsregel“ bleibt für das Minus und
  bekommt den Fall Plus: GIVEN unkategorisiert +10 im Oktober (Verfügbar am Monatsende +10), THEN ist der Vortrag
  von Uncategorized im November 10 und Zu verteilen(November) unverändert.
- `stepMonth` führt Uncategorized als eigene Kategorie mit Verfügbar und Vortrag (`max(0, Verfügbar des Vormonats)`),
  nicht nur als Aktivität des Monats.
- Kriterium „Nachträgliches Kategorisieren“: belegt, bleibt unverändert.
- Kriterium zur `internal`-Kategorie, die weder Inflow noch Uncategorized ist: bleibt; im Test-Budget gibt es keine
  dritte.

**budgeting-j5v7a** (Anker aus YNABs Vormonat)
- „YNABs Wert für Unkategorisiertes im Ankermonat“ ist dessen `balance` (Verfügbar am Monatsende, mit Vorzeichen),
  nicht `activity`. Ein Plus kann aus Vorträgen früherer Monate stammen.
- Kriterium „Nachträgliches Kategorisieren“ (Verfügbar(K) = 40, Unkategorisiertes 0, Zu verteilen November +10):
  belegt durch Stand 3c auf 3d, bleibt.
- Neues Kriterium: GIVEN ein Anker mit Unkategorisiertem +10, THEN trägt die Kette im Folgemonat Vortrag(Uncategorized)
  10 und Zu verteilen unverändert.

**budgeting-q2h9k** (laufender Vergleich und Hinweise)
- Kriterium „Nachträgliches Kategorisieren über den Monatswechsel“: Die Annahme, YNABs frischer November-Stand zeige
  den Vortrag von K schon um 10 niedriger, ist belegt (Stand 3d). Keine Änderung.
- Vergleichszeilen je Kategorie brauchen eine Zeile für Uncategorized (Vortrag), sonst fehlt ein vorgetragenes Plus
  still.

**budgeting-f9m2x** (Kontrollsumme, nicht in der Frage genannt): Die Summe Verfügbar zählt Uncategorized mit
Vorzeichen.

## Quellen
- Probe gegen das YNAB-Budget „Test“, 2026-12-04, Rohdaten im Scratchpad `n4k8s/raw/`.
- Vorbild: `research/ynab-api-targets-zuweisung-2026-10-25.md`, Abschnitt 3 (gleiches Test-Budget).
- YNAB API v1, Endpunkte `GET /budgets/{id}/months/{month}`, `POST`/`PUT`/`DELETE /budgets/{id}/transactions`,
  `PATCH /budgets/{id}/months/{month}/categories/{category_id}`.
