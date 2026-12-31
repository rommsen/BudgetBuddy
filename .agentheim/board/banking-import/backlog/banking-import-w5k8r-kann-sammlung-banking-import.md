---
id: banking-import-w5k8r
title: "Kann-Sammlung banking-import"
status: backlog
type: chore
context: banking-import
created: 2026-12-23
completed:
depends_on: []
blocks: []
tags: [review]
related_adrs: [0124]
related_research: []
prior_art: [banking-import-r9tfx]
---

## Why
Sammelstelle für Befunde, die stimmen, aber die Schwelle der Backlog-Disziplin (CLAUDE.md) nicht erfüllen. Nichts davon wird automatisch gebaut.

## Kann

1. Lässt sich das Ende eines Verlusts der Bankverbindung nicht speichern (`LossLog.Resolved` in `BankConnectionLoss.fs`), holt BB es nicht nach. Dann kommt nach 5 Minuten „Bankverbindung verloren“, obwohl die Verbindung steht oder Roman getrennt hat, oder der nächste echte Verlust bleibt ungemeldet. Bei bestehender Verbindung heilt das der nächste Refresh, nach „Bank trennen“ erst die nächste TAN. Unwahrscheinlich, weil kurz davor in dieselbe Datenbank geschrieben wurde (Review banking-import-r9tfx).
2. Karte „Nachrichten“ mit zwei offenen Tabs: Zeigt die Karte nur einen Schalter an, der andere wurde inzwischen in einem anderen Tab eingeschaltet, dann löscht Ausschalten das ganze Abo samt der anderen Nachricht. Die Karte zeigt danach richtig beide aus. Vorher beim Server zu lesen würde das Ausschalten ohne Serverantwort schwächen (`disableWith` in `PushDevice.fs`, Review banking-import-r9tfx).
3. Consors-Depot in BB abrufen: Per FinTS lesbar, eine TAN beim ersten Login, danach mit gespeicherter Kundensystem-ID zunächst ohne. Vor einer Entscheidung klären, wie lange das hält (`sonden/consors.sh --wieder` nach einer Woche und Ende Januar). Optionen A bis D und Umfang in `banking-import-krjey` (Consors-Depot-Sonde), Befund in der README.
