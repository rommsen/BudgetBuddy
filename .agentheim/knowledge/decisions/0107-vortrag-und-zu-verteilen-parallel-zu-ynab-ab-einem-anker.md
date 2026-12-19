---
id: 0107
title: BB rechnet Vortrag und Zu verteilen parallel zu YNAB, ab einem Anker aus YNABs Vormonat; Rücktest an nachgelesenen Monaten
scope: budgeting
status: accepted
date: 2026-12-04
related_tasks: [ledger-w3n8d, budgeting-r6c4t, budgeting-f9m2x, budgeting-j5v7a, budgeting-q2h9k, budgeting-n4k8s, budgeting-t6w3b, budgeting-mz7gg, budgeting-v7r2k]
related_adrs: [0016, 0083, 0084, 0101, 0106, 0111, 0112]
---

# ADR 0107: Vortrag und Zu verteilen parallel zu YNAB, ab einem Anker

Stand 2026-12-04: Ergebnis des Modelings (tactical-modeler, architect) zu Etappe 4 Punkt 1. Roman hat den Schnitt am
selben Tag bestätigt, siehe Nachtrag am Ende.

## Context
ADR 0106 setzt das Ende von YNAB auf den 2. Februar 2027. Nach ADR 0101 Punkt 3 und 4 kommen Vortrag und Zu
verteilen aus dem YNAB-Stand. Das Selbstrechnen wurde dort verworfen, wegen Überziehungsregeln, Kreditkarten,
Zuflüssen seit Beginn und fehlendem Anker, mit dem Vermerk „später mit Parallelrechnung“. Ein Kreditkartenkonto gibt
es in Romans Budget nicht (Roman, 2026-12-04).

Ein Vortrag zeigt sich erst am Monatswechsel. Bis zum Ende bleiben der 1. Januar mit einem Monat zum Nachbessern und
der 1. Februar mit einem Tag. Die Regeln müssen deshalb vorher an vergangenen Monatswechseln geprüft werden. Die
gespeicherten YNAB-Stände (`ynab_month_snapshot*`) taugen dafür nicht: Jeder Monat wurde zu einer anderen Zeit
gelesen, und YNAB rechnet alte Monate neu, wenn sich Buchungen ändern.

Das Vorgehen folgt dem Muster von budgeting-k5q2w und budgeting-hbhzf (Fehlbetrag): erst parallel rechnen und
vergleichen, dann umschalten.

## Decision
1. **Regeln.** BB rechnet in Milliunits nach YNABs Modell ohne Kreditkarten:
   - Verfügbar = Vortrag + Zugewiesen + Aktivität.
   - Vortrag = max(0, Verfügbar des Vormonats). Ein Minus bleibt nicht in der Kategorie.
   - Zu verteilen = Zu verteilen des Vormonats + Zuflüsse auf „Inflow: Ready to Assign“ − Summe Zugewiesen + Summe
     der Überziehungen des Vormonats (negativ).
   - Eine Zuweisung in einem künftigen Monat ändert nur dessen Zu verteilen (belegt für den API-Wert in
     `research/ynab-api-targets-zuweisung-2026-10-25.md`, Abschnitt 3).
   - Unkategorisierte Buchungen auf Budget-Konten zählen wie eine interne Kategorie mit Überziehungsregel.
   - Ausgeblendete und gelöschte Kategorien zählen voll, `internal` zählt nicht in die Summe Verfügbar.
   - Verfügbar wird wie in YNAB auf Cent gerundet. Eine Differenz unter 10 Milliunits gilt als Rundung.

   Belegt sind davon heute die erste Zeile, die Wirkung des Zuweisens und die Rundung. Der Rest ist angenommen und
   gilt erst als belegt, wenn der Rücktest ihn bestätigt.
2. **Kontrollsumme.** Zu verteilen = Salden der Budget-Konten bis Monatsende − Summe Verfügbar. BB führt sie je Monat
   mit, sie gilt auch nach YNAB als Selbstprüfung. Dafür merkt das Kassenbuch je Konto, ob es ein Budget-Konto ist
   (`on_budget` in `ledger_accounts`, Zustand, Eigentümer `ledger`). Ein Wechsel eines Kontos zwischen Budget und
   Tracking über die Zeit wird nicht abgebildet.
3. **Rücktest.** Ein Hintergrunddienst liest die letzten 24 abgeschlossenen Monate und den laufenden per
   `GET /months/{m}` in eine eigene Referenz (`ynab_reference_month*`, Zustand), gedrosselt, ohne Sperre, ohne
   `observeMonth`. `observeUnguarded` bleibt einziger Schreiber des YNAB-Stands. Zwei Prüfungen:
   - **Ein-Schritt:** YNABs Vormonat plus YNABs Eingaben des Monats ergibt YNABs Monat. Das prüft allein die Regeln.
   - **Kette:** ab dem ältesten Referenzmonat mit BBs Soll und Kassenbuch. Das prüft BBs Daten.
4. **Anker.** Ereignis `BudgetAnchoredFromYnab` im eigenen Stream `budgeting:anchor:<YYYY-MM>`. Der Dienst liest
   täglich YNABs Vormonat und hängt einen Anker an, wenn noch keiner da ist oder sich YNABs Werte geändert haben. Es
   gilt der jüngste Anker des jüngsten Monats. Er trägt YNABs Zu verteilen, je Kategorie YNABs Verfügbar mit
   Vorzeichen, die Id der Inflow-Kategorie und Bezugssummen (Kassenbuch-Aktivität, Soll, Zuflüsse, Unkategorisiertes
   bis Monatsende) für das Nachführen spät eintreffender Buchungen nach der Umschaltung.
5. **Laufender Vergleich.** Beim Nachziehen eines Monats rechnet BB die Kette ab dem jüngsten Anker und vergleicht mit
   dem frischen YNAB-Stand. Das Ergebnis liegt als Zustand in `budget_balance_comparisons`, je Zeile mit Zerlegung
   (Zugewiesen, Aktivität, Vortrag, Zuflüsse) und Ursache. Sichtbar wird es im Kategorie-Detail („Vortrag BB: x,
   YNAB: y“) und am Zu verteilen. Die Seite zeigt bis zur Umschaltung die Werte nach ADR 0101.
6. **Umschalten** ist eine eigene Stufe im Januar und nicht Teil dieser Entscheidung: BBs Werte gelten, Befehle
   brauchen kein Lesen aus YNAB, ein neuer Monat beginnt ohne Übernahme. Bedingung ist, dass jede Abweichung im
   Ein-Schritt-Rücktest und am 1. Januar einen bekannten Grund hat (Vorschlag, Roman entscheidet).

## Consequences
### Positive
- Die Regeln werden vor dem 1. Januar an 24 Monatswechseln geprüft.
- Vor dem Ende liegt ein YNAB-Wert als Ereignis in `events`, als Startwert des Geldes, das BB danach selbst
  weiterträgt (ADR 0083).
- Lücken im Kassenbuch vor dem Anker wirken nicht auf die Rechnung danach.
- Die Kontrollsumme prüft BB auch ohne YNAB.

### Negative
- Drei Zustandstabellen und ein Hintergrunddienst kommen dazu und fallen beim Rückbau nach dem Termin wieder weg
  (die Kontrollsumme und `on_budget` bleiben).
- Rund 26 YNAB-Aufrufe je Woche für die Referenz und einer je Tag für den Anker, neben Nachziehen und Spiegel unter
  der Grenze von 200 je Stunde.
- Eine Buchung mit Datum vor dem Anker, die nach dem 1. Februar eintrifft, muss die Umschaltung über die
  Bezugssummen nachführen.

### Neutral
- Nachträge zu ADR 0101 (Vortrag und Zu verteilen aus dem Stand) und ADR 0084 („YNAB rechnet vorerst weiter“)
  schreibt die Umschaltung.

## Alternatives considered
- **Ab Beginn des Kassenbuchs (2018) rechnen.** Verworfen: Jede alte Lücke wirkte für immer im Vortrag.
- **Rücktest aus den gespeicherten YNAB-Ständen.** Verworfen: nicht zum selben Zeitpunkt gelesen.
- **`GET /budgets/{id}` in einem Aufruf.** Verworfen: Der Decoder liest keine `months`, die Antwort ist groß, das
  bräuchte einen Spike.
- **Anker im Monats-Stream** (Vorschlag tactical-modeler). Verworfen: Er hinge an der Sperre je Monat und an der
  Faltung des Solls.
- **Anker als Zustand.** Verworfen: Der Startwert des Geldes gehört nach ADR 0083 in `events`.
- **Anker einmalig beim Beobachten, wenn alle Abweichungen 0 sind.** Verworfen: Das tägliche Nachlesen fängt spät
  gebuchte Buchungen des Vormonats bis zum 1. Februar auf.
- **Vergleich in `observeUnguarded`.** Verworfen: verlängert die Sperre, ein Fehler kippte das Beobachten.
- **Vergleich im Lesepfad.** Verworfen: ADR 0101 lässt ihn nicht schreiben.

## Nachtrag 2026-12-04, Romans Antworten
1. **Schnitt bestätigt.** Die fünf Tasks gehen nach `todo/`.
2. **Kein Konto außerhalb des Budgets.** Punkt 2 ändert sich: Die Kontrollsumme zählt alle Konten, `on_budget` in
   `ledger_accounts` entfällt. Kommt je ein Tracking-Konto dazu, braucht das Kassenbuch die Eigenschaft dann.
3. **Spät kategorisierte Buchungen.** Roman kategorisiert manche Buchung erst im Folgemonat, Ergebnisse und
   Monatsüberträge müssen trotzdem stimmen, wie in YNAB. Folgen: Die Kette rechnet immer aus den heutigen Eingaben.
   Der Anker trägt YNABs Wert für Unkategorisiertes, und `balanceOfAnchor` führt die Differenz zwischen heutigen
   Summen und Bezugssummen schon im laufenden Vergleich nach, nicht erst nach der Umschaltung (ändert Punkt 4). So
   wird das Nachführen am 1. Januar gegen YNAB geprüft. Die Regel für Unkategorisiertes am Monatsende klärt vorab die
   Probe budgeting-n4k8s im Test-Budget, der Rücktest kann sie nicht prüfen.
4. **Hinweis „BB rechnet: x“ ohne Skizze**, als Text unter Zu verteilen, weil er mit der Umschaltung entfällt.
5. **Maß für das Umschalten:** Jede Abweichung im Ein-Schritt-Rücktest und am 1. Januar hat einen bekannten Grund.

## Nachtrag 2026-12-04, Probe zu Unkategorisiertem (budgeting-n4k8s)
Die Probe im YNAB-Budget „Test“ (`research/ynab-unkategorisiert-am-monatsende-2026-12-04.md`) prüft Punkt 1 für
Unkategorisiertes. Ergebnis:

1. **Belegt:** Ein Minus von Uncategorized am Monatsende wird nicht vorgetragen und senkt Zu verteilen des
   Folgemonats wie jede Überziehung. Die Buchung wirkt im Monat ihres Datums. Nach dem Kategorisieren rechnet YNAB
   sofort alle Folgemonate neu (Zu verteilen und Vortrag).
2. **Genauer:** Uncategorized ist eine Kategorie ohne Zuweisung mit eigenem Verfügbar und eigenem Vortrag. Ein Plus
   am Monatsende (etwa aus einem unkategorisierten Zufluss) wird vorgetragen und erhöht Zu verteilen nicht. Ein
   unkategorisierter Zufluss ist kein Zufluss auf „Inflow: Ready to Assign“.
3. **Korrigiert:** Die Zeile „`internal` zählt nicht in die Summe Verfügbar“ gilt nur für „Inflow: Ready to Assign“.
   Uncategorized zählt mit Vorzeichen in die Summe Verfügbar; nur so geht die Kontrollsumme (Punkt 2) in jedem Stand
   der Probe auf.
4. `GET /months/{m}` liefert genau zwei `internal`-Kategorien, „Inflow: Ready to Assign“ und „Uncategorized“.
   Erkannt werden sie am Feld `internal` der Kategorie; das gleichnamige Feld der Gruppe ist in `GET /categories`
   für alle Gruppen `true`.

Damit gilt die Regel für Unkategorisiertes aus Punkt 1 als belegt, mit der Korrektur aus 3. Folgen für
budgeting-r6c4t, budgeting-j5v7a, budgeting-q2h9k und budgeting-f9m2x nennt der Bericht im Abschnitt „Was sich in den
Tasks ändert“.

## Nachtrag 2026-12-05, erster Lauf des Ein-Schritt-Rücktests in der Produktion (budgeting-r6c4t)
Der Dienst „YNAB-Referenz“ hat 25 Monate gelesen und den Ein-Schritt-Rücktest gerechnet. Ergebnis:

1. **Bestätigt:** Alle Kategorie-Zeilen aller 25 Monate sind gleich. Verfügbar, Vortrag, die Überziehungsregel, die
   Rundung und die Behandlung ausgeblendeter und gelöschter Kategorien aus Punkt 1 gelten damit als belegt.
2. **Widerlegt für den API-Wert:** Die Zeile zu Zu verteilen aus Punkt 1 trifft YNABs `to_be_budgeted` nicht. YNAB
   meldet für jeden abgeschlossenen Monat 0, nur der laufende Monat trägt einen Wert. Die Zeile „Eine Zuweisung in
   einem künftigen Monat ändert nur dessen Zu verteilen“ gilt deshalb nicht allgemein; der Beleg im Bericht vom
   2026-10-25 war ein Einzelfall.
3. **Angenommen, noch nicht belegt:** YNAB meldet je Monat nur, was auch kein späterer Monat verbraucht. Die
   fortlaufende Kette nach der Formel aus Punkt 1 beschreibt den Stand am Monatsende; sie bleibt in den Daten in
   jedem abgeschlossenen Monat bei 0 oder darüber und ergibt für den laufenden Monat YNABs Wert. Die genaue Regel
   klärt die Probe budgeting-t6w3b im Test-Budget.
4. **Entschieden (Roman, 2026-12-05):** BB zeigt als Zu verteilen eines vergangenen Monats dasselbe wie YNAB. BB
   führt damit zwei Werte: den Stand am Monatsende für Kette, Anker und Kontrollsumme, und YNABs Lesart für Anzeige
   und Vergleich.
5. **Folge für Punkt 4 (Anker):** YNABs gemeldetes Zu verteilen des Vormonats taugt nicht als Startwert. Der Anker
   trägt den Stand am Monatsende; den Weg dorthin (aus dem laufenden Monat zurückgerechnet oder über die
   Kontrollsumme aus Punkt 2) legt der Nachtrag nach der Probe fest.
6. **Folge für Punkt 5 und das Maß für das Umschalten:** Die Abweichung der Zeile `to-be-budgeted` im
   Ein-Schritt-Rücktest hat einen benannten Grund, ist aber erst nach der Probe als erklärt zu werten.

budgeting-f9m2x, budgeting-j5v7a und budgeting-q2h9k warten auf den Bericht der Probe.

## Nachtrag 2026-12-05, Probe zu Zu verteilen über Monatsgrenzen (budgeting-t6w3b)
Die Probe im YNAB-Budget „Test“ (`research/ynab-zu-verteilen-ueber-monatsgrenzen-2026-12-05.md`) prüft, wie YNAB
`to_be_budgeted` eines Monats bildet, wenn spätere Monate zuweisen, überziehen oder ins Minus gehen. Elf Stände in
2026-10 bis 2027-02, 76 Aufrufe, das Test-Budget gleicht danach maschinell verglichen dem Ausgangszustand. Ergebnis:

1. **Belegt:** Die Kette nach Punkt 1, C(M) = C(M−1) + Zuflüsse auf „Inflow: Ready to Assign“ − Summe Zugewiesen +
   Überziehungen des Vormonats, ist der Stand am Monatsende. Die Kontrollsumme aus Punkt 2 (Salden der Budget-Konten
   bis Monatsende − Summe Verfügbar mit Uncategorized, ohne „Inflow: Ready to Assign“) ergibt in jedem Stand und
   Monat genau C(M), auch im Minus.
2. **Korrigiert:** YNAB meldet als Zu verteilen eines Monats gemeldet(M) = min(C(M), max(0, C(L))), L = der letzte
   Monat, den YNAB führt (letzter Eintrag von `GET /months`). Ein Monat mit C(M) < 0 zeigt sein eigenes Minus, jeder
   andere zeigt C(M) gedeckelt durch das, was am Ende der Kette frei ist, und 0, wenn das Ende 0 oder im Minus ist.
   Für L gilt immer gemeldet(L) = C(L). Die Zeile zu Zu verteilen aus Punkt 1 beschreibt C, nicht YNABs Wert.
3. **Korrigiert:** „Eine Zuweisung in einem künftigen Monat ändert nur dessen Zu verteilen“ gilt für C, nicht für
   YNABs Wert. Eine Zuweisung in einem späteren Monat senkt YNABs Wert jedes früheren Monats mit C(M) > max(0, C(L)).
   Der Fall vom 2026-10-25 (Oktober blieb 0) passt dazu, weil der Oktober schon bei 0 stand.
4. **Genauer:** „Inflow: Ready to Assign“ trägt die Zuflüsse als `balance` und trägt sie vor (500000 in jedem
   Monat nach dem Zufluss). Der Ausschluss aus der Summe Verfügbar ist tragend. `GET /months` liefert dieselben
   `to_be_budgeted`, `income`, `budgeted` und `activity` wie `GET /months/{m}`. Ein negatives `budgeted` nimmt die
   API an.
5. **Offen:** ob YNAB eine Überziehung im letzten Monat L schon in C(L) einrechnet (in der Probe hatte L keine).

Was aus den Punkten 2 bis 6 des Nachtrags zum ersten Lauf des Ein-Schritt-Rücktests (oben, ebenfalls 2026-12-05) wird:
- **Punkt 2** (Zeile zu Zu verteilen widerlegt für den API-Wert, „nur dessen“ nicht allgemein): bestätigt und
  durch 2 und 3 oben ersetzt. Die Zeile bleibt als Regel für C stehen.
- **Punkt 3** (Annahme „YNAB meldet nur, was kein späterer Monat verbraucht“): korrigiert. Es zählt nur der Wert am
  Ende der Kette, ein tieferer Zwischenmonat senkt frühere Monate nicht, und ein Minus in einem Zwischenmonat wirkt
  nicht zurück. Belegt ist, dass die Kette den Stand am Monatsende beschreibt (1 oben). Die Formel erklärt Romans
  Befund, wenn sein laufender Wert im Minus liegt; das ist am gespeicherten Referenzlauf ohne neuen YNAB-Aufruf zu
  prüfen, bevor budgeting-f9m2x gebaut wird.
- **Punkt 4** (BB zeigt vergangene Monate wie YNAB): bleibt. BBs Lesart ist die Formel aus 2, mit L = dem letzten
  Monat, den BB führt.
- **Punkt 5** (Startwert des Ankers): entschieden, vorbehaltlich Romans Bestätigung. Der Anker trägt C(A),
  zurückgerechnet aus YNABs letztem Monat L: C(A) = gemeldet(L) − Σ für K von A+1 bis L (Zuflüsse(K) − Summe
  Zugewiesen(K)) − Σ für K von A bis L−1 Überziehungen(K). Der Weg hängt nur an YNABs Zahlen und traf in jedem Stand.
  Zurückrechnen aus dem laufenden Monat traf in vier von zehn gerechneten Ständen nicht und fällt weg. Die Kontrollsumme traf auch
  in jedem Stand, hängt aber an den Salden aus dem Kassenbuch und bleibt Selbstprüfung. Kosten: `GET /months` und die
  Monate A bis L−1, im Normalfall drei Aufrufe je Tag statt einem.
- **Punkt 6** (Abweichung `to-be-budgeted` im Ein-Schritt-Rücktest): erklärt. Der Rücktest setzt YNABs gedeckelten
  Wert als Zu verteilen des Vormonats ein. Mit C(M−1) aus der Rückrechnung ab L und dem Vergleich in YNABs Lesart
  verschwindet die Abweichung; die Änderung gehört zu budgeting-f9m2x.

Folgen für budgeting-r6c4t, budgeting-f9m2x, budgeting-j5v7a und budgeting-q2h9k nennt der Bericht im Abschnitt „Was
sich in den Tasks ändert“.

Nachgeprüft (Conductor, 2026-12-05, an den Vergleichszeilen des Referenzlaufs in der Produktion, ohne neuen
YNAB-Aufruf): Der laufende Monat meldet Zu verteilen im Minus, alle abgeschlossenen Monate melden 0, und die Kette
bleibt in jedem abgeschlossenen Monat bei 0 oder darüber. Die Formel aus 2 erklärt damit den Befund für alle 25 Monate.
Noch offen neben 5: welcher Monat in Romans Budget L ist (im Test-Budget führt YNAB zwei Monate über den laufenden
hinaus, die Rohdaten trennen „letzter Eintrag von `GET /months`“ nicht von „letzter Monat mit Eingaben“), und Romans
Bestätigung für den Startwert des Ankers. Die Kontrollsumme ist für die Monate A, B und C der Stände 1 bis 9
nachgerechnet; im Test-Budget zählt das Tracking-Konto nicht mit, in Romans Budget liegt jedes Konto im Budget.

## Nachtrag 2026-12-05, Verfeinerung nach der Probe (budgeting-f9m2x, budgeting-j5v7a, budgeting-q2h9k)
1. **Stand am Monatsende und Lesart.** `MonthBalance` führt Zu verteilen als Stand am Monatsende C
   (`EndOfMonthToBeBudgeted`, mit budgeting-f9m2x). YNABs Lesart min(C(M), max(0, C(L))) dient nur dem Vergleich und
   der Anzeige. Ist P der letzte Monat mit Eingaben, bleibt C ab P+1 gleich. Jedes L ≥ P+1 ist deshalb gleichwertig.
2. **Kettenende.** Für YNABs Zahlen ist L der letzte Eintrag von `GET /months`. Für BB ist es der Monat nach
   max(laufender Monat, letzter Monat mit Eingaben). BBs Kette rechnet also immer mindestens einen Schritt über den
   laufenden Monat hinaus, sonst fehlt die Überziehung des laufenden Monats im Kettenende.
3. **Referenz bis L (ändert Punkt 3).** Der Dienst liest zusätzlich `GET /months` und die Monate nach dem laufenden
   bis L, höchstens zwölf. Normalfall 28 Aufrufe je Lauf.
4. **Anker (ändert Punkt 4).** Entschieden (Roman, 2026-12-05): Der Anker trägt C(A), zurückgerechnet aus YNABs
   letztem Monat L, und die fünf Werte der Rückrechnung. YNABs gemeldeter Wert für A gehört nicht dazu. Der Lauf liest
   `GET /months`, L, A bis L−1 und L erneut. Weicht die zweite Lesung von L ab, entsteht kein Anker. Normalfall fünf
   Aufrufe je Tag (Consequences: statt einem). Ein neuer Anker entsteht nur bei geändertem C(A), Verfügbar oder
   Unkategorisiertem.
5. **Kontrollsumme nicht am Anker.** Sie ist Zustand aus dem Kassenbuch und steht als `control-sum` im
   Ketten-Rücktest und im laufenden Vergleich. Entschieden (Roman, 2026-12-05): Eine Abweichung hält keinen Anker
   auf, auch nicht am 1. Februar 2027.
6. **Veraltet-Markierung (Nachtrag zu ADR 0101 Punkt 6).** Entschieden (Roman, 2026-12-05): Ein Budget-Befehl auf N
   markiert die YNAB-Stände aller anderen Monate als veraltet, weil eine Zuweisung in N YNABs Wert anderer Monate
   ändern kann.
7. **Zuschnitt.** Entschieden (Roman, 2026-12-05): budgeting-f9m2x wird nicht geteilt. Reihenfolge: budgeting-f9m2x,
   dann budgeting-j5v7a, dann budgeting-q2h9k.
8. **Buchungen in der Zukunft** kommen im Kassenbuch nicht vor (Roman, 2026-12-05). Taucht eine auf, zählt sie als
   Eingabe ihres Monats.

Gebaut ist davon budgeting-f9m2x (siehe den Nachtrag zum Bau). Die Punkte zu budgeting-j5v7a und budgeting-q2h9k gelten, sobald diese Tasks integriert sind.

## Nachtrag 2026-12-05, Bau budgeting-f9m2x
1. Die Kategorie-Zeilen des Ketten-Rücktests vergleichen Verfügbar BB gegen YNAB mit einer Zerlegung nach Abweichung
   bei Vortrag, Zugewiesen und Aktivität; die Zeilen des Ein-Schritt-Rücktests vergleichen weiter den Vortrag. Grund:
   So steht eine Abweichung schon in dem Monat, in dem sie entsteht, und eine offene Rückschreibung ist im selben
   Monat als Ursache sichtbar. Vom Worker entschieden, weil die Task nur „Vergleich je Monat mit `compareMonth`“
   nannte; der Verifier hält es für vereinbar mit den Kriterien.
2. Die Referenz hält ihr Kettenende L in `ynab_reference_chain_end`. Eine Referenz ohne Kettenende gilt als
   veraltet, damit der erste Lauf nach dem Deploy bis L liest.
3. „Kategorie unbekannt“ prüft BB an Referenz, Soll und den Kategorien aus `ledger_categories`.
4. Der Ketten-Rücktest vergleicht den Startmonat nicht, nur die Monate danach bis L.

## Nachtrag 2026-12-05, Bau budgeting-q2h9k
1. Der laufende Vergleich (Art `laufend`) nutzt die Zeilen des Ketten-Rücktests: je Kategorie Verfügbar BB gegen YNAB
   mit Zerlegung nach Vortrag, Zugewiesen und Aktivität, dazu `to-be-budgeted` in YNABs Lesart mit C_BB(L) und
   `control-sum`. Grund: Nur so ist „offene Rückschreibung“ im selben Monat als Ursache sichtbar. Vom Worker
   entschieden, weil die Task `compareMonth` nannte; der Verifier hält es für vereinbar mit den Kriterien.
2. BBs Kette lädt die Eingaben von A+1 bis zwölf Monate nach dem späteren von laufendem und gezeigtem Monat; das
   Kettenende BB ist der Monat nach max(laufender Monat, P_BB) innerhalb dieses Fensters.
3. Das Lesen der Budget-Seite rechnet die Kette bei jedem Aufruf neu (ohne Schreiben, ohne YNAB), das Nachziehen
   einmal je Beobachten. Der Anker wird damit seit budgeting-q2h9k in der Produktion gelesen.
4. Ein Budget-Befehl auf N markiert die YNAB-Stände aller anderen Monate als veraltet (`markOtherMonthsStaleOn`).

## Nachtrag 2026-12-11, Stufe 2 (budgeting-mz7gg): BBs Zahlen gelten, YNAB wird Vergleich
Etappe 4 Punkt 1 Stufe 2, als eine Task für Lesen und Befehle (Roman, 2026-12-10). Ändert Punkt 5 (Satz „Die Seite
zeigt bis zur Umschaltung die Werte nach ADR 0101“), Punkt 6 und Punkt 4 des Nachtrags mit Romans Antworten.

1. **BBs Zahlen ab dem Deploy (Roman, 2026-12-11).** Nach dem Ankermonat zeigen Budget-Seite, Übersicht, Leiste
   Monatserster und Kategorie-Picker Vortrag, Verfügbar und Zu verteilen aus der Kette ab dem Anker
   (`QueryHandlers.bbMonthWith`, rein `Domain.monthOfChain`), auch solange ein YNAB-Ziel aktiv ist. Mit Ziel wird YNAB
   Vergleich: Der Monat trägt YNABs Zu verteilen und je Kategorie YNABs Vortrag aus dem YNAB-Stand
   (`ToBeBudgetedInYnab`, `CarryoverInYnab`, vorher `ToBeBudgetedByBb` und `CarryoverByBb` mit BBs Werten). Unter Zu
   verteilen steht grau „YNAB: x“ ab 1 Cent Abweichung, an der Stelle des früheren „BB rechnet: x“; „Vortrag BB: x,
   YNAB: y“ im Detail bleibt mit vertauschten Quellen. Ohne Ziel gibt es keinen Vergleich. Bis einschließlich des
   Ankermonats, ohne Anker oder wenn die Kette nicht lesbar ist, gilt ADR 0101 weiter.
2. **Kategorien aus BBs Kategorienliste** (ADR 0111 Punkt 3 und 5): Namen, Gruppen und Art (`internal` für jede Art
   außer `Normal`) des Monats nach dem Anker kommen aus der Liste, die Reihenfolge ohne Ziel ebenso. Ist die Liste leer
   oder nicht lesbar, gelten mit Ziel die Kategorien des YNAB-Stands (Grund im Log). Vom Worker entschieden: Eine
   Kategorie, die nur in der Kette steht und in der Liste fehlt, erscheint nicht; in der Produktion zieht der Spiegel
   jede Kategorie in die Liste.
3. **Ohne YNAB-Ziel** (ADR 0112 Punkt 1, `YnabTarget.decide`) ruft das Lesen YNAB nie: Monat aus BB
   (`budgetMonthWithoutYnab`), vor dem Anker aus dem gespeicherten YNAB-Stand, ohne beides ein fester Satz; der Rahmen
   aus dem gehaltenen Fenster, erweitert um den laufenden und den nächsten Monat (`monthWindowWithoutYnab`); das
   Nachziehen antwortet „unverändert“. Targets prüfen liest den Monat ebenso aus BB.
4. **Ein neuer Monat ohne Übernahme.** Vom Worker entschieden: Ein Monats-Stream ohne `BudgetTakenOverFromYnab` faltet
   von Anfang an, jede Kategorie beginnt bei Soll 0 (`Assignments.foldMonth`). Das schränkt ADR 0084 Punkt 4 („alles
   vor der Übernahme ist Historie“) auf Streams mit Übernahme ein. Mit Ziel geht jedem Befehl das Beobachten mit der
   Übernahme voraus, und die Übernahme im Hintergrund hat jeden Monat aus YNABs Fenster übernommen, deshalb ändert sich
   dort nichts. Verworfen: ein eigenes Startereignis „Monat in BB eröffnet“; es trüge keine Information, weil Soll 0 der
   Startstand ist.
5. **Befehle ohne Ziel** (Zuweisen, Ausgleichen, Verschieben, Vorschau, Targets anwenden, Erneut senden, Pause, Target
   ändern) laufen mit `CommandHandlers.OnlyInBb`: kein Lesen aus YNAB, keine Übernahme, kein Echo, kein Senden, kein
   Fehlschlag. Ohne Ziel ist nichts offen (`Assignments.withoutOpenWriteBacks`, wie ADR 0112 Punkt 4 für das
   Kassenbuch). Vom Worker entschieden: Im Bericht gilt eine Zeile ohne Ergebnis-Ereignis ohne Ziel als `Written`
   (geschrieben in BB), sonst meldete jeder Befehl „nicht gesendet“. Verworfen: ein neuer Fall in `LineOutcome`; er
   änderte den Remoting-Vertrag für einen Unterschied, den es nach dem Schalter nicht mehr gibt. Mit Ziel bleibt jeder
   Befehl wie vorher (ADR 0112 Nachtrag 2026-12-08); bis zum Schalter planen sie auf YNABs Monat, die Seite zeigt BBs.
6. **Lesart bleibt (Roman, 2026-12-10).** Ein Minus ohne Kategorie und eine Überziehung senken Zu verteilen sofort über
   das Kettenende, auch wo YNAB es erst im Folgemonat abzieht.
7. **Kein Zwischenspeicher.** Gemessen: `getBudgetMonth` mit 24 Monaten Kette seit dem Anker rund 16 ms im Test (eigene
   In-Memory-Datenbank, Kassenbuch als Fake). Die Kette wird bei jedem Lesen neu gerechnet.

Offen für Roman nach dem Deploy: Dezember zeigt BBs Wert; nach dem Kategorisieren der PayPal-Buchung vom 09.12. steht
kein „YNAB: x“ mehr da.

## Nachtrag 2026-12-15, Überziehung des laufenden Monats geht erst im Folgemonat ab (budgeting-v7r2k)
Löst Punkt 6 des Nachtrags Stufe 2 („Lesart bleibt“, 2026-12-10) ab. Anlass: Am 15.12. stand der Dezember auf 0,
obwohl 78,70 € frei waren; die Überziehungen des Dezembers (−215,91 €, davon −152,91 € ohne Kategorie) steckten über
das Kettenende Januar schon in der Deckelung.

1. **Regel (Roman, 2026-12-15).** BBs Zu verteilen eines Monats nach dem Anker ist
   min(C(M), max(0, C(L) − O(H))). O(H) ist die **offene Überziehung**, die Summe aller Verfügbar unter 0 im
   laufenden Monat H samt „Uncategorized“ und ausgeblendeten Kategorien. C(L) − O(H) heißt **Deckel**. Nur O(H)
   fällt aus dem Deckel: Ein Minus in einem künftigen Monat stammt aus einer Zuweisung unter den Vortrag und gäbe
   sonst Geld frei, das es nie gab. Ist O(H) = 0, ist es genau YNABs Lesart. Der Deckel ohne O(H) gilt nur für
   Monate bis H; ab H+1 ist O(H) in C(M) schon abgezogen, dort gilt min(C(M), max(0, C(L))) (Roman, 2026-12-15, nach
   dem Review-Lauf zu budgeting-v7r2k: sonst gäbe H+1 bis zu |O(H)| frei, das verplant ist).
2. **Monatswechsel.** Ab 00:00 Europe/Berlin am Ersten ist O des alten Monats Überziehung des Vormonats und zählt
   voll. Ein abgeschlossener Monat zeigt dann wieder YNABs Lesart der Kette; ein Monat, dessen freies Geld von
   seiner eigenen Überziehung verbraucht ist, springt dabei auf 0. Decken im Vormonat danach folgt der Kette:
   Verschieben aus einer Kategorie mit Geld oder Kategorisieren einer Buchung ohne Kategorie hebt Zu verteilen im
   laufenden Monat um den Betrag, Zuweisen aus Zu verteilen des Vormonats lässt ihn gleich.
3. **Folgemonat (Roman, 2026-12-15).** Er zeigt den Abzug sofort (C(H+1), im Fall oben −137,21 €), wie YNABs API
   in Stand 6 und 7. Verworfen: Folgemonat bis zum Ersten ohne den Abzug (versteckte Schuld, zwei Sprünge am Ersten).
4. **Unverändert.** Kette C, Kettenende BB, Startwerte, Kontrollsumme und die Vergleiche mit YNAB.
5. **Abweichung von der gemessenen API.** Höchstens |O(H)| in Monaten bis H. Probe Punkt 5 hat das nicht isoliert;
   die Regel folgt Romans Erfahrung mit YNABs Oberfläche (Ready to Assign bleibt stehen).
6. **Befehle.** Kein Befehl ohne YNAB-Ziel sperrt eine Zuweisung über Zu verteilen; sie lesen den Wert nur für
   Vorschau, Bericht und Veraltet-Prüfung.
7. **Anzeige (Roman, 2026-12-15: beide Zeilen).** Unter „Zu verteilen“ des laufenden Monats steht
   „<O(H)> überzogen, geht im <Folgemonat> ab“; im laufenden Monat (für den Vormonat) und im Folgemonat steht
   „<Betrag> Überziehung aus <Monat> abgezogen“. Die Summen kommen vom Server, weil „Uncategorized“ und ausgeblendete
   Kategorien im Monat des Clients fehlen.

## Nachtrag 2026-12-19, Kontrollsumme nur über Konten im Budget (ledger-k4v9p, budgeting-wbvzn)

1. **Salden.** Die Kontrollsumme (Punkt 2) rechnet mit den Salden der Konten im Budget, nicht mehr mit allen
   Konten. Ein Konto außerhalb des Budgets (Budget-Achse, ADR 0117 Punkt 1) zählt nicht, ein Konto ohne Zeile in
   `ledger_accounts` zählt wie eines im Budget. Solange niemand ein Konto außerhalb anlegt (erst mit ledger-zjh7n),
   sind das alle Konten, die Zahlen bleiben gleich.
2. **Gegenstück im Budget.** Ein Übertrag über die Budget-Grenze wirkt seit budgeting-wbvzn im Budget (ADR 0117
   Punkt 8): ein Abgang als Aktivität seiner Kategorie oder ohne Kategorie, ein Zugang als Zufluss nach Zu verteilen.
   Buchungen auf einem Konto außerhalb zählen weder in Aktivität noch ins Unkategorisierte. Nur zusammen geht die
   Kontrollsumme auf, wenn Geld zwischen einem Konto im Budget und einem außerhalb wandert.
