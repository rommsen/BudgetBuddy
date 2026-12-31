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
3. FinTS-Sidecar, nur ING: Lehnt die Bank das Ende der Synchronisierung mit 9010 ab, bricht python-fints ab, und der Dienst antwortet mit einer leeren Kontenliste oder `depotFound` `false` statt mit einem Fehler. Nie beobachtet, bei Consors behoben (banking-import-x8aj9, Verifier).
4. FinTS-Sidecar, nur ING: Bricht die Verbindung erst beim Dialogende ab, gehen Kontenliste oder Bestand verloren und BB meldet ein Zeitlimit oder „nicht erreichbar“. Das kostet einen neuen Abruf. Bei Consors behoben, weil es dort eine TAN kosten kann (Review zu banking-import-x8aj9).
5. FinTS-Sidecar, Consors: Gelingt der Login, schickt die Bank aber keine Kontenliste (UPD), antwortet der Dienst mit null Konten statt mit einem Fehler. Nie beobachtet (Review zu banking-import-x8aj9).
6. Consors: Scheitert das Speichern von „TAN nötig“, fragt der nächste Lauf die Bank noch einmal. Ein Fehlversuch ist das nicht. Anders als bei der Sperre merkt sich BB den Zustand nicht im Speicher (banking-import-khyrs, Worker).
7. ING und Consors: Speichert Roman neue Zugangsdaten, während ein Aufruf mit den alten läuft, setzt dessen Ablehnung danach wieder die Sperre (banking-import-khyrs, Worker).
8. Consors: Eine neue Kennung lässt das gewählte Depot und die gespeicherte Depotliste stehen. „Mit TAN anmelden“ fragt dann das alte Depot unter dem neuen Zugang ab und verbraucht die TAN dafür. Abwählen und neu verbinden hilft (banking-import-khyrs, Verifier).
