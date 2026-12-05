---
id: ADR-0109
title: Der Remoting-Wächter ruft den Proxy aus dem Bündel über einen abgeschalteten Zugang
scope: infrastructure
status: accepted
date: 2026-12-05
related_tasks: [infrastructure-r3k7w]
related_adrs: ["0108", "0010"]
---

# ADR-0109: Der Remoting-Wächter ruft den Proxy aus dem Bündel über einen abgeschalteten Zugang

## Context

`scripts/remoting-roundtrip.test.mjs` soll belegen, dass jede Typform der Verträge in `src/Shared/Api.fs` im
Fable-Kompilat richtig über die Leitung geht (ADR 0108: Fable.SimpleJson bricht Liste und Option seit
fable-library-js 2.3.0). Im Gate prüft der Test das gebaute Bündel (`dist/public`). Dieses Bündel exportiert nichts,
die Proxys aus `src/Client/Api.fs` sind von außen nicht erreichbar. Ein `fetch` mit eigenem JSON umgeht die
Serialisierung des Clients und belegt nichts. Alle Formen über die Oberfläche auszulösen hieße, für jede Form eine
Seite zu bedienen (Regeln umsortieren, Split-Editor, Kategorie-Auswahl), und manche Werte (etwa `ServerKnowledge`
als int64) zeigt keine Seite an.

## Decision

- `src/Client/RemotingProbe.fs` baut für eine feste Liste von Aufrufen die F#-Werte im Kompilat (Listen, Optionen,
  Unions, decimal aus Text) und ruft damit die Proxys aus `Api`. Die Antwort geht als F#-Wert an den Aufrufer.
- `App.fs` ruft `RemotingProbe.install ()` vor dem Start. Der Zugang entsteht nur, wenn vor dem Laden
  `window.__bbRemotingProbe === true` gesetzt ist (im Test per Playwright `addInitScript`), und liegt dann unter
  `window.__bbRemoting`. Im Betrieb setzt niemand den Schalter, es entsteht kein globales Objekt.
- Der Wächter nutzt den Zugang für alle Formen außer der einen, die er schon über die Kassenbuch-Seite prüft.
  Anfragen prüft er am Zustand des Servers (SQLite-Datei oder zweite Abfrage), Antworten am Wert im Browser.

## Alternativen

- Alles über die Oberfläche: viele lange, brüchige Abläufe, und int64 sowie `Result`-Fehler wären nicht als Wert
  prüfbar.
- Für den Test einen eigenen Bau mit einem Einstiegspunkt, der die Proxys exportiert: ein zweiter Bau im Gate
  (etwa 45 s) und ein Bündel, das so nicht ausgeliefert wird.
- Den Vite-Dev-Server starten und die Module einzeln importieren: auch hier läuft der Test nicht gegen das
  ausgelieferte Bündel, und der Start kostet Zeit.

## Consequences

- Das ausgelieferte Bündel enthält etwa 80 Zeilen Code für den Wächter. Der Zugang kann nichts, was `/api` nicht
  ohnehin jedem Aufrufer im Tailnet erlaubt (ADR 0010).
- Eine neue Typform in einem Vertrag braucht einen Aufruf in `RemotingProbe.fs` und einen Fall im Wächter. Nur Prosa,
  nicht erzwungen (ADR 0059): welche Typformen die Verträge tragen, ergibt erst ein Reflection-Lauf rekursiv über alle
  Vertragsfelder, und welche davon ein Fall im Wächter abdeckt, steht nur in dessen Aufrufen und Prüfungen. Eine
  billige mechanische Prüfung, die beides abgleicht, gibt es nicht. Der Wächter bemerkt nur Formen, für die er einen
  Fall hat.
- `RemotingProbe.fs` ruft keine Abfrage, die nach `RetryTests` über `Retry.reading` laufen muss
  (`getLenaFlagSettings`); die Lena-Farbe prüft der Wächter in der Datenbank.
