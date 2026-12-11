---
id: banking-import-xmn6m
title: "Comdirect-Abruf wiederholt eine Anfrage nach HTTP 429 (Ratenlimit) nach kurzer Pause, statt den Abruf scheitern zu lassen; bleibt es bei 429, steht ein verständlicher deutscher Satz im Ergebnis"
status: doing
type: bug
context: banking-import
created: 2026-12-11
completed:
depends_on: []
blocks: []
tags: [comdirect, ratenlimit, abruf, server]
related_adrs: ["0071", "0114"]
related_research: []
prior_art: [banking-import-xg30v, banking-import-v8n3k]
---

## Why
Comdirect lehnt beim Abruf gelegentlich mit HTTP 429 (zu viele Anfragen) ab. Roman sieht dann im Ergebnis bei Comdirect
„nicht abgerufen“ mit „Network error (HTTP 429)“, und die Umsätze dieses Laufs fehlen. Befund in der Produktion
(`sync_session_banks`, Server-Log):

- 429 auf den Umsatzabruf: 2026-12-06 05:06 (Zeitplan), 2026-12-09 08:17 und 08:19 (Hand), 2026-12-11 07:40 (Hand).
  Also schon vor dem Saldoabruf aus banking-import-xg30v.
- 429 auf den Saldoabruf: 2026-12-11 05:40 („Bankstand Comdirect nicht abgerufen (HTTP 429)“), der Abruf selbst lief.
- Ursache vermutlich das Ratenlimit der Comdirect-REST-API: `getTransactionsWith` (`src/Server/ComdirectClient.fs`)
  blättert die Seiten ohne Pause, direkt danach folgt der Saldo. Bei rund 200 Umsätzen in 30 Tagen sind das mehrere
  Anfragen in kurzer Folge, je nach Antwortzeit über der Grenze.
- Ein zweiter Abruf kurz danach klappt meist. Der Fehler ist also vorübergehend, ein Wiederholversuch behebt ihn.

## What
- Eine Comdirect-Datenanfrage im Abruf (jede Umsatzseite in `getTransactionsPage` und der Saldo in
  `getAccountBalancesWith`), die mit 429 antwortet, wird nach einer Pause wiederholt, höchstens zweimal. Die Pause ist der
  Wert aus `Retry-After` (Sekunden), wenn die Antwort ihn trägt und er höchstens 5 s beträgt, sonst 1 s.
- Das Warten kommt als Parameter herein (Funktion `TimeSpan -> Async<unit>`), live `Async.Sleep`; Tests warten nicht
  wirklich und prüfen die Dauer der Pause.
- Alle anderen Status (401, 403, 5xx, 0) bleiben unverändert, auch der Token-Refresh (`RefreshFailure`, 429 bleibt dort
  `RetryLater`) und der Verbindungstest (`getFirstTransactionsPageWith`) dürfen den Wiederholweg mitnutzen, müssen aber
  nicht.
- Bleibt es nach den Wiederholungen bei 429, endet der Umsatzabruf wie heute als Fehler der Bank, mit dem Satz
  „Comdirect hat zu viele Anfragen in kurzer Zeit abgelehnt. In einer Minute noch einmal abrufen.“ statt
  „Network error (HTTP 429)“ (`comdirectErrorToString` in `src/Server/BankPort.fs`). Der Saldoabruf bleibt still
  (Log-Zeile, alter Bankstand, wie in banking-import-xg30v).
- Kein Client, kein Feld in `src/Shared/`.

## Acceptance criteria
- [ ] Regressionstest (vor dem Fix rot): Antwortet eine Umsatzseite einmal mit 429 und danach mit Daten, liefert der Abruf
      alle Umsätze, die Seite wurde zweimal gefragt (Fake-Handler in `ComdirectHttpTests`, Kommentar nennt den Bug).
- [ ] Derselbe Fall für den Saldo: 429 und dann Daten ergibt den Saldo.
- [ ] Dreimal 429 hintereinander: nach zwei Wiederholungen Fehler `NetworkError (429, _)`, genau drei Anfragen.
- [ ] Die Pause ist `Retry-After` (etwa 2 s) bzw. 1 s ohne Kopf oder bei mehr als 5 s; geprüft über das eingespeiste Warten.
- [ ] Andere Fehlerstatus (etwa 500, 401) werden nicht wiederholt (je ein Fall).
- [ ] `comdirectErrorToString` liefert für 429 den Satz aus „What“ (reiner Test), andere Status unverändert.
- [ ] Live verdrahtet: `getTransactions` und `getAccountBalances` nutzen das echte Warten (Strukturwächter mit Gegenbeweis
      oder Verhaltenstest auf der Live-Funktion, Doktrin Punkt 3).
- [ ] Kein echter Aufruf und kein echtes Warten in normalen Tests.
- [ ] README-Delta banking-import beschreibt den Wiederholversuch und den Satz.

## Notes
- Comdirect nennt in der REST-Doku (PDF „comdirect REST API Schnittstellenspezifikation“, siehe Outcome
  banking-import-xg30v) ein Ratenlimit. Der Worker liest die Stelle nach und nennt Wert und Fundstelle im Outcome.
  Weicht die Doku von 1 s Pause oder zwei Wiederholungen deutlich ab, gilt die Doku, mit Begründung im Outcome.
- Größere Seiten (`paging-count`) würden die Zahl der Anfragen senken. Nicht Teil dieser Task: andere Seitengröße ändert
  das Datenende-Verhalten von `getTransactionsWith` (banking-import-v8n3k).
- Englische Fehlersätze in `comdirectErrorToString` außer 429 bleiben, wie sie sind (Kann-Sammlung, falls gewünscht).
