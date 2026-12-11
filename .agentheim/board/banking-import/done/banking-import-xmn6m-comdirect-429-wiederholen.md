---
id: banking-import-xmn6m
title: "Comdirect-Abruf wiederholt eine Anfrage nach HTTP 429 (Ratenlimit) nach kurzer Pause, statt den Abruf scheitern zu lassen; bleibt es bei 429, steht ein verständlicher deutscher Satz im Ergebnis"
status: done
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

## Outcome

Comdirect-Datenanfragen im Abruf werden nach HTTP 429 wiederholt. `./verify.sh` im Worktree: VERIFY: PASS (dotnet 6964 grün, node 392 grün, Browser-Tests außer [fable] übersprungen, Diff ohne Client-Pfade). Der erste Gate-Lauf war rot: der Netz-Wächter (infrastructure-am805) hielt `createHttpClient()` im Probe-Literal des neuen Gegenbeweises für einen Netzaufruf. Behoben, indem der Name als Loch ohne Klammer im Literal steht; zweiter Lauf grün.

**Code**
- `src/Server/ComdirectClient.fs`: `RateLimitRetries` (2), `rateLimitPause` (Retry-After in Sekunden bis 5 s, sonst 1 s; fehlender Kopf, Datum statt Sekunden oder mehr als 5 s ergeben 1 s), `getRetryingOnRateLimit` (baut je Versuch eine neue Anfrage, wartet über die eingespeiste Funktion, alle anderen Status und eine 429 nach der letzten Wiederholung gehen unverändert an `handleResponse`). `getTransactionsPage` nutzt den Weg, `getTransactionsWith` und `getAccountBalancesWith` haben als ersten Parameter `wait: TimeSpan -> Async<unit>`, die Live-Funktionen `getTransactions` und `getAccountBalances` übergeben `Async.Sleep`. Der Verbindungstest (`getFirstTransactionsPageWith`) wiederholt nicht (0 Wiederholungen), der Token-Refresh ist unverändert (429 bleibt `RetryLater`).
- `src/Server/BankPort.fs`: `comdirectErrorToString` liefert für `NetworkError (429, _)` „Comdirect hat zu viele Anfragen in kurzer Zeit abgelehnt. In einer Minute noch einmal abrufen.“, andere Status unverändert. Der Satz erscheint auch, wenn der Verbindungstest der Einstellungen ein 429 bekommt (dort über dieselbe Funktion in `Api.fs`).
- Kein Client, kein Feld in `src/Shared/`.

**Tests (Kriterien)**
- Kriterium 1: `ComdirectHttpTests` Liste „Comdirect-Client gegen Fake-Bank: Ratenlimit (429)“, „Regression: eine Umsatzseite mit 429 wird nach einer Pause wiederholt, alle Umsätze kommen an“ (Kommentar nennt den Bug, zwei gleiche Anfragen). Dazu „eine Folgeseite mit 429 wird wiederholt, das Blättern geht weiter“. Vor dem Fix rot (11 rote Tests nach Einführen des Parameters ohne Verhalten), danach grün.
- Kriterium 2: „der Saldo mit 429 wird nach einer Pause wiederholt und kommt an“.
- Kriterium 3: „dreimal 429 bei den Umsätzen …“ und „dreimal 429 beim Saldo …“: `NetworkError (429, _)`, genau drei Anfragen, zwei Pausen.
- Kriterium 4: fünf Fälle über das eingespeiste Warten: Retry-After 2 s und 5 s, ohne Kopf, 6 s, als Datum (je 1 s bei den letzten drei).
- Kriterium 5: Status 500 und 401, je für Umsätze und Saldo: eine Anfrage, keine Pause.
- Kriterium 6: „comdirectErrorToString nennt bei 429 das Ratenlimit auf Deutsch“ (mit und ohne Code) und „… lässt andere Status unverändert“ (500, 503 mit Code, 0).
- Kriterium 7: `StructureGuardTests` „die Live-Abrufe von Umsätzen und Saldo warten vor einer Wiederholung nach 429 wirklich“ (`isComdirectRateLimitWaitLive` prüft `getTransactions` und `getAccountBalances` auf `…With Async.Sleep client …`), Gegenbeweis „ein Live-Abruf ohne echtes Warten wird gemeldet“ (Umsätze ohne Warten, Saldo ohne Warten, nur im Kommentar).
- Kriterium 8: alle Tests über den Fake-Handler und eine Wartefunktion, die nur die Pause merkt; kein echter Aufruf, kein echtes Warten.
- Kriterium 9: `README_DELTA` oben, `npm run check:readme-delta -- --bc banking-import` Exit 0, nichts ganz nachzulesen, keine Handänderungen. Der Bullet **Bankstand beim Abruf** sagte „keine Wiederholung“ für den Saldoabruf; das ist jetzt auf Wiederholung nach Ablehnung (Refresh) eingegrenzt, mit Verweis auf den neuen Bullet.

**REST-Doku zum Ratenlimit**
- Das PDF „comdirect REST API Schnittstellenspezifikation“ (https://kunde.comdirect.de/cms/media/comdirect_REST_API_Dokumentation.pdf, Stand des Abrufs 2026-12-11, 85 Seiten, Text lokal mit PDFKit gezogen) nennt kein Ratenlimit: kein Status 429, kein `Retry-After`, keine Zahl von Anfragen je Zeit. Die Statuscode-Listen der Endpunkte nennen nur 200, 4xx wie 401, 404, 422 und 5xx. Damit gelten die Werte der Task (zwei Wiederholungen, 1 s, Retry-After bis 5 s).

**Für die Kann-Sammlung banking-import-asr13 (Hinweis, kein Ticket)**
- Der Satz zu 429 sagt „noch einmal abrufen“ und erscheint auch beim Verbindungstest in den Einstellungen, wo „noch einmal testen“ besser passte.
- Bleibt 429 trotz Wiederholung häufig, würden größere Seiten (`paging-count`) die Zahl der Anfragen senken (bewusst nicht Teil dieser Task, siehe Notes).
- Prüfliste: keine sichtbare UI-Änderung außer dem Fehlersatz im Ergebnis, der nur bei echtem 429 erscheint; kein Punkt nötig, der Satz ist durch Test belegt.
