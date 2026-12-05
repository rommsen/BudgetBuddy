---
id: budgeting-t6w3b
title: "Spike: Probe im Test-Budget, was YNAB als Zu verteilen eines Monats meldet, wenn spätere Monate Geld zuweisen oder ins Minus gehen"
status: done
type: spike
context: budgeting
created: 2026-12-05
completed:
depends_on: []
blocks: [budgeting-f9m2x, budgeting-j5v7a]
tags: [etappe-4, ohne-ynab, zu-verteilen, anker, ruecktest, probe]
related_adrs: ["0106", "0107"]
related_research: [ynab-api-targets-zuweisung-2026-10-25, ynab-unkategorisiert-am-monatsende-2026-12-04]
prior_art: [budgeting-n4k8s, budgeting-r6c4t]
---

## Why
Der Ein-Schritt-Rücktest lief am 2026-12-05 zum ersten Mal in der Produktion (budgeting-r6c4t). Alle Kategorie-Zeilen
über 25 Monate sind gleich. In jedem Monat weicht genau eine Zeile ab, immer `to-be-budgeted`: YNAB meldet
`to_be_budgeted` für jeden abgeschlossenen Monat als 0, nur der laufende Monat trägt einen Wert. BBs Regel aus
ADR 0107 Punkt 1 (Vormonat + Zuflüsse − Summe Zugewiesen + Überziehungen des Vormonats) ergibt aus dem Startwert 0
jeden Monat etwas anderes.

Deutung des Conductors, aus den Zahlen abgeleitet und nicht belegt: YNAB meldet für einen Monat nur das Geld, das
auch kein späterer Monat verbraucht. Dafür spricht, dass die fortlaufende Kette aus BBs Monatswerten in jedem
abgeschlossenen Monat bei 0 oder darüber bleibt, einmal genau 0 trifft und für den laufenden Monat genau YNABs Wert
ergibt. Romans Daten können die genaue Form der Regel nicht unterscheiden, weil alle abgeschlossenen Monate 0 melden.

Der Anker (budgeting-j5v7a) soll YNABs Zu verteilen des Vormonats als Startwert festhalten. Stimmt die Deutung, wäre
dieser Wert 0, obwohl am Monatsende Geld bereitlag, und die Rechnung nach dem 2. Februar 2027 begänne falsch. Ohne
Probe zeigt sich das erst am 1. Januar 2027.

## What
Eine Probe gegen das Budget „Test“ in YNAB, über die API. Kein Produktionscode. Monate: A (Vormonat), B (laufender
Monat), C (Folgemonat). Nach jedem Schritt A, B und C lesen (`GET /months/{m}`: `to_be_budgeted`, `income`,
`budgeted`, alle Kategorien samt `internal`) und die Summe der Kontosalden notieren.

1. Ausgangszustand lesen.
2. Zufluss auf „Inflow: Ready to Assign“ mit Datum in A anlegen, nichts zuweisen. Erwartet nach der Deutung: A, B
   und C zeigen den Betrag.
3. Einen Teil davon in B einer Kategorie zuweisen. Erwartet: A sinkt um den Teil, B und C zeigen den Rest.
4. Den Rest in C zuweisen. Erwartet: A, B und C zeigen 0.
5. In C mehr zuweisen, als da ist. Erwartet: offen. Zeigt nur C das Minus, oder auch A und B?
6. In B eine Kategorie überziehen (Ausgabe über Verfügbar), sodass das Minus am Monatsende in Zu verteilen von C
   geht. Wie wirkt das auf A und B?
7. Alles zurücknehmen (Zuweisungen auf den alten Stand, Buchungen löschen). A, B und C lesen und mit Schritt 1
   vergleichen.

Festhalten:
- die Regel, nach der YNAB `to_be_budgeted` eines Monats aus den späteren Monaten bildet, als Formel über die
  fortlaufende Kette,
- ob und wie sich der Stand am Monatsende (das Geld, das am Ende von A bereitlag) aus YNABs Antworten gewinnen
  lässt: aus dem laufenden oder letzten Monat zurückgerechnet, und über die Kontrollsumme (Kontosalden minus Summe
  Verfügbar, ADR 0107 Punkt 2),
- ob die Kontrollsumme in jedem Stand der Probe mit der Kette übereinstimmt.

**Stop-loss:** Wenn sich mitten im Spike zeigt, dass die Lösung schon bekannt und billig ist, wird sie festgehalten
und der Spike endet dort.

## Acceptance criteria
- [ ] Bericht unter `.agentheim/knowledge/research/` mit den Ständen aus der Probe, je Schritt die Anfrage und die
      gelesenen Werte für A, B und C.
- [ ] Der Bericht nennt die Regel für `to_be_budgeted` als Formel und belegt sie an jedem Stand der Probe. Trifft
      die Deutung aus „Why“ nicht zu, steht dort, was stattdessen gilt.
- [ ] Der Bericht sagt für beide Wege zum Stand am Monatsende (zurückrechnen, Kontrollsumme), ob sie in jedem Stand
      der Probe denselben Wert ergeben, und empfiehlt einen für den Anker.
- [ ] ADR 0107 trägt einen Nachtrag: Die Zeile zu Zu verteilen und die Zeile „Eine Zuweisung in einem künftigen
      Monat ändert nur dessen Zu verteilen“ aus Punkt 1 sind belegt oder korrigiert.
- [ ] Der Bericht nennt, welche Kriterien sich in budgeting-f9m2x, budgeting-j5v7a und budgeting-q2h9k ändern, und
      was am Ein-Schritt-Rücktest aus budgeting-r6c4t zu ändern ist, damit die Zeile `to-be-budgeted` nicht jeden
      Monat als abweichend steht.
- [ ] Nach der Probe gleicht das Test-Budget dem Ausgangszustand (Schritt 7 belegt es).
- [ ] Kein Aufruf gegen Romans echtes Budget, kein Token und keine echten Daten im Bericht.

## Notes
- Freigegeben (Roman, 2026-12-05): Die Probe darf laufen. Sie schreibt nur ins Budget „Test“, nie in Romans echtes
  Budget.
- Vorbild: die Probe budgeting-n4k8s (`research/ynab-unkategorisiert-am-monatsende-2026-12-04.md`) im selben
  Test-Budget. Dort stand Zu verteilen ab November im Minus; der Ausgangszustand ist zuerst zu lesen und im Bericht
  zu nennen, die Erwartungen oben gelten als Änderung gegenüber diesem Stand.
- `research/ynab-api-targets-zuweisung-2026-10-25.md`, Abschnitt 3, belegte „eine Zuweisung in einem künftigen Monat
  ändert nur dessen Zu verteilen“ an einem Fall. Der Bericht ordnet ein, warum das zur neuen Regel passt oder nicht.
- Entschieden (Roman, 2026-12-05): BB zeigt nach der Umschaltung als Zu verteilen eines vergangenen Monats dasselbe
  wie YNAB, also nur, was auch später nicht verbraucht wurde. BB braucht damit beide Werte: den Stand am Monatsende
  für die Rechnung und YNABs Lesart für Anzeige und Vergleich.
- Grenze 200 Aufrufe je Stunde. Die Probe braucht rund drei Dutzend Aufrufe, der Dienst „YNAB-Referenz“ liest nur
  Romans Budget und zählt beim selben Token mit.
- Punkt 1 der Etappe 4 muss vor dem 31.12.2026 laufen, Deploy-Ziel für Kette und Anker ist der 22.12.2026.

## Outcome

Probe gegen das YNAB-Budget „Test“ am 2026-12-05. Die Budget-Id kam aus `GET /budgets` über den Namen, das Skript
prüfte vor jedem Schreibaufruf, dass der Pfad zu diesem Budget gehört. Romans Budget wurde weder gelesen noch
beschrieben. 76 Aufrufe (56 GET, 3 POST, 14 PATCH, 3 DELETE), kein 429. Monate A = 2026-11, B = 2026-12 (laufend),
C = 2027-01. Weil Zu verteilen im Test-Budget ab November bei −131500 stand (Überziehungen früherer Proben im
Oktober), begann die Probe mit einem Zufluss von 500000 in A. Danach: Teil in B zuweisen, Rest in C zuweisen, in C
über das Verfügbare zuweisen, in B überziehen, Zuweisung in C zurück, dazu die Sonderfälle „Minus in B bei Plus in C“
(Stand 8) und „tieferer Zwischenmonat“ (Stand 10, eigener kurzer Lauf).

Ergebnis:
- Regel: gemeldet(M) = min(C(M), max(0, C(L))), C(M) = C(M−1) + Zuflüsse auf „Inflow: Ready to Assign“ − Summe
  Zugewiesen + Überziehungen des Vormonats, L = letzter Monat, den YNAB führt (letzter Eintrag von `GET /months`). In
  allen Ständen und allen Monaten 2026-10 bis 2027-02 erfüllt. Ein Monat mit C(M) < 0 zeigt sein eigenes Minus, jeder
  andere zeigt C(M) gedeckelt durch C(L), und 0, wenn C(L) ≤ 0.
- Die Deutung aus der Task (min über alle späteren Monate) verfehlt Stand 8 (A meldet 218500 statt 0) und Stand 10
  (A meldet 300000 statt 100000).
- Die Kette ist der Stand am Monatsende: Die Kontrollsumme (Salden der Budget-Konten bis Monatsende − Summe Verfügbar
  mit Uncategorized, ohne „Inflow: Ready to Assign“) ergibt in jedem Stand genau C(M), auch im Minus.
- Stand am Monatsende C(A): Zurückrechnen aus dem laufenden Monat B traf in den Ständen 4 bis 7 nicht (100000 statt
  368500). Zurückrechnen aus dem letzten Monat L und die Kontrollsumme trafen in jedem Stand.
- Empfehlung für den Anker: Rückrechnung ab L, C(A) = gemeldet(L) − Σ für K von A+1 bis L (Zuflüsse − Zugewiesen) −
  Σ für K von A bis L−1 Überziehungen. Sie hängt nur an YNABs Zahlen; die Kontrollsumme bleibt Selbstprüfung, weil sie
  an den Salden aus dem Kassenbuch hängt. Kosten im Normalfall drei Aufrufe je Tag statt einem.
- Neu: „Inflow: Ready to Assign“ trägt die Zuflüsse als `balance` und trägt sie vor; der Ausschluss aus der Summe
  Verfügbar ist tragend. `GET /months` liefert dieselben Monatswerte wie die Einzelaufrufe. Ein negatives `budgeted`
  nimmt die API an.
- Offen: ob eine Überziehung im letzten Monat L schon in C(L) zählt. Zu prüfen ohne neuen YNAB-Aufruf: Die Formel
  erklärt Romans Befund aus der Produktion nur, wenn sein laufender Wert für Zu verteilen im Minus liegt (Vorzeichen
  von `to-be-budgeted` des laufenden Monats im gespeicherten Referenzlauf), vor dem Bau von budgeting-f9m2x.

Rückbau: Stand 9 (nach dem Hauptlauf) und Stand 11 (nach dem Zusatzlauf) gleichen Stand 1 maschinell verglichen in A,
B und C über `to_be_budgeted`, `income`, `budgeted`, `activity` und jede Kategorie (budgeted, activity, balance,
hidden, deleted, internal), dazu die Übersicht 2026-10 bis 2027-02 und alle Konten samt Saldo; 12 Buchungen wie
vorher.

Follow-ups (Hinweise, keine Backlog-Items): Der Bericht nennt im Abschnitt „Was sich in den Tasks ändert“ die
geänderten Kriterien für budgeting-r6c4t (Ein-Schritt-Rücktest: C(M−1) aus der Rückrechnung ab L statt YNABs
gedeckeltem Wert, Vergleich in YNABs Lesart, gegebenenfalls `GET /months` für L), budgeting-f9m2x (Startwert der
Kette, Umrechnung in YNABs Lesart, `controlSumGap` gegen C(M)), budgeting-j5v7a (Anker trägt C(A) plus YNABs
gemeldeten Wert, Aufrufzahl je Tag) und budgeting-q2h9k (Anzeige vergangener Monate nach der Formel, Neulesen früherer
Monate nach jeder Zuweisung).

Lieferung, vom Conductor abzulegen:
- Bericht: `/private/tmp/claude-501/s/738755980063/scratchpad/t6w3b/bericht.md`, Ziel
  `.agentheim/knowledge/research/ynab-zu-verteilen-ueber-monatsgrenzen-2026-12-05.md`.
- Nachtrag ADR 0107: `/private/tmp/claude-501/s/738755980063/scratchpad/t6w3b/adr-0107-nachtrag.md`, am Ende von
  `.agentheim/knowledge/decisions/0107-vortrag-und-zu-verteilen-parallel-zu-ynab-ab-einem-anker.md` anzuhängen. Er
  sagt, was aus den Punkten 2 bis 6 des Nachtrags vom 2026-12-05 wird (2 bestätigt und ersetzt, 3 korrigiert, 4
  bleibt, 5 entschieden vorbehaltlich Romans Bestätigung, 6 erklärt).

Skripte und Rohdaten liegen nur im Scratchpad (`t6w3b/lib.mjs`, `probe.mjs`, `probe2.mjs`, `analyse.mjs`,
`back.mjs`, `raw/`), kein Token in Dateien oder Ausgaben, keine Änderung im Worktree. README_DELTA leer: die
budgeting-README beschreibt die Kette des Codes, die Probe ändert keinen Code und widerlegt dort keine Aussage.
