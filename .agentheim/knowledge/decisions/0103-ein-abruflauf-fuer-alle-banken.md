---
id: 0103
title: Ein Abruflauf für alle Banken, gemeinsamer Takt, eine Sitzung je Lauf mit Zahlen je Bank
scope: banking-import
status: accepted
date: 2026-11-22
supersedes: []
superseded_by: []
related_tasks: [banking-import-r28hx, banking-import-t7adz, banking-import-kxjj1]
related_adrs: [0093, 0102, 0083, 0071]
related_research: []
---

# ADR 0103: Ein Abruflauf für alle Banken

## Context
Roman (2026-11-22): „Abrufen“ und „Automatisch abrufen“ holen ING und Comdirect nacheinander, ein Schalter, ein Intervall,
ein Ergebnis mit Zahlen je Bank; eine Bank ohne Einrichtung wird übersprungen. ADR 0102 Punkt 7 ließ den Takt offen und
schlug eine Quelle in `sync_sessions` vor. Heute ist eine `SyncSession` ein Comdirect-Abruf mit einer `FetchCounts`, und
`startSync` liefert genau eine Sitzung (`SyncStart`).

## Decision
1. Ein Lauf holt erst die ING (Girokonto, dann Extra-Konto), dann Comdirect, unter einem `ImportPorts.Gate`. Die ING braucht
   keine TAN; wartet Comdirect auf eine TAN, ist die ING schon gebucht. `confirmTan` betrifft nur Comdirect.
2. Ein Lauf ist eine Sitzung. `SyncSession.Banks: BankFetch list` trägt je Bank `BankRan (counts, problem)` oder
   `BankSkipped reason`; `Counts` bleibt die Summe. Gespeichert in einer neuen Tabelle `sync_session_banks`, eine Zeile je
   Lauf und Bank.
3. Status: `Completed`, wenn eine gelaufene Bank ohne Problem ist; `AwaitingTan`, wenn Comdirect eine TAN braucht; `Failed`
   nur, wenn jede gelaufene Bank ein Problem hat. Ein Fehler einer Bank beendet den Lauf der anderen nicht.
4. Fälligkeit (`isAutoFetchDue`) rechnet weiter aus dem jüngsten Beginn eines Laufs; der Stand für die Anzeige kommt je Bank
   aus `sync_session_banks`. Der automatische Lauf überspringt je Bank und schreibt nur, wenn eine Bank lief.

## Consequences
### Positive
- „Ein Ergebnis“ ist eine Sitzung, `startSync` und das Sheet bleiben bei einem Wert.
- `resultSentence` und die bestehenden Spalten gelten weiter als Summe.
### Negative
- Neues Pflichtfeld in einem Shared-Record (Fixtures ziehen mit) und eine zweite Tabelle.
- Ist Comdirect nicht verbunden, läuft die ING automatisch trotzdem: Verhaltensänderung gegenüber heute.

## Alternatives considered
- **Eine Sitzung je Bank mit Spalte `source` in `sync_sessions`** (Vorschlag des architect). Einfachere Schemaänderung,
  `FetchCounts` unverändert. Verworfen, weil „ein Ergebnis“ dann aus mehreren Sitzungen zusammengesucht werden müsste und
  `startSync` für die ING-Sitzung keinen Rückgabeweg hat (sie stünde nur in der Historie).
- **Eigener Takt für die ING.** Von Roman ausgeschlossen.

## Nachtrag 2026-12-18 (ADR 0117): Depots im Abruflauf
Im Abruflauf laufen erst die ING-Konten, dann die gewählten ING-Depots (HKWPD, nur nach einer im selben Lauf belegt
gelungenen Anmeldung), dann Comdirect. Scheitert das Depot, gelten die Konten; das Ergebnis des Depots steht im
`BankFetch` der ING. Gebaut wird das mit banking-import-rrvwj.

## Nachtrag 2026-12-31 (ADR 0126, zu Punkt 1)
Die Reihenfolge im Lauf wird ING, Consors, Comdirect. Consors wartet nie auf eine TAN, bei „TAN nötig“ fragt der Lauf es nicht an. Umgesetzt mit
`banking-import-khyrs`.
