---
id: budgeting-t6w3b
title: "Spike: Probe im Test-Budget, was YNAB als Zu verteilen eines Monats meldet, wenn spätere Monate Geld zuweisen oder ins Minus gehen"
status: doing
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
