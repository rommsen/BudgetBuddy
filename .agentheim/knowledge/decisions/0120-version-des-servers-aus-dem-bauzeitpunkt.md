---
id: ADR-0120
title: Die Version des Servers ist der Bauzeitpunkt im Image, der Client erkennt daran einen Deploy
scope: global
status: accepted
date: 2026-12-22
supersedes: []
superseded_by: []
related_tasks: [design-system-bf7ry]
related_adrs: [0010, 0057, 0087]
related_research: []
---

# ADR-0120: Die Version des Servers ist der Bauzeitpunkt im Image, der Client erkennt daran einen Deploy

## Context

Buddy soll nach jedem Deploy einmal vorbeifliegen (Roman, 2026-12-22), auch wenn sich nur der Server geändert hat. Der
Service Worker meldet nur Änderungen am Client (ADR 0057), der Server kannte bisher keine Version.

## Decision

1. `scripts/deploy-build.sh` gibt dem Bau von `budgetbuddy:latest` den Zeitpunkt (UTC) als Build-Argument `BB_VERSION`.
   Das Dockerfile legt ihn in der letzten Stufe hinter allen `COPY`- und `RUN`-Schritten als Umgebungsvariable ab, damit
   der neue Wert deren Cache nicht verwirft.
2. Ein eigener Vertrag `ServerInfoApi.getServerVersion` gibt nur diese Version heraus, `None` ohne Angabe (lokal).
3. Der Client merkt sich die Version je Browser in `localStorage`, nach einem Deploy erst nach Buddys Landung. Steht ein
   Neuladen für einen neuen Service Worker an, bleibt sie ungemerkt, und der Flug kommt nach dem Neuladen.

## Alternatives considered

- **Git-Commit als Version**: abgelehnt, weil ein zweiter Deploy desselben Commits dieselbe Version hätte.
- **Startzeit des Servers**: abgelehnt, weil ein Neustart ohne Deploy eine neue Version ergäbe.
- **Nur der neue Service Worker als Zeichen**: abgelehnt, weil ein reiner Server-Deploy keinen neuen Worker liefert.
- **Feld in `AppSettingsView`**: abgelehnt, weil die Version keine Einstellung ist und ein neues Pflichtfeld ältere
  Clients und Fixtures bricht.

## Consequences

- Jeder Deploy ergibt ein neues Image der App, auch ohne geänderten Code. Compose erstellt den Container dann neu.
- Auf Geräten, auf denen Buddy nie fliegt (Handy, reduzierte Bewegung), bleibt nach dem ersten Deploy die alte Version
  gemerkt. Folge ist eine zusätzliche Frage nach einem neuen Service Worker je Laden, sonst nichts.
