---
id: budgeting-ejezq
title: "Fehlbetrag mit Fälligkeit: die Zahlung im Monat der vorigen Fälligkeit zählt nicht mehr als gedeckt, ein Jahrestarget stand sonst das ganze Jahr auf erfüllt"
status: done
type: bug
context: budgeting
created: 2026-12-04
completed:
depends_on: []
blocks: []
tags: [targets, fehlbetrag, periode]
related_adrs: [0084]
related_research: []
prior_art: [budgeting-b9869, budgeting-pf8n7, budgeting-hbhzf, budgeting-r4kqm]
---

## Why
Am 2026-12-04 ging die Jahresprämie einer Versicherung ab (Kategorie in „Versicherungen“, Target jährlich,
NEED „Auffüllen bis“, rund 300 €, fällig 01.12.2026). Auf der Kategorie lagen 0 €. BB zeigte das ganze Jahr
„erfüllt“ mit Fehlbetrag 0, Targets anwenden hat deshalb nie Geld zugewiesen, YNAB vorher genauso. Roman muss
das Geld jetzt aus anderen Kategorien holen.

Ursache (`periodMonthsBefore` in `src/Server/Budgeting/Domain.fs`, seit budgeting-pf8n7): Die laufende Periode
beginnt im Monat der **vorigen Fälligkeit, einschließlich**. Für die Fälligkeit 01.12.2026 sind das die Monate
2025-12 bis 2026-11. Im Dezember 2025 wurde die Prämie des Vorjahres bezahlt. Diese Zahlung zählt als „Ausgaben
der Periode“, also als gedeckt: `ceil((Ziel − (Übertrag + Ausgaben)) / Monate) − Zugewiesen` = 0 in jedem
Monat von Dezember 2025 bis Dezember 2026. Die Zahlung, die eine Periode abschließt, deckt so die nächste gleich
mit. Das trifft jedes wiederkehrende Target mit Fälligkeit, dessen Zahlung im Fälligkeitsmonat abgeht.

pf8n7 hat die Regel eingeführt, weil YNAB so rechnet (30 statt 26 von 32 gleich im Prod-Vergleich). Roman hat
dasselbe Verhalten in YNAB als Fehler gesehen. BB entscheidet hier, YNAB ist kein Maßstab mehr
(budgeting-hbhzf hat den Fehlbetrag auf BB umgeschaltet). Der Fund verfälscht Geld: Targets anwenden weist
zu wenig zu.

## What
- Die laufende Periode beginnt im **Monat nach der vorigen Fälligkeit** (die Regel von budgeting-b9869 vor
  pf8n7). Eine Ausgabe im Monat der vorigen Fälligkeit gehört zur vorigen Periode und zählt nicht.
- **Erste Periode bleibt:** Ist das gespeicherte Datum die erste Fälligkeit (`dueFrom` verschiebt nicht) und
  der Anlegemonat `CreatedIn` bekannt, beginnt die Periode weiter im Anlegemonat, einschließlich (Fall F3 aus
  pf8n7).
- Der gelesene Monat gehört wie bisher nicht zur Periode; ohne Rhythmus zählen weiter keine Ausgaben.
- Bewusste Abweichung von YNAB: Kommentar an `periodMonthsBefore` und README sagen das mit Grund, wie beim
  Weggeschoben (budgeting-pb4wf). Ein Nachtrag zu ADR 0084 Punkt 7 hält die Entscheidung fest.

## Acceptance criteria
- [ ] kaputt, GIVEN ein jährliches NEED „Auffüllen bis“ über 305,81 €, fällig 2026-12-01, angelegt vor
      2025-12, Übertrag 0, Aktivität −305,81 im Dezember 2025 und 0 in Januar bis November 2026, WHEN der
      Fehlbetrag für 2026-12 gerechnet wird, THEN ist er 305,81 (vor dem Fix 0). Test der reinen Funktion
      mit Kommentar zum Bug, vor dem Fix rot. Beträge erfunden.
- [ ] Dasselbe Target im Monat 2026-06 ergibt ceil(305,81 / 7) = 43,69 (vor dem Fix 0).
- [ ] intakt: Eine Ausgabe in einem Monat **nach** dem Monat der vorigen Fälligkeit und vor dem gelesenen
      zählt weiter als gedeckt (Fälle A2, A5, A7 aus b9869 bleiben grün).
- [ ] intakt: Erste Periode ab Anlegemonat zählt eine Ausgabe im Anlegemonat (F3 bleibt 0).
- [ ] Der pf8n7-Test F2 („Ausgabe im Monat der vorigen Fälligkeit zählt als gedeckt“) wird umgedreht: Die
      Ausgabe zählt nicht. Die Grenztests von `periodMonthsBefore` zeigen die neue erste Periode
      (Monat nach der vorigen Fälligkeit) und dass der Monat der vorigen Fälligkeit nicht dazugehört.
- [ ] `periodMonthsNeeded` und `periodCategoriesNeeded` liefern die neuen Monate (ein Monat weniger), damit
      Laden und Rechnen dieselben Monate meinen.
- [ ] README budgeting, Bullet **Ausgaben der Periode**: Periodenbeginn neu, „Wie YNAB“ ersetzt durch die
      bewusste Abweichung mit Grund. ADR 0084 bekommt einen Nachtrag.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.
- [ ] Nach dem Deploy zeigt die Kategorie im Dezember 2026 einen Fehlbetrag in Höhe der Prämie abzüglich
      dessen, was Roman bis dahin zugewiesen hat. [human-eye]

## Notes
- Tests der Periode liegen in `src/Tests/UnderfundedTests.fs` (Liste „Periode ab voriger Fälligkeit und
  Anlegemonat“ aus pf8n7).
- Folge nach dem Deploy: Jedes wiederkehrende Target mit Fälligkeit, dessen letzte Zahlung im
  Fälligkeitsmonat lag, zeigt ab dann einen Fehlbetrag, bei naher Fälligkeit einen großen. Das ist gewollt
  (das Geld fehlt wirklich), Targets anwenden wird danach deutlich mehr verlangen als vorher.
- Bleibt offen und gehört nicht hierher: Eine Zahlung, die vor dem Fälligkeitsmonat abgeht (etwa im November
  für den 01.12.), liegt in der laufenden Periode und zählt richtig. Eine Zahlung nach dem Fälligkeitsmonat
  (verspätet im Januar) würde in die neue Periode fallen und sie decken. Kommt das vor, eigene Task.
- Erfasst 2026-12-04 nach Romans Meldung mit Screenshot der Target-Ansicht (Status „erfüllt“, Fehlbetrag 0).

## Conductor note (Entscheidung Roman 2026-12-04, nach dem ersten Worker-Lauf)
Befund: Das Target der gemeldeten Kategorie ist in BB `date: 2026-12-01`, jährlich, `createdIn: 2022-03-01`. YNAB hat
das gespeicherte Datum jedes Jahr weitergeschoben; die Annahme aus budgeting-r4kqm („YNAB lässt das gespeicherte Datum
stehen“) gilt hier nicht. Weil `dueFrom` das Datum nicht verschiebt, nimmt `periodMonthsBefore` den Zweig „erste
Periode ab Anlegemonat“ und zählt alle Zahlungen seit März 2022. Der Fix aus dem ersten Lauf greift dort nicht.

Entscheidung Roman: Die Periode beginnt im **späteren** der beiden Monate: Anlegemonat (wenn bekannt und lesbar) oder
Monat nach der vorigen Fälligkeit. Die Annahme „unverschobenes Datum heißt erste Fälligkeit“ entfällt, `steps = 0`
spielt für den Beginn keine Rolle mehr. Bewusst in Kauf genommen: Fall F3 aus pf8n7 (angelegt 05/2026, erste
Fälligkeit 08/2027) zählt die Ausgabe aus dem Mai nicht mehr, BB verlangt dort mehr als YNAB.

Zusätzliche Kriterien:
- [ ] kaputt: GIVEN jährlich, `date` 2026-12-01 (unverschoben), `CreatedIn` 2022-03-01, Aktivität −305,81 im
      Dezember 2025 und in jedem Dezember davor, sonst 0, WHEN Dezember 2026 gerechnet wird, THEN 305,81 (vor diesem
      Nachtrag 0). Regressionstest mit Kommentar.
- [ ] intakt: `CreatedIn` nach der vorigen Fälligkeit (Ziel jünger als ein Rhythmus) beginnt weiter im Anlegemonat und
      zählt eine Ausgabe dort.
- [ ] F3 wird an die Entscheidung angepasst (Ausgabe vor dem Monat nach der vorigen Fälligkeit zählt nicht), mit
      Kommentar zur Entscheidung, nicht gelöscht.
- [ ] Doc-Kommentar von `periodMonthsBefore`, README-Delta und ADR-0084-Nachtrag beschreiben die neue Regel (der
      Satz zur Annahme aus r4kqm fällt weg).

## Outcome

`periodMonthsBefore` (`src/Server/Budgeting/Domain.fs`) beginnt die laufende Periode im späteren von zwei Monaten: dem Monat nach der vorigen Fälligkeit (`dueFrom` um einen Rhythmus-Schritt zurück, plus ein Monat) und dem Anlegemonat `CreatedIn`, wenn er lesbar ist. Ob `dueFrom` das gespeicherte Datum verschiebt (`steps = 0`), spielt für den Beginn keine Rolle mehr (Entscheidung Roman 2026-12-04, Conductor note). Der Doc-Kommentar beschreibt die Regel und die bewusste Abweichung von YNAB mit Grund; der Satz zur Annahme aus budgeting-r4kqm ist entfallen. `periodMonthsNeeded` und `periodCategoriesNeeded` rufen über `periodMonthsOf` dieselbe Funktion auf und liefern die neuen Monate (Liste „Periodenmonate“: April bis Oktober statt März bis Oktober, 7 statt 8).

Befund aus Lauf 1, der zur Erweiterung führte: Das Target der gemeldeten Kategorie steht in BB mit `date 2026-12-01`, jährlich, `createdIn 2022-03-01`. YNAB schob das Datum jedes Jahr weiter, `dueFrom` verschob es nicht, und BB zählte alle Prämien seit März 2022 als gedeckt.

Tests (`src/Tests/UnderfundedTests.fs`):
- Liste „Die Zahlung im Monat der vorigen Fälligkeit deckt die neue Periode nicht“ (Regressionstests mit Kommentar zum Bug, Beträge erfunden): Dezember 2026 ergibt 305,81, Juni 2026 ergibt 43,69, beide vor dem Fix rot (Ist 0). Derselbe Fall mit verschobenem Datum und frühem Anlegemonat ist vor dem Fix rot. Neu in Lauf 2: kaputt „jedes Jahr weitergeschobenes Datum, Anlegemonat 2022-03, Prämie in jedem Dezember“ ergibt 305,81, rot mit der Regel aus Lauf 1 (Ist 0). Intakt: ein Ziel jünger als ein Rhythmus (angelegt April 2026) beginnt im Anlegemonat und zählt die Ausgabe dort (205,81); eine Ausgabe im März 2026 zählt weiter (5,81). Beide sind grün mit alter und neuer Regel.
- F2 aus pf8n7 ist umgedreht: Die Ausgabe im Monat der vorigen Fälligkeit zählt nicht (10 statt 0).
- F3 ist an die Entscheidung angepasst und nicht gelöscht: Die Ausgabe im Mai (Anlegemonat, vor dem Monat nach der rechnerisch vorigen Fälligkeit) zählt nicht, 10 statt 0, mit Kommentar zur Entscheidung. Rot mit der Regel aus Lauf 1.
- Grenztests von `periodMonthsBefore`: neuer Beginn, Monat der vorigen Fälligkeit fehlt, Anlegemonat nach der vorigen Fälligkeit beginnt die Periode (Grenzfälle angelegt im Monat der vorigen Fälligkeit und im Monat danach neu).
- A2, A5, A7 (b9869) unverändert grün, Kommentare zum Periodenbeginn nachgezogen.
- Gegenprobe: Mit der Regel aus Lauf 1 (Anlegemonat bei `steps = 0`) eingesetzt waren genau die drei Tests zu F3, den Grenzen und dem weitergeschobenen Datum rot; danach wiederhergestellt.

Gate: `./verify.sh` endet mit `VERIFY: PASS` (dotnet 6084 grün, 17 übersprungen in den Listen „(requires .env)“, node 402 grün).

README-Delta mit `npm run check:readme-delta -- --bc budgeting` geprüft: Exit 0, „Ganz nachlesen: keine Einträge“. Alle Begriffe in Backticks des alten Bullets stehen weiter im neuen.

### Nachtrag für ADR 0084 (vom Conductor ans Ende von `.agentheim/knowledge/decisions/0084-bb-fuehrt-das-budget-ynab-wird-spiegel.md` anzuhängen)

Das Rückgabeformat sieht im ADRS-Block nur neue ADRs vor (mit Umnummerierung), deshalb steht der Nachtrag hier:

```
## Nachtrag 2026-12-04 (Roman, budgeting-ejezq): Die Periode beginnt nach der vorigen Fälligkeit
Zu Punkt 7, Ausgaben der laufenden Periode: Die laufende Periode beginnt im späteren von zwei Monaten, dem Monat nach
der vorigen Fälligkeit und dem Anlegemonat, wenn er bekannt ist. Das nimmt die Regel aus dem Nachtrag zu
budgeting-pf8n7 zurück („im Monat der vorigen Fälligkeit, einschließlich“, bei der ersten Fälligkeit ab dem
Anlegemonat). Die Annahme aus budgeting-r4kqm, ein unverschobenes Datum sei die erste Fälligkeit, entfällt für den
Periodenbeginn.

Grund: Die Zahlung, die eine Periode abschließt, geht meist im Fälligkeitsmonat ab. Gehört dieser Monat zur nächsten
Periode, deckt dieselbe Zahlung die nächste Periode gleich mit. Ein jährliches Target, fällig am 01.12., stand so ein
ganzes Jahr auf erfüllt mit Fehlbetrag 0, Targets anwenden wies nichts zu, und zur Fälligkeit lag nichts auf der
Kategorie (gemeldet von Roman am 2026-12-04). Bei diesem Target hatte YNAB das gespeicherte Datum jedes Jahr
weitergeschoben; BB hielt es deshalb für die erste Fälligkeit und zählte alle Prämien seit dem Anlegemonat 2022.
YNAB rechnet ab dem Monat der vorigen Fälligkeit, Roman sieht das dort als Fehler.

- BB weicht hier bewusst von YNAB ab (`goal_overall_funded`). Die Parallelrechnung (entfallen mit budgeting-hbhzf)
  wird dafür nicht wieder aufgenommen.
- In Kauf genommen: Ein Ziel vor seiner ersten Fälligkeit, angelegt vor dem Monat nach der rechnerisch vorigen
  Fälligkeit (F3 aus budgeting-pf8n7), zählt eine Ausgabe aus dieser Zeit nicht. BB verlangt dort mehr als YNAB.
- Folge: Jedes wiederkehrende Target mit Fälligkeit, dessen letzte Zahlung im Fälligkeitsmonat lag, zeigt einen
  Fehlbetrag, bei naher Fälligkeit einen großen. Targets anwenden verlangt danach mehr als vorher. Gewollt, das Geld
  fehlt wirklich.
- Offen: Eine verspätete Zahlung nach dem Fälligkeitsmonat fällt in die neue Periode und deckt sie. Kommt das vor,
  eigene Task.
```

Kann-Sammlung budgeting: keine neuen Zeilen.
