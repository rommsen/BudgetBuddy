---
id: budgeting-n4k8s
title: "Spike: Probe im Test-Budget, wie YNAB eine unkategorisierte Buchung am Monatsende führt und was nach dem späteren Kategorisieren mit Vortrag und Zu verteilen geschieht"
status: done
type: spike
context: budgeting
created: 2026-12-04
completed:
depends_on: []
blocks: []
tags: [etappe-4, ohne-ynab, vortrag, zu-verteilen, unkategorisiert, probe]
related_adrs: [0106, 0107]
related_research: [ynab-api-targets-zuweisung-2026-10-25]
prior_art: [budgeting-r4tkq]
---

## Why
Roman kategorisiert manche Buchung erst im Folgemonat. Ergebnisse und Monatsüberträge müssen trotzdem stimmen, wie
in YNAB (Roman, 2026-12-04). ADR 0107 nimmt an, dass YNAB Unkategorisiertes wie eine interne Kategorie mit
Überziehungsregel führt und nach dem Kategorisieren beide Monate neu rechnet. Der Rücktest (budgeting-r6c4t) kann das
nicht prüfen, weil vergangene Monate inzwischen kategorisiert sind. Ohne Probe zeigt sich die Regel erst am
1. Januar 2027.

## What
Eine Probe gegen das Budget „Test“ in YNAB, über die API. Kein Produktionscode.

1. Ausgangszustand lesen: Vormonat und laufender Monat (`to_be_budgeted`, alle Kategorien samt `internal`).
2. Eine unkategorisierte Ausgabe mit Datum im Vormonat anlegen. Beide Monate lesen.
3. Die Buchung einer Kategorie zuordnen. Beide Monate lesen.
4. Die Buchung löschen. Beide Monate lesen und mit dem Ausgangszustand vergleichen.

Festhalten: welche `internal`-Kategorien `GET /months/{m}` liefert, wie die unkategorisierte Buchung im Vormonat und
im Folgemonat wirkt (Zu verteilen, Vortrag), und ob YNAB nach dem Kategorisieren beide Monate neu rechnet.

**Stop-loss:** Wenn sich mitten im Spike zeigt, dass die Lösung schon bekannt und billig ist, wird sie festgehalten
und der Spike endet dort.

## Acceptance criteria
- [ ] Bericht unter `.agentheim/knowledge/research/` mit den vier Ständen aus der Probe, je Schritt Anfrage und die
      gelesenen Werte.
- [ ] Der Bericht sagt für jede der drei Fragen aus „Festhalten“ ja, nein oder wie genau, mit dem Beleg aus der Probe.
- [ ] ADR 0107 Punkt 1 trägt einen Nachtrag: Die Regel für Unkategorisiertes ist belegt oder korrigiert.
- [ ] Weicht YNAB von der Annahme ab, nennt der Bericht, welche Kriterien in budgeting-r6c4t, budgeting-j5v7a und
      budgeting-q2h9k sich ändern.
- [ ] Nach der Probe gleicht das Test-Budget dem Ausgangszustand (Schritt 4 belegt es).
- [ ] Kein Aufruf gegen Romans echtes Budget, kein Token und keine echten Daten im Bericht.

## Notes
- Freigegeben (Roman, 2026-12-04): Die Probe darf laufen. Sie schreibt nur ins Budget „Test“, nie in Romans echtes
  Budget.
- Vorbild: die Probe in `research/ynab-api-targets-zuweisung-2026-10-25.md`, Abschnitt 3, im selben Test-Budget.
- Grenze 200 Aufrufe je Stunde, die Probe braucht rund ein Dutzend.
- Unabhängig von den anderen Tasks aus Etappe 4 Punkt 1. Am meisten nützt sie, bevor budgeting-j5v7a gebaut wird.

## Outcome

Probe gegen das YNAB-Budget „Test“ am 2026-12-04 (Name vor jedem Schreibaufruf geprüft, Romans Budget nicht berührt,
rund 40 Aufrufe). Ablauf: Ausgangszustand, unkategorisierte Ausgabe −25000 mit Datum 2026-11-15, Kategorisieren in
Groceries, zur Sichtbarkeit der Neuberechnung Zuweisung 30000 in Groceries und erneutes Ent- und Kategorisieren,
dazu ein unkategorisierter Zufluss +10000, dann Rückbau. Stand 4 gleicht Stand 1 in November, Dezember und Januar
in allen Monats- und Kategoriefeldern (maschinell verglichen).

Ergebnis:
- `GET /months/{m}` liefert genau zwei `internal`-Kategorien: „Inflow: Ready to Assign“ und „Uncategorized“.
  Erkennung über das Feld der Kategorie; das Gruppenfeld `internal` ist in `GET /categories` für alle Gruppen `true`.
- Uncategorized verhält sich wie eine Kategorie ohne Zuweisung: Minus am Monatsende wird nicht vorgetragen und
  senkt Zu verteilen des Folgemonats, Plus wird vorgetragen und erhöht Zu verteilen nicht. Die Buchung wirkt im
  Monat ihres Datums.
- Nach dem Kategorisieren rechnet YNAB sofort alle Folgemonate neu (Zu verteilen Dezember −186500 auf −161500,
  Vortrag Groceries 30000 auf 5000).
- Abweichung von ADR 0107 Punkt 1: „`internal` zählt nicht in die Summe Verfügbar“ gilt nur für „Inflow: Ready to
  Assign“. Uncategorized zählt mit Vorzeichen, sonst geht die Kontrollsumme nicht auf.
- Auffälligkeit: Der Kontosaldo von „Checking 2“ stand vor der Probe 15000 über der Summe seiner Buchungen und danach
  darauf; die Differenz stammt nicht aus der Probe (beide Probebuchungen gelöscht).

Bericht: `research/ynab-unkategorisiert-am-monatsende-2026-12-04.md`, Nachtrag am Ende von ADR 0107. Der Bericht
nennt die geänderten Kriterien für budgeting-r6c4t, budgeting-j5v7a, budgeting-q2h9k und budgeting-f9m2x. Für
budgeting-r6c4t hat der Conductor den Nachtrag in die Task übernommen und dem laufenden Worker weitergegeben; die
drei übrigen Tasks liegen im Backlog und werden beim Promoten nachgezogen. Rohdaten und Skripte blieben im
Scratchpad, nicht im Repo.
