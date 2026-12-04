---
id: budgeting-n4k8s
title: "Spike: Probe im Test-Budget, wie YNAB eine unkategorisierte Buchung am Monatsende führt und was nach dem späteren Kategorisieren mit Vortrag und Zu verteilen geschieht"
status: backlog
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
- **Offen (Roman):** Die Probe schreibt in YNAB, wenn auch nur ins Budget „Test“. Sie läuft erst nach Romans Ok.
  Bis dahin bleibt die Task im Backlog.
- Vorbild: die Probe in `research/ynab-api-targets-zuweisung-2026-10-25.md`, Abschnitt 3, im selben Test-Budget.
- Grenze 200 Aufrufe je Stunde, die Probe braucht rund ein Dutzend.
- Unabhängig von den anderen Tasks aus Etappe 4 Punkt 1. Am meisten nützt sie, bevor budgeting-j5v7a gebaut wird.
